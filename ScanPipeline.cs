// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace CanoScanControlPanel
{
    public class ScanSettings
    {
        public int DefaultColorMode = 1;
        public int WarmupSeconds = 180;
        public bool ColorFineEnabled = true;
        public int ColorStrength = 75;
        public int RedBlend = 50;
        public int TintMG = 0;
        public int TintBY = 0;
        public int Brightness = 0;
        public int Contrast = 100;
        public bool StaggerAlign = true;
        public bool StripRepairEnabled = true;
        public int StripMode = 0; // 0 = calibrated, 1 = manual, 2 = auto 1 px
        public int StripX = 426;
        public int StripWidth = 3;
        public int[] StripBandsFlat = new int[] { 426, 3 }; // pairs: x, width at reference width 2480
        public int StripStrength = 100;
        public bool StripManualUseCalibrated = false; // manual mode: apply calibrated scanner columns too

        public ScanSettings Clone()
        {
            ScanSettings c = (ScanSettings)MemberwiseClone();
            if (StripBandsFlat != null) c.StripBandsFlat = (int[])StripBandsFlat.Clone();
            return c;
        }
    }

    public static class SettingsStore
    {
        const string UserPath = @"Software\CanoScan3200F\ScanSettings";
        const string DefaultsPath = @"Software\CanoScan3200F\Defaults";

        static int Clamp(int v, int lo, int hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        static bool TryRead(RegistryKey key, string name, out int value)
        {
            value = 0;
            if (key == null) return false;
            object o = key.GetValue(name, null);
            if (o == null || !(o is int)) return false;
            value = (int)o;
            return true;
        }

        static bool TryReadString(RegistryKey key, string name, out string value)
        {
            value = null;
            if (key == null) return false;
            object o = key.GetValue(name, null);
            if (o == null || !(o is string)) return false;
            value = (string)o;
            return true;
        }

        static int[] ParseBands(string text)
        {
            System.Collections.Generic.List<int> list = new System.Collections.Generic.List<int>();
            if (string.IsNullOrEmpty(text)) return list.ToArray();
            string[] parts = text.Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length && list.Count < 64; i++)
            {
                string[] p = parts[i].Split(':');
                if (p.Length != 2) continue;
                int x, w;
                if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x)) continue;
                if (!int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out w)) continue;
                x = Clamp(x, 1, 2478);
                w = Clamp(w, 1, 2478);
                if (x + w > 2479) w = Math.Max(1, 2479 - x);
                list.Add(x);
                list.Add(w);
            }
            return list.ToArray();
        }

        static string FormatBands(int[] flat)
        {
            if (flat == null || flat.Length < 2) return "";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i + 1 < flat.Length; i += 2)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(flat[i]).Append(':').Append(flat[i + 1]);
            }
            return sb.ToString();
        }

        static int[] ReadBands(RegistryKey user, RegistryKey defaults, int fallbackX, int fallbackW)
        {
            string text;
            if (TryReadString(user, "StripBands", out text) || TryReadString(defaults, "StripBands", out text))
            {
                return ParseBands(text);
            }
            return new int[] { Clamp(fallbackX, 1, 2478), Clamp(fallbackW, 1, 2478) };
        }

        static int ReadValue(RegistryKey user, RegistryKey defaults, string name, int fallback, int lo, int hi)
        {
            int v;
            if (TryRead(user, name, out v)) return Clamp(v, lo, hi);
            if (TryRead(defaults, name, out v)) return Clamp(v, lo, hi);
            return Clamp(fallback, lo, hi);
        }

        public static ScanSettings Load()
        {
            ScanSettings s = new ScanSettings();
            try
            {
                using (RegistryKey ub = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                using (RegistryKey db = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey u = ub.OpenSubKey(UserPath, false))
                using (RegistryKey d = db.OpenSubKey(DefaultsPath, false))
                {
                    s.DefaultColorMode = ReadValue(u, d, "DefaultColorMode", 1, 0, 1);
                    s.WarmupSeconds = ReadValue(u, d, "WarmupSeconds", 180, 10, 600);
                    s.ColorFineEnabled = ReadValue(u, d, "ColorFineEnabled", 1, 0, 1) != 0;
                    s.ColorStrength = ReadValue(u, d, "ColorStrength", 75, 0, 1000);
                    s.RedBlend = ReadValue(u, d, "RedBlend", 50, 0, 100);
                    s.TintMG = ReadValue(u, d, "TintMG", 0, -255, 255);
                    s.TintBY = ReadValue(u, d, "TintBY", 0, -255, 255);
                    s.Brightness = ReadValue(u, d, "Brightness", 0, -255, 255);
                    s.Contrast = ReadValue(u, d, "Contrast", 100, 0, 500);
                    s.StaggerAlign = ReadValue(u, d, "StaggerAlign", 1, 0, 1) != 0;
                    s.StripRepairEnabled = ReadValue(u, d, "StripRepairEnabled", 1, 0, 1) != 0;
                    s.StripMode = ReadValue(u, d, "StripMode", 0, 0, 2);
                    s.StripX = ReadValue(u, d, "StripX", 426, 1, 2478);
                    s.StripWidth = ReadValue(u, d, "StripWidth", 3, 1, 2478);
                    s.StripStrength = ReadValue(u, d, "StripStrength", 100, 0, 1000);
                    s.StripManualUseCalibrated = ReadValue(u, d, "StripManualUseCalibrated", 0, 0, 1) != 0;
                    s.StripBandsFlat = ReadBands(u, d, s.StripX, s.StripWidth);
                }
            }
            catch { }
            return s;
        }

        public static void Save(ScanSettings s)
        {
            using (RegistryKey ub = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            using (RegistryKey k = ub.CreateSubKey(UserPath))
            {
                if (k == null) throw new Exception("Could not open settings registry key.");
                k.SetValue("SchemaVersion", 1, RegistryValueKind.DWord);
                k.SetValue("DefaultColorMode", s.DefaultColorMode, RegistryValueKind.DWord);
                k.SetValue("WarmupSeconds", Clamp(s.WarmupSeconds, 10, 600), RegistryValueKind.DWord);
                k.SetValue("ColorFineEnabled", s.ColorFineEnabled ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("ColorStrength", s.ColorStrength, RegistryValueKind.DWord);
                k.SetValue("RedBlend", s.RedBlend, RegistryValueKind.DWord);
                k.SetValue("TintMG", s.TintMG, RegistryValueKind.DWord);
                k.SetValue("TintBY", s.TintBY, RegistryValueKind.DWord);
                k.SetValue("Brightness", s.Brightness, RegistryValueKind.DWord);
                k.SetValue("Contrast", s.Contrast, RegistryValueKind.DWord);
                k.SetValue("StaggerAlign", s.StaggerAlign ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("StripRepairEnabled", s.StripRepairEnabled ? 1 : 0, RegistryValueKind.DWord);
                k.SetValue("StripMode", s.StripMode, RegistryValueKind.DWord);
                int[] bands = s.StripBandsFlat;
                int firstX = (bands != null && bands.Length >= 2) ? bands[0] : s.StripX;
                k.SetValue("StripX", Clamp(firstX, 1, 2478), RegistryValueKind.DWord);
                k.SetValue("StripWidth", Clamp(s.StripWidth, 1, 2478), RegistryValueKind.DWord);
                k.SetValue("StripBands", FormatBands(bands), RegistryValueKind.String);
                k.SetValue("StripStrength", Clamp(s.StripStrength, 0, 1000), RegistryValueKind.DWord);
                k.SetValue("StripManualUseCalibrated", s.StripManualUseCalibrated ? 1 : 0, RegistryValueKind.DWord);
            }
        }
    }

    public static class ImagePipeline
    {
        // Calibrated panel-direct-USB narrow defect spans at 150 dpi (1240 px wide), inclusive.
        static readonly int[] Blue150 = new int[] {
            44,50, 74,77, 84,95, 96,100, 127,136, 157,160, 171,172, 194,195, 197,200, 208,209,
            216,218, 251,251, 295,298, 345,349, 380,383, 425,427, 520,522, 541,543, 550,555,
            610,615, 632,634, 771,773, 801,802, 885,886, 926,929, 997,998
        };
        static readonly int[] Green150 = new int[] {
            57,59, 77,81, 83,85, 88,93, 100,101, 114,122, 124,135, 151,153, 158,160, 169,170,
            195,197, 210,214, 224,224, 238,239, 246,246, 249,250, 283,286, 290,290, 293,295,
            306,309, 343,345, 349,350, 409,410, 422,424, 431,432, 434,434, 438,440, 442,446,
            451,452, 522,523, 533,534, 538,539, 543,550, 559,560, 583,585, 611,615, 630,632,
            635,636, 809,810, 852,853, 942,943, 1056,1057, 1089,1091, 1131,1131, 1151,1151,
            1154,1158, 1163,1164, 1184,1185, 1204,1204
        };
        static readonly int[] Green300 = new int[] {
            214,218, 225,227, 299,317, 439,442, 470,472, 475,478, 480,483, 495,497, 525,526,
            545,548, 614,617, 636,637, 738,739, 747,748, 780,782, 906,908, 924,928, 950,953,
            1092,1095, 1124,1127, 1215,1218, 1308,1312, 1321,1321, 1605,1606, 1665,1668,
            1879,1881,2096,2098, 2161,2162, 2225,2230, 2350,2351, 2356,2363, 2375,2379
        };

        // Flat-field gain maps (x1000) for the broad shading band, from blank-paper calibration.
        static readonly int[] GainBlue150 = new int[] {
            1107,1138,1189,1234,1347,1925,1855,2113,2670,2132,2531,2505,2359,2406,2647,2596,2416,2243,2227,2344,
            2450,2257,2067,1937,1757,1629,1509,1473,1439,1406,1295,1195,1124,1075,1049
        };
        static readonly int[] GainGreen150 = new int[] {
            1095,1136,1186,1216,1344,1936,1891,2142,2630,2104,2531,2558,2359,2440,2624,2596,2416,2239,2227,2356,
            2438,2248,2085,1952,1757,1640,1509,1473,1439,1414,1289,1201,1119,1075,1052
        };
        static readonly int[] GainGreen300 = new int[] {
            1034,1112,1083,1000,1000,1018,1117,1239,1038,1038,1000,1000,1000,1000,1005,1147,1282,1313,1198,1198,
            1211,1239,1267,1298,1434,1434,1535,1627,1493,1313,1298,1313,1416,1514,1473,1453,1453,1514,1416,1493,
            1380,1346,1298,1329,1329,1313,1313,1253,1329,1362,1473,1535,1416,1416,1380,1298,1298,1346,1253,1198,
            1191,1147,1156,1131,1109,1087,1087,1117,1075,1045,1036,1017,1000,1000,1038,1000
        };

        // Neutral-axis blue level expected for a neutral surface at green level G.
        static readonly int[] PanelHPoints = new int[] {
            0,0, 14,10, 26,19, 38,30, 54,46, 72,61, 88,74, 104,89, 120,106, 137,125,
            153,143, 168,158, 184,173, 199,190, 215,205, 230,220, 246,236, 255,244
        };
        static readonly byte[] PanelHLut = BuildLut(PanelHPoints);

        static byte[] BuildLut(int[] pts)
        {
            byte[] lut = new byte[256];
            for (int g = 0; g < 256; g++) lut[g] = (byte)Clamp255(InterpTable(pts, g));
            return lut;
        }

        static int Clamp255(int v)
        {
            if (v < 0) return 0;
            if (v > 255) return 255;
            return v;
        }

        static int InterpTable(int[] pts, int g)
        {
            if (g <= pts[0]) return pts[1];
            int n = pts.Length / 2;
            for (int i = 1; i < n; i++)
            {
                int x0 = pts[(i - 1) * 2], y0 = pts[(i - 1) * 2 + 1];
                int x1 = pts[i * 2], y1 = pts[i * 2 + 1];
                if (g <= x1)
                {
                    if (x1 == x0) return y1;
                    return y0 + ((y1 - y0) * (g - x0)) / (x1 - x0);
                }
            }
            return pts[n * 2 - 1];
        }

        static void ApplyGain(byte[] data, int off, int width, int dpi, bool blue, int strength)
        {
            if (strength <= 0) return;
            if (dpi == 150)
            {
                if (width != 1240) return;
                int start = 430;
                int[] gains = blue ? GainBlue150 : GainGreen150;
                for (int i = 0; i < gains.Length; i++)
                {
                    int x = start + i;
                    int gain = 1000 + ((gains[i] - 1000) * strength) / 100;
                    int v = data[off + x];
                    int nv = (v * gain + 500) / 1000;
                    data[off + x] = (byte)Clamp255(nv);
                }
            }
            else if (dpi == 300)
            {
                if (!blue)
                {
                    if (width != 2480) return;
                    int start = 900;
                    for (int i = 0; i < GainGreen300.Length; i++)
                    {
                        int x = start + i;
                        int gain = 1000 + ((GainGreen300[i] - 1000) * strength) / 100;
                        int v = data[off + x];
                        int nv = (v * gain + 500) / 1000;
                        data[off + x] = (byte)Clamp255(nv);
                    }
                }
                else
                {
                    if (width != 2480) return;
                    int start = 908;
                    for (int x = start; x <= 976; x++)
                    {
                        int si = (x - start) / 2;
                        if (si < 0) si = 0;
                        if (si >= GainBlue150.Length) si = GainBlue150.Length - 1;
                        int gain = 1000 + ((GainBlue150[si] - 1000) * strength) / 100;
                        int v = data[off + x];
                        int nv = (v * gain + 500) / 1000;
                        data[off + x] = (byte)Clamp255(nv);
                    }
                }
            }
        }

        static void ApplyInterp(byte[] data, int off, int width, int[] spans, int refWidth, int strength, int mapDpi)
        {
            if (strength <= 0) return;
            for (int i = 0; i + 1 < spans.Length; i += 2)
            {
                int x0 = spans[i], x1 = spans[i + 1];
                if (refWidth != width)
                {
                    if (mapDpi == 300 && refWidth == 1240 && width == 2480)
                    {
                        x0 = x0 * 2 + 48;
                        x1 = x1 * 2 + 48;
                    }
                    else
                    {
                        x0 = (x0 * width) / refWidth;
                        x1 = (x1 * width) / refWidth;
                    }
                }
                if (x0 < 1) x0 = 1;
                if (x1 > width - 2) x1 = width - 2;
                if (x1 < x0) continue;
                int left = data[off + x0 - 1];
                int right = data[off + x1 + 1];
                int n = x1 - x0 + 2;
                for (int x = x0; x <= x1; x++)
                {
                    int t = x - x0 + 1;
                    int interp = (left * (n - 1 - t) + right * t) / (n - 1);
                    int orig = data[off + x];
                    int outv = (orig * (100 - strength) + interp * strength + 50) / 100;
                    data[off + x] = (byte)Clamp255(outv);
                }
            }
        }

        static void ApplyManual(byte[] data, int off, int width, int strength, ScanSettings s)
        {
            if (strength <= 0) return;
            int[] bands = s.StripBandsFlat;
            if (bands == null || bands.Length < 2)
            {
                bands = new int[] { s.StripX, s.StripWidth };
            }
            for (int bi = 0; bi + 1 < bands.Length; bi += 2)
            {
                int refX = bands[bi];
                int refW = bands[bi + 1];
                int x0 = (refX * width + 1240) / 2480;
                int w = (refW * width + 1240) / 2480;
                if (w < 1) w = 1;
                if (x0 < 1) x0 = 1;
                if (x0 + w > width - 1)
                {
                    w = width - 1 - x0;
                    if (w < 1) continue;
                }
                int x1 = x0 + w - 1;
                int left = data[off + x0 - 1];
                int right = data[off + x1 + 1];
                int n = x1 - x0 + 2;
                for (int x = x0; x <= x1; x++)
                {
                    int t = x - x0 + 1;
                    int interp = (left * (n - 1 - t) + right * t) / (n - 1);
                    int orig = data[off + x];
                    int outv = (orig * (100 - strength) + interp * strength + 50) / 100;
                    data[off + x] = (byte)Clamp255(outv);
                }
            }
        }

        static void ApplyAuto(byte[] data, int off, int width, int strength)
        {
            if (strength <= 0 || width < 3) return;
            byte[] orig = new byte[width];
            Buffer.BlockCopy(data, off, orig, 0, width);
            for (int x = 1; x < width - 1; x++)
            {
                int l = orig[x - 1], c = orig[x], r = orig[x + 1];
                if (Math.Abs(c - l) > 24 && Math.Abs(c - r) > 24 && Math.Abs(l - r) <= 12)
                {
                    int interp = (l + r) / 2;
                    int outv = (c * (100 - strength) + interp * strength + 50) / 100;
                    data[off + x] = (byte)Clamp255(outv);
                }
            }
        }

        static void ApplyCalibrated(byte[] data, int off, int width, bool blue, int dpi, int strength)
        {
            ApplyGain(data, off, width, dpi, blue, strength);
            if (dpi == 300 && blue)
            {
                ApplyInterp(data, off, width, Blue150, 1240, strength, 300);
            }
            else if (dpi == 150 && blue)
            {
                ApplyInterp(data, off, width, Blue150, 1240, strength, 150);
            }
            else if (dpi == 150)
            {
                ApplyInterp(data, off, width, Green150, 1240, strength, 150);
            }
            else if (dpi == 300)
            {
                ApplyInterp(data, off, width, Green300, 2480, strength, 300);
            }
        }

        static void RepairPlane(byte[] data, int off, int width, bool blue, int dpi, ScanSettings s)
        {
            if (!s.StripRepairEnabled) return;
            int strength = s.StripStrength;
            if (s.StripMode == 1)
            {
                if (s.StripManualUseCalibrated) ApplyCalibrated(data, off, width, blue, dpi, strength);
                ApplyManual(data, off, width, strength, s);
                return;
            }
            if (s.StripMode == 2)
            {
                ApplyAuto(data, off, width, strength);
                return;
            }
            ApplyCalibrated(data, off, width, blue, dpi, strength);
        }

        static int ApplyContrastBrightness(int c, ScanSettings s)
        {
            int v = ((c - 128) * s.Contrast) / 100 + 128 + s.Brightness;
            return Clamp255(v);
        }

        static void FinePixel(int g, int bAligned, ScanSettings s, out int bOut, out int gOut, out int rOut)
        {
            int k = (s.ColorStrength * 256) / 100;
            int alpha = (s.RedBlend * 256) / 100;
            int d = bAligned - PanelHLut[g];
            int deltaB = (k * d + 128) >> 8;
            int deltaR = (alpha * k * d + 32768) >> 16;
            int tintPart = s.TintMG;
            int b0 = g + deltaB + tintPart + s.TintBY;
            int r0 = g + deltaR + tintPart - (s.TintBY >> 1);
            int g0 = g;
            bOut = ApplyContrastBrightness(Clamp255(b0), s);
            gOut = ApplyContrastBrightness(Clamp255(g0), s);
            rOut = ApplyContrastBrightness(Clamp255(r0), s);
        }

        public static void ProcessPanelLine(byte[] lineBuf, byte[] bgr, int rowBase, int width, int code,
            bool estimateRed, int dpi, ScanSettings s, Queue<byte[]> bQueue)
        {
            if (s == null) s = new ScanSettings();
            if (code == 3)
            {
                if (s.StripRepairEnabled)
                {
                    RepairPlane(lineBuf, 2 * width, width, true, dpi, s);
                    RepairPlane(lineBuf, width, width, false, dpi, s);
                }
                if (estimateRed)
                {
                    if (s.ColorFineEnabled)
                    {
                        bool useQueue = s.StaggerAlign;
                        int stagger = dpi == 150 ? 3 : 6;
                        byte[] aligned;
                        if (useQueue)
                        {
                            byte[] cur = new byte[width];
                            Buffer.BlockCopy(lineBuf, 2 * width, cur, 0, width);
                            bQueue.Enqueue(cur);
                            if (bQueue.Count > stagger) aligned = bQueue.Dequeue();
                            else aligned = bQueue.Peek();
                        }
                        else
                        {
                            aligned = new byte[width];
                            Buffer.BlockCopy(lineBuf, 2 * width, aligned, 0, width);
                        }
                        for (int x = 0; x < width; x++)
                        {
                            int g = lineBuf[width + x];
                            int bOut, gOut, rOut;
                            FinePixel(g, aligned[x], s, out bOut, out gOut, out rOut);
                            bgr[rowBase + x * 3] = (byte)bOut;
                            bgr[rowBase + x * 3 + 1] = (byte)gOut;
                            bgr[rowBase + x * 3 + 2] = (byte)rOut;
                        }
                    }
                    else
                    {
                        for (int x = 0; x < width; x++)
                        {
                            int g = lineBuf[width + x];
                            int b = lineBuf[2 * width + x];
                            int bw = b + (b * 12) / 256;
                            if (bw > 255) bw = 255;
                            int r = (g + bw) / 2;
                            bgr[rowBase + x * 3] = (byte)bw;
                            bgr[rowBase + x * 3 + 1] = (byte)g;
                            bgr[rowBase + x * 3 + 2] = (byte)r;
                        }
                    }
                }
                else
                {
                    for (int x = 0; x < width; x++)
                    {
                        bgr[rowBase + x * 3] = lineBuf[2 * width + x];
                        bgr[rowBase + x * 3 + 1] = lineBuf[width + x];
                        bgr[rowBase + x * 3 + 2] = lineBuf[x];
                    }
                }
            }
            else
            {
                if (s.StripRepairEnabled)
                {
                    if (code == 2) RepairPlane(lineBuf, 0, width, true, dpi, s);
                    else if (code == 1) RepairPlane(lineBuf, 0, width, false, dpi, s);
                }
                for (int x = 0; x < width; x++)
                {
                    byte v = lineBuf[x];
                    bgr[rowBase + x * 3] = v;
                    bgr[rowBase + x * 3 + 1] = v;
                    bgr[rowBase + x * 3 + 2] = v;
                }
            }
        }
    }
}
