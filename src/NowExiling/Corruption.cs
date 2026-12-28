using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>Spielerei: überzieht alle Fenster des Programms mit Corruption wie die Karten in Path of Exile 2.</summary>
public static class Corruption
{
    public static bool Active { get; private set; }
    public static event Action? Changed;

    public static void Set(bool active)
    {
        if (Active == active) return;
        Active = active;
        Changed?.Invoke();
    }

    /// <summary>Lässt dieses Fenster mitmachen, solange es offen ist.</summary>
    public static void Attach(Form form)
    {
        CorruptionLayer? layer = null;
        void Refresh()
        {
            if (Active && layer is null && form.Visible)
            {
                layer = new CorruptionLayer(form);
                layer.FormClosed += (_, _) => layer = null;
                layer.Show(form);
            }
            layer?.Grow(Active);
        }
        form.Shown += (_, _) => Refresh();
        Changed += Refresh;
        form.FormClosed += (_, _) => Changed -= Refresh;
    }
}

/// <summary>Zeichnet nicht auf der ganzen Fläche Texte oder Knöpfe und nennt die Stellen, die frei bleiben sollen.</summary>
internal interface ISpared
{
    IEnumerable<Rectangle> Spared { get; }
}

/// <summary>
/// Durchsichtiges Fenster über einem anderen. Klicks gehen hindurch, das Fenster darunter bleibt normal bedienbar.
/// </summary>
internal sealed class CorruptionLayer : Form
{
    private const float GrowSeconds = 2.8f, ShrinkSeconds = 0.9f;

