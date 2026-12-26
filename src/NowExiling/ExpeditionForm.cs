using System.Drawing.Drawing2D;

namespace NowExiling;

/// <summary>Zeigt das aufgenommene Bild, lässt Symbole anklicken und zeichnet die berechnete Route.</summary>
public class ExpeditionForm : Form
{
    private static readonly (MarkKind Kind, string Name, Color Color)[] Kinds =
    [
        (MarkKind.Detonator, "Zünder", Color.FromArgb(255, 214, 90)),
        (MarkKind.Monster, "Runenmonster", Color.FromArgb(255, 96, 80)),
        (MarkKind.Chest, "Truhe", Color.FromArgb(90, 190, 255)),
        (MarkKind.Remnant, "Relikt", Color.FromArgb(120, 230, 140)),
        (MarkKind.Avoid, "Meiden", Color.FromArgb(200, 110, 255)),
        (MarkKind.Placed, "Gelegte Ladung", Color.FromArgb(255, 160, 60)),
    ];

    private readonly ExpeditionSettings _settings;
    private readonly Bitmap _shot;
    private readonly PixelImage _pixels;
    private readonly int _radius;
    private readonly List<Mark> _marks = [];
    private readonly List<RadioButton> _tools = [];
    private readonly Canvas _canvas = new() { Dock = DockStyle.Fill, BackColor = Color.Black, Cursor = Cursors.Cross };
    private readonly Label _status = new()
    {
        Dock = DockStyle.Bottom, AutoSize = false, Height = 30, TextAlign = ContentAlignment.MiddleLeft,
        BackColor = Theme.Panel, Padding = new Padding(8, 0, 0, 0),
    };
    private ExpeditionRoute? _route;

    /// <summary>Gewählt mit „Im Spiel anzeigen“, sonst null.</summary>
    public RouteTracker? Accepted { get; private set; }

    private sealed class Canvas : Control
    {
        public Canvas() => DoubleBuffered = ResizeRedraw = true;
    }

