# Canon CanoScan 3200F Windows driver stack and control panel

Native Windows 11 x64 stack for the Canon CanoScan 3200F scanner:

- x64 Canon CNQ3200 USB/STI driver package (built from Canon ScanGear 8.5.1.1, locally signed) with the patched TWAIN proxy embedded as `CNQSG85\CISDS.DS` so Windows driver reinstalls keep it.
- Patched ScanGear TWAIN data source (`cisds.ds` proxy) that works system-wide for 32-bit TWAIN applications.
- Color mode popup before ScanGear: Estimated RGB or Raw RGB, with a warning to close the control panel before scanning.
- Control panel with carriage movement, sensor home, 150 dpi live preview, 150/300 dpi A4 capture, auto-home, channel selection, and an on-window warning to close it before scanning in ScanGear.
- Locally built single executable installer `CanoScan3200F-Setup.exe` combining driver, patched TWAIN proxy, firmware 0054, control panel, documentation, and license from local Canon inputs; the installer binary is not redistributed in this repository.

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

This is hardware-specific and may not affect every CanoScan 3200F. Before assuming the scanner is faulty, test with `Grayscale (Red channel)` in the control panel and compare with blue/green. Software cannot recover true red reflectance that the scanner never captured. `Color (estimated RGB)` rebuilds red from the clean green and blue channels to remove banding and produce a clean, neutral, readable image, but red-only inks and headings appear as dark neutral gray rather than true red.

## Single executable installer

Run a locally built `CanoScan3200F-Setup.exe` as administrator. This installer binary is not distributed in this repository because it embeds user-supplied Canon proprietary components; build it locally with `installer\build-installer.ps1` after placing your prepared Canon inputs under `driver/canon-x64-build/` and `firmware-0054.bin`. The installer embeds a compressed payload containing:

- `driver/canon-x64-build/` - locally supplied Canon CNQ3200 x64 driver package, prepared with the patched proxy embedded as `CNQSG85\CISDS.DS`, re-signed catalog `CNQ3200_x64.cat`, and local test signing certificate `CNQ3200_x64_LocalTest.cer`.
- `original/cisds_original.ds` - backup of the original Canon data source, installed as `cisds_original.ds` so the proxy can forward to it.
- `native/cisds_proxy.ds` - patched TWAIN data source installed as `C:\Windows\twain_32\CNQ3200\cisds.ds`.
- Control panel files: `CanoScanControlPanel.exe`, `firmware-0054.bin`, `bottom-limit.txt`, documentation, and license.
- License agreement and third-party notices shown before installation.

Installer actions:

1. Shows the license agreement and third-party notices; installation requires acceptance.
2. Extracts the payload to a temporary folder.
3. Trusts `CNQ3200_x64_LocalTest.cer` in `LocalMachine\Root` and `LocalMachine\TrustedPublisher`.
4. Removes old CNQ3200 driver packages and installs the locally supplied x64 CNQ3200 package bundled into the installer with `pnputil /add-driver ... /install`, then rescans devices. Because the package embeds the patched proxy as `CNQSG85\CISDS.DS`, later Windows driver reinstalls also copy the proxy instead of restoring Canon's original data source.
5. Adds `C:\Windows\twain_32\CNQ3200` to the machine PATH and broadcasts the environment change.
6. Backs up the original Canon data source to `C:\Windows\twain_32\CNQ3200\cisds_original.ds` (if no backup exists) and ensures the patched proxy is installed as `cisds.ds`.
7. Copies the control panel, firmware, documentation, license, and notices to `C:\Program Files\CanoScan3200F`.
8. Creates desktop and Start Menu shortcuts for the control panel.

Silent mode for automation: `CanoScan3200F-Setup.exe --silent --accept-license`. Installation logs are written to `%TEMP%\CanoScan3200F-install.log`.

## System-wide patched ScanGear TWAIN stack

On Windows 11 x64 the 32-bit Canon ScanGear TWAIN stack needs two compatibility fixes to open the scanner under the self-signed x64 driver installation:

- `IsWow64Process` is forced to the 32-bit in-process STI path instead of the failing WOW64 path.
- `sti!RpcStiApiLockDevice` is bypassed because the STI/WIA lock manager reports the self-signed installed device as offline.
- `C:\Windows\twain_32\CNQ3200` must be on the process PATH for Canon TWAIN DLL resolution.

Instead of a per-application launcher, the installer replaces `cisds.ds` with a native 32-bit proxy data source built from `native/twain_proxy.c`:

