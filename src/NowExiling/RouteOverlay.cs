using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>Durchsichtiges Fenster über dem Spiel. Klicks gehen durch, es sendet nichts an das Spiel.</summary>
public sealed class RouteOverlay : Form
{
    // Fast schwarz statt grell, damit geglättete Kanten keinen farbigen Saum bekommen.
    private static readonly Color Key = Color.FromArgb(1, 2, 3);
    private static readonly Color LaterColor = Color.FromArgb(185, 180, 172);
    private static readonly Color DoneColor = Color.FromArgb(110, 215, 130);

    private readonly RouteTracker _tracker;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 500 };
    private string _note = "";

    /// <summary>Unsichtbar für Aufnahmen, damit das Programm nicht seine eigene Zeichnung erkennt.</summary>
    public bool HiddenFromCapture { get; private set; }

    public RouteOverlay(RouteTracker tracker, Rectangle game)
    {
        _tracker = tracker;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = game;
        DoubleBuffered = true;
        BackColor = TransparencyKey = Key;
        // Zeigt das Overlay nur über dem Spiel. Liest nicht den Bildschirm.
        _timer.Tick += (_, _) => Opacity = GameDetector.FindForeground() is null ? 0 : 1;
        _timer.Start();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x8000000;
            var p = base.CreateParams;
            p.ExStyle |= transparent | toolWindow | layered | noActivate;
            return p;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const uint excludeFromCapture = 0x11;
        HiddenFromCapture = SetWindowDisplayAffinity(Handle, excludeFromCapture);
    }

    public void ShowState(string note, Rectangle? game = null)
    {
        _note = note;
        if (game is { } bounds) Bounds = bounds;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.SingleBitPerPixelGridFit;
        PointF Screen(MapPoint p) => new((float)(p.X + _tracker.Shift.X), (float)(p.Y + _tracker.Shift.Y));

        var (steps, done) = (_tracker.Steps, _tracker.Done);
        var points = steps.Prepend(_tracker.Detonator).Select(Screen).ToArray();
        using var font = Theme.Ui(9, FontStyle.Bold);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        using var ink = new SolidBrush(Theme.Background);
        for (var i = 0; i < steps.Count; i++)
        {
            var color = i < done ? DoneColor : i == done ? Theme.Light : LaterColor;
            using var line = new Pen(color, i == done ? 3 : 2) { DashStyle = i < done ? DashStyle.Solid : DashStyle.Dash };
            g.DrawLine(line, points[i], points[i + 1]);
        }
        for (var i = 0; i < steps.Count; i++)
        {
            var color = i < done ? DoneColor : i == done ? Theme.Light : LaterColor;
            var c = points[i + 1];
            using var ring = new Pen(color, i == done ? 3 : 1.5f);
            var (rx, ry) = ((float)_tracker.Blast, (float)(_tracker.Blast / ExpeditionPlanner.Tilt));
            g.DrawEllipse(ring, c.X - rx, c.Y - ry, 2 * rx, 2 * ry);
            using var fill = new SolidBrush(color);
            var dot = font.Height * 0.65f;
            g.FillEllipse(fill, c.X - dot, c.Y - dot, 2 * dot, 2 * dot);
            g.DrawString($"{i + 1}", font, ink, c, center);
        }

        var status = done >= steps.Count ? "Alle Ladungen gelegt" : $"Nächste Ladung: {done + 1} von {steps.Count}";
        if (_note.Length > 0) status += $"\n{_note}";
        status += $"\n{HotKey.Name(Keys.F9)} prüfen   {HotKey.Name(Keys.F10)} gelegt   {HotKey.Name(Keys.F11)} beenden";
        var size = g.MeasureString(status, font);
        var box = new RectangleF((Width - size.Width) / 2 - 12, 12, size.Width + 24, size.Height + 12);
        using var back = new SolidBrush(Theme.Panel);
        using var text = new SolidBrush(Theme.Bright);
        g.FillRectangle(back, box);
        g.DrawString(status, font, text, box, center);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }

    [DllImport("user32.dll")]
    private static extern bool SetWindowDisplayAffinity(IntPtr hwnd, uint affinity);
}
