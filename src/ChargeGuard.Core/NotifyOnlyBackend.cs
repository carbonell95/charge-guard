namespace ChargeGuard.Core;

/// <summary>What the manual backend wants the user to do.</summary>
public enum UserPrompt { None, Unplug, PlugIn }

/// <summary>
/// Fallback that works on every Windows laptop: it cannot touch the hardware, so it tells
/// the user when to unplug (at StopAt) and when to plug in again (at ManualResumeAt).
/// The app shows the prompt; this class only decides, once per crossing (no spam).
/// </summary>
public sealed class NotifyOnlyBackend : IChargeBackend
{
    private UserPrompt _lastPrompt = UserPrompt.None;

    public string Id => "notify";
    public string DisplayName => "Manual (notifications only)";
    public BackendCapabilities Capabilities => BackendCapabilities.NotifyOnly;

    public ProbeResult Probe() => ProbeResult.Yes(
        "Always available. ChargeGuard will tell you when to unplug and plug in the charger.");

    public UserPrompt Evaluate(BatterySnapshot snap, ChargeSettings s)
    {
        if (!snap.HasBattery || s.Mode == ChargeMode.Paused) return Reset();
        int level = snap.Percent!.Value;
        UserPrompt want = UserPrompt.None;

        if (s.Mode == ChargeMode.FullChargeOnce)
            want = snap.OnAc ? UserPrompt.None : UserPrompt.PlugIn;
        else if (snap.OnAc && level >= s.StopAt)
            want = UserPrompt.Unplug;
        else if (!snap.OnAc && level <= s.ManualResumeAt)
            want = UserPrompt.PlugIn;

        if (want == _lastPrompt) return UserPrompt.None; // already told the user
        _lastPrompt = want;
        return want;
    }

    private UserPrompt Reset() { _lastPrompt = UserPrompt.None; return UserPrompt.None; }

    public void ApplyThresholds(int stopAt, int resumeAt) { }
    public void Apply(ChargeDecision decision) { }
    public void SetForceDischarge(bool enabled) { }
    public void RestoreDefaults() { }
    public void Dispose() { }
}
