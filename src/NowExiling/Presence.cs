using DiscordRPC;

namespace NowExiling;

/// <summary>Was im Discord-Status steht. <paramref name="Hover"/> erscheint beim Überfahren des Bildes.</summary>
public record PresenceText(string Details, string State, string Image, string Hover, string? Link = null);

public sealed class Presence : IDisposable
{
    private DiscordRpcClient? _client;
    private string _appId = "";
    private PresenceText? _shown;
    private DateTime _since;

    public static PresenceText Describe(bool isPoe2, string account, Character? c,
        string? area = null, bool showDeaths = false)
    {
        var game = isPoe2 ? "Path of Exile 2" : "Path of Exile";
        // Bilder aus assets/, im Developer Portal unter genau diesen Namen hochgeladen.
        var image = isPoe2 ? "poe2" : "poe1";
        var hover = account.Length > 0 ? $"{game} · {account}" : game;
        var details = c is null ? game : $"{c.Name} · Level {c.Level}";
        if (showDeaths && c?.Deaths > 0) details += $" · {DeathCount(c.Deaths)}";
        var state = c?.Class ?? "Charakter noch unbekannt";
        if (area is not null) state += $" · {area}";
        if (c?.ProfileUrl is not null) state += " · poe.ninja ↗";
        return new(Limit(details), Limit(state), image, Limit(hover), c?.ProfileUrl);
    }

    public static string DeathCount(int deaths) => deaths == 1 ? "1 Tod" : $"{deaths} Tode";

    // Discord erlaubt höchstens 128 Zeichen je Feld.
    private static string Limit(string s) => s.Length <= 128 ? s : s[..128];

    public void Show(string appId, PresenceText text)
    {
        if (appId.Length == 0) return;
        if (_client is null || _appId != appId)
        {
            Dispose();
            _client = new DiscordRpcClient(_appId = appId);
            _client.Initialize();
        }
        if (_shown == text) return;
        if (_shown is null) _since = DateTime.UtcNow;
        _shown = text;
        _client.SetPresence(new RichPresence
        {
            Details = text.Details,
            State = text.State,
            // Die Kurzzeile unter dem Namen zeigt den Charakter statt des Anwendungsnamens.
            StatusDisplay = StatusDisplayType.Details,
            // Macht beide Zeilen und das Bild anklickbar.
            DetailsUrl = text.Link,
            StateUrl = text.Link,
            Timestamps = new Timestamps(_since),
            Assets = new Assets { LargeImageKey = text.Image, LargeImageText = text.Hover, LargeImageUrl = text.Link },
            // Buttons sehen nur andere, nicht man selbst.
            Buttons = text.Link is null ? null : [new DiscordRPC.Button { Label = "Auf poe.ninja ansehen", Url = text.Link }],
        });
    }

    public void Clear()
    {
        if (_shown is null) return;
        _shown = null;
        _client?.ClearPresence();
    }

    public void Dispose()
    {
        Clear();
        _client?.Dispose();
        _client = null;
    }
}
