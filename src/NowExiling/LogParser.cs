using System.Globalization;
using System.Text.RegularExpressions;

namespace NowExiling;

/// <summary>Ein Hinweis auf einen Charakter. Klasse und Level fehlen bei Todesmeldungen.</summary>
public record LogEvent(DateTime Time, string Name, string? Class = null, int? Level = null)
{
    public bool IsDeath => Class is null;
}

public static partial class LogParser
{
    // Am Zeilenanfang verankert, damit Chatnachrichten keine Meldungen vortäuschen können.
    private const string Prefix = @"^(?<time>\d{4}/\d\d/\d\d \d\d:\d\d:\d\d) \d+ \w+ \[INFO Client \d+\] : ";

    [GeneratedRegex(Prefix + @"(?<name>[^\s:#@%&]+) \((?<class>[^()]+)\) is now level (?<level>\d+)\s*$")]
    private static partial Regex LevelUp();

    [GeneratedRegex(Prefix + @"(?<name>[^\s:#@%&]+) has been slain\.\s*$")]
    private static partial Regex Slain();

    public static LogEvent? Parse(string line)
    {
        var m = LevelUp().Match(line);
        if (m.Success)
            return new(Time(m), m.Groups["name"].Value, m.Groups["class"].Value, int.Parse(m.Groups["level"].Value));

        m = Slain().Match(line);
        return m.Success ? new(Time(m), m.Groups["name"].Value) : null;
    }

    private static DateTime Time(Match m) =>
        DateTime.ParseExact(m.Groups["time"].Value, "yyyy/MM/dd HH:mm:ss", CultureInfo.InvariantCulture);
}
