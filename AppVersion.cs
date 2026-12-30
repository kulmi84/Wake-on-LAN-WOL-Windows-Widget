// Shown in the settings window. Keep in step with Version and InformationalVersion in
// WakeOnLanWidget.csproj; raise Build (DDMM.N) with every change.
static class AppVersion
{
    internal const string Version = "1.0.2";
    internal const string Build = "3012.4";
    internal const string Display = "Version " + Version + " \u00B7 Build " + Build;
}
