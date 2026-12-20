using System.Runtime.InteropServices;

namespace ChargeGuard.App.Backends;

/// <summary>
/// SMC access through PawnIO (pawnio.eu), the signed driver used by LibreHardwareMonitor, FanControl and
/// others. It works with Memory Integrity and the vulnerable-driver blocklist on (Windows 11 defaults).
///
/// PawnIO only runs modules signed by its author. ChargeGuard ships the source of the AppleSmcIo module
/// (pawnio/AppleSmcIo.p); once a signed build exists it is loaded from "AppleSmcIo.bin" next to
/// ChargeGuard.exe. ChargeGuard talks to PawnIO only through PawnIOLib / the device IOCTL interface.
/// </summary>
internal sealed class PawnIoSmcTransport : ISmcTransport
{
    private const string ModuleFile = "AppleSmcIo.bin";

    [DllImport("PawnIOLib.dll", ExactSpelling = true)] private static extern int pawnio_open(out IntPtr handle);
    [DllImport("PawnIOLib.dll", ExactSpelling = true)] private static extern int pawnio_load(IntPtr handle, byte[] blob, UIntPtr size);
    [DllImport("PawnIOLib.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
    private static extern int pawnio_execute(IntPtr handle, string name, ulong[] input, UIntPtr inSize, ulong[] output, UIntPtr outSize, out UIntPtr returned);
    [DllImport("PawnIOLib.dll", ExactSpelling = true)] private static extern int pawnio_close(IntPtr handle);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetDllDirectory(string path);

    private IntPtr _handle;
    private readonly object _gate = new();

    private PawnIoSmcTransport(IntPtr handle) => _handle = handle;

    public string Name => "PawnIO (AppleSmcIo module)";

    /// <summary>Where PawnIO's installer puts PawnIOLib.dll.</summary>
    public static string? FindPawnIoDir()
    {
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string dir = Path.Combine(pf, "PawnIO");
        return File.Exists(Path.Combine(dir, "PawnIOLib.dll")) ? dir : null;
    }

    public static string ModulePath => Path.Combine(AppContext.BaseDirectory, ModuleFile);

    public static PawnIoSmcTransport? TryOpen(out string reason)
    {
        string? dir = FindPawnIoDir();
        if (dir is null) { reason = "PawnIO is not installed (pawnio.eu)."; return null; }
        if (!File.Exists(ModulePath)) { reason = $"PawnIO is installed, but the signed {ModuleFile} module is not available yet."; return null; }
        try
        {
            SetDllDirectory(dir);
            int hr = pawnio_open(out var h);
            if (hr < 0) { reason = $"pawnio_open failed (0x{hr:X8}). Run as administrator."; return null; }
            byte[] blob = File.ReadAllBytes(ModulePath);
            hr = pawnio_load(h, blob, (UIntPtr)blob.Length);
            if (hr < 0)
            {
                pawnio_close(h);
                reason = $"PawnIO refused the AppleSmcIo module (0x{hr:X8}): not signed, or no Apple SMC found.";
                return null;
            }
            reason = "";
            return new PawnIoSmcTransport(h);
        }
        catch (Exception e) { reason = "PawnIO error: " + e.Message; return null; }
    }

    private static ulong Pack(byte[] four) => (ulong)(four[0] | four[1] << 8 | four[2] << 16 | (uint)four[3] << 24);

    public bool Read(byte cmd, byte[] arg, byte[] buffer)
    {
        if (buffer.Length is < 1 or > 32) return false;
        var input = new ulong[] { cmd, Pack(arg), (ulong)buffer.Length };
        var output = new ulong[32];
        lock (_gate)
        {
            int hr = pawnio_execute(_handle, "ioctl_smc_read", input, (UIntPtr)input.Length, output, (UIntPtr)output.Length, out _);
            if (hr < 0) return false;
        }
        for (int i = 0; i < buffer.Length; i++) buffer[i] = (byte)output[i];
        return true;
    }

    public bool Write(byte[] key, byte[] value)
    {
        if (value.Length is < 1 or > 32) return false;
        var input = new ulong[34];
        input[0] = Pack(key);
        input[1] = (ulong)value.Length;
        for (int i = 0; i < value.Length; i++) input[2 + i] = value[i];
        lock (_gate)
        {
            int hr = pawnio_execute(_handle, "ioctl_smc_write", input, (UIntPtr)input.Length, Array.Empty<ulong>(), UIntPtr.Zero, out _);
            return hr >= 0;
        }
    }

    public void Dispose()
    {
        if (_handle != IntPtr.Zero) { pawnio_close(_handle); _handle = IntPtr.Zero; }
    }
}
