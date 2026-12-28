using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace NowExiling;

/// <summary>Ausrüstung in der Anordnung des Inventars. Jeder Platz zeigt die häufigste Item-Art der Builds.</summary>
internal sealed class InventoryView : Control, ISpared
{
    public IEnumerable<Rectangle> Spared => Enumerable.Range(0, Slots.Length).Select(i => Rectangle.Ceiling(AreaOf(i)));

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
    /// <summary>Welches Item jeder Platz zeigt, wenn die Builds dort verschiedene tragen.</summary>
    private readonly int[] _shown = new int[Slots.Length];
    private int _hover = -1, _selected = -1;

    /// <summary>Ein Item, das die Builds auf einem Platz tragen: eine craftbare Art oder ein Unikat.</summary>
    public sealed record Choice(string? Class, UniqueUse? Unique, int Count)
    {
        public string Name => Unique?.Name ?? Class!;
    }

    /// <summary>Das angeklickte Item, seine Stelle auf dem Platz (ab 1) und die Zahl der Items dort. Null, solange nichts gewählt ist.</summary>
    public event Action<Choice?, int, int>? Selected;

    /// <summary>Mit der Eingabetaste gewählt, um es zu craften.</summary>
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
        Array.Clear(_shown);
        if (_selected >= 0 && Choices(_selected).Count == 0) _selected = -1;
        Report();
        foreach (var use in uniques) ShowWhenLoaded(use.Item.Art);
    }

    private async void ShowWhenLoaded(string art)
    {
        await UniqueArt.Load(art);
        if (!IsDisposed) Invalidate();
    }

    /// <summary>Was die Builds auf diesem Platz tragen, das Häufigste zuerst.</summary>
    private List<Choice> Choices(int slot)
    {
        var (_, _, classes, offHand) = Slots[slot];
        return [.. _uniques.Where(u => u.OffHand == offHand && classes.Contains(u.Item.Class)).Select(u => new Choice(null, u, u.Count))
            .Concat(classes.Where(c => _counts.ContainsKey((c, offHand))).Select(c => new Choice(c, null, _counts[(c, offHand)])))
            .OrderByDescending(c => c.Count)];
    }

    private List<int> Filled() => [.. Enumerable.Range(0, Slots.Length).Where(i => Choices(i).Count > 0)];

    private RectangleF AreaOf(int slot)
    {
        var cell = Math.Min((Width - 2) / Columns, (Height - 2) / Rows);
        var a = Slots[slot].Area;
        return new((Width - cell * Columns) / 2 + a.X * cell, a.Y * cell + 1, a.Width * cell, a.Height * cell);
    }

    private int At(Point p) => Array.FindIndex([.. Enumerable.Range(0, Slots.Length)], i => AreaOf(i).Contains(p) && Choices(i).Count > 0);

    /// <summary>Wählt einen Platz. Ist er es schon, zeigt er das nächste Item, das die Builds dort tragen.</summary>
    private void Select(int slot)
    {
        if (slot == _selected) _shown[slot] = (_shown[slot] + 1) % Choices(slot).Count;
        _selected = slot;
        Report();
    }

    private void Report()
    {
        Invalidate();
        if (_selected < 0)
        {
            Selected?.Invoke(null, 0, 0);
            return;
        }
        var choices = Choices(_selected);
        var choice = choices[_shown[_selected]];
        AccessibleName = $"{Slots[_selected].Name}: {choice.Name}";
        Selected?.Invoke(choice, _shown[_selected] + 1, choices.Count);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var slot = At(e.Location);
        if (slot == _hover) return;
        _hover = slot;
        Cursor = slot >= 0 ? Cursors.Hand : Cursors.Default;
        _tip.SetToolTip(this, slot < 0 ? null : string.Join("\n", Choices(slot).Select(c => $"{c.Count} × {c.Name}")));
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (At(e.Location) is >= 0 and var slot) Select(slot);
    }

    protected override bool IsInputKey(Keys keyData) => keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var filled = Filled();
        if (filled.Count == 0) return;
        if (e.KeyCode is Keys.Space && _selected >= 0) Select(_selected);
        else if (e.KeyCode is Keys.Enter && _selected >= 0 && Choices(_selected)[_shown[_selected]].Class is { } kind) Chosen?.Invoke(kind);
        else if (e.KeyCode is Keys.Left or Keys.Up or Keys.Right or Keys.Down)
        {
            var next = filled[(Math.Max(filled.IndexOf(_selected), 0) + (_selected < 0 ? 0 : e.KeyCode is Keys.Left or Keys.Up ? filled.Count - 1 : 1)) % filled.Count];
            if (next != _selected) Select(next);
        }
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
            var choices = Choices(i);
            var filled = choices.Count > 0;
            var choice = filled ? choices[_shown[i]] : null;
            var area = Rectangle.Round(AreaOf(i));
            var active = filled && (i == _hover || i == _selected);
            using var back = new SolidBrush(active ? CraftingTheme.CardHover : filled ? CraftingTheme.Card : CraftingTheme.Background);
            g.FillRectangle(back, area);
            CraftingTheme.Frame(g, area, active ? CraftingTheme.Gold : filled ? CraftingTheme.Bronze : Color.FromArgb(38, 33, 26));

            var labels = Rectangle.Inflate(area, -LogicalToDeviceUnits(5), -LogicalToDeviceUnits(3));
            var labelColor = active ? CraftingTheme.Cream : CraftingTheme.Bronze;
            if (choice is not null) TextRenderer.DrawText(g, $"{choice.Count}×", small, labels, labelColor, TextFormatFlags.Right | TextFormatFlags.Bottom);
            if (choices.Count > 1) TextRenderer.DrawText(g, $"{_shown[i] + 1}/{choices.Count}", small, labels, labelColor, TextFormatFlags.Left | TextFormatFlags.Bottom);

            if (choice?.Unique is { } unique && UniqueArt.Load(unique.Item.Art) is { IsCompletedSuccessfully: true, Result: { } art })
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
            var icon = Icon(choice?.Class ?? choice?.Unique?.Item.Class ?? Slots[i].Classes[0]);
            g.DrawImage(icon, target, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, tint);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tip.Dispose();
        base.Dispose(disposing);
    }
}
