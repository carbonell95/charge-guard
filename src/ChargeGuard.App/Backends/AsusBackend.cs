using System.Runtime.InteropServices;
using ChargeGuard.Core;
using Microsoft.Win32.SafeHandles;

namespace ChargeGuard.App.Backends;

/// <summary>
/// ASUS laptops with the "ASUS System Control Interface" driver. The firmware keeps a charge
/// limit (device id 0x00120057), the same mechanism MyASUS and G-Helper use. Stop level only;
/// the firmware decides when to resume.
/// </summary>
internal sealed class AsusBackend : IChargeBackend
{
    private const uint ControlCode = 0x0022240C;
    private const uint Dsts = 0x53545344; // "DSTS" get
    private const uint Devs = 0x53564544; // "DEVS" set
    private const uint BatteryLimitDevice = 0x00120057;

    private SafeFileHandle? _handle;

    public string Id => "asus";
    public string DisplayName => "ASUS firmware charge limit";
    public BackendCapabilities Capabilities { get; private set; }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] inBuf, int inLen, byte[] outBuf, int outLen, out int returned, IntPtr ov);

    public ProbeResult Probe()
    {
        Capabilities = BackendCapabilities.None;
        _handle ??= CreateFile(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (_handle.IsInvalid)
        {
            _handle = null;
            return ProbeResult.No("ASUS ATKACPI device not found (not an ASUS laptop or driver missing).");
        }
        int current = Get(BatteryLimitDevice);
        if (current is <= 0 or > 100)
            return ProbeResult.No("ASUS device found but it does not report a battery limit.", $"raw value {current}");
        Capabilities = BackendCapabilities.FirmwareStopThreshold;
        return ProbeResult.Yes($"ASUS firmware limit available (currently {current} %).");
    }

    public void ApplyThresholds(int stopAt, int resumeAt)
    {
        int r = Set(BatteryLimitDevice, Math.Clamp(stopAt, 40, 100));
        Platform.Log.Write($"ASUS battery limit -> {stopAt} (result {r})");
    }

    public void Apply(ChargeDecision decision) { }
    public void SetForceDischarge(bool enabled) { }
    public void RestoreDefaults() { if (_handle is not null) Set(BatteryLimitDevice, 100); }

    private byte[] Call(uint method, uint device, uint? value)
    {
        var args = new byte[8];
        BitConverter.GetBytes(device).CopyTo(args, 0);
        if (value is not null) BitConverter.GetBytes(value.Value).CopyTo(args, 4);
        var buf = new byte[8 + args.Length];
        BitConverter.GetBytes(method).CopyTo(buf, 0);
        BitConverter.GetBytes((uint)args.Length).CopyTo(buf, 4);
        args.CopyTo(buf, 8);
        var outBuf = new byte[16];
        DeviceIoControl(_handle!, ControlCode, buf, buf.Length, outBuf, outBuf.Length, out _, IntPtr.Zero);
        return outBuf;
    }

    private int Get(uint device) => BitConverter.ToInt32(Call(Dsts, device, null), 0) - 65536;
    private int Set(uint device, int value) => BitConverter.ToInt32(Call(Devs, device, (uint)value), 0);

    public void Dispose() => _handle?.Dispose();
}
