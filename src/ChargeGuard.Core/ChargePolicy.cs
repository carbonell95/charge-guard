namespace ChargeGuard.Core;

public enum ChargeDecision
{
    /// <summary>Let the battery charge (firmware default).</summary>
    Allow,
    /// <summary>Hold the battery: run the laptop from the charger without charging the battery.</summary>
    Inhibit,
}

/// <summary>
/// Hysteresis state machine. Pure logic, no hardware access, so it is fully unit-tested.
///
///   level >= StopAt     -> Inhibit
///   level <= ResumeAt   -> Allow
///   in between          -> keep the previous decision (this is the hysteresis band)
///
/// Without the band, the charger would toggle on and off every few seconds around 80 %.
/// </summary>
public sealed class ChargePolicy
{
    private ChargeDecision _last = ChargeDecision.Allow;

    public ChargeDecision Last => _last;

    /// <summary>Raised when FullChargeOnce completes and the mode returns to Limit.</summary>
    public event Action? FullChargeCompleted;

    public ChargeDecision Decide(BatterySnapshot snap, ChargeSettings s) =>
        Decide(snap, s, s.ResumeAt);

    public ChargeDecision Decide(BatterySnapshot snap, ChargeSettings s, int resumeAt)
    {
        if (!snap.HasBattery) return _last = ChargeDecision.Allow;
        int level = snap.Percent!.Value;

        if (level <= s.SafetyFloor) return _last = ChargeDecision.Allow;

        switch (s.Mode)
        {
            case ChargeMode.Paused:
                return _last = ChargeDecision.Allow;

            case ChargeMode.AcOnly:
                return _last = ChargeDecision.Inhibit; // never charge; the floor above still protects the battery

            case ChargeMode.FullChargeOnce:
                if (level >= 100 || (snap.OnAc && !snap.Charging && level >= 99))
                {
                    s.Mode = ChargeMode.Limit;
                    FullChargeCompleted?.Invoke();
                    // Fall through to Limit: at 100 % this means Inhibit until the level drops.
                    break;
                }
                return _last = ChargeDecision.Allow;
        }

        if (level >= s.StopAt) _last = ChargeDecision.Inhibit;
        else if (level <= resumeAt) _last = ChargeDecision.Allow;
        return _last;
    }

    /// <summary>Forget history (e.g. after the backend changed).</summary>
    public void Reset() => _last = ChargeDecision.Allow;
}
