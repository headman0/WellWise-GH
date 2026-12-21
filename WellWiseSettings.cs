namespace WellWise
{
    using GameHelper.Plugin;

    /// <summary>
    ///     Persisted WellWise settings (config/settings.txt in the plugin directory).
    /// </summary>
    public sealed class WellWiseSettings : IPSettings
    {
        public bool Enable = true;
        public bool ShowOptionText = false;
        public bool ShowAreaDebugOverlay = false;
        public bool DebugMode = false;
        public bool RecordDiagnosticScan = false;

        public string LastStatus = string.Empty;
        public string LastContext = string.Empty;
        public string LastOptions = string.Empty;
        public string LastDiagnosticCapture = string.Empty;
    }
}
