using DiskScanCross.Core.DiskEntities;

namespace DiskScanCross.Core.AnalyzeService
{
    public interface IDiskAnalyzeService
    {
        /// <summary>
        /// Where a whole-machine scan starts: the roots (e.g. <c>C:\</c>) of all ready fixed drives on Windows,
        /// <c>/</c> on Linux and macOS.
        /// </summary>
        IReadOnlyList<string> GetDefaultRoots();

        Task<List<BaseFileSystemEntity>> AnalyzeDefaultRootsAsync(
            IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default,
            ScanOptions? options = null);

        /// <summary>
        /// Scans the given directories (and/or single files). <paramref name="progress"/> receives
        /// periodic snapshots from a background thread, plus a final one when the scan completes.
        /// </summary>
        Task<List<BaseFileSystemEntity>> AnalyzePathsAsync(IReadOnlyCollection<string> paths,
            IProgress<ScanProgress>? progress = null, CancellationToken cancellationToken = default,
            ScanOptions? options = null);
    }
}
