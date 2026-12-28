using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace NowExiling;

/// <summary>Nimmt ein kopiertes Basis-Item an, lässt Stats wählen und zeigt die Schritte der Reihe nach.</summary>
public class CraftingForm : CaptionlessForm
{
    private sealed record Row(bool IsPrefix, PickField Stat, PickField Tier)
    {
        public List<ModFamily> Families { get; set; } = [];
        public ModFamily? Family => Stat.SelectedIndex < 0 ? null : Families[Stat.SelectedIndex];
    }

    private readonly CraftingData _data = CraftingData.Load();
    private readonly List<Row> _rows = [];
    private readonly Label _item = Line("Noch kein Item", 12, Theme.Bright), _details = Line("", 9, Theme.Muted);
    private readonly ToggleSwitch _legacy = new()
    {
        Text = "Omen für Regal Orb und Alchemy", Dock = DockStyle.Top, Height = 30, ForeColor = Theme.Text, Margin = new Padding(3, 18, 3, 0),
    };
    private readonly CardList _plan = new(), _buildList = new(), _itemList = new();
    private readonly InventoryView _inventory = new();
    private readonly StageBar _stages = new("Builds sammeln", "Item wählen", "Crafting") { Dock = DockStyle.Top, Height = 42 };
    private readonly Panel[] _pages;
    private readonly CraftingStore _store = CraftingStore.Load(Path.Combine(Settings.Folder, "crafting-plans.json"));
    private readonly PickField _saved = new(false) { Placeholder = "Plan öffnen", Dock = DockStyle.Top, Height = 28, Margin = new Padding(3, 2, 3, 5) };
    private readonly PickField _unit = new(false) { Dock = DockStyle.Top, Height = 28, Margin = new Padding(3, 2, 3, 5) };
    private readonly PickField _league = new(false) { Placeholder = "Noch keine Preise geladen", Dock = DockStyle.Top, Height = 28, Margin = new Padding(3, 2, 3, 5) };
    private readonly TextBox _planName = new()
    {
        Dock = DockStyle.Top, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel, ForeColor = Theme.Bright,
        PlaceholderText = "Name für diesen Plan", MaxLength = 60, Margin = new Padding(3, 2, 3, 5),
    };
    private readonly PickField _folder = new(false) { Dock = DockStyle.Fill, Margin = new Padding(3, 4, 3, 4) };
    private readonly TextBox _folderName = new()
    {
        Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel, ForeColor = Theme.Bright,
        PlaceholderText = "Name für neuen Ordner", MaxLength = 40, Margin = new Padding(12, 6, 3, 4),
    };
    private readonly PickField _base = new(true) { Dock = DockStyle.Top, Height = 28, Margin = new Padding(3, 8, 3, 2), Visible = false };
    private readonly ToggleSwitch _collect = new()
    {
        Text = "Kopierte Build-Codes automatisch hinzufügen", Dock = DockStyle.Top, Height = 34, ForeColor = Theme.Text, Checked = true,
    };
    private readonly List<ReferenceBuild> _builds = [];
    /// <summary>Items der Builds von der Art, die gerade geplant wird.</summary>
    private List<ReferenceItem> _chosen = [];
    private List<string> _bases = [];
    private CraftItem? _current;
    private string _itemText = "", _notice = "";
    /// <summary>Das Item stammt aus den Builds und nicht aus dem Spiel.</summary>
    private bool _isSuggestion;
    private List<LeaguePrices> _prices = [];
    private DateTimeOffset _pricesFor;
    private string _priceError = "";
    private bool _loadingPrices;

