namespace NowExiling;

public class TrayApp : ApplicationContext
{
    private readonly Settings _settings = Settings.Load();
    private readonly Presence _presence = new();
    private DiscordWatcher _discord = new();
    private readonly NotifyIcon _icon;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 3000 };
    private LogTail? _tail;
    private bool _settingsOpen;

    public TrayApp()
    {
        _icon = new NotifyIcon
        {
            Icon = Theme.AppIcon(SystemInformation.SmallIconSize),
            Text = "now-exiling",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip { Renderer = new ThemeMenuRenderer(), Font = Theme.Serif(10) },
        };
        _icon.ContextMenuStrip.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        BuildMenu();

        _timer.Tick += (_, _) => Update();
        _timer.Start();
        if (_settings.AccountName.Length == 0) OpenSettings();
    }

    private void Update()
    {
        // Beim Abschalten vergessen, damit späteres Einschalten nicht sofort beendet.
        if (!_settings.ExitWithDiscord) _discord = new();
        // Nicht beenden, solange der Einstellungsdialog offen ist.
        else if (_discord.IsClosed(DiscordWatcher.IsRunning(), DateTime.UtcNow) && !_settingsOpen) { Exit(); return; }

        var game = GameDetector.Find();
        if (game is null) { _presence.Clear(); return; }

        var tracker = game.IsPoe2 ? _settings.Poe2 : _settings.Poe1;
        tracker.LogPath = game.LogPath;
        try
        {
            if (_tail?.Path != game.LogPath) _tail = new LogTail(game.LogPath);
            var changed = false;
            foreach (var line in _tail.ReadNewLines())
                if (LogParser.Parse(line) is { } e) { tracker.Apply(e); changed = true; }
            if (changed) _settings.Save();
        }
        catch (IOException) { _tail = null; }
        catch (UnauthorizedAccessException) { _tail = null; }

        _presence.Show(Settings.DiscordAppId,
            Presence.Describe(game.IsPoe2, _settings.AccountName, tracker.CurrentCharacter));
    }

    private void BuildMenu()
    {
        var items = _icon.ContextMenuStrip!.Items;
        items.Clear();
        AddGame(items, "Path of Exile 2", _settings.Poe2);
        AddGame(items, "Path of Exile", _settings.Poe1);
        items.Add(new ToolStripSeparator());
        items.Add("Einstellungen…", null, (_, _) => OpenSettings());
        items.Add("Beenden", null, (_, _) => Exit());
    }

    private void AddGame(ToolStripItemCollection items, string title, CharacterTracker tracker)
    {
        var menu = new ToolStripMenuItem($"{title}: {tracker.Current ?? "–"}");
        var playing = new ToolStripMenuItem("Ich spiele gerade");
        var mine = new ToolStripMenuItem("Meine Charaktere");
        // Eigene zuerst, damit sie nicht zwischen Gruppenmitgliedern verschwinden.
        foreach (var c in tracker.Characters.OrderByDescending(c => c.Mine).Take(25))
        {
            var label = $"{c.Name} (Level {c.Level} {c.Class})";
            playing.DropDownItems.Add(new ToolStripMenuItem(label, null, (_, _) =>
            {
                tracker.Select(c.Name);
                _settings.Save();
            }) { Checked = c.Name == tracker.Current });
            mine.DropDownItems.Add(new ToolStripMenuItem(label, null, (_, _) =>
            {
                c.Mine = !c.Mine;
                _settings.Save();
            }) { Checked = c.Mine });
        }
        playing.Enabled = mine.Enabled = tracker.Characters.Count > 0;
        menu.DropDownItems.AddRange(new ToolStripItem[] { playing, mine });
        foreach (var sub in new[] { menu, playing, mine })
            sub.DropDown.Renderer = _icon.ContextMenuStrip!.Renderer;
        items.Add(menu);
    }

    private void OpenSettings()
    {
        if (_settingsOpen) return;
        _settingsOpen = true;
        using (var form = new SettingsForm(_settings)) form.ShowDialog();
        _settingsOpen = false;
    }

    private void Exit()
    {
        _timer.Stop();
        _presence.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        ExitThread();
    }
}
