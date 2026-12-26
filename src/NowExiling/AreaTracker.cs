using System.Text.RegularExpressions;

namespace NowExiling;

/// <summary>Merkt sich aus den Logzeilen, in welchem Gebiet man gerade ist.</summary>
public partial class AreaTracker
{
    // Wie im LogParser am Zeilenanfang verankert, damit Chatnachrichten nichts vortäuschen können.
    private const string Time = @"^\d{4}/\d\d/\d\d \d\d:\d\d:\d\d ";
    private const string Prefix = Time + @"\d+ \w+ \[\w+ Client \d+\] ";

    [GeneratedRegex(Prefix + @"Generating level (?<level>\d+) area ""(?<id>[^""]+)""")]
    private static partial Regex Generating();

    // Die erste Form schreiben neuere Spielversionen, die zweite kennt nur PoE 1.
    [GeneratedRegex(Prefix + @"(?:\[SCENE\] Set Source \[(?<name>.+)\]|: You have entered (?<name>.+)\.)\s*$")]
    private static partial Regex Entered();

    [GeneratedRegex(Time + @"\*+ LOG FILE OPENING")]
    private static partial Regex GameStarted();

    // Platzhalter während des Ladens: (null), (unknown), Act 3
    [GeneratedRegex(@"^(\(.*\)|Act \d+)$")]
    private static partial Regex Placeholder();

    // PoE 1: 1_3_town, PoE 2: G3_town
    [GeneratedRegex(@"^(?:G|\d+_)(?<act>\d+)_")]
    private static partial Regex Act();

    private string? _id, _name;
    private int _level;

    public void Apply(string line)
    {
        if (GameStarted().IsMatch(line)) { _id = _name = null; return; }

        var m = Generating().Match(line);
        if (m.Success)
        {
            _id = m.Groups["id"].Value;
            _level = int.Parse(m.Groups["level"].Value);
            _name = null; // Der Name folgt in einer eigenen Zeile.
            return;
        }

        m = Entered().Match(line);
        if (!m.Success || Placeholder().IsMatch(m.Groups["name"].Value)) return;
        var name = m.Groups["name"].Value;
        // Neuer Name ohne neue Kennung: Kennung und Level gehören zum vorigen Gebiet.
        if (_name is not null && _name != name) _id = null;
        _name = name;
    }

    /// <summary>Zum Beispiel "Akt 3: Jungle Ruins" oder "Map: Strand (Level 79)".</summary>
    public string? Describe()
    {
        if (_id is null) return _name;
        if (_id.StartsWith("Map", StringComparison.Ordinal))
            return _name is null ? $"Map (Level {_level})" : $"Map: {_name} (Level {_level})";
        var act = Act().Match(_id);
        if (!act.Success) return _name;
        var label = $"Akt {act.Groups["act"].Value}";
        return _name is null ? label : $"{label}: {_name}";
    }
}
