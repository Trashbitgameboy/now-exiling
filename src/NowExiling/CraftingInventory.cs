using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NowExiling;

/// <summary>Ausrüstung in der Anordnung des Inventars. Jeder Platz zeigt die häufigste Item-Art der Builds.</summary>
internal sealed class InventoryView : Control
{
    /// <param name="Area">Lage in Feldern des Inventars.</param>
    /// <param name="Classes">Item-Arten, die dort getragen werden, zuerst die, deren Symbol der leere Platz zeigt.</param>
    private sealed record Slot(string Name, RectangleF Area, string[] Classes, bool OffHand = false);

    private const float Columns = 9, Rows = 8.2f;

    private static readonly string[] Weapons =
    [
        "One Hand Swords", "One Hand Axes", "One Hand Maces", "Two Hand Swords", "Two Hand Axes", "Two Hand Maces", "Bows", "Claws", "Crossbows",
        "Daggers", "Flails", "Quarterstaves", "Sceptres", "Spears", "Staves", "Talismans", "Traps", "Wands",
    ];

    private static readonly Slot[] Slots =
    [
        new("Waffe", new(0, 0.3f, 2, 4), Weapons),
        new("Helm", new(3.5f, 0, 2, 2), ["Helmets"]),
        // Manche Builds tragen auch hier eine Waffe, sogar eine zweihändige.
        new("Zweite Hand", new(7, 0.3f, 2, 4), [.. CraftingReference.OffHandClasses, .. Weapons], true),
        new("Amulett", new(5.75f, 2.1f, 1, 1), ["Amulets"]),
        new("Rüstung", new(3.5f, 2.2f, 2, 3), ["Body Armours"]),
        // Eine Klasse kann drei Ringe tragen.
        new("Ring", new(2.25f, 2.1f, 1, 1), ["Rings"]),
        new("Ring", new(2.25f, 3.3f, 1, 1), ["Rings"]),
        new("Ring", new(5.75f, 3.3f, 1, 1), ["Rings"]),
        new("Handschuhe", new(1.25f, 4.6f, 2, 2), ["Gloves"]),
        new("Gürtel", new(3.5f, 5.4f, 2, 1), ["Belts"]),
        new("Stiefel", new(5.75f, 4.6f, 2, 2), ["Boots"]),
        // Flaschen und Charms gibt es hier nur als Unikate.
        new("Flaschen", new(1.25f, 7f, 2, 1.2f), ["Flasks"]),
        new("Juwelen", new(3.5f, 7f, 2, 1.2f), ["Jewels"]),
        new("Charms", new(5.75f, 7f, 2, 1.2f), ["Charms"]),
    ];

    private static readonly Dictionary<string, Bitmap> Icons = [];

    private readonly ToolTip _tip = new();
    private Dictionary<(string Class, bool OffHand), int> _counts = [];
    private List<UniqueUse> _uniques = [];
    private int _hover = -1, _selected = -1;
    private bool _pinned;

    /// <summary>Unter der Maus oder mit den Pfeiltasten gewählt, mit den Item-Arten und Unikaten dieses Platzes, die häufigsten zuerst.</summary>
    public event Action<IReadOnlyList<string>, IReadOnlyList<UniqueUse>>? Previewed;

    /// <summary>Angeklickt, und es gibt dort genau eine Item-Art und keine Unikate.</summary>
    public event Action<string>? Chosen;

