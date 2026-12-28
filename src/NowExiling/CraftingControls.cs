using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>Schrift und Zeichenhilfen des Crafting-Fensters.</summary>
internal static class CraftingTheme
{
    public static Color BrightRed => Theme.IsDark ? Color.FromArgb(226, 96, 88) : Color.FromArgb(198, 40, 40);
    /// <summary>Namen der Unikate, wie im Spiel.</summary>
    public static Color Unique => Theme.IsDark ? Color.FromArgb(205, 122, 62) : Color.FromArgb(164, 84, 18);
    public static Color Green => Theme.IsDark ? Color.FromArgb(142, 190, 122) : Color.FromArgb(46, 125, 50);

    public static Font Heading(float size) => new("Segoe UI Semibold", size);
    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
    }

    /// <summary>Flache, abgerundete Fläche, auf Wunsch mit feinem Rand.</summary>
    public static void Card(Graphics g, Rectangle r, Color fill, Color? edge = null)
    {
        using var path = Shapes.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), 10);
        using var brush = new SolidBrush(fill);
        g.FillPath(brush, path);
        if (edge is not { } color) return;
        using var pen = new Pen(color);
        g.DrawPath(pen, path);
    }
    /// <summary>Zeichnet ein Bild unverzerrt und mittig in die Fläche.</summary>
    public static void Fit(Graphics g, Image image, Rectangle area)
    {
        var scale = Math.Min((float)area.Width / image.Width, (float)area.Height / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string app, string? id);

    /// <summary>Dunkle Bildlaufleisten, soweit Windows sie anbietet.</summary>
    public static void DarkScrollBars(Control control) =>
        control.HandleCreated += (_, _) => { if (Theme.IsDark) SetWindowTheme(control.Handle, "DarkMode_Explorer", null); };
}

/// <summary>Kopfzeile mit Titel, Verzierung und dem Knopf für die Corruption.</summary>
internal sealed class CraftingHeader : Control, ISpared
{
    private readonly CorruptionButton _corruption = new();

    public CraftingHeader()
    {
        DoubleBuffered = ResizeRedraw = true;
        Controls.Add(_corruption);
    }

    public IEnumerable<Rectangle> Spared
    {
        get
        {
            var width = Math.Min((int)(Width * 0.6f), LogicalToDeviceUnits(460));
            return [new((Width - width) / 2, 0, width, Height)];
        }
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        _corruption.Location = new Point(Width - _corruption.Width - LogicalToDeviceUnits(22), (Height - _corruption.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Background);
        CraftingTheme.Prepare(g);
        using var font = CraftingTheme.Heading(20);
        using var ink = new SolidBrush(Theme.Bright);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(Text, font, ink, ClientRectangle, center);
    }
}
/// <summary>Auswahlfeld mit Liste zum Aufklappen, auf Wunsch mit Suche. Bleibt ohne Auswahl leer.</summary>
internal sealed class PickField : Control
{
    private readonly Form _popup = new()
    {
        FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, KeyPreview = true,
        AutoScaleMode = AutoScaleMode.None, BackColor = Theme.Muted, Padding = new Padding(1),
    };
    private readonly TextBox _search = new()
    {
        Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Background, ForeColor = Theme.Bright,
        PlaceholderText = "Suchen, zum Beispiel life",
    };
    private readonly ListBox _list = new()
    {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false,
        BackColor = Theme.Panel, ForeColor = Theme.Text,
    };
    private readonly bool _searchable;
    private IReadOnlyList<string> _items = [];
    private int _selected = -1;
    private DateTime _closed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Placeholder { get; set; } = "";

    /// <summary>Nur bei einer Auswahl durch den Benutzer.</summary>
    public event Action? Picked;

    public PickField(bool searchable)
    {
        _searchable = searchable;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ComboBox;
        CraftingTheme.DarkScrollBars(_list);
        _popup.Controls.Add(_list);
        if (searchable) _popup.Controls.Add(_search);
        // Ein Klick daneben schließt die Liste.
        _popup.Deactivate += (_, _) => HidePopup();
        _popup.KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { e.Handled = e.SuppressKeyPress = true; HidePopup(); } };
        _search.TextChanged += (_, _) => Fill();
        _search.KeyDown += OnPopupKey;
        _list.KeyDown += OnPopupKey;
        _list.MouseMove += (_, e) => { var i = _list.IndexFromPoint(e.Location); if (i >= 0 && i != _list.SelectedIndex) _list.SelectedIndex = i; };
        _list.MouseClick += (_, e) => { if (_list.IndexFromPoint(e.Location) >= 0) Choose(); };
        _list.DrawItem += DrawItem;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set { _selected = value; AccessibleName = value >= 0 ? _items[value] : Placeholder; Invalidate(); }
    }

