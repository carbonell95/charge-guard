using System.Diagnostics;
using Microsoft.Win32;

namespace ChargeGuard.App.Platform;

/// <summary>
/// Hides or shows Windows' own battery icon in the notification area through the per-user policy value
/// HKCU\Software\Microsoft\Windows\CurrentVersion\Policies\Explorer\HideSCAPower (1 = hidden).
/// Explorer only reads it at start-up, so changing it restarts Explorer (the taskbar blinks for a moment).
/// Works on Windows 10; Windows 11 shows battery status inside Quick Settings and may ignore the value.
/// </summary>
internal static class SystemBatteryIcon
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Policies\Explorer";
    private const string ValueName = "HideSCAPower";

    public static bool IsHidden
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(KeyPath);
            return k?.GetValue(ValueName) is int v && v != 0;
        }
    }

    /// <summary>Sets the policy and restarts Explorer if the value actually changed.</summary>
    public static void SetHidden(bool hidden)
    {
        if (IsHidden == hidden) return;
        if (WritePolicy(hidden)) RestartExplorer();
    }

    /// <summary>Writes the policy value only; Explorer picks it up at its next start.</summary>
    public static bool WritePolicy(bool hidden)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(KeyPath, writable: true);
            if (hidden) k.SetValue(ValueName, 1, RegistryValueKind.DWord);
            else k.DeleteValue(ValueName, throwOnMissingValue: false);
            Log.Write($"Windows battery icon {(hidden ? "hidden" : "shown")}");
            return true;
        }
        catch (Exception e) { Log.Write("battery icon policy failed: " + e.Message); return false; }
    }

    /// <summary>
    /// Stops Explorer, runs <paramref name="whileStopped"/> (for settings Explorer would overwrite while running),
    /// then waits for Windows to start it again, starting it ourselves if needed.
    /// </summary>
    public static void RestartExplorer(Action? whileStopped = null)
    {
        int session = Process.GetCurrentProcess().SessionId;
        foreach (var p in Process.GetProcessesByName("explorer").Where(p => p.SessionId == session))
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { }
        }
        try { whileStopped?.Invoke(); } catch (Exception e) { Log.Write("while Explorer stopped: " + e.Message); }
        // Windows normally restarts the shell by itself (Winlogon AutoRestartShell). Start it only if it did not.
        for (int i = 0; i < 20; i++)
        {
            Thread.Sleep(250);
            if (Process.GetProcessesByName("explorer").Any(p => p.SessionId == session)) return;
        }
        try { Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true }); }
        catch (Exception e) { Log.Write("explorer restart failed: " + e.Message); }
    }
}