- `cisds.ds` loads the original Canon data source (backed up as `cisds_original.ds`) and forwards every `DS_Entry` call unchanged.
- On first use in any 32-bit TWAIN application, the proxy applies the two compatibility fixes in that process, sets the DLL directory to `CNQ3200`, and ensures the Canon folder is in the process PATH.
- Before enabling the scanner user interface (`DAT_USERINTERFACE MSG_ENABLEDS` or `MSG_ENABLEDSUIONLY`), the proxy shows a modal color mode dialog:
  - `Estimated RGB (recommended - removes red-channel bands)` - default.
  - `Raw RGB (untouched Canon output - red-channel fault visible)`.
- The dialog also warns the user to close `CanoScanControlPanel` before continuing. If the control panel window is open, the warning changes to an explicit running warning because only one program can use the scanner at a time.
- Clicking `Continue to ScanGear` forwards the call to the original Canon driver, which opens the official ScanGear CS window. Clicking `Cancel` returns `TWRC_CANCEL`.
- In Estimated RGB mode the proxy rewrites 24-bit BI_RGB scan data after the original driver returns it, using native Canon TWAIN white balance (`B_wb = B * 237 / 256`, `R = (G + B_wb) / 2`). It supports native DIB transfer, TWAIN memory transfer, and BMP file transfer. Grayscale data and Raw RGB mode are left untouched.
- No Foxit-specific launcher or shortcut is required. Any 32-bit TWAIN application that invokes scanning on `CanoScan 3200/3200F` goes through the patched ScanGear path and shows the mode popup before ScanGear.
- 64-bit TWAIN applications, 64-bit WIA drivers, and the modern Windows Scan app are not covered; this Canon package provides a 32-bit TWAIN data source only.
- Close `CanoScanControlPanel.exe` before scanning with ScanGear or another TWAIN application; direct USB access is exclusive. The control panel shows a permanent warning on its window, and the proxy popup shows an extra warning if it detects the panel is still open. If the popup is missing and ScanGear reports `Cannot communicate with scanner`, close the control panel and rerun the updated installer; an older driver reinstall may have overwritten `cisds.ds` with Canon's original file. The embedded proxy in the rebuilt driver package prevents future reinstalls from undoing the patch.
- Diagnostics are logged to `%TEMP%\canoscan3200f-twain-proxy.log`. The `sti!RpcStiApiLockDevice` offset `0x2A67C` matches the installed 32-bit `sti.dll` build; a Windows update that changes `sti.dll` requires updating that offset.

## Control panel

- Movement uses the reference move ramp (`r_mcurve`), motor level 3 (`r_motor`), relative `0x23` down and `0x24` up moves with exact target polling, and clamping to the saved bottom limit.
- Safe range: 0.05 in (120 lines) to 12.49 in (29976 lines) with the included `bottom-limit.txt`. The movement suite passed 28 of 28 tests across this range.
- Live preview: 150 dpi grayscale (Blue or Green), 1240 x 1754 output pixels, painting rows while bulk data arrives.
- Full captures: 150 dpi (1240 x 1754) and 300 dpi (2480 x 3508) BMP under `Pictures\Scans`.
- After preview or capture finishes, the panel runs the reference sensor-guided home sequence `0x71` and waits for line 0 plus home sensor confirmation before re-enabling scan controls.
- Channels: both preview and capture expose Grayscale (Blue channel), Grayscale (Green channel), Grayscale (Red channel), Color (RGB), and Color (estimated RGB). The direct USB estimated mode uses `B_wb = B * 1.047`, `R = (G + B_wb) / 2`, matching the direct-USB channel balance.
- The bottom of the control panel window carries a bold warning: close the control panel before scanning with ScanGear or another TWAIN/WIA application.
- DPI choices: 150 and 300 dpi are exposed and verified. The SANE reference lists 75/150/300/600/1200; 75 dpi is marked non-functional/buggy and excluded, while 600/1200 need additional parameter tables and CCD handling not ported yet.

## Building from source

