using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace BgeSaveEditor
{
    class QuickField
    {
        public string Category, Label, Note;
        public string[] Paths;   // first is shown; all are written
        public QuickField(string cat, string label, string note, params string[] paths) { Category = cat; Label = label; Note = note; Paths = paths; }
    }

    public class MainForm : Form
    {
        const string AppTitle = "BG&E 20th Anniversary Save Editor";
        const int JADE = 8, PEYJ = 9, DOUBLEH = 10;

        static readonly QuickField[] Quick =
        {
            new QuickField("Resources", "Units (money)", "Jade's credits", "Ai_Buffer/f_sally_fric"),
            new QuickField("Resources", "Pearls (in inventory)", "Also updates Jade's inventory pearl slot", "Ai_Buffer/i_Nb_Perles", "Ai_Buffer/objet_inventaire/8/45"),
            new QuickField("Resources", "Pearls collected (all time)", "Out of 88", "Ai_Buffer/i_Nb_CollectedPerles"),
            new QuickField("Jade", "Health", "Current health", "Ai_Buffer/Perso_ID_Energie_courante/8"),
            new QuickField("Jade", "Max health", "", "Ai_Buffer/Perso_ID_Energie_max/8"),
            new QuickField("Jade", "Inventory capacity", "Max stack size", "Ai_Buffer/Perso_ID_inventaire_max/8"),
            new QuickField("Pey'j", "Health", "", "Ai_Buffer/Perso_ID_Energie_courante/9"),
            new QuickField("Pey'j", "Max health", "", "Ai_Buffer/Perso_ID_Energie_max/9"),
            new QuickField("Pey'j", "Inventory capacity", "", "Ai_Buffer/Perso_ID_inventaire_max/9"),
            new QuickField("Double H", "Health", "", "Ai_Buffer/Perso_ID_Energie_courante/10"),
            new QuickField("Double H", "Max health", "", "Ai_Buffer/Perso_ID_Energie_max/10"),
            new QuickField("Double H", "Inventory capacity", "", "Ai_Buffer/Perso_ID_inventaire_max/10"),
            new QuickField("Progress", "Vehicle upgrades", "Number of hovercraft/Beluga upgrades bought", "Ai_Buffer/vehicleUpgradeCount"),
            new QuickField("Progress", "MDisk ownership flags", "Bitmask, one bit per MDisk", "Ai_Buffer/mdisk_possessionflags"),
            new QuickField("Progress", "Published reports", "", "Ai_Buffer/publishedReportNumber"),
            new QuickField("Progress", "Mails received", "", "Ai_Buffer/i_NbMails"),
            new QuickField("Progress", "Door codes known", "", "Ai_Buffer/i_num_codes"),
            new QuickField("Progress", "Gadget count", "", "Ai_Buffer/jadeGadgetCount"),
            new QuickField("Progress", "Current day", "In-game day counter", "Ai_Buffer/Planetes_CurDay"),
            new QuickField("Progress", "Total play time (seconds)", "Also updates the time shown on the load screen", "Ai_Buffer/f_TempsDeJeuTotal", "Header_TotalTime"),
            new QuickField("Stats", "Soldiers defeated", "", "Ai_Buffer/i_Nb_Killed_Soldiers"),
            new QuickField("Stats", "Speeding fines", "", "Ai_Buffer/i_num_amendes"),
            new QuickField("Stats", "Hyllis attacks", "", "Ai_Buffer/i_Hyllis_Attaques"),
            new QuickField("Stats", "Death count (load screen)", "", "Header_DeathNumber"),
            new QuickField("Mini-games", "Palet wins", "", "Ai_Buffer/i_PALET_NbWin"),
            new QuickField("Mini-games", "Palet games played", "", "Ai_Buffer/i_PALET_NbGames"),
            new QuickField("Mini-games", "Palet training level", "", "Ai_Buffer/i_PALET_TrainingLevel"),
            new QuickField("Mini-games", "Racing champion rank", "", "Ai_Buffer/i_racing_champion"),
            new QuickField("Mini-games", "Bounty hunter rank", "", "Ai_Buffer/i_bounty_hunter"),
        };

        // Known inventory columns (rows of objet_inventaire) and slots
        static readonly Dictionary<int, string> CharNames = new Dictionary<int, string> { { JADE, "Jade" }, { PEYJ, "Pey'j" }, { DOUBLEH, "Double H" } };
        static readonly Dictionary<int, string> ItemNames = new Dictionary<int, string> { { 45, "Pearls" } };

        SaveFile save;
        bool dirty;
        string currentFolder;
        bool loadingUi;

        MenuStrip menu;
        ToolStripMenuItem miSave, miSaveAs, miUpdateBak, miBackups;
        ListBox slotList;
        Label folderLabel;
        TabControl tabs;
        TabPage tabQuick, tabInv, tabAll;
        DataGridView quickGrid, invGrid;
        TreeView tree;
        TextBox valueBox, findBox;
        Label pathLabel, typeLabel;
        Button applyBtn;
        StatusStrip status;
        ToolStripStatusLabel statusLabel;
        Label emptyHint;

        public MainForm()
        {
            Text = AppTitle;
            Font = SystemFonts.MessageBoxFont;
            AutoScaleMode = AutoScaleMode.Font;
            Size = new Size(1100, 720);
            MinimumSize = new Size(800, 500);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            BuildUi();
            Load += (s, e) => AutoOpenFolder();
            FormClosing += (s, e) => { if (!ConfirmDiscard()) e.Cancel = true; };
        }

        // ---------------- UI construction ----------------
        void BuildUi()
        {
            menu = new MenuStrip();
            var file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add(new ToolStripMenuItem("Open save &folder...", null, (s, e) => PickFolder()));
            file.DropDownItems.Add(new ToolStripMenuItem("&Open file...", null, (s, e) => PickFile()) { ShortcutKeys = Keys.Control | Keys.O });
            file.DropDownItems.Add(new ToolStripSeparator());
            miSave = new ToolStripMenuItem("&Save", null, (s, e) => DoSave(null)) { ShortcutKeys = Keys.Control | Keys.S, Enabled = false };
            miSaveAs = new ToolStripMenuItem("Save &as...", null, (s, e) => SaveAs()) { Enabled = false };
            file.DropDownItems.Add(miSave);
            file.DropDownItems.Add(miSaveAs);
            file.DropDownItems.Add(new ToolStripSeparator());
            miUpdateBak = new ToolStripMenuItem("Also update the matching .bak file") { CheckOnClick = true, Checked = true };
            file.DropDownItems.Add(miUpdateBak);
            miBackups = new ToolStripMenuItem("Open backups folder", null, (s, e) => OpenBackups());
            file.DropDownItems.Add(miBackups);
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (s, e) => Close()));
            var tools = new ToolStripMenuItem("&Tools");
            tools.DropDownItems.Add(new ToolStripMenuItem("Refill health (Jade, Pey'j, Double H)", null, (s, e) => RefillHealth()));
            tools.DropDownItems.Add(new ToolStripMenuItem("Max out Units (999,999,999)", null, (s, e) => SetQuick("Ai_Buffer/f_sally_fric", 999999999)));
            tools.DropDownItems.Add(new ToolStripMenuItem("Own all MDisks", null, (s, e) => AllMdisks()));
            tools.DropDownItems.Add(new ToolStripSeparator());
            tools.DropDownItems.Add(new ToolStripMenuItem("Give Flight Stabilizer...", null, (s, e) => GiveStabilizer()) { ShortcutKeys = Keys.Control | Keys.G });
            tools.DropDownItems.Add(new ToolStripMenuItem("Set up Flight Stabilizer...", null, (s, e) => SetupStabilizer()));
            var help = new ToolStripMenuItem("&Help");
            help.DropDownItems.Add(new ToolStripMenuItem("&About", null, (s, e) => ShowAbout()));
            menu.Items.Add(file); menu.Items.Add(tools); menu.Items.Add(help);

            status = new StatusStrip();
            statusLabel = new ToolStripStatusLabel("Open your save folder to begin.") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            status.Items.Add(statusLabel);

            var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };
            // Left: slots
            var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(6) };
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            left.Controls.Add(new Label { Text = "Save files", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(0, 0, 0, 4) });
            slotList = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed };
            slotList.ItemHeight = (int)(Font.Height * 2.6);
            slotList.DrawItem += SlotList_DrawItem;
            slotList.SelectedIndexChanged += SlotList_SelectedIndexChanged;
            left.Controls.Add(slotList);
            var openBtn = new Button { Text = "Choose folder...", AutoSize = true, Dock = DockStyle.Top };
            openBtn.Click += (s, e) => PickFolder();
            folderLabel = new Label { UseMnemonic = false, AutoSize = false, Dock = DockStyle.Top, Height = Font.Height * 3, ForeColor = SystemColors.GrayText, Text = "" };
            var leftBottom = new Panel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
            leftBottom.Controls.Add(folderLabel);
            leftBottom.Controls.Add(openBtn);
            left.Controls.Add(leftBottom);
            split.Panel1.Controls.Add(left);

            // Right: tabs
            tabs = new TabControl { Dock = DockStyle.Fill };
            tabQuick = new TabPage("Quick edit");
            tabInv = new TabPage("Inventory");
            tabAll = new TabPage("All fields");
            tabs.TabPages.AddRange(new[] { tabQuick, tabInv, tabAll });
            BuildQuickTab();
            BuildInvTab();
            BuildAllTab();
            emptyHint = new Label
            {
                UseMnemonic = false,
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = SystemColors.GrayText,
                Text = "Pick a save slot on the left.\r\n\r\nSaves are normally in:\r\n%USERPROFILE%\\Saved Games\\Beyond Good & Evil - 20th Anniversary Edition"
            };
            split.Panel2.Controls.Add(tabs);
            split.Panel2.Controls.Add(emptyHint);
            tabs.Visible = false;

            Controls.Add(split);
            Controls.Add(status);
            Controls.Add(menu);
            MainMenuStrip = menu;
            split.SplitterDistance = (int)(Font.Height * 19);
        }

        static DataGridView NewGrid()
        {
            var g = new DataGridView
            {
                Dock = DockStyle.Fill, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.CellSelect, MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None, EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2,
            };
            g.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            g.DataError += (s, e) => { e.ThrowException = false; };
            return g;
        }

        void BuildQuickTab()
        {
            quickGrid = NewGrid();
            quickGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "cat", HeaderText = "Group", ReadOnly = true, FillWeight = 14 });
            quickGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "label", HeaderText = "Field", ReadOnly = true, FillWeight = 26 });
            quickGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "value", HeaderText = "Value", FillWeight = 20 });
            quickGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "note", HeaderText = "Notes", ReadOnly = true, FillWeight = 40 });
            quickGrid.Columns["value"].DefaultCellStyle.BackColor = Color.FromArgb(255, 253, 231);
            quickGrid.Columns["value"].DefaultCellStyle.Font = new Font(Font, FontStyle.Bold);
            quickGrid.CellValidating += QuickGrid_CellValidating;
            quickGrid.CellEndEdit += (s, e) => quickGrid.Rows[e.RowIndex].ErrorText = "";
            quickGrid.CellClick += (s, e) => { if (e.RowIndex >= 0 && e.ColumnIndex != 2 && !quickGrid.Rows[e.RowIndex].Cells[2].ReadOnly) quickGrid.CurrentCell = quickGrid.Rows[e.RowIndex].Cells[2]; };
            var hint = new Label { Dock = DockStyle.Top, AutoSize = false, Height = Font.Height * 2 + 6, Padding = new Padding(6, 6, 6, 0), ForeColor = SystemColors.GrayText,
                Text = "Click a value, type a new number and press Enter. Changes are kept in memory until you press Ctrl+S. Everything else in the save is under \"All fields\"." };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4, 4, 4, 0) };
            var giveBtn = new Button { Text = "Give Flight Stabilizer...", AutoSize = true, Font = new Font(Font, FontStyle.Bold) };
            giveBtn.Click += (s, e) => GiveStabilizer();
            var healBtn = new Button { Text = "Refill health", AutoSize = true };
            healBtn.Click += (s, e) => RefillHealth();
            actions.Controls.Add(giveBtn);
            actions.Controls.Add(healBtn);
            tabQuick.Controls.Add(quickGrid);
            tabQuick.Controls.Add(hint);
            tabQuick.Controls.Add(actions);
        }

        void BuildInvTab()
        {
            invGrid = NewGrid();
            invGrid.CellValidating += InvGrid_CellValidating;
            var hint = new Label { Dock = DockStyle.Top, AutoSize = false, Height = Font.Height * 4 + 10, Padding = new Padding(6, 6, 6, 0), ForeColor = SystemColors.GrayText,
                Text = "Item counts per character (objet_inventaire). Ubisoft never documented the slot numbers, so only Pearls (slot 45) is named. " +
                       "A value of 1 usually means \"owns this item\"; larger values are stack counts such as consumables. Rows with anything in them are highlighted." };
            tabInv.Controls.Add(invGrid);
            tabInv.Controls.Add(hint);
        }

        void BuildAllTab()
        {
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical };
            var leftPanel = new Panel { Dock = DockStyle.Fill };
            tree = new TreeView { Dock = DockStyle.Fill, HideSelection = false, Font = new Font(FontFamily.GenericMonospace, Font.SizeInPoints) };
            tree.BeforeExpand += Tree_BeforeExpand;
            tree.AfterSelect += Tree_AfterSelect;
            var findPanel = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Padding = new Padding(0, 0, 0, 4) };
            findPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            findPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            findBox = new TextBox { Dock = DockStyle.Fill };
            findBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; FindNext(); } };
            var findBtn = new Button { Text = "Find next", AutoSize = true };
            findBtn.Click += (s, e) => FindNext();
            findPanel.Controls.Add(findBox, 0, 0);
            findPanel.Controls.Add(findBtn, 1, 0);
            leftPanel.Controls.Add(tree);
            leftPanel.Controls.Add(findPanel);
            split.Panel1.Controls.Add(leftPanel);
            split.Panel1.Padding = new Padding(6);

            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(8) };
            right.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            pathLabel = new Label { AutoSize = true, Font = new Font(Font, FontStyle.Bold), Anchor = AnchorStyles.Left | AnchorStyles.Right };
            typeLabel = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 3, 3, 10) };
            valueBox = new TextBox { Anchor = AnchorStyles.Left | AnchorStyles.Right, Enabled = false };
            valueBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; ApplyTreeValue(); } };
            applyBtn = new Button { Text = "Apply", AutoSize = true, Enabled = false, Margin = new Padding(3, 8, 3, 3) };
            applyBtn.Click += (s, e) => ApplyTreeValue();
            var help = new Label { AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 16, 3, 3), Anchor = AnchorStyles.Left | AnchorStyles.Right,
                Text = "Select any number or text in the tree to change it. Values keep their original type (whole numbers stay whole numbers, decimals stay 32-bit floats). " +
                       "Arrays and maps can't be resized, which keeps the save structure valid." };
            right.Controls.Add(pathLabel);
            right.Controls.Add(typeLabel);
            right.Controls.Add(valueBox);
            right.Controls.Add(applyBtn);
            right.Controls.Add(help);
            split.Panel2.Controls.Add(right);
            tabAll.Controls.Add(split);
            bool sized = false;
            split.SizeChanged += (s, e) => { if (!sized && split.Width > 300) { sized = true; split.SplitterDistance = split.Width * 55 / 100; } };
            tabs.SelectedIndexChanged += (s, e) => { if (tabs.SelectedTab == tabAll && split.Width > 300 && split.SplitterDistance < split.Width / 3) split.SplitterDistance = split.Width * 55 / 100; };
        }

        // ---------------- Folder / file handling ----------------
        static string DefaultSaveFolder()
        {
            var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var candidates = new[]
            {
                Path.Combine(profile, "Saved Games", "Beyond Good & Evil - 20th Anniversary Edition"),
                Path.Combine(profile, "Saved Games", "Beyond Good & Evil - 20th Anniversary"),
                Path.Combine(profile, "Saved Games", "Beyond Good and Evil - 20th Anniversary Edition"),
            };
            foreach (var c in candidates) if (Directory.Exists(c)) return c;
            var sg = Path.Combine(profile, "Saved Games");
            if (Directory.Exists(sg))
            {
                try
                {
                    var hit = Directory.GetDirectories(sg).FirstOrDefault(d => Path.GetFileName(d).IndexOf("Beyond Good", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (hit != null) return hit;
                }
                catch { }
            }
            return null;
        }

        void AutoOpenFolder()
        {
            var args = Environment.GetCommandLineArgs();
            if (args.Length > 1 && File.Exists(args[1])) { OpenFolder(Path.GetDirectoryName(Path.GetFullPath(args[1])), args[1]); return; }
            if (args.Length > 1 && Directory.Exists(args[1])) { OpenFolder(args[1], null); return; }
            var f = DefaultSaveFolder();
            if (f != null) OpenFolder(f, null);
            else SetStatus("Couldn't find the game's save folder automatically. Use File > Open save folder.");
        }

        void PickFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Select the Beyond Good & Evil 20th Anniversary save folder (contains slot0.sav ...)";
                var def = currentFolder ?? DefaultSaveFolder();
                if (def != null) dlg.SelectedPath = def;
                if (dlg.ShowDialog(this) == DialogResult.OK) OpenFolder(dlg.SelectedPath, null);
            }
        }

        void PickFile()
        {
            using (var dlg = new OpenFileDialog())
            {
                dlg.Filter = "BG&E saves (*.sav;*.bak)|*.sav;*.bak|All files (*.*)|*.*";
                dlg.InitialDirectory = currentFolder ?? DefaultSaveFolder() ?? "";
                if (dlg.ShowDialog(this) == DialogResult.OK) OpenFolder(Path.GetDirectoryName(dlg.FileName), dlg.FileName);
            }
        }

        class SlotEntry
        {
            public string Path, Title, Detail; public bool Error;
            public override string ToString() { return Title; }
        }

        void OpenFolder(string folder, string selectFile)
        {
            if (!ConfirmDiscard()) return;
            currentFolder = folder;
            folderLabel.Text = folder;
            var files = new List<string>();
            try { files = Directory.GetFiles(folder, "*.sav").OrderBy(SortKey).ToList(); } catch (Exception ex) { Error("Can't read folder:\r\n" + ex.Message); }
            if (selectFile != null && !files.Any(f => string.Equals(f, Path.GetFullPath(selectFile), StringComparison.OrdinalIgnoreCase)))
                files.Add(Path.GetFullPath(selectFile));
            loadingUi = true;
            slotList.Items.Clear();
            foreach (var f in files) slotList.Items.Add(Describe(f));
            loadingUi = false;
            save = null; dirty = false; ShowEditor(false); UpdateTitle();
            SetStatus(files.Count == 0 ? "No .sav files in this folder." : files.Count + " save file(s) found. Pick one on the left.");
            if (selectFile != null)
            {
                for (int i = 0; i < slotList.Items.Count; i++)
                    if (string.Equals(((SlotEntry)slotList.Items[i]).Path, Path.GetFullPath(selectFile), StringComparison.OrdinalIgnoreCase)) slotList.SelectedIndex = i;
            }
        }

        static string SortKey(string f)
        {
            var n = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
            return (n.StartsWith("slot") ? "0" : "1") + n;
        }

        static SlotEntry Describe(string path)
        {
            var e = new SlotEntry { Path = path };
            var name = Path.GetFileName(path);
            var baseName = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
            int n;
            if (baseName.StartsWith("slot") && int.TryParse(baseName.Substring(4), out n)) e.Title = "Slot " + (n + 1) + "   (" + name + ")";
            else if (baseName == "global") e.Title = "Global settings   (" + name + ")";
            else e.Title = name;
            try
            {
                var sf = SaveFile.Load(path);
                if (sf.IsSlot)
                {
                    var r = sf.Root;
                    long t = r.Get("Header_TotalTime").AsLong;
                    string when = "";
                    try { when = new DateTime((int)r.Get("Header_Year").AsLong, (int)r.Get("Header_month").AsLong, (int)r.Get("Header_day").AsLong, (int)r.Get("Header_Hour").AsLong, (int)r.Get("Header_Min").AsLong, 0).ToString("yyyy-MM-dd HH:mm"); } catch { }
                    var money = sf.Root.Path("Ai_Buffer/f_sally_fric");
                    e.Detail = string.Format("{0}h{1:00}m played  ·  {2} Units  ·  {3}", t / 3600, (t / 60) % 60, money == null ? "?" : money.AsLong.ToString("N0"), when);
                }
                else e.Detail = "Options, volume, unlocked skins";
            }
            catch (Exception ex) { e.Detail = "Can't read: " + ex.Message; e.Error = true; }
            return e;
        }

        void SlotList_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var it = (SlotEntry)slotList.Items[e.Index];
            e.DrawBackground();
            bool sel = (e.State & DrawItemState.Selected) != 0;
            var fg = sel ? SystemColors.HighlightText : SystemColors.ControlText;
            var fg2 = sel ? SystemColors.HighlightText : (it.Error ? Color.Firebrick : SystemColors.GrayText);
            var r = e.Bounds; r.Inflate(-4, -3);
            using (var bold = new Font(Font, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, it.Title, bold, new Rectangle(r.X, r.Y, r.Width, Font.Height + 2), fg, TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, it.Detail ?? "", Font, new Rectangle(r.X, r.Y + Font.Height + 3, r.Width, Font.Height + 2), fg2, TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
            e.DrawFocusRectangle();
        }

        int lastSlotIndex = -1;
        void SlotList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (loadingUi || slotList.SelectedIndex < 0 || slotList.SelectedIndex == lastSlotIndex) return;
            if (!ConfirmDiscard()) { loadingUi = true; slotList.SelectedIndex = lastSlotIndex; loadingUi = false; return; }
            lastSlotIndex = slotList.SelectedIndex;
            LoadSave(((SlotEntry)slotList.SelectedItem).Path);
        }

        void LoadSave(string path)
        {
            try
            {
                Cursor = Cursors.WaitCursor;
                save = SaveFile.Load(path);
                dirty = false;
                PopulateAll();
                ShowEditor(true);
                SetStatus("Loaded " + path);
            }
            catch (Exception ex)
            {
                save = null; ShowEditor(false);
                Error("Couldn't open " + Path.GetFileName(path) + ":\r\n\r\n" + ex.Message);
            }
            finally { Cursor = Cursors.Default; UpdateTitle(); }
        }

        void ShowEditor(bool on)
        {
            tabs.Visible = on; emptyHint.Visible = !on;
            miSave.Enabled = miSaveAs.Enabled = on;
        }

        void PopulateAll()
        {
            PopulateQuick();
            PopulateInventory();
            PopulateTree();
            bool slot = save.IsSlot;
            if (!slot && tabs.TabPages.Contains(tabQuick)) { tabs.TabPages.Remove(tabQuick); tabs.TabPages.Remove(tabInv); }
            if (slot && !tabs.TabPages.Contains(tabQuick)) { tabs.TabPages.Insert(0, tabQuick); tabs.TabPages.Insert(1, tabInv); }
            if (!slot) { tree.Nodes[0].Expand(); if (tree.Nodes[0].Nodes.Count > 0) tree.Nodes[0].Nodes[0].Expand(); }
        }

        // ---------------- Quick edit ----------------
        void PopulateQuick()
        {
            quickGrid.Rows.Clear();
            if (!save.IsSlot) return;
            string lastCat = null;
            foreach (var q in Quick)
            {
                var node = save.Root.Path(q.Paths[0]);
                int i = quickGrid.Rows.Add(q.Category == lastCat ? "" : q.Category, q.Label, node == null ? "(not in this save)" : node.ValueString(), q.Note);
                var row = quickGrid.Rows[i];
                row.Tag = q;
                if (node == null || !node.IsScalar) { row.Cells[2].ReadOnly = true; row.DefaultCellStyle.ForeColor = SystemColors.GrayText; }
                if (q.Category != lastCat && i > 0) row.DividerHeight = 0;
                lastCat = q.Category;
            }
            foreach (DataGridViewRow r in quickGrid.Rows) r.Cells[0].Style.Font = new Font(Font, FontStyle.Bold);
        }

        void QuickGrid_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (e.ColumnIndex != 2 || save == null || !quickGrid.IsCurrentCellInEditMode) return;
            var q = (QuickField)quickGrid.Rows[e.RowIndex].Tag;
            var node = save.Root.Path(q.Paths[0]);
            if (node == null) return;
            string text = Convert.ToString(e.FormattedValue);
            if (text == node.ValueString()) return;
            string err = SetNumberText(node, text);
            if (err != null) { quickGrid.Rows[e.RowIndex].ErrorText = err; e.Cancel = true; MessageBox.Show(this, err, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            for (int i = 1; i < q.Paths.Length; i++)
            {
                var extra = save.Root.Path(q.Paths[i]);
                if (extra != null && extra.IsScalar) extra.SetDouble(node.AsDouble);
            }
            MarkDirty();
            BeginInvoke(new Action(() => { quickGrid.Rows[e.RowIndex].Cells[2].Value = node.ValueString(); RefreshAfterExternalEdit(skipQuick: true); }));
        }

        static string SetNumberText(CNode node, string text)
        {
            text = (text ?? "").Trim().Replace(" ", "").Replace("\u00a0", "");
            if (node.IsInt) text = text.Replace(",", "");
            return node.TrySetFromString(text);
        }

        void SetQuick(string path, double value)
        {
            if (!RequireSlot()) return;
            var n = save.Root.Path(path);
            if (n == null) { Error("This save has no " + path + " field."); return; }
            n.SetDouble(value);
            MarkDirty(); RefreshAfterExternalEdit();
            SetStatus("Set " + path + " = " + n.ValueString() + "  (not saved yet — press Ctrl+S)");
        }

        void RefillHealth()
        {
            if (!RequireSlot()) return;
            foreach (int c in new[] { JADE, PEYJ, DOUBLEH })
            {
                var cur = save.Root.Path("Ai_Buffer/Perso_ID_Energie_courante/" + c);
                var max = save.Root.Path("Ai_Buffer/Perso_ID_Energie_max/" + c);
                if (cur != null && max != null) cur.SetDouble(max.AsDouble);
            }
            MarkDirty(); RefreshAfterExternalEdit();
            SetStatus("Health refilled for Jade, Pey'j and Double H  (not saved yet — press Ctrl+S)");
        }

        void AllMdisks()
        {
            if (!RequireSlot()) return;
            var n = save.Root.Path("Ai_Buffer/mdisk_possessionflags");
            if (n == null) { Error("This save has no MDisk field."); return; }
            long v = n.AsLong;
            // Use the highest bit already present to infer how many MDisks exist; fill every bit below it.
            int bits = 0; for (long x = v; x != 0; x >>= 1) bits++;
            bits = Math.Max(bits, 19);
            long all = (1L << bits) - 1;
            var r = MessageBox.Show(this, string.Format("Current flags: {0}  (binary {1})\r\nNew flags: {2}  (binary {3})\r\n\r\nThis marks every MDisk as owned. Continue?",
                v, Convert.ToString(v, 2), all, Convert.ToString(all, 2)), AppTitle, MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            n.SetLong(all);
            MarkDirty(); RefreshAfterExternalEdit();
        }

        List<RecipeLine> SetupStabilizer()
        {
            using (var f = new StabilizerSetupForm(currentFolder))
                if (f.ShowDialog(this) == DialogResult.OK) { SetStatus("Flight Stabilizer setup saved (" + f.Result.Count + " field(s))."); return f.Result; }
            return null;
        }

        void GiveStabilizer()
        {
            if (!RequireSlot()) return;
            var recipe = StabilizerRecipe.Load();
            if (recipe.Count == 0)
            {
                MessageBox.Show(this, "First-time setup: the editor needs to learn which inventory slot is the Flight Stabilizer.\r\n\r\n" +
                    "You'll pick a save from just before buying one at the Mammago Garage and a save from just after. This only has to be done once.",
                    "Give Flight Stabilizer", MessageBoxButtons.OK, MessageBoxIcon.Information);
                recipe = SetupStabilizer();
                if (recipe == null) return;
            }
            while (true)
            {
                using (var f = new GiveStabilizerForm(recipe, save.Root))
                {
                    var r = f.ShowDialog(this);
                    if (r == DialogResult.Retry) { var nr = SetupStabilizer(); if (nr != null) recipe = nr; continue; }
                    if (r != DialogResult.OK) return;
                    var result = StabilizerRecipe.Apply(save.Root, recipe, (long)f.Amount.Value, f.RaiseCap.Checked);
                    MarkDirty(); RefreshAfterExternalEdit();
                    SetStatus("Flight Stabilizer x" + ((long)f.Amount.Value).ToString("N0") + ": " + result + "  (not saved yet — press Ctrl+S)");
                    return;
                }
            }
        }

        bool RequireSlot()
        {
            if (save != null && save.IsSlot) return true;
            Error("Open a game slot (slot0–slot4) first.");
            return false;
        }

        // ---------------- Inventory ----------------
        List<int> invCols = new List<int>();

        void PopulateInventory()
        {
            invGrid.Columns.Clear(); invGrid.Rows.Clear(); invCols.Clear();
            if (!save.IsSlot) return;
            var inv = save.Root.Path("Ai_Buffer/objet_inventaire");
            if (inv == null || inv.Type != CType.Array) return;
            invGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Slot", ReadOnly = true, FillWeight = 8 });
            invGrid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Item", ReadOnly = true, FillWeight = 16 });
            var order = new List<int> { JADE, PEYJ, DOUBLEH };
            for (int c = 0; c < inv.Items.Count; c++) if (!order.Contains(c)) order.Add(c);
            int maxLen = 0;
            foreach (int c in order)
            {
                if (c >= inv.Items.Count || inv.Items[c].Type != CType.Array) continue;
                invCols.Add(c);
                maxLen = Math.Max(maxLen, inv.Items[c].Items.Count);
                string name; CharNames.TryGetValue(c, out name);
                var col = new DataGridViewTextBoxColumn { HeaderText = name ?? ("Row " + c), FillWeight = name != null ? 12 : 6 };
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                if (name != null) col.HeaderCell.Style.Font = new Font(Font, FontStyle.Bold);
                invGrid.Columns.Add(col);
            }
            for (int slot = 0; slot < maxLen; slot++)
            {
                var vals = new object[2 + invCols.Count];
                vals[0] = slot;
                string iname; ItemNames.TryGetValue(slot, out iname);
                vals[1] = iname ?? "";
                bool any = false;
                for (int k = 0; k < invCols.Count; k++)
                {
                    var n = inv.Items[invCols[k]].At(slot);
                    vals[2 + k] = n == null ? "" : n.ValueString();
                    if (n != null && n.AsLong != 0) any = true;
                }
                int ri = invGrid.Rows.Add(vals);
                if (any) invGrid.Rows[ri].DefaultCellStyle.BackColor = Color.FromArgb(232, 244, 253);
            }
        }

        void InvGrid_CellValidating(object sender, DataGridViewCellValidatingEventArgs e)
        {
            if (e.ColumnIndex < 2 || save == null || !invGrid.IsCurrentCellInEditMode) return;
            var node = save.Root.Path("Ai_Buffer/objet_inventaire/" + invCols[e.ColumnIndex - 2] + "/" + e.RowIndex);
            if (node == null) return;
            string text = Convert.ToString(e.FormattedValue);
            if (text == node.ValueString()) return;
            string err = SetNumberText(node, text);
            if (err != null) { e.Cancel = true; MessageBox.Show(this, err, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            // keep the pearl counter in sync with Jade's pearl slot
            if (invCols[e.ColumnIndex - 2] == JADE && e.RowIndex == 45)
            {
                var p = save.Root.Path("Ai_Buffer/i_Nb_Perles");
                if (p != null) p.SetLong(node.AsLong);
            }
            MarkDirty();
            int r = e.RowIndex;
            BeginInvoke(new Action(() =>
            {
                invGrid.Rows[r].Cells[e.ColumnIndex].Value = node.ValueString();
                bool any = false;
                for (int k = 2; k < invGrid.Columns.Count; k++) { long v; if (long.TryParse(Convert.ToString(invGrid.Rows[r].Cells[k].Value), out v) && v != 0) any = true; }
                invGrid.Rows[r].DefaultCellStyle.BackColor = any ? Color.FromArgb(232, 244, 253) : Color.Empty;
                PopulateQuickValuesOnly();
                RefreshTreeTexts();
            }));
        }

        // ---------------- Tree ----------------
        class TreeTag { public CNode Node; public string Path; public int ChunkStart = -1, ChunkEnd; }
        const int Chunk = 100;

        void PopulateTree()
        {
            tree.BeginUpdate();
            tree.Nodes.Clear();
            var root = MakeTreeNode(Path.GetFileName(save.FilePath), save.Root, "");
            tree.Nodes.Add(root);
            root.Expand();
            tree.EndUpdate();
            ClearValuePanel();
        }

        static string Label(string key, CNode n)
        {
            if (n.Type == CType.Map) return key + "  {" + n.Pairs.Count + "}";
            if (n.Type == CType.Array) return key + "  [" + n.Items.Count + "]";
            if (n.Type == CType.Bytes) return key + "  <" + (n.Bytes.Length >= 1024 ? (n.Bytes.Length / 1024).ToString("N0") + " KB" : n.Bytes.Length + " bytes") + (key == "Photo_Buffer" ? ", photo album JPEGs" : "") + ">";
            return key + " = " + n.ValueString();
        }

        TreeNode MakeTreeNode(string key, CNode n, string path)
        {
            var tn = new TreeNode(Label(key, n)) { Tag = new TreeTag { Node = n, Path = path }, Name = key };
            if ((n.Type == CType.Map && n.Pairs.Count > 0) || (n.Type == CType.Array && n.Items.Count > 0) || n.Type == CType.Tag)
                tn.Nodes.Add(new TreeNode("…"));
            return tn;
        }

        void Tree_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            var tag = e.Node.Tag as TreeTag;
            if (tag == null || e.Node.Nodes.Count != 1 || e.Node.Nodes[0].Tag != null) return;
            tree.BeginUpdate();
            e.Node.Nodes.Clear();
            ExpandInto(e.Node, tag);
            tree.EndUpdate();
        }

        void ExpandInto(TreeNode tn, TreeTag tag)
        {
            var n = tag.Node;
            string pre = tag.Path == "" ? "" : tag.Path + "/";
            if (n.Type == CType.Map)
            {
                foreach (var kv in n.Pairs)
                {
                    string k = kv.Key.Type == CType.Text ? kv.Key.Text : kv.Key.ValueString();
                    tn.Nodes.Add(MakeTreeNode(k, kv.Value, pre + k));
                }
            }
            else if (n.Type == CType.Array)
            {
                int start = tag.ChunkStart >= 0 ? tag.ChunkStart : 0;
                int end = tag.ChunkStart >= 0 ? tag.ChunkEnd : n.Items.Count;
                if (end - start > Chunk)
                {
                    int step = Chunk; while ((end - start) / step > Chunk) step *= Chunk;
                    for (int s = start; s < end; s += step)
                    {
                        int e2 = Math.Min(end, s + step);
                        var c = new TreeNode("[" + s + " … " + (e2 - 1) + "]") { Tag = new TreeTag { Node = n, Path = tag.Path, ChunkStart = s, ChunkEnd = e2 } };
                        c.Nodes.Add(new TreeNode("…"));
                        tn.Nodes.Add(c);
                    }
                }
                else
                {
                    for (int i = start; i < end; i++)
                    {
                        string label = "[" + i + "]";
                        string extra = ElementHint(tag.Path, i);
                        if (extra != null) label += " " + extra;
                        tn.Nodes.Add(MakeTreeNode(label, n.Items[i], pre + i));
                    }
                }
            }
            else if (n.Type == CType.Tag)
                tn.Nodes.Add(MakeTreeNode("content", n.Items[0], pre + "0"));
        }

        static string ElementHint(string arrayPath, int i)
        {
            if (arrayPath.StartsWith("Ai_Buffer/Perso_ID_") || arrayPath == "Ai_Buffer/objet_inventaire")
            {
                string nm; if (CharNames.TryGetValue(i, out nm)) return "(" + nm + ")";
            }
            if (arrayPath == "Ai_Buffer/objet_inventaire/8" && i == 45) return "(Pearls)";
            return null;
        }

        void Tree_AfterSelect(object sender, TreeViewEventArgs e)
        {
            var tag = e.Node.Tag as TreeTag;
            if (tag == null) { ClearValuePanel(); return; }
            var n = tag.Node;
            pathLabel.Text = tag.Path == "" ? "(root)" : tag.Path;
            if (tag.ChunkStart >= 0) { typeLabel.Text = "Group of array items"; valueBox.Text = ""; valueBox.Enabled = applyBtn.Enabled = false; return; }
            typeLabel.Text = "Type: " + n.TypeName() + (n.Type == CType.Simple ? "" : "");
            bool editable = n.IsScalar && !(n.Type == CType.Simple && n.Raw != 20 && n.Raw != 21);
            valueBox.Enabled = applyBtn.Enabled = editable;
            valueBox.Text = editable ? n.ValueString() : n.ValueString();
            if (editable) { valueBox.Focus(); valueBox.SelectAll(); }
        }

        void ClearValuePanel()
        {
            pathLabel.Text = "Select a value"; typeLabel.Text = ""; valueBox.Text = ""; valueBox.Enabled = applyBtn.Enabled = false;
        }

        void ApplyTreeValue()
        {
            var tn = tree.SelectedNode; if (tn == null) return;
            var tag = tn.Tag as TreeTag; if (tag == null || tag.ChunkStart >= 0) return;
            var n = tag.Node;
            if (valueBox.Text.Trim() == n.ValueString()) return;
            string err = n.IsInt || n.IsFloat ? SetNumberText(n, valueBox.Text) : n.TrySetFromString(valueBox.Text);
            if (err != null) { MessageBox.Show(this, err, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            // mirror the special pairs
            if (tag.Path == "Ai_Buffer/i_Nb_Perles") { var p = save.Root.Path("Ai_Buffer/objet_inventaire/8/45"); if (p != null) p.SetLong(n.AsLong); }
            if (tag.Path == "Ai_Buffer/objet_inventaire/8/45") { var p = save.Root.Path("Ai_Buffer/i_Nb_Perles"); if (p != null) p.SetLong(n.AsLong); }
            if (tag.Path == "Ai_Buffer/f_TempsDeJeuTotal") { var p = save.Root.Path("Header_TotalTime"); if (p != null) p.SetDouble(n.AsDouble); }
            tn.Text = Label(tn.Name, n);
            valueBox.Text = n.ValueString();
            valueBox.SelectAll();
            MarkDirty();
            PopulateQuickValuesOnly();
            PopulateInventory();
            RefreshTreeTexts();
            SetStatus(tag.Path + " = " + n.ValueString() + "  (not saved yet — press Ctrl+S)");
        }

        void RefreshTreeTexts()
        {
            tree.BeginUpdate();
            foreach (TreeNode t in tree.Nodes) RefreshTreeTexts(t);
            tree.EndUpdate();
        }
        void RefreshTreeTexts(TreeNode t)
        {
            var tag = t.Tag as TreeTag;
            if (tag != null && tag.ChunkStart < 0 && t.Parent != null) { var s = Label(t.Name, tag.Node); if (t.Text != s) t.Text = s; }
            foreach (TreeNode c in t.Nodes) RefreshTreeTexts(c);
        }

        void FindNext()
        {
            var q = findBox.Text.Trim();
            if (q == "" || save == null) return;
            // search keys through the whole document (not just expanded nodes)
            var paths = new List<string>();
            CollectPaths(save.Root, "", paths);
            var cur = tree.SelectedNode != null && tree.SelectedNode.Tag is TreeTag ? ((TreeTag)tree.SelectedNode.Tag).Path : "";
            int startIdx = paths.IndexOf(cur);
            for (int k = 1; k <= paths.Count; k++)
            {
                var p = paths[(startIdx + k + paths.Count) % paths.Count];
                var leaf = p.Substring(p.LastIndexOf('/') + 1);
                if (leaf.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) { RevealPath(p); return; }
            }
            SetStatus("No field name contains \"" + q + "\".");
        }

        static void CollectPaths(CNode n, string path, List<string> outp)
        {
            if (n.Type != CType.Map) return;
            foreach (var kv in n.Pairs)
            {
                if (kv.Key.Type != CType.Text) continue;
                var p = path == "" ? kv.Key.Text : path + "/" + kv.Key.Text;
                outp.Add(p);
                CollectPaths(kv.Value, p, outp);
            }
        }

        void RevealPath(string path)
        {
            TreeNode t = tree.Nodes[0];
            foreach (var part in path.Split(new[] { '/' }))
            {
                t.Expand();
                TreeNode next = null;
                foreach (TreeNode c in t.Nodes) if (c.Name == part) { next = c; break; }
                if (next == null) return;
                t = next;
            }
            tree.SelectedNode = t;
            t.EnsureVisible();
            if (valueBox.Enabled) { valueBox.Focus(); valueBox.SelectAll(); } else tree.Focus();
        }

        // ---------------- Refresh helpers ----------------
        void PopulateQuickValuesOnly()
        {
            if (save == null || !save.IsSlot) return;
            foreach (DataGridViewRow r in quickGrid.Rows)
            {
                var q = r.Tag as QuickField; if (q == null) continue;
                var n = save.Root.Path(q.Paths[0]);
                if (n != null && !(quickGrid.IsCurrentCellInEditMode && quickGrid.CurrentCell.RowIndex == r.Index)) r.Cells[2].Value = n.ValueString();
            }
        }

        void RefreshAfterExternalEdit(bool skipQuick = false)
        {
            if (!skipQuick) PopulateQuickValuesOnly();
            PopulateInventory();
            RefreshTreeTexts();
            var sel = tree.SelectedNode;
            if (sel != null && sel.Tag is TreeTag && ((TreeTag)sel.Tag).ChunkStart < 0 && ((TreeTag)sel.Tag).Node.IsScalar) valueBox.Text = ((TreeTag)sel.Tag).Node.ValueString();
        }

        void SetStatus(string t) { statusLabel.Text = (t ?? "").Replace("&", "&&"); }

        void MarkDirty() { dirty = true; UpdateTitle(); }

        void UpdateTitle()
        {
            Text = save == null ? AppTitle : (dirty ? "* " : "") + Path.GetFileName(save.FilePath) + " — " + AppTitle;
        }

        bool ConfirmDiscard()
        {
            if (!dirty || save == null) return true;
            var r = MessageBox.Show(this, "Save changes to " + Path.GetFileName(save.FilePath) + "?", AppTitle, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (r == DialogResult.Cancel) return false;
            if (r == DialogResult.Yes) return DoSave(null);
            dirty = false;
            return true;
        }

        // ---------------- Saving ----------------
        string BackupDir() { return currentFolder == null ? null : Path.Combine(currentFolder, "SaveEditor backups"); }

        void OpenBackups()
        {
            var d = BackupDir();
            if (d == null || !Directory.Exists(d)) { MessageBox.Show(this, "No backups yet. A backup is made automatically the first time you save over a file.", AppTitle); return; }
            try { System.Diagnostics.Process.Start("explorer.exe", "\"" + d + "\""); } catch { }
        }

        void SaveAs()
        {
            if (save == null) return;
            using (var dlg = new SaveFileDialog())
            {
                dlg.Filter = "BG&E save (*.sav)|*.sav|Backup (*.bak)|*.bak|All files (*.*)|*.*";
                dlg.InitialDirectory = Path.GetDirectoryName(save.FilePath);
                dlg.FileName = Path.GetFileName(save.FilePath);
                if (dlg.ShowDialog(this) == DialogResult.OK) DoSave(dlg.FileName);
            }
        }

        bool DoSave(string target)
        {
            if (save == null) return false;
            target = target ?? save.FilePath;
            try
            {
                if (Process_IsGameRunning())
                {
                    var r = MessageBox.Show(this, "Beyond Good & Evil appears to be running. The game may overwrite your edits or keep the old values in memory.\r\n\r\nQuit to the desktop first, then save. Save anyway?",
                        AppTitle, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                    if (r != DialogResult.Yes) return false;
                }
                byte[] data = save.Serialize();
                SaveFile.Parse(data); // sanity check before touching disk

                var targets = new List<string> { target };
                if (miUpdateBak.Checked && target.EndsWith(".sav", StringComparison.OrdinalIgnoreCase))
                {
                    var bak = target.Substring(0, target.Length - 4) + ".bak";
                    if (File.Exists(bak)) targets.Add(bak);
                }
                var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string bdir = Path.Combine(Path.GetDirectoryName(target), "SaveEditor backups");
                foreach (var t in targets)
                {
                    if (File.Exists(t))
                    {
                        Directory.CreateDirectory(bdir);
                        File.Copy(t, Path.Combine(bdir, Path.GetFileName(t) + "." + stamp), true);
                    }
                    var tmp = t + ".tmp-editor";
                    File.WriteAllBytes(tmp, data);
                    if (File.Exists(t)) File.Replace(tmp, t, null); else File.Move(tmp, t);
                }
                SaveFile.Load(target); // verify what landed on disk
                save.FilePath = target;
                dirty = false;
                UpdateTitle();
                SetStatus("Saved " + string.Join(" and ", targets.Select(Path.GetFileName)) + ". Originals backed up to \"SaveEditor backups\".");
                // refresh the list entry
                for (int i = 0; i < slotList.Items.Count; i++)
                {
                    var it = (SlotEntry)slotList.Items[i];
                    if (string.Equals(it.Path, target, StringComparison.OrdinalIgnoreCase)) { loadingUi = true; slotList.Items[i] = Describe(target); slotList.SelectedIndex = i; loadingUi = false; }
                }
                return true;
            }
            catch (Exception ex)
            {
                Error("Saving failed — your original file was not changed.\r\n\r\n" + ex.Message);
                return false;
            }
        }

        static bool Process_IsGameRunning()
        {
            try { return System.Diagnostics.Process.GetProcessesByName("BGE").Length > 0; } catch { return false; }
        }

        void Error(string msg) { MessageBox.Show(this, msg, AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error); }

        void ShowAbout()
        {
            MessageBox.Show(this,
                AppTitle + "  v1.0\r\n\r\n" +
                "Edits Beyond Good & Evil 20th Anniversary Edition saves (slot0–4.sav, global.sav).\r\n\r\n" +
                "• Close the game before saving.\r\n" +
                "• Every save makes a timestamped copy of the original in a \"SaveEditor backups\" folder next to your saves.\r\n" +
                "• If Ubisoft Connect cloud sync is on, it may replace your edited save with the cloud copy. Turn it off for this game if edits don't stick.\r\n\r\n" +
                "Unofficial tool, not affiliated with Ubisoft.",
                "About", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest.Run(args.Skip(1).ToArray());
            try { if (Environment.OSVersion.Platform == PlatformID.Win32NT) SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }

    static class SelfTest
    {
        public static int Run(string[] files)
        {
            int fails = 0;
            foreach (var f in files)
            {
                var orig = File.ReadAllBytes(f);
                var sf = SaveFile.Parse(orig);
                var out1 = sf.Serialize();
                bool same = out1.SequenceEqual(orig);
                Console.WriteLine((same ? "OK   " : "FAIL ") + Path.GetFileName(f) + "  " + orig.Length + " bytes, slot=" + sf.IsSlot);
                if (!same) fails++;
            }
            return fails;
        }
    }
}
