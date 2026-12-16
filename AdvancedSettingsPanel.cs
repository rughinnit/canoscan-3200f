// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace CanoScanControlPanel
{
    public class AdvancedSettingsPanel : UserControl
    {
        public event Action<ScanSettings> SettingsChanged;

        class AdjustRow
        {
            public TrackBar Slider;
            public NumericUpDown Number;
            public bool Syncing;
        }

        CheckBox chkColorFine;
        CheckBox chkStagger;
        CheckBox chkRepair;
        CheckBox chkPickStrips;
        CheckBox chkManualCalibrated;
        ComboBox cboStripMode;
        ListBox lstStrips;
        Button btnRemoveStrip;
        Button btnClearStrips;
        AdjustRow rowStrength;
        AdjustRow rowRedBlend;
        AdjustRow rowTintMG;
        AdjustRow rowTintBY;
        AdjustRow rowBright;
        AdjustRow rowContrast;
        AdjustRow rowStripW;
        AdjustRow rowStripStrength;
        AdjustRow[] colorRows;
        Button btnReset;
        List<int[]> bands = new List<int[]>();
        bool ready;
        bool updating;

        static int Clamp(int v, int lo, int hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }

        Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            return l;
        }

        AdjustRow MakeRow(Control parent, int y, string labelText, int min, int max, int value, int tick, int increment)
        {
            Label label = MakeLabel(labelText, 12, y + 4);
            parent.Controls.Add(label);

            TrackBar slider = new TrackBar();
            slider.Minimum = min;
            slider.Maximum = max;
            slider.Value = Clamp(value, min, max);
            slider.TickFrequency = Math.Max(1, tick);
            slider.SmallChange = 1;
            slider.LargeChange = Math.Max(1, (max - min) / 10);
            slider.AutoSize = false;
            slider.Location = new Point(248, y - 2);
            slider.Size = new Size(188, 30);
            parent.Controls.Add(slider);

            NumericUpDown number = new NumericUpDown();
            number.Minimum = min;
            number.Maximum = max;
            number.DecimalPlaces = 0;
            number.Value = Clamp(value, min, max);
            number.Increment = increment;
            number.Location = new Point(448, y + 2);
            number.Size = new Size(64, 24);
            parent.Controls.Add(number);

            AdjustRow row = new AdjustRow();
            row.Slider = slider;
            row.Number = number;
            slider.ValueChanged += delegate
            {
                if (row.Syncing) return;
                row.Syncing = true;
                if (number.Value != slider.Value) number.Value = slider.Value;
                row.Syncing = false;
                OnControlChanged(null, EventArgs.Empty);
            };
            number.ValueChanged += delegate
            {
                if (row.Syncing) return;
                row.Syncing = true;
                if (slider.Value != (int)number.Value) slider.Value = (int)number.Value;
                row.Syncing = false;
                OnControlChanged(null, EventArgs.Empty);
            };
            return row;
        }

        public AdvancedSettingsPanel(ScanSettings current)
        {
            ScanSettings s = current.Clone();
            Font = new Font("Segoe UI", 9f);
            BackColor = SystemColors.Control;

            Label title = MakeLabel("Advanced settings (live)", 12, 8);
            title.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            Controls.Add(title);

            Label sub = MakeLabel("Changes apply immediately to the preview and save automatically.", 12, 30);
            sub.Font = new Font("Segoe UI", 8f);
            sub.ForeColor = Color.DimGray;
            Controls.Add(sub);

            GroupBox gbColor = new GroupBox();
            gbColor.Text = "Color estimation (Estimated RGB only)";
            gbColor.Location = new Point(10, 52);
            gbColor.Size = new Size(528, 330);
            Controls.Add(gbColor);

            chkColorFine = new CheckBox();
            chkColorFine.Text = "Enable fine color controls (neutral-axis estimate)";
            chkColorFine.AutoSize = true;
            chkColorFine.Location = new Point(14, 24);
            chkColorFine.Checked = s.ColorFineEnabled;
            gbColor.Controls.Add(chkColorFine);

            rowStrength = MakeRow(gbColor, 54, "Color strength from blue (%)", 0, 1000, s.ColorStrength, 100, 5);
            rowRedBlend = MakeRow(gbColor, 94, "Red blend: green 0 to blue 100 (%)", 0, 100, s.RedBlend, 10, 5);
            rowTintMG = MakeRow(gbColor, 134, "Magenta (+) / green (-) tint", -255, 255, s.TintMG, 25, 5);
            rowTintBY = MakeRow(gbColor, 174, "Yellow (-) / blue (+) tint", -255, 255, s.TintBY, 25, 5);
            rowBright = MakeRow(gbColor, 214, "Brightness", -255, 255, s.Brightness, 25, 5);
            rowContrast = MakeRow(gbColor, 254, "Contrast", 0, 500, s.Contrast, 50, 5);

            chkStagger = new CheckBox();
            chkStagger.Text = "Align green/blue lines (direct USB stagger)";
            chkStagger.AutoSize = true;
            chkStagger.Location = new Point(14, 296);
            chkStagger.Checked = s.StaggerAlign;
            gbColor.Controls.Add(chkStagger);

            colorRows = new AdjustRow[] { rowStrength, rowRedBlend, rowTintMG, rowTintBY, rowBright, rowContrast };

            GroupBox gbRepair = new GroupBox();
            gbRepair.Text = "Vertical strip / column repair";
            gbRepair.Location = new Point(10, 390);
            gbRepair.Size = new Size(528, 302);
            Controls.Add(gbRepair);

            chkRepair = new CheckBox();
            chkRepair.Text = "Enable vertical strip repair";
            chkRepair.AutoSize = true;
            chkRepair.Location = new Point(14, 20);
            chkRepair.Checked = s.StripRepairEnabled;
            gbRepair.Controls.Add(chkRepair);

            Label modeLabel = MakeLabel("Repair mode:", 14, 48);
            gbRepair.Controls.Add(modeLabel);

            cboStripMode = new ComboBox();
            cboStripMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cboStripMode.Items.AddRange(new object[] { "Calibrated scanner columns", "Manual strips (click/drag preview)", "Auto detect isolated 1 px lines" });
            cboStripMode.SelectedIndex = s.StripMode;
            cboStripMode.Location = new Point(120, 44);
            cboStripMode.Size = new Size(300, 24);
            gbRepair.Controls.Add(cboStripMode);

            rowStripW = MakeRow(gbRepair, 74, "New strip width (reference px)", 1, 2478, s.StripWidth, 100, 1);
            rowStripStrength = MakeRow(gbRepair, 112, "Repair strength (%)", 0, 1000, s.StripStrength, 100, 5);

            chkPickStrips = new CheckBox();
            chkPickStrips.Text = "Pick strips on preview: click or drag horizontally";
            chkPickStrips.AutoSize = true;
            chkPickStrips.Location = new Point(14, 144);
            chkPickStrips.Checked = true;
            gbRepair.Controls.Add(chkPickStrips);

            chkManualCalibrated = new CheckBox();
            chkManualCalibrated.Text = "Also apply calibrated scanner columns in manual mode";
            chkManualCalibrated.AutoSize = true;
            chkManualCalibrated.Location = new Point(14, 166);
            chkManualCalibrated.Checked = s.StripManualUseCalibrated;
            gbRepair.Controls.Add(chkManualCalibrated);

            lstStrips = new ListBox();
            lstStrips.Location = new Point(14, 190);
            lstStrips.Size = new Size(330, 58);
            lstStrips.Font = new Font("Segoe UI", 8.5f);
            gbRepair.Controls.Add(lstStrips);

            btnRemoveStrip = new Button();
            btnRemoveStrip.Text = "Remove selected";
            btnRemoveStrip.Location = new Point(352, 190);
            btnRemoveStrip.Size = new Size(162, 28);
            btnRemoveStrip.Click += delegate
            {
                int sel = lstStrips.SelectedIndex;
                if (sel >= 0 && sel < bands.Count)
                {
                    bands.RemoveAt(sel);
                    RefreshBandList();
                    NotifyChanged();
                }
            };
            gbRepair.Controls.Add(btnRemoveStrip);

            btnClearStrips = new Button();
            btnClearStrips.Text = "Clear all strips";
            btnClearStrips.Location = new Point(352, 222);
            btnClearStrips.Size = new Size(162, 28);
            btnClearStrips.Click += delegate
            {
                if (bands.Count == 0) return;
                bands.Clear();
                RefreshBandList();
                NotifyChanged();
            };
            gbRepair.Controls.Add(btnClearStrips);

            Label repairNote = new Label();
            repairNote.Text = "Manual mode: enable pick, then click a vertical strip on the preview or drag across its width. Optionally also apply calibrated scanner columns; changes rebuild the preview live.";
            repairNote.Location = new Point(14, 254);
            repairNote.Size = new Size(500, 42);
            repairNote.Font = new Font("Segoe UI", 8f);
            repairNote.ForeColor = Color.DimGray;
            gbRepair.Controls.Add(repairNote);

            int[] initial = s.StripBandsFlat;
            if (initial != null)
            {
                for (int i = 0; i + 1 < initial.Length; i += 2)
                {
                    bands.Add(new int[] { Clamp(initial[i], 1, 2478), Clamp(initial[i + 1], 1, 2478) });
                }
            }

            btnReset = new Button();
            btnReset.Text = "Reset defaults";
            btnReset.Location = new Point(12, 704);
            btnReset.Size = new Size(130, 30);
            btnReset.Click += delegate
            {
                ScanSettings d = new ScanSettings();
                updating = true;
                chkColorFine.Checked = d.ColorFineEnabled;
                rowStrength.Number.Value = Clamp(d.ColorStrength, 0, 1000);
                rowRedBlend.Number.Value = d.RedBlend;
                rowTintMG.Number.Value = Clamp(d.TintMG, -255, 255);
                rowTintBY.Number.Value = Clamp(d.TintBY, -255, 255);
                rowBright.Number.Value = Clamp(d.Brightness, -255, 255);
                rowContrast.Number.Value = Clamp(d.Contrast, 0, 500);
                chkStagger.Checked = d.StaggerAlign;
                chkRepair.Checked = d.StripRepairEnabled;
                cboStripMode.SelectedIndex = d.StripMode;
                rowStripW.Number.Value = Clamp(d.StripWidth, 1, 2478);
                rowStripStrength.Number.Value = Clamp(d.StripStrength, 0, 1000);
                chkPickStrips.Checked = true;
                chkManualCalibrated.Checked = d.StripManualUseCalibrated;
                bands.Clear();
                if (d.StripBandsFlat != null)
                {
                    for (int i = 0; i + 1 < d.StripBandsFlat.Length; i += 2)
                    {
                        bands.Add(new int[] { d.StripBandsFlat[i], d.StripBandsFlat[i + 1] });
                    }
                }
                updating = false;
                RefreshBandList();
                UpdateEnabled();
                NotifyChanged();
            };
            Controls.Add(btnReset);

            Label bottomNote = new Label();
            bottomNote.Text = "Tune here with the preview; close the panel before using ScanGear.";
            bottomNote.Location = new Point(154, 710);
            bottomNote.Size = new Size(386, 20);
            bottomNote.Font = new Font("Segoe UI", 8.5f);
            bottomNote.ForeColor = Color.DimGray;
            Controls.Add(bottomNote);

            chkColorFine.CheckedChanged += OnControlChanged;
            chkStagger.CheckedChanged += OnControlChanged;
            chkRepair.CheckedChanged += OnControlChanged;
            cboStripMode.SelectedIndexChanged += OnControlChanged;
            chkPickStrips.CheckedChanged += OnControlChanged;
            chkManualCalibrated.CheckedChanged += OnControlChanged;
            lstStrips.SelectedIndexChanged += delegate { UpdateEnabled(); };

            RefreshBandList();
            UpdateEnabled();
            ready = true;
        }

        public bool IsStripPicking
        {
            get { return chkPickStrips.Enabled && chkPickStrips.Checked; }
        }

        public int NewStripWidthReference
        {
            get { return (int)rowStripW.Number.Value; }
        }

        public int[] GetBandsFlat()
        {
            List<int> flat = new List<int>();
            for (int i = 0; i < bands.Count; i++)
            {
                flat.Add(bands[i][0]);
                flat.Add(bands[i][1]);
            }
            return flat.ToArray();
        }

        public void AddStripFromPreview(int refX, int refWidth)
        {
            int x = Clamp(refX, 1, 2478);
            int w = Clamp(refWidth, 1, 2478);
            if (x + w > 2479) w = Math.Max(1, 2479 - x);
            int x1 = x + w;
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int i = 0; i < bands.Count; i++)
                {
                    int bx = bands[i][0];
                    int bx1 = bx + bands[i][1];
                    if (x <= bx1 && bx <= x1)
                    {
                        x = Math.Min(x, bx);
                        x1 = Math.Max(x1, bx1);
                        bands.RemoveAt(i);
                        merged = true;
                        break;
                    }
                }
            }
            if (x < 1) x = 1;
            if (x1 > 2479) x1 = 2479;
            if (bands.Count < 64)
            {
                bands.Add(new int[] { x, Math.Max(1, x1 - x) });
            }
            bands.Sort(delegate(int[] a, int[] b) { return a[0].CompareTo(b[0]); });
            RefreshBandList();
            NotifyChanged();
        }

        void RefreshBandList()
        {
            int sel = lstStrips.SelectedIndex;
            lstStrips.BeginUpdate();
            lstStrips.Items.Clear();
            for (int i = 0; i < bands.Count; i++)
            {
                lstStrips.Items.Add("Strip " + (i + 1) + ": x=" + bands[i][0] + ", width=" + bands[i][1]);
            }
            lstStrips.EndUpdate();
            if (sel >= 0 && sel < lstStrips.Items.Count) lstStrips.SelectedIndex = sel;
            if (btnRemoveStrip != null) btnRemoveStrip.Enabled = cboStripMode.SelectedIndex == 1 && lstStrips.SelectedIndex >= 0;
            if (btnClearStrips != null) btnClearStrips.Enabled = cboStripMode.SelectedIndex == 1 && bands.Count > 0;
        }

        void OnControlChanged(object sender, EventArgs e)
        {
            if (updating) return;
            UpdateEnabled();
            NotifyChanged();
        }

        void NotifyChanged()
        {
            if (!ready) return;
            ScanSettings s = ReadSettings();
            if (SettingsChanged != null) SettingsChanged(s);
        }

        ScanSettings ReadSettings()
        {
            ScanSettings s = new ScanSettings();
            s.ColorFineEnabled = chkColorFine.Checked;
            s.ColorStrength = (int)rowStrength.Number.Value;
            s.RedBlend = (int)rowRedBlend.Number.Value;
            s.TintMG = (int)rowTintMG.Number.Value;
            s.TintBY = (int)rowTintBY.Number.Value;
            s.Brightness = (int)rowBright.Number.Value;
            s.Contrast = (int)rowContrast.Number.Value;
            s.StaggerAlign = chkStagger.Checked;
            s.StripRepairEnabled = chkRepair.Checked;
            s.StripMode = cboStripMode.SelectedIndex;
            s.StripWidth = (int)rowStripW.Number.Value;
            s.StripStrength = (int)rowStripStrength.Number.Value;
            s.StripManualUseCalibrated = chkManualCalibrated.Checked;
            s.StripBandsFlat = GetBandsFlat();
            s.StripX = s.StripBandsFlat.Length >= 2 ? s.StripBandsFlat[0] : 426;
            return s;
        }

        void UpdateEnabled()
        {
            bool cf = chkColorFine.Checked;
            for (int i = 0; i < colorRows.Length; i++)
            {
                colorRows[i].Slider.Enabled = cf;
                colorRows[i].Number.Enabled = cf;
            }
            chkStagger.Enabled = cf;

            bool rp = chkRepair.Checked;
            cboStripMode.Enabled = rp;
            rowStripStrength.Slider.Enabled = rp;
            rowStripStrength.Number.Enabled = rp;
            bool manual = rp && cboStripMode.SelectedIndex == 1;
            rowStripW.Slider.Enabled = manual;
            rowStripW.Number.Enabled = manual;
            chkPickStrips.Enabled = manual;
            if (chkManualCalibrated != null) chkManualCalibrated.Enabled = manual;
            lstStrips.Enabled = manual;
            if (btnRemoveStrip != null) btnRemoveStrip.Enabled = manual && lstStrips.SelectedIndex >= 0;
            if (btnClearStrips != null) btnClearStrips.Enabled = manual && bands.Count > 0;
        }
    }
}
