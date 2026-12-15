# Canon CanoScan 3200F Windows control panel

Native Windows 11 x64 control panel and direct USB driver work for the Canon CanoScan 3200F scanner. The panel communicates with `\\.\UsbscanN` through usbscan vendor control requests and bulk transfers, boots firmware version 0054, controls carriage movement with the reference motor ramp, provides a live 150 dpi preview that paints rows as the carriage moves, and saves full A4 captures to BMP.

## Disclaimer

This software controls real scanner hardware directly, including motor movement, lamp control, firmware upload, and bulk image transfer. It is provided "as is", without warranty of any kind. You use it entirely at your own risk.

To the maximum extent permitted by applicable law, the author, maintainer, and contributors are not responsible or liable for any damage, data loss, hardware damage, lost profits, or other loss arising from the use, misuse, or inability to use this software, including damage to the scanner, its motor, gears, belt, carriage, mainboard, power supply, or the host computer.

Read the full text in [DISCLAIMER.md](DISCLAIMER.md) before running any motor, scan, or firmware command.

## Hardware fault notice: possible broken red channel

The tested scanner unit may have a hardware fault in its red channel (red CCD line, ribbon/connector, analog front end, or lost red emission from the lamp). Symptoms observed on this unit:

- Grayscale scans from the blue channel and green channel are clean and readable.
- A red-only single-channel scan returns flat horizontal bands with no page detail.
- Color (RGB) scans show a red/pink cast and banding because the red channel plane is corrupt.
- The official Canon TWAIN/ScanGear driver shows the same red/pink artifacts, so this is not limited to the control panel.

This is hardware-specific and may not affect every CanoScan 3200F. Before assuming the scanner is faulty, test with `Grayscale (Red channel)` in the control panel and compare with blue/green. Software cannot recover true red reflectance that the scanner never captured. `Color (estimated RGB)` rebuilds red from the clean green and blue channels to remove the bands and produce a clean, readable image, but red-only inks and headings appear as dark neutral gray rather than true red.

## Current status

- Movement: reference move ramp (`r_mcurve`), motor level 3 (`r_motor`), relative `0x23` down and `0x24` up moves, exact target polling, and clamping to the calibrated bottom limit.
- Safe range: 0.05 in (120 lines) to 12.49 in (29976 lines) with the included `bottom-limit.txt`. The movement suite passed 28 of 28 tests across this range.
- Live preview: 150 dpi grayscale, 1240 x 1754 output pixels, paints rows into the preview while bulk scan data arrives.
- Full captures: 150 dpi (1240 x 1754) and 300 dpi (2480 x 3508) grayscale BMP saved under `Pictures\Scans`. The saved BMP is loaded into the image preview when the capture finishes.
- Auto-cycle: after a preview or capture finishes, the panel runs the reference sensor-guided home sequence (`0x71` with move ramp and motor level) and waits until line 0 plus the home sensor confirm home before re-enabling scan controls.
- Carriage safety: scans start only at confirmed home (line 0 plus home sensor). The panel does not send an open-loop relative move home after a scan. If auto-home or manual Sensor Home cannot confirm home, position is marked unverified and movement buttons stay disabled until the home sensor confirms line 0.
- DPI choices: the panel exposes 150 and 300 dpi, both verified on hardware. The reference also lists 75, 600, and 1200 dpi; 75 dpi is marked non-functional/buggy and is intentionally excluded, while 600/1200 dpi need extra parameter tables and CCD/line handling that are not ported yet.
- Preview resolution: the SANE reference notes list 150/300/600/1200 dpi scans as working and 75 dpi as non-functional/buggy. A 75 dpi hardware test produced a garbled image and an invalid carriage position, so the panel uses 150 dpi for live preview instead of 75 dpi.
- Channels: both preview and capture expose Grayscale (Blue channel), Grayscale (Green channel), Grayscale (Red channel), Color (RGB), and Color (estimated RGB). Blue and green produce clean page images. On the tested unit the red channel returns banded data with no page detail, so red grayscale and raw RGB output show red-channel artifacts until the red optical/analog path is repaired or the color setup is resolved. Color (estimated RGB) ignores the broken red plane and rebuilds it from the clean green and white-balanced blue planes (`B_wb = B * 1.047`, `R = (G + B_wb) / 2` for the direct USB pipeline; the native Foxit hook uses `B_wb = B * 237 / 256`, `R = (G + B_wb) / 2`). This produces a clean, neutral, readable image without red bands, but true red-only hues are approximated, so red ink/headings tend toward dark neutral gray.

