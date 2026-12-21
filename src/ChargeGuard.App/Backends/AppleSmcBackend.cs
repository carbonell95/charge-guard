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
internal sealed class AppleSmcBackend : IChargeBackend, IBatteryGauge, IResumeEmulation
{
    private static readonly string[] InterestingKeys =
        ["BCLM", "BFCL", "CH0B", "CH0C", "CH0I", "CH0J", "CH0K", "CHBI", "CHLC", "BNum", "BSIn", "B0RM", "B0FC", "B0CT", "BRSC"];

    private readonly ChargeSettings _settings;
    private ISmcTransport? _transport;
    private AppleSmc? _smc;
    private bool _hasBclm, _hasCh0B, _hasCh0C, _hasCh0I;

    public AppleSmcBackend(ChargeSettings settings) => _settings = settings;

    public string Id => "apple-smc";
    public string DisplayName => "Apple SMC (Boot Camp, experimental)";
    public BackendCapabilities Capabilities { get; private set; }

    public ProbeResult Probe()
    {
        Capabilities = BackendCapabilities.None;
        if (!Platform.MachineInfo.IsApple)
            return ProbeResult.No("Not an Apple computer.", "Manufacturer: " + Platform.MachineInfo.Describe());

        if (!Platform.Admin.IsElevated)
            return ProbeResult.No("Apple Mac detected. Restart ChargeGuard as administrator to probe the SMC.");

        // Prefer PawnIO (signed, works with Windows 11 security defaults); fall back to InpOut.
        string pawnReason = "", inpoutReason = "";
        if (_transport is null)
        {
            _transport = PawnIoSmcTransport.TryOpen(out pawnReason);
            if (_transport is null)
            {
                var io = InpOutPortIo.TryOpen(out inpoutReason);
                if (io is not null) _transport = new PortSmcTransport(io);
            }
        }
        if (_transport is null)
            return ProbeResult.No("Apple Mac detected, but no SMC driver is available.",
                "PawnIO: " + pawnReason, "InpOut: " + inpoutReason, "See docs/APPLE-SMC.md.");

        _smc = new AppleSmc(_transport);
        if (!_smc.TryReadKeyCount(out uint count))
            return ProbeResult.No("No answer from the SMC on ports 0x300/0x304 (T2 Macs block this).");

        var details = new List<string> { $"SMC answered, {count} keys, via {_smc.TransportName}." };
        if (pawnReason.Length > 0) details.Add("PawnIO not used: " + pawnReason);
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

        // BCLM is only a stop level, but moving it gives a real resume level too (see Update).
        if (_hasBclm) Capabilities |= BackendCapabilities.FirmwareStopThreshold | BackendCapabilities.FirmwareStartThreshold;
        else Capabilities |= BackendCapabilities.ChargeInhibit;
        if (_hasCh0I) Capabilities |= BackendCapabilities.ForceDischarge;
        return ProbeResult.Yes(_hasBclm ? "BCLM found: firmware limit." : "CH0B/CH0C found: software hysteresis.", [.. details]);
    }

    public uint KeyCount => _smc is not null && _smc.TryReadKeyCount(out uint c) ? c : 0;

    /// <summary>Full key dump for the diagnostics report (read-only).</summary>
    public IEnumerable<string> DumpAllKeys()
    {
        if (_smc is null || !_smc.TryReadKeyCount(out uint count)) yield break;
        for (uint i = 0; i < count; i++)
        {
            // The SMC occasionally answers busy; retry a few times before reporting a gap.
            string? key = null;
            for (int t = 0; t < 3 && key is null; t++) key = _smc.KeyAt(i);
            if (key is null) { yield return $"#{i}: read error"; continue; }
            AppleSmc.KeyInfo? info = null;
            for (int t = 0; t < 3 && info is null; t++) info = _smc.Info(key);
            yield return info is null ? key : $"{key}  {info.Type,-4} len={info.Length} flags=0x{info.Flags:X2}";
        }
    }

    private int _stop = 100, _resume = 95;
    private int? _bclm;

    public void ApplyThresholds(int stopAt, int resumeAt)
    {
        if (!_hasBclm) return;
        _stop = Math.Clamp(stopAt, 20, 100);
        _resume = Math.Clamp(Math.Min(resumeAt, _stop), 20, 100);
        _bclm = _smc?.ReadKey("BCLM") is { Length: 1 } b ? b[0] : null;
        // New levels: charge up to the stop level; Update() lowers BCLM to the resume level once it is reached.
        SetBclm(_stop);
    }

    /// <summary>
    /// Emulated resume level. The SMC only has a charge maximum (BCLM), and resumes charging as soon as the
    /// battery is below it. So once the battery reaches the stop level, BCLM is lowered to the resume level
    /// (charging stays off while the battery is between the two), and raised back to the stop level once the
    /// battery has dropped to the resume level. Writes happen only at those two moments.
    /// </summary>
    public void Update(BatterySnapshot snap)
    {
        if (!_hasBclm || !_settings.AllowExperimentalSmcWrites || snap.Percent is not int level || _resume >= _stop) return;
        if (level >= _stop && _bclm != _resume) SetBclm(_resume);
        else if (level <= _resume && _bclm != _stop) SetBclm(_stop);
    }

    private void SetBclm(int value)
    {
        if (_bclm == value) return;
        Write("BCLM", (byte)value);
        _bclm = value;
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
        if (_hasBclm) { Write("BCLM", 100); _bclm = 100; }
    }

    private void Write(string key, byte value)
    {
        if (_smc is null || !_settings.AllowExperimentalSmcWrites) return;
        bool ok = _smc.WriteKey(key, [value]);
        var check = _smc.ReadKey(key);
        Platform.Log.Write($"SMC write {key}=0x{value:X2} {(ok ? "ok" : "FAILED")}, read back {Hex(check)}");
    }

    /// <summary>
    /// The SMC's own state of charge (BRSC). This is the value BCLM is compared against, so showing it keeps
    /// the displayed percentage and the limit in agreement. Boot Camp's battery driver reports a different
    /// number to Windows (several points lower on a MacBookPro8,1). Falls back to remaining / full capacity.
    /// </summary>
    public int? ReadGaugePercent()
    {
        if (_smc is null) return null;
        try
        {
            if (ReadU16("BRSC") is int rsc && rsc is > 0 and <= 100) return rsc;
            if (ReadU16("B0RM") is int rm && ReadU16("B0FC") is int fc && fc > 0 && rm <= fc)
                return (int)Math.Round(rm * 100.0 / fc);
        }
        catch (Exception e) { Platform.Log.Write("SMC gauge read failed: " + e.Message); }
        return null;
    }

    private int? ReadU16(string key)
    {
        var b = _smc?.ReadKey(key);
        return b is { Length: 2 } ? (b[0] << 8) | b[1] : null; // SMC integers are big-endian
    }

    private static string Hex(byte[]? b) => b is null ? "?" : Convert.ToHexString(b);

    public void Dispose() => _transport?.Dispose();
}
