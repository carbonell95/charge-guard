namespace ChargeGuard.Core;

/// <summary>A point-in-time reading of the battery.</summary>
/// <param name="Percent">State of charge, 0-100. Null if unknown (no battery). When a backend can read the
/// battery's own gauge (Apple SMC), this is the gauge value, so it matches the limit the firmware enforces.</param>
/// <param name="OnAc">True when the charger is connected.</param>
/// <param name="Charging">True when Windows reports the battery is currently charging.</param>
public sealed record BatterySnapshot(int? Percent, bool OnAc, bool Charging)
{
    public bool HasBattery => Percent is not null;

    /// <summary>The percentage Windows shows, when it differs in source from <see cref="Percent"/>.</summary>
    public int? WindowsPercent { get; init; }

    /// <summary>Replaces the Windows percentage with a gauge reading, keeping the Windows value for display.</summary>
    public BatterySnapshot WithGauge(int? gaugePercent) =>
        gaugePercent is int p && HasBattery
            ? this with { Percent = Math.Clamp(p, 0, 100), WindowsPercent = Percent }
            : this;
}

/// <summary>Implemented by backends that can read the battery's own fuel gauge.</summary>
public interface IBatteryGauge
{
    /// <summary>State of charge from the battery gauge, or null if it cannot be read right now.</summary>
    int? ReadGaugePercent();
}
