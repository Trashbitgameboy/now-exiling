using System.Text.Json;

namespace NowExiling;

public class Settings
{
    // Öffentliche ID der Discord-Anwendung, kein Geheimnis.
    public const string DiscordAppId = "1585255498872135722";

    public string AccountName { get; set; } = "";
    public bool ExitWithDiscord { get; set; } = true;
    public bool ShowArea { get; set; } = true;
    public bool ShowDeaths { get; set; } = true;
    public bool AutoUpdate { get; set; } = true;
    public bool BugReports { get; set; } = true;
    /// <summary>Eigener Schlüssel von api.imgbb.com. Ohne ihn werden keine Screenshots hochgeladen.</summary>
    public string ImgBbKey { get; set; } = "";
    public CharacterTracker Poe1 { get; set; } = new();
    public CharacterTracker Poe2 { get; set; } = new();
    public bool ExpeditionHotKey { get; set; } = true;
    public ExpeditionSettings Expedition1 { get; set; } = new();
    public ExpeditionSettings Expedition2 { get; set; } = new();

    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "now-exiling");

    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    public static Settings Load()
    {
        try
        {
            return File.Exists(FilePath)
                ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new()
                : new();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return new();
        }
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
