// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CanoScan3200FSetup
{
    static class InstallerEngine
    {
        public const string ProductName = "CanoScan 3200F";
        public const string Version = "1.2.2";
        static readonly string LogPath = Path.Combine(Path.GetTempPath(), "CanoScan3200F-install.log");
        public static Action<string> Status;

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);

        static void Log(string s)
        {
            try { File.AppendAllText(LogPath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine, Encoding.UTF8); } catch { }
            if (Status != null) { try { Status(s); } catch { } }
        }

        static int Run(string exe, string args, out string output)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = exe;
            psi.Arguments = args;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            using (Process p = new Process())
            {
                p.StartInfo = psi;
                p.Start();
                string errTask = null;
                StringBuilder so = new StringBuilder();
                Thread rt = new Thread(delegate() { try { so.Append(p.StandardOutput.ReadToEnd()); } catch { } });
                rt.IsBackground = true; rt.Start();
                StringBuilder se = new StringBuilder();
                Thread et = new Thread(delegate() { try { se.Append(p.StandardError.ReadToEnd()); } catch { } });
                et.IsBackground = true; et.Start();
                p.WaitForExit();
                rt.Join(3000); et.Join(3000);
                output = (so.ToString() + se.ToString()).Trim();
                return p.ExitCode;
            }
        }

        static void TrustCertificate(string cerPath)
        {
            X509Certificate2 cert = new X509Certificate2(cerPath);
            Log("Trusting local test certificate: " + cert.Subject + " (" + cert.Thumbprint + ")");
            StoreName[] stores = new StoreName[] { StoreName.Root, StoreName.TrustedPublisher };
            foreach (StoreName sn in stores)
            {
                using (X509Store store = new X509Store(sn, StoreLocation.LocalMachine))
                {
                    store.Open(OpenFlags.ReadWrite);
                    bool found = false;
                    foreach (X509Certificate2 c in store.Certificates)
                    {
                        if (string.Equals(c.Thumbprint, cert.Thumbprint, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                    }
                    if (!found) store.Add(cert);
                    store.Close();
                    Log("Certificate stored in LocalMachine\\" + sn);
                }
            }
        }

        static void WriteMachineDefaults()
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey key = baseKey.CreateSubKey(@"Software\CanoScan3200F\Defaults"))
            {
                if (key == null) throw new Exception("Could not create machine defaults registry key.");
                key.SetValue("SchemaVersion", 1, RegistryValueKind.DWord);
                key.SetValue("DefaultColorMode", 1, RegistryValueKind.DWord);
                key.SetValue("WarmupSeconds", 180, RegistryValueKind.DWord);
                key.SetValue("ColorFineEnabled", 1, RegistryValueKind.DWord);
                key.SetValue("ColorStrength", 75, RegistryValueKind.DWord);
                key.SetValue("RedBlend", 50, RegistryValueKind.DWord);
                key.SetValue("TintMG", 0, RegistryValueKind.DWord);
                key.SetValue("TintBY", 0, RegistryValueKind.DWord);
                key.SetValue("Brightness", 0, RegistryValueKind.DWord);
                key.SetValue("Contrast", 100, RegistryValueKind.DWord);
                key.SetValue("StaggerAlign", 1, RegistryValueKind.DWord);
                key.SetValue("StripRepairEnabled", 1, RegistryValueKind.DWord);
                key.SetValue("StripMode", 0, RegistryValueKind.DWord);
                key.SetValue("StripX", 426, RegistryValueKind.DWord);
                key.SetValue("StripWidth", 3, RegistryValueKind.DWord);
                key.SetValue("StripBands", "426:3", RegistryValueKind.String);
                key.SetValue("StripStrength", 100, RegistryValueKind.DWord);
                key.SetValue("StripManualUseCalibrated", 0, RegistryValueKind.DWord);
            }
            Log("Wrote machine scan defaults to HKLM\\Software\\CanoScan3200F\\Defaults");
        }

        static void RemoveOldDriverPackages()
        {
            string output;
            int rc = Run("pnputil.exe", "/enum-drivers", out output);
            if (rc != 0) { Log("pnputil enum-drivers failed rc=" + rc); return; }
            string[] lines = output.Split(new string[] { "\r\n", "\n" }, StringSplitOptions.None);
            string current = null;
            List<string> pubs = new List<string>();
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.StartsWith("Published Name:", StringComparison.OrdinalIgnoreCase))
                {
                    current = line.Substring("Published Name:".Length).Trim();
                }
                else if (line.StartsWith("Original Name:", StringComparison.OrdinalIgnoreCase))
                {
                    string orig = line.Substring("Original Name:".Length).Trim();
                    if (current != null && string.Equals(orig, "cnq3200.inf", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!pubs.Contains(current)) pubs.Add(current);
                    }
                }
            }
            foreach (string pub in pubs)
            {
                string o;
                int r = Run("pnputil.exe", "/delete-driver " + pub + " /uninstall /force", out o);
                Log("Removed old driver package " + pub + " rc=" + r);
            }
        }

        static void EnsureMachinePathEntry(string dir)
        {
            string machinePath = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine) ?? "";
            string[] parts = machinePath.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            bool found = false;
            foreach (string p in parts)
            {
                if (string.Equals(p.Trim(), dir, StringComparison.OrdinalIgnoreCase)) { found = true; break; }
            }
            if (!found)
            {
                string newPath = machinePath.TrimEnd(';');
                if (newPath.Length > 0) newPath += ";";
                newPath += dir;
                Environment.SetEnvironmentVariable("Path", newPath, EnvironmentVariableTarget.Machine);
                Log("Added to machine PATH: " + dir);
            }
            else Log("Machine PATH already contains: " + dir);
            UIntPtr result;
            SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, UIntPtr.Zero, "Environment", 0x0002, 5000, out result);
        }

        static void CreateShortcut(string lnkPath, string target, string args, string workDir, string description, string iconPath)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) throw new Exception("WScript.Shell COM object not available");
            object shell = Activator.CreateInstance(shellType);
            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
            Type scType = sc.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
            scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, sc, new object[] { args ?? "" });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workDir ?? "" });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { (iconPath ?? target) + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { description ?? "" });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            try { Marshal.FinalReleaseComObject(sc); } catch { }
            try { Marshal.FinalReleaseComObject(shell); } catch { }
        }

        static string GetResourceText(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) return "";
                using (StreamReader r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        static void ExtractPayload(string payloadDir, out string payloadZip)
        {
            payloadZip = Path.Combine(Path.GetTempPath(), "CanoScan3200F-payload-" + Process.GetCurrentProcess().Id + ".zip");
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
            {
                if (s == null) throw new Exception("Embedded installer payload is missing.");
                using (FileStream fs = new FileStream(payloadZip, FileMode.Create, FileAccess.Write))
                {
                    byte[] buf = new byte[65536];
                    int n;
                    while ((n = s.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                }
            }
            if (Directory.Exists(payloadDir)) Directory.Delete(payloadDir, true);
            Directory.CreateDirectory(payloadDir);
            ZipFile.ExtractToDirectory(payloadZip, payloadDir);
        }

        public static string GetLicenseText()
        {
            return GetResourceText("LICENSE") + "\r\n\r\n============================================================\r\n\r\n" + GetResourceText("THIRD_PARTY_NOTICES.md");
        }

        public static void Install()
        {
            try { File.WriteAllText(LogPath, "", Encoding.UTF8); } catch { }
            string payloadDir = Path.Combine(Path.GetTempPath(), "CanoScan3200F-Setup-" + Process.GetCurrentProcess().Id);
            string payloadZip = null;
            try
            {
                Log("Starting " + ProductName + " setup " + Version);
                ExtractPayload(payloadDir, out payloadZip);
                Log("Extracted installer payload to " + payloadDir);

                string driverDir = Path.Combine(payloadDir, "driver");
                string infPath = Path.Combine(driverDir, "CNQ3200.INF");
                string cerPath = Path.Combine(driverDir, "CNQ3200_x64_LocalTest.cer");
                string proxyPath = Path.Combine(payloadDir, "native", "cisds_proxy.ds");
                if (!File.Exists(infPath)) throw new Exception("Missing driver INF in payload.");
                if (!File.Exists(cerPath)) throw new Exception("Missing signing certificate in payload.");
                if (!File.Exists(proxyPath)) throw new Exception("Missing patched TWAIN proxy in payload.");

                Log("Trusting local test signing certificate");
                TrustCertificate(cerPath);

                Log("Writing machine scan defaults");
                WriteMachineDefaults();

                Log("Removing previous CNQ3200 driver packages");
                RemoveOldDriverPackages();

                Log("Installing CNQ3200 x64 driver package");
                string pnpOut;
                int rc = Run("pnputil.exe", "/add-driver \"" + infPath + "\" /install", out pnpOut);
                Log("pnputil add-driver rc=" + rc + (pnpOut.Length > 0 ? (" output=" + pnpOut.Replace("\r", " ").Replace("\n", " ")) : ""));
                if (rc != 0 && rc != 259) throw new Exception("Driver installation failed (pnputil exit " + rc + ").");
                string scanOut;
                Run("pnputil.exe", "/scan-devices", out scanOut);
                Log("pnputil scan-devices complete");

                string canonTwainDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "twain_32", "CNQ3200");
                EnsureMachinePathEntry(canonTwainDir);

                string cisdsPath = Path.Combine(canonTwainDir, "cisds.ds");
                string backupPath = Path.Combine(canonTwainDir, "cisds_original.ds");
                bool present = false;
                for (int i = 0; i < 30; i++)
                {
                    if (File.Exists(cisdsPath)) { present = true; break; }
                    Thread.Sleep(500);
                }
                if (!present)
                {
                    throw new Exception("Canon TWAIN files were not copied to " + canonTwainDir + ". Connect the scanner and rerun setup.");
                }
                if (!File.Exists(backupPath))
                {
                    string originalFromPayload = Path.Combine(payloadDir, "original", "cisds_original.ds");
                    if (!File.Exists(originalFromPayload))
                    {
                        throw new Exception("Missing original Canon data source backup in payload.");
                    }
                    File.Copy(originalFromPayload, backupPath, false);
                    Log("Backed up original Canon data source to " + backupPath);
                }
                File.Copy(proxyPath, cisdsPath, true);
                if (new FileInfo(cisdsPath).Length != new FileInfo(proxyPath).Length)
                {
                    throw new Exception("Patched TWAIN proxy installation verification failed.");
                }
                Log("Installed patched ScanGear TWAIN data source to " + cisdsPath);

                string installDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "CanoScan3200F");
                Directory.CreateDirectory(installDir);
                string panelSrc = Path.Combine(payloadDir, "panel");
                foreach (string src in Directory.GetFiles(panelSrc))
                {
                    string name = Path.GetFileName(src);
                    string dst = Path.Combine(installDir, name);
                    if (string.Equals(name, "bottom-limit.txt", StringComparison.OrdinalIgnoreCase) && File.Exists(dst))
                    {
                        Log("Keeping existing calibrated bottom-limit.txt");
                        continue;
                    }
                    File.Copy(src, dst, true);
                }
                Log("Installed control panel and documentation to " + installDir);

                string panelExe = Path.Combine(installDir, "CanoScanControlPanel.exe");
                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "CanoScan Control Panel.lnk");
                CreateShortcut(desktopLnk, panelExe, "", installDir, "CanoScan 3200F control panel", panelExe);
                string programsDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "CanoScan 3200F");
                Directory.CreateDirectory(programsDir);
                CreateShortcut(Path.Combine(programsDir, "CanoScan Control Panel.lnk"), panelExe, "", installDir, "CanoScan 3200F control panel", panelExe);
                Log("Created desktop and Start Menu shortcuts");

                Log("Installation complete. Patched ScanGear TWAIN stack is active for 32-bit TWAIN applications.");
            }
            finally
            {
                try { if (payloadZip != null && File.Exists(payloadZip)) File.Delete(payloadZip); } catch { }
                try { if (Directory.Exists(payloadDir)) Directory.Delete(payloadDir, true); } catch { }
            }
        }
    }

    class SetupForm : Form
    {
        TextBox txtLicense;
        CheckBox chkAccept;
        Button btnInstall;
        Button btnClose;
        Label lblStatus;
        string installDir;
        bool installed = false;

        public SetupForm()
        {
            Text = "CanoScan 3200F Setup " + InstallerEngine.Version;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(620, 500);
            Font = new Font("Segoe UI", 9.5f);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            installDir = Path.Combine(pf, "CanoScan3200F");

            Label title = new Label();
            title.Text = "CanoScan 3200F driver, patched ScanGear TWAIN stack and control panel";
            title.Font = new Font("Segoe UI", 11f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(14, 12);
            Controls.Add(title);

            Label desc = new Label();
            desc.Text = "Installs the x64 CNQ3200 driver with the patched cisds.ds embedded so Windows reinstalls keep it, the color-mode and strip-repair options, an Open ScanGear launcher, firmware 0054, and the control panel. Close the control panel before scanning with ScanGear.";
            desc.Location = new Point(14, 42);
            desc.Size = new Size(592, 56);
            Controls.Add(desc);

            Label licLabel = new Label();
            licLabel.Text = "License agreement and third-party notices:";
            licLabel.AutoSize = true;
            licLabel.Location = new Point(14, 100);
            Controls.Add(licLabel);

            txtLicense = new TextBox();
            txtLicense.Multiline = true;
            txtLicense.ReadOnly = true;
            txtLicense.ScrollBars = ScrollBars.Vertical;
            txtLicense.Location = new Point(14, 120);
            txtLicense.Size = new Size(592, 282);
            txtLicense.Font = new Font("Consolas", 8.5f);
            txtLicense.Text = InstallerEngine.GetLicenseText().Replace("\n", "\r\n").Replace("\r\r\n", "\r\n");
            txtLicense.Select(0, 0);
            Controls.Add(txtLicense);

            chkAccept = new CheckBox();
            chkAccept.Text = "I accept the license agreement and third-party notices";
            chkAccept.AutoSize = true;
            chkAccept.Location = new Point(14, 410);
            chkAccept.CheckedChanged += delegate { btnInstall.Enabled = chkAccept.Checked; };
            Controls.Add(chkAccept);

            lblStatus = new Label();
            lblStatus.Text = "Ready to install to " + installDir;
            lblStatus.AutoEllipsis = true;
            lblStatus.Location = new Point(14, 436);
            lblStatus.Size = new Size(592, 20);
            Controls.Add(lblStatus);

            btnInstall = new Button();
            btnInstall.Text = "Install";
            btnInstall.Location = new Point(396, 460);
            btnInstall.Size = new Size(110, 28);
            btnInstall.Enabled = false;
            btnInstall.Click += delegate
            {
                if (installed)
                {
                    try { Process.Start(Path.Combine(installDir, "CanoScanControlPanel.exe")); } catch { }
                }
                else StartInstall();
            };
            Controls.Add(btnInstall);

            btnClose = new Button();
            btnClose.Text = "Close";
            btnClose.Location = new Point(516, 460);
            btnClose.Size = new Size(90, 28);
            btnClose.Click += delegate { Close(); };
            Controls.Add(btnClose);
            CancelButton = btnClose;
        }

        void SetStatus(string s)
        {
            try
            {
                if (IsDisposed) return;
                if (InvokeRequired) { BeginInvoke((Action)delegate { SetStatus(s); }); return; }
                lblStatus.Text = s;
                lblStatus.Refresh();
                Application.DoEvents();
            }
            catch { }
        }

        void StartInstall()
        {
            if (!chkAccept.Checked) return;
            btnInstall.Enabled = false;
            chkAccept.Enabled = false;
            InstallerEngine.Status = delegate(string s) { SetStatus(s); };
            Exception error = null;
            Thread t = new Thread(delegate()
            {
                try { InstallerEngine.Install(); }
                catch (Exception ex) { error = ex; try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "CanoScan3200F-install.log"), "ERROR: " + ex + Environment.NewLine); } catch { } }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        InstallerEngine.Status = null;
                        if (error == null)
                        {
                            installed = true;
                            lblStatus.Text = "Installation complete. Patched ScanGear TWAIN stack is active. Close the control panel before scanning with ScanGear.";
                            btnInstall.Text = "Launch Control Panel";
                            btnInstall.Enabled = true;
                        }
                        else
                        {
                            lblStatus.Text = "Installation failed: " + error.Message;
                            MessageBox.Show(this, "Installation failed:\n\n" + error.Message + "\n\nDetails were written to:\n" + Path.Combine(Path.GetTempPath(), "CanoScan3200F-install.log"), "CanoScan 3200F Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
                            chkAccept.Enabled = true;
                            btnInstall.Enabled = true;
                        }
                    });
                }
                catch { }
            });
            t.IsBackground = true;
            t.Start();
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            bool silent = false;
            bool accept = false;
            foreach (string a in args)
            {
                string s = a.ToLowerInvariant();
                if (s == "--silent" || s == "/silent") silent = true;
                if (s == "--accept-license" || s == "/accept-license") accept = true;
            }
            if (silent)
            {
                if (!accept)
                {
                    Console.Error.WriteLine("--silent requires --accept-license");
                    return 2;
                }
                try { InstallerEngine.Install(); return 0; }
                catch (Exception ex)
                {
                    try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "CanoScan3200F-install.log"), "ERROR: " + ex + Environment.NewLine); } catch { }
                    Console.Error.WriteLine(ex.ToString());
                    return 1;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
            return 0;
        }
    }
}