## Building

Requirements: Windows x64 with .NET Framework 4.x (`csc.exe`), no third-party packages.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

The build creates `CanoScanControlPanel.exe` beside `firmware-0054.bin` and `bottom-limit.txt`.

## Running

1. Place `CanoScanControlPanel.exe`, `firmware-0054.bin`, and `bottom-limit.txt` in the same folder.
2. Start the panel. It scans `Usbscan0` through `Usbscan15`, opens the scanner, and uploads firmware 0054 when the firmware version is not `00000054`.
3. Movement buttons are available when the firmware position is trusted. `Sensor Home` uses the reference sensor-guided home sequence and is enabled when the home sensor reports away.
4. Keep the carriage within the calibrated range. `Set Bottom Limit` stores the current line in `bottom-limit.txt`.
5. Place the carriage at home (line 0, home sensor at home) to enable `Start Live Preview (150 dpi)` and `Capture Full A4 Page to BMP`.
6. After a preview or capture, the panel returns the carriage home automatically with sensor confirmation. If the home move is not confirmed, the panel reports it and leaves movement controls locked until `Sensor Home` confirms home.
7. Captures are written to `%USERPROFILE%\Pictures\Scans\scan-YYYYMMDD-HHMMSS-<dpi>dpi-<channel>.bmp`.

## Hardware and protocol notes

- Scanner I/O uses `CreateFileW` on `\\.\UsbscanN` with `FILE_FLAG_OVERLAPPED`, `IOCTL_SEND_USB_REQUEST` (`0x80002024`), and vendor requests for register and memory access.
- Carriage position uses 2400 lines per inch.
- Scan setup includes AFE offset/gain setup, gamma tables, null shading tables, parameter table upload, and scan ramps.
- Bulk scan reads use 512-byte aligned request lengths and handle the padding bytes on the last chunk.
- The firmware file `firmware-0054.bin` is 39,492 bytes. MD5 hex: `ff0cae403c646b9ae089dc2670379d64`; MD5 base64: `/wyuQDxka5rgidwmcDedZA==`.
- The firmware was extracted from Canon `CNQL1210.DLL` (ScanGear 8.5.1.1) at offset `0x3a8c0`, length `0x9a44`.

## Native scanning from Foxit PDF Editor and other TWAIN applications

The installed Canon TWAIN data source (`C:\Windows\twain_32\CNQ3200`, "CanoScan 3200/3200F") is 32-bit and matches the 32-bit Foxit PDF Editor installation. On Windows 11 x64 the Canon ScanGear stack needs two in-process compatibility fixes to open the scanner:

- `IsWow64Process` is forced to the 32-bit in-process STI path instead of the failing WOW64 path.
- `sti!RpcStiApiLockDevice` is bypassed because the STI/WIA lock manager reports the self-signed installed device as offline.
- `C:\Windows\twain_32\CNQ3200` is added to the process PATH so Canon TWAIN DLLs resolve.

`FoxitNativeLauncher.exe` starts Foxit with those fixes applied in memory and adds the Canon TWAIN folder to PATH. It has two selectable color modes:

