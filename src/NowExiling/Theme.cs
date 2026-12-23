using System.Drawing.Drawing2D;

namespace NowExiling;

/// <summary>Dunkle, flache Farben mit Gold als Akzent.</summary>
public static class Theme
{
    public static readonly Color Background = Color.FromArgb(20, 19, 18);
    public static readonly Color Panel = Color.FromArgb(31, 29, 27);
    public static readonly Color Hover = Color.FromArgb(48, 44, 39);
    public static readonly Color Gold = Color.FromArgb(175, 140, 82);
    public static readonly Color Light = Color.FromArgb(232, 205, 140);
    public static readonly Color Text = Color.FromArgb(200, 192, 178);
    public static readonly Color Muted = Color.FromArgb(130, 124, 115);
    public static readonly Color Border = Color.FromArgb(62, 58, 53);
    public static readonly Color Bright = Color.FromArgb(240, 236, 228);

    public static Font Ui(float size, FontStyle style = FontStyle.Regular) => new("Segoe UI", size, style);

    public static Icon AppIcon(Size size)
    {
        using var stream = typeof(Theme).Assembly.GetManifestResourceStream("app.ico")!;
        return new Icon(stream, size);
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
        public override Color MenuItemBorder => Theme.Hover;
        public override Color MenuBorder => Theme.Border;
        public override Color SeparatorDark => Theme.Border;
        public override Color SeparatorLight => Theme.Panel;
    }
}
