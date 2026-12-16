// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CanoScanScanGearLauncher
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public unsafe struct TW_VERSION
    {
        public ushort MajorNum;
        public ushort MinorNum;
        public ushort Language;
        public ushort Country;
        public fixed byte Info[34];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public unsafe struct TW_IDENTITY
    {
        public uint Id;
        public TW_VERSION Version;
        public ushort ProtocolMajor;
        public ushort ProtocolMinor;
        public uint SupportedGroups;
        public fixed byte Manufacturer[34];
        public fixed byte ProductFamily[34];
        public fixed byte ProductName[34];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_CAPABILITY
    {
        public ushort Cap;
        public ushort ConType;
        public IntPtr hContainer;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_ONEVALUE
    {
        public ushort ItemType;
        public uint Item;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_USERINTERFACE
    {
        public ushort ShowUI;
        public ushort ModalUI;
        public IntPtr hParent;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_PENDINGXFERS
    {
        public ushort Count;
        public uint EOJ;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_EVENT
    {
        public IntPtr pEvent;
        public ushort TWMessage;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    public static unsafe class Program
    {
        const uint DG_CONTROL = 0x0001;
        const uint DG_IMAGE = 0x0002;
        const ushort DAT_CAPABILITY = 0x0001;
        const ushort DAT_EVENT = 0x0002;
        const ushort DAT_IDENTITY = 0x0003;
        const ushort DAT_PARENT = 0x0004;
        const ushort DAT_PENDINGXFERS = 0x0005;
        const ushort DAT_USERINTERFACE = 0x0009;
        const ushort DAT_IMAGENATIVEXFER = 0x0104;

        const ushort MSG_NULL = 0x0000;
        const ushort MSG_GET = 0x0001;
        const ushort MSG_GETFIRST = 0x0004;
        const ushort MSG_GETNEXT = 0x0005;
        const ushort MSG_SET = 0x0006;
        const ushort MSG_XFERREADY = 0x0101;
        const ushort MSG_CLOSEDSREQ = 0x0102;
        const ushort MSG_OPENDSM = 0x0301;
        const ushort MSG_CLOSEDSM = 0x0302;
        const ushort MSG_OPENDS = 0x0401;
        const ushort MSG_CLOSEDS = 0x0402;
        const ushort MSG_DISABLEDS = 0x0501;
        const ushort MSG_ENABLEDS = 0x0502;
        const ushort MSG_PROCESSEVENT = 0x0601;
        const ushort MSG_ENDXFER = 0x0701;

        const ushort TWRC_SUCCESS = 0;
        const ushort TWRC_FAILURE = 1;
        const ushort TWRC_CANCEL = 3;
        const ushort TWRC_DSEVENT = 4;
        const ushort TWRC_XFERDONE = 6;

        const ushort ICAP_XFERMECH = 0x1114;
        const ushort TWTY_UINT16 = 0x0004;
        const ushort TWON_ONEVALUE = 0x0005;

        [DllImport("twain_32.dll", EntryPoint = "DSM_Entry", CallingConvention = CallingConvention.StdCall)]
        static extern ushort DSM_Entry(IntPtr pOrigin, IntPtr pDest, uint dg, ushort dat, ushort msg, IntPtr pData);

        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr hMem);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr hMem);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr hMem);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr hMem);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint min, uint max, uint remove);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG lpMsg);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG lpMsg);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool SetDllDirectoryW(string path);
        [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr reserved, uint flags);
        [DllImport("ole32.dll")] static extern void CoUninitialize();
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();

        class OwnerWindow : IWin32Window
        {
            public IntPtr Handle { get; private set; }
            public OwnerWindow(IntPtr h) { Handle = h; }
        }

        static string ReadSavedFolder()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\CanoScan3200F", false))
                {
                    if (k != null)
                    {
                        string v = k.GetValue("ScanGearSaveFolder", null) as string;
                        if (!string.IsNullOrEmpty(v) && Directory.Exists(v)) return v;
                    }
                }
            }
            catch { }
            string def = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Scans");
            try { Directory.CreateDirectory(def); } catch { }
            return def;
        }

        static void SaveFolder(string folder)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\CanoScan3200F"))
                {
                    if (k != null) k.SetValue("ScanGearSaveFolder", folder, RegistryValueKind.String);
                }
            }
            catch { }
        }

        static string ChooseSaveFolder()
        {
            string initial = ReadSavedFolder();
            try
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Choose folder where the ScanGear scan will be saved";
                    dlg.ShowNewFolderButton = true;
                    dlg.SelectedPath = initial;
                    IntPtr fg = GetForegroundWindow();
                    DialogResult r = (fg != IntPtr.Zero) ? dlg.ShowDialog(new OwnerWindow(fg)) : dlg.ShowDialog();
                    if (r == DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                    {
                        SaveFolder(dlg.SelectedPath);
                        Log("Save folder selected: " + dlg.SelectedPath);
                        return dlg.SelectedPath;
                    }
                    Log("Folder picker cancelled; using " + initial);
                }
            }
            catch (Exception ex) { Log("Folder picker error: " + ex.Message); }
            return initial;
        }

        static string logPath;
        static string resultPath;
        static StreamWriter logWriter;

        static void Log(string s)
        {
            try
            {
                if (logWriter != null)
                {
                    logWriter.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s);
                    logWriter.Flush();
                }
            }
            catch { }
        }

        static void SetBytes(byte* dest, int max, string s)
        {
            byte[] b = Encoding.ASCII.GetBytes(s);
            for (int i = 0; i < max; i++) dest[i] = 0;
            int n = Math.Min(b.Length, max - 1);
            for (int i = 0; i < n; i++) dest[i] = b[i];
        }

        static bool SetCapabilityOneValue(TW_IDENTITY* app, TW_IDENTITY* ds, ushort capId, ushort itemType, uint value)
        {
            IntPtr h = GlobalAlloc(0x0002 | 0x0040, (UIntPtr)sizeof(TW_ONEVALUE));
            if (h == IntPtr.Zero && itemType == TWTY_UINT16) h = GlobalAlloc(0x0002 | 0x0040, (UIntPtr)2);
            if (h == IntPtr.Zero) return false;
            byte* p = (byte*)GlobalLock(h);
            if (p == null) { GlobalFree(h); return false; }
            if (itemType == TWTY_UINT16) ((ushort*)p)[0] = (ushort)value;
            else ((uint*)p)[0] = value;
            GlobalUnlock(h);
            TW_CAPABILITY cap = new TW_CAPABILITY();
            cap.Cap = capId;
            cap.ConType = TWON_ONEVALUE;
            cap.hContainer = h;
            ushort rc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_CAPABILITY, MSG_SET, (IntPtr)(&cap));
            GlobalFree(h);
            Log("SETCAP " + capId.ToString("X4") + " rc=" + rc);
            return rc == TWRC_SUCCESS;
        }

        static bool SaveDibToBmp(IntPtr hDib, string path)
        {
            IntPtr p = GlobalLock(hDib);
            if (p == IntPtr.Zero) return false;
            try
            {
                int total = (int)GlobalSize(hDib).ToUInt64();
                if (total < 40) return false;
                int biSize = Marshal.ReadInt32(p, 0);
                int biWidth = Marshal.ReadInt32(p, 4);
                int biHeight = Marshal.ReadInt32(p, 8);
                short biPlanes = Marshal.ReadInt16(p, 12);
                short biBitCount = Marshal.ReadInt16(p, 14);
                int biCompression = Marshal.ReadInt32(p, 16);
                int biSizeImage = Marshal.ReadInt32(p, 20);
                int biClrUsed = Marshal.ReadInt32(p, 32);
                Log("DIB " + biWidth + "x" + biHeight + " planes=" + biPlanes + " bpp=" + biBitCount + " comp=" + biCompression + " sizeImage=" + biSizeImage + " clrUsed=" + biClrUsed + " total=" + total);
                if (biSize != 40 && biSize != 108 && biSize != 124) return false;
                if (biSize > total || biWidth <= 0 || biHeight == 0 || biPlanes != 1) return false;
                int paletteEntries = 0;
                if (biCompression == 0 && biBitCount <= 8)
                    paletteEntries = biClrUsed > 0 ? biClrUsed : (1 << biBitCount);
                else if (biCompression == 3 && biSize == 40)
                    paletteEntries = 3;
                int dataOffset = biSize + paletteEntries * 4;
                if (dataOffset > total) return false;
                int bitsBytes = (biSizeImage > 0 && biSizeImage <= total - dataOffset) ? biSizeImage : (total - dataOffset);
                int dibBytes = dataOffset + bitsBytes;
                int fileSize = 14 + dibBytes;
                byte[] fh = new byte[14];
                fh[0] = (byte)'B'; fh[1] = (byte)'M';
                fh[2] = (byte)(fileSize & 0xFF); fh[3] = (byte)((fileSize >> 8) & 0xFF);
                fh[4] = (byte)((fileSize >> 16) & 0xFF); fh[5] = (byte)((fileSize >> 24) & 0xFF);
                int offBits = 14 + dataOffset;
                fh[10] = (byte)(offBits & 0xFF); fh[11] = (byte)((offBits >> 8) & 0xFF);
                fh[12] = (byte)((offBits >> 16) & 0xFF); fh[13] = (byte)((offBits >> 24) & 0xFF);
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    fs.Write(fh, 0, fh.Length);
                    byte[] buf = new byte[65536];
                    int remaining = dibBytes;
                    int off = 0;
                    while (remaining > 0)
                    {
                        int want = Math.Min(buf.Length, remaining);
                        Marshal.Copy(new IntPtr(p.ToInt64() + off), buf, 0, want);
                        fs.Write(buf, 0, want);
                        off += want;
                        remaining -= want;
                    }
                }
                Log("Wrote BMP " + path + " (" + fileSize + " bytes)");
                return true;
            }
            catch (Exception ex) { Log("SaveDibToBmp error: " + ex.Message); return false; }
            finally { GlobalUnlock(hDib); }
        }

        static string NextOutputPath(string dir)
        {
            if (string.IsNullOrEmpty(dir)) dir = ReadSavedFolder();
            Directory.CreateDirectory(dir);
            string baseName = "scangear-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string path = Path.Combine(dir, baseName + ".bmp");
            int suffix = 1;
            while (File.Exists(path))
            {
                path = Path.Combine(dir, baseName + "-" + suffix + ".bmp");
                suffix++;
            }
            return path;
        }

        static void AppendResult(string msg)
        {
            try
            {
                if (!string.IsNullOrEmpty(resultPath)) File.AppendAllText(resultPath, msg + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        [STAThread]
        static int Main(string[] args)
        {
            try { Application.EnableVisualStyles(); } catch { }
            string temp = Path.GetTempPath();
            logPath = Path.Combine(temp, "canoscan-scangear.log");
            resultPath = Path.Combine(temp, "canoscan-scangear-result.txt");
            try
            {
                logWriter = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
                logWriter.AutoFlush = true;
            }
            catch { }
            Log("Start bitness=" + (IntPtr.Size == 4 ? "32-bit" : "64-bit"));
            try { File.WriteAllText(resultPath, "", Encoding.UTF8); } catch { }

            try
            {
                string canonDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "twain_32", "CNQ3200");
                string oldPath = Environment.GetEnvironmentVariable("PATH") ?? "";
                if (oldPath.IndexOf(canonDir, StringComparison.OrdinalIgnoreCase) < 0)
                    Environment.SetEnvironmentVariable("PATH", canonDir + ";" + oldPath);
                SetDllDirectoryW(canonDir);
            }
            catch { }
            try { CoInitializeEx(IntPtr.Zero, 0x2); } catch { }

            IntPtr hwnd = CreateWindowExW(0, "STATIC", "CanoScan ScanGear Launcher", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            TW_IDENTITY* app = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
            TW_IDENTITY* openReq = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
            for (int i = 0; i < sizeof(TW_IDENTITY); i++) { ((byte*)app)[i] = 0; ((byte*)openReq)[i] = 0; }
            app->Version.MajorNum = 1;
            app->Version.MinorNum = 0;
            app->Version.Language = 0x0409;
            app->Version.Country = 1;
            SetBytes(app->Version.Info, 34, "CanoScan ScanGear Launcher 1.0");
            app->ProtocolMajor = 1;
            app->ProtocolMinor = 9;
            app->SupportedGroups = DG_CONTROL | DG_IMAGE;
            SetBytes(app->Manufacturer, 34, "CanoScan 3200F");
            SetBytes(app->ProductFamily, 34, "Scanner");
            SetBytes(app->ProductName, 34, "ScanGearLauncher");

            IntPtr parent = hwnd;
            ushort rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_OPENDSM, (IntPtr)(&parent));
            Log("OPENDSM rc=" + rc);
            if (rc != TWRC_SUCCESS) { Cleanup(app, null, hwnd, false, IntPtr.Zero); return 2; }

            SetBytes(openReq->ProductName, 34, "CanoScan 3200/3200F");
            rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_OPENDS, (IntPtr)openReq);
            Log("OPENDS rc=" + rc);
            if (rc != TWRC_SUCCESS)
            {
                // Fallback: enumerate and open matching source.
                TW_IDENTITY* ds = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
                bool found = false;
                ushort er = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_GETFIRST, (IntPtr)ds);
                while (er == TWRC_SUCCESS)
                {
                    string prod = Encoding.ASCII.GetString((byte*)ds->ProductName, 34).TrimEnd('\0');
                    if (prod.IndexOf("CanoScan", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        SetBytes(openReq->ProductName, 34, prod);
                        found = true;
                        break;
                    }
                    er = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_GETNEXT, (IntPtr)ds);
                }
                Marshal.FreeHGlobal((IntPtr)ds);
                if (!found) { Cleanup(app, null, hwnd, true, IntPtr.Zero); return 3; }
                rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_OPENDS, (IntPtr)openReq);
                Log("OPENDS fallback rc=" + rc);
                if (rc != TWRC_SUCCESS) { Cleanup(app, null, hwnd, true, IntPtr.Zero); return 3; }
            }
            TW_IDENTITY* source = openReq;
            SetCapabilityOneValue(app, source, ICAP_XFERMECH, TWTY_UINT16, 0);

            TW_USERINTERFACE ui = new TW_USERINTERFACE();
            ui.ShowUI = 1;
            ui.ModalUI = 0;
            ui.hParent = hwnd;
            rc = DSM_Entry((IntPtr)app, (IntPtr)source, DG_CONTROL, DAT_USERINTERFACE, MSG_ENABLEDS, (IntPtr)(&ui));
            Log("ENABLEDS showUI=1 rc=" + rc);
            if (rc != TWRC_SUCCESS)
            {
                AppendResult("ERROR enable " + rc);
                Cleanup(app, source, hwnd, true, IntPtr.Zero);
                return (rc == TWRC_CANCEL) ? 0 : 4;
            }

            int savedCount = 0;
            Stopwatch sw = Stopwatch.StartNew();
            bool done = false;
            while (!done && sw.Elapsed.TotalSeconds < 1800)
            {
                MSG msg;
                while (PeekMessageW(out msg, IntPtr.Zero, 0, 0, 1))
                {
                    TW_EVENT ev = new TW_EVENT();
                    ev.pEvent = (IntPtr)(&msg);
                    ev.TWMessage = MSG_NULL;
                    ushort erc = DSM_Entry((IntPtr)app, (IntPtr)source, DG_CONTROL, DAT_EVENT, MSG_PROCESSEVENT, (IntPtr)(&ev));
                    if (erc == TWRC_DSEVENT)
                    {
                        if (ev.TWMessage == MSG_XFERREADY)
                        {
                            Log("XFERREADY");
                            IntPtr hDib = IntPtr.Zero;
                            ushort trc = DSM_Entry((IntPtr)app, (IntPtr)source, DG_IMAGE, DAT_IMAGENATIVEXFER, MSG_GET, (IntPtr)(&hDib));
                            Log("NATIVEXFER rc=" + trc + " handle=0x" + hDib.ToInt64().ToString("X"));
                            TW_PENDINGXFERS pending = new TW_PENDINGXFERS();
                            ushort prc = DSM_Entry((IntPtr)app, (IntPtr)source, DG_IMAGE, DAT_PENDINGXFERS, MSG_ENDXFER, (IntPtr)(&pending));
                            Log("ENDXFER rc=" + prc + " count=" + pending.Count + " eoj=" + pending.EOJ);
                            if ((trc == TWRC_SUCCESS || trc == TWRC_XFERDONE) && hDib != IntPtr.Zero)
                            {
                                string folder = ChooseSaveFolder();
                                string outPath = NextOutputPath(folder);
                                if (SaveDibToBmp(hDib, outPath))
                                {
                                    savedCount++;
                                    AppendResult(outPath);
                                }
                                GlobalFree(hDib);
                            }
                        }
                        else if (ev.TWMessage == MSG_CLOSEDSREQ)
                        {
                            Log("CLOSEDSREQ");
                            done = true;
                        }
                    }
                    else
                    {
                        TranslateMessage(ref msg);
                        DispatchMessageW(ref msg);
                    }
                }
                if (!done) Thread.Sleep(10);
            }
            Cleanup(app, source, hwnd, true, IntPtr.Zero);
            AppendResult("DONE " + savedCount);
            Log("DONE saved=" + savedCount);
            if (logWriter != null) { try { logWriter.Close(); } catch { } }
            return 0;
        }

        static void Cleanup(TW_IDENTITY* app, TW_IDENTITY* source, IntPtr hwnd, bool dsmOpen, IntPtr dummy)
        {
            try
            {
                if (source != null)
                {
                    TW_USERINTERFACE ui = new TW_USERINTERFACE();
                    ushort drc = DSM_Entry((IntPtr)app, (IntPtr)source, DG_CONTROL, DAT_USERINTERFACE, MSG_DISABLEDS, (IntPtr)(&ui));
                    Log("DISABLEDS rc=" + drc);
                    ushort crc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_CLOSEDS, (IntPtr)source);
                    Log("CLOSEDS rc=" + crc);
                }
                if (dsmOpen && app != null)
                {
                    IntPtr p = IntPtr.Zero;
                    ushort src = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_CLOSEDSM, (IntPtr)(&p));
                    Log("CLOSEDSM rc=" + src);
                }
            }
            catch (Exception ex) { Log("Cleanup error: " + ex.Message); }
            try { if (app != null) Marshal.FreeHGlobal((IntPtr)app); } catch { }
            try { if (hwnd != IntPtr.Zero) DestroyWindow(hwnd); } catch { }
            try { CoUninitialize(); } catch { }
        }
    }
}
