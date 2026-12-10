using System.Net;
using DiskScanCross.Core.AnalyzeService;
using DiskScanCross.Core.DiskEntities;
using DiskScanCross.Core.Duplicates;
using DiskScanCross.Core.IO;
using DiskScanCross.Core.Reporting;
using DiskScanCross.Web;

// The API lists files of the machine it runs on, so it listens on the loopback interface only,
// unless the caller passes --urls explicitly.
var builder = WebApplication.CreateBuilder(args);
if (string.IsNullOrEmpty(builder.Configuration["urls"]))
{
    builder.WebHost.UseUrls("http://127.0.0.1:5080");
}

var allowAnyHost = builder.Configuration.GetValue<bool>("DiskScanCross:AllowAnyHost");
var app = builder.Build();

// Refuse requests addressed to a foreign host name: blocks DNS-rebinding attacks from web pages
// the user happens to have open in the same browser.
app.Use(async (context, next) =>
{
    if (!allowAnyHost && !IsLoopbackHost(context.Request.Host.Host))
    {
        context.Response.StatusCode = StatusCodes.Status421MisdirectedRequest;
        await context.Response.WriteAsync("Only localhost is served. Set DiskScanCross:AllowAnyHost=true to change this.");
        return;
    }

    await next(context);
});

var analyze = new AnalyzeDiskService();
var duplicateFinder = new DuplicateFinderService(analyze);
var scans = new JobRegistry<ScanProgress, List<BaseFileSystemEntity>>(maxJobs: 4);
var duplicateJobs = new JobRegistry<DuplicateSearchProgress, IReadOnlyList<DuplicateFileGroup>>(maxJobs: 4);

app.MapGet("/", () => Results.Content(Ui.IndexHtml, "text/html; charset=utf-8"));

app.MapGet("/api/info", () => new InfoResponse(
    analyze.GetDefaultRoots(),
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    Path.DirectorySeparatorChar.ToString(),
    PathRules.IsCaseInsensitive));

// ---- scans ----

app.MapPost("/api/scans", (StartScanRequest request) =>
{
    var paths = (request.Paths is { Length: > 0 } ? request.Paths : analyze.GetDefaultRoots().ToArray())
        .Where(p => !string.IsNullOrWhiteSpace(p))
        .Select(p => p.Trim())
        .ToList();

    if (paths.Count == 0)
    {
        return Results.BadRequest(new ErrorResponse("No path given."));
    }

    var missing = paths.FirstOrDefault(p => !Directory.Exists(p) && !File.Exists(p));
    if (missing != null)
    {
        return Results.BadRequest(new ErrorResponse($"Path not found: {missing}"));
    }

    var options = new ScanOptions
    {
        StayOnFileSystem = request.StayOnFileSystem ?? true,
        ExcludedPaths = request.Exclude ?? Array.Empty<string>()
    };

    var job = scans.Create(string.Join(", ", paths));
    job.Start((report, token) =>
        analyze.AnalyzePathsAsync(paths, new RelayProgress<ScanProgress>(report), token, options));

    return Results.Ok(new JobIdResponse(job.Id));
});

app.MapGet("/api/scans/{id}", (string id) =>
{
    var job = scans.Find(id);
    if (job == null)
    {
        return Results.NotFound(new ErrorResponse("Scan not found."));
    }

    var snapshot = job.Snapshot();
    var progress = snapshot.Progress ?? default;
    long? totalSize = job.Result?.Sum(root => root.Size);

    return Results.Ok(new ScanStatusResponse(
        job.Id, snapshot.State.ToString().ToLowerInvariant(), job.Description, snapshot.Error,
        progress.Directories, progress.Files, progress.Bytes, progress.CurrentPath, totalSize));
});

app.MapDelete("/api/scans/{id}", (string id) =>
    scans.Remove(id) ? Results.NoContent() : Results.NotFound(new ErrorResponse("Scan not found.")));

