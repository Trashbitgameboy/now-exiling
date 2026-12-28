using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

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
    private readonly CraftingStore _store = CraftingStore.Load(Path.Combine(Settings.Folder, "crafting-plans.json"));
    private readonly PickField _saved = new(false) { Placeholder = "Plan öffnen", Dock = DockStyle.Top, Height = 28, Margin = new Padding(3, 2, 3, 5) };
    private readonly PickField _league = new(false) { Placeholder = "Noch keine Preise geladen", Dock = DockStyle.Top, Height = 28, Margin = new Padding(3, 2, 3, 5) };
    private readonly TextBox _planName = new()
    {
        Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle, BackColor = CraftingTheme.Card, ForeColor = CraftingTheme.Cream,
        PlaceholderText = "Name für diesen Plan", MaxLength = 60, Margin = new Padding(3, 2, 3, 5),
    };
    private CraftItem? _current;
    private string _itemText = "", _notice = "";
    private List<LeaguePrices> _prices = [];
    private DateTimeOffset _pricesFor;
    private string _priceError = "";
    private bool _loadingPrices;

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
            side.Controls.Add(Section(isPrefix ? "Präfixe" : "Suffixe"));
            for (var i = 0; i < 3; i++) AddRow(side, isPrefix);
        }
        _legacy.CheckedChanged += (_, _) => ShowPlan();
        side.Controls.Add(_legacy);
        var hint = Line("Sind wohl nicht mehr zu bekommen. Nur einschalten, wenn du sie hast.", 9, CraftingTheme.Muted);
        side.Controls.Add(hint);

        side.Controls.Add(Section("Pläne"));
        side.Controls.Add(_saved);
        side.Controls.Add(_planName);
        var buttons = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, Height = 42, Margin = new Padding(0) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (var (text, action) in new (string, Action)[] { ("Speichern", SavePlan), ("Löschen", DeletePlan) })
        {
            var button = new CrimsonButton { Text = text, Dock = DockStyle.Fill, Font = Theme.Ui(10), Margin = new Padding(3) };
            button.Click += (_, _) => action();
            buttons.Controls.Add(button);
        }
        side.Controls.Add(buttons);
        side.Controls.Add(Section("Liga für die Preise"));
        side.Controls.Add(_league);
        var topMost = new ToggleSwitch { Text = "Fenster immer im Vordergrund", Dock = DockStyle.Top, Height = 30, ForeColor = CraftingTheme.Text, Margin = new Padding(3, 12, 3, 0) };
        topMost.CheckedChanged += (_, _) => TopMost = topMost.Checked;
        side.Controls.Add(topMost);
        _saved.Picked += OpenPlan;
        _league.Picked += () => { _store.League = _prices[_league.SelectedIndex].League; SaveStore(_store.Save); ShowPlan(); };
        _league.Enabled = false;
        ListPlans();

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

    private static SectionLabel Section(string text) => new() { Text = text, Dock = DockStyle.Top, Height = 34, Margin = new Padding(3, 8, 3, 2) };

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
        if (item is null) MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        else SetItem(item, text);
    }

    /// <summary>
    /// Im Spiel wurde etwas kopiert. Passt es zum Plan, rechnet er ab diesem Stand weiter. Andere Basen ändern einen
    /// begonnenen Plan nicht, sonst wäre er weg, sobald man zwischendurch ein anderes Item ansieht.
    /// </summary>
    public void ItemCopied(string text)
    {
        if (!text.Contains("Item Level:") || text == _itemText) return;
        var (item, error) = _data.Parse(text);
        if (item is not null && (_current is null || Targets().Count == 0 || item.Base == _current.Base)) { SetItem(item, text); return; }
        _notice = item is null ? error : $"Zuletzt kopiert: {item.Base}. Der Plan gilt weiter für {_current!.Base}. Zum Wechseln hier einfügen.";
        ShowPlan();
    }

    private void SetItem(CraftItem item, string text)
    {
        (_current, _itemText, _notice) = (item, text, "");
        _item.Text = item.Base;
        _details.Text = $"Item-Level {item.Level}, höchstens {item.Pool.MaxPerSide} Präfixe und {item.Pool.MaxPerSide} Suffixe";
        foreach (var rows in _rows.GroupBy(r => r.IsPrefix))
            foreach (var (index, row) in rows.Index())
            {
                // Beim Einfügen einer anderen Basis bleibt die Auswahl, soweit es die Stats dort gibt.
                var before = row.Family;
                var tier = before?.Tiers[row.Tier.SelectedIndex].Text;
                var fits = index < item.Pool.MaxPerSide;
                row.Families = fits ? row.IsPrefix ? item.Pool.Prefixes : item.Pool.Suffixes : [];
                row.Stat.Visible = fits;
                Select(row, before is null ? null : new(before.Name, row.IsPrefix, before.Perfect, tier!));
            }
        ShowPlan();
    }

    private static void Select(Row row, SavedStat? stat)
    {
        row.Stat.SetItems([.. row.Families.Select(f => f.Perfect ? $"{f.Name} (Perfekte Essenz)" : f.Name)],
            stat is null ? -1 : row.Families.FindIndex(f => f.Name == stat.Name && f.Perfect == stat.Perfect));
        FillTiers(row, stat?.Tier);
    }

    private void ListPlans(string? selected = null)
    {
        _saved.SetItems([.. _store.Plans.Select(p => p.Name)], _store.Plans.FindIndex(p => p.Name == selected));
        _saved.Placeholder = _store.Plans.Count == 0 ? "Noch keine gespeichert" : "Plan öffnen";
    }

    private void OpenPlan()
    {
        var plan = _store.Plans[_saved.SelectedIndex];
        var (item, error) = _data.Parse(plan.ItemText);
        if (item is null)
        {
            MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _planName.Text = plan.Name;
        SetItem(item, plan.ItemText);
        foreach (var rows in _rows.GroupBy(r => r.IsPrefix))
        {
            var stats = plan.Stats.Where(s => s.IsPrefix == rows.Key).ToList();
            foreach (var (index, row) in rows.Index()) Select(row, stats.ElementAtOrDefault(index));
        }
        ShowPlan();
    }

    private void SavePlan()
    {
        var name = _planName.Text.Trim();
        var problem = _current is null || Targets().Count == 0 ? "Zuerst ein Item einfügen und Stats wählen."
            : name.Length == 0 ? "Gib dem Plan einen Namen." : null;
        if (problem is not null)
        {
            MessageBox.Show(this, problem, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        SaveStore(() => _store.Put(new(name, _itemText,
            [.. Targets().Select(t => new SavedStat(t.Family.Name, t.IsPrefix, t.Family.Perfect, t.Text))])));
        ListPlans(name);
    }

    private void DeletePlan()
    {
        if (_saved.SelectedIndex < 0) return;
        var name = _store.Plans[_saved.SelectedIndex].Name;
        if (MessageBox.Show(this, $"„{name}“ löschen?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        SaveStore(() => _store.Remove(name));
        ListPlans();
    }

    private void SaveStore(Action save)
    {
        try { save(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Nicht gespeichert: {e.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Holt höchstens einmal je Stunde neue Preise. Ohne Internet bleibt die Einkaufsliste ohne Preise.</summary>
    private async void LoadPrices()
    {
        // Kurz nach der vollen Stunde fehlt die neue Datei womöglich noch.
        var hour = CraftingPrices.CurrentHour(DateTimeOffset.UtcNow.AddMinutes(-5));
        if (_loadingPrices || _pricesFor == hour) return;
        _loadingPrices = true;
        try
        {
            var prices = await CraftingPrices.Fetch(hour, _data.Currency);
            if (IsDisposed) return;
            (_prices, _priceError) = (prices, "");
            _league.SetItems([.. prices.Select(p => p.League)], prices.FindIndex(p => p.League == League?.League));
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (IsDisposed) return;
            _priceError = "Preise sind gerade nicht erreichbar.";
        }
        // Auch nach einem Fehler erst zur nächsten Stunde wieder, sonst fragt jeder Klick erneut an.
        _pricesFor = hour;
        _loadingPrices = false;
        ShowPlan();
    }

    private LeaguePrices? League => _prices.Find(p => p.League == _store.League) ?? _prices.FirstOrDefault();

    private List<CraftTarget> Targets() =>
        [.. from r in _rows where r.Family is not null select new CraftTarget(r.Family!, r.IsPrefix, r.Tier.SelectedIndex)];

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
        var targets = Targets();
        if (_current is null)
        {
            Show([
                Card(1, new("Im Spiel kopieren", "Auf ein Item zeigen und Strg+C drücken, am besten auf ein weißes Basis-Item")),
                Card(2, new("Hier einfügen", "Strg+V oder der rote Knopf")),
                Card(3, new("Stats wählen", "Links die gewünschten Stats und die Mindeststufe aussuchen")),
                Card(4, new("Nach jedem Schritt wieder kopieren", "Solange dieses Fenster offen ist, liest es jedes im Spiel kopierte Item und zeigt, was passt und was als Nächstes kommt",
                    "Strg+Alt+C ist genauer als Strg+C, weil dann die Stufen dabeistehen.")),
            ]);
            return;
        }
        var cards = new List<Control>();
        if (_notice.Length > 0) cards.Add(new ListCard("Hinweis", [], _notice));
        if (targets.Count == 0) cards.Add(Card(null, new("Stats wählen", "Links mindestens einen Stat aussuchen")));
        else if (CraftingPlanner.Check(_current, targets) is { } problem) cards.Add(Card(null, new("Passt nicht zusammen", problem)));
        else
        {
            var steps = CraftingPlanner.Plan(_current, targets, _legacy.Checked);
            var judged = CraftingPlanner.Judge(_current, targets);
            if (judged.Count > 0) cards.Add(ItemStatus(judged, targets.Count));
            var number = 0;
            cards.AddRange(steps.Select(s => Card(s.Optional ? null : ++number, s)));
            if (steps.Count == 0) cards.Add(Card(null, new("Fertig", "Alle gewünschten Stats sind auf dem Item")));
            else
            {
                LoadPrices();
                if (Shopping(steps) is { } shopping) cards.Add(shopping);
            }
        }
        Show(cards, "Ein sinnvoller Weg, kein garantierter und nicht immer der billigste. Chancen sind nicht berücksichtigt.");
    }

    private StepCard Card(int? number, CraftStep step)
    {
        var card = new StepCard(number, step);
        card.HeightChanged += Arrange;
        return card;
    }

    private static ListCard ItemStatus(List<(ItemMod Mod, ModVerdict Verdict)> judged, int wanted) =>
        new($"Dein Item: {judged.Count(j => j.Verdict == ModVerdict.Wanted)} von {wanted}",
        [
            .. judged.OrderBy(j => j.Verdict).ThenByDescending(j => j.Mod.IsPrefix).Select(j => new ListCard.Row(
                $"{(j.Mod.IsPrefix ? "Präfix" : "Suffix")} {(j.Mod.Hidden ? "noch verborgen" : j.Mod.Text)}{(j.Mod.Fractured ? " (gesperrt)" : "")}",
                j.Verdict switch { ModVerdict.Wanted => "passt", ModVerdict.Placeholder => "Platzhalter, stört nicht", _ => "muss weg" },
                j.Verdict switch { ModVerdict.Wanted => CraftingTheme.Green, ModVerdict.Placeholder => CraftingTheme.Text, _ => CraftingTheme.BrightRed })),
        ], "");

    private ListCard? Shopping(List<CraftStep> steps)
    {
        var league = League;
        var lines = CraftingPrices.List(steps, league, _data.Currency);
        if (lines.Count == 0) return null;
        var culture = CultureInfo.GetCultureInfo("de-DE");
        string Amount(double value) => value.ToString(value < 10 ? "0.#" : "N0", culture);
        var rows = lines.OrderByDescending(l => l.Price * l.Count ?? 0).Select(l => new ListCard.Row(
            $"{(l.UpTo ? "bis zu " : "")}{l.Count} × {l.Name}", league is null ? "" : l.Price is { } p ? p * l.Count < 0.1 ? "unter 0,1 ex" : $"{Amount(p * l.Count)} ex" : "kein Preis",
            CraftingTheme.Text)).ToList();
        if (league is not null)
        {
            var total = lines.Sum(l => l.Price * l.Count ?? 0);
            var divine = league.InExalted.GetValueOrDefault("Divine Orb");
            rows.Add(new("Zusammen etwa", $"{Amount(total)} ex{(divine > 0 && total >= divine ? $" ({Amount(total / divine)} div)" : "")}", CraftingTheme.Gold));
        }
        return new("Einkaufsliste", rows, "Für einen Durchlauf ohne Fehlversuch, ohne die Basis. In der Praxis brauchst du von den zufälligen Schritten deutlich mehr. "
            + (league is not null ? $"Durchschnitt der Währungsbörse, Liga {league.League}, Stand {_pricesFor.ToLocalTime():HH:mm} Uhr, ohne Gewähr. {_priceError}"
                : _priceError.Length > 0 ? _priceError : "Preise werden geladen…"));
    }

    private void Show(List<Control> cards, string footer = "")
    {
        _plan.SuspendLayout();
        foreach (var old in _plan.Controls.Cast<Control>().ToList()) old.Dispose();
        _plan.AutoScrollPosition = Point.Empty;
        foreach (var card in cards) _plan.Controls.Add(card);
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
                : control is ListCard list ? list.MeasureHeight(width)
                : TextRenderer.MeasureText(control.Text, control.Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak).Height;
            control.SetBounds(0, y, width, height);
            y += height + LogicalToDeviceUnits(8);
        }
        _plan.ResumeLayout();
    }
}
