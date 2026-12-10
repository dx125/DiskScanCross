namespace DiskScanCross.Web
{
    /// <summary>The single-page UI, embedded in the assembly so the app runs from any working directory.</summary>
    internal static class Ui
    {
        public static readonly string IndexHtml = Load();

        private static string Load()
        {
            using var stream = typeof(Ui).Assembly.GetManifestResourceStream("index.html")
                ?? throw new InvalidOperationException("index.html is not embedded in the assembly.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
