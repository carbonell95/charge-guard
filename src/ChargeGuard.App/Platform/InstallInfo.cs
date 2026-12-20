namespace ChargeGuard.App.Platform;

/// <summary>Tells the installed copy (Program Files, written by the installer) from the portable one.</summary>
internal static class InstallInfo
{
    /// <summary>The installer writes this empty file next to ChargeGuard.exe.</summary>
    private const string Marker = "installed.marker";

    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, Marker));
}
