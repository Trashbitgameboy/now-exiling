namespace NowExiling;

/// <summary>
/// Bilder der Unikate und des Vaal Orb. Sie gehören Grinding Gear Games und liegen deshalb nicht im Programm, sondern werden bei Bedarf von
/// RePoE geladen, woher auch die Stats stammen, und auf dem Rechner behalten.
/// </summary>
internal static class UniqueArt
{
    private const string Url = "https://repoe-fork.github.io/poe2/";
    private static readonly string Folder = Path.Combine(Settings.Folder, "uniques");
    private static readonly HttpClient Http = CreateClient();
    private static readonly Dictionary<string, Task<Bitmap?>> Loaded = [];

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = 5_000_000 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("now-exiling");
        return client;
    }

    /// <summary>Null, wenn das Bild nicht erreichbar ist. Bis zum nächsten Programmstart wird es dann nicht erneut versucht.</summary>
    public static Task<Bitmap?> Load(string art) => Loaded.TryGetValue(art, out var task) ? task : Loaded[art] = Fetch(art);

    private static async Task<Bitmap?> Fetch(string art)
    {
        var file = Path.Combine(Folder, art.Replace('/', '_') + ".png");
        try
        {
            if (File.Exists(file) && Decode(await File.ReadAllBytesAsync(file)) is { } known) return known;
            var bytes = await Http.GetByteArrayAsync($"{Url}{art}.png");
            if (Decode(bytes) is not { } image) return null;
            Directory.CreateDirectory(Folder);
            await File.WriteAllBytesAsync(file, bytes);
            return image;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static Bitmap? Decode(byte[] bytes)
    {
        try
        {
            // Die Kopie löst das Bild vom Datenstrom.
            using var image = Image.FromStream(new MemoryStream(bytes));
            return new Bitmap(image);
        }
        catch (ArgumentException) { return null; } // Kein lesbares Bild
    }
}