    private readonly Form _below;
    private readonly int _seed = Random.Shared.Next(10_000);
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 30 };
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private CorruptionArt? _art;
    private int[] _frame = [];
    private IntPtr _dc, _bitmap, _oldBitmap, _bits;
    private float _growth;
    private bool _growing = true;
    private TimeSpan _lastTick, _resized, _moved;
    private List<Rectangle> _spared = [];
    private bool _rebuild;

    public CorruptionLayer(Form below)
    {
        _below = below;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        Bounds = Area();
        below.Move += Follow;
        below.Resize += Follow;
        _timer.Tick += (_, _) => Animate();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var p = base.CreateParams;
            p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; // LAYERED, TRANSPARENT, TOOLWINDOW, NOACTIVATE
            return p;
        }
    }

    public void Grow(bool growing) => _growing = growing;

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Build();
        _timer.Start();
    }

    /// <summary>Alles unter der Titelleiste, die samt Knöpfen frei bleibt.</summary>
    private Rectangle Area() => _below.RectangleToScreen(_below.ClientRectangle);

    private void Follow(object? sender, EventArgs e)
    {
        if (_below.WindowState == FormWindowState.Minimized) return;
        var area = Area();
        if (area.Size != Size)
        {
            // Während des Ziehens ausblenden, neu berechnet wird erst danach.
            _art = null;
            _resized = _clock.Elapsed;
            Present(0);
        }
        Bounds = area;
    }

    private async void Build()
    {
        _resized = TimeSpan.Zero;
        var size = Size;
        if (size.Width < 1 || size.Height < 1) return;
        var scale = _below.DeviceDpi / 96f;
        var spared = Spared();
        _spared = spared;
        _rebuild = false;
        var art = await Task.Run(() => new CorruptionArt(size.Width, size.Height, scale, _seed, [.. spared]));
        // Inzwischen geschlossen oder wieder in der Größe geändert.
        if (IsDisposed || size != Size) return;
        CreateBitmap(size);
        _frame = new int[size.Width * size.Height];
        _art = art;
        _lastTick = _clock.Elapsed;
        Draw();
    }

    /// <summary>Lage aller sichtbaren Texte und Knöpfe.</summary>
    private List<Rectangle> Spared()
    {
        List<Rectangle> result = [];
        Collect(_below, _below.RectangleToScreen(_below.ClientRectangle));
        return result;

        void Collect(Control parent, Rectangle clip)
        {
            foreach (Control c in parent.Controls)
            {
                if (!c.Visible) continue;
                var whole = c.RectangleToScreen(new Rectangle(Point.Empty, c.Size));
                var visible = Rectangle.Intersect(clip, whole);
                if (visible.IsEmpty) continue;
                if (c is ISpared some) foreach (var area in some.Spared) Add(c.RectangleToScreen(area), visible);
                else if (c is Label label) Add(whole with { Width = Math.Min(whole.Width, label.PreferredWidth) }, visible);
                else if (c is InputField || c is not Panel && c.Controls.Count == 0) Add(whole, visible);
                if (c is ScrollableControl { VerticalScroll.Visible: true })
                    Add(Rectangle.FromLTRB(whole.Right - SystemInformation.VerticalScrollBarWidth, whole.Top, whole.Right, whole.Bottom), visible);
                if (c is ScrollableControl { HorizontalScroll.Visible: true })
                    Add(Rectangle.FromLTRB(whole.Left, whole.Bottom - SystemInformation.HorizontalScrollBarHeight, whole.Right, whole.Bottom), visible);
                if (c is not InputField) Collect(c, visible);
            }
        }

        void Add(Rectangle area, Rectangle clip)
        {
            area.Intersect(clip);
            if (area.IsEmpty) return;
            area.Offset(-Left, -Top);
            result.Add(area);
        }
    }

    /// <summary>Gibt Texte und Knöpfe sofort frei, wenn sich etwas verschoben hat, etwa beim Blättern. Neu gewachsen wird, sobald Ruhe ist.</summary>
    private void Watch(TimeSpan now)
    {
        var spared = Spared();
        if (!spared.SequenceEqual(_spared))
        {
            _spared = spared;
            (_rebuild, _moved) = (true, now);
            Draw();
        }
        else if (_rebuild && now - _moved > TimeSpan.FromMilliseconds(150)) Build();
    }

    private void Animate()
    {
        var now = _clock.Elapsed;
        var passed = (float)(now - _lastTick).TotalSeconds;
        _lastTick = now;
        if (_art is null)
        {
            if (!_growing) Close();
            else if (_resized > TimeSpan.Zero && now - _resized > TimeSpan.FromMilliseconds(200)) Build();
            return;
        }
        if (_below.WindowState != FormWindowState.Minimized) Watch(now);
        var before = _growth;
        _growth = Math.Clamp(_growth + (_growing ? passed / GrowSeconds : -passed / ShrinkSeconds), 0, 1);
        if (_growth == 0 && !_growing) { Close(); return; }
        if (_growth != before) Draw();
        // Ausgewachsen pulsiert es nur noch langsam. Dafür muss Windows nur die Deckkraft ändern.
        else Present(Pulse());
        _timer.Interval = _growth is > 0 and < 1 ? 30 : 60;
    }

    private byte Pulse() => (byte)(235 + 20 * Math.Cos(_clock.Elapsed.TotalSeconds * 1.6));

    private void Draw()
    {
        // Schnell herein, zum Ende hin langsamer.
        _art!.Render(MemoryMarshal.Cast<int, uint>(_frame.AsSpan()), 1 - (1 - _growth) * (1 - _growth));
        foreach (var spared in _spared)
        {
            var area = Rectangle.Intersect(spared, new Rectangle(Point.Empty, Size));
            for (var y = area.Top; y < area.Bottom; y++) _frame.AsSpan(y * Width + area.Left, area.Width).Clear();
        }
        Marshal.Copy(_frame, 0, _bits, _frame.Length);
        var size = Size;
        var source = Point.Empty;
        var blend = new Blend { Alpha = Pulse(), Format = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, _dc, ref source, 0, ref blend, 2);
    }

    private void Present(byte alpha)
    {
        var blend = new Blend { Alpha = alpha, Format = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref blend, 2);
    }

    private void CreateBitmap(Size size)
    {
        FreeBitmap();
        _dc = CreateCompatibleDC(IntPtr.Zero);
        // Negative Höhe: Die erste Zeile liegt oben.
        var info = new BitmapHeader { Size = 40, Width = size.Width, Height = -size.Height, Planes = 1, BitCount = 32 };
        _bitmap = CreateDIBSection(_dc, ref info, 0, out _bits, IntPtr.Zero, 0);
        _oldBitmap = SelectObject(_dc, _bitmap);
    }

    private void FreeBitmap()
    {
        if (_dc == IntPtr.Zero) return;
        SelectObject(_dc, _oldBitmap);
        DeleteObject(_bitmap);
        DeleteDC(_dc);
        _dc = IntPtr.Zero;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _below.Move -= Follow;
            _below.Resize -= Follow;
            _timer.Dispose();
        }
        FreeBitmap();
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Blend { public byte Operation, Flags, Alpha, Format; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapHeader
    {
        public int Size, Width, Height;
        public short Planes, BitCount;
        public int Compression, SizeImage, XPerMeter, YPerMeter, ColorsUsed, ColorsImportant;
    }

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, IntPtr position, ref Size size,
        IntPtr source, ref Point sourcePosition, int key, ref Blend blend, int flags);

    [DllImport("user32.dll")]
    private static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr screen, IntPtr position, IntPtr size,
        IntPtr source, IntPtr sourcePosition, int key, ref Blend blend, int flags);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateCompatibleDC(IntPtr dc);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapHeader info, int usage, out IntPtr bits, IntPtr section, int offset);

    [DllImport("gdi32.dll")]
    private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr item);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr dc);
}

