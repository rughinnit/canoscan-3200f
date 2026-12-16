# Canon CanoScan 3200F Windows driver stack and control panel

Native Windows 11 x64 stack for the Canon CanoScan 3200F scanner:

- x64 Canon CNQ3200 USB/STI driver package (built from Canon ScanGear 8.5.1.1, locally signed) with the patched TWAIN proxy embedded as `CNQSG85\CISDS.DS` so Windows driver reinstalls keep it.
- Patched ScanGear TWAIN data source (`cisds.ds` proxy) that works system-wide for 32-bit TWAIN applications.
- Color mode popup before ScanGear: Estimated RGB or Raw RGB, optional fine color and strip-repair checkboxes, and a warning to close the control panel before scanning.
- Control panel with carriage movement, sensor home, 150 dpi live preview, 150/300 dpi A4 capture, auto-home, channel selection, automatic adaptive lamp warm-up measured with Canon's 600 dpi level-scan settle check and a detailed timestamped log, an `Open ScanGear` button that launches the native ScanGear TWAIN UI and prompts for a save folder for each scanned page, a docked right-side Advanced settings panel with synchronized sliders and numeric fields whose changes apply live to the preview and save automatically, and an on-window warning to close it before scanning in ScanGear.
- Locally built single executable installer `CanoScan3200F-Setup.exe` combining driver, patched TWAIN proxy, firmware 0054, control panel, documentation, and license from local Canon inputs; the installer binary is not redistributed in this repository.

## New computer setup for a new user

A new user with a new Windows 11 x64 computer must build the installer locally because this repository does not redistribute Canon proprietary driver files, Canon firmware, or a ready-made `CanoScan3200F-Setup.exe`.

If someone already gave you a locally built `CanoScan3200F-Setup.exe` and you trust it, skip to Step 5. Check with Canon whether sharing an installer containing Canon files is permitted before passing one to someone else.

### What you need

- Windows 11 x64 PC with .NET Framework 4.x (included in Windows 11).
- Administrator rights on the PC for running the installer.
- Canon CanoScan 3200F/3200 connected by USB with its power supply.
- A legally obtained original Canon ScanGear CS 8.5.1.1 package: `SetupSG.exe` from the `3200fvst8511a_xpen` folder (on the original Canon CD or from a legitimate Canon download/archive). The included `README.TXT` identifies it as ScanGear CS 8.5.1.1 for the CanoScan 3200/3200F.
- 7-Zip (`7z.exe`) to extract `SetupSG.exe`.
- Windows SDK tools `makecat.exe` and `signtool.exe` (installing Visual Studio Build Tools 2022 with the Windows 11 SDK provides them). The C++ compiler is only needed if you rebuild the native proxy; the repository already includes the built proxy `native\cisds_proxy.ds`.
- A 32-bit TWAIN scanning application, for example 32-bit Foxit PDF Editor.
- Git, or download the repository ZIP and extract it, then open PowerShell in the repository folder.

### Step 1: Get the repository

```powershell
git clone https://github.com/rughinnit/canoscan-3200f.git
cd canoscan-3200f
```

### Step 2: Prepare the local Canon driver and firmware inputs

Run the preparation script with the path to your original Canon `SetupSG.exe`:

```powershell
powershell -ExecutionPolicy Bypass -File .\setup\prepare-canon-inputs.ps1 -SetupExe "C:\path\to\SetupSG.exe"
```

The script:

