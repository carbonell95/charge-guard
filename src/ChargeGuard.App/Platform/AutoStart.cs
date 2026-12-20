using System.Diagnostics;
using Microsoft.Win32;

namespace ChargeGuard.App.Platform;

/// <summary>
/// Start with Windows. When ChargeGuard runs as administrator it registers a Task Scheduler task
/// with highest privileges, so it starts elevated at logon without a UAC prompt (needed for the
/// Apple SMC and Dell backends). Otherwise it falls back to the per-user Run key.
/// </summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string TaskName = "ChargeGuard";

    public static bool IsEnabled => TaskExists() || RunValueExists();

    public static void Set(bool enabled)
    {
        RemoveRunValue();
        if (Admin.IsElevated) DeleteTask();
        if (!enabled) return;

        string exe = Environment.ProcessPath!;
        if (Admin.IsElevated)
        {
            var (code, output) = Schtasks($"/Create /TN \"{TaskName}\" /TR \"\\\"{exe}\\\"\" /SC ONLOGON /RL HIGHEST /F");
            Log.Write($"autostart task -> {code} {output.Trim()}");
            if (code == 0) return;
        }
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        k.SetValue(TaskName, $"\"{exe}\"");
    }

    public static void DeleteTask() => Schtasks($"/Delete /TN \"{TaskName}\" /F");

    private static bool TaskExists() => Schtasks($"/Query /TN \"{TaskName}\"").code == 0;

    private static bool RunValueExists()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(TaskName) is string;
    }

    private static void RemoveRunValue()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        k?.DeleteValue(TaskName, false);
    }

    private static (int code, string output) Schtasks(string args)
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using var p = Process.Start(psi)!;
            string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
            p.WaitForExit(10000);
            return (p.ExitCode, o);
        }
        catch (Exception e) { return (-1, e.Message); }
    }
}
