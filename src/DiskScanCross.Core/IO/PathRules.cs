namespace DiskScanCross.Core.IO
{
    /// <summary>
    /// Path comparison rules of the current platform. Windows and macOS file systems are normally
    /// case-insensitive; Linux ones are case-sensitive, so <c>A.txt</c> and <c>a.txt</c> are different files there.
    /// </summary>
    public static class PathRules
    {
        public static bool IsCaseInsensitive { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

        public static StringComparison Comparison =>
            IsCaseInsensitive ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        public static StringComparer Comparer =>
            IsCaseInsensitive ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        /// <summary>Full path without a trailing separator (a root such as <c>/</c> or <c>C:\</c> keeps its own).</summary>
        public static string Normalize(string path) =>
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        /// <summary>Full path that always ends with a directory separator.</summary>
        public static string WithTrailingSeparator(string path)
        {
            var fullPath = Path.GetFullPath(path);
            return Path.EndsInDirectorySeparator(fullPath) ? fullPath : fullPath + Path.DirectorySeparatorChar;
        }

        /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> itself or lies below it.</summary>
        public static bool IsSameOrInside(string path, string folder) =>
            WithTrailingSeparator(path).StartsWith(WithTrailingSeparator(folder), Comparison);
    }
}
