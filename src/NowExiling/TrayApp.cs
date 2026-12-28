using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace NowExiling;

public class TrayApp : ApplicationContext
{
    private readonly Settings _settings = Settings.Load();
    private readonly Presence _presence = new();
    private DiscordWatcher _discord = new();
    private readonly NotifyIcon _icon;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 3000 };
    private LogTail? _tail;
    private AreaTracker _area = new();
    private DateTime _nextUpdateCheck = DateTime.UtcNow;
    private bool _restartPending;
    private bool _settingsOpen;
    private readonly ClipboardWatcher _clipboard = new();
    private readonly HashSet<string> _uploaded = [];
    private string? _lastBugId;
    private readonly HotKey _expeditionKey = new(Keys.F9), _placedKey = new(Keys.F10), _endKey = new(Keys.F11);
    private bool _keyWarned;
    private ExpeditionForm? _expedition;
    private RouteTracker? _tracker;
    private RouteOverlay? _overlay;
    private CraftingForm? _crafting;

    public TrayApp()
    {
        _icon = new NotifyIcon
        {
            Icon = Theme.AppIcon(SystemInformation.SmallIconSize),
            Text = "now-exiling",
            Visible = true,
            ContextMenuStrip = new ContextMenuStrip { Renderer = new ThemeMenuRenderer(), Font = Theme.Ui(10) },
        };
        _icon.ContextMenuStrip.Opening += (_, e) => { BuildMenu(); e.Cancel = false; };
        BuildMenu();

        Autostart.Refresh();
        Updater.DeleteOldVersion(Environment.ProcessPath!);
        _clipboard.Changed += OnClipboardChanged;
        _expeditionKey.Pressed += OnExpeditionKey;
        _placedKey.Pressed += () => { _tracker?.Advance(); _overlay?.ShowState(""); };
        _endKey.Pressed += CloseOverlay;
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

        CheckForUpdate();

        var game = GameDetector.Find();
        // Nur belegen, solange ein Spiel läuft, damit das Kürzel sonst anderen Programmen gehört.
        if (_overlay is not null && (game is null || !_settings.ExpeditionHotKey)) CloseOverlay();
        if (!_expeditionKey.SetActive(game is not null && _settings.ExpeditionHotKey) && !_keyWarned)
        {
            _keyWarned = true;
            _icon.ShowBalloonTip(5000, "Expeditions-Route nicht verfügbar",
                $"{HotKey.Name(Keys.F9)} ist schon von einem anderen Programm belegt.", ToolTipIcon.Warning);
        }
        if (game is null)
        {
            _presence.Clear();
            // Nicht mitten im Spiel, beim Ändern der Einstellungen oder beim Crafting neu starten.
            if (_restartPending && !_settingsOpen && _crafting is null) Restart();
            return;
        }

        var tracker = game.IsPoe2 ? _settings.Poe2 : _settings.Poe1;
        tracker.LogPath = game.LogPath;
        try
        {
            if (_tail?.Path != game.LogPath)
            {
                _tail = new LogTail(game.LogPath);
                _area = new();
            }
            var changed = false;
            foreach (var line in _tail.ReadNewLines())
            {
                _area.Apply(line);
                if (LogParser.Parse(line) is { } e) { tracker.Apply(e); changed = true; }
            }
            if (changed) _settings.Save();
        }
        catch (IOException) { _tail = null; }
        catch (UnauthorizedAccessException) { _tail = null; }

        _presence.Show(Settings.DiscordAppId,
            Presence.Describe(game.IsPoe2, _settings.AccountName, tracker.CurrentCharacter,
                _settings.ShowArea ? _area.Describe() : null, _settings.ShowDeaths));
    }

    private async void CheckForUpdate()
    {
#if !DEBUG // Sonst ersetzt sich ein selbst gebautes Programm durch das Release.
        if (!_settings.AutoUpdate || _restartPending || DateTime.UtcNow < _nextUpdateCheck) return;
        _nextUpdateCheck = DateTime.UtcNow.AddHours(6);
        try
        {
            if (await Updater.InstallLatest(Environment.ProcessPath!) is not { } version) return;
            _restartPending = true;
            _icon.ShowBalloonTip(5000, "Update installiert",
                $"Version {version} startet, sobald das Spiel beendet ist.", ToolTipIcon.Info);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            // Offline oder GitHub nicht erreichbar: beim nächsten Mal wieder versuchen.
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _icon.ShowBalloonTip(5000, "Update fehlgeschlagen", e.Message, ToolTipIcon.Warning);
        }
#endif
    }

    private void Restart()
    {
        _restartPending = false;
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, Updater.RestartArgument) { UseShellExecute = false });
        Exit();
    }

    /// <summary>Ein Tastendruck, eine Aufnahme: öffnet die Planung oder prüft die laufende Route.</summary>
    private void OnExpeditionKey()
    {
        if (GameDetector.FindForeground() is not { } game) return;
        // Ältere Windows-Versionen können das Overlay nicht aus der Aufnahme heraushalten.
        var hide = _overlay is { HiddenFromCapture: false };
        if (hide) { _overlay!.Hide(); Thread.Sleep(50); }
        var taken = ScreenCapture.TakeForegroundWindow();
        if (hide) _overlay!.Show();
        if (taken is not var (shot, bounds)) return;

        var pixels = ScreenCapture.ToPixels(shot);
        var settings = game.IsPoe2 ? _settings.Expedition2 : _settings.Expedition1;
        if (ScreenCapture.IsBlack(pixels))
        {
            shot.Dispose();
            _icon.ShowBalloonTip(5000, "Expeditions-Route", "Das Bild ist schwarz. Stelle das Spiel auf „Fenster-Vollbild“ um.",
                ToolTipIcon.Warning);
            return;
        }
        if (_overlay is not null)
        {
            shot.Dispose();
            var result = _tracker!.Update(SymbolFinder.FindAll(pixels, settings.Symbols));
            _overlay.ShowState(result switch
            {
                TrackResult.MapNotFound => "Karte nicht erkannt. Ist sie eingeblendet und gleich groß wie bei der Planung?",
                TrackResult.Replanned => "Ladung liegt anders als geplant, Route neu berechnet",
                TrackResult.Progress => "Gelegte Ladung erkannt",
                _ when settings.Symbols.All(s => s.Kind != MarkKind.Placed) => "Symbol für gelegte Ladungen noch nicht gelernt",
                _ => "Keine neue Ladung erkannt",
            }, bounds);
            return;
        }

        _expedition?.Close();
        var window = GetForegroundWindow();
        var form = _expedition = new ExpeditionForm(shot, pixels, game.IsPoe2, settings);
        form.FormClosed += (_, _) =>
        {
            _expedition = null;
            _settings.Save();
            if (form.Accepted is not { } tracker) return;
            ShowOverlay(tracker, bounds);
            SetForegroundWindow(window);
        };
        form.Show();
        form.Activate();
    }

    private void ShowOverlay(RouteTracker tracker, Rectangle bounds)
    {
        _tracker = tracker;
        _overlay = new RouteOverlay(tracker, bounds);
        _overlay.Show();
        // Diese beiden sind nur belegt, solange das Overlay zu sehen ist.
        if (!_placedKey.SetActive(true) | !_endKey.SetActive(true))
            _overlay.ShowState("Ein Tastenkürzel ist von einem anderen Programm belegt");
    }

    private void CloseOverlay()
    {
        _placedKey.SetActive(false);
        _endKey.SetActive(false);
        _overlay?.Close();
        (_overlay, _tracker) = (null, null);
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hwnd);

    private async void OnClipboardChanged()
    {
        if (_crafting is { Collecting: true })
        {
            try { _crafting.BuildCopied(Clipboard.GetText()); }
            catch (ExternalException) { } // Gerade gesperrt, der Code lässt sich noch von Hand einfügen.
        }
        // Sonst nur im Spiel Kopiertes ansehen, nichts aus anderen Programmen.
        if (!_settings.BugReports && _crafting is null || GameDetector.FindForeground() is not { } game) return;
        if (game.IsPoe2 && _crafting is not null)
        {
            try { _crafting.ItemCopied(Clipboard.GetText()); }
            catch (ExternalException) { } // Gerade gesperrt, beim nächsten Kopieren klappt es wieder.
        }
        if (!_settings.BugReports) return;
        try
        {
            // Manche Programme setzen denselben Inhalt mehrmals.
            if (BugReport.ParseId(Clipboard.GetText()) is not { } id || id == _lastBugId) return;
            _lastBugId = id;

            var images = new List<string>();
            var failed = 0;
            if (_settings.ImgBbKey.Length > 0)
            {
                foreach (var file in Screenshots.FindRecent(Screenshots.Folder(game.IsPoe2), DateTime.UtcNow))
                {
                    if (_uploaded.Contains(file.FullName)) continue;
                    if (await UploadScreenshot(file) is { } url) images.Add(url);
                    else failed++;
                }
            }
            var system = await Task.Run(SystemInfo.Describe);
            Process.Start(new ProcessStartInfo(BugReport.ForumUrl(game.IsPoe2, id, system, images, failed))
                { UseShellExecute = true });
        }
        catch (Exception e) when (e is ExternalException or IOException or UnauthorizedAccessException)
        {
            // Zwischenablage gesperrt, Ordner nicht lesbar oder kein Browser.
            _icon.ShowBalloonTip(5000, "Bug-Bericht fehlgeschlagen", e.Message, ToolTipIcon.Warning);
        }
    }

    private async Task<string?> UploadScreenshot(FileInfo file)
    {
        try
        {
            var (url, deleteUrl) = await Screenshots.Upload(file, _settings.ImgBbKey);
            _uploaded.Add(file.FullName);
            Directory.CreateDirectory(Settings.Folder);
            File.AppendAllText(Path.Combine(Settings.Folder, "uploads.txt"),
                $"{DateTime.Now:s}  {url}  löschen: {deleteUrl}{Environment.NewLine}");
            return url;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException
            or UnauthorizedAccessException or JsonException or KeyNotFoundException)
        {
            _icon.ShowBalloonTip(5000, "Screenshot nicht hochgeladen", e.Message, ToolTipIcon.Warning);
            return null;
        }
    }

    private void BuildMenu()
    {
        var items = _icon.ContextMenuStrip!.Items;
        items.Clear();
        AddGame(items, "Path of Exile 2", _settings.Poe2);
        AddGame(items, "Path of Exile", _settings.Poe1);
        items.Add(new ToolStripSeparator());
        items.Add(new ToolStripMenuItem($"Expeditions-Route ({HotKey.Name(Keys.F9)})", null, (_, _) =>
        {
            _settings.ExpeditionHotKey = !_settings.ExpeditionHotKey;
            _settings.Save();
        }) { Checked = _settings.ExpeditionHotKey });
        items.Add("Crafting-Reihenfolge (PoE 2)…", null, (_, _) => OpenCrafting());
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
            var label = $"{c.Name} (Level {c.Level} {c.Class}, {Presence.DeathCount(c.Deaths)})";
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
        var link = new ToolStripMenuItem("poe.ninja-Link einfügen");
        var unlink = new ToolStripMenuItem("poe.ninja-Link entfernen");
        foreach (var c in tracker.Characters.OrderByDescending(c => c.Mine).Take(25))
        {
            link.DropDownItems.Add(new ToolStripMenuItem(c.Name, null, (_, _) => PasteLink(c))
                { Checked = c.ProfileUrl is not null });
            if (c.ProfileUrl is null) continue;
            unlink.DropDownItems.Add(new ToolStripMenuItem(c.Name, null, (_, _) =>
            {
                c.ProfileUrl = null;
                _settings.Save();
            }));
        }
        playing.Enabled = mine.Enabled = link.Enabled = tracker.Characters.Count > 0;
        unlink.Enabled = unlink.DropDownItems.Count > 0;
        menu.DropDownItems.AddRange(new ToolStripItem[] { playing, mine, link, unlink });
        foreach (var sub in new[] { menu, playing, mine, link, unlink })
            sub.DropDown.Renderer = _icon.ContextMenuStrip!.Renderer;
        items.Add(menu);
    }

    private void PasteLink(Character c)
    {
        var url = PoeNinja.ParseLink(Clipboard.GetText());
        if (url is null)
        {
            _icon.ShowBalloonTip(5000, "Kein poe.ninja-Link",
                "Kopiere zuerst die Adresse deines Charakters auf poe.ninja und wähle den Eintrag erneut.", ToolTipIcon.Warning);
            return;
        }
        c.ProfileUrl = url;
        _settings.Save();
        _icon.ShowBalloonTip(3000, "Link gespeichert", $"{c.Name}: {url}", ToolTipIcon.Info);
    }

    private void OpenCrafting()
    {
        if (_crafting is null)
        {
            _crafting = new CraftingForm();
            _crafting.FormClosed += (_, _) => _crafting = null;
            _crafting.Show();
        }
        _crafting.Activate();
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
        _clipboard.Dispose();
        CloseOverlay();
        _expedition?.Close();
        _crafting?.Close();
        foreach (var key in new[] { _expeditionKey, _placedKey, _endKey }) key.Dispose();
        _presence.Dispose();
        _icon.Visible = false;
        _icon.Dispose();
        ExitThread();
    }
}
