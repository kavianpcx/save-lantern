using SaveLantern.Core;

namespace SaveLantern;

internal sealed partial class EditorForm
{
    internal void Smoke(string fixture)
    {
        smoke = true;
        void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason + " / " + status);
        }
        void Capture(string name)
        {
            var path = Environment.GetEnvironmentVariable("SAVELANTERN_PREVIEW");
            if (string.IsNullOrEmpty(path)) return;
            using var image = new Bitmap(ClientSize.Width, ClientSize.Height);
            using (var g = Graphics.FromImage(image))
            {
                OnPaint(new PaintEventArgs(g, ClientRectangle));
                foreach (Control c in Controls)
                {
                    if (!c.Visible) continue;
                    using var part = new Bitmap(c.Width, c.Height);
                    c.DrawToBitmap(part, new Rectangle(Point.Empty, c.Size));
                    g.DrawImageUnscaled(part, c.Location);
                }
            }
            image.Save(Path.Combine(Path.GetDirectoryName(path)!, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
        }
        Capture("welcome");
        var data = new DataObject(DataFormats.FileDrop, new[] { fixture });
        var ev = new DragEventArgs(data, 0, 0, 0, DragDropEffects.Copy, DragDropEffects.None);
        OnDragEnter(ev);
        Check(drop.Visible && ev.Effect == DragDropEffects.Copy, "Missing drop cue");
        OnDragDrop(ev);
        Check(Visible && results.Visible && selected?.Category == "Currency" && value.Text == "42", "Automatic report failed");
        pin.PerformClick();
        tabs[3].PerformClick();
        Check(matches.Length == 1, "Pin failed");
        SetLabel("Travel money");
        Check(LabelFor(selected!) == "Travel money" && !draft.Contains("Travel money"), "Nickname changed save");
        SetLabel("");
        tabs[0].PerformClick();
        command.Text = "add 1";
        preview.PerformClick();
        Check(value.Text == "43", "Preview failed");
        apply.PerformClick();
        undo.PerformClick();
        Check(value.Text == "42", "Undo failed");
        redo.PerformClick();
        Check(value.Text == "43", "Redo failed");
        Capture("ui-preview");
        tabs[1].PerformClick();
        search.Text = "43";
        CompareWith(fixture);
        comparison.SelectedItem = "Increased";
        Check(matches.Length == 1 && selected?.Pointer == "/party/_gold", "Comparison failed");
        Capture("scanner");
        comparison.SelectedItem = "Decreased";
        Check(matches.Length == 0, "False positive");
        tabs[2].PerformClick();
        search.Text = "player/name";
        Check(value.Text == "Alex", "Text selection failed");
        tabs[4].PerformClick();
        Check(raw.Visible && raw.Text.Contains("43"), "Advanced view failed");
        tabs[0].PerformClick();
        ClientSize = new Size(910, 660);
        Check(apply.Bottom < ClientSize.Height && results.Right < value.Left && save.Right <= ClientSize.Width, "Compact layout overflow");
        var folder = Directory.CreateTempSubdirectory("Lantern");
        try
        {
            var copy = Path.Combine(folder.FullName, "copy.json");
            WriteTo(copy, false);
            TryOpenFile(copy);
            Check(value.Text == "43" && File.ReadAllText(fixture).Contains("42"), "Copy failed");
            var slot = Path.Combine(folder.FullName, "slot.rpgsave");
            var baseline = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(fixture)!, "mv-party.fixture.txt"));
            File.WriteAllBytes(slot, baseline);
            TryOpenFile(slot);
            Check(selected?.Verified == true && value.Text == "42", "Schema match failed");
            File.WriteAllText(slot, "unsupported");
            TryOpenFile(slot);
            Check(warning && selected?.Verified == true, "Failed open lost draft");
            value.Text = "-1";
            apply.PerformClick();
            Check(warning && position == 0, "Gold validation failed");
            value.Text = "1500";
            apply.PerformClick();
            var backupPath = Path.Combine(folder.FullName, "backup.rpgsave");
            WriteTo(backupPath, true);
            Check(File.ReadAllBytes(backupPath).SequenceEqual(baseline), "Backup mismatch");
            var target = Path.Combine(folder.FullName, "edit.rpgsave");
            WriteTo(target, false);
            TryOpenFile(target);
            Check(value.Text == "1500", "Edited party failed");
        }
        finally { folder.Delete(true); }
    }
}
