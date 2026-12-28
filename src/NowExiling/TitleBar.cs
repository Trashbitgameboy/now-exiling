using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>
/// Eigene Fensterleiste in den Farben des Designs. Verschieben, Maximieren und Ziehen am oberen Rand
/// reicht sie an Windows weiter, damit sich das Fenster wie gewohnt verhält.
/// </summary>
internal sealed class TitleBar : Control
{
    private const int WmNcLButtonDown = 0xA1, HtCaption = 2, HtTop = 12;

    private readonly Form _form;
    private int _hover = -1;

    public TitleBar(Form form)
    {
        _form = form;
        Height = 36;
        Dock = DockStyle.Top;
        Margin = Padding.Empty;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw, true);
        form.Resize += (_, _) => Invalidate();
    }

    private int ButtonWidth => LogicalToDeviceUnits(46);

    // Von rechts gezählt: 0 Schließen, 1 Maximieren, 2 Minimieren.
    private int Buttons => _form is { MinimizeBox: true, MaximizeBox: true } ? 3 : 1;

    private int ButtonAt(Point at)
    {
        var index = (Width - 1 - at.X) / ButtonWidth;
        return index >= 0 && index < Buttons ? index : -1;
    }

    private bool OnTopEdge(Point at) =>
        _form.FormBorderStyle == FormBorderStyle.Sizable && _form.WindowState == FormWindowState.Normal && at.Y < LogicalToDeviceUnits(5);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = OnTopEdge(e.Location) ? Cursors.SizeNS : Cursors.Default;
        var hover = ButtonAt(e.Location);
        if (hover != _hover) { _hover = hover; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || ButtonAt(e.Location) >= 0 && !OnTopEdge(e.Location)) return;
        if (e.Clicks == 2) { ToggleMaximized(); return; }
        ReleaseCapture();
        SendMessage(_form.Handle, WmNcLButtonDown, OnTopEdge(e.Location) ? HtTop : HtCaption, 0);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        switch (ButtonAt(e.Location))
        {
            case 0: _form.Close(); break;
            case 1: ToggleMaximized(); break;
            case 2: _form.WindowState = FormWindowState.Minimized; break;
        }
    }

    private void ToggleMaximized()
    {
        if (!_form.MaximizeBox) return;
        _form.WindowState = _form.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Background);
        using var font = Theme.Ui(9);
        TextRenderer.DrawText(g, "now-exiling", font, new Rectangle(LogicalToDeviceUnits(14), 0, Width / 2, Height), Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var s = LogicalToDeviceUnits(5);
        for (var i = 0; i < Buttons; i++)
        {
            var area = new Rectangle(Width - (i + 1) * ButtonWidth, 0, ButtonWidth, Height);
            var hover = i == _hover;
            if (hover)
            {
                using var back = new SolidBrush(i == 0 ? Color.FromArgb(196, 43, 28) : Theme.Hover);
                g.FillRectangle(back, area);
            }
            using var pen = new Pen(hover ? i == 0 ? Color.White : Theme.Bright : Theme.Muted, Math.Max(1f, DeviceDpi / 96f));
            int x = area.X + area.Width / 2, y = area.Height / 2;
            if (i == 0) { g.DrawLine(pen, x - s, y - s, x + s, y + s); g.DrawLine(pen, x - s, y + s, x + s, y - s); }
            else if (i == 1) g.DrawRectangle(pen, x - s, y - s, 2 * s, 2 * s);
            else g.DrawLine(pen, x - s, y, x + s, y);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, nint wParam, nint lParam);
}

/// <summary>Fenster ohne die Titelleiste von Windows, aber mit dessen Rändern zum Ziehen.</summary>
public class CaptionlessForm : Form
{
    private const int WmNcCalcSize = 0x83;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg != WmNcCalcSize || m.WParam == 0 || FormBorderStyle == FormBorderStyle.None)
        {
            base.WndProc(ref m);
            return;
        }
        var before = Marshal.PtrToStructure<Rect>(m.LParam);
        base.WndProc(ref m);
        var after = Marshal.PtrToStructure<Rect>(m.LParam);
        // Oben bleibt kein Rand. Maximiert ragt das Fenster um die Randbreite über den Bildschirm hinaus.
        after.Top = before.Top + (IsZoomed(Handle) ? after.Left - before.Left : 0);
        Marshal.StructureToPtr(after, m.LParam, false);
        m.Result = 0;
    }

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr window);
}