    public void SetItems(IReadOnlyList<string> items, int selected)
    {
        // Die Auswahl zuerst, denn Enabled kann sofort neu zeichnen.
        (_items, _selected) = (items, selected);
        SelectedIndex = selected;
        Enabled = items.Count > 0;
    }

    private sealed record Entry(int Index, string Text)
    {
        public override string ToString() => Text;
    }

    private void Fill()
    {
        var words = _search.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        _list.BeginUpdate();
        _list.Items.Clear();
        // Suchbare Listen lassen sich wieder leeren.
        if (_searchable && words.Length == 0 && _selected >= 0) _list.Items.Add(new Entry(-1, "Auswahl entfernen"));
        for (var i = 0; i < _items.Count; i++)
            if (words.All(w => _items[i].Contains(w, StringComparison.OrdinalIgnoreCase))) _list.Items.Add(new Entry(i, _items[i]));
        _list.EndUpdate();
        if (_list.Items.Count > 0)
            _list.SelectedIndex = Math.Max(0, _list.Items.Cast<Entry>().ToList().FindIndex(e => e.Index == _selected && e.Index >= 0));
    }

    private void Open()
    {
        // Der Klick, der die Liste schließt, soll sie nicht gleich wieder öffnen.
        if (!Enabled || DateTime.UtcNow - _closed < TimeSpan.FromMilliseconds(200)) return;
        _search.Font = _list.Font = Font;
        _list.ItemHeight = Font.Height + LogicalToDeviceUnits(8);
        _search.Clear();
        Fill();
        var rows = Math.Clamp(_items.Count + 1, 3, 12);
        var size = new Size(Math.Max(Width, LogicalToDeviceUnits(300)), rows * _list.ItemHeight + (_searchable ? _search.PreferredHeight : 0) + 2);
        var at = PointToScreen(new Point(0, Height));
        // Unten am Bildschirm nach oben aufklappen.
        if (at.Y + size.Height > Screen.FromControl(this).WorkingArea.Bottom) at.Y -= Height + size.Height;
        _popup.Bounds = new Rectangle(at, size);
        _popup.Show(FindForm());
        ((Control)(_searchable ? _search : _list)).Focus();
        Invalidate();
    }

    private void HidePopup()
    {
        if (!_popup.Visible) return;
        _closed = DateTime.UtcNow;
        _popup.Hide();
        Invalidate();
    }

    private void Choose()
    {
        if (_list.SelectedItem is not Entry entry) return;
        HidePopup();
        FindForm()?.Activate();
        Focus();
        if (entry.Index == _selected) return;
        SelectedIndex = entry.Index;
        Picked?.Invoke();
    }

