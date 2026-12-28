using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NowExiling;

/// <summary>Ausrüstung in der Anordnung des Inventars. Jeder Platz zeigt die häufigste Item-Art der Builds.</summary>
internal sealed class InventoryView : Control
{
    /// <param name="Area">Lage in Feldern des Inventars.</param>
    /// <param name="Classes">Item-Arten, die dort getragen werden, zuerst die, deren Symbol der leere Platz zeigt.</param>
    private sealed record Slot(string Name, RectangleF Area, string[] Classes);

    private const float Columns = 9, Rows = 8.2f;

    private static readonly Slot[] Slots =
    [
        new("Waffe", new(0, 0.3f, 2, 4), ["One Hand Swords", "One Hand Axes", "One Hand Maces", "Two Hand Swords", "Two Hand Axes", "Two Hand Maces",
            "Bows", "Claws", "Crossbows", "Daggers", "Flails", "Quarterstaves", "Sceptres", "Spears", "Staves", "Talismans", "Traps", "Wands"]),
        new("Helm", new(3.5f, 0, 2, 2), ["Helmets"]),
        new("Zweite Hand", new(7, 0.3f, 2, 4), ["Tower Shields", "Targes", "Crest Shields", "Bucklers", "Foci", "Quivers"]),
        new("Amulett", new(5.75f, 2.1f, 1, 1), ["Amulets"]),
        new("Rüstung", new(3.5f, 2.2f, 2, 3), ["Body Armours"]),
        // Eine Klasse kann drei Ringe tragen.
        new("Ring", new(2.25f, 2.1f, 1, 1), ["Rings"]),
        new("Ring", new(2.25f, 3.3f, 1, 1), ["Rings"]),
        new("Ring", new(5.75f, 3.3f, 1, 1), ["Rings"]),
        new("Handschuhe", new(1.25f, 4.6f, 2, 2), ["Gloves"]),
        new("Gürtel", new(3.5f, 5.4f, 2, 1), ["Belts"]),
        new("Stiefel", new(5.75f, 4.6f, 2, 2), ["Boots"]),
        new("Juwelen", new(3.5f, 7f, 2, 1.2f), ["Jewels"]),
    ];

    private static readonly Dictionary<string, Bitmap> Icons = [];

    private readonly ToolTip _tip = new();
    private Dictionary<string, int> _counts = [];
    private int _hover = -1, _selected = -1;

    /// <summary>Unter der Maus oder mit den Pfeiltasten gewählt, mit den vorhandenen Item-Arten dieses Platzes, die häufigste zuerst.</summary>
    public event Action<IReadOnlyList<string>>? Previewed;

    /// <summary>Angeklickt.</summary>
    public event Action<IReadOnlyList<string>>? Chosen;

    public InventoryView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
    }

    /// <param name="counts">Zahl der Items je Art.</param>
    public void SetItems(Dictionary<string, int> counts)
    {
        _counts = counts;
        _hover = -1;
        _selected = Enumerable.Range(0, Slots.Length).Where(i => Present(i).Count > 0).DefaultIfEmpty(-1).MaxBy(i => i < 0 ? 0 : Present(i).Sum(c => _counts[c]));
        Invalidate();
        if (_selected >= 0) Previewed?.Invoke(Present(_selected));
    }

    private List<string> Present(int slot) => [.. Slots[slot].Classes.Where(_counts.ContainsKey).OrderByDescending(c => _counts[c])];

    private RectangleF AreaOf(int slot)
    {
        var cell = Math.Min((Width - 2) / Columns, (Height - 2) / Rows);
        var a = Slots[slot].Area;
        return new((Width - cell * Columns) / 2 + a.X * cell, a.Y * cell + 1, a.Width * cell, a.Height * cell);
    }

    private int At(Point p) => Array.FindIndex([.. Enumerable.Range(0, Slots.Length)], i => AreaOf(i).Contains(p) && Present(i).Count > 0);

    private void Select(int slot)
    {
        if (slot < 0 || slot == _selected) return;
        _selected = slot;
        AccessibleName = $"{Slots[slot].Name}: {string.Join(", ", Present(slot))}";
        Previewed?.Invoke(Present(slot));
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var slot = At(e.Location);
        if (slot == _hover) return;
        _hover = slot;
        Cursor = slot >= 0 ? Cursors.Hand : Cursors.Default;
        _tip.SetToolTip(this, slot < 0 ? null : string.Join(", ", Present(slot).Select(c => $"{_counts[c]} × {c}")));
        // Plätze mit mehreren Arten erst beim Klick, sonst wechselt die Auswahl auf dem Weg zu ihr.
        if (_hover >= 0 && !(_selected >= 0 && Present(_selected).Count > 1)) Select(_hover);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (At(e.Location) is not (>= 0 and var slot)) return;
        Select(slot);
        Chosen?.Invoke(Present(slot));
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var filled = Enumerable.Range(0, Slots.Length).Where(i => Present(i).Count > 0).ToList();
        if (filled.Count == 0) return;
        if (e.KeyCode is Keys.Enter or Keys.Space) { if (_selected >= 0) Chosen?.Invoke(Present(_selected)); }
        else if (e.KeyCode is Keys.Left or Keys.Up or Keys.Right or Keys.Down)
            Select(filled[(filled.IndexOf(_selected) + (e.KeyCode is Keys.Left or Keys.Up ? filled.Count - 1 : 1)) % filled.Count]);
    }

    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    /// <summary>Symbol einer Item-Art aus der Sammlung von game-icons.net.</summary>
    private static Bitmap Icon(string kind)
    {
        if (Icons.TryGetValue(kind, out var icon)) return icon;
        using var stream = typeof(InventoryView).Assembly.GetManifestResourceStream($"item-icons/{kind}")!;
        return Icons[kind] = new Bitmap(stream);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(CraftingTheme.Background);
        CraftingTheme.Prepare(g);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using var small = Theme.Ui(9);
        for (var i = 0; i < Slots.Length; i++)
        {
            var present = Present(i);
            var area = Rectangle.Round(AreaOf(i));
            var active = present.Count > 0 && (i == _hover || i == _selected);
            using var back = new SolidBrush(active ? CraftingTheme.CardHover : present.Count > 0 ? CraftingTheme.Card : CraftingTheme.Background);
            g.FillRectangle(back, area);
            CraftingTheme.Frame(g, area, active ? CraftingTheme.Gold : present.Count > 0 ? CraftingTheme.Bronze : Color.FromArgb(38, 33, 26));

            var size = (int)(Math.Min(area.Width, area.Height) * 0.72f);
            var target = new Rectangle(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2, size, size);
            var color = active ? CraftingTheme.Cream : present.Count > 0 ? CraftingTheme.Gold : Color.FromArgb(46, 41, 34);
            using var tint = new ImageAttributes();
            tint.SetColorMatrix(new ColorMatrix { Matrix00 = color.R / 255f, Matrix11 = color.G / 255f, Matrix22 = color.B / 255f });
            var icon = Icon(present.Count > 0 ? present[0] : Slots[i].Classes[0]);
            g.DrawImage(icon, target, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, tint);

            if (present.Count > 0)
                TextRenderer.DrawText(g, present.Sum(c => _counts[c]).ToString(), small, Rectangle.Inflate(area, -LogicalToDeviceUnits(5), -LogicalToDeviceUnits(3)),
                    active ? CraftingTheme.Cream : CraftingTheme.Bronze, TextFormatFlags.Right | TextFormatFlags.Bottom);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
