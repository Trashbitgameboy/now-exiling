namespace NowExiling;

public class SettingsForm : CaptionlessForm
{
    private const int ContentWidth = 320;

    private readonly InputField _account = new() { Size = new Size(ContentWidth, 36), Margin = Padding.Empty };
    private readonly ToggleSwitch _showArea = Toggle("Gebiet anzeigen", 20);
    private readonly ToggleSwitch _showDeaths = Toggle("Tode anzeigen");
    private readonly ToggleSwitch _autostart = Toggle("Mit Windows starten");
    private readonly ToggleSwitch _exitWithDiscord = Toggle("Mit Discord beenden");
    private readonly ToggleSwitch _autoUpdate = Toggle("Automatisch aktualisieren");
    private readonly ToggleSwitch _bugReports = Toggle("Bei /bug das Forum öffnen");
    private readonly InputField _imgBbKey = new() { Size = new Size(ContentWidth, 36), Margin = Padding.Empty };

    private readonly PickField _design = new(false) { Size = new Size(ContentWidth, 36), Margin = Padding.Empty };

    private static ToggleSwitch Toggle(string text, int top = 12) => new()
    {
        Text = text, Size = new Size(ContentWidth, 28), Margin = new Padding(0, top, 0, 0),
    };

    public SettingsForm(Settings settings)
    {
        Text = "now-exiling";
        Icon = Theme.AppIcon(new Size(32, 32));
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Ui(10);

        _account.Box.Text = settings.AccountName;
        _account.Box.PlaceholderText = "Name#1234";
        Theme.WindowFrame(this);
        _design.SetItems(Enum.GetNames<Design>(), Enum.IsDefined(settings.Design) ? (int)settings.Design : 0);
        _showArea.Checked = settings.ShowArea;
        _showDeaths.Checked = settings.ShowDeaths;
        _autostart.Checked = Autostart.Enabled;
        _exitWithDiscord.Checked = settings.ExitWithDiscord;
        _autoUpdate.Checked = settings.AutoUpdate;
        _bugReports.Checked = settings.BugReports;
        _imgBbKey.Box.Text = settings.ImgBbKey;
        _imgBbKey.Box.PlaceholderText = "leer = keine Screenshots";

        var ok = new AccentButton
        {
            Text = "Speichern", DialogResult = DialogResult.OK, Font = Theme.Ui(10, FontStyle.Bold),
            Size = new Size(120, 36), Anchor = AnchorStyles.Right, Margin = new Padding(0, 28, 0, 0),
        };
        AcceptButton = ok;
        Shown += (_, _) =>
        {
            _account.Box.Focus();
            _account.Box.Select(_account.Box.TextLength, 0);
        };

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, Padding = new Padding(28, 22, 28, 28), BackColor = Theme.Background,
        };
        var title = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, Margin = Padding.Empty };
        title.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        title.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        title.Controls.Add(new Label
        {
            Text = "Now Exiling", AutoSize = true, Margin = Padding.Empty,
            ForeColor = Theme.Bright, Font = Theme.Ui(18, FontStyle.Bold),
        });
        var corruption = new CorruptionButton { Anchor = AnchorStyles.Right, Margin = Padding.Empty };
        title.Controls.Add(corruption);
        title.SetRowSpan(corruption, 2);
        title.Controls.Add(new Label
        {
            Text = "Discord-Status für Path of Exile", AutoSize = true, Margin = new Padding(2, 0, 0, 0),
            ForeColor = Theme.Muted,
        });
        layout.Controls.Add(title);
        layout.Controls.Add(new Label { Text = "Accountname", AutoSize = true, Margin = new Padding(0, 24, 0, 6) });
        layout.Controls.Add(_account);
        layout.Controls.Add(_showArea);
        layout.Controls.Add(_showDeaths);
        layout.Controls.Add(_autostart);
        layout.Controls.Add(_exitWithDiscord);
        layout.Controls.Add(_autoUpdate);
        layout.Controls.Add(_bugReports);
        layout.Controls.Add(new Label
        {
            Text = "ImgBB-Schlüssel für Screenshots", AutoSize = true, Margin = new Padding(0, 16, 0, 6),
        });
        layout.Controls.Add(_imgBbKey);
        layout.Controls.Add(new Label { Text = "Design", AutoSize = true, Margin = new Padding(0, 16, 0, 6) });
        layout.Controls.Add(_design);
        layout.Controls.Add(ok);
        var window = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, BackColor = Theme.Background };
        window.Controls.Add(new TitleBar(this) { Width = ContentWidth });
        layout.Margin = Padding.Empty;
        window.Controls.Add(layout);
        Controls.Add(window);
        Corruption.Attach(this);

        FormClosed += (_, _) =>
        {
            if (DialogResult != DialogResult.OK) return;
            settings.Design = (Design)_design.SelectedIndex;
            settings.AccountName = _account.Box.Text.Trim();
            settings.ShowArea = _showArea.Checked;
            settings.ShowDeaths = _showDeaths.Checked;
            if (_autostart.Checked != Autostart.Enabled) Autostart.Enabled = _autostart.Checked;
            settings.ExitWithDiscord = _exitWithDiscord.Checked;
            settings.AutoUpdate = _autoUpdate.Checked;
            settings.BugReports = _bugReports.Checked;
            settings.ImgBbKey = _imgBbKey.Box.Text.Trim();
            settings.Save();
        };
    }
}
