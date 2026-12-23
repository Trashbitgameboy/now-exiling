using DiscordRPC;

namespace NowExiling;

public sealed class Presence : IDisposable
{
    private DiscordRpcClient? _client;
    private string _appId = "";
    private (string, string)? _shown;
    private DateTime _since;

    public static (string Details, string State) Describe(bool isPoe2, string account, Character? c)
    {
        var details = isPoe2 ? "Path of Exile 2" : "Path of Exile";
        if (account.Length > 0) details += $" · {account}";
        var state = c is null ? "Charakter noch unbekannt" : $"{c.Name} · Level {c.Level} {c.Class}";
        return (Limit(details), Limit(state));
    }

    // Discord erlaubt höchstens 128 Zeichen je Feld.
    private static string Limit(string s) => s.Length <= 128 ? s : s[..128];

    public void Show(string appId, (string Details, string State) text)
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
            Timestamps = new Timestamps(_since),
            // Bilder aus assets/, im Developer Portal unter genau diesen Namen hochgeladen.
            Assets = new Assets { LargeImageKey = text.Details.StartsWith("Path of Exile 2") ? "poe2" : "poe1" },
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
