namespace NowExiling;

public class SettingsForm : Form
{
    private readonly TextBox _account = new() { Width = 260 };
    private readonly TextBox _appId = new() { Width = 260 };

    public SettingsForm(Settings settings)
    {
        Text = "now-exiling – Einstellungen";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        _account.Text = settings.AccountName;
        _appId.Text = settings.DiscordAppId;
        var ok = new Button { Text = "Speichern", DialogResult = DialogResult.OK, AutoSize = true };
        AcceptButton = ok;

        var layout = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(12), WrapContents = false,
        };
        layout.Controls.AddRange([
            new Label { Text = "PoE-Accountname (z. B. Name#1234)", AutoSize = true }, _account,
            new Label { Text = "Discord Application ID", AutoSize = true }, _appId,
            ok,
        ]);
        Controls.Add(layout);

        FormClosed += (_, _) =>
        {
            if (DialogResult != DialogResult.OK) return;
            settings.AccountName = _account.Text.Trim();
            settings.DiscordAppId = _appId.Text.Trim();
            settings.Save();
        };
    }
}
