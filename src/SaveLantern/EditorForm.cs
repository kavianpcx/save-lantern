using System.Text.Json;
using SaveLantern.Core;
using static SaveLantern.Studio;

namespace SaveLantern;

internal sealed partial class EditorForm : Form
{
    private readonly ListBox results = new();
    private readonly TextBox search = new(), value = new(), command = new();
    private readonly RichTextBox raw = new();
    private readonly ComboBox comparison = new();
    private readonly Label drop = new();
    private readonly StudioButton open, save, backup, undo, redo, start, pin, rename, apply, preview, minus, plus, twice,
        compare, previousPage, nextPage, validate, reset;
    private readonly StudioButton[] tabs;
    private readonly Dictionary<string, string> labels = new();
    private readonly HashSet<string> pins = new();
    private readonly List<string> history = new();
    private SaveDocument? document;
    private SaveIndex? index, earlier;
    private string source = "", reference = "", status = "Your files stay on this computer.", saved = "", draft = "";
    private bool warning, busy, smoke, rawChanged;
    private int tab, page, position;
    private const int PageSize = 300;
    private SaveField[] matches = [];
    private SaveField? selected;
    private int S(int n) => (int)Math.Round(n * DeviceDpi / 96d);
    private int W => ClientSize.Width * 96 / DeviceDpi;
    private int H => ClientSize.Height * 96 / DeviceDpi;
    private Rectangle R(int x, int y, int w, int h) => new(S(x), S(y), S(w), S(h));
    private int Side => W - 350;
    private int ListTop => tab == 1 ? 284 : 230;

