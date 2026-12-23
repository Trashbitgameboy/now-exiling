using System.Text;

namespace NowExiling;

/// <summary>Liest neu angehängte, vollständige Zeilen, während das Spiel die Datei offen hält.</summary>
public class LogTail(string path)
{
    private long _position;

    public string Path { get; } = path;

    public IEnumerable<string> ReadNewLines()
    {
        using var stream = new FileStream(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length < _position) _position = 0; // Datei wurde geleert

        var end = stream.Length;
        stream.Position = _position;
        var buffer = new byte[64 * 1024];
        var line = new MemoryStream();
        long read = _position;

        while (read < end)
        {
            int n = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, end - read));
            if (n == 0) break;
            for (int i = 0; i < n; i++)
            {
                if (buffer[i] != '\n') { line.WriteByte(buffer[i]); continue; }
                _position = read + i + 1; // halbe Zeilen werden beim nächsten Mal erneut gelesen
                yield return Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
                line.SetLength(0);
            }
            read += n;
        }
    }
}
