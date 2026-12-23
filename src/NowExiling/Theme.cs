using System.Drawing.Drawing2D;

namespace NowExiling;

/// <summary>Farben und Schriften im Stil der Item-Fenster aus Path of Exile.</summary>
public static class Theme
{
    public static readonly Color Background = Color.FromArgb(14, 12, 11);
    public static readonly Color Panel = Color.FromArgb(26, 22, 19);
    public static readonly Color Hover = Color.FromArgb(58, 44, 30);
    public static readonly Color Gold = Color.FromArgb(175, 140, 82);
    public static readonly Color Light = Color.FromArgb(232, 205, 140);
    public static readonly Color Text = Color.FromArgb(200, 192, 178);
    public static readonly Color Muted = Color.FromArgb(120, 112, 100);

    public static Font Serif(float size, FontStyle style = FontStyle.Regular) => new("Palatino Linotype", size, style);

    public static Icon AppIcon(Size size)
    {
        using var stream = typeof(Theme).Assembly.GetManifestResourceStream("app.ico")!;
        return new Icon(stream, size);
    }

    /// <summary>Doppelter Goldrahmen mit kleinen Rauten in den Ecken.</summary>
    public static void DrawFrame(Graphics g, Rectangle r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var outer = new Pen(Gold, 2);
        using var inner = new Pen(Color.FromArgb(90, Gold), 1);
        r.Inflate(-7, -7);
        g.DrawRectangle(outer, r);
        g.DrawRectangle(inner, Rectangle.Inflate(r, -4, -4));
        using var brush = new SolidBrush(Light);
        foreach (var p in new[] { new Point(r.Left, r.Top), new(r.Right, r.Top), new(r.Left, r.Bottom), new(r.Right, r.Bottom) })
            g.FillPolygon(brush, new Point[] { new(p.X, p.Y - 5), new(p.X + 5, p.Y), new(p.X, p.Y + 5), new(p.X - 5, p.Y) });
    }
}

public class ThemeMenuRenderer : ToolStripProfessionalRenderer
{
    public ThemeMenuRenderer() : base(new Colors()) => RoundedEdges = false;

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = !e.Item.Enabled ? Theme.Muted : e.Item.Selected ? Theme.Light : Theme.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Theme.Gold;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        var c = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
        int d = r.Width / 4;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(Theme.Light);
        e.Graphics.FillPolygon(brush, new Point[] { new(c.X, c.Y - d), new(c.X + d, c.Y), new(c.X, c.Y + d), new(c.X - d, c.Y) });
    }

    private class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Panel;
        public override Color ImageMarginGradientBegin => Theme.Panel;
        public override Color ImageMarginGradientMiddle => Theme.Panel;
        public override Color ImageMarginGradientEnd => Theme.Panel;
        public override Color MenuItemSelected => Theme.Hover;
        public override Color MenuItemBorder => Theme.Gold;
        public override Color MenuBorder => Theme.Gold;
        public override Color SeparatorDark => Theme.Gold;
        public override Color SeparatorLight => Theme.Panel;
    }
}
