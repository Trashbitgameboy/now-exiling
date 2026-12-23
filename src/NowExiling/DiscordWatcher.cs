using System.Diagnostics;

namespace NowExiling;

/// <summary>Erkennt, wann Discord geschlossen wurde.</summary>
public class DiscordWatcher
{
    // Überbrückt Neustarts, etwa bei einem Discord-Update.
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    private DateTime? _lastSeen;

    /// <summary>Wahr, wenn Discord schon lief und seit <see cref="Grace"/> nicht mehr läuft.</summary>
    public bool IsClosed(bool running, DateTime now)
    {
        if (running) _lastSeen = now;
        return now - _lastSeen >= Grace;
    }

    public static bool IsRunning()
    {
        // Exakte Namen, damit z. B. Stream-Deck-Plugins nicht als Discord zählen.
        var found = false;
        foreach (var name in new[] { "Discord", "DiscordPTB", "DiscordCanary" })
            foreach (var process in Process.GetProcessesByName(name))
                using (process) found = true;
        return found;
    }
}
