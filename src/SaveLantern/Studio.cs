using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace SaveLantern;

internal static class Studio
{
    internal static readonly Color Night = C(0x10121d), Surface = C(0x1b1e2d), Line = C(0x34384d),
        White = C(0xf6f5ff), Lilac = C(0xb69bff), Muted = C(0xb3b6cf), Gold = C(0xffc478),
        Mint = C(0x68e4c4), Rose = C(0xff8b9b), Active = C(0x342e51);
    internal static Color C(int rgb) => Color.FromArgb(rgb >> 16, (rgb >> 8) & 255, rgb & 255);

    internal static void Box(this Graphics g, Color color, Rectangle r, int radius = 10)
    {
        if (r.Width < 1 || r.Height < 1) return;
        using var brush = new SolidBrush(color);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.FillRoundedRectangle(brush, r, new Size(radius, radius));
    }

    internal static void Write(this Graphics g, string s, Rectangle rect, int size, Color color,
        bool bold = false, ContentAlignment align = ContentAlignment.MiddleLeft)
    {
        using var font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter;
        if (align == ContentAlignment.MiddleCenter) flags |= TextFormatFlags.HorizontalCenter;
        if (align == ContentAlignment.MiddleRight) flags |= TextFormatFlags.Right;
        TextRenderer.DrawText(g, s, font, rect, color, flags);
    }

    // An original dusk landscape behind the workspace header.
    internal static void Landscape(Graphics g, Rectangle r)
    {
        var state = g.Save();
        g.SetClip(r);
        using var sky = new LinearGradientBrush(r, C(0x322962), C(0xe18291), 90);
        g.FillRectangle(sky, r);
        int h = r.Height, w = r.Width;
        g.TranslateTransform(r.X, r.Y);
        var random = new Random(122);
        for (int i = 0; i < 100; i++)
            g.FillRectangle(Brushes.Lavender, random.Next(w), random.Next(h * 2 / 3), 2, 2);
        bool wide = h > w / 4;
        int diameter = wide ? h / 5 : h * 3 / 5;
        int x = wide ? w * 4 / 5 : w - h * 2;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var sun = new SolidBrush(Gold);
        g.FillEllipse(sun, x, wide ? h/3 : h/5, diameter, diameter);
        for (int layer = 0; layer < 3; layer++)
        {
            using var brush = new SolidBrush(new[] { C(0x745080), C(0x463765), C(0x24243e) }[layer]);
            var pts = new List<Point> { new(0, h) };
            for (int col = 0; col < w + h; col += Math.Max(1, h / (wide ? 8 : 3)))
            {
                int y = h * ((wide ? 61 : 54) + layer * 14 + random.Next(-13, 12)) / 100;
                pts.Add(new(col, y));
                if (layer == 2)
                    for (int i = 0; i < 4; i++)
                    {
                        int px = col + i * h / (wide ? 32 : 12);
                        int height = wide ? random.Next(h / 15, h / 4) : random.Next(h / 8, h / 2);
                        for (int n=0; n<4; n++)
                        {
                            int top=y-height+n*height/5, span=height*(n+2)/20;
                            int bottom=n==3 ? h : top+height/2;
                            g.FillPolygon(brush, new Point[] { new(px,top),new(px-span,bottom),new(px+span,bottom) });
                        }
                    }
            }
            pts.Add(new(w + h, h));
            g.FillPolygon(brush, pts.ToArray());
        }
        using var veil = new LinearGradientBrush(new Rectangle(0, 0, w, h), C(0x24243e), Color.Transparent, 0f);
        veil.InterpolationColors = new ColorBlend { Colors = [C(0x24243e), C(0x24243e), Color.Transparent], Positions = [0f, .39f, 1f] };
        g.FillRectangle(veil, 0, 0, w, h);
        if (wide)
        {
            using var shade = new SolidBrush(Color.FromArgb(110,Night));
            g.FillRoundedRectangle(shade,new Rectangle(w/2-w*29/100,h/2-h*29/100,w*58/100,h*58/100),new Size(24,24));
        }
        g.Restore(state);
    }
}

internal sealed class StudioButton : Button
{
    internal Color Tint = Studio.Surface, Ink = Studio.White;
    internal bool Selected;
    public StudioButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        UseMnemonic = false;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent!.BackColor);
        int u = Math.Max(1, DeviceDpi / 96);
        var r = Rectangle.Inflate(ClientRectangle, -u, -u);
        var color = Selected ? Studio.Active : Tint;
        if (Enabled && ClientRectangle.Contains(PointToClient(MousePosition))) color = ControlPaint.Light(color, .14f);
        g.Box(color, r, 9 * u);
        g.Write(Text, r, 14 * DeviceDpi / 96, !Enabled ? Studio.C(0x81859d) : Selected ? Studio.Lilac : Ink, true, ContentAlignment.MiddleCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(r, -4, -4), Studio.White, color);
    }
}
