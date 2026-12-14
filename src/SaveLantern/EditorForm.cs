using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using SaveLantern.Core;

namespace SaveLantern;

internal sealed class EditorForm : Form
{
    private static readonly Color Ink = Color.FromArgb(235, 239, 251), Muted = Color.FromArgb(170, 179, 205),
        Base = Color.FromArgb(19, 23, 30), PanelBackground = Color.FromArgb(31, 37, 47),
        Inset = Color.FromArgb(15, 19, 25), Rule = Color.FromArgb(55, 66, 83),
        Accent = Color.FromArgb(255, 190, 96), Warn = Color.FromArgb(255, 166, 162);
    private readonly RichTextBox raw = new(), value = new();
    private readonly TreeView tree = new();
    private readonly TextBox finder = new();
    private readonly ListBox suggestions = new();
    private readonly TextBox command = new();
    private readonly Button mode, undo;
    private readonly Label drop = TextLine("Drop one save here to open it", Inset, 15, true);
    private string? lastEdit;
    private readonly Label hintLabel = new();
    private readonly Label caption = new(), status = new(), field = new();
    private readonly Button open, save, backup, detect, apply, min, max, quit;
    private readonly System.Windows.Forms.Timer edits = new() { Interval = 500 };
    private SaveDocument? previous;
    private JsonDocument? indexed;
    private string? source;
    private bool changing, dirty, smoke, buildingHints;
    private Entry? activeField;
    private FieldHintKind activeHint;
    private string? smokeBackupTarget;
    private sealed record Entry(string[] Address, JsonElement Value);
    private sealed record Suggestion(FieldHint Hint)
    {
        public override string ToString() => (Hint.Kind == FieldHintKind.EngineSchema ? "Engine match" : "Likely")
            + " · " + Hint.Category + " · " + Pointer(Hint.Address);
    }

