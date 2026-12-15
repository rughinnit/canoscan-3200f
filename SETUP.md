# Installing the Canon CanoScan 3200F stack on a new Windows 11 x64 PC

This stack has four parts:

1. Self-signed x64 Canon USB/STI driver package rebuilt from Canon ScanGear 8.5.1.1 (`driver\canon-x64-build`, published as a CNQ3200 INF package).
2. Canon firmware 0054 (`firmware-0054.bin`) uploaded by the control panel.
3. `CanoScanControlPanel.exe` for direct USB movement, live preview, full captures, and estimated RGB color.
4. `FoxitNativeLauncher.exe` for 32-bit TWAIN applications such as Foxit PDF Editor 12.

## Requirements

- Windows 11 x64 with .NET Framework 4.x (built in).
- Administrator rights for driver installation.
- Canon CanoScan 3200F/3200 connected by USB with its power supply.
- Foxit PDF Editor must be the 32-bit build (`C:\Program Files (x86)\Foxit Software\Foxit PDF Editor\FoxitPDFEditor.exe`).

## Step 1: Install the driver package

Run an elevated PowerShell window in the repository folder and execute:

```powershell
powershell -ExecutionPolicy Bypass -File .\setup\install-driver.ps1
```

The script:

- Imports `driver\canon-x64-build\CNQ3200_x64_LocalTest.cer` into `LocalMachine\Root` and `LocalMachine\TrustedPublisher`.
- Removes any previous CNQ3200 driver package.
- Runs `pnputil /add-driver driver\canon-x64-build\CNQ3200.INF /install` and rescans devices.
- Adds `C:\Windows\twain_32\CNQ3200` to the machine PATH, because the 32-bit Canon TWAIN DLLs depend on that folder.
- Verifies that `CanoScan 3200/3200F` is present with no problem code and that `C:\Windows\twain_32\CNQ3200\cisds.ds` exists.

The included catalog is signed by the local test certificate `CN=CanoScan 3200F x64 Local Test` (valid until December 2028). If that certificate has expired or a new catalog must be signed, regenerate a code-signing certificate, re-sign `CNQ3200_x64.cat` with `signtool`, export the public certificate as `CNQ3200_x64_LocalTest.cer`, and trust it in the two stores above before running the installer.

## Step 2: Run the control panel

Start `CanoScanControlPanel.exe` from the repository folder. Keep `firmware-0054.bin` and `bottom-limit.txt` beside it.

- On first connect the panel detects `\\.\Usbscan0` through `\\.\Usbscan15`, checks the firmware version, and uploads `firmware-0054.bin` when the version is not `00000054`.
- Verify `Position: 0 lines`, `Idle at home (sensor: at home)`.
- Movement buttons work only while the firmware position is trusted. Scans start only when the carriage is at home and the home sensor confirms it.

## Step 3: Use native TWAIN scanning in Foxit

Close the control panel before scanning from Foxit, because direct USB access is exclusive.

Start Foxit through `FoxitNativeLauncher.exe` (the launcher applies the two in-memory Canon TWAIN compatibility fixes and adds the Canon TWAIN folder to PATH). In Foxit:

1. Home -> From Scanner -> Scan.
2. Scanner: `CanoScan 3200/3200F`.
3. Click `Scan`; the official ScanGear CS window opens inside Foxit.
4. Click `Scan` in ScanGear CS; Foxit creates a PDF document with the scanned page.

`FoxitNativeLauncher.exe` logs patch status to `%TEMP%\opencode\foxit-native-launcher.log`. The `RpcStiApiLockDevice` offset `0x2A67C` matches the 32-bit `sti.dll` on this Windows build; a future Windows update that changes `sti.dll` requires updating that offset.

## Which applications work natively?

- 32-bit TWAIN applications that call `twain_32.dll` can use the installed `CanoScan 3200/3200F` TWAIN data source if launched with the two compatibility fixes and with `C:\Windows\twain_32\CNQ3200` in PATH. `FoxitNativeLauncher.exe` is the reference launcher for Foxit.
- The Canon driver package in this repository contains only the 32-bit TWAIN data source (`twain_32\CNQ3200`). It does not install a 64-bit TWAIN data source or a 64-bit WIA scanner driver. 64-bit-only scanning applications and the modern Windows Scan app are not covered by this stack.
- The control panel cannot be used by other apps as a scanner driver; it is a standalone direct-USB application.

## Hardware fault notice: possible broken red channel

The tested scanner unit may have a hardware fault in its red channel (red CCD line, ribbon/connector, analog front end, or lamp red emission). Blue and green grayscale scans are clean, while red-only scans return horizontal bands with no page detail and RGB scans show red/pink banding. The official Canon TWAIN/ScanGear driver shows the same artifacts. This may be specific to the tested unit; verify with a red-channel grayscale test before assuming a hardware fault.

## Color limitation and estimated RGB

Because the red CCD/analog channel on the tested scanner may be faulty and returns banded garbage with no page detail, estimated RGB is applied in both the control panel and the native Foxit TWAIN path:

- Control panel: `Color (estimated RGB)` in both preview and capture.
- Foxit native path: `FoxitNativeLauncher.exe` shows a mode dialog where the user selects Estimated RGB (default) or Raw RGB for that launch. Estimated RGB installs an in-memory `GlobalLock` hook that rewrites large 24-bit BI_RGB scan DIBs returned by Canon TWAIN with native white balance `B_wb = B * 237 / 256` and `R = (G + B_wb) / 2`. Grayscale and non-scan allocations are not modified. Raw RGB skips the hook and keeps the untouched native Canon RGB output. The last choice is remembered as the dialog default; `--estimated` and `--raw` command-line flags bypass the dialog for automation.

The panel provides `Color (estimated RGB)` in both preview and capture:

- It reads a normal color scan (`c=3`), ignores the corrupted red plane, white-balances the blue channel (`B_wb = B * 1.047`), and estimates `R = (G + B_wb) / 2`.
- Output is clean and readable without red banding, but true red-only hues cannot be recovered from green and blue alone; red headings and red ink appear dark neutral gray.
- `Grayscale (Blue channel)` and `Grayscale (Green channel)` remain the most accurate outputs. `Color (RGB)` and `Grayscale (Red channel)` remain available and show the raw red-channel fault.
