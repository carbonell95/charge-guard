namespace ChargeGuard.Core;

/// <summary>Tips and warnings shown in the app. Contextual ones depend on the current reading.</summary>
public static class Tips
{
    public static readonly IReadOnlyList<string> General =
    [
        "Lithium-ion batteries age fastest when kept full (100 %) and warm. Holding them around 40-80 % slows wear.",
        "If the laptop stays plugged in most of the day, the 80 % limit is the single most useful setting.",
        "Before a trip, use 'Full charge once': it charges to 100 % and goes back to the limit by itself.",
        "Let the battery go through a full 100 % → ~10 % cycle about once a month so Windows' percentage stays accurate.",
        "Heat hurts more than cycles: do not leave the laptop charging on a bed, sofa or in the sun.",
        "On Macs, an SMC reset (or sometimes a shutdown) clears any limit written by ChargeGuard. Start the app again after one.",
    ];

    public static IEnumerable<string> Contextual(BatterySnapshot snap, ChargeSettings s, BackendCapabilities caps)
    {
        if (!snap.HasBattery)
        {
            yield return "No battery detected. Nothing to limit.";
            yield break;
        }
        int level = snap.Percent!.Value;
        if (caps.HasFlag(BackendCapabilities.NotifyOnly))
            yield return "This laptop does not let software control charging. ChargeGuard can only remind you to unplug at " +
                         $"{s.StopAt} % and to plug in at {s.ManualResumeAt} %.";
        if (level <= s.SafetyFloor)
            yield return $"Battery at {level} %. Below {s.SafetyFloor} % ChargeGuard always lets it charge.";
        if (s.Mode == ChargeMode.Paused)
            yield return "Limiting is paused: the battery will charge to 100 %.";
        if (s.StopAt >= 95 && s.Mode == ChargeMode.Limit)
            yield return "A stop level of 95-100 % gives almost no battery-health benefit. 80 % is the usual recommendation.";
    }
}
