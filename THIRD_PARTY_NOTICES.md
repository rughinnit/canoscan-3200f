# Third-party notices

## Project license

The original source code in this repository (control panel, native TWAIN proxy, installer, tests, and build scripts) is licensed under the GNU General Public License, version 2 or any later version. See `LICENSE` for the full license text.

## SANE cs3200f backend reference

The files under `reference/cs3200f/` are the SANE `cs3200f` backend sources for the Canon CanoScan 3200F family, copyright Lauri Pirttiaho and contributors. They are licensed under the GNU General Public License version 2 or later with the SANE exception, as stated in the individual file headers. Keep those headers and license terms with any redistribution.

## TWAIN header

`native/twain.h` is the TWAIN application header used for the native data-source interface definitions. It retains its original notice and license terms from the TWAIN Working Group.

## Canon driver files and firmware

The Canon ScanGear 8.5.1.1 driver components under `driver/canon-x64-build/` (including Canon DLLs, data files, ICC profiles, and related files) and `firmware-0054.bin` are proprietary Canon components extracted from Canon's CanoScan 3200F software package. They are not covered by the GPL license. They are included only as required dependencies to operate a Canon CanoScan 3200F scanner. Canon and CanoScan are trademarks of Canon Inc.

## Windows components

The installer runs on the Microsoft .NET Framework 4.x and Windows TWAIN/STI components supplied with Windows. Those components are not bundled and remain subject to Microsoft's license terms.
