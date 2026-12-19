using System.Diagnostics;
using ChargeGuard.Core;

namespace ChargeGuard.App.Backends;

/// <summary>
/// Dell laptops through Dell Command | Configure (cctk.exe), Dell's official BIOS settings tool.
/// The BIOS keeps both thresholds (custom mode: start 50-95, stop 55-100, at least 5 apart).
/// Needs administrator rights, and the BIOS password if one is set.
/// </summary>
internal sealed class DellBackend : IChargeBackend
{
    private static readonly string[] CctkPaths =
    [
        @"C:\Program Files (x86)\Dell\Command Configure\X86_64\cctk.exe",
        @"C:\Program Files\Dell\Command Configure\X86_64\cctk.exe",
    ];

    private string? _cctk;

    public string Id => "dell";
    public string DisplayName => "Dell BIOS charge thresholds (Command | Configure)";
    public BackendCapabilities Capabilities { get; private set; }

    public ProbeResult Probe()
    {
        Capabilities = BackendCapabilities.None;
        AppleSmcBackend.IsAppleHardware(out string vendor);
        if (!vendor.StartsWith("Dell", StringComparison.OrdinalIgnoreCase))
            return ProbeResult.No("Not a Dell computer.", "Manufacturer: " + vendor);
        _cctk = CctkPaths.FirstOrDefault(File.Exists);
        if (_cctk is null)
            return ProbeResult.No("Dell detected. Install 'Dell Command | Configure' to enable charge thresholds.");
        if (!Platform.Admin.IsElevated)
            return ProbeResult.No("Dell detected. Restart ChargeGuard as administrator.");
        var (code, output) = Run("--PrimaryBattChargeCfg");
        if (code != 0)
            return ProbeResult.No("cctk could not read the battery setting.", output);
        Capabilities = BackendCapabilities.FirmwareStopThreshold | BackendCapabilities.FirmwareStartThreshold;
        return ProbeResult.Yes("Dell BIOS thresholds available.", output.Trim());
    }

    public void ApplyThresholds(int stopAt, int resumeAt)
    {
        stopAt = Math.Clamp(stopAt, 55, 100);
        resumeAt = Math.Clamp(Math.Min(resumeAt, stopAt - 5), 50, 95);
        var arg = stopAt >= 100 ? "--PrimaryBattChargeCfg=Standard" : $"--PrimaryBattChargeCfg=Custom:{resumeAt}-{stopAt}";
        var (code, output) = Run(arg);
        Platform.Log.Write($"Dell {arg} -> {code} {output.Trim()}");
    }

    public void Apply(ChargeDecision decision) { }
    public void SetForceDischarge(bool enabled) { }

    public void RestoreDefaults() { if (_cctk is not null) Run("--PrimaryBattChargeCfg=Standard"); }

    private (int code, string output) Run(string args)
    {
        var psi = new ProcessStartInfo(_cctk!, args)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return (p.ExitCode, o);
    }

    public void Dispose() { }
}
