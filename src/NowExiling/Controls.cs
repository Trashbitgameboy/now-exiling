using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace NowExiling;

internal static class Shapes
{
    public static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

/// <summary>Schalter statt Häkchen. Bleibt eine CheckBox, also mit Tastatur bedienbar.</summary>
internal sealed class ToggleSwitch : CheckBox
{
    public ToggleSwitch()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        AutoSize = false;
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float h = Font.Height, w = h * 2;
        var track = new RectangleF(Width - w - 2, (Height - h) / 2f, w, h);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, (int)track.Left - 8, Height), ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        using var path = Shapes.Rounded(track, h / 2);
        using var fill = new SolidBrush(Checked ? Theme.Accent : Theme.Border);
        g.FillPath(fill, path);
        var knob = h - 6;
        using var dot = new SolidBrush(Checked ? Theme.OnAccent : Theme.Muted);
        g.FillEllipse(dot, Checked ? track.Right - knob - 3 : track.Left + 3, track.Top + 3, knob, knob);
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Theme.Bright);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>Gefüllter Knopf mit runden Ecken.</summary>
internal sealed class AccentButton : Button
{
    private bool _hover;

    /// <summary>Zurückhaltend gefüllt, für Knöpfe neben der Hauptaktion.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Secondary { get; init; }

    public AccentButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        Cursor = Cursors.Hand;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Background);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var path = Shapes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1, Height - 1), Math.Min(Height / 4f, LogicalToDeviceUnits(10)));
        using var fill = new SolidBrush(Secondary ? (_hover ? Theme.Hover : Theme.Panel) : _hover ? Theme.AccentHover : Theme.Accent);
        g.FillPath(fill, path);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Secondary ? Theme.Bright : Theme.OnAccent,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4));
    }
}

/// <summary>Eingabefeld mit Innenabstand; der Rahmen wird bei Fokus golden.</summary>
internal sealed class InputField : Panel
{
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TextBox Box { get; } = new()
    {
        BorderStyle = BorderStyle.None, BackColor = Theme.Panel, ForeColor = Theme.Bright,
        Anchor = AnchorStyles.Left | AnchorStyles.Right,
    };

    public InputField()
    {
        BackColor = Theme.Panel;
        DoubleBuffered = ResizeRedraw = true;
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
        Click += (_, _) => Box.Focus();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        var pad = Height / 4;
        Box.SetBounds(pad, (Height - Box.Height) / 2, Width - 2 * pad, Box.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(Box.Focused ? Theme.Accent : Theme.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
