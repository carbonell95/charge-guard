namespace ChargeGuard.Core;

[Flags]
public enum BackendCapabilities
{
    None = 0,
    /// <summary>The app can switch charging on/off at will (software hysteresis is run by ChargeGuard).</summary>
    ChargeInhibit = 1,
    /// <summary>The firmware itself keeps the limit; ChargeGuard only writes the thresholds once.</summary>
    FirmwareStopThreshold = 2,
    /// <summary>Firmware also accepts a start (resume) threshold.</summary>
    FirmwareStartThreshold = 4,
    /// <summary>The app can disconnect the charger logically and force the laptop onto battery.</summary>
    ForceDischarge = 8,
    /// <summary>Nothing can be controlled; ChargeGuard only notifies the user.</summary>
    NotifyOnly = 16,
}

public sealed record ProbeResult(bool Available, string Summary, IReadOnlyList<string> Details)
{
    public static ProbeResult No(string summary, params string[] details) => new(false, summary, details);
    public static ProbeResult Yes(string summary, params string[] details) => new(true, summary, details);
}

/// <summary>
/// One way of controlling charging on a given family of laptops.
/// Implementations must be safe to call repeatedly with the same value.
/// </summary>
public interface IChargeBackend : IDisposable
{
    string Id { get; }
    string DisplayName { get; }

    /// <summary>Capabilities that were confirmed by the last <see cref="Probe"/>.</summary>
    BackendCapabilities Capabilities { get; }

    /// <summary>Detects whether this backend works on this machine. Never writes to hardware.</summary>
    ProbeResult Probe();

    /// <summary>For FirmwareStopThreshold backends: write thresholds once.</summary>
    void ApplyThresholds(int stopAt, int resumeAt);

    /// <summary>For ChargeInhibit backends: allow or hold charging.</summary>
    void Apply(ChargeDecision decision);

    /// <summary>For ForceDischarge backends: true disconnects the charger logically.</summary>
    void SetForceDischarge(bool enabled);

    /// <summary>Put the hardware back to factory behaviour (charging allowed, limit 100 %).</summary>
    void RestoreDefaults();
}

/// <summary>
/// Optional: a firmware-threshold backend whose firmware only knows a stop level can still offer a resume level
/// by moving that stop level itself (e.g. Apple BCLM: hold at the resume level once the stop level is reached,
/// raise it back once the battery has dropped to the resume level). Called on every status update.
/// </summary>
public interface IResumeEmulation
{
    void Update(BatterySnapshot snap);
}
