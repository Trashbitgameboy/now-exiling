using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NowExiling;

public record RunningGame(bool IsPoe2, string LogPath);

public static class GameDetector
{
    public static RunningGame? Find()
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
                if (Identify(process) is { } game) return game;
        }
        return null;
    }

    /// <summary>Das Spiel, dessen Fenster gerade im Vordergrund ist.</summary>
    public static RunningGame? FindForeground()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out var id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            return Identify(process);
        }
        catch (ArgumentException) { return null; } // Prozess gerade beendet
    }

    private static RunningGame? Identify(Process process)
    {
        try
        {
            if (!process.ProcessName.StartsWith("PathOfExile", StringComparison.OrdinalIgnoreCase)) return null;
            // Beide Spiele nutzen dieselben Programmnamen; nur der Ordner unterscheidet sie.
            var dir = Path.GetDirectoryName(process.MainModule!.FileName)!;
            var isPoe2 = Path.GetFileName(dir).Contains("Path of Exile 2", StringComparison.OrdinalIgnoreCase);
            return new(isPoe2, Path.Combine(dir, "logs", "Client.txt"));
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return null; // Kein Zugriff oder Prozess gerade beendet.
        }
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
}