// One directory of a finished scan: its largest children plus a summary of the rest.
// Without a path: the scan root, or a virtual "All" node when several roots were scanned.
app.MapGet("/api/scans/{id}/node", (string id, string? path, int? limit) =>
{
    var roots = scans.Find(id)?.Result;
    if (roots == null)
    {
        return Results.NotFound(new ErrorResponse("Scan not found or not finished."));
    }

    int take = Math.Clamp(limit ?? 200, 1, 2000);
    bool virtualRoot = roots.Count != 1;
    var breadcrumb = new List<CrumbDto>();
    NodeDto node;
    TreeSlice slice;

    if (string.IsNullOrEmpty(path) && virtualRoot)
    {
        long total = roots.Sum(root => root.Size);
        node = new NodeDto("All", "", true, total, 100, false, roots.Count);
        slice = EntityTree.Slice(roots, take);
        breadcrumb.Add(new CrumbDto("All", ""));
        return Results.Ok(BuildNodeResponse(node, breadcrumb, slice, total));
    }

    var chain = EntityTree.FindChain(roots, string.IsNullOrEmpty(path) ? roots[0].FullPath : path);
    if (chain.Count == 0)
    {
        return Results.NotFound(new ErrorResponse("Path is not part of this scan."));
    }

    if (virtualRoot)
    {
        breadcrumb.Add(new CrumbDto("All", ""));
    }

    breadcrumb.AddRange(chain.Select(entity => new CrumbDto(entity.Name, entity.FullPath)));

    var current = chain[^1];
    node = ToNode(current, current.Size);
    slice = current is DirectoryEntityInfo directory
        ? EntityTree.Slice(directory.Children, take)
        : new TreeSlice(Array.Empty<BaseFileSystemEntity>(), 0, 0);

    return Results.Ok(BuildNodeResponse(node, breadcrumb, slice, current.Size));
});

app.MapGet("/api/scans/{id}/largest-files", (string id, int? limit) =>
{
    var roots = scans.Find(id)?.Result;
    if (roots == null)
    {
        return Results.NotFound(new ErrorResponse("Scan not found or not finished."));
    }

    long total = roots.Sum(root => root.Size);
    var files = EntityTree.LargestFiles(roots, Math.Clamp(limit ?? 100, 1, 1000))
        .Select(file => new FileDto(file.Name, file.FullPath, file.Size,
            total > 0 ? file.Size * 100.0 / total : 0, file.LastModified, file.IsCloudOnly))
        .ToList();

    return Results.Ok(files);
});

// ---- duplicates ----

app.MapPost("/api/duplicates", (StartDuplicatesRequest request) =>
{
    var left = request.Left?.Trim();
    var right = request.Right?.Trim();

    if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right))
    {
        return Results.BadRequest(new ErrorResponse("Both folders are required."));
    }

    var missing = new[] { left, right }.FirstOrDefault(p => !Directory.Exists(p));
    if (missing != null)
    {
        return Results.BadRequest(new ErrorResponse($"Folder not found: {missing}"));
    }

    var job = duplicateJobs.Create($"{left}  <->  {right}");
    job.Start((report, token) =>
        duplicateFinder.FindDuplicatesAsync(left, right, new RelayProgress<DuplicateSearchProgress>(report), token));

    return Results.Ok(new JobIdResponse(job.Id));
});

app.MapGet("/api/duplicates/{id}", (string id, int? limit) =>
{
    var job = duplicateJobs.Find(id);
    if (job == null)
    {
        return Results.NotFound(new ErrorResponse("Search not found."));
    }

    const int MaxPathsPerGroup = 50;
    var snapshot = job.Snapshot();
    var progress = snapshot.Progress ?? default;
    var groups = job.Result ?? Array.Empty<DuplicateFileGroup>();

    var shown = groups
        .OrderByDescending(group => group.ReclaimableBytes)
        .Take(Math.Clamp(limit ?? 100, 1, 1000))
        .Select(group => new DuplicateGroupDto(
            group.Size, group.Extension, group.ReclaimableBytes,
            group.LeftFiles.Count, group.RightFiles.Count,
            group.LeftFiles.Take(MaxPathsPerGroup).Select(file => file.FullPath).ToList(),
            group.RightFiles.Take(MaxPathsPerGroup).Select(file => file.FullPath).ToList()))
        .ToList();

    return Results.Ok(new DuplicateStatusResponse(
        job.Id, snapshot.State.ToString().ToLowerInvariant(), job.Description, snapshot.Error,
        progress.Phase.ToString(), progress.Completed, progress.Total,
        groups.Count, groups.Sum(group => group.ReclaimableBytes), shown));
});

app.MapDelete("/api/duplicates/{id}", (string id) =>
    duplicateJobs.Remove(id) ? Results.NoContent() : Results.NotFound(new ErrorResponse("Search not found.")));

app.Run();

static bool IsLoopbackHost(string host)
{
    if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
    {
        return true;
    }

    return IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
}

static NodeDto ToNode(BaseFileSystemEntity entity, long parentSize) => new(
    entity.Name, entity.FullPath, entity.IsDirectory, entity.Size,
    parentSize > 0 ? entity.Size * 100.0 / parentSize : 0,
    entity is FileEntityInfo { IsCloudOnly: true },
    entity is DirectoryEntityInfo directory ? directory.Children.Count : 0);

static NodeResponse BuildNodeResponse(NodeDto node, List<CrumbDto> breadcrumb, TreeSlice slice, long parentSize) =>
    new(node, breadcrumb, slice.Entries.Select(entity => ToNode(entity, parentSize)).ToList(),
        slice.OtherCount, slice.OtherSize);
