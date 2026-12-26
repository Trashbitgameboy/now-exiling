using Microsoft.Win32;

namespace NowExiling;

/// <summary>Start mit Windows über den Run-Schlüssel des angemeldeten Benutzers.</summary>
public static class Autostart
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "now-exiling";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
            return key?.GetValue(ValueName) is not null;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
            if (value) key.SetValue(ValueName, Command);
            else key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>Trägt den neuen Ort ein, falls die Programmdatei verschoben wurde.</summary>
    public static void Refresh()
    {
        if (Enabled) Enabled = true;
    }
}
