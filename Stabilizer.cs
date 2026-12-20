using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace BgeSaveEditor
{
    public enum RecipeKind { Count, Bits, Set }

    public class RecipeLine
    {
        public RecipeKind Kind;
        public string Path;
        public long Before, After;
        public double BeforeF, AfterF;
        public bool IsFloat;
    }

    /// <summary>
    /// What "Give Flight Stabilizer" writes. Learned once by comparing a save from just before
    /// buying the stabilizer with one from just after, or entered by hand (row + slot).
    /// </summary>
    public static class StabilizerRecipe
    {
        public static string FilePath
        {
            get
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BGE_SaveEditor");
                return Path.Combine(dir, "flight_stabilizer.txt");
            }
        }

        public static List<RecipeLine> Load()
        {
            var list = new List<RecipeLine>();
            try
            {
                if (!File.Exists(FilePath)) return list;
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                foreach (var raw in File.ReadAllLines(FilePath))
                {
                    var p = raw.Split(new[] { '\t' });
                    if (p.Length < 5 || raw.StartsWith("#")) continue;
                    var l = new RecipeLine { Kind = (RecipeKind)Enum.Parse(typeof(RecipeKind), p[0]), Path = p[1], IsFloat = p[2] == "f" };
                    if (l.IsFloat) { l.BeforeF = double.Parse(p[3], ci); l.AfterF = double.Parse(p[4], ci); }
                    else { l.Before = long.Parse(p[3], ci); l.After = long.Parse(p[4], ci); }
                    list.Add(l);
                }
            }
            catch { }
            return list;
        }

        public static void Save(List<RecipeLine> lines)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            var outp = new List<string> { "# BG&E save editor: what \"Give Flight Stabilizer\" changes. kind<TAB>path<TAB>i|f<TAB>before<TAB>after" };
            foreach (var l in lines)
                outp.Add(l.Kind + "\t" + l.Path + "\t" + (l.IsFloat ? "f" : "i") + "\t" +
                         (l.IsFloat ? l.BeforeF.ToString("R", ci) : l.Before.ToString(ci)) + "\t" +
                         (l.IsFloat ? l.AfterF.ToString("R", ci) : l.After.ToString(ci)));
            File.WriteAllLines(FilePath, outp);
        }

        // ---- learning from two saves ----
        static readonly string[] NoisePrefixes =
        {
            "Header_", "PhotoHeader_", "Photo_Buffer",
            "Ai_Buffer/Perso_ID_pos", "Ai_Buffer/Perso_ID_sight", "Ai_Buffer/Perso_ID_Energie_courante",
            "Ai_Buffer/Perso_ID_status", "Ai_Buffer/Perso_ID_world_ID", "Ai_Buffer/Perso_ID_action", "Ai_Buffer/Perso_ID_passengers_list",
            "Ai_Buffer/Planetes_", "Ai_Buffer/world_", "Ai_Buffer/f_TempsDeJeuTotal", "Ai_Buffer/ai_TimeProgress",
            "Ai_Buffer/deguisement_", "Ai_Buffer/Special_vectors", "Ai_Buffer/i_Nb_Perles", "Ai_Buffer/objet_inventaire/8/45",
            "Ai_Buffer/f_sally_fric", "Ai_Buffer/i_CurrentMainActivity", "Ai_Buffer/tmp_save_pour_pas_killer_les_",
        };

        public static bool IsNoise(string path) { return NoisePrefixes.Any(p => path.StartsWith(p)); }

        public static List<RecipeLine> Diff(CNode before, CNode after)
        {
            var outp = new List<RecipeLine>();
            Walk(before, after, "", outp);
            return outp;
        }

        static void Walk(CNode a, CNode b, string path, List<RecipeLine> outp)
        {
            if (a == null || b == null) return;
            if (a.Type == CType.Map && b.Type == CType.Map)
            {
                foreach (var kv in a.Pairs)
                {
                    if (kv.Key.Type != CType.Text) continue;
                    Walk(kv.Value, b.Get(kv.Key.Text), path == "" ? kv.Key.Text : path + "/" + kv.Key.Text, outp);
                }
                return;
            }
            if (a.Type == CType.Array && b.Type == CType.Array)
            {
                int n = Math.Min(a.Items.Count, b.Items.Count);
                for (int i = 0; i < n; i++) Walk(a.Items[i], b.Items[i], path + "/" + i, outp);
                return;
            }
            if ((a.IsInt || a.IsFloat) && (b.IsInt || b.IsFloat))
            {
                bool flt = a.IsFloat || b.IsFloat;
                if (flt ? a.AsDouble == b.AsDouble : a.AsLong == b.AsLong) return;
                var l = new RecipeLine { Path = path, IsFloat = flt, Before = a.AsLong, After = b.AsLong, BeforeF = a.AsDouble, AfterF = b.AsDouble };
                var leafParent = path.Contains("/") ? path.Substring(0, path.LastIndexOf('/')) : "";
                var parentName = leafParent.Contains("/") ? leafParent.Substring(leafParent.LastIndexOf('/') + 1) : leafParent;
                if (path.StartsWith("Ai_Buffer/objet_inventaire/") && !flt && l.After > l.Before) l.Kind = RecipeKind.Count;
                else if (!flt && (parentName.IndexOf("flag", StringComparison.OrdinalIgnoreCase) >= 0 || path.EndsWith("possessionflags", StringComparison.OrdinalIgnoreCase)))
                    l.Kind = RecipeKind.Bits;
                else l.Kind = RecipeKind.Set;
                outp.Add(l);
            }
        }

        // ---- applying ----
        public static string Apply(CNode root, List<RecipeLine> recipe, long count, bool raiseCapacity)
        {
            int changed = 0, missing = 0;
            foreach (var l in recipe)
            {
                var n = root.Path(l.Path);
                if (n == null || !(n.IsInt || n.IsFloat)) { missing++; continue; }
                switch (l.Kind)
                {
                    case RecipeKind.Count:
                        n.SetLong(count);
                        if (raiseCapacity)
                        {
                            // Ai_Buffer/objet_inventaire/<row>/<slot> -> capacity Ai_Buffer/Perso_ID_inventaire_max/<row>
                            var parts = l.Path.Split(new[] { '/' });
                            if (parts.Length == 4)
                            {
                                var cap = root.Path("Ai_Buffer/Perso_ID_inventaire_max/" + parts[2]);
                                if (cap != null && cap.AsLong < count) cap.SetLong(count);
                            }
                        }
                        break;
                    case RecipeKind.Bits:
                        {
                            long added = l.After & ~l.Before, removed = l.Before & ~l.After;
                            long v = (n.AsLong | added) & ~removed;
                            // keep 32-bit signed values signed, as the game stores them
                            if (n.Type == CType.NInt || l.After < 0 || l.Before < 0) v = (int)(uint)(v & 0xffffffffL);
                            n.SetLong(v);
                            break;
                        }
                    case RecipeKind.Set:
                        if (l.IsFloat) n.SetDouble(l.AfterF);
                        else if (l.After > l.Before) n.SetLong(Math.Max(n.AsLong, l.After));
                        else n.SetLong(l.After);
                        break;
                }
                changed++;
            }
            return changed + " field(s) written" + (missing > 0 ? ", " + missing + " not found in this save" : "");
        }

        public static string Describe(RecipeLine l)
        {
            switch (l.Kind)
            {
                case RecipeKind.Count: return "set to the amount you choose";
                case RecipeKind.Bits: return "turn on/off the flag bits that changed";
                default: return l.IsFloat ? "set to " + l.AfterF : (l.After > l.Before ? "at least " + l.After : "set to " + l.After);
            }
        }
    }

    /// <summary>One-time setup: learn the stabilizer from a before/after pair, or enter the slot by hand.</summary>
    public class StabilizerSetupForm : Form
    {
        TextBox beforeBox, afterBox;
        DataGridView grid;
        ComboBox rowCombo;
        NumericUpDown slotNum;
        RadioButton rbDiff, rbManual;
        List<RecipeLine> found = new List<RecipeLine>();
        public List<RecipeLine> Result;

        public StabilizerSetupForm(string folder)
        {
            Text = "Set up \"Give Flight Stabilizer\"";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            Size = new Size(820, 620);
            MinimumSize = new Size(640, 480);
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(root);

            root.Controls.Add(new Label
            {
                AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(3, 0, 3, 8),
                Text = "The game never documented which inventory slot is the Flight Stabilizer, so the editor learns it once from your own saves. " +
                       "Back up a save, buy one Flight Stabilizer at the Mammago Garage, save again in a different slot, then pick both files below. " +
                       "The setup is remembered for next time."
            });

            rbDiff = new RadioButton { Text = "Learn from two saves (recommended)", AutoSize = true, Checked = true, Font = new Font(Font, FontStyle.Bold) };
            root.Controls.Add(rbDiff);

            var files = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(20, 0, 3, 0) };
            files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            files.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            beforeBox = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            afterBox = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right };
            AddFileRow(files, 0, "Save BEFORE buying:", beforeBox, folder);
            AddFileRow(files, 1, "Save AFTER buying:", afterBox, folder);
            var compare = new Button { Text = "Compare", AutoSize = true };
            compare.Click += (s, e) => Compare();
            files.Controls.Add(compare, 2, 2);
            root.Controls.Add(files);

            grid = new DataGridView
            {
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom, Height = 220,
                AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window, Margin = new Padding(20, 4, 3, 8)
            };
            grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Use", FillWeight = 7 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Field that changed", ReadOnly = true, FillWeight = 40 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Before", ReadOnly = true, FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "After", ReadOnly = true, FillWeight = 13 });
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "What the button does", ReadOnly = true, FillWeight = 27 });
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(grid);

            rbManual = new RadioButton { Text = "I already know the inventory slot", AutoSize = true, Font = new Font(Font, FontStyle.Bold) };
            root.Controls.Add(rbManual);
            var man = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(20, 0, 3, 8) };
            man.Controls.Add(new Label { Text = "Inventory row:", AutoSize = true, Margin = new Padding(3, 7, 3, 3) });
            rowCombo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
            for (int i = 0; i < 12; i++) rowCombo.Items.Add(i == 0 ? "0 (vehicle?)" : i == 1 ? "1 (Beluga?)" : i == 8 ? "8 (Jade)" : i == 9 ? "9 (Pey'j)" : i == 10 ? "10 (Double H)" : i.ToString());
            rowCombo.SelectedIndex = 1;
            man.Controls.Add(rowCombo);
            man.Controls.Add(new Label { Text = "Slot:", AutoSize = true, Margin = new Padding(12, 7, 3, 3) });
            slotNum = new NumericUpDown { Minimum = 0, Maximum = 79, Width = 70 };
            man.Controls.Add(slotNum);
            root.Controls.Add(man);
            rowCombo.Enter += (s, e) => rbManual.Checked = true;
            slotNum.Enter += (s, e) => rbManual.Checked = true;

            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Anchor = AnchorStyles.Right };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var ok = new Button { Text = "Save setup", AutoSize = true };
            ok.Click += (s, e) => Finish();
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok);
            root.Controls.Add(buttons);
            AcceptButton = ok; CancelButton = cancel;

            // show the existing setup, if any
            var existing = StabilizerRecipe.Load();
            if (existing.Count > 0) { found = existing; FillGrid(existing, true); }
        }

        void AddFileRow(TableLayoutPanel t, int row, string label, TextBox box, string folder)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(3, 7, 3, 3) }, 0, row);
            t.Controls.Add(box, 1, row);
            var b = new Button { Text = "Browse...", AutoSize = true };
            b.Click += (s, e) =>
            {
                using (var dlg = new OpenFileDialog { Filter = "BG&E saves (*.sav;*.bak)|*.sav;*.bak|All files (*.*)|*.*", InitialDirectory = folder ?? "" })
                    if (dlg.ShowDialog(this) == DialogResult.OK) { box.Text = dlg.FileName; rbDiff.Checked = true; }
            };
            t.Controls.Add(b, 2, row);
        }

        void Compare()
        {
            rbDiff.Checked = true;
            try
            {
                var a = SaveFile.Load(beforeBox.Text.Trim());
                var b = SaveFile.Load(afterBox.Text.Trim());
                if (!a.IsSlot || !b.IsSlot) { Msg("Pick two game slot files (slot0–slot4), not global.sav."); return; }
                found = StabilizerRecipe.Diff(a.Root, b.Root);
                FillGrid(found, false);
                if (!found.Any(l => l.Kind == RecipeKind.Count))
                    Msg("No inventory item went up between these two saves. Make sure the first save is from before buying the Flight Stabilizer and the second from after (and that the files aren't swapped).");
            }
            catch (Exception ex) { Msg("Couldn't compare the saves:\r\n" + ex.Message); }
        }

        void FillGrid(List<RecipeLine> lines, bool allChecked)
        {
            grid.Rows.Clear();
            foreach (var l in lines)
            {
                bool use = allChecked || !StabilizerRecipe.IsNoise(l.Path);
                int i = grid.Rows.Add(use, l.Path,
                    l.IsFloat ? l.BeforeF.ToString() : l.Before.ToString(),
                    l.IsFloat ? l.AfterF.ToString() : l.After.ToString(),
                    StabilizerRecipe.Describe(l));
                grid.Rows[i].Tag = l;
                if (l.Kind == RecipeKind.Count) grid.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(232, 244, 253);
            }
        }

        void Finish()
        {
            List<RecipeLine> recipe;
            if (rbManual.Checked)
            {
                recipe = new List<RecipeLine> { new RecipeLine { Kind = RecipeKind.Count, Path = "Ai_Buffer/objet_inventaire/" + rowCombo.SelectedIndex + "/" + (int)slotNum.Value, Before = 0, After = 1 } };
            }
            else
            {
                recipe = new List<RecipeLine>();
                foreach (DataGridViewRow r in grid.Rows)
                    if (r.Cells[0].Value is bool && (bool)r.Cells[0].Value) recipe.Add((RecipeLine)r.Tag);
                if (recipe.Count == 0) { Msg("Compare two saves first, or choose \"I already know the inventory slot\"."); return; }
                if (!recipe.Any(l => l.Kind == RecipeKind.Count))
                {
                    if (MessageBox.Show(this, "None of the ticked fields is an inventory count, so the amount you choose won't be used. Save this setup anyway?",
                        Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                }
            }
            try { StabilizerRecipe.Save(recipe); }
            catch (Exception ex) { Msg("Couldn't save the setup:\r\n" + ex.Message); return; }
            Result = recipe;
            DialogResult = DialogResult.OK;
        }

        void Msg(string m) { MessageBox.Show(this, m, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }

    /// <summary>Asks how many stabilizers to give.</summary>
    public class GiveStabilizerForm : Form
    {
        public NumericUpDown Amount;
        public CheckBox RaiseCap;
        public bool Reconfigure;

        public GiveStabilizerForm(List<RecipeLine> recipe, CNode root)
        {
            Text = "Give Flight Stabilizer";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
            Controls.Add(t);
            var counts = recipe.Where(l => l.Kind == RecipeKind.Count).ToList();
            long current = 0;
            foreach (var l in counts) { var n = root.Path(l.Path); if (n != null) current = Math.Max(current, n.AsLong); }

            t.Controls.Add(new Label { Text = "How many?", AutoSize = true, Margin = new Padding(3, 7, 3, 3) }, 0, 0);
            Amount = new NumericUpDown { Minimum = 0, Maximum = int.MaxValue, Width = 150, ThousandsSeparator = true, Value = Math.Max(1, Math.Min(int.MaxValue, current + 1)) };
            t.Controls.Add(Amount, 1, 0);
            var quick = new FlowLayoutPanel { AutoSize = true };
            foreach (var v in new long[] { 1, 2, 99, 999, int.MaxValue })
            {
                var b = new Button { Text = v == int.MaxValue ? "Max (2,147,483,647)" : v.ToString(), AutoSize = true };
                long vv = v; b.Click += (s, e) => Amount.Value = vv;
                quick.Controls.Add(b);
            }
            t.Controls.Add(quick, 1, 1);
            RaiseCap = new CheckBox { Text = "Raise that inventory's capacity so the amount isn't capped", AutoSize = true, Checked = true };
            t.Controls.Add(RaiseCap, 1, 2);
            var info = new Label
            {
                AutoSize = true, MaximumSize = new Size(440, 0), ForeColor = SystemColors.GrayText, Margin = new Padding(3, 8, 3, 8),
                Text = "Currently in this save: " + current.ToString("N0") + ".\r\nWrites " + recipe.Count + " field(s): " +
                       string.Join(", ", recipe.Take(4).Select(l => l.Path.Replace("Ai_Buffer/", ""))) + (recipe.Count > 4 ? ", …" : "") +
                       (counts.Count == 0 ? "\r\nThe setup has no inventory count, so the amount isn't used." : "")
            };
            t.Controls.Add(info, 1, 3);
            var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Anchor = AnchorStyles.Right };
            var ok = new Button { Text = "Give", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, AutoSize = true };
            var redo = new Button { Text = "Change setup...", AutoSize = true };
            redo.Click += (s, e) => { Reconfigure = true; DialogResult = DialogResult.Retry; };
            buttons.Controls.Add(cancel); buttons.Controls.Add(ok); buttons.Controls.Add(redo);
            t.Controls.Add(buttons, 1, 4);
            AcceptButton = ok; CancelButton = cancel;
        }
    }
}
