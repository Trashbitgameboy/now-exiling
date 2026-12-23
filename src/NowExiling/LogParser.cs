using System.Text.RegularExpressions;

namespace NowExiling;

/// <summary>Ein Hinweis auf einen Charakter. Klasse und Level fehlen bei Todesmeldungen.</summary>
public record LogEvent(string Name, string? Class, int? Level);

public static partial class LogParser
{
    // Am Zeilenanfang verankert, damit Chatnachrichten keine Meldungen vortäuschen können.
    private const string Prefix = @"^\d{4}/\d\d/\d\d \d\d:\d\d:\d\d \d+ \w+ \[INFO Client \d+\] : ";

    [GeneratedRegex(Prefix + @"(?<name>[^\s:#@%&]+) \((?<class>[^()]+)\) is now level (?<level>\d+)\s*$")]
    private static partial Regex LevelUp();

    [GeneratedRegex(Prefix + @"(?<name>[^\s:#@%&]+) has been slain\.\s*$")]
    private static partial Regex Slain();

    public static LogEvent? Parse(string line)
    {
        var m = LevelUp().Match(line);
        if (m.Success)
            return new(m.Groups["name"].Value, m.Groups["class"].Value, int.Parse(m.Groups["level"].Value));

        m = Slain().Match(line);
        return m.Success ? new(m.Groups["name"].Value, null, null) : null;
    }
}
