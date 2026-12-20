# Third-party notices

ChargeGuard itself is licensed under the PolyForm Noncommercial License 1.0.0 (see `LICENSE`).
The following components keep their own licenses:

* **InpOut32/x64** 1.5.0.1 by Phil Gibbons (highrez.co.uk), MIT License. Optionally installed as `inpoutx64.dll`
  by the installer's "Boot Camp Mac" option; its license is installed as `InpOut-LICENSE.txt`.
* **PawnIO** by namazso (pawnio.eu), GPL-2.0 with a special exception for programs that talk to it only through its
  device IO control interface, which is how ChargeGuard uses it. PawnIO is not bundled.
* **`pawnio/AppleSmcIo.p`** (this repository) is licensed LGPL-2.1-or-later, as PawnIO requires for its modules.
* Linux `drivers/hwmon/applesmc.c` (GPL-2.0) was used as a protocol reference; no code was copied.
