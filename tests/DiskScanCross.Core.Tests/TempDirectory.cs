using System.Diagnostics;

namespace DiskScanCross.Core.Tests
{
    /// <summary>A unique scratch directory under the system temp folder, deleted on dispose.</summary>
    internal sealed class TempDirectory : IDisposable
    {
        public string Path { get; }

        public TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DiskScanCrossTests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        /// <summary>Joins a relative path written with <c>/</c> onto the scratch directory, using the platform separator.</summary>
        public string Combine(string relativePath) =>
            System.IO.Path.Combine(Path, relativePath.Replace('/', System.IO.Path.DirectorySeparatorChar));

        public string CreateDirectory(string relativePath) => Directory.CreateDirectory(Combine(relativePath)).FullName;

        public string WriteFile(string relativePath, byte[] content)
        {
            var fullPath = Combine(relativePath);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
            File.WriteAllBytes(fullPath, content);
            return fullPath;
        }

        public string WriteFile(string relativePath, string content) =>
            WriteFile(relativePath, System.Text.Encoding.UTF8.GetBytes(content));

        /// <summary>
        /// Creates a link to a directory that the scanner must not follow: an NTFS junction on Windows
        /// (needs no admin rights, unlike symbolic links), a symbolic link elsewhere.
        /// </summary>
        public string CreateDirectoryLink(string relativeLinkPath, string targetPath)
        {
            var linkPath = Combine(relativeLinkPath);

            if (OperatingSystem.IsWindows())
            {
                using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{linkPath}\" \"{targetPath}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                })!;
                process.WaitForExit();

                if (process.ExitCode != 0)
                    throw new InvalidOperationException($"mklink failed: {process.StandardError.ReadToEnd()}");
            }
            else
            {
                Directory.CreateSymbolicLink(linkPath, targetPath);
            }

            _links.Add(linkPath);
            return linkPath;
        }

        /// <summary>Creates a symbolic link to a file (Linux and macOS; Windows needs developer mode for it).</summary>
        public string CreateFileLink(string relativeLinkPath, string targetPath)
        {
            var linkPath = Combine(relativeLinkPath);
            File.CreateSymbolicLink(linkPath, targetPath);
            return linkPath;
        }

        public void Dispose()
        {
            try
            {
                // Remove directory links first: a non-recursive delete removes the link itself, never its target.
                foreach (var link in _links)
                {
                    Directory.Delete(link, recursive: false);
                }

                Directory.Delete(Path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best effort; %TEMP% is cleaned eventually.
            }
        }

        private readonly List<string> _links = new();
    }

    /// <summary>Records reports synchronously (unlike <c>Progress&lt;T&gt;</c>, which posts them).</summary>
    internal sealed class RecordingProgress<T> : IProgress<T>
    {
        private readonly List<T> _reports = new();

        public IReadOnlyList<T> Reports
        {
            get { lock (_reports) return _reports.ToList(); }
        }

        public void Report(T value)
        {
            lock (_reports) _reports.Add(value);
        }
    }
}
