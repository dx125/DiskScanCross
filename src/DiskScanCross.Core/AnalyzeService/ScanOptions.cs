using DiskScanCross.Core.IO;

namespace DiskScanCross.Core.AnalyzeService
{
    public sealed record ScanOptions
    {
        public static ScanOptions Default { get; } = new();

        /// <summary>
        /// Do not descend into directories that are other mount points (like <c>du -x</c>). Only effective
        /// on Linux, where the mounts are known; kernel interfaces such as <c>/proc</c> are skipped regardless.
        /// </summary>
        public bool StayOnFileSystem { get; init; } = true;

        /// <summary>Directories that are not scanned and not listed.</summary>
        public IReadOnlyCollection<string> ExcludedPaths { get; init; } = Array.Empty<string>();

        /// <summary>Full paths of the directories the scanner must skip under these options.</summary>
        internal HashSet<string> BuildSkippedDirectories(IEnumerable<MountEntry> mounts)
        {
            var skipped = new HashSet<string>(PathRules.Comparer);

            foreach (var excluded in ExcludedPaths)
            {
                if (!string.IsNullOrWhiteSpace(excluded))
                {
                    skipped.Add(PathRules.Normalize(excluded));
                }
            }

            foreach (var mount in mounts)
            {
                if (StayOnFileSystem || mount.IsPseudo)
                {
                    skipped.Add(PathRules.Normalize(mount.MountPoint));
                }
            }

            return skipped;
        }
    }
}
