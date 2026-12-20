<img src="docs/img/icon.png" width="96" align="right" alt="ChargeGuard logo">

# ChargeGuard

A small Windows tray app that protects a laptop battery by **stopping charging at 80 %** and
**resuming at 70 %** (a hysteresis cycle), with a one-click **"Full charge once"** for days when you
need 100 %.

> **Status: early release (v0.2).** Confirmed working on a MacBook Pro 13" 2011 under Boot Camp.
> Whether the app can *physically* stop the charger depends on the laptop's firmware: see
> [What works where](#what-works-where).

## What works where

| Laptop | How ChargeGuard controls charging | Status |
|---|---|---|
| **MacBook Pro 13" 2011 (Boot Camp)** | Apple SMC key `BCLM` (firmware charge limit) through a port-I/O driver. Opt-in. | **✅ Confirmed** (MacBookPro8,1): charging stops at the limit, MagSafe LED turns green |
| Other pre-T2 Intel Macs (2008-2017) | Same; the diagnostics report shows whether `BCLM` or `CH0B`/`CH0C` exist | Likely on many models, please send your report |
| ASUS (with *ASUS System Control Interface*) | Firmware charge limit (same as MyASUS / G-Helper) | Implemented, untested on hardware |
| Dell (with *Dell Command \| Configure*) | BIOS custom charge thresholds (start/stop) | Implemented, untested on hardware |
| Lenovo IdeaPad / Legion / Yoga / LOQ (with *Lenovo Energy Management*) | Conservation mode, on/off; Lenovo fixes the level (≈ 60 % or 80 %) | Implemented, untested on hardware |
| HP with *Battery Health Manager* in the BIOS | "Maximize my battery health" (≈ 80 %), may apply after a restart | Implemented, untested on hardware |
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

1. Go to the [latest release](https://github.com/carbonell95/charge-guard/releases/latest) and pick one:
   * **`ChargeGuard-Setup.exe`** (recommended) — a normal Windows installation: Start menu, *Settings → Apps*, optional
     start with Windows as administrator. **Boot Camp Mac users:** choose the *Boot Camp Mac* installation type, which adds
     the InpOut driver.
   * **`ChargeGuard-win-x64.zip`** — portable: unzip anywhere and run. Mac users add `inpoutx64.dll` themselves
     (see [docs/APPLE-SMC.md](docs/APPLE-SMC.md)) and run as administrator.
2. Run `ChargeGuard.exe`. A battery icon appears near the clock (green = held at the limit, orange = charging,
   blue = on battery, red = low).
3. Right-click the icon:
   * **Limit / Full charge once / Pause**
   * **Stop charging at / Resume charging at**
   * **Check for updates / Install update** — ChargeGuard also checks by itself at start-up; downloads are verified with SHA-256
   * **Diagnostics report…** — writes a text file with what each backend found (send it back for debugging)
   * **Tips and warnings…**, **Start with Windows**, **Restart as administrator**, **Exit**

Settings and logs live in `%AppData%\ChargeGuard\`.

The app's interface is in English only for now.

On exit ChargeGuard always re-enables charging for software-controlled backends, so the battery is never left
blocked. Firmware limits (ASUS, Dell, Lenovo, HP, Apple BCLM) stay active on purpose; use **Restore factory charging now**
to undo them.

## Releasing a new version

Bump `<Version>` in `src/ChargeGuard.App/ChargeGuard.App.csproj` (and in `app.manifest`), optionally add
`docs/releases/vX.Y.Z.md`, and push to `main`. The `release` workflow sees there is no release for that version yet,
builds, tests and publishes it (creating the tag); every running copy then offers the update.

## License

**PolyForm Noncommercial 1.0.0**, see [LICENSE](LICENSE). In short: anyone may use, study, modify and share ChargeGuard
and contribute improvements, for any **noncommercial** purpose. Selling it, bundling it into a commercial product or
using it commercially is not allowed without the author's permission. Third-party components: see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

Versions up to v0.3.0 were published under the MIT License; copies obtained under those versions keep that license.

Use at your own risk: ChargeGuard writes firmware settings on some laptops.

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
src/ChargeGuard.App    Windows tray app + backends (Apple SMC, ASUS, Dell, Lenovo, HP, manual), self-updater
installer/             Inno Setup script for ChargeGuard-Setup.exe
tests/                 unit tests for the policy and controller
docs/                  feasibility research, Apple SMC testing guide, other brands
```