    private void OnPopupKey(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter) Choose();
        else if (sender == _search && e.KeyCode is Keys.Down or Keys.Up && _list.Items.Count > 0)
            _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + (e.KeyCode == Keys.Down ? 1 : -1), 0, _list.Items.Count - 1);
        else return;
        e.Handled = e.SuppressKeyPress = true;
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter or Keys.Down) { Open(); e.Handled = true; }
        else if (e.KeyCode == Keys.Delete && _searchable && _selected >= 0) { SelectedIndex = -1; Picked?.Invoke(); }
        base.OnKeyDown(e);
    }

    protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (e.Button == MouseButtons.Left) Open(); base.OnMouseDown(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Enabled ? Theme.Panel : Theme.Background);
        CraftingTheme.Prepare(g);
        using var pen = new Pen(!Enabled ? Theme.Border : Focused || _popup.Visible ? Theme.Accent : Theme.Border);
        g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        int pad = LogicalToDeviceUnits(9), arrow = LogicalToDeviceUnits(4);
        var text = _selected >= 0 ? _items[_selected] : Placeholder;
        TextRenderer.DrawText(g, text, Font, new Rectangle(pad, 0, Width - 3 * pad - 2 * arrow, Height),
            _selected >= 0 ? Theme.Bright : Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (!Enabled) return;
        using var brush = new SolidBrush(Theme.Muted);
        float x = Width - pad - arrow, y = Height / 2f;
        g.FillPolygon(brush, new PointF[] { new(x - arrow, y - arrow / 2f), new(x + arrow, y - arrow / 2f), new(x, y + arrow / 2f + 1) });
    }

    private void DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var active = (e.State & DrawItemState.Selected) != 0;
        using var back = new SolidBrush(active ? Theme.Border : Theme.Panel);
        e.Graphics.FillRectangle(back, e.Bounds);
        var entry = (Entry)_list.Items[e.Index];
        TextRenderer.DrawText(e.Graphics, entry.Text, Font, Rectangle.Inflate(e.Bounds, -LogicalToDeviceUnits(8), 0),
            entry.Index < 0 ? Theme.Muted : active ? Theme.Bright : Theme.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _popup.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Karte mit einem Schritt. Hinweise für den Fehlversuch klappen beim Anklicken auf.</summary>
internal sealed class StepCard : Control
{
    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    private readonly string _mark;
    private readonly CraftStep _step;
    private bool _open, _hover;

    /// <summary>Die Karte ist auf- oder zugeklappt und braucht eine andere Höhe.</summary>
    public event Action? HeightChanged;

    /// <param name="number">Null bei optionalen Schritten.</param>
    public StepCard(int? number, CraftStep step)
    {
        (_mark, _step) = (number?.ToString() ?? "+", step);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = step.OnMiss.Length > 0;
        if (TabStop) Cursor = Cursors.Hand;
        AccessibleName = $"{_mark} {step.Currency}: {step.Goal}";
    }

    private void Toggle()
    {
        if (_step.OnMiss.Length == 0) return;
        _open = !_open;
        HeightChanged?.Invoke();
        Invalidate();
    }

    protected override void OnClick(EventArgs e) { Focus(); Toggle(); base.OnClick(e); }
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Space or Keys.Enter) Toggle(); base.OnKeyDown(e); }
    protected override void OnMouseEnter(EventArgs e) { _hover = TabStop; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    public int MeasureHeight(int width)
    {
        using var g = CreateGraphics();
        return Render(g, width, false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Background);
        CraftingTheme.Prepare(g);
        CraftingTheme.Card(g, ClientRectangle, _hover ? Theme.Hover : Theme.Panel, Focused ? Theme.Muted : Theme.Border);
        Render(g, Width, true);
    }

    /// <summary>Zeichnet oder misst nur, damit Höhe und Bild immer zusammenpassen.</summary>
    private int Render(Graphics g, int width, bool draw)
    {
        int U(int v) => LogicalToDeviceUnits(v);
        int left = U(58), right = width - U(16), y = U(12);
        using var title = CraftingTheme.Heading(12.5f);
        using var small = Theme.Ui(9);
        using var gold = new SolidBrush(Theme.Bright);

        void Paragraph(string text, Font font, Color color, int gap)
        {
            if (text.Length == 0) return;
            y += gap;
            var size = TextRenderer.MeasureText(g, text, font, new Size(right - left, int.MaxValue), Wrap);
            if (draw) TextRenderer.DrawText(g, text, font, new Rectangle(left, y, right - left, size.Height), color, Wrap);
            y += size.Height;
        }

        if (draw)
        {
            // Nummer in einer Raute.
            float c = U(30), r = U(17), my = y + title.Height / 2f;
            var dot = new RectangleF(c - r, my - r, 2 * r, 2 * r);
            using var fill = new SolidBrush(_step.Optional ? Theme.Background : Theme.Accent);
            g.FillEllipse(fill, dot);
            using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var number = CraftingTheme.Heading(11);
            using var mark = new SolidBrush(_step.Optional ? Theme.Muted : Theme.OnAccent);
            g.DrawString(_mark, number, mark, new RectangleF(c - r, my - r, 2 * r, 2 * r + U(2)), center);
            g.DrawString(_step.Currency, title, gold, left - U(3), y);
            if (_step.Optional)
                TextRenderer.DrawText(g, "optional", small, new Rectangle(left, y, right - left, title.Height), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        y += title.Height + U(2);

        // Omen als Schildchen, die bei wenig Platz umbrechen.
        if (_step.Omens.Length > 0)
        {
            y += U(4);
            int x = left + U(2), height = small.Height + U(6);
            foreach (var omen in _step.Omens)
            {
                var w = TextRenderer.MeasureText(g, omen, small).Width + U(10);
                if (x > left + U(2) && x + w > right) { x = left + U(2); y += height + U(4); }
                if (draw)
                {
                    using var path = Shapes.Rounded(new RectangleF(x, y, w, height), U(3));
                    using var back = new SolidBrush(Theme.Hover);
                    using var line = new Pen(Theme.Border);
                    g.FillPath(back, path);
                    g.DrawPath(line, path);
                    TextRenderer.DrawText(g, omen, small, new Rectangle(x, y, w, height), Theme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                x += w + U(6);
            }
            y += height + U(2);
        }

        Paragraph(_step.Goal, Font, Theme.Bright, U(4));
        Paragraph(_step.Note, small, Theme.Text, U(3));
        if (_step.OnMiss.Length > 0)
        {
            Paragraph(_open ? "–  Falls es danebengeht" : "+  Falls es danebengeht", small, Theme.Muted, U(6));
            if (_open) Paragraph(_step.OnMiss, small, Theme.Text, U(2));
        }
        return y + U(12);
    }
}

/// <summary>Karte mit einer Liste, für den Stand des Items und die Einkaufsliste.</summary>
internal sealed class ListCard : Control
{
    public sealed record Row(string Left, string Right, Color Color);

    private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;

    private readonly List<Row> _rows;
    private readonly string _footer;
    private readonly Action? _action, _remove;
    private bool _hover;
    private Bitmap? _picture;

    /// <summary>Hält links Platz für ein Bild frei.</summary>
    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool WithPicture { get; init; }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Bitmap? Picture
    {
        get => _picture;
        set { _picture = value; Invalidate(); }
    }

    /// <param name="action">Macht die ganze Karte anklickbar.</param>
    /// <param name="remove">Zeigt oben rechts „Entfernen“.</param>
    public ListCard(string title, List<Row> rows, string footer, Action? action = null, Action? remove = null)
    {
        (Text, _rows, _footer, _action, _remove) = (title, rows, footer, action, remove);
        TabStop = action is not null || remove is not null;
        if (action is not null) Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, TabStop);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        AccessibleName = $"{title}: {string.Join("; ", rows.Select(r => $"{r.Left} {r.Right}"))}. {footer}";
    }

    public int MeasureHeight(int width)
    {
        using var g = CreateGraphics();
        return Render(g, width, false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Theme.Background);
        CraftingTheme.Prepare(e.Graphics);
        CraftingTheme.Card(e.Graphics, ClientRectangle, _hover && _action is not null ? Theme.Hover : Theme.Panel,
            Focused || _hover && _action is not null ? Theme.Muted : Theme.Border);
        Render(e.Graphics, Width, true);
        if (_remove is not null)
            TextRenderer.DrawText(e.Graphics, "Entfernen", Font, RemoveArea, _hover ? Theme.Accent : Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }

    private Rectangle RemoveArea => new(Width - LogicalToDeviceUnits(128), LogicalToDeviceUnits(6), LogicalToDeviceUnits(110), LogicalToDeviceUnits(30));

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_remove is not null && _action is null) Cursor = RemoveArea.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = TabStop; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    // Die Aktion baut die Liste neu auf und entsorgt diese Karte, deshalb erst nach dem Ereignis.
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (_remove is not null && RemoveArea.Contains(e.Location)) FindForm()?.BeginInvoke(_remove);
        else if (_action is not null) FindForm()?.BeginInvoke(_action);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode is Keys.Enter or Keys.Space && _action is not null) FindForm()?.BeginInvoke(_action);
        else if (e.KeyCode == Keys.Delete && _remove is not null) FindForm()?.BeginInvoke(_remove);
    }

    private int Render(Graphics g, int width, bool draw)
    {
        int U(int v) => LogicalToDeviceUnits(v);
        int left = U(WithPicture ? 100 : 18), right = width - U(18), y = U(12), column = Math.Min(U(170), (right - left) / 3);
        using var title = CraftingTheme.Heading(12.5f);
        using var small = Theme.Ui(9);
        using var gold = new SolidBrush(Theme.Bright);
        if (draw) g.DrawString(Text, title, gold, left - U(3), y);
        y += title.Height + U(6);
        foreach (var row in _rows)
        {
            // Ohne Angabe rechts darf der Text die ganze Breite nutzen.
            var space = row.Right.Length == 0 ? right - left : right - left - column;
            var height = TextRenderer.MeasureText(g, row.Left, Font, new Size(space, int.MaxValue), Wrap).Height;
            if (draw)
            {
                TextRenderer.DrawText(g, row.Left, Font, new Rectangle(left, y, space, height), row.Color, Wrap);
                TextRenderer.DrawText(g, row.Right, Font, new Rectangle(right - column, y, column, height), row.Color, TextFormatFlags.Right | TextFormatFlags.NoPrefix);
            }
            y += height + U(3);
        }
        if (_footer.Length > 0)
        {
            var height = TextRenderer.MeasureText(g, _footer, small, new Size(right - left, int.MaxValue), Wrap).Height;
            if (draw) TextRenderer.DrawText(g, _footer, small, new Rectangle(left, y + U(4), right - left, height), Theme.Muted, Wrap);
            y += height + U(4);
        }
        y += U(10);
        if (!WithPicture) return y;
        if (draw && _picture is not null) CraftingTheme.Fit(g, _picture, new Rectangle(U(14), U(10), U(74), Height - U(20)));
        return Math.Max(y, U(96));
    }
}

/// <summary>Untereinanderliegende Karten mit Bildlaufleiste.</summary>
internal sealed class CardList : Panel
{
    public CardList()
    {
        (Dock, AutoScroll, BackColor) = (DockStyle.Fill, true, Theme.Background);
        CraftingTheme.DarkScrollBars(this);
    }

    public void SetCards(IEnumerable<Control> cards, string footer = "")
    {
        SuspendLayout();
        foreach (var old in Controls.Cast<Control>().ToList()) old.Dispose();
        AutoScrollPosition = Point.Empty;
        foreach (var card in cards)
        {
            if (card is StepCard step) step.HeightChanged += Arrange;
            Controls.Add(card);
        }
        if (footer.Length > 0) Controls.Add(new Label { Text = footer, Font = Theme.Ui(9), ForeColor = Theme.Muted });
        ResumeLayout();
        Arrange();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

    private void Arrange()
    {
        // Platz für die Bildlaufleiste immer freihalten, sonst springt die Breite beim Aufklappen.
        var width = Width - SystemInformation.VerticalScrollBarWidth - LogicalToDeviceUnits(4);
        if (width <= LogicalToDeviceUnits(120)) return;
        SuspendLayout();
        var y = AutoScrollPosition.Y + LogicalToDeviceUnits(4);
        foreach (Control control in Controls)
        {
            var height = control switch
            {
                StepCard card => card.MeasureHeight(width),
                ListCard list => list.MeasureHeight(width),
                Label => TextRenderer.MeasureText(control.Text, control.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height,
                _ => control.Height,
            };
            control.SetBounds(0, y, width, height);
            y += height + LogicalToDeviceUnits(8);
        }
        ResumeLayout();
    }
}

/// <summary>Leiste mit den Abschnitten des Fensters. Noch nicht erreichbare sind grau.</summary>
internal sealed class StageBar : Control, ISpared
{
    public IEnumerable<Rectangle> Spared => [Rectangle.Inflate(ClientRectangle, -LogicalToDeviceUnits(12), 0)];

    private readonly string[] _stages;
    private int _current;

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<int, bool> CanOpen { get; set; } = _ => true;

    public event Action<int>? Opened;

    public StageBar(params string[] stages)
    {
        _stages = stages;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.PageTabList;
    }

    [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Current
    {
        get => _current;
        set { _current = value; AccessibleName = _stages[value]; Invalidate(); }
    }

    private int At(int x) => Math.Clamp(x * _stages.Length / Math.Max(1, Width), 0, _stages.Length - 1);

    private void Open(int index)
    {
        if (index >= 0 && index < _stages.Length && index != _current && CanOpen(index)) Opened?.Invoke(index);
    }

    protected override void OnMouseMove(MouseEventArgs e) { Cursor = CanOpen(At(e.X)) ? Cursors.Hand : Cursors.Default; base.OnMouseMove(e); }
    protected override void OnMouseClick(MouseEventArgs e) { Open(At(e.X)); base.OnMouseClick(e); }
    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right || base.IsInputKey(keyData);
    protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode is Keys.Left or Keys.Right) Open(_current + (e.KeyCode == Keys.Right ? 1 : -1)); base.OnKeyDown(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Background);
        CraftingTheme.Prepare(g);
        using var font = CraftingTheme.Heading(12);
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        for (var i = 0; i < _stages.Length; i++)
        {
            var area = new Rectangle(Width * i / _stages.Length, 0, Width / _stages.Length, Height - 2);
            using var ink = new SolidBrush(i == _current ? Theme.Bright : CanOpen(i) ? Theme.Muted : Theme.Faint);
            using var line = new Pen(i == _current ? Theme.Accent : Theme.Border, i == _current ? 2 : 1);
            g.DrawString($"{i + 1}  {_stages[i]}", font, ink, area, center);
            g.DrawLine(line, area.Left + (Focused && i == _current ? 0 : LogicalToDeviceUnits(12)), Height - 3, area.Right - LogicalToDeviceUnits(12), Height - 3);
        }
    }
}