    public EditorForm()
    {
        Text = "Save Lantern";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10);
        BackColor = Night;
        ForeColor = White;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = SizeFromClientSize(new Size(S(910), S(660)));
        ClientSize = new Size(S(1150), S(770));
        DoubleBuffered = true;
        ResizeRedraw = true;
        KeyPreview = true;
        StudioButton Btn(string text, Action click, Color? tint = null, Color? ink = null)
        {
            var b = new StudioButton { Text = text, Tint = tint ?? Surface, Ink = ink ?? White };
            b.Click += (_, _) => Guard(click);
            Controls.Add(b);
            return b;
        }
        open = Btn("Open save", () => Pick(false));
        backup = Btn("Backup", () => Export(true));
        undo = Btn("Undo", () => StepHistory(-1));
        redo = Btn("Redo", () => StepHistory(1));
        save = Btn("Save copy", () => Export(false), Gold, Night);
        start = Btn("Choose a save", () => Pick(false), Gold, Night);
        tabs = new[] { "Overview", "Value scanner", "All fields", "Pinned", "Advanced" }.Select((name, i) => Btn(name, () => Switch(i), Night, Muted)).ToArray();
        compare = Btn("Compare save", () => Pick(true), Active, Lilac);
        reset = Btn("Clear", ClearScan);
        previousPage = Btn("‹", () => { page--; RefreshList(null, false); });
        nextPage = Btn("›", () => { page++; RefreshList(null, false); });
        previousPage.AccessibleName = "Previous results";
        nextPage.AccessibleName = "Next results";
        rename = Btn("Label", Rename, Active, Lilac);
        pin = Btn("Pin", TogglePin, Active, Lilac);
        minus = Btn("− 1", () => Calculate("subtract 1"));
        plus = Btn("+ 10", () => Calculate("add 10"));
        twice = Btn("× 2", () => Calculate("multiply 2"));
        preview = Btn("Preview", () => Calculate(command.Text), Active, Lilac);
        apply = Btn("Apply change", Apply, Lilac, Night);
        validate = Btn("Apply JSON", CommitRaw, Lilac, Night);
        foreach (var box in new[] { search, value, command })
        {
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Surface;
            box.ForeColor = White;
            Controls.Add(box);
        }
        search.AccessibleName = "Search fields";
        search.MaxLength = 512;
        value.AccessibleName = "New value";
        value.MaxLength = 32000;
        value.Font = new Font("Segoe UI", 14, FontStyle.Bold);
        value.TextChanged += (_, _) =>
        {
            if (busy) return;
            SetNavigation();
            if (Pending) Say("Apply this change or press Esc to cancel before moving to another field.");
        };
        command.AccessibleName = "Whole number command";
        command.PlaceholderText = "add 50 or set 100";
        command.MaxLength = 160;
        command.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Guard(() => Calculate(command.Text)); } };
        value.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Guard(Apply); } };
        search.TextChanged += (_, _) => { if (!busy) RefreshList(); };
        comparison.DropDownStyle = ComboBoxStyle.DropDownList;
        comparison.FlatStyle = FlatStyle.Flat;
        comparison.BackColor = Line;
        comparison.ForeColor = White;
        comparison.DrawMode=DrawMode.OwnerDrawFixed;
        comparison.ItemHeight=S(24);
        comparison.DrawItem+=(_,e)=>{
            if(e.Index<0)return;
            using var bg=new SolidBrush(e.State.HasFlag(DrawItemState.Selected)?Active:Line);
            e.Graphics.FillRectangle(bg,e.Bounds);
            e.Graphics.Write(comparison.Items[e.Index]!.ToString()!,Rectangle.Inflate(e.Bounds,-4,0),S(14),White);
        };
        comparison.AccessibleName = "Current compared with earlier save";
        comparison.Items.AddRange(["Any", "Changed", "Increased", "Decreased", "Unchanged"]);
        comparison.SelectedIndex = 0;
        comparison.SelectedIndexChanged += (_, _) => { if (!busy) RefreshList(); };
        results.DrawMode = DrawMode.OwnerDrawFixed;
        results.BorderStyle = BorderStyle.None;
        results.IntegralHeight = false;
        results.BackColor = Night;
        results.ForeColor = White;
        results.AccessibleName = "Save values";
        results.DrawItem += DrawRow;
        results.SelectedIndexChanged += (_, _) => { if (!busy) SelectRow(); };
        results.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) value.Focus(); };
        raw.BorderStyle = BorderStyle.None;
        raw.MaxLength = SaveDocument.Limit;
        raw.Font = new Font("Consolas", 11);
        raw.ForeColor = White;
        raw.BackColor = Surface;
        raw.DetectUrls = false;
        raw.AccessibleName = "Advanced JSON";
        raw.TextChanged += (_, _) => { if (!busy) { rawChanged = true; undo.Enabled = redo.Enabled = false; Invalidate(); } };
        drop.Text = "Release one save to open it";
        drop.ForeColor = Night;
        drop.BackColor = Gold;
        drop.TextAlign = ContentAlignment.MiddleCenter;
        drop.Font = new Font("Segoe UI", 16, FontStyle.Bold);
        drop.Visible = false;
        Controls.AddRange([comparison, results, raw, drop]);
        drop.BringToFront();
        Wire(this);
        SizeChanged += (_, _) => Arrange();
        DpiChanged += (_, _) => Arrange();
        FormClosing += (_, e) => e.Cancel = !CanLeave();
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape && rawChanged)
            {
                busy = true;
                raw.Text = draft;
                busy = rawChanged = false;
                Arrange();
                Say("Unapplied JSON discarded.");
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Escape && Pending) { SelectRow(); Say("Preview cancelled."); e.SuppressKeyPress = true; }
            if (!e.Control) return;
            Action? action = e.KeyCode switch
            {
                Keys.O => () => Pick(false),
                Keys.S when document != null => () => Export(false),
                Keys.F when document != null && tab != 4 => () => search.Focus(),
                Keys.Enter when document != null => () => { if (tab == 4) CommitRaw(); else Apply(); }
                ,
                _ => null
            };
            if (action != null) { e.SuppressKeyPress = true; Guard(action); }
        };
        Arrange();
    }

    private void Arrange()
    {
        if (WindowState == FormWindowState.Minimized) return;
        bool loaded = document != null, list = loaded && tab != 4, scan = list && tab == 1;
        bool edit = list && selected != null, number = edit && selected!.Numeric;
        int x = Side, y = ListTop;
        void At(Control c, bool show, int a, int b, int w, int h)
        {
            c.Visible = show;
            if (show) c.Bounds = R(a, b, w, h);
        }
        SuspendLayout();
        At(open, loaded, W - 540, 13, 105, 38);
        At(backup, loaded, W - 427, 13, 95, 38);
        At(undo, loaded, W - 312, 13, 72, 38);
        At(redo, loaded, W - 234, 13, 72, 38);
        undo.Enabled = position > 0 && !rawChanged;
        redo.Enabled = position < history.Count - 1 && !rawChanged;
        At(save, loaded, W - 142, 12, 120, 40);
        At(start, !loaded, W / 2 - 92, H / 2 + 68, 184, 48);
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].Selected = tab == i;
            tabs[i].Invalidate();
            At(tabs[i], loaded, 24 + i * 144, 155, 138, 39);
        }
        At(search, list, scan ? 97 : 101, 209, scan ? x - 435 : x - 292, 24);
        At(compare, scan, x - 304, 201, 133, 38);
        At(comparison, scan, x - 164, 207, 146, 30);
        At(reset, scan, x - 94, 244, 76, 32);
        At(results, list && matches.Length > 0, 24, y + 18, x - 42, Math.Max(60, H - y - 94));
        if (results.ItemHeight != S(62)) results.ItemHeight = S(62);
        At(previousPage, list && page > 0, x - 100, H - 73, 36, 32);
        At(nextPage, list && (page + 1) * PageSize < matches.Length, x - 58, H - 73, 36, 32);
        At(rename, edit, W - 194, 218, 73, 35);
        At(pin, edit, W - 117, 218, 76, 35);
        value.BackColor = command.BackColor = Line;
        At(value, edit, x + 34, 372, 256, 32);
        At(minus, number, x + 21, 420, 87, 36);
        At(plus, number, x + 117, 420, 87, 36);
        At(twice, number, x + 213, 420, 87, 36);
        At(command, number, x + 32, 496, 157, 24);
        At(preview, number, x + 204, 485, 96, 39);
        At(apply, edit, x + 20, number ? 542 : 435, 280, 46);
        At(validate, loaded && tab == 4, W - 166, 202, 140, 38);
        At(raw, loaded && tab == 4, 26, 252, W - 52, H - 302);
        drop.Bounds = R(0, 0, W, H);
        ResumeLayout();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        void TextAt(string s, int x, int y, int w, int h, int size, Color c, bool bold = false, bool center = false) =>
            g.Write(s, R(x, y, w, h), S(size), c, bold, center ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft);
        void Card(int x, int y, int w, int h, Color c) => g.Box(c, R(x, y, w, h), S(10));
        g.Clear(Night);
        g.DrawIcon(Icon!, R(24, 16, 32, 32));
        TextAt("Save Lantern", 67, 10, 165, 44, 21, White, true);
        TextAt("●   OFFLINE", 230, 12, 130, 42, 12, Mint, true);
        TextAt(status, 25, H - 37, W - 50, 32, 14, warning ? Rose : Muted);
        if (document == null)
        {
            Landscape(g, R(0, 65, W, H - 110));
            TextAt("Drop your save here", 0, H / 2 - 103, W, 64, 39, White, true, true);
            TextAt("Find money, health and more. Keep your original safe.", 0, H / 2 - 33, W, 38, 18, White, false, true);
            TextAt("JSON    /    Base64    /    GZip    /    RPG Maker MV & MZ", 0, H / 2 + 137, W, 38, 14, White, false, true);
            return;
        }
        Landscape(g, R(0, 64, W, 82));
        TextAt(Path.GetFileName(source) + (draft != saved || rawChanged ? "   •   Unsaved" : ""), 29, 69, W - 340, 39, 23, White, true);
        TextAt(SaveDocument.Describe(document.Format) + "     /     " + index!.Fields.Count + " fields" + (index.Limited ? "   •   Partial index" : "") + "     /     " + pins.Count + " pinned", 30, 108, W - 300, 26, 14, White);
        if (tab == 4)
        {
            TextAt(rawChanged ? "Unapplied JSON • Apply before switching tabs" : "Edit the full save here. Apply JSON checks its structure.", 28, 200, W - 210, 42, 15, Muted);
            return;
        }
        int x = Side;
        Card(24, 201, tab == 1 ? x - 346 : x - 196, 38, Surface);
        TextAt(tab==1 ? "VALUE" : "SEARCH",37,201,60,38,12,Lilac,true);
        if (tab == 1)
            TextAt(earlier == null ? "Compare with an earlier save to narrow the results." : "Current vs. " + reference + (earlier.Limited ? " (partial)" : ""), 28, 244, x - 130, 34, 14, Muted);
        else TextAt(matches.Length + " results", x - 160, 199, 136, 40, 14, Muted, true, true);
        if (matches.Length == 0)
            TextAt(tab == 3 ? "Pin a field to keep it here." : tab == 0 ? "No matches. Try Value scanner or All fields." : "No matches. Check the filter.", 26, 315, x - 48, 54, 16, Muted, false, true);
        TextAt(matches.Length == 0 ? "No results" : $"{page * PageSize + 1} – {Math.Min(matches.Length, (page + 1) * PageSize)} of {matches.Length}" + (index.Limited ? "    •    Partial index. Use Advanced for all data." : ""), 28, H - 73, x - 138, 33, 13, Muted);
        Card(x, 201, 326, H - 245, Surface);
        TextAt("FIELD EDITOR", x + 22, 218, 170, 34, 13, Lilac, true);
        if (selected == null) { TextAt("Select a field to edit", x + 22, 266, 280, 40, 18, Muted); return; }
        TextAt(LabelFor(selected), x + 22, 253, 280, 38, 23, White, true);
        TextAt(selected.Pointer, x + 22, 291, 280, 26, 14, Muted);
        TextAt("Current    " + selected.Display, x + 22, 322, 280, 31, 15, Mint, true);
        Card(x + 20, 360, 280, 50, Line);
        if (selected.Numeric)
        {
            TextAt("QUICK COMMAND     /     add 50", x + 22, 457, 270, 27, 12, Muted, true);
            Card(x + 20, 485, 180, 39, Line);
        }
        if (H >= 715) TextAt("Apply, then save a new copy.", x + 22, 596, 280, 34, 14, Muted, false, true);
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || results.Items[e.Index] is not Row row) return;
        var f = row.Field;
        var g = e.Graphics;
        int y = e.Bounds.Y, w = e.Bounds.Width;
        bool chosen = e.State.HasFlag(DrawItemState.Selected);
        using var bg = new SolidBrush(Night);
        g.FillRectangle(bg, e.Bounds);
        g.Box(chosen ? Active : Surface, new Rectangle(0, y, w, S(57)), S(9));
        var (glyph, tint) = f.Category switch
        {
            "Currency" or "Party gold" => ("●", Gold),
            "Health" => ("♥", Rose),
            "Mana" => ("♦", C(0x7ecaff)),
            "Experience" => ("✦", Lilac),
            "Level" => ("↑", Lilac),
            "Inventory" => ("▣", Gold),
            "Stamina" or "Energy" => ("ϟ", Mint),
            null => ("#", Muted),
            _ => ("◆", Mint)
        };
        g.Box(C(0x25283b), new Rectangle(S(12), y + S(9), S(39), S(39)), S(10));
        g.Write(glyph, new Rectangle(S(12), y + S(8), S(39), S(39)), S(22), tint, true, ContentAlignment.MiddleCenter);
        g.Write((pins.Contains(f.Pointer) ? "★  " : "") + LabelFor(f), new Rectangle(S(65), y + S(4), w - S(288), S(25)), S(16), White, true);
        g.Write(f.Pointer, new Rectangle(S(65), y + S(29), w - S(224), S(22)), S(13), Muted);
        string label = f.Verified ? "Engine match" : f.Category != null ? "Likely" : f.Numeric ? "Unknown" : f.Kind.ToString();
        g.Write(label, new Rectangle(w - S(257), y + S(6), S(103), S(22)), S(12), f.Verified ? Mint : Muted, false, ContentAlignment.MiddleRight);
        bool paired = tab == 1 && earlier != null && earlier.Fields.ContainsKey(f.Pointer);
        g.Write(f.Display, new Rectangle(w - S(145), y + S(3), S(126), S(paired ? 27 : 50)), S(18), chosen ? Lilac : White, true, ContentAlignment.MiddleRight);
        if (paired) g.Write("was " + earlier!.Fields[f.Pointer].Display, new Rectangle(w - S(145), y + S(30), S(126), S(20)), S(13), Muted, false, ContentAlignment.MiddleRight);
        if (chosen) g.Box(Lilac, new Rectangle(0, y + S(9), S(4), S(39)), 2);
    }

    private sealed record Row(SaveField Field)
    {
        public override string ToString() => Field.Title + "  " + Field.Display + "  " + Field.Pointer;
    }
}
