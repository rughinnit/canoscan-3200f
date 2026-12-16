// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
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
        ComboBox cboStripMode;
        AdjustRow rowStrength;
        AdjustRow rowRedBlend;
        AdjustRow rowTintMG;
        AdjustRow rowTintBY;
        AdjustRow rowBright;
        AdjustRow rowContrast;
        AdjustRow rowStripX;
        AdjustRow rowStripW;
        AdjustRow rowStripStrength;
        AdjustRow[] colorRows;
        AdjustRow[] repairRows;
        Button btnReset;
        bool ready;
        bool updating;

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
            slider.Value = Math.Max(min, Math.Min(max, value));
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
            number.Value = Math.Max(min, Math.Min(max, value));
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

            rowStrength = MakeRow(gbColor, 54, "Color strength from blue (%)", 0, 100, s.ColorStrength, 10, 5);
            rowRedBlend = MakeRow(gbColor, 94, "Red blend: green 0 to blue 100 (%)", 0, 100, s.RedBlend, 10, 5);
            rowTintMG = MakeRow(gbColor, 134, "Magenta (+) / green (-) tint", -30, 30, s.TintMG, 5, 1);
            rowTintBY = MakeRow(gbColor, 174, "Yellow (-) / blue (+) tint", -30, 30, s.TintBY, 5, 1);
            rowBright = MakeRow(gbColor, 214, "Brightness", -40, 40, s.Brightness, 5, 5);
            rowContrast = MakeRow(gbColor, 254, "Contrast", 75, 125, s.Contrast, 5, 5);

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
            gbRepair.Size = new Size(528, 278);
            Controls.Add(gbRepair);

            chkRepair = new CheckBox();
            chkRepair.Text = "Enable vertical strip repair";
            chkRepair.AutoSize = true;
            chkRepair.Location = new Point(14, 24);
            chkRepair.Checked = s.StripRepairEnabled;
            gbRepair.Controls.Add(chkRepair);

            Label modeLabel = MakeLabel("Repair mode:", 14, 54);
            gbRepair.Controls.Add(modeLabel);

            cboStripMode = new ComboBox();
            cboStripMode.DropDownStyle = ComboBoxStyle.DropDownList;
            cboStripMode.Items.AddRange(new object[] { "Calibrated scanner columns", "Manual fixed column band", "Auto detect isolated 1 px lines" });
            cboStripMode.SelectedIndex = s.StripMode;
            cboStripMode.Location = new Point(120, 50);
            cboStripMode.Size = new Size(300, 24);
            gbRepair.Controls.Add(cboStripMode);

            rowStripX = MakeRow(gbRepair, 86, "Manual X (reference width 2480)", 1, 2478, s.StripX, 100, 1);
            rowStripW = MakeRow(gbRepair, 126, "Manual width (reference pixels)", 1, 64, s.StripWidth, 5, 1);
            rowStripStrength = MakeRow(gbRepair, 166, "Repair strength (%)", 0, 100, s.StripStrength, 10, 5);
            repairRows = new AdjustRow[] { rowStripX, rowStripW, rowStripStrength };

            Label repairNote = new Label();
            repairNote.Text = "Calibrated uses this scanner's per-channel tables; Manual repairs the chosen band; Auto detects isolated 1 px lines.";
            repairNote.Location = new Point(14, 214);
            repairNote.Size = new Size(500, 34);
            repairNote.Font = new Font("Segoe UI", 8f);
            repairNote.ForeColor = Color.DimGray;
            gbRepair.Controls.Add(repairNote);

            btnReset = new Button();
            btnReset.Text = "Reset defaults";
            btnReset.Location = new Point(12, 682);
            btnReset.Size = new Size(130, 30);
            btnReset.Click += delegate
            {
                ScanSettings d = new ScanSettings();
                updating = true;
                chkColorFine.Checked = d.ColorFineEnabled;
                rowStrength.Number.Value = d.ColorStrength;
                rowRedBlend.Number.Value = d.RedBlend;
                rowTintMG.Number.Value = d.TintMG;
                rowTintBY.Number.Value = d.TintBY;
                rowBright.Number.Value = d.Brightness;
                rowContrast.Number.Value = d.Contrast;
                chkStagger.Checked = d.StaggerAlign;
                chkRepair.Checked = d.StripRepairEnabled;
                cboStripMode.SelectedIndex = d.StripMode;
                rowStripX.Number.Value = d.StripX;
                rowStripW.Number.Value = d.StripWidth;
                rowStripStrength.Number.Value = d.StripStrength;
                updating = false;
                UpdateEnabled();
                NotifyChanged();
            };
            Controls.Add(btnReset);

            Label bottomNote = new Label();
            bottomNote.Text = "Tune here with the preview; close the panel before using ScanGear.";
            bottomNote.Location = new Point(154, 688);
            bottomNote.Size = new Size(386, 20);
            bottomNote.Font = new Font("Segoe UI", 8.5f);
            bottomNote.ForeColor = Color.DimGray;
            Controls.Add(bottomNote);

            chkColorFine.CheckedChanged += OnControlChanged;
            chkStagger.CheckedChanged += OnControlChanged;
            chkRepair.CheckedChanged += OnControlChanged;
            cboStripMode.SelectedIndexChanged += OnControlChanged;

            UpdateEnabled();
            ready = true;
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
            s.StripX = (int)rowStripX.Number.Value;
            s.StripWidth = (int)rowStripW.Number.Value;
            s.StripStrength = (int)rowStripStrength.Number.Value;
            if (s.StripX + s.StripWidth > 2479)
            {
                s.StripWidth = 2479 - s.StripX;
                if (s.StripWidth < 1) s.StripWidth = 1;
                if (rowStripW.Number.Value != s.StripWidth)
                {
                    updating = true;
                    rowStripW.Number.Value = s.StripWidth;
                    updating = false;
                }
            }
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
            rowStripX.Slider.Enabled = manual;
            rowStripX.Number.Enabled = manual;
            rowStripW.Slider.Enabled = manual;
            rowStripW.Number.Enabled = manual;
        }
    }
}
