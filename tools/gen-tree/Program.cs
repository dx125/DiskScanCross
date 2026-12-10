// Writes a reproducible synthetic file tree for benchmarks and tests of the scanner.
// The same options and seed always produce the same tree: names, sizes and contents.
//
//   dotnet run --project tools/gen-tree -- --root .testdata/small --files 20000
//   dotnet run --project tools/gen-tree -- --root .testdata/big --files 1000000 --dirs 40000 --max-size 65536
//
// A folder is only reused when it holds the marker file this tool leaves behind, so a typo in --root
// can never make it delete or fill an unrelated folder.

using System.Globalization;

const string MarkerName = ".gen-tree";

var options = Options.Parse(args);
if (options == null)
{
    Console.Error.WriteLine("""
        Usage: gen-tree --root <folder> [--files N] [--dirs N] [--depth N] [--max-size BYTES]
                        [--dup-ratio 0..1] [--seed N] [--force]
          --root       folder to create (must be empty, or contain the marker of an earlier run with --force)
          --files      number of files (default 10000)
          --dirs       number of directories besides the root (default files/50)
          --depth      maximum directory depth (default 6)
          --max-size   largest file in bytes; sizes are log-uniform between 1 and this (default 262144)
          --dup-ratio  share of files that are byte-identical copies of an earlier file (default 0.1)
          --seed       random seed (default 42)
          --force      delete the previous output of this tool in --root first
        """);
    return 2;
}

var root = Path.GetFullPath(options.Root);
var marker = Path.Combine(root, MarkerName);

if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
{
    if (!options.Force || !File.Exists(marker))
    {
        Console.Error.WriteLine($"{root} is not empty. Use --force only for a folder this tool created.");
        return 1;
    }

    foreach (var entry in Directory.EnumerateFileSystemEntries(root))
    {
        if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
        else File.Delete(entry);
    }
}

Directory.CreateDirectory(root);
File.WriteAllText(marker, "created by tools/gen-tree\n");

var random = new Random(options.Seed);

// Directories: each one hangs below a random earlier one that is not yet at the depth limit.
var directories = new List<(string Path, int Depth)> { (root, 0) };
for (int i = 1; i <= options.Dirs; i++)
{
    int parent;
    do
    {
        parent = random.Next(directories.Count);
    }
    while (directories[parent].Depth >= options.Depth);

    var path = Path.Combine(directories[parent].Path, "d" + i.ToString("x", CultureInfo.InvariantCulture));
    Directory.CreateDirectory(path);
    directories.Add((path, directories[parent].Depth + 1));
}

// Files: a copy repeats the size, extension and content seed of an earlier file, so it is an exact duplicate.
string[] extensions = { ".txt", ".log", ".bin", ".jpg", ".cs", ".json" };
var originals = new List<(long Size, int ContentSeed, string Extension)>();
long totalBytes = 0;
int duplicates = 0;
int nextReport = Math.Max(1, options.Files / 10);

for (int i = 0; i < options.Files; i++)
{
    (long Size, int ContentSeed, string Extension) spec;

    if (originals.Count > 0 && random.NextDouble() < options.DupRatio)
    {
        spec = originals[random.Next(originals.Count)];
        duplicates++;
    }
    else
    {
        long size = options.MaxSize <= 1 ? 1 : (long)Math.Exp(random.NextDouble() * Math.Log(options.MaxSize));
        spec = (Math.Max(1, size), random.Next(), extensions[random.Next(extensions.Length)]);
        originals.Add(spec);
    }

    var directory = directories[random.Next(directories.Count)].Path;
    var file = Path.Combine(directory, "f" + i.ToString(CultureInfo.InvariantCulture) + spec.Extension);
    WriteContent(file, spec.Size, spec.ContentSeed);
    totalBytes += spec.Size;

    if ((i + 1) % nextReport == 0)
    {
        Console.WriteLine($"{i + 1}/{options.Files} files");
    }
}

Console.WriteLine($"Done: {options.Files} files ({duplicates} copies), {directories.Count} directories, {totalBytes} bytes in {root}");
return 0;

static void WriteContent(string path, long size, int seed)
{
    var content = new Random(seed);
    var buffer = new byte[(int)Math.Min(size, 1 << 16)];

    using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16);
    for (long remaining = size; remaining > 0;)
    {
        int count = (int)Math.Min(remaining, buffer.Length);
        content.NextBytes(buffer.AsSpan(0, count));
        stream.Write(buffer, 0, count);
        remaining -= count;
    }
}

internal sealed record Options(string Root, int Files, int Dirs, int Depth, long MaxSize, double DupRatio, int Seed, bool Force)
{
    public static Options? Parse(string[] args)
    {
        string? root = null;
        int files = 10_000, depth = 6, seed = 42;
        int? dirs = null;
        long maxSize = 262_144;
        double dupRatio = 0.1;
        bool force = false;

        for (int i = 0; i < args.Length; i++)
        {
            string name = args[i];
            if (name == "--force")
            {
                force = true;
                continue;
            }

            if (i + 1 >= args.Length)
            {
                return null;
            }

            string value = args[++i];
            bool ok = name switch
            {
                "--root" => (root = value).Length > 0,
                "--files" => int.TryParse(value, CultureInfo.InvariantCulture, out files) && files >= 0,
                "--dirs" => TryParseDirs(value, out dirs),
                "--depth" => int.TryParse(value, CultureInfo.InvariantCulture, out depth) && depth >= 1,
                "--max-size" => long.TryParse(value, CultureInfo.InvariantCulture, out maxSize) && maxSize >= 1,
                "--dup-ratio" => double.TryParse(value, CultureInfo.InvariantCulture, out dupRatio) && dupRatio is >= 0 and <= 1,
                "--seed" => int.TryParse(value, CultureInfo.InvariantCulture, out seed),
                _ => false
            };

            if (!ok)
            {
                return null;
            }
        }

        return root == null ? null : new Options(root, files, dirs ?? Math.Max(1, files / 50), depth, maxSize, dupRatio, seed, force);
    }

    private static bool TryParseDirs(string value, out int? dirs)
    {
        bool ok = int.TryParse(value, CultureInfo.InvariantCulture, out var parsed) && parsed >= 0;
        dirs = ok ? parsed : null;
        return ok;
    }
}
