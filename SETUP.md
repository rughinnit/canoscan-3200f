# Installing the Canon CanoScan 3200F stack on a new Windows 11 x64 PC

The stack is installed with one executable installer:

`CanoScan3200F-Setup.exe`

It contains the x64 Canon driver package, the local signing certificate, the patched ScanGear TWAIN proxy, firmware 0054, the control panel, documentation, license, and third-party notices.

Because the installer bundles Canon proprietary driver files and firmware, `CanoScan3200F-Setup.exe` is built locally and is not redistributed in the public repository. If you do not already have `CanoScan3200F-Setup.exe`, first follow "New computer setup for a new user" in `README.md`: obtain the original Canon ScanGear CS 8.5.1.1 `SetupSG.exe`, run `setup\prepare-canon-inputs.ps1 -SetupExe "C:\path\to\SetupSG.exe"`, then run `installer\build-installer.ps1`. Check with Canon whether redistribution of an installer containing their files is permitted before sharing it.

## Requirements

- Windows 11 x64 with .NET Framework 4.x (built in).
- Administrator rights for installation.
- Canon CanoScan 3200F/3200 connected by USB with its power supply.
- Any 32-bit TWAIN scanning application (for example Foxit PDF Editor 12 is 32-bit).
- Do not install `CanoScan Toolbox`; it is a separate legacy Canon utility that this stack does not use. ScanGear CS is the Canon scanner application used through TWAIN.

## Step 1: Run the installer

Double-click `CanoScan3200F-Setup.exe` and approve the UAC prompt. Read the license agreement and third-party notices, check `I accept the license agreement and third-party notices`, and click `Install`.

The installer:

1. Trusts `CNQ3200_x64_LocalTest.cer` in `LocalMachine\Root` and `LocalMachine\TrustedPublisher`.
2. Removes old CNQ3200 driver packages and installs the locally supplied x64 CNQ3200 package bundled into the installer. The package contains the patched proxy as `CNQSG85\CISDS.DS`, so later Windows device reinstalls keep the proxy.
3. Rescans devices and adds `C:\Windows\twain_32\CNQ3200` to the machine PATH.
4. Backs up the original Canon `cisds.ds` to `C:\Windows\twain_32\CNQ3200\cisds_original.ds` (from the bundled original backup) and ensures the patched proxy is installed as `cisds.ds`.
5. Copies the control panel, firmware, default `bottom-limit.txt`, and documentation to `C:\Program Files\CanoScan3200F`.
6. Creates `CanoScan Control Panel` shortcuts on the desktop and Start Menu.

The catalog is signed by the local test certificate `CN=CanoScan 3200F x64 Local Test` included in the package. `setup\prepare-driver-package.ps1` creates or reuses a local signing key `driver\CNQ3200_x64_LocalTest.pfx` (ignored by git), updates the public `CNQ3200_x64_LocalTest.cer`, regenerates the catalog, and signs it. The installer trusts that public certificate in `LocalMachine\Root` and `LocalMachine\TrustedPublisher` before adding the driver package.

## Step 2: Run the control panel

The installer offers a `Launch Control Panel` button when finished; otherwise start `CanoScan Control Panel` from the desktop or Start Menu.

- On first connect the panel detects `\\.\Usbscan0` through `\\.\Usbscan15`, checks the firmware version, and uploads `firmware-0054.bin` when the version is not `00000054`. Firmware verification/upload is logged in the warm-up area.
- Verify `Position: 0 lines`, `Idle at home (sensor: at home)`.
- Automatic adaptive warm-up starts on connect and uses Canon's 600 dpi level-scan settle check: stationary line scans at line 420, 5 seconds apart, until the summed R/G/B min and max drift is below 3, then auto-home. Preview and capture stay disabled until warm-up completes. The bottom `Warm-up and scan preparation` area shows the `Warm up lamp` button, `Max warm-up (s)` (10..600, default 180), a plain-language status describing the current stage and result, and a detailed timestamped log with firmware info, every lamp-test channel range, every stability drift, and auto-home status. `Full log...` opens the complete scrollable timestamped log with `Copy log`; entries are not discarded when the small on-window log fills. Wait for `Lamp: warm (settled in ...)` before scanning; an already warm lamp usually settles in about 5 to 10 seconds, while a cold lamp waits until measured stable or the maximum time is reached.
- Movement controls include Up/Down by step, Go to position, Sensor Home, Jog Up/Down 0.01 in, and Set Bottom Limit.
- `Start Live Preview (150 dpi)` streams and paints rows as the carriage moves, updates the live `Position:` line count while scanning and while homing, then automatically returns the carriage home.
- `Capture Full A4 Page to BMP` saves 150 or 300 dpi captures to `%USERPROFILE%\Pictures\Scans`, displays the saved image in the preview window, updates the live position count during the scan and auto-home, and returns home.
- Each scan logs detailed preparation stages: home check, 900 ms lamp settle, AFE offsets/gains, gamma identity, null shading, scan tables/ramps, scan command, data complete, reset, and auto-home confirmation. The warm-up log is scrollable for older lines.
- The bottom of the control panel window shows a bold red warning: close the control panel before scanning with ScanGear or another TWAIN/WIA application. Only one program can use the scanner at a time.
- The right side of the main control panel contains an always-visible live settings panel for optional fine color controls and vertical strip repair. Each numeric field has a synchronized slider. Changes apply immediately to the preview and save automatically. Close the panel before using ScanGear or another TWAIN application. See "Optional fine controls and strip repair" below.
- The `Open ScanGear` button launches the bundled 32-bit `ScanGearLauncher.exe` and the native ScanGear CS UI. When a scan completes, a folder picker asks where to save the page; the selected folder is remembered and the BMP is saved there. Closing ScanGear restores the panel and shows the last saved image.

