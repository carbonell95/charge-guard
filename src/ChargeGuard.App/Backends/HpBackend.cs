using System.Management;
using ChargeGuard.Core;

namespace ChargeGuard.App.Backends;

/// <summary>
/// HP laptops whose BIOS exposes "Battery Health Manager" through HP's BIOS WMI interface
/// (root\HP\InstrumentedBIOS, mostly EliteBook / ProBook / ZBook and recent consumer models).
/// "Maximize my battery health" makes the firmware stop at about 80 %. Fixed level, on/off only.
/// The BIOS may apply the change after the next restart. A BIOS administrator password blocks it.
/// </summary>
internal sealed class HpBackend : IChargeBackend
{
    private const string Ns = @"root\HP\InstrumentedBIOS";
    private const string SettingName = "Battery Health Manager";
    private string? _limitValue, _defaultValue;

    public string Id => "hp";
    public string DisplayName => "HP Battery Health Manager (experimental)";
    public BackendCapabilities Capabilities { get; private set; }

    public ProbeResult Probe()
    {
        Capabilities = BackendCapabilities.None;
        if (!Platform.MachineInfo.IsHp)
            return ProbeResult.No("Not an HP computer.");
        if (!Platform.Admin.IsElevated)
            return ProbeResult.No("HP computer detected. Restart ChargeGuard as administrator to read the BIOS settings.");
        try
        {
            using var s = new ManagementObjectSearcher(Ns, $"SELECT * FROM HP_BIOSEnumeration WHERE Name='{SettingName}'");
            var setting = s.Get().Cast<ManagementObject>().FirstOrDefault();
            if (setting is null) return ProbeResult.No("This HP BIOS has no Battery Health Manager setting.");
            var values = (string[]?)setting["PossibleValues"] ?? [];
            string current = setting["CurrentValue"] as string ?? "?";
            _limitValue = values.FirstOrDefault(v => v.Contains("Maximize my battery health", StringComparison.OrdinalIgnoreCase));
            _defaultValue = values.FirstOrDefault(v => v.Contains("Let HP manage", StringComparison.OrdinalIgnoreCase))
                            ?? values.FirstOrDefault(v => v.Contains("duration", StringComparison.OrdinalIgnoreCase));
            var details = new[] { $"current: {current}", "options: " + string.Join(" | ", values) };
            if (_limitValue is null)
                return ProbeResult.No("Battery Health Manager found, but it has no 'Maximize my battery health' option.", details);
            Capabilities = BackendCapabilities.FirmwareStopThreshold;
            return ProbeResult.Yes("HP Battery Health Manager available (fixed limit of about 80 %).", details);
        }
        catch (ManagementException e) { return ProbeResult.No("HP BIOS WMI interface not available.", e.Message); }
        catch (Exception e) { return ProbeResult.No("HP BIOS WMI could not be read.", e.Message); }
    }

    public void ApplyThresholds(int stopAt, int resumeAt) => Set(stopAt < 100 ? _limitValue : _defaultValue);
    public void Apply(ChargeDecision decision) { }
    public void SetForceDischarge(bool enabled) { }
    public void RestoreDefaults() => Set(_defaultValue);

    private static void Set(string? value)
    {
        if (value is null) return;
        try
        {
            using var s = new ManagementObjectSearcher(Ns, "SELECT * FROM HP_BIOSSettingInterface");
            using var iface = s.Get().Cast<ManagementObject>().First();
            var args = iface.GetMethodParameters("SetBIOSSetting");
            args["Name"] = SettingName;
            args["Value"] = value;
            args["Password"] = "<utf-16/>";
            var result = iface.InvokeMethod("SetBIOSSetting", args, null);
            uint code = Convert.ToUInt32(result?["Return"] ?? 2u);
            Platform.Log.Write($"HP {SettingName} -> '{value}': {code switch { 0 => "ok", 6 => "access denied (BIOS password?)", _ => "error " + code }}");
        }
        catch (Exception e) { Platform.Log.Write("HP BIOS write failed: " + e.Message); }
    }

    public void Dispose() { }
}
