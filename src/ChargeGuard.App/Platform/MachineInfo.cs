using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ChargeGuard.App.Platform;

/// <summary>
/// Identifies the computer maker. Boot Camp Macs often leave the usual registry values empty, so the
/// SMBIOS "System Information" table is read directly, with registry and Boot Camp fallbacks.
/// </summary>
internal static class MachineInfo
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(uint provider, uint id, byte[]? buffer, uint size);

    private const uint Rsmb = 0x52534D42; // 'RSMB'

    private static (string vendor, string product, string source)? _cached;

    public static (string Vendor, string Product, string Source) Get()
    {
        if (_cached is { } c) return c;
        var r = FromSmbios() ?? FromRegistry() ?? FromBootCamp() ?? ("unknown", "", "none");
        _cached = r;
        return r;
    }

    public static string Describe()
    {
        var (v, p, s) = Get();
        return p.Length > 0 ? $"{v} / {p} (from {s})" : $"{v} (from {s})";
    }

    public static bool IsLenovo => Get().Vendor.StartsWith("LENOVO", StringComparison.OrdinalIgnoreCase);
    public static bool IsHp => Get().Vendor is var v && (v.Equals("HP", StringComparison.OrdinalIgnoreCase) || v.StartsWith("HP ", StringComparison.OrdinalIgnoreCase) || v.StartsWith("Hewlett", StringComparison.OrdinalIgnoreCase));
    public static bool IsApple => Get().Vendor.StartsWith("Apple", StringComparison.OrdinalIgnoreCase);
    public static bool IsDell => Get().Vendor.StartsWith("Dell", StringComparison.OrdinalIgnoreCase);

    private static (string, string, string)? FromSmbios()
    {
        try
        {
            uint size = GetSystemFirmwareTable(Rsmb, 0, null, 0);
            if (size == 0) return null;
            var buf = new byte[size];
            if (GetSystemFirmwareTable(Rsmb, 0, buf, size) == 0) return null;
            // RawSMBIOSData header: 8 bytes, then the structure table.
            int pos = 8;
            while (pos + 4 < buf.Length)
            {
                byte type = buf[pos], len = buf[pos + 1];
                if (len < 4) break;
                int strings = pos + len;
                var list = new List<string>();
                int next;
                if (strings + 1 >= buf.Length) break;
                if (buf[strings] == 0)
                {
                    next = strings + 2; // no strings: section is just a double NUL
                }
                else
                {
                    int i = strings;
                    while (i < buf.Length && buf[i] != 0)
                    {
                        int start = i;
                        while (i < buf.Length && buf[i] != 0) i++;
                        list.Add(Encoding.ASCII.GetString(buf, start, i - start));
                        i++; // past this string's NUL
                    }
                    next = i + 1; // past the terminating NUL
                }
                if (type == 1 && len >= 6) // System Information
                {
                    string S(int idx) => idx > 0 && idx <= list.Count ? list[idx - 1].Trim() : "";
                    string vendor = S(buf[pos + 4]), product = S(buf[pos + 5]);
                    if (vendor.Length > 0) return (vendor, product, "SMBIOS");
                }
                if (type == 127) break;
                pos = next;
            }
        }
        catch { }
        return null;
    }

    private static (string, string, string)? FromRegistry()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            var v = (k?.GetValue("SystemManufacturer") as string)?.Trim();
            var p = (k?.GetValue("SystemProductName") as string)?.Trim() ?? "";
            if (!string.IsNullOrEmpty(v)) return (v, p, "registry");
        }
        catch { }
        return null;
    }

    private static (string, string, string)? FromBootCamp()
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (Directory.Exists(Path.Combine(pf, "Boot Camp")) ||
            Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Apple Inc.\Boot Camp") is not null)
            return ("Apple Inc.", "", "Boot Camp installed");
        return null;
    }
}