    /// <summary>Übernimmt das Bild und gibt es beim Schließen frei.</summary>
    public ExpeditionForm(Bitmap shot, PixelImage pixels, bool isPoe2, ExpeditionSettings settings)
    {
        (_shot, _pixels, _settings) = (shot, pixels, settings);
        _radius = Math.Max(5, shot.Height / 130);

        Text = $"Expeditions-Route ({(isPoe2 ? "Path of Exile 2" : "Path of Exile")})";
        Icon = Theme.AppIcon(new Size(32, 32));
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1200, 760);
        MinimumSize = new Size(480, 360);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Ui(10);
        KeyPreview = true;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Panel, Padding = new Padding(6) };
        for (var i = 0; i < Kinds.Length; i++)
        {
            var tool = new RadioButton
            {
                Text = $"{i + 1} {Kinds[i].Name}", Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, AutoSize = true,
                ForeColor = Kinds[i].Color, Checked = i == 0, TabStop = false,
            };
            tool.FlatAppearance.BorderColor = Theme.Border;
            tool.FlatAppearance.CheckedBackColor = tool.FlatAppearance.MouseOverBackColor = Theme.Hover;
            _tools.Add(tool);
            bar.Controls.Add(tool);
        }
        var height = shot.Height;
        AddNumber(bar, "Ladungen", 1, 60, settings.Charges, v => settings.Charges = v);
        AddNumber(bar, "Reichweite", 5, height, (int)Math.Round(settings.Reach * height), v => settings.Reach = (double)v / height);
        AddNumber(bar, "Sprengradius", 2, height, (int)Math.Round(settings.Blast * height), v => settings.Blast = (double)v / height);
        AddButton(bar, "Leeren", () => { _marks.Clear(); Recalculate(); });
        AddButton(bar, "Symbole vergessen", () => { settings.Symbols.Clear(); _marks.Clear(); Recalculate(); });
        var show = new AccentButton { Text = "Im Spiel anzeigen", Size = new Size(160, 32), Margin = new Padding(12, 3, 0, 3), TabStop = false };
        show.Click += (_, _) => Accept();
        bar.Controls.Add(show);

        Controls.Add(_canvas);
        Controls.Add(_status);
        Controls.Add(bar);
        _canvas.Paint += (_, e) => Draw(e.Graphics);
        _canvas.MouseDown += (_, e) => OnCanvasClick(e);

        _marks.AddRange(SymbolFinder.FindAll(pixels, settings.Symbols));
        Recalculate();
    }

    private void AddNumber(Control bar, string text, int min, int max, int value, Action<int> changed)
    {
        bar.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new Padding(12, 9, 0, 0) });
        var box = new NumericUpDown
        {
            Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 58, Margin = new Padding(4, 6, 0, 0),
            BackColor = Theme.Background, ForeColor = Theme.Bright, BorderStyle = BorderStyle.FixedSingle,
        };
        box.ValueChanged += (_, _) => { changed((int)box.Value); Recalculate(); };
        bar.Controls.Add(box);
    }

    private static void AddButton(Control bar, string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true, FlatStyle = FlatStyle.Flat, TabStop = false, Margin = new Padding(12, 3, 0, 3) };
        button.FlatAppearance.BorderColor = Theme.Border;
        button.Click += (_, _) => click();
        bar.Controls.Add(button);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape) { Close(); return true; }
        // In den Zahlenfeldern sollen Ziffern Ziffern bleiben.
        if (ActiveControl is not NumericUpDown && keyData - Keys.D1 is >= 0 and var i && i < _tools.Count)
        {
            _tools[i].Checked = true;
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void OnCanvasClick(MouseEventArgs e)
    {
        _canvas.Focus();
        var (scale, offset) = View();
        var at = new MapPoint((e.X - offset.X) / scale, (e.Y - offset.Y) / scale);
        if (at.X < 0 || at.Y < 0 || at.X >= _shot.Width || at.Y >= _shot.Height) return;

        if (e.Button == MouseButtons.Right)
        {
            if (_marks.Count == 0) return;
            var nearest = _marks.MinBy(m => SymbolFinder.Gap(m.At, at))!;
            if (SymbolFinder.Gap(nearest.At, at) <= 2 * _radius) _marks.Remove(nearest);
        }
        else if (e.Button == MouseButtons.Left)
        {
            var kind = Kinds[_tools.FindIndex(t => t.Checked)].Kind;
            // Einzeln (Umschalt) Gesetztes nicht als Symbol lernen.
            if (ModifierKeys != Keys.Shift) Learn(kind, at);
            Add(kind, at);
        }
        Recalculate();
    }

    private void Learn(MarkKind kind, MapPoint at)
    {
        // Bekannte Symbole nicht doppelt lernen.
        if (_marks.Any(m => m.Kind == kind && SymbolFinder.Gap(m.At, at) <= _radius)) return;
        if (SymbolFinder.Cut(_pixels, kind, (int)at.X, (int)at.Y, _radius) is not { } symbol) return;
        if (SymbolFinder.Find(_pixels, symbol) is not { } found) return;
        _settings.Symbols.Add(symbol);
        if (kind == MarkKind.Detonator) return;
        foreach (var point in found) Add(kind, point);
    }

    private void Add(MarkKind kind, MapPoint at) => SymbolFinder.Place(_marks, new(kind, at), _radius);

    private void Accept()
    {
        if (_route is not { Charges.Count: > 0 }) return;
        Accepted = new RouteTracker(_marks, Rules, _radius);
        Close();
    }

    private List<MapPoint> Placed =>
        ExpeditionPlanner.Chain(_marks.First(m => m.Kind == MarkKind.Detonator).At,
            _marks.Where(m => m.Kind == MarkKind.Placed).Select(m => m.At), double.MaxValue);

    private ExpeditionRules Rules => new(_settings.Charges, _settings.Reach * _shot.Height, _settings.Blast * _shot.Height);

    private void Recalculate()
    {
        if (_marks.Exists(m => m.Kind == MarkKind.Detonator))
        {
            // Gelegte Ladungen in die Reihenfolge der Kette bringen, so erwartet sie der Planer.
            var placed = Placed;
            _marks.RemoveAll(m => m.Kind == MarkKind.Placed);
            _marks.AddRange(placed.Select(p => new Mark(MarkKind.Placed, p)));
        }
        _route = ExpeditionPlanner.Plan(_marks, Rules);
        var targets = _marks.Count(m => m.Kind is not (MarkKind.Detonator or MarkKind.Avoid or MarkKind.Placed));
        _status.Text = _route is null
            ? "Zuerst den Zünder anklicken, dann je ein Runenmonster, eine Truhe und ein Relikt. Gleiche Symbole werden mitmarkiert."
            : targets == 0
                ? "Jetzt je ein Symbol anklicken. Rechtsklick entfernt eine Markierung, Umschalt+Klick markiert nur diese Stelle."
                : $"{_route.Charges.Count + Placed.Count} von {_settings.Charges} Ladungen, {_route.Hit.Count(m => m.Kind != MarkKind.Avoid)} von {targets} Zielen. "
                    + "Wände und Hindernisse sind nicht berücksichtigt.";
        _canvas.Invalidate();
    }

    private (float Scale, PointF Offset) View()
    {
        var scale = Math.Max(0.01f, Math.Min((float)_canvas.Width / _shot.Width, (float)_canvas.Height / _shot.Height));
        return (scale, new((_canvas.Width - _shot.Width * scale) / 2, (_canvas.Height - _shot.Height * scale) / 2));
    }

    private void Draw(Graphics g)
    {
        var (scale, offset) = View();
        PointF Screen(MapPoint p) => new((float)p.X * scale + offset.X, (float)p.Y * scale + offset.Y);
        void Ellipse(Pen pen, MapPoint at, double radius)
        {
            var (c, rx) = (Screen(at), (float)radius * scale);
            var ry = rx / (float)ExpeditionPlanner.Tilt;
            g.DrawEllipse(pen, c.X - rx, c.Y - ry, 2 * rx, 2 * ry);
        }

        g.DrawImage(_shot, offset.X, offset.Y, _shot.Width * scale, _shot.Height * scale);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rules = Rules;

        var detonator = _marks.Find(m => m.Kind == MarkKind.Detonator);
        if (detonator is not null)
        {
            using var reach = new Pen(Color.FromArgb(150, Theme.Light)) { DashStyle = DashStyle.Dash };
            Ellipse(reach, detonator.At, rules.Reach);
        }

        foreach (var mark in _marks)
        {
            var hit = _route?.Hit.Contains(mark) == true;
            using var pen = new Pen(Array.Find(Kinds, k => k.Kind == mark.Kind).Color, hit ? 3 : 1.5f);
            var (c, r) = (Screen(mark.At), Math.Max(6, _radius * scale));
            g.DrawEllipse(pen, c.X - r, c.Y - r, 2 * r, 2 * r);
        }

        if (detonator is null || _route is not { Charges.Count: > 0 } route) return;
        using var fuse = new Pen(Theme.Light, 2.5f);
        var placed = Placed;
        g.DrawLines(fuse, placed.Prepend(detonator.At).Concat(route.Charges).Select(Screen).ToArray());
        using var blast = new Pen(Color.FromArgb(200, 120, 230, 140), 1.5f);
        using var font = Theme.Ui(9, FontStyle.Bold);
        using var fill = new SolidBrush(Theme.Gold);
        using var ink = new SolidBrush(Theme.Background);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        var dot = font.Height * 0.65f;
        for (var i = 0; i < route.Charges.Count; i++)
        {
            Ellipse(blast, route.Charges[i], rules.Blast);
            var c = Screen(route.Charges[i]);
            g.FillEllipse(fill, c.X - dot, c.Y - dot, 2 * dot, 2 * dot);
            g.DrawString($"{placed.Count + i + 1}", font, ink, c, center);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _shot.Dispose();
        base.Dispose(disposing);
    }
}
