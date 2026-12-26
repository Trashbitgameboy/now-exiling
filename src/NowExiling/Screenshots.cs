using System.Text.Json;

namespace NowExiling;

/// <summary>Findet frische Screenshots des Spiels und lädt sie zu ImgBB hoch.</summary>
public static class Screenshots
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);
    public const int MaxCount = 4;

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    /// <summary>Ordner, in dem das Spiel mit F8 aufgenommene Bilder ablegt.</summary>
    public static string Folder(bool isPoe2) => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "My Games",
        isPoe2 ? "Path of Exile 2" : "Path of Exile");

    public static List<FileInfo> FindRecent(string folder, DateTime nowUtc)
    {
        if (!Directory.Exists(folder)) return [];
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        return new DirectoryInfo(folder).EnumerateFiles("*", options)
            .Where(f => f.Extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg")
            .Where(f => nowUtc - f.LastWriteTimeUtc <= MaxAge)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(MaxCount)
            .Reverse()
            .ToList();
    }

    /// <summary>Liefert die direkte Bildadresse und den Link zum Löschen.</summary>
    public static async Task<(string Url, string DeleteUrl)> Upload(FileInfo file, string apiKey)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(await File.ReadAllBytesAsync(file.FullName)), "image", "screenshot" + file.Extension },
        };
        using var response = await Http.PostAsync(
            $"https://api.imgbb.com/1/upload?key={Uri.EscapeDataString(apiKey)}", form);
        response.EnsureSuccessStatusCode();
        return ParseResponse(await response.Content.ReadAsStringAsync());
    }

    public static (string Url, string DeleteUrl) ParseResponse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var data = document.RootElement.GetProperty("data");
        return (data.GetProperty("url").GetString()!, data.GetProperty("delete_url").GetString()!);
    }
}
