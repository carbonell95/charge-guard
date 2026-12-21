namespace ChargeGuard.Core;

/// <summary>Result of one control step, for the UI and the log.</summary>
public sealed record ControlStep(BatterySnapshot Snapshot, ChargeDecision Decision, UserPrompt Prompt, string Status);

/// <summary>
/// Glue between the policy and a backend. The app calls <see cref="Step"/> on a timer and
/// whenever Windows reports a power change.
/// </summary>
public sealed class ChargeController
{
    private readonly ChargePolicy _policy = new();
    private ChargeDecision? _applied;
    private (int stop, int resume, ChargeMode mode)? _appliedThresholds;

    public ChargeController(IChargeBackend backend, ChargeSettings settings)
    {
        Backend = backend;
        Settings = settings;
        _policy.FullChargeCompleted += () => FullChargeCompleted?.Invoke();
    }

    public IChargeBackend Backend { get; }
    public ChargeSettings Settings { get; }
    public event Action? FullChargeCompleted;

    public ControlStep Step(BatterySnapshot snap)
    {
        var caps = Backend.Capabilities;

        if (caps.HasFlag(BackendCapabilities.NotifyOnly) && Backend is NotifyOnlyBackend manual)
        {
            var decision = _policy.Decide(snap, Settings, Settings.ManualResumeAt);
            var prompt = manual.Evaluate(snap, Settings);
            return new ControlStep(snap, decision, prompt, Describe(snap, decision, "manual"));
        }

        if (caps.HasFlag(BackendCapabilities.ChargeInhibit))
        {
            var decision = _policy.Decide(snap, Settings);
            if (_applied != decision)
            {
                Backend.Apply(decision);
                _applied = decision;
            }
            return new ControlStep(snap, decision, UserPrompt.None, Describe(snap, decision, "software hysteresis"));
        }

        if (caps.HasFlag(BackendCapabilities.FirmwareStopThreshold))
        {
            // Firmware runs the cycle itself. Re-write only when the settings change.
            var (stop, resume) = Settings.Mode switch
            {
                ChargeMode.Limit => (Settings.StopAt, Settings.ResumeAt),
                ChargeMode.AcOnly => (Settings.HoldAt, Math.Max(Settings.SafetyFloor, Settings.HoldAt - ChargeSettings.MinGap)),
                _ => (100, 95),
            };
            var key = (stop, resume, Settings.Mode);
            if (_appliedThresholds != key)
            {
                Backend.ApplyThresholds(stop, resume);
                _appliedThresholds = key;
            }
            if (Backend is IResumeEmulation emulated) emulated.Update(snap);
            if (Settings.Mode == ChargeMode.FullChargeOnce && snap.Percent >= 100)
            {
                Settings.Mode = ChargeMode.Limit;
                FullChargeCompleted?.Invoke();
            }
            var decision = snap.Percent >= stop ? ChargeDecision.Inhibit : ChargeDecision.Allow;
            return new ControlStep(snap, decision, UserPrompt.None, Describe(snap, decision, "firmware limit"));
        }

        return new ControlStep(snap, ChargeDecision.Allow, UserPrompt.None, "No usable backend.");
    }

    /// <summary>
    /// Call on exit. Software-controlled charging must never stay blocked when ChargeGuard is not
    /// running, so those backends are restored. Firmware thresholds are left in place on purpose:
    /// the firmware keeps protecting the battery without the app.
    /// </summary>
    public void Shutdown()
    {
        var caps = Backend.Capabilities;
        if (caps.HasFlag(BackendCapabilities.ChargeInhibit) || caps.HasFlag(BackendCapabilities.ForceDischarge))
        {
            try { Backend.RestoreDefaults(); } catch { /* best effort on exit */ }
        }
        _applied = null;
        _appliedThresholds = null;
    }

    private string Describe(BatterySnapshot s, ChargeDecision d, string how)
    {
        if (!s.HasBattery) return "No battery detected";
        string power = s.OnAc ? (s.Charging ? "charging" : "plugged in, not charging") : "on battery";
        string mode = Settings.Mode switch
        {
            ChargeMode.Limit => $"limit {Settings.StopAt} %",
            ChargeMode.FullChargeOnce => "full charge once",
            ChargeMode.AcOnly => $"AC only, holding at {Settings.HoldAt} %",
            _ => "paused",
        };
        string windows = s.WindowsPercent is int w && w != s.Percent ? $" (Windows shows {w} %)" : "";
        return $"{s.Percent} %{windows} · {power} · {mode} · {how}";
    }
}
