namespace ChargeGuard.Core;

/// <summary>A point-in-time reading of the battery as reported by Windows.</summary>
/// <param name="Percent">State of charge, 0-100. Null if Windows does not know (no battery).</param>
/// <param name="OnAc">True when the charger is connected.</param>
/// <param name="Charging">True when Windows reports the battery is currently charging.</param>
public sealed record BatterySnapshot(int? Percent, bool OnAc, bool Charging)
{
    public bool HasBattery => Percent is not null;
}
