using Microsoft.Win32;

namespace ChargeGuard.App.Platform;

/// <summary>
/// Makes ChargeGuard's icon visible on the taskbar (next to Wi-Fi) instead of in the hidden-icons overflow.
/// Windows 11: HKCU\Control Panel\NotifyIconSettings\{id}\IsPromoted = 1, applied live.
/// Windows 10: the IconStreams value under TrayNotify holds one 1640-byte record per icon after a 20-byte
/// header; the record starts with the exe path (UTF-16, ROT13) and byte 528 is 0 = default, 1 = hide, 2 = show.
/// Explorer keeps that value in memory and rewrites it, so it is edited only while Explorer is stopped.
/// Windows creates the entry the first time it sees the icon, so this can only work from the second start on.
/// </summary>
internal static class TrayIconPin
{
    private const string Win11Key = @"Control Panel\NotifyIconSettings";
    private const string Win10Key = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\TrayNotify";
    private const int Header = 20, Record = 1640, PathBytes = 528, VisibilityOffset = 528;

    public static bool IsWindows11 => Environment.OSVersion.Version.Build >= 22000;

    private static string ExeName => Path.GetFileName(Environment.ProcessPath ?? "ChargeGuard.exe");

    /// <summary>Windows 11. Returns true once all <paramref name="expectedIcons"/> of our entries exist (and are now promoted).</summary>
    public static bool PromoteWin11(int expectedIcons)
    {
        using var root = Registry.CurrentUser.OpenSubKey(Win11Key);
        if (root is null) return false;
        int found = 0;
        foreach (var name in root.GetSubKeyNames())
        {
            using var k = Registry.CurrentUser.OpenSubKey($@"{Win11Key}\{name}", writable: true);
            if (k?.GetValue("ExecutablePath") is not string path || !IsOurs(path)) continue;
            found++;
            if (k.GetValue("IsPromoted") is int v && v == 1) continue;
            k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
            Log.Write("tray icon promoted (Windows 11)");
        }
        return found >= expectedIcons;
    }

    /// <summary>
    /// Windows 10: null = not all of our icons have an entry yet, true = all shown,
    /// false = needs the Explorer-stopped edit.
    /// </summary>
    public static bool? Win10State(int expectedIcons)
    {
        var data = ReadStreams();
        if (data is null) return null;
        var mine = OurRecords(data).ToList();
        if (mine.Count < expectedIcons) return null;
        return mine.All(o => data[o + VisibilityOffset] == 2);
    }

    /// <summary>Windows 10, call only while Explorer is stopped. Returns true if our entry is now set to show.</summary>
    public static bool PinWin10()
    {
        var data = ReadStreams();
        if (data is null) return false;
        var mine = OurRecords(data).ToList();
        if (mine.Count == 0) return false;
        foreach (var o in mine) data[o + VisibilityOffset] = 2;
        using var k = Registry.CurrentUser.CreateSubKey(Win10Key, writable: true);
        k.SetValue("IconStreams", data, RegistryValueKind.Binary);
        Log.Write($"tray icon set to always show (Windows 10, {mine.Count} entries)");
        return true;
    }

    private static byte[]? ReadStreams()
    {
        using var k = Registry.CurrentUser.OpenSubKey(Win10Key);
        return k?.GetValue("IconStreams") as byte[];
    }

    private static IEnumerable<int> OurRecords(byte[] data)
    {
        for (int o = Header; o + Record <= data.Length; o += Record)
        {
            var raw = System.Text.Encoding.Unicode.GetString(data, o, PathBytes);
            int end = raw.IndexOf('\0');
            if (IsOurs(Rot13(end >= 0 ? raw[..end] : raw))) yield return o;
        }
    }

    private static bool IsOurs(string path) =>
        path.EndsWith(@"\" + ExeName, StringComparison.OrdinalIgnoreCase) &&
        path.Contains("ChargeGuard", StringComparison.OrdinalIgnoreCase);

    internal static string Rot13(string s) => string.Create(s.Length, s, (span, src) =>
    {
        for (int i = 0; i < src.Length; i++)
        {
            char c = src[i];
            span[i] = c switch
            {
                >= 'a' and <= 'z' => (char)('a' + (c - 'a' + 13) % 26),
                >= 'A' and <= 'Z' => (char)('A' + (c - 'A' + 13) % 26),
                _ => c,
            };
        }
    });
}
