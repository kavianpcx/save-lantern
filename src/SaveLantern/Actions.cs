using System.Text.Json;
using SaveLantern.Core;

namespace SaveLantern;

internal sealed partial class EditorForm
{
    private void Say(string message, bool error = false)
    {
        status = message;
        warning = error;
        Invalidate();
    }

    private void Guard(Action action)
    {
        try { action(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
        {
            Say(ex is JsonException j ? $"Invalid value near line {j.LineNumber + 1}. Check your input." : ex.Message, true);
        }
    }

    private bool Pending => selected != null && !value.ReadOnly && value.Text != selected.Display;
    private bool CanLeave() => smoke || (draft == saved && !rawChanged && !Pending) ||
        MessageBox.Show(this, "Discard your unsaved changes?", "Save Lantern", MessageBoxButtons.YesNo,
            MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    private void Wire(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += (_, e) =>
        {
            e.Effect = e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } ? DragDropEffects.Copy : DragDropEffects.None;
            drop.Visible = e.Effect == DragDropEffects.Copy;
        };
        c.DragLeave += (_, _) => drop.Visible = false;
        c.DragDrop += (_, e) =>
        {
            drop.Visible = false;
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files) TryOpenFile(files[0]);
            else Say("Drop a single save file.", true);
        };
        foreach (Control child in c.Controls) Wire(child);
    }

    private void Pick(bool referenceOnly)
    {
        using var picker = new OpenFileDialog { Title = referenceOnly ? "Choose an earlier save for comparison" : "Open a save", Filter = "All files|*.*" };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        if (referenceOnly) CompareWith(picker.FileName);
        else TryOpenFile(picker.FileName);
    }

    internal void TryOpenFile(string path) => Guard(() =>
    {
        if (!CanLeave()) return;
        var file = SaveDocument.Load(path);
        var parsed = new SaveIndex(file.Json, file.Format);
        document = file;
        source = path;
        draft = saved = file.Json;
        index = parsed;
        earlier = null;
        rawChanged = false;
        selected = null;
        pins.Clear();
        labels.Clear();
        history.Clear();
        history.Add(draft);
        position = 0;
        Switch(parsed.Fields.Values.Any(f => f.Category != null) ? 0 : 1);
        Say(tab == 0 ? "Likely labels are guesses. Check the field before editing." : "No recognized stats. Search for a number you know or explore All fields.");
    });

    private void CompareWith(string path)
    {
        var file = SaveDocument.Load(path);
        earlier = new SaveIndex(file.Json, file.Format);
        reference = Path.GetFileName(path);
        busy = true;
        comparison.SelectedItem = "Changed";
        busy = false;
        RefreshList();
        if (!warning) Say("Comparing matching paths only. Check that the saves use the same slots and item order.");
    }

    private void ClearScan()
    {
        earlier = null;
        Switch(1);
    }

    private void Switch(int i)
    {
        if (rawChanged) { CommitRaw(); if (rawChanged) return; }
        if (Pending) { Say("Apply the new value first or press Esc to cancel.", true); return; }
        tab = i;
        busy = true;
        search.Clear();
        search.PlaceholderText = i == 1 ? "Exact number or blank" : "Search name or path";
        comparison.SelectedIndex = 0;
        if (i == 4) raw.Text = draft;
        busy = false;
        RefreshList();
    }

    private void RefreshList(string? keep = null, bool first = true)
    {
        if (index == null) return;
        busy = true;
        if (first) page = 0;
        var q = search.Text.Trim();
        matches = [];
        Say(tab switch
        {
            0 => "Select a likely stat. Use Value scanner if you know the number.",
            1 => "Enter the current number. Compare an earlier save to filter by change.",
            2 => "Select a value to edit it. Text needs no quotation marks.",
            3 => "Pinned fields stay here until you open a different save.",
            _ => "Apply JSON before saving. Undo restores the previous draft."
        });
        Guard(() =>
        {
            IEnumerable<SaveField> entries = tab switch
            {
                0 => index.Fields.Values.Where(f => f.Category != null).OrderByDescending(f => f.Verified).ThenByDescending(f => f.Category == "Currency"),
                1 => index.Scan(q, comparison.Text, earlier),
                2 => index.Fields.Values,
                3 => index.Fields.Values.Where(f => pins.Contains(f.Pointer)),
                _ => []
            };
            if (tab != 1 && q != "") entries = entries.Where(f => LabelFor(f).Contains(q, StringComparison.OrdinalIgnoreCase) || f.Pointer.Contains(q, StringComparison.OrdinalIgnoreCase));
            matches = entries.ToArray();
        });
        int found = Array.FindIndex(matches, f => f.Pointer == keep);
        if (found >= 0) page = found / PageSize;
        page = Math.Clamp(page, 0, Math.Max(0, (matches.Length - 1) / PageSize));
        results.BeginUpdate();
        results.Items.Clear();
        foreach (var f in matches.Skip(page * PageSize).Take(PageSize)) results.Items.Add(new Row(f));
        if (results.Items.Count > 0) results.SelectedIndex = found < 0 ? 0 : found % PageSize;
        results.EndUpdate();
        busy = false;
        SelectRow();
    }

    private void SelectRow()
    {
        busy = true;
        selected = (results.SelectedItem as Row)?.Field;
        command.Clear();
        value.Clear();
        if (selected != null)
        {
            var text = selected.Display;
            value.ReadOnly = text.Length > 32000 || text.IndexOfAny(['\n', '\r', '\0']) >= 0 || selected.Kind == JsonValueKind.Null;
            value.Text = value.ReadOnly ? "Use Advanced" : text;
            pin.Text = pins.Contains(selected.Pointer) ? "Unpin" : "Pin";
            apply.Enabled = !value.ReadOnly;
            if (!selected.Numeric && !value.ReadOnly) Say(selected.Kind == JsonValueKind.String ? "Edit text directly. No quotes needed." : "Enter true or false.");
        }
        busy = false;
        SetNavigation();
        Arrange();
    }

    private void SetNavigation()
    {
        bool enabled = !Pending;
        search.Enabled = results.Enabled = comparison.Enabled = compare.Enabled = reset.Enabled = enabled;
        nextPage.Enabled = previousPage.Enabled = pin.Enabled = rename.Enabled = enabled;
    }

    private string LabelFor(SaveField field) => labels.GetValueOrDefault(field.Pointer) ?? field.Title;

    private void Rename()
    {
        if (selected == null) return;
        using var dialog = new Form
        {
            Text = "Label this field",
            BackColor = Studio.Night,
            ForeColor = Studio.White,
            Font = Font,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false,
            MaximizeBox = false,
            ClientSize = new Size(S(430), S(174))
        };
        var line = new Label { Text = "Local nickname • Leave blank to restore the original", Bounds = R(18, 16, 400, 30) };
        var box = new TextBox
        {
            Text = labels.GetValueOrDefault(selected.Pointer, ""),
            MaxLength = 48,
            Bounds = R(18, 56, 390, 32),
            BackColor = Studio.Surface,
            ForeColor = Studio.White,
            AccessibleName = "Field nickname"
        };
        var ok = new StudioButton
        {
            Text = "Label and pin",
            Bounds = R(248, 108, 160, 40),
            DialogResult = DialogResult.OK,
            Tint = Studio.Lilac,
            Ink = Studio.Night
        };
        var cancel = new StudioButton { Text = "Cancel", Bounds = R(135, 108, 100, 40), DialogResult = DialogResult.Cancel };
        dialog.Controls.AddRange([line, box, ok, cancel]);
        dialog.AcceptButton = ok;
        dialog.CancelButton = cancel;
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        SetLabel(box.Text.Trim());
    }

    private void SetLabel(string name)
    {
        if (selected == null) return;
        if (name.Length == 0) labels.Remove(selected.Pointer);
        else
        {
            labels[selected.Pointer] = name;
            pins.Add(selected.Pointer);
        }
        pin.Text = pins.Contains(selected.Pointer) ? "Unpin" : "Pin";
        results.Invalidate();
        Say("Labels stay in this session and never change the save file.");
    }

    private void Calculate(string operation)
    {
        if (selected == null || !selected.Numeric) return;
        value.Text = QuickEdit.Preview(selected.Token, operation);
        Say($"Preview   {selected.Token}  →  {value.Text}     •     Apply change to keep it. Esc cancels.");
    }

    private void TogglePin()
    {
        if (selected == null) return;
        if (!pins.Add(selected.Pointer)) pins.Remove(selected.Pointer);
        pin.Text = pins.Contains(selected.Pointer) ? "Unpin" : "Pin";
        if (tab == 3) RefreshList();
        results.Invalidate();
        Invalidate();
    }

    private void Apply()
    {
        if (selected == null || value.ReadOnly) return;
        var next = selected.Replace(draft, value.Text);
        Commit(next);
        Say("Change applied. Choose Save copy to write the edited file.");
    }

    private void CommitRaw()
    {
        if (rawChanged) Commit(raw.Text);
        Say("Valid JSON. Ready to save a copy.");
    }

    private void Commit(string next)
    {
        var parsed = new SaveIndex(next, document!.Format);
        rawChanged = false;
        history.RemoveRange(position + 1, history.Count - position - 1);
        history.Add(next);
        while (history.Count > 2 && (history.Count > 21 || history.Sum(x => (long)x.Length) > 16000000)) history.RemoveAt(0);
        position = history.Count - 1;
        draft = next;
        index = parsed;
        RefreshList(selected?.Pointer);
    }

    private void StepHistory(int delta)
    {
        if (Pending) { Say("Press Esc to cancel your preview before using history.", true); return; }
        position += delta;
        draft = history[position];
        index = new SaveIndex(draft, document!.Format);
        busy = true;
        if (tab == 4) raw.Text = draft;
        busy = false;
        RefreshList(selected?.Pointer);
        Say(delta < 0 ? "Edit undone." : "Edit restored.");
    }

    private void Export(bool original)
    {
        if (document == null) return;
        if (!original)
        {
            if (rawChanged) CommitRaw();
            if (Pending) { Say("Choose Apply change first or press Esc to cancel.", true); return; }
        }
        using var dialog = new SaveFileDialog
        {
            Title = original ? "Back up the untouched original" : "Save a new edited copy",
            InitialDirectory = Path.GetDirectoryName(source),
            FileName = Path.GetFileNameWithoutExtension(source) + (original ? "-backup" : "-edited") + document.Extension,
            DefaultExt = document.Extension.TrimStart('.'),
            AddExtension = document.Extension.Length > 0,
            Filter = "Save file|*.*",
            OverwritePrompt = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) WriteTo(dialog.FileName, original);
    }

    private void WriteTo(string path, bool original)
    {
        if (original) document!.ExportBackup(path);
        else { document!.WriteCopy(path, draft); saved = draft; }
        Say((original ? "Original backed up to " : "Edited copy saved to ") + path);
    }
}
