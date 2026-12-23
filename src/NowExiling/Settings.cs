using System.Text.Json;

namespace NowExiling;

public class Settings
{
    // Öffentliche ID der Discord-Anwendung, kein Geheimnis.
    public const string DiscordAppId = "1585255498872135722";

    public string AccountName { get; set; } = "";
    public bool ExitWithDiscord { get; set; } = true;
    public CharacterTracker Poe1 { get; set; } = new();
    public CharacterTracker Poe2 { get; set; } = new();

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "now-exiling", "settings.json");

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
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