Requirements: Windows x64, .NET Framework 4.x (`csc.exe`), and for the native proxy Visual Studio Build Tools with the x86 C compiler (`cl.exe`).

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\native\build-native.ps1
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```

`installer\build-installer.ps1` calls `setup\prepare-driver-package.ps1`, which saves the original Canon `CISDS.DS` once as `driver\cisds_original.ds`, copies `native\cisds_proxy.ds` into `driver\canon-x64-build\CNQSG85\CISDS.DS`, regenerates `CNQ3200_x64.cdf` and the signed `CNQ3200_x64.cat`, and updates `CNQ3200_x64_LocalTest.cer` from a local test signing key stored as ignored `driver\CNQ3200_x64_LocalTest.pfx`. This is why the rebuilt driver package keeps the proxy after Windows reinstalls the device. The public certificate is trusted by the installer before `pnputil` adds the package.

Outputs:

- `CanoScanControlPanel.exe` - control panel.
- `native\cisds_proxy.ds` - 32-bit native TWAIN proxy data source.
- `CanoScan3200F-Setup.exe` - single executable installer with embedded payload and license.

The included `setup\install-driver.ps1` provides a scripted driver and proxy install without the installer UI for development machines.

## Hardware and protocol notes

- Scanner I/O uses `CreateFileW` on `\\.\UsbscanN` with `FILE_FLAG_OVERLAPPED`, `IOCTL_SEND_USB_REQUEST` (`0x80002024`), and vendor requests for register and memory access.
- Carriage position uses 2400 lines per inch.
- Scan setup includes AFE offset/gain setup, gamma tables, null shading tables, parameter table upload, and scan ramps.
- Bulk scan reads use 512-byte aligned request lengths and handle padding bytes on the last chunk.
- The firmware file `firmware-0054.bin` is 39,492 bytes. MD5 hex: `ff0cae403c646b9ae089dc2670379d64`; MD5 base64: `/wyuQDxka5rgidwmcDedZA==`.
- The firmware was extracted from Canon `CNQL1210.DLL` (ScanGear 8.5.1.1) at offset `0x3a8c0`, length `0x9a44`.

## Repository layout

- `CanoScanControlPanel.cs` / `CanoScanControlPanel.exe` - control panel source and binary.
- `build.ps1` - control panel build script.
- `native/twain_proxy.c`, `native/twain_proxy.def` - native patched TWAIN proxy data source source files.
- `native/cisds_proxy.ds` - built 32-bit TWAIN proxy.
- `native/build-native.ps1` - native proxy build script.
- `native/test_proxy_local.c` - local DIB/memory transform and dialog test harness.
- `installer/CanoScan3200FSetup.cs`, `installer/installer.manifest`, `installer/build-installer.ps1` - single executable installer source, elevation manifest, and build script.
- `bottom-limit.txt` - calibrated bottom limit in lines (`29976`).
- `driver/` - local-only proprietary input directory, ignored by git; place the prepared x64 Canon CNQ3200 INF package under `driver/canon-x64-build/` before building the installer.
- `firmware-0054.bin` - local-only proprietary Canon firmware input, ignored by git; extract it locally from a legally obtained Canon ScanGear 8.5.1.1 `CNQL1210.DLL`.
- `setup/install-driver.ps1` - scripted driver/proxy installer.
- `setup/prepare-driver-package.ps1` - embeds the patched proxy in the local Canon driver package and regenerates/signs its catalog with the local test certificate.
- `tests/MovementSuite.cs`, `tests/movement-suite-log.txt` - movement test suite and recorded 28/28 run.
- `reference/cs3200f/` - SANE `cs3200f` backend reference sources used for protocol and motion porting.
- `tools/` - development and diagnostic tools used during protocol exploration.
- `LICENSE` - GNU General Public License version 2.
- `THIRD_PARTY_NOTICES.md` - third-party and proprietary component notices.
- `DISCLAIMER.md` - full disclaimer and limitation of liability.
- `SETUP.md` - new-computer installation and usage instructions.

## License

The original project source code is licensed under the GNU General Public License, version 2 or any later version. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

This repository does not redistribute Canon proprietary driver binaries, Canon data files, ICC profiles, or extracted Canon firmware. The Canon ScanGear 8.5.1.1 files and firmware 0054 are proprietary Canon components and are not covered by the GPL. A locally built installer that bundles them is also not part of this repository; redistributing an installer containing Canon files may require permission from Canon.

The SANE `cs3200f` reference files under `reference/cs3200f/` retain their original GPL version 2 or later license headers and SANE exception notice.

## References and credits

- SANE `cs3200f` backend sources for the Canon CanoScan 3200F, copyright Lauri Pirttiaho and contributors, as preserved in `reference/cs3200f/`.
- Canon ScanGear `CNQL1210.DLL` for firmware version 0054 and protocol reference.
- Windows usbscan driver interface and STI/TWAIN diagnostics used during development.
