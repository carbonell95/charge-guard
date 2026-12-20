# Backends and other brands

A backend implements `IChargeBackend` (`src/ChargeGuard.Core/IChargeBackend.cs`). Three styles exist:

* **Firmware thresholds** (`FirmwareStopThreshold`, optionally `FirmwareStartThreshold`): ChargeGuard writes
  80/70 once and the firmware enforces it, even when the app is closed. Best option. ASUS, Dell, Apple `BCLM`.
* **Charge inhibit** (`ChargeInhibit`): firmware can hold/allow charging on command, and ChargeGuard runs the
  80/70 hysteresis itself. Apple `CH0B`/`CH0C`. Restored on exit.
* **Notify only**: manual fallback, always available.

Backends are probed in order (Apple SMC → ASUS → Dell → Lenovo → HP → manual) without writing anything; the first one that works
is used.

## Brands without a backend yet

| Brand | What to use today | Notes for a future backend |
|---|---|---|
| Lenovo ThinkPad | Lenovo Vantage → Battery charge threshold (custom start/stop) | Thresholds live in the EC; no documented public API on Windows |
| HP without Battery Health Manager in BIOS WMI | BIOS → Adaptive Battery Optimizer / HP Command Center | |
| Microsoft Surface | UEFI → Battery Limit mode (50 %), or Smart Charging in the Surface app | Fixed level |
| Framework | BIOS → charge limit; `framework_tool --charge-limit 80` | Could shell out to `framework_tool` like the Dell backend |
| MSI | MSI Center → Battery Master (Best for battery = 50-60 %) | EC registers, model-specific |
| Samsung | Samsung Settings → Battery Life Extender (85 %) | |
| Acer | Acer Care Center → Battery charge limit (80 %) | Linux has `acer-wmi-battery`, so a WMI route exists |

## Lenovo (IdeaPad / Legion / Yoga / LOQ)

`LenovoBackend` talks to the Lenovo Energy Management driver (`\\.\EnergyDrv`), IOCTL `0x831020F8`:
input `0xFF` reads the state (byte-swapped; bit 29 = conservation, bit 17 = charging, bit 26 = rapid charge);
`0x3` turns conservation on, `0x5` off, `0x8` turns rapid charge off (it excludes conservation). These values
are the ones Lenovo Legion Toolkit documents. The level is fixed by Lenovo per model, so ChargeGuard only
switches it on (limit < 100 %) or off (100 %). ThinkPads use a different driver and are not covered.

## HP

`HpBackend` uses HP's BIOS WMI (`root\HP\InstrumentedBIOS`): reads `HP_BIOSEnumeration` "Battery Health
Manager" and calls `HP_BIOSSettingInterface.SetBIOSSetting` with "Maximize my battery health" (limit ≈ 80 %)
or "Let HP manage my battery charging" (default). A BIOS administrator password makes the call return 6
(access denied); the BIOS may apply the change after a restart.
