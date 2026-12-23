using System.ComponentModel;
using System.Diagnostics;

namespace NowExiling;

public record RunningGame(bool IsPoe2, string LogPath);

public static class GameDetector
{
    public static RunningGame? Find()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (!process.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    // Beide Spiele nutzen dieselben Programmnamen; nur der Ordner unterscheidet sie.
                    var dir = Path.GetDirectoryName(process.MainModule!.FileName)!;
                    var isPoe2 = Path.GetFileName(dir).Contains("Path of Exile 2", StringComparison.OrdinalIgnoreCase);
                    return new(isPoe2, Path.Combine(dir, "logs", "Client.txt"));
                }
                catch (Exception e) when (e is Win32Exception or InvalidOperationException)
                {
                    // Kein Zugriff oder Prozess gerade beendet.
                }
            }
        }
        return null;
    }
}
