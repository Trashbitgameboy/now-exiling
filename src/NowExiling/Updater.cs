using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace NowExiling;

public record Release(Version Version, string Url, string Sha256);

/// <summary>Holt neue Versionen aus den GitHub-Releases und tauscht die eigene Programmdatei aus.</summary>
public static class Updater
{
    public const string RestartArgument = "--updated";
    private const string AssetName = "NowExiling.exe";
    private const string LatestUrl = "https://api.github.com/repos/Trashbitgameboy/now-exiling/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    public static Version Current { get; } = typeof(Updater).Assembly.GetName().Version ?? new();

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("now-exiling"); // verlangt die GitHub-API
        return http;
    }

    /// <summary>Liefert die installierte neue Version oder null, wenn es keine gibt.</summary>
    public static async Task<Version?> InstallLatest(string exe)
    {
        using var response = await Http.GetAsync(LatestUrl);
        // Noch kein Release, oder das Repository ist nicht öffentlich.
        if (response.StatusCode == HttpStatusCode.NotFound) return null;
        response.EnsureSuccessStatusCode();
        if (Parse(await response.Content.ReadAsStringAsync(), Current) is not { } release) return null;

        var download = exe + ".new";
        try
        {
            await using (var source = await Http.GetStreamAsync(release.Url))
            await using (var target = File.Create(download))
                await source.CopyToAsync(target);
            await Task.Run(() => Replace(exe, download, release.Sha256));
        }
        finally { File.Delete(download); }
        return release.Version;
    }

    /// <summary>Das Release, sofern es neuer ist und eine Prüfsumme hat.</summary>
    public static Release? Parse(string json, Version current)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!Version.TryParse(root.GetProperty("tag_name").GetString()?.TrimStart('v'), out var version)
            || version.Build < 0 || version <= new Version(current.ToString(3))) return null;
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString() != AssetName) continue;
            var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() : null;
            if (digest?.StartsWith("sha256:", StringComparison.Ordinal) != true) return null;
            return new(version, asset.GetProperty("browser_download_url").GetString()!, digest["sha256:".Length..]);
        }
        return null;
    }

    /// <summary>Eine laufende Programmdatei lässt sich nicht überschreiben, aber umbenennen.</summary>
    public static void Replace(string exe, string download, string sha256)
    {
        using (var stream = File.OpenRead(download))
            if (!Convert.ToHexString(SHA256.HashData(stream)).Equals(sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Die Prüfsumme des Updates stimmt nicht.");

        var old = exe + ".old";
        File.Move(exe, old, overwrite: true);
        try { File.Move(download, exe); }
        catch
        {
            File.Move(old, exe);
            throw;
        }
    }

    public static void DeleteOldVersion(string exe)
    {
        try { File.Delete(exe + ".old"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // beim nächsten Start
    }
}
