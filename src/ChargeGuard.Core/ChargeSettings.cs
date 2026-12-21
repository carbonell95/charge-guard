namespace ChargeGuard.Core;

/// <summary>What the tray icon shows.</summary>
public enum TrayIconStyle
{
    /// <summary>Switch between the face and the percentage.</summary>
    Alternate,
    /// <summary>Only the battery with its face.</summary>
    Face,
    /// <summary>Only the percentage.</summary>
    Number,
}

public enum ChargeMode
{
    /// <summary>Keep the battery between ResumeAt and StopAt (hysteresis cycle).</summary>
    Limit,
    /// <summary>Charge to 100 % once (e.g. before a trip), then go back to Limit automatically.</summary>
    FullChargeOnce,
    /// <summary>Do nothing: firmware default behaviour, charging always allowed.</summary>
    Paused,
    /// <summary>Stop charging where the battery is now and run the laptop from the charger (AC only).</summary>
    AcOnly,
}

/// <summary>User settings. Persisted as JSON by the app.</summary>
public sealed class ChargeSettings
{
    /// <summary>Stop charging at or above this level.</summary>
    public int StopAt { get; set; } = 80;

    /// <summary>Resume charging at or below this level (hardware backends).</summary>
    public int ResumeAt { get; set; } = 70;

    /// <summary>
    /// Resume level used by the manual (notification-only) backend. Lower than ResumeAt
    /// so that the user is not asked to plug/unplug the charger too often.
    /// </summary>
    public int ManualResumeAt { get; set; } = 45;

    /// <summary>Below this level charging is always allowed, whatever the mode. Safety floor.</summary>
    public int SafetyFloor { get; set; } = 20;

    public ChargeMode Mode { get; set; } = ChargeMode.Limit;

    /// <summary>Level kept in AC-only mode: the battery level when the mode was turned on.</summary>
    public int HoldAt { get; set; } = 80;

    /// <summary>Backend id chosen by the user, or null for automatic selection.</summary>
    public string? PreferredBackend { get; set; }

    /// <summary>
    /// The Apple SMC backend only reads unless this is true. Writing SMC keys is experimental.
    /// </summary>
    public bool AllowExperimentalSmcWrites { get; set; }

    public int PollSeconds { get; set; } = 30;

    /// <summary>Hide Windows' own battery icon while ChargeGuard runs (shown again on Exit or uninstall). On by default.</summary>
    public bool HideWindowsBatteryIcon { get; set; } = true;

    /// <summary>True once the on-by-default hide option was applied to settings saved by older versions.</summary>
    public bool HideIconDefaultApplied { get; set; }

    /// <summary>True once ChargeGuard's tray icon was set to always show; afterwards the user's own choice is respected.</summary>
    public bool TrayIconsPinned { get; set; }

    /// <summary>Legacy (0.6.x): false meant "face only". Read once into <see cref="IconStyle"/>.</summary>
    public bool ShowPercentIcon { get; set; } = true;

    /// <summary>What the tray icon shows; null until first set (then derived from ShowPercentIcon).</summary>
    public TrayIconStyle? IconStyle { get; set; }

    public TrayIconStyle EffectiveIconStyle => IconStyle ?? (ShowPercentIcon ? TrayIconStyle.Alternate : TrayIconStyle.Face);

    /// <summary>Seconds between face and percentage when alternating.</summary>
    public int IconSwapSeconds { get; set; } = 3;

    /// <summary>When ChargeGuard last asked GitHub for updates (at most once every 30 days).</summary>
    public DateTime? LastUpdateCheckUtc { get; set; }

    /// <summary>Newest version found by the last check, so the red dot survives restarts.</summary>
    public string? UpdateAvailableTag { get; set; }

    /// <summary>False until the app has applied first-run defaults (e.g. start with Windows).</summary>
    public bool FirstRunDone { get; set; }

    public const int MinGap = 5;

    /// <summary>
    /// Sets the stop level and moves the resume levels down if they would end up too close.
    /// Used by the tray menu so a single click never produces invalid settings.
    /// </summary>
    public void SetStop(int stop)
    {
        StopAt = Math.Clamp(stop, 50, 100);
        if (StopAt - ResumeAt < MinGap) ResumeAt = Math.Max(20, StopAt - 10);
        if (StopAt - ManualResumeAt < MinGap) ManualResumeAt = Math.Max(SafetyFloor + 1, StopAt - 20);
    }

    /// <summary>Sets a resume level and moves the stop level up if needed.</summary>
    public void SetResume(int resume, bool manual)
    {
        if (manual) ManualResumeAt = Math.Clamp(resume, SafetyFloor + 1, 95);
        else ResumeAt = Math.Clamp(resume, 20, 95);
        int r = manual ? ManualResumeAt : ResumeAt;
        if (StopAt - r < MinGap) StopAt = Math.Min(100, r + 10);
        if (StopAt - ResumeAt < MinGap) ResumeAt = Math.Max(20, StopAt - 10);
        if (StopAt - ManualResumeAt < MinGap) ManualResumeAt = Math.Max(SafetyFloor + 1, StopAt - 20);
    }

    /// <summary>Returns a list of problems; empty means the settings are valid.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (StopAt is < 50 or > 100) errors.Add("StopAt must be between 50 and 100.");
        if (ResumeAt is < 20 or > 95) errors.Add("ResumeAt must be between 20 and 95.");
        if (StopAt - ResumeAt < MinGap) errors.Add($"StopAt must be at least {MinGap} points above ResumeAt.");
        if (ManualResumeAt < SafetyFloor || StopAt - ManualResumeAt < MinGap)
            errors.Add("ManualResumeAt must be above SafetyFloor and at least 5 points below StopAt.");
        if (SafetyFloor is < 5 or > 40) errors.Add("SafetyFloor must be between 5 and 40.");
        if (PollSeconds is < 5 or > 600) errors.Add("PollSeconds must be between 5 and 600.");
        return errors;
    }
}
