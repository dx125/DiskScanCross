namespace DiskScanCross.Core.Reporting
{
    /// <summary>Invokes the callback synchronously on the reporting thread (unlike <see cref="Progress{T}"/>, which posts).</summary>
    public sealed class RelayProgress<T> : IProgress<T>
    {
        private readonly Action<T> _report;

        public RelayProgress(Action<T> report) => _report = report;

        public void Report(T value) => _report(value);
    }
}
