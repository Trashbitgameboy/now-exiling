using System.Runtime.InteropServices;

namespace NowExiling;

/// <summary>Nimmt ein kopiertes Basis-Item an, lässt Stats wählen und zeigt die Schritte der Reihe nach.</summary>
public class CraftingForm : Form
{
    private sealed record Row(bool IsPrefix, PickField Stat, PickField Tier)
    {
        public List<ModFamily> Families { get; set; } = [];
        public ModFamily? Family => Stat.SelectedIndex < 0 ? null : Families[Stat.SelectedIndex];
    }

    private readonly CraftingData _data = CraftingData.Load();
    private readonly List<Row> _rows = [];
    private readonly Label _item = Line("Noch kein Item", 12, CraftingTheme.Cream), _details = Line("", 9, CraftingTheme.Muted);
    private readonly ToggleSwitch _legacy = new()
    {
        Text = "Omen für Regal Orb und Alchemy", Dock = DockStyle.Top, Height = 30, ForeColor = CraftingTheme.Text, Margin = new Padding(3, 18, 3, 0),
    };
    private readonly Panel _plan = new() { Dock = DockStyle.Fill, AutoScroll = true, BackColor = CraftingTheme.Background };
    private CraftItem? _current;

    public CraftingForm()
    {
        Text = "Crafting-Reihenfolge (Path of Exile 2)";
        Icon = Theme.AppIcon(new Size(32, 32));
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1120, 780);
        MinimumSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = CraftingTheme.Background;
        ForeColor = CraftingTheme.Text;
        Font = Theme.Ui(10);
        CraftingTheme.DarkScrollBars(_plan);