    public EditorForm()
    {
        Text = "Save Lantern";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AccessibleName = "Save Lantern";
        FormBorderStyle = FormBorderStyle.None;
        BackColor = Base;
        ForeColor = Ink;
        Font = new Font("Segoe UI", 10);
        MinimumSize = new Size(820, 600);
        Size = new Size(1140, 760);
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        KeyPreview = true;

        Padding = new Padding(1);

        var root = VStack(Base, -42, -94, -1, -28);
        Controls.Add(root);
        var title = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Inset, ColumnCount = 4, Margin = Padding.Empty };
        title.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for (int i = 0; i < 3; i++) title.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 49));
        root.Controls.Add(title, 0, 0);
        var brand = TextLine("◆   Save Lantern     /     OFFLINE", Accent, 11, true);
        brand.Padding = new Padding(16, 0, 0, 0);
        title.Controls.Add(brand, 0, 0);
        brand.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left && e.Clicks == 1) DragTitle(); };
        brand.DoubleClick += (_, _) => ToggleMax();
        min = WindowButton("Minimize", WindowGlyph.Minimize);
        max = WindowButton("Maximize or restore", WindowGlyph.Maximize);
        quit = WindowButton("Close", WindowGlyph.Close);
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;
        max.Click += (_, _) => ToggleMax();
        quit.Click += (_, _) => Close();
        title.Controls.Add(min,1,0); title.Controls.Add(max,2,0); title.Controls.Add(quit,3,0);
        Resize += (_, _) => max.Invalidate();

        var header = new Panel { Dock = DockStyle.Fill, BackColor = PanelBackground, Margin = Padding.Empty, Padding = new Padding(18, 10, 18, 10) };
        root.Controls.Add(header, 0, 1);
        var bar = VStack(PanelBackground, -35, -20, -19);
        header.Controls.Add(bar);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false };
        bar.Controls.Add(actions, 0, 0);
        open = Button("Open file", "Open save file", true);
        var check = Button("Validate", "Validate JSON and refresh tree");
        save = Button("Save copy", "Save an edited copy");
        backup = Button("Export backup", "Export exact bytes from the opened source");
        detect = Button("Rescan", "Detect known and likely save fields");
        open.Click += (_, _) => OpenPicker();
        check.Click += (_, _) => Reindex(true);
        save.Click += (_, _) => SavePicker();
        backup.Click += (_, _) => BackupPicker();
        detect.Click += (_, _) => DetectFields();
        actions.Controls.Add(open); actions.Controls.Add(detect); actions.Controls.Add(check);
        actions.Controls.Add(backup); actions.Controls.Add(save);
        caption = TextLine("No save loaded", Accent, 9, true);
        bar.Controls.Add(caption, 0, 1);
        bar.Controls.Add(TextLine("Drop a save anywhere. Select a value, apply your changes, then save a new copy.", Muted),0,2);

        var work = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Base, Margin = Padding.Empty, ColumnCount = 2,
            Padding = new Padding(18, 14, 18, 10) };
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 39));
        work.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 61));
        root.Controls.Add(work,0,2);
        var left = VStack(PanelBackground, -35, -38, -1, -186);
        left.Padding = new Padding(15,9,15,14);
        left.Margin = new Padding(0,0,9,0);
        work.Controls.Add(left,0,0);
        left.Controls.Add(TextLine("All fields", Ink, 11, true),0,0);
        finder.Dock = DockStyle.Fill;
        finder.Margin = new Padding(0,1,0,5);
        finder.PlaceholderText = "Search all fields…";
        finder.MaxLength = 512;
        finder.AccessibleName = "Search saved fields";
        finder.BackColor = Inset; finder.ForeColor = Ink; finder.BorderStyle = BorderStyle.None;
        finder.TextChanged += (_, _) => { edits.Stop(); if (previous != null) edits.Start(); };
        left.Controls.Add(FocusFrame(finder, new Padding(0,1,0,5), new Padding(6,4,6,2)),0,1);
        suggestions.Dock = DockStyle.Fill;
        suggestions.IntegralHeight = false;
        suggestions.BorderStyle = BorderStyle.None;
        suggestions.AccessibleName = "Save report";
        suggestions.BackColor = Inset;
        suggestions.ForeColor = Ink;
        suggestions.DrawMode = DrawMode.OwnerDrawFixed;
        suggestions.ItemHeight = 61;
        suggestions.DrawItem += DrawReport;
        suggestions.SelectedIndexChanged += (_, _) =>
        {
            if (!buildingHints && suggestions.SelectedItem is Suggestion match) SelectSuggestion(match);
        };
        ResetHints("Drop a save here or choose Open file");

        tree.Dock = DockStyle.Fill;
        tree.Margin = Padding.Empty;
        tree.BackColor = Inset;
        tree.ForeColor = Ink;
        tree.LineColor = Rule;
        tree.BorderStyle = BorderStyle.None;
        tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
        tree.DrawNode += (_, e) =>
        {
            if ((e.State & TreeNodeStates.Selected) == 0 || e.Bounds.Width <= 0 ||
                e.Bounds.Height <= 0 || e.Node == null)
            {
                e.DrawDefault = true;
                return;
            }
            using var shade = new SolidBrush(Rule);
            e.Graphics.FillRectangle(shade, e.Bounds);
            TextRenderer.DrawText(e.Graphics, e.Node.Text, e.Node.NodeFont ?? tree.Font, e.Bounds, Ink,
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
            if (tree.Focused)
                ControlPaint.DrawFocusRectangle(e.Graphics, e.Bounds, Accent, Rule);
        };
        tree.HideSelection = false;
        tree.AccessibleName = "Save field tree";
        tree.BeforeExpand += (_, e) => { if (e.Node is TreeNode n && n.Nodes.Count == 1 && n.Nodes[0].Tag == null && n.Tag is Entry item) AddChildren(n,item); };
        tree.AfterSelect += (_, e) => SelectEntry(e.Node?.Tag as Entry);
        left.Controls.Add(FocusFrame(tree, Padding.Empty, new Padding(5)),0,2);

        var body = VStack(PanelBackground, -30, -1, -44, -40);
        body.Margin = new Padding(0,7,0,0);
        left.Controls.Add(body,0,3);
        field = TextLine("Select a field", Muted, 9, true);
        body.Controls.Add(field,0,0);
        StyleEditor(value, "Selected field value JSON");
        body.Controls.Add(FocusFrame(value, Padding.Empty, new Padding(6,4,6,4)),0,1);
        apply = Button("Apply change", "Apply selected field edit");
        apply.Margin = new Padding(0,6,0,0); apply.Width = 110;
        apply.Click += (_, _) => ApplyField();
        var quick = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0,6,0,0) };
        quick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        quick.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,88));
        command.PlaceholderText = "add 50  /  multiply 2  /  set 100";
        command.AccessibleName = "Quick number command";
        command.BorderStyle = BorderStyle.None;
        command.BackColor = Inset;
        command.ForeColor = Ink;
        command.Dock = DockStyle.Fill;
        command.MaxLength = 160;
        quick.Controls.Add(FocusFrame(command,new Padding(0,0,6,6),new Padding(6,5,4,0)),0,0);
        var previewButton = Button("Preview","Preview number command");
        previewButton.Margin = Padding.Empty;
        previewButton.Click += (_,_) => PreviewCommand();
        command.KeyDown += (_,e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; PreviewCommand(); } };
        quick.Controls.Add(previewButton,1,0);
        body.Controls.Add(quick,0,2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        undo = Button("Undo edit","Undo last applied field change");
        undo.Enabled = false;
        undo.Width = 98;
        undo.Margin = new Padding(8,6,0,0);
        undo.Click += (_,_) =>
        {
            if (lastEdit == null) return;
            raw.Text = lastEdit;
            DetectFields();
            PutStatus("Last field edit undone.");
        };
        buttons.Controls.Add(apply);
        buttons.Controls.Add(undo);
        body.Controls.Add(buttons,0,3);

        var right = VStack(PanelBackground, -46, -33, -1);
        right.Padding = new Padding(16,8,16,14);
        right.Margin = Padding.Empty;
        work.Controls.Add(right,1,0);
        var heading = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        var headingText = TextLine("Save report", Ink, 16, true);
        mode = Button("Advanced JSON","Switch between report and JSON");
        mode.Dock = DockStyle.Right;
        heading.Controls.Add(headingText);
        heading.Controls.Add(mode);
        right.Controls.Add(heading,0,0);
        hintLabel = TextLine("Automatic detection  ·  Local processing", Muted, 10);
        right.Controls.Add(hintLabel,0,1);
        var content = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        right.Controls.Add(content,0,2);
        content.Controls.Add(suggestions);
        StyleEditor(raw, "Save JSON source");
        raw.ReadOnly = true;
        raw.MaxLength = SaveDocument.Limit;
        raw.Text = "Open a compatible offline save to start.\n\n"
            + "Supported: UTF-8/BOM-marked UTF-16 JSON, GZip JSON, and standard RPG Maker MV/MZ saves.\n"
            + "Game-specific encrypted or binary saves are not supported.";
        raw.TextChanged += (_, _) =>
        {
            if (changing || previous is null) return;
            dirty = true;
            lastEdit = null;
            undo.Enabled = false;
            SelectEntry(null);
            ResetHints("Choose Rescan to update the report");
            PutStatus("Edited · Validate JSON or save a copy.");
            edits.Stop(); edits.Start();
        };
        var advanced = FocusFrame(raw, Padding.Empty, new Padding(8,5,8,5));
        content.Controls.Add(advanced);
        advanced.Visible = false;
        mode.Click += (_,_) =>
        {
            advanced.Visible = !advanced.Visible;
            suggestions.Visible = !advanced.Visible;
            headingText.Text = advanced.Visible ? "JSON editor" : "Save report";
            mode.Text = advanced.Visible ? "Save report" : "Advanced JSON";
            if (!advanced.Visible && previous != null) DetectFields();
        };
        edits.Tick += (_, _) => { edits.Stop(); if (previous != null) Reindex(false); };

        status = TextLine("Ready · Local files only", Muted, 10, true);
        status.Padding = new Padding(18,0,0,0);
        status.AccessibleName = "Status";
        root.Controls.Add(status,0,3);
        save.Enabled = false;
        backup.Enabled = false;
        detect.Enabled = false;
        SelectEntry(null);
        drop.Dock = DockStyle.Top;
        drop.Height = 90;
        drop.TextAlign = ContentAlignment.MiddleCenter;
        drop.BackColor = Accent;
        drop.Visible = false;
        Controls.Add(drop);
        drop.BringToFront();
        WireDrops(this);
        KeyDown += (_, e) =>
        {
            if (!e.Control) return;
            if (e.KeyCode == Keys.O) { OpenPicker(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.S && previous != null) { SavePicker(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.F) { finder.Focus(); e.SuppressKeyPress = true; }
            if (e.KeyCode == Keys.Enter && previous != null) { Reindex(true); e.SuppressKeyPress = true; }
        };
        FormClosing += (_, e) =>
        {
            if (!smoke && dirty && !DiscardChanges()) e.Cancel = true;
        };
        FormClosed += (_, _) => { edits.Dispose(); indexed?.Dispose(); };
    }

    private static TableLayoutPanel VStack(Color color, params int[] rows)
    {
        var table = new TableLayoutPanel { Dock = DockStyle.Fill, Margin = Padding.Empty,
            BackColor = color, ColumnCount = 1, RowCount = rows.Length };
        table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        foreach (var row in rows) table.RowStyles.Add(row == -1 ? new RowStyle(SizeType.Percent,100) : new RowStyle(SizeType.Absolute,-row));
        return table;
    }

    private static Label TextLine(string text, Color color, float size = 10, bool strong = false) => new()
    {
        Text = text, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Margin = Padding.Empty, ForeColor = color,
        Font = new Font("Segoe UI",size,strong ? FontStyle.Bold : FontStyle.Regular)
    };

    private static Button Button(string text, string name, bool primary = false, Color? bg = null,
        bool chrome = false, bool isClose = false)
    {
        var b = new Button
        {
            Text = text, AccessibleName = name, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            Margin = chrome ? Padding.Empty : new Padding(0,0,8,2),
            ForeColor = primary ? Inset : Ink, BackColor = primary ? Accent : bg ?? Base,
            UseVisualStyleBackColor = false, TabStop = true,
            Width = chrome ? 49 : 129, Height = chrome ? 45 : 32,
            Font = new Font("Segoe UI",chrome ? 15 : 9,chrome ? FontStyle.Regular : FontStyle.Bold),
        };
        b.FlatAppearance.BorderColor = Rule;
        b.FlatAppearance.BorderSize = chrome || primary ? 0 : 1;
        b.FlatAppearance.MouseOverBackColor = isClose ? Color.FromArgb(179, 49, 67)
            : primary ? Color.FromArgb(255, 211, 142) : Rule;
        if (chrome) b.Dock = DockStyle.Fill;
        b.Enter += (_, _) => b.Invalidate();
        b.Leave += (_, _) => b.Invalidate();
        b.Paint += (_, e) =>
        {
            if (!b.Focused || !b.Enabled) return;
            float scale = b.DeviceDpi / 96f;
            float inset = 2.5f * scale;
            var bounds = b.ClientRectangle;
            if (bounds.Width <= 2 * inset || bounds.Height <= 2 * inset) return;
            using var ring = new Pen(b.BackColor == Accent ? Inset : Accent, 1.5f * scale);
            e.Graphics.DrawRectangle(ring, inset, inset, bounds.Width - 2 * inset, bounds.Height - 2 * inset);
        };
        return b;
    }

    private enum WindowGlyph { Minimize, Maximize, Close }

    private Button WindowButton(string name, WindowGlyph glyph)
    {
        var control = Button("", name, false, Inset, chrome: true, isClose: glyph == WindowGlyph.Close);
        control.Paint += (_, e) =>
        {
            float dpi = control.DeviceDpi / 96f;
            float size = 10 * dpi;
            float x = MathF.Round((control.ClientSize.Width - size) / 2);
            float y = MathF.Round((control.ClientSize.Height - size) / 2);
            using var pen = new Pen(Ink, 1.15f * dpi);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            switch (glyph)
            {
                case WindowGlyph.Minimize:
                    e.Graphics.DrawLine(pen, x, y + size, x + size, y + size);
                    break;
                case WindowGlyph.Maximize:
                    if (WindowState != FormWindowState.Maximized)
                        e.Graphics.DrawRectangle(pen, x, y, size, size);
                    else
                    {
                        float offset = 2.5f * dpi;
                        e.Graphics.DrawLines(pen, [
                            new PointF(x + offset, y + offset), new PointF(x + offset, y),
                            new PointF(x + size, y), new PointF(x + size, y + size - offset),
                            new PointF(x + size - offset, y + size - offset),
                        ]);
                        e.Graphics.DrawRectangle(pen, x, y + offset, size - offset, size - offset);
                    }
                    break;
                case WindowGlyph.Close:
                    e.Graphics.DrawLine(pen, x, y, x + size, y + size);
                    e.Graphics.DrawLine(pen, x + size, y, x, y + size);
                    break;
            }
        };
        return control;
    }

    private static Panel FocusFrame(Control control, Padding margin, Padding insets)
    {
        var frame = new Panel { Dock = DockStyle.Fill, Margin = margin, BackColor = Rule, Padding = new Padding(1) };
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Inset, Padding = insets };
        body.Controls.Add(control);
        frame.Controls.Add(body);
        control.Enter += (_, _) => frame.BackColor = Accent;
        control.Leave += (_, _) => frame.BackColor = Rule;
        return frame;
    }

    private static void StyleEditor(RichTextBox text, string name)
    {
        text.Dock = DockStyle.Fill;
        text.Margin = Padding.Empty;
        text.AccessibleName = name;
        text.Font = new Font("Consolas", 10);
        text.ForeColor = Ink; text.BackColor = Inset; text.BorderStyle = BorderStyle.None;
        text.DetectUrls = false;
        text.AcceptsTab = true;
        text.ScrollBars = RichTextBoxScrollBars.Both;
        text.WordWrap = false;
    }

    private bool DiscardChanges() => MessageBox.Show(this, "Discard edits not saved to a copy?", "Save Lantern",
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private static string[]? DroppedFiles(DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop, false) != true) return null;
        return e.Data.GetData(DataFormats.FileDrop, false) as string[];
    }

    private void WireDrops(Control canvas)
    {
        canvas.AllowDrop = true;
        canvas.DragEnter += (_, ev) => { SetDropEffect(ev); drop.Visible = ev.Effect == DragDropEffects.Copy; };
        canvas.DragLeave += (_, _) => drop.Visible = false;
        canvas.DragOver += (_, ev) => SetDropEffect(ev);
        canvas.DragDrop += (_, ev) =>
        {
            drop.Visible = false;
            if (DroppedFiles(ev) is [var path] && File.Exists(path)) TryOpenFile(path);
            else PutStatus("Drop one existing file at a time.", true);
        };
        foreach (Control child in canvas.Controls) WireDrops(child);
    }

    private static void SetDropEffect(DragEventArgs e)
    {
        e.Effect = (e.AllowedEffect & DragDropEffects.Copy) != 0 &&
            DroppedFiles(e) is [var path] && !string.IsNullOrWhiteSpace(path) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OpenPicker()
    {
        using var picker = new OpenFileDialog
        {
            Title = "Open an offline save",
            Filter = "Common saves|*.json;*.save;*.sav;*.rpgsave;*.rmmzsave;*.gz;*.dat|All files (detect contents)|*.*",
            Multiselect = false,
            CheckFileExists = true
        };
        if (picker.ShowDialog(this) == DialogResult.OK) TryOpenFile(picker.FileName);
    }

    internal void TryOpenFile(string path)
    {
        if (dirty && !smoke && !DiscardChanges()) return;
        try { OpenFile(path); }
        catch (Exception ex) when (IsInputError(ex))
        {
            string retained = previous is null ? "No save open." : "Still editing " + Path.GetFileName(source) + ".";
            PutStatus("Not opened or edited · " + Path.GetFileName(path) + " · " + retained + " " + SafeError(ex), true);
        }
    }

    private void OpenFile(string path)
    {
        var loaded = SaveDocument.Load(path);
        edits.Stop(); previous = loaded; source = path; dirty = false;
        changing = true;
        try { raw.Text = loaded.Json; raw.ReadOnly = false; finder.Clear(); }
        finally { changing = false; }
        caption.Text = Path.GetFileName(path) + "  ·  " + SaveDocument.Describe(loaded.Format);
        open.BackColor = Base;
        open.ForeColor = Ink;
        open.FlatAppearance.BorderSize = 1;
        open.FlatAppearance.MouseOverBackColor = Rule;
        save.BackColor = Accent;
        save.ForeColor = Inset;
        save.FlatAppearance.BorderSize = 0;
        save.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 211, 142);
        save.Enabled = true;
        backup.Enabled = true;
        detect.Enabled = true;
        lastEdit = null;
        undo.Enabled = false;
        if (raw.Visible) mode.PerformClick();
        else DetectFields();
        PutStatus("Opened · " + SaveDocument.Describe(loaded.Format));
    }

    private SaveFileDialog DestinationPicker(string title, string suffix)
    {
        var document = previous ?? throw new InvalidOperationException("No save is open.");
        string name = source ?? throw new InvalidOperationException("No source path.");
        return new SaveFileDialog
        {
            Title = title,
            InitialDirectory = Path.GetDirectoryName(name),
            FileName = Path.GetFileNameWithoutExtension(name) + suffix + document.Extension,
            Filter = document.Extension.Length == 0 ? "Same save format|*.*" : "Same save format|*" + document.Extension,
            DefaultExt = document.Extension.TrimStart('.'),
            AddExtension = document.Extension.Length != 0,
            OverwritePrompt = false
        };
    }

    private void SavePicker()
    {
        if (previous is null || source is null) return;
        using var picker = DestinationPicker("Save a new edited copy (original is preserved)", "-edited");
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try { SaveTo(picker.FileName); }
        catch (Exception ex) when (IsInputError(ex)) { PutStatus("Save failed · " + SafeError(ex), true); }
    }

    private void BackupPicker()
    {
        if (previous is null || source is null) return;
        try
        {
            if (smoke && smokeBackupTarget is string file)
            {
                BackupTo(file);
                return;
            }
            using var picker = DestinationPicker("Export the exact original bytes from when the file was opened", "-original-backup");
            if (picker.ShowDialog(this) == DialogResult.OK) BackupTo(picker.FileName);
        }
        catch (Exception ex) when (IsInputError(ex)) { PutStatus("Backup failed · " + SafeError(ex), true); }
    }

    private void BackupTo(string path)
    {
        if (previous is null) throw new InvalidOperationException("No save is open.");
        previous.ExportBackup(path);
        PutStatus("Exported original backup · " + Path.GetFileName(path) + " · " + Path.GetFileName(source));
    }

    private void SaveTo(string path)
    {
        if (previous is null) throw new InvalidOperationException("No save is open.");
        previous.WriteCopy(path, raw.Text);
        dirty = false;
        PutStatus("Saved copy · " + Path.GetFileName(path) + " · original unchanged");
    }

    private bool Reindex(bool explicitCheck)
    {
        if (previous is null || changing) return false;
        var selection = (activeField ?? tree.SelectedNode?.Tag as Entry)?.Address;
        try
        {
            SaveDocument.Validate(raw.Text);
            var parsed = JsonDocument.Parse(raw.Text, new JsonDocumentOptions { MaxDepth = 128 });
            tree.BeginUpdate();
            try
            {
                tree.Nodes.Clear();
                indexed?.Dispose();
                indexed = parsed;
                SelectEntry(null);
                string query = finder.Text.Trim();
                if (query == "")
                {
                    var top = MakeNode("root", new Entry([], parsed.RootElement));
                    tree.Nodes.Add(top);
                    top.Expand();
                    if (selection != null) RestoreSelection(top, selection);
                }
                else
                {
                    var root = new TreeNode("Find results");
                    tree.Nodes.Add(root);
                    int visited = 0;
                    Find(root, parsed.RootElement, [], query, ref visited);
                    if (root.Nodes.Count == 0) root.Nodes.Add("No matching fields");
                    else if (visited >= 30000 || root.Nodes.Count >= 250)
                        root.Nodes.Add("Result limit reached · narrow your search");
                    root.Expand();
                }
            }
            finally { tree.EndUpdate(); }
            if (explicitCheck) PutStatus("Valid JSON · no duplicate keys · ready to save a copy.");
            return true;
        }
        catch (Exception ex) when (IsInputError(ex))
        {
            tree.Nodes.Clear();
            SelectEntry(null);
            ResetHints("Fix JSON before detecting fields");
            PutStatus("Invalid JSON · " + SafeError(ex), true);
            return false;
        }
    }

    private static bool RestoreSelection(TreeNode root, string[] address)
    {
        var current = root;
        for (int depth = 0; depth < address.Length; depth++)
        {
            current.Expand();
            var next = current.Nodes.Cast<TreeNode>().FirstOrDefault(n => n.Tag is Entry x
                && x.Address.Length == depth + 1 && x.Address[depth] == address[depth]);
            if (next is null) return false;
            current = next;
        }
        if (current.TreeView is not TreeView view) return false;
        view.SelectedNode = current;
        current.EnsureVisible();
        return true;
    }

    private void ResetHints(string message)
    {
        if (!suggestions.Enabled && suggestions.Items.Count == 1 && Equals(suggestions.Items[0], message)) return;
        buildingHints = true;
        try
        {
            suggestions.Items.Clear();
            suggestions.Items.Add(message);
            suggestions.Enabled = false;
        }
        finally { buildingHints = false; }
    }

    private void DetectFields()
    {
        edits.Stop();
        if (!Reindex(false) || indexed is null || previous is null) return;
        var hits = FieldSuggestions.Scan(indexed.RootElement, previous.Format);
        buildingHints = true;
        try
        {
            suggestions.BeginUpdate();
            suggestions.Items.Clear();
            hintLabel.Text = hits.Count + " suggestions    /    Select a row to edit its value";
            foreach (var hit in hits) suggestions.Items.Add(new Suggestion(hit));
            if (hits.Count == 0) suggestions.Items.Add("No likely values found. Explore All fields.");
            suggestions.Enabled = hits.Count > 0;
        }
        finally { suggestions.EndUpdate(); buildingHints = false; }
        if (hits.Count > 0) suggestions.SelectedIndex = 0;
        else PutStatus("No matches · use All fields or Advanced JSON.");
    }

    private void PreviewCommand()
    {
        if (activeField == null || activeField.Value.ValueKind != JsonValueKind.Number)
        {
            PutStatus("Select a number first.", true);
            return;
        }
        try
        {
            string before = activeField.Value.GetRawText();
            value.Text = QuickEdit.Preview(before, command.Text);
            PutStatus($"Preview    {before}  →  {value.Text}     ·     Choose Apply change to confirm.");
        }
        catch (InvalidDataException ex) { PutStatus(ex.Message,true); }
    }

    private void DrawReport(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= suggestions.Items.Count) return;
        var bounds = e.Bounds;
        bool selected = e.State.HasFlag(DrawItemState.Selected);
        using var fill = new SolidBrush(selected ? Rule : Inset);
        e.Graphics.FillRectangle(fill, bounds);
        void Write(string text, Font font, Color color, int x, int w, int line, bool right = false)
        {
            var rect = new Rectangle(bounds.Left + x, bounds.Top + line * bounds.Height / 2, Math.Max(1,w), bounds.Height / 2);
            TextRenderer.DrawText(e.Graphics, text, font, rect, color, TextFormatFlags.NoPrefix |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter |
                (right ? TextFormatFlags.Right : TextFormatFlags.Left));
        }
        if (suggestions.Items[e.Index] is not Suggestion row || indexed == null)
        {
            Write(suggestions.Items[e.Index]?.ToString() ?? "",Font,Ink,14,bounds.Width-28,0);
            return;
        }
        var hint = row.Hint;
        string number = Resolve(indexed.RootElement,hint.Address)?.GetRawText() ?? "";
        var tint = hint.Category switch
        {
            "Health" => Warn, "Mana" => Color.LightSkyBlue, "Currency" or "Party gold" => Accent,
            "Experience" or "Level" => Color.Plum, _ => Color.MediumAquamarine
        };
        using var stripe = new SolidBrush(tint);
        e.Graphics.FillRectangle(stripe, bounds.Left, bounds.Top+8, 4, bounds.Height-16);
        using var bold = new Font(Font.FontFamily, 11, FontStyle.Bold);
        Write(hint.Category,bold,tint,16,bounds.Width/2,0);
        Write(number,bold,Ink,bounds.Width/2,bounds.Width/2-16,0,true);
        Write(Pointer(hint.Address),Font,Muted,16,bounds.Width-155,1);
        Write(hint.Kind == FieldHintKind.EngineSchema ? "Engine match" : "Likely",Font,Muted,bounds.Width-140,124,1,true);
        using var pen = new Pen(PanelBackground);
        e.Graphics.DrawLine(pen,0,bounds.Bottom-1,bounds.Width,bounds.Bottom-1);
        e.DrawFocusRectangle();
    }

    private static JsonElement? Resolve(JsonElement value, string[] path)
    {
        foreach (var part in path)
        {
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(part, out var child))
                value = child;
            else if (value.ValueKind == JsonValueKind.Array && int.TryParse(part, out int index) && index >= 0 && index < value.GetArrayLength())
                value = value[index];
            else return null;
        }
        return value;
    }

    private void SelectSuggestion(Suggestion hint)
    {
        if (!suggestions.Enabled || indexed == null) return;
        var address = hint.Hint.Address;
        if (finder.Text.Length > 0)
        {
            finder.Clear();
            edits.Stop();
            Reindex(false);
        }
        if (Resolve(indexed.RootElement, address) is not JsonElement current) return;
        if (tree.Nodes.Count == 0 || !RestoreSelection(tree.Nodes[0], address))
            tree.SelectedNode = null; // A hit past a branch's display limit can still be edited.
        SelectEntry(new Entry(address, current));
        activeHint = hint.Hint.Kind;
        PutStatus(activeHint == FieldHintKind.EngineSchema
            ? "Engine match · RPG Maker party gold. Edit the amount, then Apply change."
            : "Likely " + hint.Hint.Category.ToLowerInvariant() + " field · check its meaning before editing.");
    }

    private static void Find(TreeNode hits, JsonElement json, string[] address, string query, ref int visited)
    {
        if (++visited >= 30000 || hits.Nodes.Count >= 250) return;
        if (address.Length != 0)
        {
            string pointer = Pointer(address);
            if (pointer.Contains(query, StringComparison.OrdinalIgnoreCase)
                || address[^1].Contains(query, StringComparison.OrdinalIgnoreCase))
                hits.Nodes.Add(MakeNode(pointer, new Entry(address, json), false));
        }
        if (json.ValueKind == JsonValueKind.Object)
        {
            foreach (var kv in json.EnumerateObject())
            {
                if (visited >= 30000 || hits.Nodes.Count >= 250) break;
                Find(hits, kv.Value, [..address, kv.Name], query, ref visited);
            }
        }
        if (json.ValueKind == JsonValueKind.Array)
        {
            int i = 0;
            foreach (var child in json.EnumerateArray())
            {
                if (visited >= 30000 || hits.Nodes.Count >= 250) break;
                Find(hits, child, [..address, (i++).ToString(System.Globalization.CultureInfo.InvariantCulture)], query, ref visited);
            }
        }
    }

    private static string Pointer(string[] address)
    {
        if (address.Length == 0) return "(root)";
        // Bound display/search cost. Keep the underlying address untouched for applying edits.
        const int displayCap = 512;
        var pointer = new StringBuilder(64);
        foreach (var part in address)
        {
            if (pointer.Length >= displayCap) return pointer.Append('…').ToString();
            pointer.Append('/');
            foreach (char ch in part)
            {
                if (pointer.Length >= displayCap) return pointer.Append('…').ToString();
                if (ch == '~') pointer.Append("~0");
                else if (ch == '/') pointer.Append("~1");
                else pointer.Append(ch);
            }
        }
        return pointer.ToString();
    }

    private static TreeNode MakeNode(string label, Entry element, bool canExpand = true)
    {
        string kind = element.Value.ValueKind.ToString().ToLowerInvariant();
        if (label.Length > 160) label = label[..157] + "…";
        var n = new TreeNode(label + "  ·  " + kind) { Tag = element };
        if (canExpand && !JsonEdit.IsScalar(element.Value)) n.Nodes.Add("Loading fields");
        return n;
    }

    private static void AddChildren(TreeNode parent, Entry entry)
    {
        parent.Nodes.Clear();
        int i = 0;
        var address = entry.Address;
        if (entry.Value.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in entry.Value.EnumerateObject())
            {
                if (i++ == 250) { parent.Nodes.Add("More fields · search or use raw JSON"); break; }
                parent.Nodes.Add(MakeNode(p.Name, new Entry([..address,p.Name],p.Value)));
            }
        }
        if (entry.Value.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in entry.Value.EnumerateArray())
            {
                if (i == 250) { parent.Nodes.Add("More items · search or use raw JSON"); break; }
                string id = (i++).ToString(System.Globalization.CultureInfo.InvariantCulture);
                parent.Nodes.Add(MakeNode("[" + id + "]", new Entry([..address,id],child)));
            }
        }
    }

    private void SelectEntry(Entry? entry)
    {
        command.Clear();
        command.Enabled = entry?.Value.ValueKind == JsonValueKind.Number;
        activeField = entry;
        activeHint = FieldHintKind.Heuristic;
        if (entry != null && suggestions.Enabled)
        {
            buildingHints = true;
            try
            {
                suggestions.SelectedIndex = -1;
                for (int i = 0; i < suggestions.Items.Count; i++)
                    if (suggestions.Items[i] is Suggestion row && row.Hint.Address.SequenceEqual(entry.Address))
                    {
                        suggestions.SelectedIndex = i;
                        activeHint = row.Hint.Kind;
                        break;
                    }
            }
            finally { buildingHints = false; }
        }
        field.Text = entry is null ? "Select a field" : Pointer(entry.Address);
        bool scalar = entry is not null && JsonEdit.IsScalar(entry.Value);
        if (scalar)
        {
            string token = entry!.Value.GetRawText();
            if (token.Length <= 32000) value.Text = token;
            else { scalar = false; value.Text = "Large value · use the raw JSON editor."; }
        }
        else value.Text = entry == null ? "" : "Container · expand fields or use raw JSON.";
        value.ReadOnly = !scalar;
        apply.Enabled = scalar;
    }

    private void ApplyField()
    {
        var entry = activeField;
        if (entry is null || !apply.Enabled) return;
        try
        {
            if (activeHint == FieldHintKind.EngineSchema && !FieldSuggestions.TryParseGoldInput(value.Text))
            {
                PutStatus("Party gold needs a whole number from 0 to 99,999,999.", true);
                return;
            }
            if (entry.Value.ValueKind == JsonValueKind.Number)
            {
                using var replacement = JsonDocument.Parse(value.Text);
                if (replacement.RootElement.ValueKind != JsonValueKind.Number)
                    throw new InvalidDataException("Enter a number. Use Advanced JSON to change the value type.");
            }
            var next = JsonEdit.ReplaceScalar(raw.Text, entry.Address, value.Text);
            var before = raw.Text;
            raw.Text = next;
            lastEdit = before;
            undo.Enabled = true;
            DetectFields();
            for (int i = 0; i < suggestions.Items.Count; i++)
                if (suggestions.Items[i] is Suggestion row && row.Hint.Address.SequenceEqual(entry.Address))
                    suggestions.SelectedIndex = i;
            PutStatus("Changed field · save a copy to keep your edits.");
        }
        catch (Exception ex) when (IsInputError(ex)) { PutStatus("Field not updated · " + SafeError(ex), true); }
    }

    private void PutStatus(string text, bool warn = false)
    {
        status.Text = text; status.ForeColor = warn ? Warn : Muted;
    }

    private static bool IsInputError(Exception ex) =>
        ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException || ex is JsonException || ex is InvalidDataException;

    private static string SafeError(Exception ex) => ex switch
    {
        JsonException value => $"Invalid JSON near line {(value.LineNumber ?? 0) + 1}; check the syntax.",
        System.Text.DecoderFallbackException => "Read failed: invalid Unicode data.",
        UnauthorizedAccessException => "Access denied. Choose a readable file or writable location.",
        _ => ex.Message
    };

    private void ToggleMax()
    {
        if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
        else { MaximizedBounds = Screen.FromHandle(Handle).WorkingArea; WindowState = FormWindowState.Maximized; }
    }

    private void DragTitle()
    {
        if (WindowState != FormWindowState.Normal) return;
        ReleaseCapture();
        SendMessage(Handle, 0xA1, (nint)2, 0);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg != 0x84 || WindowState != FormWindowState.Normal || m.Result != 1) return;
        long pos = m.LParam.ToInt64();
        var mouse = PointToClient(new Point(unchecked((short)pos), unchecked((short)(pos >> 16))));
        const int edge = 6;
        bool left = mouse.X < edge, right = mouse.X >= ClientSize.Width - edge;
        bool top = mouse.Y < edge, bottom = mouse.Y >= ClientSize.Height - edge;
        m.Result = (nint)(top ? left ? 13 : right ? 14 : 12 : bottom ? left ? 16 : right ? 17 : 15 : left ? 10 : right ? 11 : 1);
    }

    [DllImport("user32.dll")] private static extern bool ReleaseCapture();
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern nint SendMessage(nint handle, uint message, nint wparam, nint lparam);

    internal void Smoke(string fixture)
    {
        smoke = true;
        if (!Visible || !IsHandleCreated || caption.IsDisposed || !min.Visible || !max.Visible || !quit.Visible || save.Enabled)
            throw new InvalidOperationException("Native form and custom chrome are not visible.");
        byte[] untouched = File.ReadAllBytes(fixture);
        var drop = new DataObject(DataFormats.FileDrop, new[] { fixture });
        var cue = new DragEventArgs(drop, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.None);
        var binding = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var enter = typeof(Control).GetMethod("OnDragEnter", binding)!;
        var complete = typeof(Control).GetMethod("OnDragDrop", binding)!;
        if (!raw.AllowDrop || !tree.AllowDrop || !open.AllowDrop || !AllowDrop)
            throw new InvalidOperationException("The whole editor is not ready to accept a drop.");
        enter.Invoke(raw, [cue]);
        if (cue.Effect != DragDropEffects.Copy)
            throw new InvalidOperationException("The raw editor rejected a single local file.");
        complete.Invoke(raw, [cue]);
        if (!detect.Enabled || !backup.Enabled || !suggestions.Enabled || this.drop.Visible)
            throw new InvalidOperationException("Automatic report failed.");
        if (suggestions.Items.Count < 1 || suggestions.Items[0] is not Suggestion detected
            || detected.Hint.Category != "Currency" || detected.Hint.Kind != FieldHintKind.Heuristic)
            throw new InvalidOperationException("The generic dropped fixture did not produce only a likely currency field.");
        suggestions.SelectedIndex = 0;
        if (value.Text != "42") throw new InvalidOperationException("The suggested field did not select the fixture value.");
        command.Text = "add 1";
        PreviewCommand();
        if (value.Text != "43") throw new InvalidOperationException("Preview failed.");
        apply.PerformClick();
        undo.PerformClick();
        if (value.Text != "42") throw new InvalidOperationException("Undo failed.");
        value.Text = "43";
        apply.PerformClick();
        Reindex(true);
        if (!status.Text.StartsWith("Valid JSON", StringComparison.Ordinal))
            throw new InvalidOperationException("UI did not validate edited JSON.");
        if (save.BackColor != Accent || open.BackColor != Base)
            throw new InvalidOperationException("The active action did not update after opening a save.");
        if (!save.Focus() || !save.Focused)
            throw new InvalidOperationException("The primary action could not receive focus.");
        var normal = Size;
        Size = MinimumSize;
        PerformLayout();
        if (open.Top != save.Top || detect.Top != save.Top || backup.Top != save.Top || open.Parent == null || save.Right > open.Parent.ClientSize.Width)
            throw new InvalidOperationException("Primary actions overflow the compact window.");
        Size = normal;
        PerformLayout();
        var preview = Environment.GetEnvironmentVariable("SAVELANTERN_PREVIEW");
        if (!string.IsNullOrEmpty(preview))
        {
            using var image = new Bitmap(Width, Height);
            DrawToBitmap(image, new Rectangle(0, 0, Width, Height));
            image.Save(preview, System.Drawing.Imaging.ImageFormat.Png);
        }
        string folder = Path.Combine(Path.GetTempPath(), "SaveLantern-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string copy = Path.Combine(folder, "file-copy.json");
            SaveTo(copy);
            if (!File.ReadAllBytes(fixture).AsSpan().SequenceEqual(untouched))
                throw new InvalidOperationException("Original source changed.");
            OpenFile(copy);
            using var actual = JsonDocument.Parse(raw.Text);
            if (actual.RootElement.GetProperty("party").GetProperty("_gold").GetInt32() != 43)
                throw new InvalidOperationException("Reopened file did not retain the edit.");
        }
        finally { Directory.Delete(folder, recursive:true); }

        var engineFixture = Path.Combine(Path.GetDirectoryName(fixture)!, "mv-party.fixture.txt");
        string engineFolder = Path.Combine(Path.GetTempPath(), "SaveLantern-engine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(engineFolder);
        try
        {
            string slot = Path.Combine(engineFolder, "slot.rpgsave");
            string engineBackup = Path.Combine(engineFolder, "snapshot.rpgsave");
            string engineCopy = Path.Combine(engineFolder, "edited.rpgsave");
            byte[] baseline = File.ReadAllBytes(engineFixture);
            File.WriteAllBytes(slot, baseline);
            OpenFile(slot);
            if (!suggestions.Enabled) throw new InvalidOperationException("Engine scan failed.");
            File.WriteAllText(slot, "Source changed after opening");
            TryOpenFile(slot);
            if (!status.Text.Contains("Still editing slot.rpgsave", StringComparison.Ordinal))
                throw new InvalidOperationException("Unsupported input did not clearly identify the retained save.");
            detect.PerformClick();
            if (suggestions.Items.Count < 1 || suggestions.Items[0] is not Suggestion hit ||
                hit.Hint.Kind != FieldHintKind.EngineSchema || value.Text != "42" ||
                field.Text != "/party/_gold")
                throw new InvalidOperationException("Known party gold was not found or selected.");
            value.Text = "\"invalid\"";
            apply.PerformClick();
            if (!status.Text.StartsWith("Party gold needs", StringComparison.Ordinal))
                throw new InvalidOperationException("Known party gold accepted a non-number.");
            value.Text = "1500";
            apply.PerformClick();
            smokeBackupTarget = engineBackup;
            backup.PerformClick();
            smokeBackupTarget = null;
            if (!File.ReadAllBytes(engineBackup).AsSpan().SequenceEqual(baseline) ||
                File.ReadAllText(slot) != "Source changed after opening")
                throw new InvalidOperationException("Export Backup did not preserve the exact opening bytes separately.");
            SaveTo(engineCopy);
            OpenFile(engineCopy);
            using var output = JsonDocument.Parse(raw.Text);
            if (output.RootElement.GetProperty("party").GetProperty("_gold").GetInt32() != 1500)
                throw new InvalidOperationException("The gold edit did not survive re-opening the edited copy.");
        }
        finally { Directory.Delete(engineFolder, recursive:true); }

        min.PerformClick();
        if (WindowState != FormWindowState.Minimized) throw new InvalidOperationException("Minimize control failed.");
        WindowState = FormWindowState.Normal;
        max.PerformClick();
        if (WindowState != FormWindowState.Maximized) throw new InvalidOperationException("Maximize control failed.");
        max.PerformClick();
        if (WindowState != FormWindowState.Normal) throw new InvalidOperationException("Restore control failed.");
        quit.PerformClick();
        if (!IsDisposed && Visible) throw new InvalidOperationException("Close control failed.");
    }
}
