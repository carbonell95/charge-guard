# ChargeGuard

A small Windows tray app that protects a laptop battery by **stopping charging at 80 %** and
**resuming at 70 %** (a hysteresis cycle), with a one-click **"Full charge once"** for days when you
need 100 %.

> **Status: prototype (v0.1).** The control logic is finished and unit-tested. Whether the app can
> *physically* stop the charger depends on the laptop's firmware: see [What works where](#what-works-where).

## What works where

| Laptop | How ChargeGuard controls charging | Status |
|---|---|---|
| **MacBook Pro 13" 2011 (Boot Camp)** and other pre-T2 Intel Macs | Apple SMC keys through a port-I/O driver. Read-only probe by default; writes are an opt-in experiment. | **Unverified.** Very likely *no* charge-control key on 2011 models → falls back to manual mode. Run the probe to find out. |
| ASUS (with *ASUS System Control Interface*) | Firmware charge limit (same as MyASUS / G-Helper) | Implemented, untested on hardware |
| Dell (with *Dell Command \| Configure*) | BIOS custom charge thresholds (start/stop) | Implemented, untested on hardware |
| Lenovo, HP, Surface, Framework, MSI… | Use the vendor tool for now (see [docs/BACKENDS.md](docs/BACKENDS.md)) | Planned |
| **Any other Windows laptop** | **Manual mode**: notifications tell you when to unplug (80 %) and plug in (45 %) | Works everywhere |

AC/battery detection itself comes from Windows (`GetSystemPowerStatus`), so it works on every laptop.

The full research behind this table is in [docs/FEASIBILITY.md](docs/FEASIBILITY.md).

## Why 80 % / 70 %?

* Lithium-ion cells age fastest when they sit **full and warm**. Holding them at or below ~80 % is the
  standard recommendation and the default of Lenovo, ASUS, Dell and Apple's own "optimized charging".
* When charging is held, a plugged-in laptop runs from the charger and the battery barely drains. So the
  resume level is mostly about **how often charging restarts**. A 10-point band (70-80 %) keeps the battery
  in its healthiest zone and stops the charger flipping on and off every few minutes (minimum gap: 5 points).
* Going lower (40-50 %) while plugged in would only add discharge cycles with no extra benefit.
  **Exception: manual mode.** There *you* unplug and replug, so ChargeGuard waits until **45 %** to ask you to
  plug in again: fewer interruptions, still inside the healthy range.
* Below **20 %** (safety floor) charging is always allowed, whatever the settings.

All levels can be changed from the tray menu.

## Using it

1. Download `ChargeGuard-win-x64.zip` from the latest **Actions → build** run (artifact) and unzip it anywhere.
2. Run `ChargeGuard.exe`. A battery icon appears near the clock (green = held at the limit, orange = charging,
   blue = on battery, red = low).
3. Right-click the icon:
   * **Limit / Full charge once / Pause**
   * **Stop charging at / Resume charging at**
   * **Diagnostics report…** — writes a text file with what each backend found (send it back for debugging)
   * **Tips and warnings…**, **Start with Windows**, **Restart as administrator**, **Exit**

Settings and logs live in `%AppData%\ChargeGuard\`.

On exit ChargeGuard always re-enables charging for software-controlled backends, so the battery is never left
blocked. Firmware limits (ASUS, Dell, Apple BCLM) stay active on purpose; use **Restore factory charging now**
to undo them.

## Building

Requires the .NET 10 SDK.

```
dotnet test
dotnet publish src/ChargeGuard.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

The app can be compiled on Linux/macOS too (`EnableWindowsTargeting`), but it only runs on Windows.
Every push builds and tests on GitHub Actions (`.github/workflows/build.yml`).

## Project layout

```
src/ChargeGuard.Core   platform-independent logic: hysteresis policy, settings, backend interface, tips
src/ChargeGuard.App    Windows tray app + backends (Apple SMC, ASUS, Dell, manual)
tests/                 unit tests for the policy and controller
docs/                  feasibility research, Apple SMC testing guide, other brands
```