- Estimated RGB (default): installs a `GlobalLock` hook in Foxit so large 24-bit BI_RGB scan DIBs returned by Canon TWAIN have the Red plane rebuilt from Green and white-balanced Blue using native Canon TWAIN white balance (`B_wb = B * 237 / 256`, `R = (G + B_wb) / 2`). Grayscale and non-DIB allocations are left unchanged.
- Raw native RGB: skips the estimated-RGB hook so the original Canon TWAIN color output is passed to Foxit untouched, including the faulty red channel.

When launched normally, `FoxitNativeLauncher.exe` shows a mode selection dialog where the user picks Estimated RGB or Raw RGB for that Foxit session; the last choice is remembered as the default. Command-line `--estimated` and `--raw` flags bypass the dialog for automation.

No Foxit files or Windows system files are modified. The `sti!RpcStiApiLockDevice` offset (`0x2A67C`) is specific to the installed 32-bit `sti.dll` build; the log at `%TEMP%\opencode\foxit-native-launcher.log` reports the launch mode and whether all patches applied.

Usage:

1. Close `CanoScanControlPanel.exe` while scanning from Foxit; direct USB access is exclusive.
2. Start Foxit through the `Foxit Native Scan` shortcut or `FoxitNativeLauncher.exe`.
3. In the Foxit Native Scan dialog choose `Estimated RGB` or `Raw RGB`, then click `Launch Foxit`.
4. In Foxit choose Home -> From Scanner -> Scan, select `CanoScan 3200/3200F`, and click Scan.
5. The official ScanGear CS interface opens inside Foxit; click Scan there to create the PDF page directly in Foxit.

Verified: Foxit PDF Editor 12.1.1 (32-bit) opened ScanGear CS through the installed Canon TWAIN source and produced `Untitled.pdf` with the scanned page. Estimated RGB output was verified against a real Canon TWAIN DIB with neutral channel means and exact estimated-RGB values; raw mode leaves the DIB untouched.

## New computer installation

See [SETUP.md](SETUP.md) for the complete clean-install procedure: install the included self-signed x64 Canon CNQ3200 driver package with `setup\install-driver.ps1`, run the control panel so firmware 0054 boots, and use `FoxitNativeLauncher.exe` for native TWAIN scanning from 32-bit applications such as Foxit PDF Editor 12.

## Repository layout

- `SETUP.md` - new Windows 11 x64 computer installation and usage instructions.
- `setup/install-driver.ps1` - elevated installer for the included x64 Canon CNQ3200 driver package, signing trust, and TWAIN PATH entry.
- `driver/canon-x64-build/` - rebuilt x64 CNQ3200 INF package with its locally signed catalog, public test certificate, and Canon ScanGear 8.5.1.1 driver files.
- `CanoScanControlPanel.cs` - panel source.
- `CanoScanControlPanel.exe` - built panel binary.
- `FoxitNativeLauncher.cs` - Foxit TWAIN compatibility launcher source.
- `FoxitNativeLauncher.exe` - built 32-bit launcher that applies the Canon TWAIN compatibility fixes in Foxit's process.
- `firmware-0054.bin` - scanner firmware dependency.
- `bottom-limit.txt` - calibrated bottom limit in lines (`29976`).
- `build.ps1` - build script using the .NET Framework C# compiler.
- `tests/MovementSuite.cs` - movement test suite source.
- `tests/movement-suite-log.txt` - recorded 28/28 movement suite run.
- `reference/cs3200f/` - SANE `cs3200f` backend reference sources used for protocol and motion porting.
- `tools/` - development and diagnostic tools used during protocol exploration.
- `DISCLAIMER.md` - full disclaimer and limitation of liability.

## References and credits

- SANE `cs3200f` backend sources for the Canon CanoScan 3200F, copyright Lauri Pirttiaho and contributors, as preserved in `reference/cs3200f/`. The files retain their original GPL version 2 or later license headers and SANE exception notice.
- Canon ScanGear `CNQL1210.DLL` for firmware version 0054 and protocol reference.
- Windows usbscan driver interface and STI/TWAIN diagnostics used during development.