/// <summary>
/// Schaltet die Corruption in allen Fenstern an und aus. Zeigt den Vaal Orb aus dem Spiel, der wie die Bilder der Unikate
/// erst geladen wird. Ohne Internet bleibt es bei einem selbst gezeichneten Knopf.
/// </summary>
internal sealed class CorruptionButton : CheckBox
{
    private static readonly ToolTip Tip = new();
    private bool _hover;
    private Bitmap? _vaalOrb;

    public CorruptionButton()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        AutoSize = false;
        AutoCheck = false;
        Size = new Size(52, 52);
        Cursor = Cursors.Hand;
        AccessibleName = "Corruption";
        Tip.SetToolTip(this, "Corruption");
        Checked = Corruption.Active;
        Corruption.Changed += Sync;
        LoadOrb();
    }

    private async void LoadOrb()
    {
        _vaalOrb = await UniqueArt.Load("Art/2DItems/Currency/CurrencyVaal");
        if (!IsDisposed) Invalidate();
    }

    private void Sync() => Checked = Corruption.Active;

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        Corruption.Set(!Corruption.Active);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Corruption.Changed -= Sync;
        base.Dispose(disposing);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        OnPaintBackground(e);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_vaalOrb is not null) DrawVaalOrb(g, _vaalOrb);
        else DrawSwirl(g);
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
    }

    /// <summary>Glüht, solange die Corruption an ist, sonst etwas dunkler.</summary>
    private void DrawVaalOrb(Graphics g, Bitmap image)
    {
        if (Checked)
        {
            using var path = new GraphicsPath();
            path.AddEllipse(ClientRectangle);
            using var glow = new PathGradientBrush(path) { CenterColor = Color.FromArgb(255, 235, 30, 24), SurroundColors = [Color.Transparent], FocusScales = new PointF(0.45f, 0.45f) };
            g.FillPath(glow, path);
        }
        var light = Checked ? 1.15f : _hover ? 1.05f : 0.78f;
        using var tint = new ImageAttributes();
        tint.SetColorMatrix(new ColorMatrix { Matrix00 = light, Matrix11 = light, Matrix22 = light });
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var size = Math.Min(Width, Height) * (_hover ? 0.96f : 0.88f);
        var area = Rectangle.Round(new RectangleF((Width - size) / 2, (Height - size) / 2, size, size));
        g.DrawImage(image, area, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, tint);
    }

    private void DrawSwirl(Graphics g)
    {
        var size = Math.Min(Width, Height) - 4f;
        var orb = new RectangleF((Width - size) / 2, (Height - size) / 2, size, size);
        using var path = new GraphicsPath();
        path.AddEllipse(orb);
        using var fill = new PathGradientBrush(path)
        {
            CenterPoint = new PointF(orb.X + size * 0.42f, orb.Y + size * 0.38f),
            CenterColor = Checked ? Color.FromArgb(214, 30, 34) : _hover ? Color.FromArgb(150, 18, 24) : Color.FromArgb(96, 10, 16),
            SurroundColors = [Color.FromArgb(22, 3, 6)],
        };
        g.FillPath(fill, path);

        // Drei Ranken, die sich zur Mitte drehen.
        var ink = Checked ? Color.FromArgb(18, 2, 4) : Color.FromArgb(226, 96, 88);
        var middle = new PointF(orb.X + size / 2, orb.Y + size / 2);
        for (var arm = 0; arm < 3; arm++)
        {
            PointF? last = null;
            for (var i = 0; i <= 18; i++)
            {
                var part = i / 18f;
                var angle = arm * MathF.Tau / 3 + part * 3.4f;
                var distance = size * (0.42f - 0.36f * part);
                var point = new PointF(middle.X + MathF.Cos(angle) * distance, middle.Y + MathF.Sin(angle) * distance);
                if (last is { } from)
                {
                    using var pen = new Pen(ink, size * (0.02f + 0.075f * MathF.Sin(part * MathF.PI))) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(pen, from, point);
                }
                last = point;
            }
        }
        using var rim = new Pen(_hover || Focused && ShowFocusCues ? Theme.Bright : Theme.Accent, size / 26);
        g.DrawEllipse(rim, orb);
    }
}