        var side = new TableLayoutPanel { Dock = DockStyle.Left, Width = 430, ColumnCount = 1, AutoScroll = true, Padding = new Padding(18, 4, 14, 12) };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        CraftingTheme.DarkScrollBars(side);
        var paste = new CrimsonButton { Text = "Item einfügen", Dock = DockStyle.Top, Height = 46, Font = Theme.Ui(13), Margin = new Padding(3, 3, 3, 10) };
        paste.Click += (_, _) => PasteItem();
        side.Controls.Add(paste);
        side.Controls.Add(_item);
        side.Controls.Add(_details);
        foreach (var isPrefix in new[] { true, false })
        {
            side.Controls.Add(new SectionLabel { Text = isPrefix ? "Präfixe" : "Suffixe", Dock = DockStyle.Top, Height = 34, Margin = new Padding(3, 8, 3, 2) });
            for (var i = 0; i < 3; i++) AddRow(side, isPrefix);
        }
        _legacy.CheckedChanged += (_, _) => ShowPlan();
        side.Controls.Add(_legacy);
        var hint = Line("Sind wohl nicht mehr zu bekommen. Nur einschalten, wenn du sie hast.", 9, CraftingTheme.Muted);
        side.Controls.Add(hint);

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 4, 12, 12) };
        body.Controls.Add(_plan);
        Controls.Add(body);
        Controls.Add(side);
        Controls.Add(new CraftingHeader { Text = "Crafting-Reihenfolge", Dock = DockStyle.Top, Height = 76 });
        _plan.Resize += (_, _) => Arrange();
        Shown += (_, _) => ShowPlan();
    }

    private sealed class SectionLabel : Control
    {
        public SectionLabel() => DoubleBuffered = ResizeRedraw = true;

        protected override void OnPaint(PaintEventArgs e)
        {
            CraftingTheme.Prepare(e.Graphics);
            using var font = CraftingTheme.Heading(12);
            using var gold = new SolidBrush(CraftingTheme.Gold);
            using var pen = new Pen(CraftingTheme.DarkBronze);
            e.Graphics.DrawString(Text, font, gold, -3, 0);
            e.Graphics.DrawLine(pen, 0, Height - 4, Width, Height - 4);
        }
    }

    private static Label Line(string text, float size, Color color) =>
        new() { Text = text, AutoSize = true, Dock = DockStyle.Top, Font = Theme.Ui(size), ForeColor = color, Margin = new Padding(0, 0, 3, 2) };

    private void AddRow(TableLayoutPanel side, bool isPrefix)
    {
        PickField Field(bool search, string placeholder, int bottom) => new(search)
        {
            Placeholder = placeholder, Dock = DockStyle.Top, Height = 28, Enabled = false, Margin = new Padding(3, 2, 3, bottom),
        };
        // Die Stufe steht eingerückt unter ihrem Stat und nur, wenn einer gewählt ist.
        var row = new Row(isPrefix, Field(true, "Stat wählen", 0), Field(false, "", 5));
        row.Tier.Margin = new Padding(24, 0, 3, 5);
        row.Tier.Visible = false;
        row.Stat.Picked += () => { FillTiers(row); ShowPlan(); };
        row.Tier.Picked += ShowPlan;
        side.Controls.Add(row.Stat);
        side.Controls.Add(row.Tier);
        _rows.Add(row);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.V)) { PasteItem(); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void PasteItem()
    {
        string text;
        try { text = Clipboard.GetText(); }
        catch (ExternalException) { text = ""; }
        LoadItem(text);
    }

    public void LoadItem(string text)
    {
        var (item, error) = _data.Parse(text);
        if (item is null)
        {
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _current = item;
        _item.Text = item.Base;
        _details.Text = $"Item-Level {item.Level}, höchstens {item.Pool.MaxPerSide} Präfixe und {item.Pool.MaxPerSide} Suffixe";
        foreach (var rows in _rows.GroupBy(r => r.IsPrefix))
            foreach (var (index, row) in rows.Index())
            {
                // Beim Einfügen einer anderen Basis bleibt die Auswahl, soweit es die Stats dort gibt.
                var before = row.Family?.Name;
                var tier = row.Family is { } old ? old.Tiers[row.Tier.SelectedIndex].Text : null;
                var fits = index < item.Pool.MaxPerSide;
                row.Families = fits ? row.IsPrefix ? item.Pool.Prefixes : item.Pool.Suffixes : [];
                row.Stat.Visible = fits;
                row.Stat.SetItems([.. row.Families.Select(f => f.Perfect ? $"{f.Name} (Perfekte Essenz)" : f.Name)],
                    before is null ? -1 : row.Families.FindIndex(f => f.Name == before));
                FillTiers(row, tier);
            }
        ShowPlan();
    }

    private static void FillTiers(Row row, string? selected = null)
    {
        var tiers = row.Family?.Tiers ?? [];
        var index = tiers.FindIndex(t => t.Text == selected);
        // Zur Vorauswahl nicht die beste Stufe, sonst wird jeder Plan unnötig teuer.
        row.Tier.SetItems([.. tiers.Select((t, i) => i == 0 ? $"{t.Text} (beste)" : $"mindestens {t.Text}")],
            index >= 0 ? index : Math.Min(2, tiers.Count - 1));
        row.Tier.Visible = tiers.Count > 0;
    }

    private void ShowPlan()
    {
        var targets = (from r in _rows where r.Family is not null select new CraftTarget(r.Family!, r.IsPrefix, r.Tier.SelectedIndex)).ToList();
        if (_current is null)
        {
            Show([
                (1, new("Im Spiel kopieren", "Auf ein weißes Basis-Item zeigen und Strg+C drücken")),
                (2, new("Hier einfügen", "Strg+V oder der rote Knopf")),
                (3, new("Stats wählen", "Links die gewünschten Stats und die Mindeststufe aussuchen")),
            ]);
        }
        else if (targets.Count == 0) Show([(null, new("Stats wählen", "Links mindestens einen Stat aussuchen"))]);
        else if (CraftingPlanner.Check(_current, targets) is { } problem) Show([(null, new("Passt nicht zusammen", problem))]);
        else
        {
            var number = 0;
            Show([.. CraftingPlanner.Plan(_current, targets, _legacy.Checked).Select(s => (s.Optional ? (int?)null : ++number, s))],
                "Ein sinnvoller Weg, kein garantierter und nicht immer der billigste. Chancen und Preise sind nicht berücksichtigt.");
        }
    }

    private void Show(List<(int? Number, CraftStep Step)> steps, string footer = "")
    {
        _plan.SuspendLayout();
        foreach (var old in _plan.Controls.Cast<Control>().ToList()) old.Dispose();
        _plan.AutoScrollPosition = Point.Empty;
        foreach (var (number, step) in steps)
        {
            var card = new StepCard(number, step);
            card.HeightChanged += Arrange;
            _plan.Controls.Add(card);
        }
        if (footer.Length > 0) _plan.Controls.Add(new Label { Text = footer, Font = Theme.Ui(9), ForeColor = CraftingTheme.Muted });
        _plan.ResumeLayout();
        Arrange();
    }

    private void Arrange()
    {
        // Platz für die Bildlaufleiste immer freihalten, sonst springt die Breite beim Aufklappen.
        var width = _plan.Width - SystemInformation.VerticalScrollBarWidth - LogicalToDeviceUnits(4);
        if (width <= LogicalToDeviceUnits(120)) return;
        _plan.SuspendLayout();
        var y = _plan.AutoScrollPosition.Y + LogicalToDeviceUnits(4);
        foreach (Control control in _plan.Controls)
        {
            var height = control is StepCard card ? card.MeasureHeight(width)
                : TextRenderer.MeasureText(control.Text, control.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height;
            control.SetBounds(0, y, width, height);
            y += height + LogicalToDeviceUnits(8);
        }
        _plan.ResumeLayout();
    }
}