    public InventoryView()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.List;
    }

    /// <param name="counts">Zahl der craftbaren Items je Art.</param>
    public void SetItems(Dictionary<(string Class, bool OffHand), int> counts, List<UniqueUse> uniques)
    {
        (_counts, _uniques) = (counts, uniques);
        _hover = -1;
        _selected = Filled().DefaultIfEmpty(-1).MaxBy(i => i < 0 ? 0 : Total(i));
        Invalidate();
        if (_selected >= 0) Previewed?.Invoke(Present(_selected), Uniques(_selected));
        foreach (var slot in Filled())
            if (Uniques(slot) is [var top, ..]) ShowWhenLoaded(top.Item.Art);
    }

    private async void ShowWhenLoaded(string art)
    {
        await UniqueArt.Load(art);
        if (!IsDisposed) Invalidate();
    }

    private int Amount(int slot, string kind) => _counts.GetValueOrDefault((kind, Slots[slot].OffHand));

    private List<string> Present(int slot) => [.. Slots[slot].Classes.Where(c => Amount(slot, c) > 0).OrderByDescending(c => Amount(slot, c))];

    private List<UniqueUse> Uniques(int slot) => [.. _uniques.Where(u => u.OffHand == Slots[slot].OffHand && Slots[slot].Classes.Contains(u.Item.Class))];

    private int Total(int slot) => Present(slot).Sum(c => Amount(slot, c)) + Uniques(slot).Sum(u => u.Count);

    private List<int> Filled() => [.. Enumerable.Range(0, Slots.Length).Where(i => Total(i) > 0)];

    /// <summary>Hier gibt es rechts etwas auszuwählen oder zu lesen.</summary>
    private bool NeedsChoice(int slot) => Present(slot).Count > 1 || Uniques(slot).Count > 0;

    private RectangleF AreaOf(int slot)
    {
        var cell = Math.Min((Width - 2) / Columns, (Height - 2) / Rows);
        var a = Slots[slot].Area;
        return new((Width - cell * Columns) / 2 + a.X * cell, a.Y * cell + 1, a.Width * cell, a.Height * cell);
    }

    private int At(Point p) => Array.FindIndex([.. Enumerable.Range(0, Slots.Length)], i => AreaOf(i).Contains(p) && Total(i) > 0);

    private void Select(int slot)
    {
        if (slot < 0 || slot == _selected) return;
        _selected = slot;
        AccessibleName = $"{Slots[slot].Name}: {string.Join(", ", [.. Uniques(slot).Select(u => u.Name), .. Present(slot)])}";
        Previewed?.Invoke(Present(slot), Uniques(slot));
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var slot = At(e.Location);
        if (slot == _hover) return;
        _hover = slot;
        Cursor = slot >= 0 ? Cursors.Hand : Cursors.Default;
        _tip.SetToolTip(this, slot < 0 ? null : string.Join("\n", [.. Uniques(slot).Select(u => $"{u.Count} × {u.Name}"), .. Present(slot).Select(c => $"{Amount(slot, c)} × {c}")]));
        // Steht rechts etwas zum Anklicken, wechselt der Platz erst beim Klick, sonst wäre es auf dem Weg dorthin weg.
        if (_hover >= 0 && !(_pinned && NeedsChoice(_selected))) Select(_hover);
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (At(e.Location) is not (>= 0 and var slot)) return;
        Select(slot);
        _pinned = true;
        Choose();
    }

    private void Choose()
    {
        if (_selected >= 0 && !NeedsChoice(_selected)) Chosen?.Invoke(Present(_selected)[0]);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var filled = Filled();
        if (filled.Count == 0) return;
        if (e.KeyCode is Keys.Enter or Keys.Space) Choose();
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
            var unique = Uniques(i).FirstOrDefault();
            var filled = Total(i) > 0;
            var area = Rectangle.Round(AreaOf(i));
            var active = filled && (i == _hover || i == _selected);
            using var back = new SolidBrush(active ? CraftingTheme.CardHover : filled ? CraftingTheme.Card : CraftingTheme.Background);
            g.FillRectangle(back, area);
            CraftingTheme.Frame(g, area, active ? CraftingTheme.Gold : filled ? CraftingTheme.Bronze : Color.FromArgb(38, 33, 26));

            var labels = Rectangle.Inflate(area, -LogicalToDeviceUnits(5), -LogicalToDeviceUnits(3));
            if (filled)
                TextRenderer.DrawText(g, Total(i).ToString(), small, labels, active ? CraftingTheme.Cream : CraftingTheme.Bronze, TextFormatFlags.Right | TextFormatFlags.Bottom);

            // Ein Unikat, das öfter getragen wird als alles Craftbare, zeigt der Platz selbst.
            if (unique is not null && unique.Count >= present.Sum(c => Amount(i, c)) && UniqueArt.Load(unique.Item.Art) is { IsCompletedSuccessfully: true, Result: { } art })
            {
                var name = area.Width >= LogicalToDeviceUnits(80)
                    ? TextRenderer.MeasureText(g, unique.Name, small, new Size(labels.Width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter).Height : 0;
                // Auf niedrigen Plätzen bliebe neben dem Namen nichts vom Bild.
                if (name * 2 > area.Height) name = 0;
                var picture = Rectangle.Inflate(area, -LogicalToDeviceUnits(6), -LogicalToDeviceUnits(6));
                CraftingTheme.Fit(g, art, new Rectangle(picture.X, picture.Y + name, picture.Width, picture.Height - name));
                if (name > 0) TextRenderer.DrawText(g, unique.Name, small, labels, CraftingTheme.Unique, TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
                continue;
            }

            var size = (int)(Math.Min(area.Width, area.Height) * 0.72f);
            var target = new Rectangle(area.X + (area.Width - size) / 2, area.Y + (area.Height - size) / 2, size, size);
            var color = active ? CraftingTheme.Cream : filled ? CraftingTheme.Gold : Color.FromArgb(46, 41, 34);
            using var tint = new ImageAttributes();
            tint.SetColorMatrix(new ColorMatrix { Matrix00 = color.R / 255f, Matrix11 = color.G / 255f, Matrix22 = color.B / 255f });
            var icon = Icon(present.Count > 0 ? present[0] : Slots[i].Classes[0]);
            g.DrawImage(icon, target, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, tint);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
