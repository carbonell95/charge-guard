using ChargeGuard.App.Backends;
using ChargeGuard.App.Platform;
using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>Non-interactive commands used by the installer/uninstaller.</summary>
internal static class CommandLine
{
    /// <summary>
    /// --restore-defaults: put every controllable backend back to factory charging (Apple BCLM=100,
    /// ASUS limit 100, Dell Standard), remove the autostart task and show Windows' battery icon again. Run by the uninstaller as admin.
    /// </summary>
    public static int RestoreDefaults()
    {
        var settings = SettingsStore.Load();
        // The Apple SMC backend only writes if the user had enabled SMC writes, i.e. only if ChargeGuard ever wrote there.
        foreach (var b in BackendSelector.CreateAll(settings))
        {
            try
            {
                if (b.Probe().Available)
                {
                    b.RestoreDefaults();
                    Log.Write($"restore-defaults: {b.Id} restored");
                }
            }
            catch (Exception e) { Log.Write($"restore-defaults: {b.Id} failed: {e.Message}"); }
            finally { b.Dispose(); }
        }
        try { AutoStart.Set(false); } catch { }
        try { SystemBatteryIcon.SetHidden(false); } catch { }
        return 0;
    }
}
