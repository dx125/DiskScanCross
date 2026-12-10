namespace DiskScanCross.Core.AnalyzeService
{
    /// <summary>
    /// Recognizes cloud-files placeholders (OneDrive Files On-Demand and other cloud sync providers).
    /// These attributes exist on Windows only; the scanner does not call this on other systems.
    /// </summary>
    public static class CloudFiles
    {
        // Win32 attributes that have no member in the FileAttributes enum.
        private const FileAttributes RecallOnOpen = (FileAttributes)0x0004_0000;
        private const FileAttributes RecallOnDataAccess = (FileAttributes)0x0040_0000;

        /// <summary>
        /// True when the file's content is not stored locally: it occupies no local disk space,
        /// and opening it for reading would download it from the cloud.
        /// </summary>
        public static bool IsCloudOnly(FileAttributes attributes) =>
            (attributes & (RecallOnDataAccess | RecallOnOpen | FileAttributes.Offline)) != 0;

        /// <summary>Same as <see cref="IsCloudOnly(FileAttributes)"/> on Windows; always false elsewhere.</summary>
        public static bool IsCloudOnlyOnThisSystem(FileAttributes attributes) =>
            OperatingSystem.IsWindows() && IsCloudOnly(attributes);
    }
}
