namespace DiskScanCross.Web
{
    public sealed record ErrorResponse(string Error);

    public sealed record JobIdResponse(string Id);

    public sealed record InfoResponse(IReadOnlyList<string> Roots, string Home, string Separator, bool CaseInsensitive);

    public sealed record StartScanRequest(string[]? Paths, bool? StayOnFileSystem, string[]? Exclude);

    public sealed record ScanStatusResponse(
        string Id, string State, string Description, string? Error,
        long Directories, long Files, long Bytes, string? CurrentPath, long? TotalSize);

    public sealed record NodeDto(string Name, string Path, bool IsDirectory, long Size, double Percent, bool IsCloudOnly, int ChildCount);

    public sealed record CrumbDto(string Name, string Path);

    public sealed record NodeResponse(
        NodeDto Node, IReadOnlyList<CrumbDto> Breadcrumb, IReadOnlyList<NodeDto> Children, int OtherCount, long OtherSize);

    public sealed record FileDto(string Name, string Path, long Size, double Percent, DateTime LastModified, bool IsCloudOnly);

    public sealed record StartDuplicatesRequest(string? Left, string? Right);

    public sealed record DuplicateGroupDto(
        long Size, string Extension, long ReclaimableBytes,
        int LeftCount, int RightCount, IReadOnlyList<string> Left, IReadOnlyList<string> Right);

    public sealed record DuplicateStatusResponse(
        string Id, string State, string Description, string? Error,
        string Phase, long Completed, long Total,
        int GroupCount, long ReclaimableBytes, IReadOnlyList<DuplicateGroupDto> Groups);
}
