namespace NowExiling;

/// <summary>Nimmt ein kopiertes Basis-Item an, lässt Stats wählen und zeigt die Schritte der Reihe nach.</summary>
public class CraftingForm : Form
{
    private sealed record Choice(ModFamily? Family)
    {
        public override string ToString() => Family?.Name ?? "–";
    }

    private sealed record Row(bool IsPrefix, ComboBox Stat, ComboBox Tier);

    private readonly CraftingData _data = CraftingData.Load();
    private readonly List<Row> _rows = [];
    private readonly Label _item = new() { AutoSize = true, Font = Theme.Ui(12, FontStyle.Bold), ForeColor = Theme.Light, Margin = new Padding(12, 9, 0, 0) };
    private readonly RichTextBox _steps = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Background, ForeColor = Theme.Text,
        DetectUrls = false, TabStop = false,
    };
    private CraftItem? _current;
    private bool _filling;

    public CraftingForm()
    {
        Text = "Crafting-Reihenfolge (Path of Exile 2)";
        Icon = Theme.AppIcon(new Size(32, 32));
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(900, 780);
        MinimumSize = new Size(640, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Ui(10);

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Panel, Padding = new Padding(8) };
        var paste = new AccentButton { Text = "Item einfügen (Strg+V)", Size = new Size(190, 34) };
        paste.Click += (_, _) => PasteItem();
        bar.Controls.Add(paste);
        bar.Controls.Add(_item);

        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(12, 8, 12, 8) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (var isPrefix in new[] { true, false })
        {
            grid.Controls.Add(Heading(isPrefix ? "Präfixe" : "Suffixe"));
            grid.Controls.Add(Heading("Mindestens"));
            for (var i = 0; i < CraftingPlanner.MaxPerSide; i++) AddRow(grid, isPrefix);
        }

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 8, 8) };
        body.Controls.Add(_steps);
        Controls.Add(body);
        Controls.Add(grid);
        Controls.Add(bar);
        ShowPlan();
    }

    private static Label Heading(string text) => new() { Text = text, AutoSize = true, ForeColor = Theme.Gold, Margin = new Padding(3, 6, 0, 0) };

    private void AddRow(TableLayoutPanel grid, bool isPrefix)
    {
        ComboBox Box() => new()
        {
            DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, Dock = DockStyle.Fill, Enabled = false,
            BackColor = Theme.Panel, ForeColor = Theme.Bright, MaxDropDownItems = 20,
        };
        var row = new Row(isPrefix, Box(), Box());
        row.Stat.SelectedIndexChanged += (_, _) => { if (!_filling) { FillTiers(row); ShowPlan(); } };
        row.Tier.SelectedIndexChanged += (_, _) => { if (!_filling) ShowPlan(); };
        grid.Controls.Add(row.Stat);
        grid.Controls.Add(row.Tier);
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
        catch (System.Runtime.InteropServices.ExternalException) { text = ""; }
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
        _item.Text = $"{item.Base}, Item-Level {item.Level}";
        _filling = true;
        foreach (var row in _rows)
        {
            // Beim Einfügen einer anderen Basis bleibt die Auswahl, soweit es die Stats dort gibt.
            var before = (row.Stat.SelectedItem as Choice)?.Family?.Name;
            var tier = (row.Tier.SelectedItem as ModTier)?.Text;
            row.Stat.Items.Clear();
            row.Stat.Items.Add(new Choice(null));
            foreach (var family in row.IsPrefix ? item.Pool.Prefixes : item.Pool.Suffixes) row.Stat.Items.Add(new Choice(family));
            row.Stat.SelectedIndex = Math.Max(0, before is null ? 0 : row.Stat.FindStringExact(before));
            row.Stat.Enabled = true;
            FillTiers(row, tier);
        }
        _filling = false;
        ShowPlan();
    }

    private void FillTiers(Row row, string? selected = null)
    {
        var filling = _filling;
        _filling = true;
        var family = (row.Stat.SelectedItem as Choice)?.Family;
        row.Tier.Items.Clear();
        row.Tier.DisplayMember = nameof(ModTier.Text);
        row.Tier.Enabled = family is not null;
        if (family is not null)
        {
            foreach (var tier in family.Tiers) row.Tier.Items.Add(tier);
            var index = family.Tiers.FindIndex(t => t.Text == selected);
            // Zur Vorauswahl nicht die beste Stufe, sonst wird jeder Plan unnötig teuer.
            row.Tier.SelectedIndex = index >= 0 ? index : Math.Min(2, family.Tiers.Count - 1);
        }
        _filling = filling;
    }

    private void ShowPlan()
    {
        _steps.Clear();
        if (_current is null)
        {
            Write("So geht es\n", Theme.Light, FontStyle.Bold);
            Write("1. Im Spiel auf ein weißes Basis-Item zeigen und Strg+C drücken.\n2. Hier Strg+V drücken.\n"
                + "3. Oben die gewünschten Stats und die Mindeststufe wählen.", Theme.Text);
            return;
        }
        var targets = (from r in _rows
                       let family = (r.Stat.SelectedItem as Choice)?.Family
                       where family is not null
                       select new CraftTarget(family, r.IsPrefix, r.Tier.SelectedIndex)).ToList();
        if (targets.Count == 0) { Write("Oben mindestens einen Stat wählen.", Theme.Muted); return; }
        if (CraftingPlanner.Check(targets) is { } problem) { Write(problem, Theme.Light); return; }

        var number = 0;
        foreach (var step in CraftingPlanner.Plan(_current, targets))
        {
            Write($"{++number}. {step.Currency}\n", Theme.Light, FontStyle.Bold);
            Write($"{step.Action}\n", Theme.Text);
            if (step.OnMiss.Length > 0) Write($"Falls nicht: {step.OnMiss}\n", Theme.Muted);
            Write("\n", Theme.Text);
        }
        Write("Ein sinnvoller Weg, kein garantierter und nicht immer der billigste. Chancen und Preise sind nicht berücksichtigt.", Theme.Muted);
        _steps.Select(0, 0);
        _steps.ScrollToCaret();
    }

    private void Write(string text, Color color, FontStyle style = FontStyle.Regular)
    {
        _steps.SelectionStart = _steps.TextLength;
        _steps.SelectionColor = color;
        using var font = Theme.Ui(style == FontStyle.Bold ? 11 : 10, style);
        _steps.SelectionFont = font;
        _steps.AppendText(text);
    }
}
