using System.Drawing.Drawing2D;

namespace NowExiling;

/// <summary>Wählbare Farbgebung.</summary>
public enum Design { Graphit, Schwarz, Hell }

/// <summary>Farben des gewählten Designs. Fenster übernehmen sie beim Öffnen.</summary>
public static class Theme
{
    private sealed record Palette(
        Color Background, Color Panel, Color Hover, Color Border, Color Faint, Color Muted, Color Text, Color Bright,
        Color Accent, Color AccentHover, Color OnAccent);

    private static Color Hex(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    private static readonly Palette[] Palettes =
    [
        new(Hex(0x1B1D21), Hex(0x25282E), Hex(0x30343C), Hex(0x363A43), Hex(0x555A64), Hex(0x8B919C), Hex(0xD3D6DC), Hex(0xF2F3F5),
            Hex(0x4F9CF9), Hex(0x74B2FF), Hex(0xFFFFFF)),
        new(Hex(0x0A0A0A), Hex(0x141414), Hex(0x222222), Hex(0x2A2A2A), Hex(0x454545), Hex(0x808080), Hex(0xD4D4D4), Hex(0xFAFAFA),
            Hex(0xFAFAFA), Hex(0xD4D4D4), Hex(0x0A0A0A)),
        new(Hex(0xF6F7F9), Hex(0xFFFFFF), Hex(0xE8ECF8), Hex(0xDADDE3), Hex(0xB4B9C2), Hex(0x727886), Hex(0x33363D), Hex(0x16181D),
            Hex(0x3B5BDB), Hex(0x5775EA), Hex(0xFFFFFF)),
    ];

    private static Palette _current = Palettes[0];

    public static bool IsDark { get; private set; } = true;

    public static void Apply(Design design)
    {
        // Eine unbekannte Zahl in der Einstellungsdatei fällt auf den Standard zurück.
        if (!Enum.IsDefined(design)) design = Design.Graphit;
        _current = Palettes[(int)design];
        IsDark = design != Design.Hell;
    }

    public static Color Background => _current.Background;
    public static Color Panel => _current.Panel;
    public static Color Hover => _current.Hover;
    public static Color Border => _current.Border;
    /// <summary>Für Gesperrtes und Leeres.</summary>
    public static Color Faint => _current.Faint;
    public static Color Muted => _current.Muted;
    public static Color Text => _current.Text;
    public static Color Bright => _current.Bright;
    public static Color Accent => _current.Accent;
    public static Color AccentHover => _current.AccentHover;
    public static Color OnAccent => _current.OnAccent;

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>Runde Ecken und ein Rand in der Farbe des Designs; ältere Windows-Versionen ignorieren das.</summary>
    public static void WindowFrame(Form form) => form.HandleCreated += (_, _) =>
    {
        int dark = IsDark ? 1 : 0, round = 2, border = ColorTranslator.ToWin32(Border);
        DwmSetWindowAttribute(form.Handle, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(form.Handle, 33, ref round, sizeof(int));
        DwmSetWindowAttribute(form.Handle, 34, ref border, sizeof(int));
    };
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
        e.TextColor = !e.Item.Enabled ? Theme.Muted : e.Item.Selected ? Theme.Bright : Theme.Text;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Theme.Muted;
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        var c = new Point(r.Left + r.Width / 2, r.Top + r.Height / 2);
        int d = r.Width / 4;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(Theme.Accent);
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
