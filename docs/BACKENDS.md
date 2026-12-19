# Backends and other brands

A backend implements `IChargeBackend` (`src/ChargeGuard.Core/IChargeBackend.cs`). Three styles exist:

* **Firmware thresholds** (`FirmwareStopThreshold`, optionally `FirmwareStartThreshold`): ChargeGuard writes
  80/70 once and the firmware enforces it, even when the app is closed. Best option. ASUS, Dell, Apple `BCLM`.
* **Charge inhibit** (`ChargeInhibit`): firmware can hold/allow charging on command, and ChargeGuard runs the
  80/70 hysteresis itself. Apple `CH0B`/`CH0C`. Restored on exit.
* **Notify only**: manual fallback, always available.

Backends are probed in order (Apple SMC → ASUS → Dell → manual) without writing anything; the first one that works
is used.

## Brands without a backend yet

| Brand | What to use today | Notes for a future backend |
|---|---|---|
| Lenovo ThinkPad | Lenovo Vantage → Battery charge threshold (custom start/stop) | Thresholds live in the EC; no documented public API on Windows |
| Lenovo IdeaPad/Legion/Yoga | Lenovo Vantage → Conservation mode (≈ 55-80 % depending on model) | On/off only |
| HP | BIOS → Battery Health Manager / Adaptive Battery Optimizer | HP BIOS WMI might expose it on business models |
| Microsoft Surface | UEFI → Battery Limit mode (50 %), or Smart Charging in the Surface app | Fixed level |
| Framework | BIOS → charge limit; `framework_tool --charge-limit 80` | Could shell out to `framework_tool` like the Dell backend |
| MSI | MSI Center → Battery Master (Best for battery = 50-60 %) | EC registers, model-specific |
| Samsung | Samsung Settings → Battery Life Extender (85 %) | |
| Acer | Acer Care Center → Battery charge limit (80 %) | Linux has `acer-wmi-battery`, so a WMI route exists |
