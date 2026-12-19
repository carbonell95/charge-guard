using System.Runtime.InteropServices;

namespace ChargeGuard.App.Backends;

/// <summary>Raw x86 I/O port access. Windows does not allow this from user mode, so a kernel driver is needed.</summary>
internal interface IPortIo : IDisposable
{
    byte In(ushort port);
    void Out(ushort port, byte value);
}

/// <summary>
/// Port I/O through InpOut32/x64 (highrez.co.uk). ChargeGuard does not ship the DLL: the user puts
/// inpoutx64.dll next to ChargeGuard.exe and runs as administrator; the DLL installs its driver on first use.
/// See docs/APPLE-SMC.md for the security implications.
/// </summary>
internal sealed class InpOutPortIo : IPortIo
{
    private const string Dll = "inpoutx64.dll";

    [DllImport(Dll)] private static extern int IsInpOutDriverOpen();
    [DllImport(Dll)] private static extern short Inp32(short port);
    [DllImport(Dll)] private static extern void Out32(short port, short data);

    private InpOutPortIo() { }

    /// <summary>Returns null with a reason when the driver cannot be used.</summary>
    public static InpOutPortIo? TryOpen(out string reason)
    {
        string path = Path.Combine(AppContext.BaseDirectory, Dll);
        if (!File.Exists(path)) { reason = $"{Dll} not found next to ChargeGuard.exe."; return null; }
        try
        {
            if (IsInpOutDriverOpen() == 0)
            {
                reason = "InpOut driver could not be opened (run as administrator; the driver may be blocked by Windows' vulnerable-driver blocklist or Memory Integrity).";
                return null;
            }
        }
        catch (Exception e) { reason = "Loading InpOut failed: " + e.Message; return null; }
        reason = "";
        return new InpOutPortIo();
    }

    public byte In(ushort port) => (byte)Inp32(unchecked((short)port));
    public void Out(ushort port, byte value) => Out32(unchecked((short)port), value);
    public void Dispose() { }
}