## Step 3: Scan using Open ScanGear or a 32-bit TWAIN application

The panel has an `Open ScanGear` button. It releases the panel's USB handle, minimizes the panel, starts the bundled 32-bit `ScanGearLauncher.exe`, and displays the native ScanGear CS UI. When a scan completes, a folder picker pops up asking where to save the file; it opens at the last chosen folder (default `%USERPROFILE%\Pictures\Scans`) and remembers your selection. The page is saved as `scangear-YYYYMMDD-HHMMSS.bmp` in that folder. Cancelling the folder picker saves to the remembered/default folder instead. Close ScanGear to restore and re-enable the panel; the last saved image is shown in the panel preview. No separate application such as Foxit is required.

If you scan from a separate 32-bit TWAIN application instead, close `CanoScanControlPanel.exe` completely before scanning from ScanGear or another TWAIN application, because direct USB access is exclusive. Do not open ScanGear while the control panel is open, and do not try to tune settings from the control panel while ScanGear is running. Tune and verify settings in the panel's live preview with the TWAIN app closed, then close the panel and use the TWAIN app with the saved settings. If the control panel is still open, the ScanGear popup or blocking warning tells you to close it and retry.

1. Start any 32-bit TWAIN scanning application (for example Foxit PDF Editor 12: Home -> From Scanner -> Scan).
2. Select `CanoScan 3200/3200F` as the scanner and click `Scan`.
3. Before ScanGear opens, the patched TWAIN data source shows the `CanoScan 3200F - Color Mode` popup:
   - `Estimated RGB (recommended - removes red-channel bands)` - rebuilds missing red from green and blue.
   - `Raw RGB (untouched Canon output - red-channel fault visible)` - leaves Canon output untouched.
   - A warning line reminds you to close `CanoScanControlPanel` first.
4. If `CanoScanControlPanel` is still running when the scan starts, a blocking warning message box appears first. Close the control panel and click `Retry` to continue, or click `Cancel` to abort the scan.
5. Click `Continue to ScanGear`; the official ScanGear CS window opens.
6. Click `Scan` in ScanGear CS to acquire the image and create/import the page in the application.

No special application shortcut or launcher is needed. Every 32-bit TWAIN application that uses the installed `CanoScan 3200/3200F` source goes through the patched `cisds.ds` proxy and shows the color mode popup before ScanGear.

Diagnostics are written to `%TEMP%\canoscan3200f-twain-proxy.log`. The proxy uses the cached original Canon data source `cisds_original.ds`; do not delete that file while the patched stack is installed.

## Troubleshooting missing popup or scanner communication error

If ScanGear opens without the Estimated RGB / Raw RGB popup, or shows `Cannot communicate with scanner`, check these in order:

1. Close `CanoScanControlPanel.exe` in Task Manager or with its window close button. Do not scan while the control panel is open. If the blocking warning message box appears, close the control panel and click `Retry`.
2. Check that `C:\Windows\twain_32\CNQ3200\cisds.ds` is the patched proxy (153,088 bytes if built from current source; older releases were 150,016 or 145,408 bytes, not Canon's 81,920-byte original) and that `cisds_original.ds` still exists in the same folder.
3. If `cisds.ds` was restored to the original Canon file by a Windows driver reinstall, run the updated `CanoScan3200F-Setup.exe` as administrator again. The updated driver package embeds the proxy as `CNQSG85\CISDS.DS`, so reinstalling the device from DriverStore no longer removes the patch.
4. Close and reopen the TWAIN application, then retry the scan.

## Which applications work natively?

- 32-bit TWAIN applications that call `twain_32.dll` work with the installed `CanoScan 3200/3200F` source through the patched `cisds.ds` proxy.
- 64-bit TWAIN applications, 64-bit WIA drivers, and the modern Windows Scan app are not covered; this package contains a 32-bit TWAIN data source only.
- The control panel cannot be used by other applications as a scanner driver; it is a standalone direct-USB application.
- The proxy `sti!RpcStiApiLockDevice` offset `0x2A67C` matches the installed 32-bit `sti.dll` on this Windows build. A future Windows update that changes `sti.dll` requires updating the offset in `native/twain_proxy.c` and rebuilding the proxy.

## Hardware fault notice: possible broken red channel

The tested scanner unit may have a hardware fault in its red channel (red CCD line, ribbon/connector, analog front end, or lamp red emission). Blue and green grayscale scans are clean, while red-only scans return horizontal bands with no page detail and RGB scans show red/pink banding. The official Canon TWAIN/ScanGear driver shows the same artifacts. This may be specific to the tested unit; verify with a red-channel grayscale test before assuming a hardware fault.

## Color limitation and estimated RGB

Estimated RGB is available in both the control panel and the patched native TWAIN path:

- Control panel: select `Color (estimated RGB)` instead of `Color (RGB)` in either the Preview channel or Capture channel dropdown.
- Native TWAIN path: the proxy shows the Estimated RGB / Raw RGB popup before ScanGear. Estimated RGB rewrites 24-bit color DIBs, memory-transfer chunks, and BMP file transfers. With fine color enabled (default) it uses the neutral-axis color estimate and optional strip repair; with fine color disabled it uses the legacy `B_wb = B * 237 / 256`, `R = (G + B_wb) / 2`. Raw RGB skips color estimation unless strip repair is enabled. Grayscale data is not color-transformed.

Estimated RGB produces a clean neutral image without red bands, but true red-only hues cannot be recovered from green and blue alone; red headings and red ink appear dark neutral gray. Grayscale Blue and Grayscale Green remain the most accurate modes.

## Optional fine controls and strip repair

All corrections in this section are optional and selectable. The defaults enable the improved fine color estimate and calibrated strip repair for this scanner unit; each can be disabled independently.

Use the docked right-side Advanced settings panel in `CanoScan Control Panel` while the preview runs or after it completes. Every numeric control has both a slider and a numeric field. Changes apply in real time: the panel reprocesses the buffered raw preview rows and new incoming rows use the new settings immediately, without rescanning. Settings save automatically. Use the panel preview only for tuning; close the control panel before scanning with ScanGear or another TWAIN application.

The image preview has zoom controls under it: `-`, `+`, `Fit`, and `100%` actual-pixel view. The mouse wheel zooms around the cursor. When zoomed, pan with Ctrl+left-drag, middle-drag, or left-drag when strip picking is off. Strip overlays and click/drag strip picking remain aligned while zoomed.

- `Color estimation` (applies only to `Color (estimated RGB)` in the panel and `Estimated RGB` in the patched TWAIN popup):
  - `Enable fine color controls`: default on. When off, the panel uses `B_wb = B * 1.047`, `R = (G + B_wb) / 2` and the TWAIN proxy uses `B_wb = B * 237 / 256`, `R = (G + B_wb) / 2`.
  - Color strength from blue deviation 0..1000 (default 75); red blend green-only 0 to blue-weighted 100 (default 50); magenta/green tint -255..255 (default 0); yellow/blue tint -255..255 (default 0); brightness -255..255 (default 0); contrast 0..500 (default 100); direct-USB green/blue stagger alignment (default on).
- `Vertical strip / column repair`:
  - `Enable vertical strip repair`: default on.
  - Repair mode: `Calibrated scanner columns` (default, per-channel defect tables for this scanner unit), `Manual strips (click/drag preview)`, or `Auto detect isolated 1 px lines`.
  - `New strip width (reference px)` 1..2478 (default 3), used when clicking once on the preview. Dragging across a strip on the preview sets both its position and width directly.
  - `Pick strips on preview`: click a vertical strip to add it, or drag horizontally across the strip to add it with the dragged width. Multiple strips are supported; each is shown as a red overlay on the preview, listed in the strip list, and can be removed individually or cleared.
  - `Also apply calibrated scanner columns in manual mode`: optional (default off). When enabled in manual mode, the calibrated per-channel scanner column repair is applied first, then the manual strip list is applied on top. The setting is saved and the TWAIN proxy uses the same combination.
  - `Repair strength` 0..1000 (default 100); values above 100% apply extrapolated correction.
- `Reset defaults` restores all compiled defaults.

The patched TWAIN color-mode popup shows `Enable fine color controls` and `Enable vertical strip repair` checkboxes and uses the saved settings written by the control panel (plus any per-scan checkbox changes, including the manual-mode calibrated column option). Tune the detailed values in the control panel live preview first with ScanGear closed; close the control panel before scanning from ScanGear or another TWAIN app. Settings are stored per-user in `HKCU\Software\CanoScan3200F\ScanSettings`; the installer writes machine defaults to `HKLM\Software\CanoScan3200F\Defaults`.

The calibrated strip tables and direct-USB stagger compensation were measured on the tested CanoScan 3200F unit. On another unit with different optics or without the vertical band, disable strip repair or use `Auto detect` or interactive `Manual strips`. The red channel hardware fault is not repaired by column interpolation; red-only content in Estimated RGB still appears neutral gray.