    public CraftingForm()
    {
        Text = "Crafting-Reihenfolge (Path of Exile 2)";
        Theme.WindowFrame(this);
        Icon = Theme.AppIcon(new Size(32, 32));
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1120, 780);
        MinimumSize = new Size(860, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Ui(10);
        var side = new TableLayoutPanel { Dock = DockStyle.Left, Width = 430, ColumnCount = 1, AutoScroll = true, Padding = new Padding(18, 4, 14, 12) };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        CraftingTheme.DarkScrollBars(side);
        var paste = new AccentButton { Text = "Item einfügen", Dock = DockStyle.Top, Height = 46, Font = Theme.Ui(13), Margin = new Padding(3, 3, 3, 10) };
        paste.Click += (_, _) => PasteItem();
        side.Controls.Add(paste);
        side.Controls.Add(_item);
        side.Controls.Add(_details);
        _base.Picked += () => UseBase(_bases[_base.SelectedIndex]);
        side.Controls.Add(_base);
        foreach (var isPrefix in new[] { true, false })
        {
            side.Controls.Add(Section(isPrefix ? "Präfixe" : "Suffixe"));
            for (var i = 0; i < 3; i++) AddRow(side, isPrefix);
        }
        _legacy.CheckedChanged += (_, _) => ShowPlan();
        side.Controls.Add(_legacy);
        var hint = Line("Sind wohl nicht mehr zu bekommen. Nur einschalten, wenn du sie hast.", 9, Theme.Muted);
        side.Controls.Add(hint);

        side.Controls.Add(Section("Pläne"));
        side.Controls.Add(_saved);
        side.Controls.Add(_planName);
        var buttons = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, Height = 42, Margin = new Padding(0) };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        foreach (var (text, action) in new (string, Action)[] { ("Speichern", SavePlan), ("Löschen", DeletePlan) })
        {
            var button = new AccentButton { Text = text, Dock = DockStyle.Fill, Font = Theme.Ui(10), Margin = new Padding(3), Secondary = text == "Löschen" };
            button.Click += (_, _) => action();
            buttons.Controls.Add(button);
        }
        side.Controls.Add(buttons);
        side.Controls.Add(Section("Liga für Preise und Handel"));
        side.Controls.Add(_league);
        side.Controls.Add(Section("Preise anzeigen in"));
        side.Controls.Add(_unit);
        var topMost = new ToggleSwitch { Text = "Fenster immer im Vordergrund", Dock = DockStyle.Top, Height = 30, ForeColor = Theme.Text, Margin = new Padding(3, 12, 3, 0) };
        topMost.CheckedChanged += (_, _) => TopMost = topMost.Checked;
        side.Controls.Add(topMost);
        _saved.Picked += OpenPlan;
        _league.Picked += () => { _store.League = _prices[_league.SelectedIndex].League; SaveStore(); ShowPlan(); };
        _league.Enabled = false;
        // Reihenfolge wie in PriceUnit.
        _unit.SetItems(["Exalted und Chaos Orbs", "Exalted Orbs", "Chaos Orbs", "Divine Orbs"], (int)_store.PriceUnit);
        _unit.Picked += () =>
        {
            _store.PriceUnit = (PriceUnit)_unit.SelectedIndex;
            SaveStore();
            // Die Einkaufsliste steht ganz unten und soll dabei im Blick bleiben.
            var scroll = _plan.AutoScrollPosition;
            ShowPlan();
            // Ohne neues Layout kennt die Liste die Höhe der neuen Karten noch nicht.
            _plan.PerformLayout();
            _plan.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
        };
        ListPlans();