- Extracts `SetupSG.exe` with 7-Zip.
- Copies the Canon driver package to `driver\canon-x64-build\`.
- Saves the original Canon INF as `driver\canon-x64-build\CNQ3200.INF.orig` and writes the x64-compatible `CNQ3200.INF`.
- Extracts firmware 0054 from `driver\canon-x64-build\CNQ3200\CNQL1210.DLL` to `firmware-0054.bin` and verifies the MD5 hash `ff0cae403c646b9ae089dc2670379d64`.

If you rerun this step later, add `-Force` to replace the existing `driver\canon-x64-build\` directory.

### Step 3: Build the installer

```powershell
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```

This builds `CanoScanControlPanel.exe`, embeds the patched TWAIN proxy into the driver package as `CNQSG85\CISDS.DS`, saves the original Canon data source as `driver\cisds_original.ds`, regenerates and re-signs `CNQ3200_x64.cat` with a local test certificate, and produces `CanoScan3200F-Setup.exe` in the repository folder. Check the output for `Built ... CanoScan3200F-Setup.exe`.

### Step 4: Run the installer as administrator

Double-click `CanoScan3200F-Setup.exe`, approve the UAC prompt, read the license agreement and third-party notices, check `I accept the license agreement and third-party notices`, and click `Install`.

The installer:

- Trusts the included local test certificate `CNQ3200_x64_LocalTest.cer` in `LocalMachine\Root` and `LocalMachine\TrustedPublisher`. Only trust a certificate from a build you trust.
- Removes old CNQ3200 driver packages and installs the new x64 package with the patched proxy embedded in `CNQSG85\CISDS.DS`.
- Rescans devices, adds `C:\Windows\twain_32\CNQ3200` to the machine PATH, backs up the original Canon data source as `cisds_original.ds`, and ensures the patched proxy is `cisds.ds`.
- Copies the control panel, firmware, documentation, and license to `C:\Program Files\CanoScan3200F` and creates desktop and Start Menu shortcuts.

Installation is logged to `%TEMP%\CanoScan3200F-install.log`.

### Step 5: Test with the control panel

Launch `CanoScan Control Panel` from the desktop or Start Menu and check:

- On first connect the panel detects the scanner and shows `Position: 0 lines` and `Idle at home`.
- On first use with a scanner whose firmware is not `00000054`, the panel uploads the bundled `firmware-0054.bin` automatically.
- The panel automatically runs an adaptive lamp warm-up before enabling scan buttons. It uses the Canon reference `r_lamp_settle` method: stationary 600 dpi line scans at line 420, repeated 5 seconds apart, until the summed min/max channel drift is below 3, then returns the carriage home. The bottom `Warm-up and scan preparation` area shows a `Warm up lamp` button, a `Max warm-up (s)` field (10..600, default 180), a short plain-language status explaining what the lamp test is doing, and a detailed timestamped log covering firmware check/upload, lamp-on control, AFE/gamma/shading setup, 600 dpi tables, each scan's red/green/blue brightness ranges, each stability drift value, and auto-home. `Full log...` opens the complete timestamped log in a scrollable window with `Copy log`; the log is not truncated. An already warm lamp typically settles in about 5 to 10 seconds; a cold lamp keeps sampling until it stabilizes or the maximum wait is reached. Preview and capture stay disabled until warm-up completes so an immediately powered-on scanner does not produce a bad scan.
- Select `Color (estimated RGB)` (or a grayscale channel) in the Preview channel dropdown and start `Start Live Preview (150 dpi)`. The right side of the main window is the always-visible Advanced settings panel: each numeric field has a synchronized slider, and color or strip repair controls apply live to the running or completed preview by reprocessing the buffered raw lines without rescanning; changes also save automatically for later scans.
- Verify strip removal and color adjustments only inside the control panel live preview. Do not open ScanGear or another TWAIN application while the control panel is open.
- Try `Capture Full A4 Page to BMP` and confirm an image is saved under `%USERPROFILE%\Pictures\Scans`.
- Close the control panel completely before moving to Step 6.
- The bottom of the panel shows a red warning: close the control panel before scanning with ScanGear or another TWAIN application.

### Step 6: Scan using the panel's Open ScanGear button or a 32-bit TWAIN application

The control panel includes an `Open ScanGear` button, so a separate TWAIN application such as Foxit is not required.

1. Wait until the panel shows `Lamp: warm (...)` and the `Open ScanGear` button is enabled.
2. Click `Open ScanGear`. The panel releases its USB handle, minimizes itself, starts the bundled 32-bit `ScanGearLauncher.exe`, and opens the native ScanGear CS UI through the patched TWAIN stack.
3. In the ScanGear popup choose `Estimated RGB` or `Raw RGB`; saved fine color and strip-repair settings apply automatically. Use ScanGear CS to preview/scan pages. When a scan completes, a folder picker appears asking where to save the page; it starts in the last chosen folder (default `%USERPROFILE%\Pictures\Scans`) and remembers the folder you select. The page is saved as `scangear-YYYYMMDD-HHMMSS.bmp` inside that folder. If the folder picker is cancelled, the page is saved in the remembered/default folder.
4. Close ScanGear when finished. The panel restores itself and shows the last saved ScanGear image. The panel stays disabled while ScanGear is running and reopens the scanner automatically afterward.

You can still scan from a separate 32-bit TWAIN application instead of using the button. In that case:

1. Make sure `CanoScanControlPanel.exe` is closed completely. Never scan with ScanGear while the control panel is open; only one program can use the scanner at a time.
2. Open a 32-bit TWAIN application and start a scan from the installed `CanoScan 3200/3200F` source.
3. The patched proxy shows the `CanoScan 3200F - Color Mode` popup before ScanGear opens. Choose `Estimated RGB (recommended - removes red-channel bands)` or `Raw RGB`; the saved fine color and strip repair settings are used automatically, and the popup checkboxes let you enable/disable them for this session. Click `Continue to ScanGear`. If a warning message box says `CanoScanControlPanel is currently running`, close the control panel and click `Retry`, or click `Cancel` to abort.
4. Use ScanGear to scan the page.
5. Fine color values and strip repair mode/position/width/strength are adjusted in the docked right-side Advanced settings panel while previewing. The TWAIN popup shares the same saved settings after the panel is closed; do not try to adjust or verify them in ScanGear while the control panel is open.

### New-user troubleshooting

- `Missing local Canon driver package` or `Could not find the Canon CNQ3200 driver layout`: your `SetupSG.exe` path is wrong or is not the original ScanGear CS 8.5.1.1 package. Rerun Step 2 with the correct file.
- `Windows SDK tool not found: makecat.exe` or `signtool.exe`: install the Windows SDK / Visual Studio Build Tools with the Windows 11 SDK and rerun Step 3.
- Driver installation fails: confirm you ran the installer as administrator, close other scanner applications, and read `%TEMP%\CanoScan3200F-install.log`.
- The color popup is missing or ScanGear says `Cannot communicate with scanner`: close `CanoScanControlPanel.exe`, check that `C:\Windows\twain_32\CNQ3200\cisds.ds` is the patched proxy (153,088 bytes if built from current source; older releases were 150,016 or 145,408 bytes) and `cisds_original.ds` exists, then rerun the installer as administrator.
- The control panel works but your scanning app cannot see the scanner: use a 32-bit TWAIN application. 64-bit TWAIN, 64-bit WIA drivers, and the modern Windows Scan app are not supported by this package.
- If you rebuild the native proxy again, run `powershell -ExecutionPolicy Bypass -File .\native\build-native.ps1`, which requires the C++ Build Tools compiler with x86 support, then rerun Step 3.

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

## CanoScan Toolbox is not used

`CanoScan Toolbox Ver4.5` is a separate legacy Canon utility/installer that is sometimes bundled with the scanner software on the original CD or downloads. This project does not use, launch, bundle, or install CanoScan Toolbox.

- The only Canon scanning application used by this stack is ScanGear CS 8.5.1.1, reached through the TWAIN data source (`cisds.ds` proxy) and the ScanGear files in `C:\Windows\twain_32\CNQ3200`.
- The control panel communicates with the scanner directly over USB through `usbscan.sys`; it does not depend on Toolbox.
- Do not install CanoScan Toolbox on a new computer for this stack. If Toolbox is already installed, uninstall it through Windows Settings > Installed apps or Control Panel. Removing Toolbox does not remove or affect ScanGear CS, the CNQ3200 driver, or the patched TWAIN stack.
- Do not delete the ScanGear folder `C:\Windows\twain_32\CNQ3200` or the `Canon\ScanGear` registry keys when removing Toolbox.

## Single executable installer

Run a locally built `CanoScan3200F-Setup.exe` as administrator. This installer binary is not distributed in this repository because it embeds user-supplied Canon proprietary components; build it locally with `setup\prepare-canon-inputs.ps1` and `installer\build-installer.ps1` as described in "New computer setup for a new user" above. The installer embeds a compressed payload containing:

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
- The dialog includes a warning line telling the user to close `CanoScanControlPanel` before continuing. If the control panel window is running when the scan is about to start, the proxy also shows a blocking warning message box with Retry/Cancel: close `CanoScanControlPanel`, then click Retry to continue, or click Cancel to abort the scan. Only one program can use the scanner at a time.
- The dialog also exposes optional checkboxes for fine color controls and vertical strip repair. The TWAIN path reads the shared settings saved from the control panel, including strip repair mode and the fine color values; disabling fine color restores the legacy `B_wb = B * 237 / 256`, `R = (G + B_wb) / 2` estimate.
- Clicking `Continue to ScanGear` forwards the call to the original Canon driver, which opens the official ScanGear CS window. Clicking `Cancel` returns `TWRC_CANCEL`.
- In Estimated RGB mode the proxy rewrites 24-bit BI_RGB scan data after the original driver returns it. With fine color enabled (default) it uses a neutral-axis color estimate with optional tint/brightness/contrast controls; with fine color disabled it uses the legacy native Canon TWAIN white balance. Strip repair can independently repair calibrated native columns, multiple manual column strips, or isolated 1 px lines before conversion, and can be turned off. It supports native DIB transfer, TWAIN memory transfer, and BMP file transfer. Grayscale data is not color-transformed; Raw RGB skips color estimation unless strip repair is enabled.
- No Foxit-specific launcher or shortcut is required. Any 32-bit TWAIN application that invokes scanning on `CanoScan 3200/3200F` goes through the patched ScanGear path and shows the mode popup before ScanGear.
- 64-bit TWAIN applications, 64-bit WIA drivers, and the modern Windows Scan app are not covered; this Canon package provides a 32-bit TWAIN data source only.
- Close `CanoScanControlPanel.exe` before scanning with ScanGear or another TWAIN application; direct USB access is exclusive. The control panel shows a permanent warning on its window, and the proxy popup shows an extra warning if it detects the panel is still open. If the popup is missing and ScanGear reports `Cannot communicate with scanner`, close the control panel and rerun the updated installer; an older driver reinstall may have overwritten `cisds.ds` with Canon's original file. The embedded proxy in the rebuilt driver package prevents future reinstalls from undoing the patch.
- Diagnostics are logged to `%TEMP%\canoscan3200f-twain-proxy.log`. The `sti!RpcStiApiLockDevice` offset `0x2A67C` matches the installed 32-bit `sti.dll` build; a Windows update that changes `sti.dll` requires updating that offset.

## Control panel

- Movement uses the reference move ramp (`r_mcurve`), motor level 3 (`r_motor`), relative `0x23` down and `0x24` up moves with exact target polling, and clamping to the saved bottom limit.
- Safe range: 0.05 in (120 lines) to 12.49 in (29976 lines) with the included `bottom-limit.txt`. The movement suite passed 28 of 28 tests across this range.
- Live preview: 150 dpi grayscale (Blue or Green), 1240 x 1754 output pixels, painting rows while bulk data arrives. The preview is zoomable from fit (1x) up to 16x with the toolbar buttons, `Fit`, `100%` actual-pixel view, or mouse wheel zoom centered on the cursor. When zoomed, pan with Ctrl+left-drag, middle-drag, or left-drag while strip picking is off. Strip overlays and click/drag strip picking stay aligned at any zoom level.
- Full captures: 150 dpi (1240 x 1754) and 300 dpi (2480 x 3508) BMP under `Pictures\Scans`.
- The `Position:` label updates live during preview and capture from the scan lines received so far, then tracks the actual status-register position down to 0 during auto-home.
- Automatic adaptive warm-up runs on connect and disables preview/capture until complete. `Warm up lamp` can re-run it manually; `Max warm-up (s)` is adjustable from 10 to 600 seconds (default 180) and caps how long the measured settle may take. Lamp-on uses the Canon reference watchdog write to `0x0050`, lamp control registers `0xFFB0`/`0xFFB1`/`0xFFBF`, and the `0x002B` index 1 `0xFF 0x00` high-lamp command so the lamp is still relit correctly after ScanGear or another driver session. The warm-up ports Canon `r_lamp_settle`: AFE lamp offsets 0x60 and gains 0x4B, stationary 600 dpi color level scans on one line at carriage line 420, a 5-second wait between samples, and a settle condition of `|sum of R/G/B min and max changes| < 3`, up to 30 checks, followed by the reference sensor-guided home sequence. The detailed log records firmware verification/upload, lamp high control, each scan's R/G/B min..max levels, each settle diff, the final settle time, and auto-home. Regular preview and capture still perform the existing per-scan 900 ms lamp settle before AFE/gamma/shading setup, scan tables/ramps, scan command, data completion, state reset, and auto-home confirmation.
- After preview or capture finishes, the panel runs the reference sensor-guided home sequence `0x71` and waits for line 0 plus home sensor confirmation before re-enabling scan controls.
- Channels: both preview and capture expose Grayscale (Blue channel), Grayscale (Green channel), Grayscale (Red channel), Color (RGB), and Color (estimated RGB). The estimated mode uses the optional fine color pipeline when enabled, or the legacy direct-USB formula `B_wb = B * 1.047`, `R = (G + B_wb) / 2` when fine color is disabled.
- The right side of the main window contains a docked Advanced settings panel: fine color controls (enable/disable, color strength 0..1000 default 75, red blend 0..100 default 50, magenta/green tint -255..255, yellow/blue tint -255..255, brightness -255..255, contrast 0..500, direct-USB green/blue stagger alignment), and vertical strip repair (enable/disable, calibrated scanner columns default, interactive manual strips, auto isolated 1 px lines, strength 0..1000 default 100). Every numeric adjustment has both a slider and a synchronized numeric input field. Strength fields are not limited to 100%; values above 100% apply extrapolated correction. While the preview is running or after it completes, changes are applied immediately and the preview is rebuilt from the buffered raw lines without rescanning; captures use the settings active when the capture starts. All corrections can be disabled independently; settings save automatically to `HKCU\Software\CanoScan3200F\ScanSettings` with installer defaults in `HKLM\Software\CanoScan3200F\Defaults`, and the TWAIN proxy reads the same settings. Calibrated strip tables are matched to the tested scanner unit.
- Interactive manual strips: select `Manual strips (click/drag preview)` and enable `Pick strips on preview`. In the preview, click a vertical strip to add it with the `New strip width`, or press and drag horizontally across a strip to set both its position and width from the drag. Multiple strips can be added; red overlays show each selected band on the preview, and the strip list lets you remove one or clear all. Every added strip is applied independently in preview and capture, and the TWAIN proxy reads the same saved strip list. Enable `Also apply calibrated scanner columns in manual mode` to apply the built-in calibrated per-channel columns first and then the manual strips on top; this option is saved and honored by both the panel pipeline and the patched TWAIN proxy.
- Verify adjustments only in the control panel live preview. Close the panel completely before using ScanGear or another TWAIN application; do not test ScanGear while the panel is running.
- The bottom of the control panel window carries a bold warning: close the control panel before scanning with ScanGear or another TWAIN/WIA application.
- DPI choices: 150 and 300 dpi are exposed and verified. The SANE reference lists 75/150/300/600/1200; 75 dpi is marked non-functional/buggy and excluded, and 1200 needs additional CCD handling not ported yet. 600 dpi is supported only internally for the adaptive lamp level scan, while full-page 600 dpi scanning is not exposed.

## Building from source

Requirements: Windows x64, .NET Framework 4.x (`csc.exe`), and for the native proxy Visual Studio Build Tools with the x86 C compiler (`cl.exe`).

```powershell
powershell -ExecutionPolicy Bypass -File .\setup\prepare-canon-inputs.ps1 -SetupExe "C:\path\to\SetupSG.exe"
powershell -ExecutionPolicy Bypass -File .\installer\build-installer.ps1
```

`setup\prepare-canon-inputs.ps1` extracts the original Canon `SetupSG.exe`, creates the x64 driver input tree under `driver\canon-x64-build\`, and extracts `firmware-0054.bin`. `installer\build-installer.ps1` then builds `CanoScanControlPanel.exe`, calls `setup\prepare-driver-package.ps1`, and compiles the installer. `setup\prepare-driver-package.ps1` saves the original Canon `CISDS.DS` once as `driver\cisds_original.ds`, copies `native\cisds_proxy.ds` into `driver\canon-x64-build\CNQSG85\CISDS.DS`, regenerates `CNQ3200_x64.cdf` and the signed `CNQ3200_x64.cat`, and updates `CNQ3200_x64_LocalTest.cer` from a local test signing key stored as ignored `driver\CNQ3200_x64_LocalTest.pfx`. This is why the rebuilt driver package keeps the proxy after Windows reinstalls the device. The public certificate is trusted by the installer before `pnputil` adds the package.

Optional developer rebuilds:

```powershell
powershell -ExecutionPolicy Bypass -File .\native\build-native.ps1
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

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
- `ScanGearLauncher.cs` / `ScanGearLauncher.exe` - 32-bit TWAIN launcher used by the panel's `Open ScanGear` button to show ScanGear CS, prompt for a save folder for each acquired page, and save the BMP there.
- `ScanPipeline.cs`, `AdvancedSettingsPanel.cs` - optional color estimation, strip repair, shared settings storage, and the docked right-side live settings panel with sliders and numeric fields.
- `build.ps1`, `build-scangear.ps1` - control panel and 32-bit ScanGear launcher build scripts.
- `native/twain_proxy.c`, `native/twain_proxy.def` - native patched TWAIN proxy data source source files.
- `native/cisds_proxy.ds` - built 32-bit TWAIN proxy.
- `native/build-native.ps1` - native proxy build script.
- `native/test_proxy_local.c` - local DIB/memory transform and dialog test harness.
- `installer/CanoScan3200FSetup.cs`, `installer/installer.manifest`, `installer/build-installer.ps1` - single executable installer source, elevation manifest, and build script.
- `bottom-limit.txt` - calibrated bottom limit in lines (`29976`).
- `driver/` - local-only proprietary input directory, ignored by git; `setup\prepare-canon-inputs.ps1` creates `driver\canon-x64-build\` from your original Canon `SetupSG.exe`.
- `firmware-0054.bin` - local-only proprietary Canon firmware input, ignored by git; `setup\prepare-canon-inputs.ps1` extracts it from the Canon `CNQL1210.DLL`.
- `setup/install-driver.ps1` - scripted driver/proxy installer.
- `setup/prepare-canon-inputs.ps1` - extracts the original Canon `SetupSG.exe`, prepares the x64 driver input tree, and extracts/verifies `firmware-0054.bin`.
- `setup/prepare-driver-package.ps1` - embeds the patched proxy in the local Canon driver package and regenerates/signs its catalog with the local test certificate.
- `tests/MovementSuite.cs`, `tests/movement-suite-log.txt` - movement test suite and recorded 28/28 run.
- `reference/cs3200f/` - SANE `cs3200f` backend reference sources used for protocol and motion porting.
- `tools/` - development and diagnostic tools used during protocol exploration.
- `LICENSE` - GNU General Public License version 2.
- `THIRD_PARTY_NOTICES.md` - third-party and proprietary component notices.
- `DISCLAIMER.md` - full disclaimer and limitation of liability.
- `SETUP.md` - new-computer installation and usage instructions.

## License

Copyright (C) 2026 rughinnit.

The original project source code is licensed under the GNU General Public License, version 2 or any later version. Project source files carry `Copyright (C) 2026 rughinnit` and `SPDX-License-Identifier: GPL-2.0-or-later` headers. See [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). The `LICENSE` file is present in every commit of the repository history.

This repository does not redistribute Canon proprietary driver binaries, Canon data files, ICC profiles, or extracted Canon firmware. The Canon ScanGear 8.5.1.1 files and firmware 0054 are proprietary Canon components and are not covered by the GPL. A locally built installer that bundles them is also not part of this repository; redistributing an installer containing Canon files may require permission from Canon.

The SANE `cs3200f` reference files under `reference/cs3200f/` retain their original GPL version 2 or later license headers and SANE exception notice.

## References and credits

- SANE `cs3200f` backend sources for the Canon CanoScan 3200F, copyright Lauri Pirttiaho and contributors, as preserved in `reference/cs3200f/`.
- Canon ScanGear `CNQL1210.DLL` for firmware version 0054 and protocol reference.
- Windows usbscan driver interface and STI/TWAIN diagnostics used during development.
