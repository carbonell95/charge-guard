using System.Text;
using ChargeGuard.Core;

namespace ChargeGuard.App.Backends;

/// <summary>
/// Apple Intel Macs running Windows through Boot Camp.
///
/// Keys used by macOS tools (AlDente, batt, bclm) on Intel Macs:
///   BCLM (ui8)  battery charge level max: firmware limit, e.g. 80. Present on most ~2013+ Macs.
///   CH0B, CH0C  charge inhibit: 0x02 = hold charging, 0x00 = allow.
///   CH0I        adapter disable: 0x01 = run from battery although plugged in, 0x00 = normal.
///
/// Which of these exist on a given SMC is not documented by Apple, so the backend probes for each
/// key and only claims the capabilities it actually found. It never writes unless the user turned on
/// AllowExperimentalSmcWrites.
/// </summary>
internal sealed class AppleSmcBackend : IChargeBackend
{
    private static readonly string[] InterestingKeys =
        ["BCLM", "BFCL", "CH0B", "CH0C", "CH0I", "CH0J", "CH0K", "CHBI", "CHLC", "BNum", "BSIn", "B0RM", "B0FC", "B0CT", "BRSC"];

    private readonly ChargeSettings _settings;
    private IPortIo? _io;
    private AppleSmc? _smc;
    private bool _hasBclm, _hasCh0B, _hasCh0C, _hasCh0I;

    public AppleSmcBackend(ChargeSettings settings) => _settings = settings;

    public string Id => "apple-smc";
    public string DisplayName => "Apple SMC (Boot Camp, experimental)";
    public BackendCapabilities Capabilities { get; private set; }

    public ProbeResult Probe()
    {
        Capabilities = BackendCapabilities.None;
        if (!IsAppleHardware(out string vendor))
            return ProbeResult.No("Not an Apple computer.", "Manufacturer: " + vendor);

        if (!Platform.Admin.IsElevated)
            return ProbeResult.No("Apple Mac detected. Restart ChargeGuard as administrator to probe the SMC.");

        string reason = "";
        _io ??= InpOutPortIo.TryOpen(out reason);
        if (_io is null)
            return ProbeResult.No("Apple Mac detected, but no port-I/O driver is available.", reason,
                "See docs/APPLE-SMC.md for how to enable it.");

        _smc = new AppleSmc(_io);
        if (!_smc.TryReadKeyCount(out uint count))
            return ProbeResult.No("No answer from the SMC on ports 0x300/0x304 (T2 Macs block this).");

        var details = new List<string> { $"SMC answered, {count} keys." };
        foreach (var k in InterestingKeys)
        {
            var info = _smc.Info(k);
            if (info is null) { details.Add($"{k}: missing"); continue; }
            var val = _smc.ReadKey(k);
            details.Add($"{k}: type '{info.Type}', {info.Length} bytes, flags 0x{info.Flags:X2}, value {Hex(val)}");
        }
        _hasBclm = _smc.Info("BCLM") is not null;
        _hasCh0B = _smc.Info("CH0B") is not null;
        _hasCh0C = _smc.Info("CH0C") is not null;
        _hasCh0I = _smc.Info("CH0I") is not null;

        if (!_hasBclm && !_hasCh0B && !_hasCh0C)
            return ProbeResult.No("The SMC has no known charge-control key on this Mac. Use the manual mode.", [.. details]);

        if (!_settings.AllowExperimentalSmcWrites)
            return ProbeResult.No("Charge-control keys found, but SMC writes are off. Turn on 'Allow experimental SMC writes' to test them.", [.. details]);

        if (_hasBclm) Capabilities |= BackendCapabilities.FirmwareStopThreshold;
        else Capabilities |= BackendCapabilities.ChargeInhibit;
        if (_hasCh0I) Capabilities |= BackendCapabilities.ForceDischarge;
        return ProbeResult.Yes(_hasBclm ? "BCLM found: firmware limit." : "CH0B/CH0C found: software hysteresis.", [.. details]);
    }

    /// <summary>Full key dump for the diagnostics report (read-only).</summary>
    public IEnumerable<string> DumpAllKeys()
    {
        if (_smc is null || !_smc.TryReadKeyCount(out uint count)) yield break;
        for (uint i = 0; i < count; i++)
        {
            var key = _smc.KeyAt(i);
            if (key is null) { yield return $"#{i}: read error"; continue; }
            var info = _smc.Info(key);
            yield return info is null ? key : $"{key}  {info.Type,-4} len={info.Length} flags=0x{info.Flags:X2}";
        }
    }

    public void ApplyThresholds(int stopAt, int resumeAt)
    {
        if (!_hasBclm) return;
        Write("BCLM", (byte)Math.Clamp(stopAt, 20, 100));
        // On Intel Macs BCLM alone may not stop charging until CH0B is also used; keep it allowed and let firmware decide.
    }

    public void Apply(ChargeDecision decision)
    {
        byte v = decision == ChargeDecision.Inhibit ? (byte)0x02 : (byte)0x00;
        if (_hasCh0B) Write("CH0B", v);
        if (_hasCh0C) Write("CH0C", v);
    }

    public void SetForceDischarge(bool enabled)
    {
        if (_hasCh0I) Write("CH0I", enabled ? (byte)0x01 : (byte)0x00);
    }

    public void RestoreDefaults()
    {
        if (_smc is null || !_settings.AllowExperimentalSmcWrites) return;
        if (_hasCh0I) Write("CH0I", 0x00);
        if (_hasCh0B) Write("CH0B", 0x00);
        if (_hasCh0C) Write("CH0C", 0x00);
        if (_hasBclm) Write("BCLM", 100);
    }

    private void Write(string key, byte value)
    {
        if (_smc is null || !_settings.AllowExperimentalSmcWrites) return;
        bool ok = _smc.WriteKey(key, [value]);
        var check = _smc.ReadKey(key);
        Platform.Log.Write($"SMC write {key}=0x{value:X2} {(ok ? "ok" : "FAILED")}, read back {Hex(check)}");
    }

    private static string Hex(byte[]? b) => b is null ? "?" : Convert.ToHexString(b);

    internal static bool IsAppleHardware(out string vendor)
    {
        vendor = "unknown";
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS");
            vendor = (key?.GetValue("SystemManufacturer") as string ?? "unknown").Trim();
            string product = key?.GetValue("SystemProductName") as string ?? "";
            if (product.Length > 0) vendor += $" / {product}";
        }
        catch { }
        return vendor.StartsWith("Apple", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose() => _io?.Dispose();
}
