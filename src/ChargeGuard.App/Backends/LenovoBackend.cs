using System.Buffers.Binary;
using System.Runtime.InteropServices;
using ChargeGuard.Core;
using Microsoft.Win32.SafeHandles;

namespace ChargeGuard.App.Backends;

/// <summary>
/// Lenovo IdeaPad / Legion / Yoga / LOQ with the "Lenovo Energy Management" driver (\\.\EnergyDrv): the
/// firmware "Conservation mode" that Lenovo Vantage and Legion Toolkit switch. It is on/off only: the
/// firmware holds the battery at a level Lenovo fixes per model (about 55-60 % on older IdeaPads, 80 % on
/// newer models). ChargeGuard turns it on for any limit below 100 % and off for 100 %.
/// ThinkPads use a different driver and are not covered (use Lenovo Vantage there).
/// </summary>
internal sealed class LenovoBackend : IChargeBackend
{
    private const uint IoctlChargeMode = 0x831020F8;
    private const uint CmdConservationOn = 0x3, CmdConservationOff = 0x5, CmdRapidOff = 0x8;

    private SafeFileHandle? _handle;

    public string Id => "lenovo";
    public string DisplayName => "Lenovo Conservation mode (experimental)";
    public BackendCapabilities Capabilities { get; private set; }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref uint inBuf, int inLen, out uint outBuf, int outLen, out int returned, IntPtr ov);

    public ProbeResult Probe()
    {
        Capabilities = BackendCapabilities.None;
        if (!Platform.MachineInfo.IsLenovo)
            return ProbeResult.No("Not a Lenovo computer.");
        // FILE_READ_DATA | FILE_WRITE_DATA, share read/write, OPEN_EXISTING
        _handle ??= CreateFile(@"\\.\EnergyDrv", 0x1 | 0x2, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
        if (_handle.IsInvalid)
        {
            _handle = null;
            return ProbeResult.No("Lenovo Energy Management driver not found (ThinkPads are not supported; use Lenovo Vantage).");
        }
        var state = ReadState();
        if (state is null) return ProbeResult.No("Lenovo driver found but it did not report the charge mode.");
        Capabilities = BackendCapabilities.FirmwareStopThreshold;
        return ProbeResult.Yes(
            $"Conservation mode is {(IsConservation(state.Value) ? "on" : "off")}. Lenovo fixes its level per model (about 60 % or 80 %).",
            $"raw state 0x{state.Value:X8}");
    }

    public void ApplyThresholds(int stopAt, int resumeAt) => SetConservation(stopAt < 100);
    public void Apply(ChargeDecision decision) { }
    public void SetForceDischarge(bool enabled) { }
    public void RestoreDefaults() { if (_handle is not null) SetConservation(false); }

    private void SetConservation(bool on)
    {
        var state = ReadState();
        if (state is null) return;
        if (IsConservation(state.Value) == on) return;
        if (on)
        {
            if (IsRapid(state.Value)) Send(CmdRapidOff); // conservation and rapid charge exclude each other
            Send(CmdConservationOn);
        }
        else Send(CmdConservationOff);
        Platform.Log.Write($"Lenovo conservation mode -> {(on ? "on" : "off")}, state now 0x{ReadState() ?? 0:X8}");
    }

    // State bits (after byte swap): 29 = conservation, 17 = charging normally, 26 = rapid charge.
    private static bool IsConservation(uint s) => (s & (1u << 29)) != 0;
    private static bool IsRapid(uint s) => (s & (1u << 17)) != 0 && (s & (1u << 26)) != 0;

    private uint? ReadState()
    {
        uint q = 0xFF;
        return _handle is not null && DeviceIoControl(_handle, IoctlChargeMode, ref q, 4, out uint r, 4, out _, IntPtr.Zero)
            ? BinaryPrimitives.ReverseEndianness(r)
            : null;
    }

    private void Send(uint cmd)
    {
        if (_handle is null) return;
        if (!DeviceIoControl(_handle, IoctlChargeMode, ref cmd, 4, out _, 4, out _, IntPtr.Zero))
            Platform.Log.Write($"Lenovo command 0x{cmd:X} failed, error {Marshal.GetLastWin32Error()}");
    }

    public void Dispose() => _handle?.Dispose();
}
