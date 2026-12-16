# Third-party notices and licensing

## Project license

Copyright (C) 2026 rughinnit.

The original source code in this repository (control panel, native TWAIN proxy, installer, tests, build scripts, and documentation) is licensed under the GNU General Public License, version 2 or any later version. Project source files carry `SPDX-License-Identifier: GPL-2.0-or-later` headers. See `LICENSE` for the full license text. `LICENSE` is present in every commit of the repository history.

## SANE cs3200f backend reference

The files under `reference/cs3200f/` are the SANE `cs3200f` backend sources for the Canon CanoScan 3200F family, copyright Lauri Pirttiaho and contributors. They are licensed under the GNU General Public License version 2 or later with the SANE exception, as stated in the individual file headers. Those headers and license terms are preserved unchanged. The SANE exception permits distribution and use of the reference sources with this GPL-compatible project.

## Canon driver files and firmware (not redistributed)

This repository does not redistribute Canon proprietary driver binaries, Canon data files, ICC profiles, or extracted scanner firmware. The Canon ScanGear 8.5.1.1 files and firmware 0054 are proprietary Canon components and are not covered by the GPL.

To build a local installer that bundles them, the user must supply a legally obtained Canon CanoScan 3200F/3200 ScanGear 8.5.1.1 software package. The build scripts expect the prepared x64 driver package locally under `driver/canon-x64-build/` and the extracted firmware at `firmware-0054.bin`; both paths are ignored by git. Build outputs that contain Canon files, such as `CanoScan3200F-Setup.exe`, are also ignored and are not part of this repository. Redistributing an installer or files containing Canon proprietary components may require permission from Canon.

Canon and CanoScan are trademarks of Canon Inc. This project is not affiliated with or endorsed by Canon.

## Windows and .NET components

The control panel and installer run on the Microsoft .NET Framework 4.x and use Windows TWAIN/STI components supplied with Windows. Those components are not bundled and remain subject to Microsoft license terms.
