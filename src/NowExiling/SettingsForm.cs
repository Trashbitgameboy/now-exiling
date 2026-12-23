using System.Runtime.InteropServices;

namespace NowExiling;

public class SettingsForm : Form
{
    private readonly TextBox _account = Input();
    private readonly CheckBox _exitWithDiscord = new()
    {
        Text = "Beenden, wenn Discord geschlossen wird", AutoSize = true, Margin = new Padding(0, 14, 0, 0),
    };

    public SettingsForm(Settings settings)
    {
        Text = "now-exiling";
        Icon = Theme.AppIcon(new Size(32, 32));
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Theme.Background;
        ForeColor = Theme.Text;
        Font = Theme.Serif(10);
        DoubleBuffered = true;

        _account.Text = settings.AccountName;
        _exitWithDiscord.Checked = settings.ExitWithDiscord;

        var ok = new Button
        {
            Text = "Speichern", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat,
            BackColor = Theme.Panel, ForeColor = Theme.Light, Font = Theme.Serif(11, FontStyle.Bold),
            Size = new Size(160, 36), Anchor = AnchorStyles.None, Margin = new Padding(0, 16, 0, 0), Cursor = Cursors.Hand,
        };
        ok.FlatAppearance.BorderColor = Theme.Gold;
        ok.FlatAppearance.MouseOverBackColor = Theme.Hover;
        AcceptButton = ok;
        Shown += (_, _) => _account.Select(_account.TextLength, 0);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, Padding = new Padding(32, 24, 32, 28), BackColor = Color.Transparent,
        };
        layout.Controls.Add(new Label
        {
            Text = "Now Exiling", AutoSize = true, Anchor = AnchorStyles.None,
            ForeColor = Theme.Light, Font = Theme.Serif(20, FontStyle.Bold),
        });
        layout.Controls.Add(Caption("PoE-Accountname (z. B. Name#1234)"));
        layout.Controls.Add(_account);
        layout.Controls.Add(_exitWithDiscord);
        layout.Controls.Add(ok);
        layout.Paint += (_, e) => Theme.DrawFrame(e.Graphics, layout.ClientRectangle);
        Controls.Add(layout);

        FormClosed += (_, _) =>
        {
            if (DialogResult != DialogResult.OK) return;
            settings.AccountName = _account.Text.Trim();
            settings.ExitWithDiscord = _exitWithDiscord.Checked;
            settings.Save();
        };
    }

    private static TextBox Input() => new()
    {
        Width = 300, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Panel, ForeColor = Theme.Light,
    };

    private static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 14, 0, 4) };

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var dark = 1; // dunkle Titelleiste; ältere Windows-Versionen ignorieren das
        DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
    }
}