        var crafting = new Panel { Dock = DockStyle.Fill };
        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 4, 12, 12) };
        body.Controls.Add(_plan);
        crafting.Controls.Add(body);
        crafting.Controls.Add(side);

        _pages = [BuildPage(), ItemPage(), crafting];
        foreach (var page in _pages) Controls.Add(page);
        _stages.CanOpen = i => i switch { 1 => _builds.Count > 0, 2 => _current is not null, _ => true };
        _stages.Opened += OpenStage;
        Controls.Add(_stages);
        Controls.Add(FolderBar());
        Controls.Add(new CraftingHeader { Text = "Crafting-Reihenfolge", Dock = DockStyle.Top, Height = 76 });
        // Zuletzt hinzugefügt, damit die Fensterleiste ganz oben liegt.
        Controls.Add(new TitleBar(this));
        LoadFolder();
        Corruption.Attach(this);
        Shown += (_, _) => ShowBuilds();
    }

    /// <summary>Seite ohne Auswahlspalte, mittig und nicht breiter als gut lesbar.</summary>
    private static Panel Page(params Control[] content)
    {
        var page = new Panel { Dock = DockStyle.Fill };
        foreach (var control in content) page.Controls.Add(control);
        void Center()
        {
            var margin = Math.Max(page.LogicalToDeviceUnits(18), (page.Width - page.LogicalToDeviceUnits(860)) / 2);
            page.Padding = new Padding(margin, page.LogicalToDeviceUnits(12), margin, page.LogicalToDeviceUnits(12));
        }
        page.Resize += (_, _) => Center();
        return page;
    }

    /// <summary>Auswahl des Ordners, in jedem Schritt zu sehen.</summary>
    private TableLayoutPanel FolderBar()
    {
        var bar = new TableLayoutPanel { Dock = DockStyle.Top, Height = 44, ColumnCount = 5, Padding = new Padding(18, 4, 18, 4) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        foreach (var share in new[] { 38, 30, 16, 16 }) bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, share));
        bar.Controls.Add(new Label { Text = "Ordner", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = Theme.Muted });
        _folder.Picked += () => SwitchFolder(() => _store.ActiveFolder = _store.Folders[_folder.SelectedIndex].Name);
        bar.Controls.Add(_folder);
        bar.Controls.Add(_folderName);
        foreach (var (text, action) in new (string, Action)[] { ("Anlegen", AddFolder), ("Löschen", DeleteFolder) })
        {
            var button = new AccentButton { Text = text, Dock = DockStyle.Fill, Font = Theme.Ui(9.5f), Margin = new Padding(3), Secondary = text == "Löschen" };
            button.Click += (_, _) => action();
            bar.Controls.Add(button);
        }
        return bar;
    }

    private static string FolderText(BuildFolder f) => $"{f.Name} ({(f.Builds.Count == 1 ? "1 Build" : $"{f.Builds.Count} Builds")})";

    private void AddFolder()
    {
        var name = _folderName.Text.Trim();
        if (name.Length == 0) { Tell("Gib links daneben einen Namen für den neuen Ordner ein, zum Beispiel „Knight Schild“."); return; }
        var added = false;
        SwitchFolder(() => added = _store.Add(name));
        if (added) _folderName.Clear();
        else Tell("Einen Ordner mit diesem Namen gibt es schon.");
    }

    private void DeleteFolder()
    {
        var folder = _store.Active;
        if (MessageBox.Show(this, $"Ordner „{folder.Name}“ mit {folder.Builds.Count} Builds und {folder.Plans.Count} Plänen löschen?", Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _store.RemoveActive();
        SaveStore();
        LoadFolder();
    }

    private void SwitchFolder(Action change)
    {
        KeepState();
        change();
        SaveStore();
        LoadFolder();
    }

    /// <summary>Merkt sich im Ordner, woran gerade gearbeitet wird.</summary>
    private void KeepState() => _store.Active.Last = _current is null ? null : CurrentPlan(_planName.Text.Trim());

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        KeepState();
        SaveStore();
        base.OnFormClosing(e);
    }

    /// <summary>Zeigt den aktiven Ordner und macht dort weiter, wo er zuletzt stand.</summary>
    private void LoadFolder()
    {
        var folder = _store.Active;
        _folder.SetItems([.. _store.Folders.Select(FolderText)], _store.Folders.IndexOf(folder));
        _builds.Clear();
        foreach (var code in folder.Builds)
            if (CraftingReference.Read(code, _data).Build is { } build) _builds.Add(build);

        (_current, _chosen, _itemText, _notice) = (null, [], "", "");
        _planName.Clear();
        foreach (var row in _rows)
        {
            row.Families = [];
            Select(row, null);
        }
        ListPlans();
        if (folder.Last is { } last && _data.Parse(last.ItemText).Item is not null) Restore(last);
        OpenStage(_current is not null ? 2 : 0);
    }

    private Panel BuildPage()
    {
        AccentButton Button(string text, Action action)
        {
            var button = new AccentButton { Text = text, Dock = DockStyle.Fill, Font = Theme.Ui(11), Margin = new Padding(3) };
            button.Click += (_, _) => action();
            return button;
        }
        var buttons = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, Height = 52 };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        buttons.Controls.Add(Button("Build-Code einfügen", PasteItem));
        buttons.Controls.Add(Button("Weiter zur Item-Wahl", () =>
        {
            if (_builds.Count > 0) OpenStage(1);
            else Tell("Füge zuerst mindestens einen Build-Code ein. Ohne Builds geht es auch: Item im Spiel mit Strg+C kopieren und hier Strg+V drücken.");
        }));
        // Zuletzt hinzugefügt liegt oben.
        return Page(_buildList, _collect, buttons);
    }

    private void OpenStage(int index)
    {
        for (var i = 0; i < _pages.Length; i++) _pages[i].Visible = i == index;
        _stages.Current = index;
        if (index == 0) ShowBuilds();
        else if (index == 1)
        {
            ShowItems();
            // Mit den Preisen kommt auch die Liga für die Handelsseite.
            LoadPrices();
        }
        else ShowPlan();
    }

    private void ShowBuilds()
    {
        var cards = new List<Control>();
        if (_builds.Count == 0)
            cards.Add(new ListCard("So geht es los",
            [
                new("1.  Auf poe.ninja einen Charakter aus deiner Suchliste öffnen", "", Theme.Bright),
                new("2.  Dort den Path-of-Building-Code kopieren", "", Theme.Bright),
                new("3.  Hier Strg+V drücken und mit weiteren Charakteren wiederholen", "", Theme.Bright),
            ], "Je mehr Builds, desto besser zeigt sich, welche Stats am häufigsten sind. Ohne Builds geht es auch: Item im Spiel mit Strg+C kopieren und hier Strg+V drücken."));
        cards.AddRange(_builds.Select((b, i) => new ListCard($"{i + 1}. {b.Name}", [],
            string.Join(", ", b.Items.GroupBy(x => x.Item.Pool.Class).Select(g => g.Count() > 1 ? $"{g.Count()} × {g.Key}" : g.Key).Concat(b.Uniques.Select(u => u.Name))) + (b.Skipped > 0 ? $". Nicht lesbar: {b.Skipped}" : ""),
            remove: () =>
            {
                _builds.Remove(b);
                BuildsChanged();
            })));
        _buildList.SetCards(cards);
    }

    /// <summary>Links das Inventar, rechts die häufigsten Stats des gewählten Platzes.</summary>
    private TableLayoutPanel ItemPage()
    {
        var page = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(18, 14, 12, 12) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
        (_inventory.Dock, _inventory.Margin) = (DockStyle.Fill, new Padding(3, 3, 20, 3));
        _inventory.Selected += ShowChoice;
        _inventory.Chosen += UseClass;
        page.Controls.Add(_inventory);
        page.Controls.Add(_itemList);
        return page;
    }

    private void ShowItems() => _inventory.SetItems(_builds.SelectMany(b => b.Items).GroupBy(r => (r.Item.Pool.Class, r.OffHand)).ToDictionary(g => g.Key, g => g.Count()),
        CraftingReference.CommonUniques(_builds, _data));

    /// <summary>Zeigt rechts nur das Item, das links gewählt ist.</summary>
    private void ShowChoice(InventoryView.Choice? choice, int position, int count) => _itemList.SetCards(
        choice is null ? []
            : choice.Unique is { } unique ? [UniqueCard(unique), TradeButton("Auf der Handelsseite suchen", l => CraftingTrade.UniqueUrl(l, unique.Name, unique.Base)), .. JewelCards(unique), .. AnointCards(unique.Item.Class)]
            : [ClassCard(choice.Class!), TradeButton("Mit diesen Stats auf der Handelsseite suchen", l => ClassUrl(l, choice.Class!)), .. AnointCards(choice.Class!)],
        choice is null ? "Klicke links ein Item an, dann stehen hier seine Stats."
            : count > 1 ? $"Item {position} von {count} auf diesem Platz. Klicke den Platz noch einmal an, um das nächste zu sehen." : "");

    /// <summary>Sucht nach den Stats, mit denen auch der Crafting-Plan beginnt.</summary>
    private string ClassUrl(string league, string kind)
    {
        var items = OfClass(kind);
        var pool = _data.Parse(BaseText(MostCommonBase(items), items)).Item!.Pool;
        return CraftingTrade.ItemUrl(league, kind, CraftingReference.Choose(CraftingReference.Stats(items.Select(r => r.Item), pool), pool), true);
    }

    private AccentButton TradeButton(string text, Func<string, string> url)
    {
        var button = new AccentButton { Text = text, Height = LogicalToDeviceUnits(42), Font = Theme.Ui(10) };
        button.Click += (_, _) => OpenTrade(url);
        return button;
    }

    private void OpenTrade(Func<string, string> url)
    {
        if (League is not { } league)
        {
            Tell("Die Liga ist noch nicht geladen. " + (_priceError.Length > 0 ? "Die Handelsdaten sind gerade nicht erreichbar." : "Versuche es in ein paar Sekunden noch einmal."));
            return;
        }
        try { CraftingTrade.Open(url(league.League)); }
        catch (Win32Exception e) { Tell($"Der Browser lässt sich nicht öffnen: {e.Message}"); }
    }

    private IEnumerable<UniqueCopy> Copies(UniqueUse unique) =>
        _builds.SelectMany(b => b.Copies).Where(c => c.Name == unique.Name && c.OffHand == unique.OffHand);

    /// <summary>Bei Juwelen je Modifier-Kombination eine Karte, die genau danach sucht.</summary>
    private IEnumerable<Control> JewelCards(UniqueUse unique)
    {
        if (unique.Item.Class != "Jewels") return [];
        return Copies(unique).Where(c => c.Mods.Count > 0).GroupBy(c => string.Join("\n", c.Mods.Order()))
            .OrderByDescending(g => g.Count()).Select((same, index) =>
            {
                var (filters, unknown) = TradeStats.Match(same.First().Mods);
                var footer = $"{same.Count()} × in deinen Builds. " + (filters.Count == 0
                    ? "Diese Modifier kennt die Suche nicht."
                    : "Anklicken: mit diesen Modifiern auf der Handelsseite suchen." + (unknown.Count > 0 ? $" Ohne Filter: {string.Join("; ", unknown)}" : ""));
                Action? search = filters.Count == 0 ? null : () => OpenTrade(l => CraftingTrade.UniqueUrl(l, unique.Name, unique.Base, filters));
                return (Control)new ListCard($"Variante {index + 1}", [.. same.First().Mods.Select(m => new ListCard.Row(m, "", Theme.Text))], footer, search);
            }).ToList();
    }

    /// <summary>Die Anointments aller Vorbilder auf diesem Platz mit ihren Zutaten, die häufigsten zuerst.</summary>
    private IEnumerable<Control> AnointCards(string kind) =>
        _builds.SelectMany(b => b.Anoints).Where(a => a.Class == kind).GroupBy(a => a.Passive)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
            .Select(same =>
            {
                var passive = Anoints.Find(same.Key);
                List<ListCard.Row> rows = passive is null
                    ? [new("Kein Rezept bekannt", "", Theme.Muted)]
                    : [new(string.Join("  +  ", passive.Recipe), "", Theme.Accent), .. passive.Stats.Select(s => new ListCard.Row(s, "", Theme.Text))];
                return (Control)new ListCard($"Anointment: {same.Key}", rows, $"{same.Count()} × in deinen Builds. Zutaten sind Delirium-Flüssigkeiten.");
            }).ToList();

    private ListCard UniqueCard(UniqueUse unique)
    {
        List<ListCard.Row> rows = [new($"In {unique.Count} von {_builds.Count} Builds", "", CraftingTheme.Unique)];
        var socketed = Copies(unique).Where(c => c.Runes.Count > 0)
            .GroupBy(c => string.Join(", ", c.Runes.GroupBy(r => r).Select(r => r.Count() > 1 ? $"{r.Count()} × {r.Key}" : r.Key)))
            .OrderByDescending(g => g.Count()).ToList();
        if (socketed.Count > 0)
        {
            rows.Add(new("Eingesockelt", "", Theme.Muted));
            rows.AddRange(socketed.Select(g => new ListCard.Row(g.Key, $"{g.Count()} ×", Theme.Text)));
        }
        var card = new ListCard(unique.Name, rows, "Unikat, nicht craftbar") { WithPicture = true };
        ShowPicture();
        return card;

        async void ShowPicture()
        {
            var image = await UniqueArt.Load(unique.Item.Art);
            if (!card.IsDisposed) card.Picture = image;
        }
    }

    private ListCard ClassCard(string kind)
    {
        var items = OfClass(kind);
        var pool = _data.Parse(BaseText(MostCommonBase(items), items)).Item!.Pool;
        return new ListCard($"{kind} ({items.Count})",
            [.. CraftingReference.Stats(items.Select(r => r.Item), pool).Take(10).Select(s =>
                new ListCard.Row($"{(s.Target.IsPrefix ? "Präfix" : "Suffix")} {s.Target.Family.Name}", $"{s.Count} von {items.Count}", Theme.Text))],
            "Anklicken zeigt den Crafting-Plan mit den häufigsten Stats.", () => UseClass(kind));
    }

    private static string MostCommonBase(IEnumerable<ReferenceItem> items) => items.GroupBy(r => r.Item.Base).MaxBy(g => g.Count())!.Key;

    /// <summary>Weißes Item dieser Basis mit dem höchsten Item-Level der Vorbilder.</summary>
    private static string BaseText(string name, IEnumerable<ReferenceItem> items) =>
        $"Rarity: Normal\n{name}\n--------\nItem Level: {items.Max(r => r.Item.Level)}";

    private List<ReferenceItem> OfClass(string kind) => [.. _builds.SelectMany(b => b.Items).Where(r => r.Item.Pool.Class == kind)];

    /// <summary>Beginnt einen Plan mit den häufigsten Stats dieser Item-Art.</summary>
    private void UseClass(string kind)
    {
        _chosen = OfClass(kind);
        UseBase(_current?.Pool.Class == kind ? _current.Base : MostCommonBase(_chosen));
        OpenStage(2);
    }

    private void UseBase(string name)
    {
        // Ein schon kopiertes eigenes Item behalten.
        if (_current?.Base != name)
        {
            var text = BaseText(name, _chosen);
            SetItem(_data.Parse(text).Item!, text);
        }
        SelectCommonStats();
    }

    private void SelectCommonStats()
    {
        SelectStats([.. CraftingReference.Choose(CraftingReference.Stats(_chosen.Select(r => r.Item), _current!.Pool), _current.Pool).Select(Saved)]);
        ListBases();
        ShowPlan();
    }

    /// <summary>Basen, die die Vorbilder tragen, und die eigene.</summary>
    private void ListBases()
    {
        var counts = _chosen.GroupBy(r => r.Item.Base).OrderByDescending(g => g.Count()).ToList();
        _bases = [.. counts.Select(g => g.Key)];
        if (_current is not null && !_bases.Contains(_current.Base)) _bases.Insert(0, _current.Base);
        _base.Visible = _chosen.Count > 0;
        _base.SetItems([.. _bases.Select(b => counts.Find(g => g.Key == b) is { } g ? $"{b} ({g.Count()} von {_chosen.Count})" : $"{b} (dein Item)")],
            _current is null ? -1 : _bases.IndexOf(_current.Base));
    }

    private sealed class SectionLabel : Control
    {
        public SectionLabel() => DoubleBuffered = ResizeRedraw = true;

        protected override void OnPaint(PaintEventArgs e)
        {
            CraftingTheme.Prepare(e.Graphics);
            using var font = CraftingTheme.Heading(12);
            using var gold = new SolidBrush(Theme.Bright);
            using var pen = new Pen(Theme.Border);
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
        // In den Namensfeldern bleibt Strg+V gewöhnliches Einfügen.
        if (keyData == (Keys.Control | Keys.V) && !_planName.Focused && !_folderName.Focused) { PasteItem(); return true; }
        if (keyData == Keys.Escape) { Close(); return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void PasteItem()
    {
        string text;
        try { text = Clipboard.GetText(); }
        catch (ExternalException) { text = ""; }
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length > 0 && parts.All(CraftingReference.IsCode)) foreach (var code in parts) AddBuild(code);
        else if (PoeNinja.ParseLink(text) is not null)
            Tell("poe.ninja erlaubt anderen Programmen nicht, Builds abzufragen. Öffne dort einen Charakter, kopiere seinen Path-of-Building-Code und füge ihn hier ein. "
                + "Mit den Codes mehrerer Charaktere siehst du, welche Stats am häufigsten sind.");
        else LoadItem(text);
    }

    private void Tell(string text) => MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);

    /// <summary>Solange Builds gesammelt werden, darf die Zwischenablage auch außerhalb des Spiels nach Codes durchsucht werden.</summary>
    public bool Collecting => _stages.Current == 0 && _collect.Checked;

    /// <summary>Etwas wurde außerhalb des Spiels kopiert, etwa im Browser. Alles außer neuen Codes bleibt unbeachtet.</summary>
    public void BuildCopied(string text)
    {
        if (CraftingReference.IsCode(text) && !_builds.Exists(b => b.Code == text.Trim())) AddBuild(text.Trim(), true);
    }

    /// <summary>Derselbe Code zählt nur einmal.</summary>
    private void AddBuild(string code, bool quiet = false)
    {
        if (_builds.Exists(b => b.Code == code)) { Tell("Dieser Build ist schon dabei."); return; }
        var (build, error) = CraftingReference.Read(code, _data);
        if (build is null)
        {
            // Beim Sammeln kann jeder lange Text wie ein Code aussehen, da stört eine Meldung.
            if (!quiet) Tell(error);
            return;
        }
        _builds.Add(build);
        BuildsChanged();
    }

    private void BuildsChanged()
    {
        _store.Active.Builds = [.. _builds.Select(b => b.Code)];
        SaveStore();
        _folder.SetItems([.. _store.Folders.Select(FolderText)], _store.Folders.IndexOf(_store.Active));
        if (_chosen.Count > 0)
        {
            _chosen = OfClass(_chosen[0].Item.Pool.Class);
            ListBases();
        }
        OpenStage(0);
    }

    private static SavedStat Saved(CraftTarget t) => new(t.Family.Name, t.IsPrefix, t.Family.Perfect, t.Text);

    private void SelectStats(List<SavedStat> stats)
    {
        foreach (var rows in _rows.GroupBy(r => r.IsPrefix))
        {
            var side = stats.Where(s => s.IsPrefix == rows.Key).ToList();
            foreach (var (index, row) in rows.Index()) Select(row, side.ElementAtOrDefault(index));
        }
    }

    private ListCard ReferenceCard()
    {
        var stats = CraftingReference.Stats(_chosen.Select(r => r.Item), _current!.Pool);
        return new($"{_chosen[0].Item.Pool.Class} aus deinen Builds",
            [.. stats.Take(12).Select(s => new ListCard.Row($"{(s.Target.IsPrefix ? "Präfix" : "Suffix")} {s.Target.Text}",
                $"{s.Count} von {_chosen.Count}", Targets().Exists(t => t.Family.Name == s.Target.Family.Name && t.IsPrefix == s.Target.IsPrefix)
                    ? CraftingTheme.Green : Theme.Text))],
            "Grün steht im Plan. Es fehlen Stats, die diese Basis nicht haben kann oder die es nur auf Knochen gibt. Angegeben ist jeweils die mittlere Stufe.");
    }

    public void LoadItem(string text)
    {
        var (item, error) = _data.Parse(text);
        if (item is null) MessageBox.Show(this, error, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        else OwnItem(item, text);
    }

    /// <summary>Ein Item aus dem Spiel. Sind noch keine Stats gewählt und tragen die Builds solche Items, kommen die Stats von dort.</summary>
    private void OwnItem(CraftItem item, string text)
    {
        var otherPool = _chosen.Count > 0 && _isSuggestion && _data.Bases[item.Base] != _data.Bases[_current!.Base];
        if (_chosen.Count > 0 && _chosen[0].Item.Pool.Class != item.Pool.Class || Targets().Count == 0) _chosen = OfClass(item.Pool.Class);
        SetItem(item, text);
        _isSuggestion = false;
        if (_chosen.Count > 0 && (otherPool || Targets().Count == 0)) SelectCommonStats();
        ListBases();
        OpenStage(2);
    }

    /// <summary>
    /// Im Spiel wurde etwas kopiert. Passt es zum Plan, rechnet er ab diesem Stand weiter. Andere Basen ändern einen
    /// begonnenen Plan nicht, sonst wäre er weg, sobald man zwischendurch ein anderes Item ansieht.
    /// </summary>
    public void ItemCopied(string text)
    {
        if (!text.Contains("Item Level:") || text == _itemText) return;
        var (item, error) = _data.Parse(text);
        if (item is not null && (_current is null || Targets().Count == 0 || item.Base == _current.Base
            // Die Basis der Vorbilder ist nur ein Vorschlag, das eigene Item darf eine andere derselben Art haben.
            || _chosen.Count > 0 && _isSuggestion && item.Pool.Class == _current.Pool.Class))
        {
            OwnItem(item, text);
            return;
        }
        _notice = item is null ? error : $"Zuletzt kopiert: {item.Base}. Der Plan gilt weiter für {_current!.Base}. Zum Wechseln hier einfügen.";
        ShowPlan();
    }

    private void SetItem(CraftItem item, string text)
    {
        (_current, _itemText, _notice, _isSuggestion) = (item, text, "", true);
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
        _saved.SetItems([.. _store.Active.Plans.Select(p => p.Name)], _store.Active.Plans.FindIndex(p => p.Name == selected));
        _saved.Placeholder = _store.Active.Plans.Count == 0 ? "Noch keine gespeichert" : "Plan öffnen";
    }

    private void OpenPlan()
    {
        var plan = _store.Active.Plans[_saved.SelectedIndex];
        if (_data.Parse(plan.ItemText).Item is null) Tell("Das Item aus diesem Plan lässt sich nicht mehr lesen.");
        else Restore(plan);
    }

    private SavedPlan CurrentPlan(string name) => new(name, _itemText, [.. Targets().Select(Saved)], _isSuggestion);

    private void Restore(SavedPlan plan)
    {
        SetItem(_data.Parse(plan.ItemText).Item!, plan.ItemText);
        _planName.Text = plan.Name;
        _isSuggestion = plan.IsSuggestion;
        _chosen = OfClass(_current!.Pool.Class);
        ListBases();
        SelectStats(plan.Stats);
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
        _store.Active.Put(CurrentPlan(name));
        SaveStore();
        ListPlans(name);
    }

    private void DeletePlan()
    {
        if (_saved.SelectedIndex < 0) return;
        var name = _store.Active.Plans[_saved.SelectedIndex].Name;
        if (MessageBox.Show(this, $"„{name}“ löschen?", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        _store.Active.Remove(name);
        SaveStore();
        ListPlans();
    }

    private void SaveStore()
    {
        try { _store.Save(); }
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
        if (_current is null) return;
        var cards = new List<Control>();
        if (_notice.Length > 0) cards.Add(new ListCard("Hinweis", [], _notice));
        if (_chosen.Count > 0) cards.Add(ReferenceCard());
        if (targets.Count == 0) cards.Add(Card(null, new("Stats wählen", "Links mindestens einen Stat aussuchen")));
        else if (CraftingPlanner.Check(_current, targets) is { } problem) cards.Add(Card(null, new("Passt nicht zusammen", problem)));
        else
        {
            var steps = CraftingPlanner.Plan(_current, targets, _legacy.Checked);
            var judged = CraftingPlanner.Judge(_current, targets);
            if (judged.Count > 0) cards.Add(ItemStatus(judged, targets.Count));
            cards.Add(TradeButton("Fertiges Item auf der Handelsseite suchen", l => CraftingTrade.ItemUrl(l, _current.Pool.Class, targets, false)));
            var number = 0;
            cards.AddRange(steps.Select(s => Card(s.Optional ? null : ++number, s)));
            if (steps.Count == 0) cards.Add(Card(null, new("Fertig", "Alle gewünschten Stats sind auf dem Item")));
            else
            {
                LoadPrices();
                if (Shopping(steps) is { } shopping) cards.Add(shopping);
            }
        }
        _plan.SetCards(cards, "Ein sinnvoller Weg, kein garantierter und nicht immer der billigste. Chancen sind nicht berücksichtigt.");
    }

    private static StepCard Card(int? number, CraftStep step) => new(number, step);

    private static ListCard ItemStatus(List<(ItemMod Mod, ModVerdict Verdict)> judged, int wanted) =>
        new($"Dein Item: {judged.Count(j => j.Verdict == ModVerdict.Wanted)} von {wanted}",
        [
            .. judged.OrderBy(j => j.Verdict).ThenByDescending(j => j.Mod.IsPrefix).Select(j => new ListCard.Row(
                $"{(j.Mod.IsPrefix ? "Präfix" : "Suffix")} {(j.Mod.Hidden ? "noch verborgen" : j.Mod.Text)}{(j.Mod.Fractured ? " (gesperrt)" : "")}",
                j.Verdict switch { ModVerdict.Wanted => "passt", ModVerdict.Placeholder => "Platzhalter, stört nicht", _ => "muss weg" },
                j.Verdict switch { ModVerdict.Wanted => CraftingTheme.Green, ModVerdict.Placeholder => Theme.Text, _ => CraftingTheme.BrightRed })),
        ], "");

    private ListCard? Shopping(List<CraftStep> steps)
    {
        var league = League;
        var lines = CraftingPrices.List(steps, league, _data.Currency);
        if (lines.Count == 0) return null;
        var rows = lines.OrderByDescending(l => l.Price * l.Count ?? 0).Select(l => new ListCard.Row(
            $"{(l.UpTo ? "bis zu " : "")}{l.Count} × {l.Name}", league is null ? "" : l.Price is { } p ? CraftingPrices.Format(p * l.Count, league, _store.PriceUnit) : "kein Preis",
            Theme.Text)).ToList();
        if (league is not null)
        {
            var total = lines.Sum(l => l.Price * l.Count ?? 0);
            var divine = league.InExalted.GetValueOrDefault("Divine Orb");
            rows.Add(new("Zusammen etwa", CraftingPrices.Format(total, league, _store.PriceUnit), Theme.Accent));
            if (_store.PriceUnit != PriceUnit.Divine && divine > 0 && total >= divine)
                rows.Add(new("", CraftingPrices.Format(total, league, PriceUnit.Divine), Theme.Accent));
        }
        return new("Einkaufsliste", rows, "Für einen Durchlauf ohne Fehlversuch, ohne die Basis. In der Praxis brauchst du von den zufälligen Schritten deutlich mehr. "
            + (league is not null ? $"Durchschnitt der Währungsbörse, Liga {league.League}, Stand {_pricesFor.ToLocalTime():HH:mm} Uhr, ohne Gewähr. {_priceError}"
                : _priceError.Length > 0 ? _priceError : "Preise werden geladen…"));
    }
}
