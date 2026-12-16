// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CanoScanControlPanel
{
    public class MainForm : Form
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteFile(IntPtr h, IntPtr buf, uint n, IntPtr written, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, IntPtr buf, uint n, IntPtr got, IntPtr ov);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out uint xfer, bool wait);
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool init, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ResetEvent(IntPtr ev);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CancelIoEx(IntPtr h, IntPtr ov);

        [StructLayout(LayoutKind.Sequential, Pack = 8)]
        struct IO_BLOCK_EX
        {
            public uint uOffset;
            public uint uLength;
            public IntPtr pbyData;
            public uint uIndex;
            public byte bRequest;
            public byte bmRequestType;
            public byte fTransferDirectionIn;
        }

        const uint GENERIC_READ = 0x80000000;
        const uint GENERIC_WRITE = 0x40000000;
        const uint OPEN_EXISTING = 3;
        const uint FILE_FLAG_OVERLAPPED = 0x40000000;
        const uint IOCTL_SEND_USB_REQUEST = 0x80002024;
        const int SoftMinLines = 0;
        const int HardMaxLines = 34000;
        const double LinesPerInch = 2400.0;
        static readonly bool ScanFeaturesEnabled = true;
        int bottomLimit = LoadBottomLimit();
        ScanSettings scanSettings = SettingsStore.Load();

        static string FormatPositionText(int pos)
        {
            double inch = pos / LinesPerInch;
            return "Position: " + pos + " lines  (" + inch.ToString("0.000", CultureInfo.InvariantCulture) + " in / " + (inch * 25.4).ToString("0.0", CultureInfo.InvariantCulture) + " mm)";
        }

        IntPtr h = new IntPtr(-1);
        int currentPort = -1;
        bool moving = false;
        bool scanning = false;
        bool cancelScanRequested = false;
        bool deviceReady = false;
        bool bootFailed = false;
        bool lastHomeSensorAtHome = true;
        bool positionTrusted = false;
        int lastKnownPos = 0;
        System.Windows.Forms.Timer statusTimer;

        Label lblConn;
        Label lblPos;
        Label lblState;
        NumericUpDown nudStep;
        NumericUpDown nudGo;
        Button btnUp;
        Button btnDown;
        Button btnHome;
        Button btnGo;
        Button btnRefresh;
        Button btnJogUp;
        Button btnJogDown;
        Button btnSetLimit;
        Label lblBottomLimit;

        ComboBox cboPreviewMode;
        ComboBox cboCaptureMode;
        ComboBox cboDpi;
        Button btnPreview;
        Button btnStop;
        Button btnCapture;
        ProgressBar progressBar;
        Label lblProgress;
        Label lblSaved;
        Button btnOpenScans;
        PictureBox picPreview;
        Label lblPreviewInfo;
        Bitmap previewBitmap;
        Button btnZoomOut;
        Button btnZoomIn;
        Button btnZoomFit;
        Button btnZoomActual;
        Label lblPreviewZoom;
        const double MaxPreviewZoom = 16.0;
        double previewZoom = 1.0;
        double previewPanX = 0;
        double previewPanY = 0;
        bool previewPanning = false;
        Point previewPanStartMouse;
        double previewPanStartX = 0;
        double previewPanStartY = 0;
        long lastProgressPostMs = 0;
        AdvancedSettingsPanel settingsPanel;
        System.Windows.Forms.Timer settingsTimer;
        volatile ScanSettings activeSettings;
        volatile LivePreviewState activePreview;
        int previewGenerationCounter = 0;
        object previewRebuildLock = new object();
        bool previewRebuildBusy = false;
        bool previewRebuildAgain = false;
        bool stripDragActive = false;
        int stripDragStartRef = 0;
        int stripDragCurrentRef = 0;
        bool stripDragMoved = false;
        TextBox txtWarmupLog;
        Button btnWarmup;
        NumericUpDown nudWarmupSeconds;
        Label lblWarmupState;
        Label lblWarmupFriendly;
        Button btnWarmupLog;
        StringBuilder warmupFullLog = new StringBuilder();
        Form warmupLogWindow;
        TextBox txtWarmupLogDetail;
        bool warmingUp = false;
        bool lampWarmed = false;
        volatile bool cancelWarmupRequested = false;
        volatile string warmupSummary = "";
        Button btnScanGear;
        bool scanGearActive = false;
        Process scanGearProcess;
        string scanGearResultFile;

        public MainForm()
        {
            Text = "CanoScan 3200F Control Panel";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1480, 860);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = SystemColors.Control;
            activeSettings = scanSettings.Clone();

            Label title = new Label();
            title.Text = "CanoScan 3200F Control Panel";
            title.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(14, 10);
            Controls.Add(title);

            lblConn = new Label();
            lblConn.AutoSize = true;
            lblConn.Location = new Point(14, 42);
            lblConn.Text = "Device: checking...";
            Controls.Add(lblConn);

            lblPos = new Label();
            lblPos.AutoSize = true;
            lblPos.Location = new Point(14, 64);
            lblPos.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblPos.Text = "Position: --";
            Controls.Add(lblPos);

            lblState = new Label();
            lblState.AutoSize = true;
            lblState.Location = new Point(14, 88);
            lblState.Text = "State: --";
            Controls.Add(lblState);

            GroupBox moveBox = new GroupBox();
            moveBox.Text = "Move carriage";
            moveBox.Location = new Point(12, 112);
            moveBox.Size = new Size(414, 202);
            Controls.Add(moveBox);

            Label stepLabel = new Label();
            stepLabel.Text = "Step size (inches):";
            stepLabel.AutoSize = true;
            stepLabel.Location = new Point(14, 28);
            moveBox.Controls.Add(stepLabel);

            nudStep = new NumericUpDown();
            nudStep.Minimum = 0.05m;
            nudStep.Maximum = 2.00m;
            nudStep.Increment = 0.05m;
            nudStep.DecimalPlaces = 2;
            nudStep.Value = 0.50m;
            nudStep.Location = new Point(145, 24);
            nudStep.Size = new Size(70, 24);
            moveBox.Controls.Add(nudStep);

            btnUp = new Button();
            btnUp.Text = "Up (toward home)";
            btnUp.Location = new Point(14, 58);
            btnUp.Size = new Size(174, 30);
            btnUp.Click += delegate { StepMove(-1); };
            moveBox.Controls.Add(btnUp);

            btnDown = new Button();
            btnDown.Text = "Down (away from home)";
            btnDown.Location = new Point(196, 58);
            btnDown.Size = new Size(202, 30);
            btnDown.Click += delegate { StepMove(1); };
            moveBox.Controls.Add(btnDown);

            Label goLabel = new Label();
            goLabel.Text = "Go to position (inches):";
            goLabel.AutoSize = true;
            goLabel.Location = new Point(14, 104);
            moveBox.Controls.Add(goLabel);

            nudGo = new NumericUpDown();
            nudGo.Minimum = 0.05m;
            nudGo.Maximum = 13.00m;
            nudGo.Increment = 0.25m;
            nudGo.DecimalPlaces = 2;
            nudGo.Value = 1.00m;
            nudGo.Location = new Point(172, 100);
            nudGo.Size = new Size(70, 24);
            moveBox.Controls.Add(nudGo);

            btnGo = new Button();
            btnGo.Text = "Go";
            btnGo.Location = new Point(246, 98);
            btnGo.Size = new Size(48, 28);
            btnGo.Click += delegate { GoToClicked(); };
            moveBox.Controls.Add(btnGo);

            btnHome = new Button();
            btnHome.Text = "Sensor Home";
            btnHome.Location = new Point(296, 98);
            btnHome.Size = new Size(112, 28);
            btnHome.Click += delegate { ReferenceHomeClicked(); };
            moveBox.Controls.Add(btnHome);

            lblBottomLimit = new Label();
            lblBottomLimit.AutoSize = true;
            lblBottomLimit.Location = new Point(14, 130);
            lblBottomLimit.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblBottomLimit.ForeColor = Color.DarkBlue;
            lblBottomLimit.Text = "Bottom limit: --";
            moveBox.Controls.Add(lblBottomLimit);

            btnJogUp = new Button();
            btnJogUp.Text = "Jog Up 0.01 in";
            btnJogUp.Location = new Point(14, 156);
            btnJogUp.Size = new Size(108, 30);
            btnJogUp.Click += delegate { JogClicked(-1); };
            moveBox.Controls.Add(btnJogUp);

            btnJogDown = new Button();
            btnJogDown.Text = "Jog Down 0.01 in";
            btnJogDown.Location = new Point(128, 156);
            btnJogDown.Size = new Size(114, 30);
            btnJogDown.Click += delegate { JogClicked(1); };
            moveBox.Controls.Add(btnJogDown);

            btnSetLimit = new Button();
            btnSetLimit.Text = "Set Bottom Limit";
            btnSetLimit.Location = new Point(248, 156);
            btnSetLimit.Size = new Size(148, 30);
            btnSetLimit.Click += delegate { SetBottomLimitClicked(); };
            moveBox.Controls.Add(btnSetLimit);

            GroupBox scanBox = new GroupBox();
            scanBox.Text = "Preview and capture";
            scanBox.Location = new Point(12, 322);
            scanBox.Size = new Size(414, 330);
            Controls.Add(scanBox);

            Label prevLabel = new Label();
            prevLabel.Text = "Preview channel:";
            prevLabel.AutoSize = true;
            prevLabel.Location = new Point(14, 26);
            scanBox.Controls.Add(prevLabel);

            cboPreviewMode = new ComboBox();
            cboPreviewMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cboPreviewMode.Items.AddRange(new object[] { "Grayscale (Blue channel)", "Grayscale (Green channel)", "Grayscale (Red channel)", "Color (RGB)", "Color (estimated RGB)" });
            cboPreviewMode.SelectedIndex = 0;
            cboPreviewMode.Location = new Point(130, 22);
            cboPreviewMode.Size = new Size(220, 24);
            scanBox.Controls.Add(cboPreviewMode);

            btnPreview = new Button();
            btnPreview.Text = "Start Live Preview (150 dpi)";
            btnPreview.Location = new Point(14, 56);
            btnPreview.Size = new Size(190, 32);
            btnPreview.Click += delegate { StartPreviewClicked(); };
            scanBox.Controls.Add(btnPreview);

            btnStop = new Button();
            btnStop.Text = "Stop / Cancel Scan";
            btnStop.Location = new Point(212, 56);
            btnStop.Size = new Size(186, 32);
            btnStop.Enabled = false;
            btnStop.Click += delegate { StopScanClicked(); };
            scanBox.Controls.Add(btnStop);

            Label prevNote = new Label();
            prevNote.Text = "150 dpi preview; Advanced settings apply live to the preview.";
            prevNote.AutoSize = true;
            prevNote.Location = new Point(14, 94);
            prevNote.ForeColor = Color.DimGray;
            prevNote.Font = new Font("Segoe UI", 8f);
            scanBox.Controls.Add(prevNote);

            Label capLabel = new Label();
            capLabel.Text = "Capture channel:";
            capLabel.AutoSize = true;
            capLabel.Location = new Point(14, 126);
            scanBox.Controls.Add(capLabel);

            cboCaptureMode = new ComboBox();
            cboCaptureMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cboCaptureMode.Items.AddRange(new object[] { "Grayscale (Blue channel)", "Grayscale (Green channel)", "Grayscale (Red channel)", "Color (RGB)", "Color (estimated RGB)" });
            cboCaptureMode.SelectedIndex = 0;
            cboCaptureMode.Location = new Point(130, 122);
            cboCaptureMode.Size = new Size(172, 24);
            scanBox.Controls.Add(cboCaptureMode);

            Label dpiLabel = new Label();
            dpiLabel.Text = "DPI:";
            dpiLabel.AutoSize = true;
            dpiLabel.Location = new Point(316, 126);
            scanBox.Controls.Add(dpiLabel);

            cboDpi = new ComboBox();
            cboDpi.DropDownStyle = ComboBoxStyle.DropDownList;
            cboDpi.Items.AddRange(new object[] { "150", "300" });
            cboDpi.SelectedIndex = 0;
            cboDpi.Location = new Point(354, 122);
            cboDpi.Size = new Size(46, 24);
            scanBox.Controls.Add(cboDpi);

            btnCapture = new Button();
            btnCapture.Text = "Capture Full A4 Page to BMP";
            btnCapture.Location = new Point(14, 156);
            btnCapture.Size = new Size(384, 32);
            btnCapture.Click += delegate { StartCaptureClicked(); };
            scanBox.Controls.Add(btnCapture);

            progressBar = new ProgressBar();
            progressBar.Location = new Point(14, 198);
            progressBar.Size = new Size(384, 18);
            progressBar.Minimum = 0;
            progressBar.Maximum = 100;
            scanBox.Controls.Add(progressBar);

            lblProgress = new Label();
            lblProgress.AutoSize = true;
            lblProgress.Location = new Point(14, 222);
            lblProgress.Text = "Ready.";
            scanBox.Controls.Add(lblProgress);

            btnOpenScans = new Button();
            btnOpenScans.Text = "Open Scans Folder";
            btnOpenScans.Location = new Point(14, 250);
            btnOpenScans.Size = new Size(130, 28);
            btnOpenScans.Click += delegate { OpenScansFolder(); };
            scanBox.Controls.Add(btnOpenScans);

            btnRefresh = new Button();
            btnRefresh.Text = "Refresh status";
            btnRefresh.Location = new Point(150, 250);
            btnRefresh.Size = new Size(120, 28);
            btnRefresh.Click += delegate { bootFailed = false; if (h == new IntPtr(-1)) EnsureOpen(); UpdateStatus(); };
            scanBox.Controls.Add(btnRefresh);

            btnScanGear = new Button();
            btnScanGear.Text = "Open ScanGear";
            btnScanGear.Font = new Font("Segoe UI", 8.5f);
            btnScanGear.Location = new Point(272, 250);
            btnScanGear.Size = new Size(130, 28);
            btnScanGear.Click += delegate { OpenScanGearClicked(); };
            scanBox.Controls.Add(btnScanGear);

            lblSaved = new Label();
            lblSaved.Location = new Point(14, 282);
            lblSaved.Size = new Size(384, 40);
            lblSaved.AutoEllipsis = true;
            lblSaved.ForeColor = Color.DimGray;
            lblSaved.Font = new Font("Segoe UI", 8f);
            lblSaved.Text = "No capture saved yet.";
            scanBox.Controls.Add(lblSaved);

            GroupBox previewBox = new GroupBox();
            previewBox.Text = "Image preview";
            previewBox.Location = new Point(436, 12);
            previewBox.Size = new Size(476, 662);
            Controls.Add(previewBox);

            picPreview = new PictureBox();
            picPreview.Location = new Point(12, 24);
            picPreview.Size = new Size(452, 560);
            picPreview.BorderStyle = BorderStyle.FixedSingle;
            picPreview.BackColor = Color.FromArgb(40, 40, 40);
            picPreview.SizeMode = PictureBoxSizeMode.Normal;
            picPreview.TabStop = true;
            picPreview.Paint += PicPreview_Paint;
            picPreview.MouseDown += PicPreview_MouseDown;
            picPreview.MouseMove += PicPreview_MouseMove;
            picPreview.MouseUp += PicPreview_MouseUp;
            picPreview.MouseWheel += PicPreview_MouseWheel;
            previewBox.Controls.Add(picPreview);

            Label zoomLabel = new Label();
            zoomLabel.Text = "Zoom:";
            zoomLabel.AutoSize = true;
            zoomLabel.Location = new Point(12, 594);
            previewBox.Controls.Add(zoomLabel);

            btnZoomOut = new Button();
            btnZoomOut.Text = "-";
            btnZoomOut.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnZoomOut.Location = new Point(50, 589);
            btnZoomOut.Size = new Size(26, 24);
            btnZoomOut.Click += delegate { ZoomPreviewBy(1.0 / 1.25, picPreview.ClientSize.Width / 2, picPreview.ClientSize.Height / 2); };
            previewBox.Controls.Add(btnZoomOut);

            lblPreviewZoom = new Label();
            lblPreviewZoom.Text = "--";
            lblPreviewZoom.TextAlign = ContentAlignment.MiddleCenter;
            lblPreviewZoom.Location = new Point(78, 594);
            lblPreviewZoom.Size = new Size(42, 18);
            lblPreviewZoom.Font = new Font("Segoe UI", 8.5f);
            previewBox.Controls.Add(lblPreviewZoom);

            btnZoomIn = new Button();
            btnZoomIn.Text = "+";
            btnZoomIn.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnZoomIn.Location = new Point(122, 589);
            btnZoomIn.Size = new Size(26, 24);
            btnZoomIn.Click += delegate { ZoomPreviewBy(1.25, picPreview.ClientSize.Width / 2, picPreview.ClientSize.Height / 2); };
            previewBox.Controls.Add(btnZoomIn);

            btnZoomFit = new Button();
            btnZoomFit.Text = "Fit";
            btnZoomFit.Location = new Point(152, 589);
            btnZoomFit.Size = new Size(40, 24);
            btnZoomFit.Click += delegate { ResetPreviewZoom(); };
            previewBox.Controls.Add(btnZoomFit);

            btnZoomActual = new Button();
            btnZoomActual.Text = "100%";
            btnZoomActual.Location = new Point(196, 589);
            btnZoomActual.Size = new Size(46, 24);
            btnZoomActual.Click += delegate { ZoomPreviewToActual(); };
            previewBox.Controls.Add(btnZoomActual);

            Label zoomHint = new Label();
            zoomHint.Text = "Wheel zoom; Ctrl or middle-drag pan";
            zoomHint.AutoSize = true;
            zoomHint.Location = new Point(252, 594);
            zoomHint.Font = new Font("Segoe UI", 7.5f);
            zoomHint.ForeColor = Color.DimGray;
            previewBox.Controls.Add(zoomHint);
            UpdateZoomUi();
            UpdatePreviewCursor();

            lblPreviewInfo = new Label();
            lblPreviewInfo.AutoSize = true;
            lblPreviewInfo.Location = new Point(12, 622);
            lblPreviewInfo.Text = "No image yet.";
            previewBox.Controls.Add(lblPreviewInfo);

            LinkLabel lnkRepo = new LinkLabel();
            lnkRepo.Text = "Source and credits: github.com/rughinnit/canoscan-3200f";
            lnkRepo.AutoSize = true;
            lnkRepo.Location = new Point(14, 662);
            lnkRepo.Font = new Font("Segoe UI", 8.5f);
            lnkRepo.LinkClicked += delegate { try { Process.Start("https://github.com/rughinnit/canoscan-3200f"); } catch { } };
            Controls.Add(lnkRepo);

            Label lblCloseWarning = new Label();
            lblCloseWarning.AutoSize = false;
            lblCloseWarning.Location = new Point(14, 690);
            lblCloseWarning.Size = new Size(896, 40);
            lblCloseWarning.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblCloseWarning.ForeColor = Color.DarkRed;
            lblCloseWarning.Text = "IMPORTANT: Close this control panel before scanning with ScanGear or another TWAIN/WIA application. Only one program can use the scanner at a time.";
            Controls.Add(lblCloseWarning);

            settingsPanel = new AdvancedSettingsPanel(scanSettings);
            settingsPanel.Location = new Point(920, 12);
            settingsPanel.Size = new Size(548, 744);
            settingsPanel.SettingsChanged += delegate(ScanSettings s) { AdvancedSettingsChanged(s); };
            Controls.Add(settingsPanel);

            GroupBox warmBox = new GroupBox();
            warmBox.Text = "Warm-up and scan preparation";
            warmBox.Location = new Point(12, 764);
            warmBox.Size = new Size(1456, 84);
            Controls.Add(warmBox);

            btnWarmup = new Button();
            btnWarmup.Text = "Warm up lamp";
            btnWarmup.Location = new Point(10, 15);
            btnWarmup.Size = new Size(110, 26);
            btnWarmup.Click += delegate { StartWarmup(); };
            warmBox.Controls.Add(btnWarmup);

            Label warmSecLabel = new Label();
            warmSecLabel.Text = "Max warm-up (s):";
            warmSecLabel.AutoSize = true;
            warmSecLabel.Location = new Point(130, 19);
            warmBox.Controls.Add(warmSecLabel);

            nudWarmupSeconds = new NumericUpDown();
            nudWarmupSeconds.Minimum = 10;
            nudWarmupSeconds.Maximum = 600;
            nudWarmupSeconds.Increment = 5;
            nudWarmupSeconds.DecimalPlaces = 0;
            nudWarmupSeconds.Value = Math.Max(10, Math.Min(600, scanSettings.WarmupSeconds));
            nudWarmupSeconds.Location = new Point(260, 15);
            nudWarmupSeconds.Size = new Size(60, 24);
            warmBox.Controls.Add(nudWarmupSeconds);

            lblWarmupState = new Label();
            lblWarmupState.Location = new Point(324, 15);
            lblWarmupState.Size = new Size(264, 22);
            lblWarmupState.AutoEllipsis = true;
            lblWarmupState.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            lblWarmupState.ForeColor = Color.DarkBlue;
            lblWarmupState.Text = "Lamp: waiting for scanner";
            warmBox.Controls.Add(lblWarmupState);

            lblWarmupFriendly = new Label();
            lblWarmupFriendly.Location = new Point(10, 42);
            lblWarmupFriendly.Size = new Size(478, 36);
            lblWarmupFriendly.Font = new Font("Segoe UI", 8f);
            lblWarmupFriendly.ForeColor = Color.DarkSlateGray;
            lblWarmupFriendly.Text = "Waiting for the scanner. Plain-language warm-up status will appear here.";
            warmBox.Controls.Add(lblWarmupFriendly);

            btnWarmupLog = new Button();
            btnWarmupLog.Text = "Full log...";
            btnWarmupLog.Font = new Font("Segoe UI", 8.5f);
            btnWarmupLog.Location = new Point(494, 43);
            btnWarmupLog.Size = new Size(88, 26);
            btnWarmupLog.Click += delegate { ShowWarmupLogWindow(); };
            warmBox.Controls.Add(btnWarmupLog);

            txtWarmupLog = new TextBox();
            txtWarmupLog.Multiline = true;
            txtWarmupLog.ReadOnly = true;
            txtWarmupLog.ScrollBars = ScrollBars.Vertical;
            txtWarmupLog.Location = new Point(594, 16);
            txtWarmupLog.Size = new Size(850, 60);
            txtWarmupLog.Font = new Font("Consolas", 8f);
            txtWarmupLog.BackColor = Color.White;
            txtWarmupLog.Text = "Ready. Warm-up details will appear here.\r\n";
            warmupFullLog.Append("Ready. Warm-up details will appear here.\r\n");
            warmBox.Controls.Add(txtWarmupLog);

            nudWarmupSeconds.ValueChanged += delegate
            {
                if (scanSettings.WarmupSeconds != (int)nudWarmupSeconds.Value)
                {
                    scanSettings.WarmupSeconds = (int)nudWarmupSeconds.Value;
                    if (settingsTimer != null)
                    {
                        settingsTimer.Stop();
                        settingsTimer.Start();
                    }
                }
            };

            statusTimer = new System.Windows.Forms.Timer();
            statusTimer.Interval = 500;
            statusTimer.Tick += delegate { OnTick(); };
            statusTimer.Start();

            settingsTimer = new System.Windows.Forms.Timer();
            settingsTimer.Interval = 90;
            settingsTimer.Tick += delegate
            {
                settingsTimer.Stop();
                RequestPreviewRebuild();
                SaveSettingsNow();
            };

            UpdateBottomLimitLabel();

            Load += delegate { EnsureOpen(); UpdateStatus(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            {
                if (moving)
                {
                    e.Cancel = true;
                    lblState.Text = "State: stop the current movement or scan before closing";
                    return;
                }
                statusTimer.Stop();
                if (settingsTimer != null) settingsTimer.Stop();
                cancelWarmupRequested = true;
                try { SaveSettingsNow(); } catch { }
                CloseDevice();
            };
        }

        // ---------------- USB device layer ----------------

        bool Vendor(uint value, uint index, byte bRequest, byte bmType, bool dirIn, byte[] data)
        {
            int len = data.Length;
            IntPtr buf = Marshal.AllocHGlobal(Math.Max(len, 1));
            for (int i = 0; i < len; i++) Marshal.WriteByte(buf, i, data[i]);
            IO_BLOCK_EX blk = new IO_BLOCK_EX();
            blk.uOffset = value; blk.uLength = (uint)len; blk.pbyData = buf; blk.uIndex = index;
            blk.bRequest = bRequest; blk.bmRequestType = bmType; blk.fTransferDirectionIn = (byte)(dirIn ? 1 : 0);
            int size = Marshal.SizeOf(typeof(IO_BLOCK_EX));
            IntPtr inBuf = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(blk, inBuf, false);
            int ret = 0;
            bool ok = DeviceIoControl(h, IOCTL_SEND_USB_REQUEST, inBuf, size, buf, len, out ret, IntPtr.Zero);
            if (dirIn && ok && ret > 0) for (int i = 0; i < Math.Min(len, ret); i++) data[i] = Marshal.ReadByte(buf, i);
            Marshal.FreeHGlobal(inBuf);
            Marshal.FreeHGlobal(buf);
            return ok;
        }

        bool CmdOut(uint value, byte[] data)
        {
            if (h == new IntPtr(-1)) return false;
            return Vendor(value, 0, 0x04, 0x40, false, data);
        }

        bool CmdOutIdx(uint value, uint index, byte[] data)
        {
            if (h == new IntPtr(-1)) return false;
            return Vendor(value, index, 0x04, 0x40, false, data);
        }

        bool BulkWrite(byte[] data, int timeoutMs)
        {
            int len = data.Length;
            IntPtr buf = Marshal.AllocHGlobal(len);
            Marshal.Copy(data, 0, buf, len);
            IntPtr ev = CreateEventW(IntPtr.Zero, true, false, null);
            IntPtr ov = Marshal.AllocHGlobal(40);
            for (int i = 0; i < 40; i++) Marshal.WriteByte(ov, i, 0);
            Marshal.WriteIntPtr(ov, 24, ev);
            ResetEvent(ev);
            uint xfer = 0;
            bool ok = WriteFile(h, buf, (uint)len, IntPtr.Zero, ov);
            int e = ok ? 0 : Marshal.GetLastWin32Error();
            if (ok) ok = GetOverlappedResult(h, ov, out xfer, false);
            else if (e == 997)
            {
                uint w = WaitForSingleObject(ev, (uint)timeoutMs);
                if (w == 0) ok = GetOverlappedResult(h, ov, out xfer, false);
                else
                {
                    CancelIoEx(h, ov);
                    uint x2;
                    GetOverlappedResult(h, ov, out x2, true);
                    ok = false;
                }
            }
            Marshal.FreeHGlobal(ov);
            CloseHandle(ev);
            Marshal.FreeHGlobal(buf);
            return ok && xfer == (uint)len;
        }

        bool BulkRead(int len, int timeoutMs, out byte[] data, out int err)
        {
            data = new byte[0]; err = 0;
            IntPtr buf = Marshal.AllocHGlobal(len);
            IntPtr ev = CreateEventW(IntPtr.Zero, true, false, null);
            IntPtr ov = Marshal.AllocHGlobal(40);
            for (int i = 0; i < 40; i++) Marshal.WriteByte(ov, i, 0);
            Marshal.WriteIntPtr(ov, 24, ev);
            ResetEvent(ev);
            uint xfer = 0;
            bool ok = ReadFile(h, buf, (uint)len, IntPtr.Zero, ov);
            int e = ok ? 0 : Marshal.GetLastWin32Error();
            if (ok)
            {
                ok = GetOverlappedResult(h, ov, out xfer, false);
                if (!ok) err = Marshal.GetLastWin32Error();
            }
            else if (e == 997)
            {
                uint w = WaitForSingleObject(ev, (uint)timeoutMs);
                if (w == 0)
                {
                    ok = GetOverlappedResult(h, ov, out xfer, false);
                    if (!ok) err = Marshal.GetLastWin32Error();
                }
                else
                {
                    err = (w == 258) ? 1460 : (int)w;
                    CancelIoEx(h, ov);
                    uint x2;
                    GetOverlappedResult(h, ov, out x2, true);
                    ok = false;
                }
            }
            else err = e;
            if (ok)
            {
                data = new byte[xfer];
                Marshal.Copy(buf, data, 0, (int)xfer);
            }
            Marshal.FreeHGlobal(ov);
            CloseHandle(ev);
            Marshal.FreeHGlobal(buf);
            return ok;
        }

        bool ReadStatusChecked(int len, out byte[] d)
        {
            d = new byte[len];
            if (h == new IntPtr(-1)) return false;
            return Vendor(0x0040, 0, 0x04, 0xC0, true, d);
        }

        bool BootFirmwareIfNeeded()
        {
            try
            {
                byte[] ver = new byte[8];
                if (!Vendor(0x0080, 0, 0x04, 0xC0, true, ver)) return false;
                if (Encoding.ASCII.GetString(ver) == "00000054")
                {
                    PostWarmupLog("Firmware 00000054 is already running; no upload needed");
                    return true;
                }
                PostWarmupLog("Firmware 00000054 is not running; uploading 39,492 bytes");
                SetWarmupFriendly("Updating scanner firmware. Keep the scanner powered on and connected...");

                string fwPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "firmware-0054.bin");
                if (!File.Exists(fwPath)) return false;
                byte[] fwRaw = File.ReadAllBytes(fwPath);
                int fwLen = (fwRaw.Length + 511) & ~511;
                byte[] fw = new byte[fwLen];
                Buffer.BlockCopy(fwRaw, 0, fw, 0, fwRaw.Length);

                if (!CmdOut(0x00f0, new byte[] { 0, 0, 0, 0, 0 })) return false;
                byte[] slen = new byte[4];
                for (int i = 0; i < 3; i++) slen[i] = (byte)((fwLen >> (8 * i + 1)) & 0xFF);
                if (!CmdOut(0x00f3, slen)) return false;
                if (!BulkWrite(fw, 5000)) return false;

                byte[] warmTimer = new byte[1];
                if (!Vendor(0x00e1, 0xfdf6, 0x0c, 0xC0, true, warmTimer)) return false;
                if (!CmdOut(0x00b0, new byte[] { 0, 0, 0 })) return false;
                byte[] warmUp = new byte[3];
                if (!Vendor(0x002c, 0, 0x04, 0xC0, true, warmUp)) return false;
                warmUp[0] = 0x80;
                int wt = warmTimer[0];
                int adjustedWt = wt + wt / 24;
                PostWarmupLog("Firmware boot warm-up timer: raw=" + wt + ", adjusted=" + adjustedWt + ", remaining=" + warmUp[1]);
                wt = adjustedWt;
                if (wt <= warmUp[1]) warmUp[1] = (byte)(warmUp[1] - wt);
                warmUp[2] = 0;
                if (!CmdOut(0x002b, warmUp)) return false;

                for (int i = 0; i < 25; i++)
                {
                    Thread.Sleep(150);
                    Application.DoEvents();
                    byte[] v2 = new byte[8];
                    if (Vendor(0x0080, 0, 0x04, 0xC0, true, v2) && Encoding.ASCII.GetString(v2) == "00000054")
                    {
                        PostWarmupLog("Firmware 00000054 uploaded and verified");
                        SetWarmupFriendly("Firmware updated. Preparing the scanner for warm-up...");
                        return true;
                    }
                }
                PostWarmupLog("Firmware 00000054 upload failed verification");
                SetWarmupFriendly("Firmware update did not verify. Click Refresh status to retry.");
                return false;
            }
            catch { return false; }
        }

        void EnsureOpen()
        {
            if (h != new IntPtr(-1) || bootFailed) return;
            for (int port = 0; port < 16; port++)
            {
                IntPtr cand = CreateFileW(@"\\.\Usbscan" + port, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
                if (cand != new IntPtr(-1))
                {
                    h = cand;
                    currentPort = port;
                    moving = true;
                    SetEnabledState();
                    lblConn.Text = "Device: checking firmware (Usbscan" + port + ")";
                    lblConn.ForeColor = Color.DarkSlateGray;
                    lblConn.Refresh();
                    Application.DoEvents();
                    PostWarmupLog("Scanner found on Usbscan" + port + "; checking firmware version");
                    SetWarmupFriendly("Scanner connected on Usbscan" + port + ". Checking firmware and preparing the lamp...");
                    bool booted = BootFirmwareIfNeeded();
                    moving = false;
                    if (booted)
                    {
                        deviceReady = true;
                        lblConn.Text = "Device: connected (Usbscan" + port + ")";
                        lblConn.ForeColor = Color.DarkGreen;
                        lblProgress.Text = "Device connected; preparing lamp warm-up...";
                        PostWarmupLog("Scanner ready on Usbscan" + port + "; starting automatic lamp warm-up");
                        if (!lampWarmed)
                        {
                            SetEnabledState();
                            StartWarmup();
                        }
                        else
                        {
                            SetWarmupFriendly("Scanner connected. Lamp is already marked warm; scanner is ready.");
                            SetEnabledState();
                            UpdateStatus();
                        }
                        return;
                    }
                    CloseDevice();
                    bootFailed = true;
                    lblConn.Text = "Device: firmware boot failed - click Refresh status";
                    lblConn.ForeColor = Color.Firebrick;
                    PostWarmupLog("Firmware boot failed; click Refresh status to retry");
                    SetWarmupFriendly("Scanner firmware did not start. Click Refresh status to try again.");
                    SetEnabledState();
                    return;
                }
            }
            h = new IntPtr(-1);
            currentPort = -1;
            deviceReady = false;
            lblConn.Text = "Device: not connected";
            lblConn.ForeColor = Color.Firebrick;
            PostWarmupLog("No scanner found on Usbscan0..Usbscan15; check power and USB connection");
            SetWarmupFriendly("No scanner found. Check that the scanner is powered on and connected by USB, then click Refresh status.");
            SetEnabledState();
        }

        void CloseDevice()
        {
            if (h != new IntPtr(-1))
            {
                CloseHandle(h);
                h = new IntPtr(-1);
            }
            currentPort = -1;
            deviceReady = false;
            lampWarmed = false;
            cancelWarmupRequested = true;
        }

        int GetLinePos()
        {
            if (h == new IntPtr(-1)) return -1;
            byte[] s;
            if (!ReadStatusChecked(4, out s)) return -1;
            return (s[2] << 8) | s[3];
        }

        // ---------------- Scanner protocol helpers ----------------

        byte ReadByteReg(uint addr)
        {
            byte[] d = new byte[1];
            Vendor(0x00e1, addr, 0x0c, 0xC0, true, d);
            return d[0];
        }

        void WriteByteReg(uint addr, byte val)
        {
            Vendor(0x00e0, addr, 0x04, 0x40, false, new byte[] { val, 0 });
        }

        bool InitLampOn()
        {
            // Reference cs3200f r_wd_set(4000, 20000) + r_lamp_on(LAMP_MAIN_HIGH).
            // The lamp watchdog and 0x002B index 1 command are required to relight the lamp
            // after another driver or a low-power state has turned it off.
            CmdOut(0x0050, new byte[] { 0x0F, 0xA0, 0x4E, 0x20, 0x00 });
            WriteByteReg(0xFFBF, (byte)(ReadByteReg(0xFFBF) & 0xF3));
            WriteByteReg(0xFFB0, (byte)(ReadByteReg(0xFFB0) | 0x8C));
            WriteByteReg(0xFFB1, (byte)((ReadByteReg(0xFFB1) & 0x7F) | 0x0C));
            return CmdOutIdx(0x002B, 1, new byte[] { 0xFF, 0x00 });
        }

        void InitLamp(int warmupMs)
        {
            PostWarmupLog("Lamp settling before scan: waiting " + warmupMs + " ms");
            if (!InitLampOn()) throw new Exception("Lamp-on command failed.");
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < warmupMs)
            {
                int remain = warmupMs - (int)sw.ElapsedMilliseconds;
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (IsDisposed) return;
                        lblProgress.Text = "Warm-up: lamp settling " + remain + " ms remaining";
                    });
                }
                catch { }
                Thread.Sleep(Math.Min(100, Math.Max(1, remain)));
            }
            PostWarmupLog("Lamp settle before scan complete (" + warmupMs + " ms)");
        }

        void PostWarmupLog(string text)
        {
            Action add = delegate
            {
                if (IsDisposed || txtWarmupLog == null || txtWarmupLog.IsDisposed) return;
                string line = DateTime.Now.ToString("HH:mm:ss.fff") + "  " + text + Environment.NewLine;
                warmupFullLog.Append(line);
                txtWarmupLog.AppendText(line);
                txtWarmupLog.SelectionStart = txtWarmupLog.TextLength;
                txtWarmupLog.ScrollToCaret();
                if (warmupLogWindow != null && !warmupLogWindow.IsDisposed && txtWarmupLogDetail != null && !txtWarmupLogDetail.IsDisposed)
                {
                    txtWarmupLogDetail.AppendText(line);
                    txtWarmupLogDetail.SelectionStart = txtWarmupLogDetail.TextLength;
                    txtWarmupLogDetail.ScrollToCaret();
                }
            };
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(add);
                else add();
            }
            catch { }
        }

        void SetWarmupState(string text, Color color)
        {
            Action set = delegate
            {
                if (IsDisposed || lblWarmupState == null) return;
                lblWarmupState.Text = text;
                lblWarmupState.ForeColor = color;
            };
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(set);
                else set();
            }
            catch { }
        }

        void SetWarmupFriendly(string text)
        {
            Action set = delegate
            {
                if (IsDisposed || lblWarmupFriendly == null) return;
                lblWarmupFriendly.Text = text;
            };
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(set);
                else set();
            }
            catch { }
        }

        void ShowWarmupLogWindow()
        {
            if (warmupLogWindow != null && !warmupLogWindow.IsDisposed)
            {
                if (txtWarmupLogDetail != null && !txtWarmupLogDetail.IsDisposed)
                {
                    txtWarmupLogDetail.Text = warmupFullLog.ToString();
                    txtWarmupLogDetail.SelectionStart = txtWarmupLogDetail.TextLength;
                    txtWarmupLogDetail.ScrollToCaret();
                }
                warmupLogWindow.Activate();
                return;
            }
            Form f = new Form();
            f.Text = "Warm-up and scan preparation - full log";
            f.StartPosition = FormStartPosition.CenterParent;
            f.ClientSize = new Size(900, 520);
            f.MinimumSize = new Size(600, 300);
            f.Font = new Font("Segoe UI", 9f);

            TextBox box = new TextBox();
            box.Multiline = true;
            box.ReadOnly = true;
            box.ScrollBars = ScrollBars.Both;
            box.WordWrap = false;
            box.Font = new Font("Consolas", 8.5f);
            box.BackColor = Color.White;
            box.Location = new Point(8, 8);
            box.Size = new Size(884, 460);
            box.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            box.Text = warmupFullLog.ToString();
            f.Controls.Add(box);

            Button copy = new Button();
            copy.Text = "Copy log";
            copy.Location = new Point(8, 480);
            copy.Size = new Size(90, 28);
            copy.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            copy.Click += delegate
            {
                try { Clipboard.SetText(warmupFullLog.ToString()); } catch { }
            };
            f.Controls.Add(copy);

            Button close = new Button();
            close.Text = "Close";
            close.Location = new Point(104, 480);
            close.Size = new Size(80, 28);
            close.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            close.Click += delegate { if (warmupLogWindow != null && !warmupLogWindow.IsDisposed) warmupLogWindow.Close(); };
            f.Controls.Add(close);

            Label note = new Label();
            note.Text = "Complete timestamped log. New lines appear here while warm-up or scanning continues.";
            note.AutoSize = true;
            note.Location = new Point(200, 485);
            note.ForeColor = Color.DimGray;
            note.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
            f.Controls.Add(note);

            f.FormClosed += delegate
            {
                warmupLogWindow = null;
                txtWarmupLogDetail = null;
            };
            warmupLogWindow = f;
            txtWarmupLogDetail = box;
            box.SelectionStart = box.TextLength;
            box.ScrollToCaret();
            f.Show(this);
        }

        class LampLevels
        {
            public int RMin = 255, RMax = 0;
            public int GMin = 255, GMax = 0;
            public int BMin = 255, BMax = 0;
        }

        void PostWarmupPosition(int pos, bool atHome, string stateText)
        {
            Action update = delegate
            {
                if (IsDisposed) return;
                lastKnownPos = pos;
                lastHomeSensorAtHome = atHome;
                positionTrusted = atHome && pos == 0;
                lblPos.Text = FormatPositionText(pos);
                if (!string.IsNullOrEmpty(stateText)) lblState.Text = stateText;
            };
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(update);
                else update();
            }
            catch { }
        }

        void StartWarmup()
        {
            if (warmingUp || scanning || moving || scanGearActive) return;
            if (h == new IntPtr(-1) || !deviceReady)
            {
                lblWarmupState.Text = "Lamp: scanner not connected";
                lblWarmupState.ForeColor = Color.Firebrick;
                SetWarmupFriendly("Scanner is not connected. Check power and USB, then click Refresh status.");
                return;
            }
            int maxSeconds = (int)nudWarmupSeconds.Value;
            if (maxSeconds < 10) maxSeconds = 10;
            if (maxSeconds > 600) maxSeconds = 600;
            cancelWarmupRequested = false;
            warmingUp = true;
            lampWarmed = false;
            warmupSummary = "";
            lblWarmupState.Text = "Lamp warming up...";
            lblWarmupState.ForeColor = Color.DarkBlue;
            lblProgress.Text = "Lamp warm-up: measuring lamp stability (max " + maxSeconds + " s)...";
            lblState.Text = "State: lamp warm-up in progress...";
            lblWarmupFriendly.ForeColor = Color.DarkSlateGray;
            SetWarmupFriendly("Turning on the lamp and preparing the brightness test. Preview and capture stay disabled until the lamp is measured stable.");
            SetEnabledState();
            PostWarmupLog("--- Lamp warm-up started: adaptive stability test using 600 dpi stationary line scans; maximum wait " + maxSeconds + " s ---");
            bool on = false;
            try { on = InitLampOn(); }
            catch (Exception ex) { PostWarmupLog("Lamp-on error: " + ex.Message); }
            if (!on)
            {
                PostWarmupLog("Warm-up stopped: lamp-on command failed");
                CompleteWarmup(false, "lamp-on command failed");
                return;
            }
            PostWarmupLog("Lamp turned on at high brightness (control registers set)");
            SetWarmupFriendly("Lamp is on. Running short stationary test scans to check that the lamp brightness has stopped changing...");
            Thread t = new Thread(delegate() { WarmupWorker(maxSeconds); });
            t.IsBackground = true;
            t.Name = "LampWarmup";
            t.Start();
        }

        // Reference cs3200f r_move: sensor/register-guided relative move to an exact line.
        bool MoveToWarmupLine(int target, out string detail)
        {
            detail = "";
            if (h == new IntPtr(-1)) { detail = "scanner disconnected"; return false; }
            if (target < SoftMinLines || target > bottomLimit) { detail = "target line " + target + " outside safe range"; return false; }
            byte[] st;
            if (!ReadStatusChecked(4, out st)) { detail = "status read failed before move"; return false; }
            if (st[0] != 0x00 && st[0] != 0x1F) { detail = "scanner busy before move (0x" + st[0].ToString("X2") + ")"; return false; }
            int cur = (st[2] << 8) | st[3];
            if (cur == target)
            {
                PostWarmupPosition(cur, st[1] == 0, "State: warm-up carriage at line " + cur);
                return true;
            }
            bool back = target < cur;
            int dist = Math.Abs(target - cur);
            if (dist > 0xFFFF) { detail = "move distance too large"; return false; }
            if (!SetMoveCurveAndMotor()) { detail = "move ramp/motor setup failed"; return false; }
            byte[] cmd = new byte[5];
            cmd[0] = 0;
            cmd[1] = (byte)((dist >> 8) & 0xFF);
            cmd[2] = (byte)(dist & 0xFF);
            cmd[3] = 2;
            cmd[4] = 0;
            if (!CmdOut(back ? 0x0024u : 0x0023u, cmd)) { detail = "move command failed"; return false; }
            int lastPos = cur;
            for (int i = 0; i < 400; i++)
            {
                Thread.Sleep(50);
                if (cancelWarmupRequested || IsDisposed) { detail = "cancelled"; return false; }
                byte[] s;
                if (!ReadStatusChecked(4, out s)) { detail = "status read failed while moving at line " + lastPos; return false; }
                int pos = (s[2] << 8) | s[3];
                lastPos = pos;
                PostWarmupPosition(pos, s[1] == 0, "State: warm-up moving carriage to line " + target + "...");
                if (pos == target) return true;
            }
            detail = "move stopped before target " + target + " (last line " + lastPos + ")";
            return false;
        }

        // Reference cs3200f r_level_scan at 600 dpi, color, single stationary line at line 420.
        LampLevels ReadLampLevels600(out string failure)
        {
            failure = "";
            if (cancelWarmupRequested || IsDisposed) { failure = "cancelled"; return null; }
            string moveDetail;
            if (!MoveToWarmupLine(420, out moveDetail))
            {
                failure = "move to level-scan line 420 failed: " + moveDetail;
                return null;
            }
            try
            {
                UploadScanParamTable(600);
            }
            catch (Exception ex)
            {
                failure = "600 dpi parameter upload failed: " + ex.Message;
                return null;
            }
            byte[] cmd = new byte[29];
            cmd[0] = (byte)(1666 & 0xFF);
            cmd[1] = (byte)((1666 >> 8) & 0xFF);
            cmd[2] = (byte)(600 & 0xFF);
            cmd[3] = (byte)((600 >> 8) & 0xFF);
            cmd[4] = 3;
            cmd[5] = 0x40;
            cmd[9] = 10;
            cmd[24] = (byte)(600 & 0xFF);
            cmd[25] = (byte)((600 >> 8) & 0xFF);
            if (!CmdOut(0x0031, cmd))
            {
                failure = "level-scan command 0x0031 failed";
                return null;
            }
            const int samplesPerChannel = 5120;
            const int totalBytes = samplesPerChannel * 3;
            byte[] scan = new byte[totalBytes];
            int received = 0;
            bool readOk = true;
            int readErr = 0;
            Stopwatch readSw = Stopwatch.StartNew();
            while (received < totalBytes)
            {
                int want = totalBytes - received;
                byte[] chunk;
                int err;
                if (!BulkRead(want, 8000, out chunk, out err))
                {
                    readOk = false;
                    readErr = err;
                    break;
                }
                if (chunk.Length == 0)
                {
                    readOk = false;
                    readErr = -1;
                    break;
                }
                int take = Math.Min(chunk.Length, want);
                Buffer.BlockCopy(chunk, 0, scan, received, take);
                received += take;
                if (readSw.ElapsedMilliseconds > 30000)
                {
                    readOk = false;
                    readErr = -2;
                    break;
                }
            }
            bool resetOk = ResetScanWait();
            if (!readOk)
            {
                failure = "level-scan bulk read failed at byte " + received + " of " + totalBytes + " (err=" + readErr + ")";
                return null;
            }
            if (!resetOk)
            {
                failure = "level-scan reset state wait failed";
                return null;
            }
            LampLevels levels = new LampLevels();
            int gOff = samplesPerChannel;
            int bOff = samplesPerChannel * 2;
            for (int i = 0; i < samplesPerChannel; i++)
            {
                int r = scan[i];
                int g = scan[gOff + i];
                int b = scan[bOff + i];
                if (r < levels.RMin) levels.RMin = r;
                if (r > levels.RMax) levels.RMax = r;
                if (g < levels.GMin) levels.GMin = g;
                if (g > levels.GMax) levels.GMax = g;
                if (b < levels.BMin) levels.BMin = b;
                if (b > levels.BMax) levels.BMax = b;
            }
            return levels;
        }

        void LogLampLevels(int sample, LampLevels lv)
        {
            PostWarmupLog("Lamp test scan " + sample + " (600 dpi, line 420): red " + lv.RMin + "-" + lv.RMax +
                ", green " + lv.GMin + "-" + lv.GMax + ", blue " + lv.BMin + "-" + lv.BMax + " (0-255 brightness range)");
        }

        bool WarmupCountdown(int totalMs, int sampleNumber, Stopwatch totalSw, int maxMs)
        {
            Stopwatch sw = Stopwatch.StartNew();
            int lastSec = -1;
            while (sw.ElapsedMilliseconds < totalMs)
            {
                if (cancelWarmupRequested || IsDisposed) return false;
                if (totalSw.ElapsedMilliseconds >= maxMs) return false;
                int remain = totalMs - (int)sw.ElapsedMilliseconds;
                int sec = (remain + 999) / 1000;
                if (sec != lastSec)
                {
                    lastSec = sec;
                    SetWarmupState("Lamp: next check in " + sec + " s", Color.DarkBlue);
                }
                Thread.Sleep(Math.Min(100, Math.Max(1, remain)));
            }
            return !(cancelWarmupRequested || IsDisposed);
        }

        // Port of Canon cs3200f r_lamp_settle: AFE lamp settings, repeated 600 dpi
        // single-line level scans 5 s apart, sum-of-endpoint differences < 3, then home.
        void WarmupWorker(int maxSeconds)
        {
            Stopwatch totalSw = Stopwatch.StartNew();
            int maxMs = maxSeconds * 1000;
            bool settled = false;
            string failure = null;
            string summary = "";
            try
            {
                PostWarmupLog("Preparing lamp test: sensor offsets 0x60, gains 0x4B; loading gamma identity, null shading, and 600 dpi timing tables");
                SetWarmupFriendly("Preparing the lamp test: loading sensor, gamma, shading, and 600 dpi timing tables...");
                SetAfe(0x60, 0x60, 0x60, 0x4B, 0x4B, 0x4B);
                UploadGammaIdentity();
                UploadNullShading();
                SetupScanTables(600, 1666);
                PostWarmupLog("Lamp-test setup ready; moving carriage to stationary test line 420 (0.175 in from home)");
                SetWarmupFriendly("Moving the carriage to the test position (line 420). The scanner takes short stationary readings at this spot.");
                int checks = 0;
                int scanCount = 0;
                bool havePrev = false;
                LampLevels prev = null;
                while (!settled)
                {
                    if (cancelWarmupRequested || IsDisposed) { failure = "cancelled"; break; }
                    if (totalSw.ElapsedMilliseconds >= maxMs)
                    {
                        failure = "max warm-up time reached (" + (totalSw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s)";
                        break;
                    }
                    string scanFailure;
                    LampLevels cur = ReadLampLevels600(out scanFailure);
                    if (cur == null)
                    {
                        failure = scanFailure == "cancelled" ? "cancelled" : "level scan failed: " + scanFailure;
                        break;
                    }
                    scanCount++;
                    LogLampLevels(scanCount, cur);
                    SetWarmupState("Lamp: reading " + scanCount + " taken", Color.DarkBlue);
                    if (!havePrev)
                    {
                        if ((cur.RMax - cur.RMin) < 10 && (cur.GMax - cur.GMin) < 10 && (cur.BMax - cur.BMin) < 10)
                            PostWarmupLog("Warning: all color-channel ranges are below 10; the lamp may not be on or the scanner cover may be closed");
                        prev = cur;
                        havePrev = true;
                        SetWarmupFriendly("First lamp reading taken. Waiting 5 seconds, then checking whether the brightness has stopped changing...");
                    }
                    else
                    {
                        int diff = (cur.RMin - prev.RMin) + (cur.RMax - prev.RMax)
                            + (cur.GMin - prev.GMin) + (cur.GMax - prev.GMax)
                            + (cur.BMin - prev.BMin) + (cur.BMax - prev.BMax);
                        checks++;
                        PostWarmupLog("Stability check " + checks + ": brightness drift " + diff + " (lamp is steady when absolute drift is below 3)");
                        if (Math.Abs(diff) < 3)
                        {
                            settled = true;
                            summary = (totalSw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s";
                            PostWarmupLog("Lamp is steady: absolute drift " + Math.Abs(diff) + " is below 3 after " + checks + " check(s) and " +
                                (totalSw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s");
                            SetWarmupFriendly("Lamp is stable (drift " + Math.Abs(diff) + ", target below 3). Returning the carriage home...");
                            break;
                        }
                        prev = cur;
                        if (checks >= 30)
                        {
                            failure = "lamp did not settle after 30 checks";
                            break;
                        }
                        SetWarmupFriendly("Lamp is still changing (drift " + diff + ", needs to be below 3). Waiting 5 seconds before the next check...");
                    }
                    if (totalSw.ElapsedMilliseconds >= maxMs)
                    {
                        failure = "max warm-up time reached (" + (totalSw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s)";
                        break;
                    }
                    int sleepMs = 5000;
                    int remaining = maxMs - (int)totalSw.ElapsedMilliseconds;
                    if (sleepMs > remaining) sleepMs = remaining;
                    if (sleepMs <= 0)
                    {
                        failure = "max warm-up time reached";
                        break;
                    }
                    SetWarmupState("Lamp: sample " + scanCount + " taken; wait 5 s", Color.DarkBlue);
                    if (!WarmupCountdown(sleepMs, scanCount + 1, totalSw, maxMs))
                    {
                        if (cancelWarmupRequested || IsDisposed) failure = "cancelled";
                        else failure = "max warm-up time reached (" + (totalSw.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s)";
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                failure = "warm-up error: " + ex.Message;
                PostWarmupLog("Warm-up error: " + ex.Message);
            }

            if (h != new IntPtr(-1) && !IsDisposed)
            {
                try
                {
                    PostWarmupLog("Lamp test finished; returning carriage to home position (sensor-guided)");
                    SetWarmupFriendly("Lamp check finished. Returning the carriage to the home position...");
                    string homeDetail;
                    bool homeOk = RunSensorHomeCore(delegate(byte[] s)
                    {
                        int pos = (s[2] << 8) | s[3];
                        PostWarmupPosition(pos, s[1] == 0, "State: warm-up auto-homing carriage...");
                    }, out homeDetail);
                    if (homeOk)
                    {
                        PostWarmupPosition(0, true, "State: lamp warm-up finished at home");
                        PostWarmupLog("Carriage home confirmed at line 0");
                    }
                    else
                    {
                        PostWarmupLog("Carriage home not confirmed: " + homeDetail);
                        if (settled)
                        {
                            settled = false;
                            failure = "auto-home not confirmed: " + homeDetail;
                        }
                    }
                }
                catch (Exception ex)
                {
                    PostWarmupLog("Carriage auto-home error: " + ex.Message);
                    if (settled)
                    {
                        settled = false;
                        failure = "auto-home error: " + ex.Message;
                    }
                }
            }

            if (cancelWarmupRequested || IsDisposed)
            {
                settled = false;
                if (failure == null) failure = "cancelled";
                PostWarmupLog("Warm-up cancelled");
                SetWarmupFriendly("Warm-up cancelled. Click Warm up lamp when you are ready to try again.");
            }
            else if (settled)
            {
                warmupSummary = summary;
                PostWarmupLog("Lamp warm-up complete: steady in " + summary + " (maximum allowed " + maxSeconds + " s); ready to preview or capture");
                SetWarmupFriendly("Lamp warm-up complete in " + summary + ". The lamp is steady; preview, capture, and Open ScanGear are ready.");
            }
            else
            {
                if (failure == null) failure = "not settled";
                warmupSummary = failure;
                PostWarmupLog("Lamp warm-up not complete: " + failure);
                SetWarmupFriendly("Warm-up did not finish: " + failure + ". Click Warm up lamp to try again.");
            }
            CompleteWarmup(settled, failure);
        }

        void CompleteWarmup(bool success, string failureReason)
        {
            Action done = delegate
            {
                if (IsDisposed) return;
                warmingUp = false;
                lampWarmed = success;
                if (success)
                {
                    lblWarmupState.Text = "Lamp: warm (settled in " + warmupSummary + ")";
                    lblWarmupState.ForeColor = Color.DarkGreen;
                    lblProgress.Text = "Lamp settled (measured); ready for preview or capture.";
                    lblWarmupFriendly.ForeColor = Color.DarkGreen;
                    lblWarmupFriendly.Text = "Lamp warm-up complete in " + warmupSummary + ". The lamp is steady; preview, capture, and Open ScanGear are ready.";
                }
                else
                {
                    lblWarmupState.Text = "Lamp: not settled; click Warm up lamp";
                    lblWarmupState.ForeColor = Color.Firebrick;
                    lblProgress.Text = "Lamp warm-up not complete: " + (failureReason ?? "not settled") + ". Click Warm up lamp.";
                    lblWarmupFriendly.ForeColor = Color.Firebrick;
                    lblWarmupFriendly.Text = "Warm-up did not finish: " + (failureReason ?? "not settled") + ". Click Warm up lamp to try again.";
                }
                SetEnabledState();
                UpdateStatus();
            };
            try
            {
                if (IsHandleCreated && InvokeRequired) BeginInvoke(done);
                else done();
            }
            catch { }
        }

        void SetAfe(byte offR, byte offG, byte offB, byte gainR, byte gainG, byte gainB)
        {
            CmdOutIdx(0x00d0, 0x20, new byte[] { 0, offR, 0 });
            CmdOutIdx(0x00d0, 0x21, new byte[] { 0, offG, 0 });
            CmdOutIdx(0x00d0, 0x22, new byte[] { 0, offB, 0 });
            CmdOutIdx(0x00d0, 0x28, new byte[] { 0, gainR, 0 });
            CmdOutIdx(0x00d0, 0x29, new byte[] { 0, gainG, 0 });
            CmdOutIdx(0x00d0, 0x2a, new byte[] { 0, gainB, 0 });
        }

        void MemWrite(uint addr, byte[] data)
        {
            byte[] saddr = new byte[5];
            for (int i = 0; i < 4; i++) saddr[i] = (byte)((addr >> (8 * i + 1)) & 0xFF);
            saddr[4] = 0;
            int len = data.Length;
            byte[] slen = new byte[4];
            for (int i = 0; i < 3; i++) slen[i] = (byte)((len >> (8 * i + 1)) & 0xFF);
            slen[3] = 0;
            CmdOut(0x00f0, saddr);
            CmdOut(0x00f3, slen);
            if (!BulkWrite(data, 5000)) throw new Exception("Scanner memory write failed at 0x" + addr.ToString("X"));
        }

        void RampUpload(int addr, int len, int start, int end)
        {
            const int PRE = 8;
            double a = (1.0 / start - 1.0 / end) / (double)len / (double)len;
            double b = -2.0 * a * (double)len;
            double c = 1.0 / (double)start;
            int count = len - PRE;
            byte[] cve = new byte[0x800];
            int spd = start;
            for (int i = 0; i < PRE; i++)
            {
                cve[i] = (byte)((spd >> 8) & 0xFF);
                cve[0x400 + i] = (byte)(spd & 0xFF);
            }
            int idx = PRE;
            for (int j = 0; j < count; j++, idx++)
            {
                spd = (int)(1.0 / (c + j * (b + j * a)));
                cve[idx] = (byte)((spd >> 8) & 0xFF);
                cve[0x400 + idx] = (byte)(spd & 0xFF);
            }
            for (; idx < 0x400; idx++)
            {
                cve[idx] = (byte)((spd >> 8) & 0xFF);
                cve[0x400 + idx] = (byte)(spd & 0xFF);
            }
            MemWrite((uint)addr, cve);
        }

        static readonly byte[] dd_param_300 = new byte[] {
            0xc0, 0x1f, 0xf0, 0x01, 0x00, 0x60, 0x00, 0x00,
            0x00, 0x0e, 0x00, 0x00, 0xc0, 0xff, 0xff, 0x3f,
            0xc0, 0xcc, 0xcc, 0x0c, 0x00, 0x00, 0x3c, 0x00,
            0x80, 0x87, 0x87, 0x07, 0xe0, 0x1d, 0x06, 0x04,
            0x14, 0x1d, 0x06, 0x18, 0x1d, 0x06, 0x01, 0x18,
            0xf0, 0x00, 0x26, 0x90, 0xc0, 0x1f, 0xf0, 0x01,
            0x00, 0xe0, 0x0f, 0x3e, 0x10, 0x04, 0x40, 0x9a,
            0x62, 0x07, 0x9e };

        // Reference cs3200f dd_param_600: CCD timing table for 600 dpi level scans.
        static readonly byte[] dd_param_600 = new byte[] {
            0xc0, 0xff, 0x03, 0x00, 0x00, 0x80, 0x03, 0x00,
            0x00, 0x78, 0x00, 0x00, 0xc0, 0xff, 0xff, 0x3f,
            0x40, 0x66, 0x66, 0x26, 0x00, 0x00, 0xe0, 0x01,
            0x00, 0x3c, 0x3c, 0x3c, 0xe0, 0x1d, 0x06, 0x04,
            0x14, 0x1d, 0x06, 0x18, 0x1d, 0x06, 0x01, 0x18,
            0xf0, 0x00, 0x06, 0x80, 0xc0, 0xff, 0x03, 0x00,
            0x00, 0x00, 0xfc, 0x3f, 0x10, 0x00, 0x40, 0x9a,
            0x62, 0x07, 0x9e };

        void UploadGammaIdentity()
        {
            byte[] gd = new byte[0x2000];
            for (int i = 0; i < gd.Length; i++) gd[i] = (byte)((i * 256) / 0x2000);
            MemWrite(0x010000, gd);
            MemWrite(0x110000, gd);
            MemWrite(0x012000, gd);
            MemWrite(0x112000, gd);
            MemWrite(0x014000, gd);
            MemWrite(0x114000, gd);
        }

        void UploadNullShading()
        {
            MemWrite(0x100000, new byte[0xf000]);
            for (uint addr = 0xff40; addr <= 0xff45; addr++) WriteByteReg(addr, 0xff);
            for (uint addr = 0xff46; addr <= 0xff58; addr++) WriteByteReg(addr, 0x00);
            WriteByteReg(0xff4f, 2);
        }

        void UploadScanParamTable(int dpi)
        {
            int strideLen, stride1, stride2;
            byte[] baseParam;
            if (dpi == 75) { strideLen = 24; stride1 = 24; stride2 = 1; baseParam = dd_param_300; }
            else if (dpi == 150) { strideLen = 16; stride1 = 8; stride2 = 1; baseParam = dd_param_300; }
            else if (dpi == 300) { strideLen = 16; stride1 = 4; stride2 = 1; baseParam = dd_param_300; }
            else if (dpi == 600) { strideLen = 16; stride1 = 2; stride2 = 2; baseParam = dd_param_600; }
            else throw new Exception("Unsupported parameter-table resolution " + dpi + " dpi.");
            byte[] param = new byte[512];
            Array.Copy(baseParam, param, baseParam.Length);
            param[0x01c0] = (byte)(strideLen - 1);
            for (int i = 0; i < strideLen; i++)
            {
                if (i % stride1 == 0) param[0x100 + i] = 1;
                if (i % stride2 == 0) param[0x180 + i] = 1;
            }
            MemWrite(0xf900, param);
        }

        void UploadScanRampsAndCurves(int exp)
        {
            RampUpload(0xDD00, 256, 925, exp);
            RampUpload(0xE500, 256, exp, exp);
            RampUpload(0xF100, 512, 600, exp);
            byte[] curves = new byte[] { 0x00, 0xFF, 0x00, 0xFF, 0x01, 0xFF, 0x01, 0xFF, 0x03, 0xFF, 0x00 };
            CmdOutIdx(0x002b, 8, curves);
            CmdOut(0x0029, new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00 });
        }

        void SetupScanTables(int dpi, int exp)
        {
            UploadScanParamTable(dpi);
            UploadScanRampsAndCurves(exp);
        }

        // Reference cs3200f r_mcurve + r_motor: upload move ramp, set move params, motor level 3.
        bool SetMoveCurveAndMotor()
        {
            try
            {
                RampUpload(0xDD00, 0x0400, 2000, 50);
                if (!CmdOutIdx(0x002b, 0x0010, new byte[] { 0x03, 0xff, 0x00 })) return false;
                byte b0 = ReadByteReg(0xFFB0);
                byte b1 = ReadByteReg(0xFFB1);
                WriteByteReg(0xFFB0, (byte)(b0 | 0x30));
                WriteByteReg(0xFFB1, (byte)((b1 & 0xCF) | 0x30));
                return (ReadByteReg(0xFFB0) & 0x30) == 0x30 && (ReadByteReg(0xFFB1) & 0x30) == 0x30;
            }
            catch { return false; }
        }

        bool HomeSensorAtHome()
        {
            byte[] s;
            if (!ReadStatusChecked(2, out s)) return false;
            return s[1] == 0;
        }

        // Reference cs3200f r_reset: send 0x70 and wait for state 0. Never moves the carriage.
        bool ResetScanWait()
        {
            if (h == new IntPtr(-1)) return false;
            if (!CmdOut(0x0070, new byte[] { 0x00 })) return false;
            for (int i = 0; i < 10; i++)
            {
                byte[] s;
                if (!ReadStatusChecked(2, out s)) return false;
                if (s[0] == 0) return true;
                Thread.Sleep(50);
            }
            byte[] s2;
            if (!ReadStatusChecked(2, out s2)) return false;
            return s2[0] == 0;
        }

        // Reference cs3200f r_home: check home sensor, upload move ramp, set motor level 3,
        // send sensor-guided 0x71, poll line register/home sensor until 0. Never sends retries.
        bool RunSensorHomeCore(Action<byte[]> statusCallback, out string detail)
        {
            detail = "";
            byte[] st;
            if (!ReadStatusChecked(4, out st)) { detail = "status read failed"; return false; }
            if (st[1] == 0) { detail = "already at home sensor"; return true; }
            if (st[0] != 0x00 && st[0] != 0x1F) { detail = "scanner busy before home (0x" + st[0].ToString("X2") + ")"; return false; }
            if (!SetMoveCurveAndMotor()) { detail = "home ramp/motor setup failed"; return false; }
            byte[] cmd = new byte[] { 0x00, 0x00, 0x02, 0x00 };
            if (!CmdOut(0x0071, cmd)) { detail = "home command failed"; return false; }
            int lastPos = -1;
            for (int i = 0; i < 1200; i++)
            {
                Thread.Sleep(50);
                byte[] s;
                if (!ReadStatusChecked(4, out s)) { detail = "status read failed while homing at line " + lastPos; return false; }
                int pos = (s[2] << 8) | s[3];
                lastPos = pos;
                if (statusCallback != null) statusCallback(s);
                if (pos == 0 && s[1] == 0 && (s[0] == 0x00 || s[0] == 0x1F))
                {
                    detail = "home confirmed by sensor";
                    return true;
                }
            }
            detail = "home not confirmed; last line " + lastPos;
            return false;
        }

        // ---------------- UI event and movement handlers ----------------

        void UpdateStatus()
        {
            if (h == new IntPtr(-1))
            {
                EnsureOpen();
                if (h == new IntPtr(-1)) return;
            }
            byte[] s;
            if (!ReadStatusChecked(6, out s))
            {
                CloseDevice();
                bootFailed = false;
                lblConn.Text = "Device: reconnecting...";
                lblConn.ForeColor = Color.DarkSlateGray;
                lblConn.Refresh();
                Application.DoEvents();
                EnsureOpen();
                if (h == new IntPtr(-1)) return;
                if (!ReadStatusChecked(6, out s))
                {
                    lblConn.Text = "Device: not responding";
                    lblConn.ForeColor = Color.Firebrick;
                    deviceReady = false;
                    SetEnabledState();
                    return;
                }
            }
            int pos = (s[2] << 8) | s[3];
            lastKnownPos = pos;
            lastHomeSensorAtHome = (s[1] == 0);
            bool idle = (s[0] == 0x00 || s[0] == 0x1F);
            if (idle && lastHomeSensorAtHome && pos == 0) positionTrusted = true;
            lblPos.Text = FormatPositionText(pos);
            if (!moving)
            {
                string stateName;
                if (idle)
                {
                    if (pos >= bottomLimit) stateName = "Idle at bottom limit";
                    else if (pos <= SoftMinLines) stateName = "Idle at home";
                    else stateName = "Idle away from home";
                }
                else stateName = "Busy (state 0x" + s[0].ToString("X2") + ")";
                stateName += lastHomeSensorAtHome ? " (sensor: at home)" : " (sensor: away)";
                if (idle && !positionTrusted && !(lastHomeSensorAtHome && pos == 0))
                    stateName += " - position unverified, use Sensor Home";
                if (warmingUp) stateName = "Lamp warm-up in progress...";
                lblState.Text = "State: " + stateName;
            }
            SetEnabledState();
        }

        void SetEnabledState()
        {
            bool ok = deviceReady && h != new IntPtr(-1) && !moving && !warmingUp && !scanGearActive;
            btnUp.Enabled = ok && positionTrusted && lastKnownPos > SoftMinLines;
            btnDown.Enabled = ok && positionTrusted && lastKnownPos < bottomLimit;
            btnHome.Enabled = ok && !lastHomeSensorAtHome;
            btnGo.Enabled = ok && positionTrusted;
            btnJogUp.Enabled = ok && positionTrusted && lastKnownPos > 0;
            btnJogDown.Enabled = ok && positionTrusted && lastKnownPos < bottomLimit;
            btnSetLimit.Enabled = ok && positionTrusted && lastKnownPos > SoftMinLines;
            nudStep.Enabled = ok && positionTrusted;
            nudGo.Enabled = ok && positionTrusted;
            btnRefresh.Enabled = !moving && !scanning && !warmingUp && !scanGearActive;
            bool atHome = ok && positionTrusted && lastHomeSensorAtHome && lastKnownPos == 0;
            bool canScan = atHome && ScanFeaturesEnabled && lampWarmed;
            cboPreviewMode.Enabled = canScan;
            cboCaptureMode.Enabled = canScan;
            cboDpi.Enabled = canScan;
            btnPreview.Enabled = canScan;
            btnCapture.Enabled = canScan;
            btnStop.Enabled = scanning && moving;
            btnOpenScans.Enabled = !scanGearActive && (!scanning || moving);
            if (btnWarmup != null) btnWarmup.Enabled = deviceReady && h != new IntPtr(-1) && !moving && !scanning && !warmingUp && !scanGearActive;
            if (nudWarmupSeconds != null) nudWarmupSeconds.Enabled = !moving && !scanning && !warmingUp && !scanGearActive;
            if (btnScanGear != null) btnScanGear.Enabled = deviceReady && h != new IntPtr(-1) && !moving && !scanning && !warmingUp && !scanGearActive && lampWarmed;
        }

        void ScanGearClosed()
        {
            if (!scanGearActive) return;
            scanGearActive = false;
            int exitCode = 0;
            try
            {
                if (scanGearProcess != null)
                {
                    if (!scanGearProcess.HasExited) scanGearProcess.WaitForExit(1000);
                    exitCode = scanGearProcess.ExitCode;
                    scanGearProcess.Dispose();
                    scanGearProcess = null;
                }
            }
            catch { }
            Text = "CanoScan 3200F Control Panel";
            WindowState = FormWindowState.Normal;
            string lastSaved = null;
            int savedCount = 0;
            try
            {
                if (!string.IsNullOrEmpty(scanGearResultFile) && File.Exists(scanGearResultFile))
                {
                    foreach (string line in File.ReadAllLines(scanGearResultFile))
                    {
                        string s = line.Trim();
                        if (s.Length > 0 && File.Exists(s))
                        {
                            lastSaved = s;
                            savedCount++;
                        }
                    }
                }
            }
            catch { }
            if (lastSaved != null)
            {
                lblSaved.Text = "ScanGear saved " + savedCount + " image(s): " + lastSaved;
                try
                {
                    if (previewBitmap != null) { previewBitmap.Dispose(); previewBitmap = null; }
                    previewBitmap = new Bitmap(lastSaved);
                    ResetPreviewZoom();
                    lblPreviewInfo.Text = "ScanGear image: " + Path.GetFileName(lastSaved);
                }
                catch { }
            }
            else
            {
                lblSaved.Text = exitCode == 0 ? "ScanGear closed. No image saved." : "ScanGear launcher exited with code " + exitCode + ". See %TEMP%\\canoscan-scangear.log";
            }
            lampWarmed = true;
            statusTimer.Start();
            EnsureOpen();
            SetEnabledState();
            UpdateStatus();
            if (savedCount > 0) lblProgress.Text = "ScanGear saved " + savedCount + " image(s) to Pictures\\Scans.";
            else if (exitCode != 0) lblProgress.Text = "ScanGear failed (exit " + exitCode + "). See %TEMP%\\canoscan-scangear.log";
            else lblProgress.Text = "ScanGear closed. No image saved.";
        }

        void OpenScanGearClicked()
        {
            if (scanGearActive || moving || scanning || warmingUp) return;
            if (!deviceReady || h == new IntPtr(-1))
            {
                lblState.Text = "State: scanner not connected";
                return;
            }
            string launcher = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ScanGearLauncher.exe");
            if (!File.Exists(launcher))
            {
                MessageBox.Show(this, "ScanGearLauncher.exe was not found next to the control panel:\n\n" + launcher, "Open ScanGear", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            if (settingsTimer != null)
            {
                settingsTimer.Stop();
                SaveSettingsNow();
            }
            activePreview = null;
            CloseDevice();
            scanGearActive = true;
            statusTimer.Stop();
            scanGearResultFile = Path.Combine(Path.GetTempPath(), "canoscan-scangear-result.txt");
            try { if (File.Exists(scanGearResultFile)) File.Delete(scanGearResultFile); } catch { }
            Text = "CanoScan 3200F Control Panel - ScanGear active";
            SetEnabledState();
            lblSaved.Text = "Opening ScanGear...";
            lblProgress.Text = "ScanGear active; choose a save folder when a scan completes.";
            lblState.Text = "State: ScanGear running (panel USB released)";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = launcher;
                psi.WorkingDirectory = Path.GetDirectoryName(launcher);
                psi.UseShellExecute = false;
                Process p = new Process();
                p.StartInfo = psi;
                p.EnableRaisingEvents = true;
                p.Exited += delegate
                {
                    try { BeginInvoke((Action)delegate { ScanGearClosed(); }); } catch { }
                };
                scanGearProcess = p;
                p.Start();
                WindowState = FormWindowState.Minimized;
            }
            catch (Exception ex)
            {
                scanGearActive = false;
                Text = "CanoScan 3200F Control Panel";
                statusTimer.Start();
                lampWarmed = true;
                EnsureOpen();
                SetEnabledState();
                MessageBox.Show(this, "Could not start ScanGear: " + ex.Message, "Open ScanGear", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        void AdvancedSettingsChanged(ScanSettings s)
        {
            int warmup = scanSettings != null ? scanSettings.WarmupSeconds : 180;
            scanSettings = s.Clone();
            scanSettings.WarmupSeconds = warmup;
            activeSettings = s.Clone();
            if (settingsTimer != null)
            {
                settingsTimer.Stop();
                settingsTimer.Start();
            }
            try { picPreview.Invalidate(); } catch { }
        }

        double GetPreviewFitScale()
        {
            if (previewBitmap == null) return 1.0;
            int cw = Math.Max(1, picPreview.ClientSize.Width);
            int ch = Math.Max(1, picPreview.ClientSize.Height);
            return Math.Min((double)cw / previewBitmap.Width, (double)ch / previewBitmap.Height);
        }

        void GetPreviewLayout(out double scale, out int dw, out int dh, out int ox, out int oy)
        {
            scale = 1.0;
            dw = dh = ox = oy = 0;
            if (previewBitmap == null) return;
            int cw = Math.Max(1, picPreview.ClientSize.Width);
            int ch = Math.Max(1, picPreview.ClientSize.Height);
            int iw = previewBitmap.Width;
            int ih = previewBitmap.Height;
            double fit = Math.Min((double)cw / iw, (double)ch / ih);
            double z = previewZoom;
            if (z < 1.0) z = 1.0;
            if (z > MaxPreviewZoom) z = MaxPreviewZoom;
            scale = fit * z;
            dw = Math.Max(1, (int)Math.Round(iw * scale));
            dh = Math.Max(1, (int)Math.Round(ih * scale));
            if (z <= 1.0001 || (dw <= cw && dh <= ch))
            {
                ox = (cw - dw) / 2;
                oy = (ch - dh) / 2;
                previewPanX = ox;
                previewPanY = oy;
                return;
            }
            double px = previewPanX;
            double py = previewPanY;
            if (dw <= cw)
            {
                ox = (cw - dw) / 2;
            }
            else
            {
                if (px > 0) px = 0;
                if (px < cw - dw) px = cw - dw;
                ox = (int)Math.Round(px);
            }
            if (dh <= ch)
            {
                oy = (ch - dh) / 2;
            }
            else
            {
                if (py > 0) py = 0;
                if (py < ch - dh) py = ch - dh;
                oy = (int)Math.Round(py);
            }
            previewPanX = ox;
            previewPanY = oy;
        }

        Rectangle GetPreviewImageRect()
        {
            if (previewBitmap == null) return Rectangle.Empty;
            double scale;
            int dw, dh, ox, oy;
            GetPreviewLayout(out scale, out dw, out dh, out ox, out oy);
            if (dw <= 0 || dh <= 0) return Rectangle.Empty;
            return new Rectangle(ox, oy, dw, dh);
        }

        void UpdateZoomUi()
        {
            if (lblPreviewZoom == null) return;
            bool has = previewBitmap != null;
            double z = Math.Max(1.0, Math.Min(MaxPreviewZoom, previewZoom));
            double pct = has ? GetPreviewFitScale() * z * 100.0 : 0.0;
            lblPreviewZoom.Text = has ? ((int)Math.Round(pct)) + "%" : "--";
            if (btnZoomOut != null) btnZoomOut.Enabled = has && z > 1.0001;
            if (btnZoomIn != null) btnZoomIn.Enabled = has && z < MaxPreviewZoom - 0.001;
            if (btnZoomFit != null) btnZoomFit.Enabled = has && z > 1.0001;
            if (btnZoomActual != null) btnZoomActual.Enabled = has;
        }

        void UpdatePreviewCursor()
        {
            if (picPreview == null) return;
            Cursor target = Cursors.Default;
            if (previewPanning) target = Cursors.SizeAll;
            else if (settingsPanel != null && settingsPanel.IsStripPicking) target = Cursors.Cross;
            if (picPreview.Cursor != target) picPreview.Cursor = target;
        }

        void ResetPreviewZoom()
        {
            previewZoom = 1.0;
            previewPanX = 0;
            previewPanY = 0;
            previewPanning = false;
            UpdateZoomUi();
            UpdatePreviewCursor();
            try { if (picPreview != null) picPreview.Invalidate(); } catch { }
        }

        void ZoomPreviewTo(double newZoom, int anchorX, int anchorY)
        {
            if (previewBitmap == null || picPreview == null) return;
            if (newZoom < 1.0) newZoom = 1.0;
            if (newZoom > MaxPreviewZoom) newZoom = MaxPreviewZoom;
            if (newZoom <= 1.0001)
            {
                ResetPreviewZoom();
                return;
            }
            double oldScale;
            int dw, dh, ox, oy;
            GetPreviewLayout(out oldScale, out dw, out dh, out ox, out oy);
            if (oldScale <= 0) return;
            double imgU = (anchorX - ox) / oldScale;
            double imgV = (anchorY - oy) / oldScale;
            previewZoom = newZoom;
            double newScale = GetPreviewFitScale() * previewZoom;
            previewPanX = anchorX - imgU * newScale;
            previewPanY = anchorY - imgV * newScale;
            GetPreviewLayout(out oldScale, out dw, out dh, out ox, out oy);
            UpdateZoomUi();
            UpdatePreviewCursor();
            picPreview.Invalidate();
        }

        void ZoomPreviewBy(double factor, int anchorX, int anchorY)
        {
            if (previewBitmap == null) return;
            double z = Math.Max(1.0, Math.Min(MaxPreviewZoom, previewZoom));
            ZoomPreviewTo(z * factor, anchorX, anchorY);
        }

        void ZoomPreviewToActual()
        {
            if (previewBitmap == null || picPreview == null) return;
            double fit = GetPreviewFitScale();
            if (fit <= 0) return;
            double z = 1.0 / fit;
            ZoomPreviewTo(z, picPreview.ClientSize.Width / 2, picPreview.ClientSize.Height / 2);
        }

        void PicPreview_MouseWheel(object sender, MouseEventArgs e)
        {
            if (previewBitmap == null) return;
            Point pt = picPreview.PointToClient(Cursor.Position);
            double factor = Math.Pow(1.2, e.Delta / 120.0);
            ZoomPreviewBy(factor, pt.X, pt.Y);
        }

        bool TryMapPreviewToReferenceX(int mouseX, out int refX)
        {
            refX = 0;
            Rectangle r = GetPreviewImageRect();
            if (r.Width <= 0 || mouseX < r.Left || mouseX >= r.Right) return false;
            double frac = (mouseX - r.Left) / (double)r.Width;
            refX = (int)Math.Round(frac * 2480.0);
            if (refX < 1) refX = 1;
            if (refX > 2478) refX = 2478;
            return true;
        }

        void DrawStripOverlay(Graphics g, Rectangle imgRect, int xRef, int widthRef, Color fillColor, Color lineColor)
        {
            float x = imgRect.Left + (float)(xRef / 2480.0 * imgRect.Width);
            float w = Math.Max(2f, (float)(widthRef / 2480.0 * imgRect.Width));
            if (x < imgRect.Left) { w -= imgRect.Left - x; x = imgRect.Left; }
            if (x + w > imgRect.Right) w = imgRect.Right - x;
            if (w <= 0) return;
            using (SolidBrush brush = new SolidBrush(fillColor))
            using (Pen pen = new Pen(lineColor, 2f))
            {
                g.FillRectangle(brush, x, imgRect.Top, w, imgRect.Height);
                g.DrawRectangle(pen, x, imgRect.Top, w, imgRect.Height);
            }
        }

        void PicPreview_Paint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            if (previewBitmap != null)
            {
                double scale;
                int dw, dh, ox, oy;
                GetPreviewLayout(out scale, out dw, out dh, out ox, out oy);
                if (dw > 0 && dh > 0)
                {
                    if (scale >= 1.0)
                    {
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                    }
                    else
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    }
                    g.DrawImage(previewBitmap, new Rectangle(ox, oy, dw, dh));
                }
            }
            if (previewBitmap == null || settingsPanel == null) return;
            bool manualOverlay = scanSettings.StripRepairEnabled && scanSettings.StripMode == 1;
            if (!manualOverlay && !stripDragActive) return;
            Rectangle r = GetPreviewImageRect();
            if (r.Width <= 0 || r.Height <= 0) return;
            if (manualOverlay)
            {
                int[] flat = settingsPanel.GetBandsFlat();
                for (int i = 0; i + 1 < flat.Length; i += 2)
                {
                    DrawStripOverlay(g, r, flat[i], flat[i + 1], Color.FromArgb(55, 255, 30, 30), Color.FromArgb(230, 255, 40, 40));
                }
            }
            if (stripDragActive)
            {
                int xRef, wRef;
                if (stripDragMoved)
                {
                    int lo = Math.Min(stripDragStartRef, stripDragCurrentRef);
                    int hi = Math.Max(stripDragStartRef, stripDragCurrentRef);
                    xRef = lo;
                    wRef = Math.Max(1, hi - lo + 1);
                }
                else
                {
                    wRef = Math.Max(1, settingsPanel.NewStripWidthReference);
                    xRef = stripDragStartRef - wRef / 2;
                }
                DrawStripOverlay(g, r, xRef, wRef, Color.FromArgb(75, 255, 210, 0), Color.FromArgb(255, 255, 220, 0));
            }
        }

        void PicPreview_MouseDown(object sender, MouseEventArgs e)
        {
            if (previewBitmap == null) return;
            try { picPreview.Focus(); } catch { }
            if (previewZoom > 1.0001)
            {
                bool ctrl = (Control.ModifierKeys & Keys.Control) == Keys.Control;
                bool leftPans = e.Button == MouseButtons.Left && (ctrl || settingsPanel == null || !settingsPanel.IsStripPicking);
                if (e.Button == MouseButtons.Middle || leftPans)
                {
                    double scale;
                    int dw, dh, ox, oy;
                    GetPreviewLayout(out scale, out dw, out dh, out ox, out oy);
                    previewPanning = true;
                    previewPanStartMouse = e.Location;
                    previewPanStartX = previewPanX;
                    previewPanStartY = previewPanY;
                    try { picPreview.Capture = true; } catch { }
                    UpdatePreviewCursor();
                    return;
                }
            }
            if (e.Button != MouseButtons.Left || settingsPanel == null || !settingsPanel.IsStripPicking) return;
            int refX;
            if (!TryMapPreviewToReferenceX(e.X, out refX)) return;
            stripDragActive = true;
            stripDragStartRef = refX;
            stripDragCurrentRef = refX;
            stripDragMoved = false;
            try { picPreview.Capture = true; } catch { }
            picPreview.Invalidate();
        }

        void PicPreview_MouseMove(object sender, MouseEventArgs e)
        {
            if (previewPanning)
            {
                int dx = e.X - previewPanStartMouse.X;
                int dy = e.Y - previewPanStartMouse.Y;
                previewPanX = previewPanStartX + dx;
                previewPanY = previewPanStartY + dy;
                double scale;
                int dw, dh, ox, oy;
                GetPreviewLayout(out scale, out dw, out dh, out ox, out oy);
                picPreview.Invalidate();
                return;
            }
            UpdatePreviewCursor();
            if (!stripDragActive) return;
            int refX;
            if (!TryMapPreviewToReferenceX(e.X, out refX)) return;
            stripDragCurrentRef = refX;
            if (Math.Abs(stripDragCurrentRef - stripDragStartRef) >= 2) stripDragMoved = true;
            picPreview.Invalidate();
        }

        void PicPreview_MouseUp(object sender, MouseEventArgs e)
        {
            if (previewPanning)
            {
                previewPanning = false;
                try { picPreview.Capture = false; } catch { }
                UpdatePreviewCursor();
                return;
            }
            if (!stripDragActive) return;
            int refX;
            if (TryMapPreviewToReferenceX(e.X, out refX)) stripDragCurrentRef = refX;
            stripDragActive = false;
            try { picPreview.Capture = false; } catch { }
            if (settingsPanel != null)
            {
                int xRef, wRef;
                if (stripDragMoved)
                {
                    int lo = Math.Min(stripDragStartRef, stripDragCurrentRef);
                    int hi = Math.Max(stripDragStartRef, stripDragCurrentRef);
                    xRef = lo;
                    wRef = Math.Max(1, hi - lo + 1);
                }
                else
                {
                    wRef = Math.Max(1, settingsPanel.NewStripWidthReference);
                    xRef = stripDragStartRef - wRef / 2;
                }
                settingsPanel.AddStripFromPreview(xRef, wRef);
            }
            picPreview.Invalidate();
        }

        void SaveSettingsNow()
        {
            try
            {
                SettingsStore.Save(scanSettings);
                if (!scanning) lblProgress.Text = "Advanced settings saved.";
            }
            catch (Exception ex)
            {
                lblProgress.Text = "Settings applied live; save failed: " + ex.Message;
            }
        }

        void RequestPreviewRebuild()
        {
            if (activePreview == null) return;
            lock (previewRebuildLock)
            {
                if (previewRebuildBusy) { previewRebuildAgain = true; return; }
                previewRebuildBusy = true;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    while (true)
                    {
                        LivePreviewState st = activePreview;
                        ScanSettings set = activeSettings;
                        if (st != null && set != null) RebuildPreview(st, set);
                        lock (previewRebuildLock)
                        {
                            if (!previewRebuildAgain) { previewRebuildBusy = false; break; }
                            previewRebuildAgain = false;
                        }
                    }
                }
                catch
                {
                    lock (previewRebuildLock) { previewRebuildBusy = false; previewRebuildAgain = false; }
                }
            });
        }

        void RebuildPreview(LivePreviewState state, ScanSettings s)
        {
            byte[][] rows;
            lock (state.Sync)
            {
                if (state.RawLines.Count == 0) return;
                rows = state.RawLines.ToArray();
            }
            int w = state.Width;
            int stride = state.RowStride;
            int code = state.Code;
            int dpi = state.Dpi;
            bool est = state.EstimateRed;
            byte[] bgr = new byte[rows.Length * stride];
            Queue<byte[]> q = new Queue<byte[]>();
            int workLen = code == 3 ? w * 3 : w;
            byte[] work = new byte[workLen];
            for (int i = 0; i < rows.Length; i++)
            {
                Buffer.BlockCopy(rows[i], 0, work, 0, workLen);
                ImagePipeline.ProcessPanelLine(work, bgr, i * stride, w, code, est, dpi, s, q);
            }
            int count = rows.Length;
            int pct = Math.Max(0, Math.Min(100, count * 100 / state.Height));
            string info = "Live preview adjusted: " + count + " / " + state.Height + " lines";
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (!object.ReferenceEquals(activePreview, state) || previewBitmap == null) return;
                    ApplyPreviewRows(0, count, bgr, stride, w, pct, info);
                });
            }
            catch { }
        }

        void OnTick()
        {
            if (moving || scanning || warmingUp || scanGearActive) return;
            if (h == new IntPtr(-1))
            {
                EnsureOpen();
                if (h == new IntPtr(-1)) return;
            }
            UpdateStatus();
        }

        void StepMove(int direction)
        {
            if (moving) return;
            if (!positionTrusted) { lblState.Text = "State: position unverified; use Sensor Home first"; return; }
            int cur = GetLinePos();
            if (cur < 0) return;
            int step = (int)Math.Round((double)nudStep.Value * LinesPerInch);
            int target = cur + direction * step;
            if (target < SoftMinLines) target = SoftMinLines;
            if (target > bottomLimit) target = bottomLimit;
            if (target == cur)
            {
                lblState.Text = direction > 0 ? "State: at bottom limit" : "State: at home";
                return;
            }
            MoveTo(target, direction < 0 ? "Moving up" : "Moving down");
        }

        void GoToClicked()
        {
            if (moving) return;
            if (!positionTrusted) { lblState.Text = "State: position unverified; use Sensor Home first"; return; }
            int target = (int)Math.Round((double)nudGo.Value * LinesPerInch);
            if (target < SoftMinLines) target = SoftMinLines;
            if (target > bottomLimit) target = bottomLimit;
            MoveTo(target, "Moving to position");
        }

        void ReferenceHomeClicked()
        {
            if (moving || scanning || h == new IntPtr(-1)) return;
            byte[] pre;
            if (!ReadStatusChecked(4, out pre)) { lblState.Text = "State: status read failed; no move sent"; return; }
            if (pre[1] == 0)
            {
                lastHomeSensorAtHome = true;
                positionTrusted = true;
                UpdateStatus();
                lblState.Text = "State: already at home (home sensor)";
                return;
            }
            if (pre[0] != 0x00 && pre[0] != 0x1F) { lblState.Text = "State: scanner busy; wait before homing"; return; }

            positionTrusted = false;
            moving = true;
            SetEnabledState();
            lblState.Text = "State: sensor-guided homing...";
            Application.DoEvents();

            string detail;
            bool confirmed = RunSensorHomeCore(delegate(byte[] s)
            {
                Application.DoEvents();
                int pos = (s[2] << 8) | s[3];
                lblPos.Text = "Position: " + pos + " lines  (" + (pos / LinesPerInch).ToString("0.000", CultureInfo.InvariantCulture) + " in)";
            }, out detail);
            moving = false;
            if (confirmed) positionTrusted = true;
            UpdateStatus();
            if (confirmed) lblState.Text = "State: Idle at home (sensor confirmed)";
            else lblState.Text = "State: " + detail;
        }

        static int LoadBottomLimit()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bottom-limit.txt");
                if (File.Exists(path))
                {
                    int v;
                    if (int.TryParse(File.ReadAllText(path).Trim(), out v))
                    {
                        if (v < 100) v = 100;
                        if (v > HardMaxLines) v = HardMaxLines;
                        return v;
                    }
                }
            }
            catch { }
            return 28200;
        }

        void SaveBottomLimit()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "bottom-limit.txt");
                File.WriteAllText(path, bottomLimit.ToString(CultureInfo.InvariantCulture));
            }
            catch { }
        }

        void UpdateBottomLimitLabel()
        {
            lblBottomLimit.Text = "Bottom limit: " + bottomLimit + " lines  (" + (bottomLimit / LinesPerInch).ToString("0.000", CultureInfo.InvariantCulture) + " in / " + (bottomLimit / LinesPerInch * 25.4).ToString("0.0", CultureInfo.InvariantCulture) + " mm)";
        }

        void JogClicked(int direction)
        {
            if (moving) return;
            if (!positionTrusted) { lblState.Text = "State: position unverified; use Sensor Home first"; return; }
            int cur = GetLinePos();
            if (cur < 0) return;
            int step = (int)Math.Round(0.01 * LinesPerInch);
            int target = cur + direction * step;
            if (target < 0) target = 0;
            if (target > bottomLimit) target = bottomLimit;
            if (target == cur)
            {
                lblState.Text = direction > 0 ? "State: at bottom limit" : "State: at home";
                return;
            }
            MoveTo(target, direction < 0 ? "Jogging up" : "Jogging down");
        }

        void SetBottomLimitClicked()
        {
            if (moving) return;
            if (!positionTrusted) { lblState.Text = "State: position unverified; use Sensor Home first"; return; }
            int cur = GetLinePos();
            if (cur < 0) return;
            if (cur <= SoftMinLines)
            {
                lblState.Text = "State: move away from home before setting bottom limit";
                return;
            }
            bottomLimit = cur;
            SaveBottomLimit();
            UpdateBottomLimitLabel();
            SetEnabledState();
            lblState.Text = "State: bottom limit set to " + cur + " lines";
        }

        void MoveTo(int target, string actionLabel)
        {
            if (moving || scanning || h == new IntPtr(-1)) return;
            if (!positionTrusted) { lblState.Text = "State: position unverified; use Sensor Home first"; return; }
            if (target < SoftMinLines || target > bottomLimit)
            {
                lblState.Text = "State: target outside safe range; no move sent";
                return;
            }
            byte[] st;
            if (!ReadStatusChecked(4, out st)) { lblState.Text = "State: status read failed; no move sent"; return; }
            if (st[0] != 0x00 && st[0] != 0x1F) { lblState.Text = "State: scanner busy (0x" + st[0].ToString("X2") + "); no move sent"; return; }
            int cur = (st[2] << 8) | st[3];
            lastKnownPos = cur;
            lastHomeSensorAtHome = (st[1] == 0);
            if (target == cur)
            {
                lblState.Text = "State: already at " + target + " lines";
                return;
            }
            bool back = target < cur;
            int dist = Math.Abs(target - cur);
            if (dist > 0xFFFF) { lblState.Text = "State: move distance too large; no move sent"; return; }
            byte[] cmd = new byte[5];
            cmd[0] = 0;
            cmd[1] = (byte)((dist >> 8) & 0xFF);
            cmd[2] = (byte)(dist & 0xFF);
            cmd[3] = 2;
            cmd[4] = 0;

            if (!SetMoveCurveAndMotor())
            {
                lblState.Text = "State: move setup failed; no move sent";
                return;
            }

            moving = true;
            SetEnabledState();
            lblState.Text = "State: " + actionLabel + "...";
            Application.DoEvents();

            bool sent = CmdOut(back ? 0x0024u : 0x0023u, cmd);
            if (!sent)
            {
                moving = false;
                lblState.Text = "State: move command failed";
                UpdateStatus();
                return;
            }

            int lastPos = cur;
            bool reached = false;
            for (int i = 0; i < 200; i++)
            {
                Thread.Sleep(50);
                Application.DoEvents();
                byte[] s;
                if (!ReadStatusChecked(4, out s)) break;
                int pos = (s[2] << 8) | s[3];
                lastKnownPos = pos;
                lastHomeSensorAtHome = (s[1] == 0);
                if (pos != lastPos)
                {
                    lastPos = pos;
                    lblPos.Text = "Position: " + pos + " lines  (" + (pos / LinesPerInch).ToString("0.000", CultureInfo.InvariantCulture) + " in)";
                }
                if (pos == target)
                {
                    reached = true;
                    break;
                }
            }
            moving = false;
            if (!reached) lblState.Text = "State: move stopped before exact target (pos " + lastPos + ", target " + target + ")";
            else lblState.Text = "State: " + actionLabel + " complete";
            UpdateStatus();
            if (reached) lblState.Text = "State: Idle at " + lastPos + " lines";
        }

        // ---------------- Scanning ----------------

        int SelectedColorCode(ComboBox cbo)
        {
            if (cbo.SelectedIndex == 0) return 2; // blue channel grayscale
            if (cbo.SelectedIndex == 1) return 1; // green channel grayscale
            if (cbo.SelectedIndex == 2) return 0; // red channel grayscale
            return 3; // color RGB or estimated RGB
        }

        bool SelectedEstimateRed(ComboBox cbo)
        {
            return cbo.SelectedIndex == 4;
        }

        void StartPreviewClicked()
        {
            if (!ScanFeaturesEnabled) { lblState.Text = "State: preview disabled"; return; }
            if (scanGearActive) { lblState.Text = "State: ScanGear is running"; return; }
            if (warmingUp) { lblState.Text = "State: lamp warm-up in progress..."; return; }
            if (!lampWarmed) { lblState.Text = "State: warm up lamp before preview"; return; }
            if (moving || scanning || !deviceReady) return;
            if (!positionTrusted || !lastHomeSensorAtHome || lastKnownPos != 0)
            {
                lblState.Text = "State: move carriage to home (line 0) before preview";
                return;
            }
            int code = SelectedColorCode(cboPreviewMode);
            ScanJob job = new ScanJob();
            job.IsPreview = true;
            job.Dpi = 150;
            job.ColorCode = code;
            job.Width = 1240;
            job.Lines = 1754;
            job.ScanLines = job.Lines;
            job.EstimateRed = SelectedEstimateRed(cboPreviewMode);
            job.Settings = scanSettings.Clone();
            job.OutputPath = null;
            LivePreviewState st = new LivePreviewState();
            st.Generation = ++previewGenerationCounter;
            st.Width = job.Width;
            st.Height = job.Lines;
            st.RowStride = ((job.Width * 3 + 3) / 4) * 4;
            st.Code = code;
            st.Dpi = job.Dpi;
            st.EstimateRed = job.EstimateRed;
            job.Preview = st;
            activePreview = st;
            StartScanJob(job);
        }

        void StartCaptureClicked()
        {
            if (!ScanFeaturesEnabled) { lblState.Text = "State: capture disabled"; return; }
            if (scanGearActive) { lblState.Text = "State: ScanGear is running"; return; }
            if (warmingUp) { lblState.Text = "State: lamp warm-up in progress..."; return; }
            if (!lampWarmed) { lblState.Text = "State: warm up lamp before capture"; return; }
            if (moving || scanning || !deviceReady) return;
            if (!positionTrusted || !lastHomeSensorAtHome || lastKnownPos != 0)
            {
                lblState.Text = "State: move carriage to home (line 0) before capture";
                return;
            }
            int code = SelectedColorCode(cboCaptureMode);
            int dpi = int.Parse(cboDpi.SelectedItem.ToString(), CultureInfo.InvariantCulture);
            ScanJob job = new ScanJob();
            job.IsPreview = false;
            job.Dpi = dpi;
            job.ColorCode = code;
            job.Width = dpi == 300 ? 2480 : 1240;
            job.Lines = dpi == 300 ? 3508 : 1754;
            job.ScanLines = job.Lines;
            job.EstimateRed = SelectedEstimateRed(cboCaptureMode);
            job.Settings = scanSettings.Clone();
            activePreview = null;
            string modeName = code == 3 ? (job.EstimateRed ? "estcolor" : "color") : (code == 2 ? "blue" : (code == 1 ? "green" : "red"));
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Scans");
            Directory.CreateDirectory(dir);
            job.OutputPath = Path.Combine(dir, "scan-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + dpi + "dpi-" + modeName + ".bmp");
            StartScanJob(job);
        }

        void StopScanClicked()
        {
            if (!scanning) return;
            cancelScanRequested = true;
            btnStop.Enabled = false;
            lblState.Text = "State: draining remaining scan data safely...";
        }

        class LivePreviewState
        {
            public int Generation;
            public int Width;
            public int Height;
            public int RowStride;
            public int Code;
            public int Dpi;
            public bool EstimateRed;
            public List<byte[]> RawLines = new List<byte[]>();
            public object Sync = new object();
        }

        class ScanJob
        {
            public bool IsPreview;
            public int Dpi;
            public int ColorCode;
            public int Width;
            public int Lines;
            public int ScanLines;
            public bool EstimateRed;
            public ScanSettings Settings;
            public LivePreviewState Preview;
            public string OutputPath;
        }

        void StartScanJob(ScanJob job)
        {
            if (!ScanFeaturesEnabled) { lblState.Text = "State: scan disabled"; return; }
            if (scanGearActive) { lblState.Text = "State: ScanGear is running"; return; }
            if (warmingUp || !lampWarmed) { lblState.Text = "State: lamp warm-up required before scanning"; return; }
            scanning = true;
            moving = true;
            cancelScanRequested = false;
            lastProgressPostMs = 0;
            SetEnabledState();
            progressBar.Value = 0;
            lblProgress.Text = job.IsPreview ? "Starting 150 dpi live preview..." : "Starting full-page capture...";
            lblSaved.Text = job.IsPreview ? "Preview is live and not saved." : "Saving to: " + job.OutputPath;
            lblState.Text = "State: preparing scanner...";

            try
            {
                if (previewBitmap != null) { try { previewBitmap.Dispose(); } catch { } previewBitmap = null; }
                previewBitmap = new Bitmap(job.Width, job.Lines, PixelFormat.Format24bppRgb);
                using (Graphics g = Graphics.FromImage(previewBitmap)) g.Clear(Color.FromArgb(40, 40, 40));
                ResetPreviewZoom();
            }
            catch { }

            Thread t = new Thread(delegate() { ScanWorker(job); });
            t.IsBackground = true;
            t.Name = job.IsPreview ? "PreviewScanWorker" : "CaptureScanWorker";
            t.Start();
        }

        void ScanWorker(ScanJob job)
        {
            bool success = false;
            bool homeConfirmed = false;
            string homeDetail = "";
            string error = null;
            int linesDone = 0;
            int width = job.Width;
            int lines = job.Lines;
            int code = job.ColorCode;
            int bytesPerLine = code == 3 ? width * 3 : width;
            int rowStride = ((width * 3 + 3) / 4) * 4;
            byte[] bgrImage = new byte[lines * rowStride];
            try
            {
                PostWarmupLog("--- " + (job.IsPreview ? "Live preview" : "Capture") + " started at " + job.Dpi + " dpi: preparing scanner ---");
                PostScanProgress(0, "Preparing scanner...", "Checking home position...");
                byte[] pre;
                if (!ReadStatusChecked(4, out pre)) throw new Exception("Status read failed before scan.");
                if (pre[0] != 0x00 && pre[0] != 0x1F) throw new Exception("Scanner busy before scan (state 0x" + pre[0].ToString("X2") + ").");
                int preLine = (pre[2] << 8) | pre[3];
                if (preLine != 0 || pre[1] != 0) throw new Exception("Scan start requires carriage at home (line 0, home sensor).");
                if (cancelScanRequested) throw new OperationCanceledException();
                PostWarmupLog("Position check passed: carriage is at home (line 0, home sensor active)");

                InitLamp(900);
                PostWarmupLog("Setting sensor offsets and gains (AFE)...");
                SetAfe(0x60, 0x60, 0x60, 0xF0, 0xD2, 0xD7);
                PostWarmupLog("Sensor offsets and gains set; loading gamma identity tables...");
                UploadGammaIdentity();
                PostWarmupLog("Gamma identity tables loaded; loading null shading tables...");
                UploadNullShading();
                PostWarmupLog("Null shading tables loaded; preparing scan timing tables...");
                int exp, speed, ccdRes = 300, motv = 0x20;
                if (job.Dpi == 150) { exp = 208; speed = 0; }
                else if (job.Dpi == 300) { exp = 416; speed = 4; }
                else throw new Exception("Supported scan resolutions are 150 and 300 dpi.");
                SetupScanTables(job.Dpi, exp);
                PostWarmupLog("Scan timing tables and ramps ready for " + job.Dpi + " dpi");

                byte[] cmd = new byte[29];
                cmd[0] = (byte)(exp & 0xFF); cmd[1] = (byte)((exp >> 8) & 0xFF);
                cmd[2] = (byte)(job.Dpi & 0xFF); cmd[3] = (byte)((job.Dpi >> 8) & 0xFF);
                cmd[4] = (byte)code;
                cmd[5] = 0x40;
                cmd[6] = 0x01;
                cmd[7] = 0xE3;
                int btxl = width / 2;
                cmd[8] = (byte)(btxl & 0xFF); cmd[9] = (byte)((btxl >> 8) & 0xFF);
                cmd[10] = 0; cmd[11] = 0;
                cmd[12] = (byte)(306 & 0xFF); cmd[13] = (byte)((306 >> 8) & 0xFF);
                int wid = width * 1200 / job.Dpi;
                cmd[14] = (byte)(wid & 0xFF); cmd[15] = (byte)((wid >> 8) & 0xFF);
                cmd[16] = 0; cmd[17] = 0;
                cmd[18] = (byte)speed;
                cmd[19] = 0; cmd[20] = 0; cmd[21] = 0;
                cmd[22] = (byte)(job.ScanLines & 0xFF); cmd[23] = (byte)((job.ScanLines >> 8) & 0xFF);
                cmd[24] = (byte)(ccdRes & 0xFF); cmd[25] = (byte)((ccdRes >> 8) & 0xFF);
                cmd[26] = (byte)motv;
                cmd[27] = 0; cmd[28] = 0;
                if (!CmdOut(0x0030, cmd)) throw new Exception("Failed to start scan command.");
                PostWarmupLog("Scan command 0x0030 accepted; carriage is moving and scanning");
                PostScanProgress(1, "Scanning...", "Carriage moving; receiving image lines...");
                PostScanPosition(0);

                long expectedRaw = (long)job.ScanLines * bytesPerLine;
                long rawReceived = 0;
                byte[] lineBuf = new byte[bytesPerLine];
                int lineFill = 0;
                Queue<byte[]> bQueue = new Queue<byte[]>();
                ScanSettings jobSettings = job.Settings ?? new ScanSettings();
                ScanSettings lastLineSettings = jobSettings;
                int chunkMax = job.IsPreview ? 32768 : 65536;
                Stopwatch sw = Stopwatch.StartNew();
                lastProgressPostMs = 0;
                long lastPositionPostMs = -1;
                int lastPositionValue = -1;
                bool stoppedByUser = false;

                while (rawReceived < expectedRaw)
                {
                    if (cancelScanRequested && !stoppedByUser)
                    {
                        stoppedByUser = true;
                        PostScanProgress((int)Math.Min(99, rawReceived * 100 / expectedRaw), "Stopping scan...", "Draining remaining scan data safely...");
                    }
                    int want = (int)Math.Min(chunkMax, expectedRaw - rawReceived);
                    int req = (want + 511) & ~511;
                    byte[] data; int err;
                    if (!BulkRead(req, 8000, out data, out err))
                        throw new Exception("Scan data read failed at byte " + rawReceived + " of " + expectedRaw + " (err=" + err + ").");
                    if (data.Length < want)
                        throw new Exception("Short scan data read at byte " + rawReceived + " of " + expectedRaw + " (got=" + data.Length + ", wanted=" + want + ").");
                    int usable = (int)Math.Min(want, data.Length);

                    int offset = 0;
                    int batchStart = linesDone;
                    while (offset < usable)
                    {
                        int take = Math.Min(bytesPerLine - lineFill, usable - offset);
                        Buffer.BlockCopy(data, offset, lineBuf, lineFill, take);
                        lineFill += take;
                        offset += take;
                        if (lineFill == bytesPerLine)
                        {
                            if (linesDone < lines)
                            {
                                int rowBase = linesDone * rowStride;
                                ScanSettings lineSettings = jobSettings;
                                if (job.IsPreview && job.Preview != null)
                                {
                                    byte[] rawCopy = new byte[bytesPerLine];
                                    Buffer.BlockCopy(lineBuf, 0, rawCopy, 0, bytesPerLine);
                                    lock (job.Preview.Sync) { job.Preview.RawLines.Add(rawCopy); }
                                    ScanSettings cur = activeSettings;
                                    if (cur == null) cur = jobSettings;
                                    if (!object.ReferenceEquals(cur, lastLineSettings))
                                    {
                                        bQueue.Clear();
                                        lastLineSettings = cur;
                                    }
                                    lineSettings = cur;
                                }
                                ImagePipeline.ProcessPanelLine(lineBuf, bgrImage, rowBase, width, code, job.EstimateRed, job.Dpi, lineSettings, bQueue);
                                linesDone++;
                            }
                            lineFill = 0;
                        }
                    }
                    rawReceived += usable;

                    // Report carriage position from the scan lines actually received.
                    int scanPos = (int)((long)linesDone * 2400L / job.Dpi);
                    if (scanPos != lastPositionValue && (lastPositionPostMs < 0 || sw.ElapsedMilliseconds - lastPositionPostMs >= 80 || linesDone >= lines))
                    {
                        lastPositionPostMs = sw.ElapsedMilliseconds;
                        lastPositionValue = scanPos;
                        PostScanPosition(scanPos);
                    }

                    if (!stoppedByUser && linesDone > batchStart && job.IsPreview)
                    {
                        byte[] batch = new byte[(linesDone - batchStart) * rowStride];
                        Buffer.BlockCopy(bgrImage, batchStart * rowStride, batch, 0, batch.Length);
                        int pct = (int)(rawReceived * 100 / expectedRaw);
                        string info = "Live preview 150 dpi: " + linesDone + " / " + lines + " lines";
                        PostPreviewRows(batchStart, linesDone - batchStart, batch, rowStride, width, pct, info);
                    }
                    else if (!job.IsPreview && !stoppedByUser)
                    {
                        long nowMs = sw.ElapsedMilliseconds;
                        int pct = (int)(rawReceived * 100 / expectedRaw);
                        if (pct >= 100 || lastProgressPostMs == 0 || nowMs - lastProgressPostMs >= 250)
                        {
                            lastProgressPostMs = nowMs;
                            PostScanProgress(Math.Min(99, pct), "Scanning...", "Capture " + job.Dpi + " dpi: " + linesDone + " / " + lines + " lines");
                        }
                    }
                }
                if (linesDone < lines) throw new Exception("Scan ended early: " + linesDone + " of " + lines + " lines received.");
                PostWarmupLog("Scan data complete: " + linesDone + " lines received; resetting scanner state");
                PostScanPosition((int)((long)lines * 2400L / job.Dpi));
                PostScanProgress(99, "Finishing scan...", "Resetting scanner state (no carriage movement)...");
                bool resetOk = ResetScanWait();
                if (stoppedByUser) throw new OperationCanceledException();
                if (!resetOk) throw new Exception("Scan captured, but reset state wait failed; scan not saved.");

                if (!job.IsPreview)
                {
                    SaveBgrBmp(job.OutputPath, bgrImage, width, lines, rowStride);
                    success = true;
                }
                else success = true;

                PostScanProgress(99, "Returning carriage home...", "Auto-homing carriage with sensor...");
                PostWarmupLog("Scanner reset complete; requesting sensor-guided return to home");
                homeConfirmed = RunSensorHomeCore(delegate(byte[] s)
                {
                    int pos = (s[2] << 8) | s[3];
                    bool atHome = (s[1] == 0);
                    try
                    {
                        BeginInvoke((Action)delegate
                        {
                            if (IsDisposed) return;
                            lblPos.Text = FormatPositionText(pos);
                            lblState.Text = "State: auto-homing carriage... " + (atHome ? "(sensor at home)" : "(sensor away)");
                        });
                    }
                    catch { }
                }, out homeDetail);
                if (homeConfirmed) PostWarmupLog("Carriage auto-home confirmed at line 0");
                else PostWarmupLog("Carriage auto-home not confirmed: " + homeDetail);
            }
            catch (OperationCanceledException)
            {
                error = "Cancelled";
            }
            catch (Exception ex)
            {
                error = ex.Message;
                PostWarmupLog("Scan error: " + ex.Message);
            }
            finally
            {
                try
                {
                    BeginInvoke((Action)delegate { FinishScanJob(job, success, error, linesDone, homeConfirmed, homeDetail); });
                }
                catch { }
            }
        }

        void PostScanPosition(int pos)
        {
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    lastKnownPos = pos;
                    lblPos.Text = FormatPositionText(pos);
                });
            }
            catch { }
        }

        void PostScanProgress(int percent, string stateText, string infoText)
        {
            try
            {
                BeginInvoke((Action)delegate
                {
                    if (IsDisposed) return;
                    progressBar.Value = Math.Max(0, Math.Min(100, percent));
                    lblProgress.Text = infoText;
                    lblState.Text = "State: " + stateText;
                });
            }
            catch { }
        }

        void PostPreviewRows(int startRow, int count, byte[] rows, int rowStride, int width, int percent, string info)
        {
            try
            {
                BeginInvoke((Action)delegate
                {
                    ApplyPreviewRows(startRow, count, rows, rowStride, width, percent, info);
                });
            }
            catch { }
        }

        void ApplyPreviewRows(int startRow, int count, byte[] rows, int rowStride, int width, int percent, string info)
        {
            if (IsDisposed || previewBitmap == null) return;
            try
            {
                if (startRow < 0 || count <= 0 || startRow + count > previewBitmap.Height) return;
                BitmapData bd = previewBitmap.LockBits(new Rectangle(0, startRow, previewBitmap.Width, count), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
                try
                {
                    int copyBytes = Math.Min(width * 3, previewBitmap.Width * 3);
                    for (int r = 0; r < count; r++)
                    {
                        Marshal.Copy(rows, r * rowStride, IntPtr.Add(bd.Scan0, r * bd.Stride), copyBytes);
                    }
                }
                finally { previewBitmap.UnlockBits(bd); }
                picPreview.Invalidate();
            }
            catch { }
            progressBar.Value = Math.Max(0, Math.Min(100, percent));
            lblPreviewInfo.Text = info;
            lblProgress.Text = info;
        }

        void FinishScanJob(ScanJob job, bool success, string error, int linesDone, bool homeConfirmed, string homeDetail)
        {
            scanning = false;
            moving = false;
            cancelScanRequested = false;
            positionTrusted = homeConfirmed;
            if (success && !job.IsPreview)
            {
                try
                {
                    if (previewBitmap != null) { try { previewBitmap.Dispose(); } catch { } previewBitmap = null; }
                    ResetPreviewZoom();
                    if (File.Exists(job.OutputPath))
                    {
                        previewBitmap = new Bitmap(job.OutputPath);
                        ResetPreviewZoom();
                    }
                }
                catch { }
            }
            SetEnabledState();
            if (success)
            {
                progressBar.Value = 100;
                string homeText = homeConfirmed ? " Carriage returned home." : " Auto-home not confirmed (" + homeDetail + "); use Sensor Home.";
                if (job.IsPreview)
                {
                    lblProgress.Text = "Live preview finished." + homeText;
                    lblPreviewInfo.Text = "Preview complete: 150 dpi, " + job.Width + " x " + job.Lines;
                    lblSaved.Text = "Preview is live and not saved.";
                }
                else
                {
                    lblProgress.Text = "Capture finished." + homeText;
                    lblSaved.Text = "Saved: " + job.OutputPath;
                    lblPreviewInfo.Text = "Capture complete: " + job.Dpi + " dpi, " + job.Width + " x " + job.Lines;
                }
                UpdateStatus();
            }
            else
            {
                lblProgress.Text = (error == "Cancelled") ? "Scan cancelled." : ("Error: " + error);
                lblPreviewInfo.Text = lblProgress.Text;
                UpdateStatus();
                if (error != null && error != "Cancelled")
                {
                    // keep error visible in state until next status refresh
                    lblState.Text = "State: " + lblProgress.Text;
                }
            }
        }

        void SaveBgrBmp(string path, byte[] bgr, int width, int height, int rowStride)
        {
            int fileSize = 54 + rowStride * height;
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (BinaryWriter bw = new BinaryWriter(fs))
            {
                bw.Write((byte)'B'); bw.Write((byte)'M');
                bw.Write(fileSize);
                bw.Write((short)0); bw.Write((short)0);
                bw.Write(54);
                bw.Write(40);
                bw.Write(width);
                bw.Write(height);
                bw.Write((short)1);
                bw.Write((short)24);
                bw.Write(0);
                bw.Write(rowStride * height);
                bw.Write(2835);
                bw.Write(2835);
                bw.Write(0);
                bw.Write(0);
                for (int y = height - 1; y >= 0; y--)
                {
                    bw.Write(bgr, y * rowStride, rowStride);
                }
            }
        }

        void OpenScansFolder()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Scans");
                Directory.CreateDirectory(dir);
                Process.Start("explorer.exe", "\"" + dir + "\"");
            }
            catch { }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }
}
