# Installing the Canon CanoScan 3200F stack on a new Windows 11 x64 PC

The stack is installed with one executable installer:

`CanoScan3200F-Setup.exe`

It contains the x64 Canon driver package, the local signing certificate, the patched ScanGear TWAIN proxy, firmware 0054, the control panel, documentation, license, and third-party notices.

Because the installer bundles Canon proprietary driver files and firmware, `CanoScan3200F-Setup.exe` is built locally and is not redistributed in the public repository. Before running `installer\build-installer.ps1`, place a legally obtained Canon ScanGear 8.5.1.1 package prepared under `driver/canon-x64-build/` and extract firmware 0054 locally as `firmware-0054.bin` (both paths are ignored by git). Check with Canon whether redistribution of an installer containing their files is permitted before sharing it.

## Requirements

- Windows 11 x64 with .NET Framework 4.x (built in).
- Administrator rights for installation.
- Canon CanoScan 3200F/3200 connected by USB with its power supply.
- Any 32-bit TWAIN scanning application (for example Foxit PDF Editor 12 is 32-bit).

## Step 1: Run the installer

Double-click `CanoScan3200F-Setup.exe` and approve the UAC prompt. Read the license agreement and third-party notices, check `I accept the license agreement and third-party notices`, and click `Install`.

The installer:

1. Trusts `CNQ3200_x64_LocalTest.cer` in `LocalMachine\Root` and `LocalMachine\TrustedPublisher`.
2. Removes old CNQ3200 driver packages and installs the locally supplied x64 CNQ3200 package bundled into the installer.
3. Rescans devices and adds `C:\Windows\twain_32\CNQ3200` to the machine PATH.
4. Backs up the original Canon `cisds.ds` to `C:\Windows\twain_32\CNQ3200\cisds_original.ds` and installs the patched proxy as `cisds.ds`.
5. Copies the control panel, firmware, default `bottom-limit.txt`, and documentation to `C:\Program Files\CanoScan3200F`.
6. Creates `CanoScan Control Panel` shortcuts on the desktop and Start Menu.

The included catalog is signed by the local test certificate `CN=CanoScan 3200F x64 Local Test` (valid until December 2028). If that certificate expires or a new catalog must be signed, regenerate a code-signing certificate, re-sign `CNQ3200_x64.cat` with `signtool`, export the public certificate as `CNQ3200_x64_LocalTest.cer`, and trust it in both stores above before installing.

## Step 2: Run the control panel

The installer offers a `Launch Control Panel` button when finished; otherwise start `CanoScan Control Panel` from the desktop or Start Menu.

- On first connect the panel detects `\\.\Usbscan0` through `\\.\Usbscan15`, checks the firmware version, and uploads `firmware-0054.bin` when the version is not `00000054`.
- Verify `Position: 0 lines`, `Idle at home (sensor: at home)`.
- Movement controls include Up/Down by step, Go to position, Sensor Home, Jog Up/Down 0.01 in, and Set Bottom Limit.
- `Start Live Preview (150 dpi)` streams and paints rows as the carriage moves, then automatically returns the carriage home.
- `Capture Full A4 Page to BMP` saves 150 or 300 dpi captures to `%USERPROFILE%\Pictures\Scans` and displays the saved image in the preview window, then returns home.

## Step 3: Scan from any 32-bit TWAIN application

Close `CanoScanControlPanel.exe` before scanning from another application, because direct USB access is exclusive.

1. Start any 32-bit TWAIN scanning application (for example Foxit PDF Editor 12: Home -> From Scanner -> Scan).
2. Select `CanoScan 3200/3200F` as the scanner and click `Scan`.
3. Before ScanGear opens, the patched TWAIN data source shows the `CanoScan 3200 F - Color Mode` popup:
   - `Estimated RGB (recommended - removes red-channel bands)` - rebuilds missing red from green and blue.
   - `Raw RGB (untouched Canon output - red-channel fault visible)` - leaves Canon output untouched.
4. Click `Continue to ScanGear`; the official ScanGear CS window opens.
5. Click `Scan` in ScanGear CS to acquire the image and create/import the page in the application.

No special application shortcut or launcher is needed. Every 32-bit TWAIN application that uses the installed `CanoScan 3200/3200F` source goes through the patched `cisds.ds` proxy and shows the color mode popup before ScanGear.

Diagnostics are written to `%TEMP%\canoscan3200f-twain-proxy.log`. The proxy uses the cached original Canon data source `cisds_original.ds`; do not delete that file while the patched stack is installed.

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
- Native TWAIN path: the proxy shows the Estimated RGB / Raw RGB popup before ScanGear. Estimated RGB rewrites 24-bit color DIBs, memory-transfer chunks, and BMP file transfers using `B_wb = B * 237 / 256` and `R = (G + B_wb) / 2`. Raw RGB skips all rewriting. Grayscale data is not modified.

Estimated RGB produces a clean neutral image without red bands, but true red-only hues cannot be recovered from green and blue alone; red headings and red ink appear dark neutral gray. Grayscale Blue and Grayscale Green remain the most accurate modes.
