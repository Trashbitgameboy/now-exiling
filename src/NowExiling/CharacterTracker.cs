namespace NowExiling;

public class Character
{
    public string Name { get; set; } = "";
    public string Class { get; set; } = "";
    public int Level { get; set; }
    public int Deaths { get; set; }
    /// <summary>Das Log wird bei jedem Start neu gelesen; ältere Tode sind schon gezählt.</summary>
    public DateTime LastDeath { get; set; }
    public bool Mine { get; set; }
    public string? ProfileUrl { get; set; }
}

/// <summary>Zustand je Spiel. Wird in den Einstellungen gespeichert.</summary>
public class CharacterTracker
{
    /// <summary>Zuletzt gesehene Charaktere zuerst.</summary>
    public List<Character> Characters { get; set; } = [];
    public string? Current { get; set; }
    public string? LogPath { get; set; }

    public Character? CurrentCharacter => Characters.Find(c => c.Name == Current);

    public void Apply(LogEvent e)
    {
        var known = Characters.Find(c => c.Name == e.Name);
        if (known is null)
        {
            // Eine Todesmeldung ohne Klasse reicht nicht, um einen neuen Charakter anzulegen.
            if (e.IsDeath) return;
            known = new Character { Name = e.Name };
        }
        known.Class = e.Class ?? known.Class;
        known.Level = e.Level ?? known.Level;
        if (e.IsDeath && e.Time > known.LastDeath)
        {
            known.Deaths++;
            known.LastDeath = e.Time;
        }
        Characters.Remove(known);
        Characters.Insert(0, known);

        // Sind eigene Charaktere markiert, werden Gruppenmitglieder ignoriert.
        if (known.Mine || !Characters.Exists(c => c.Mine)) Current = known.Name;
    }

    /// <summary>Auswahl von Hand: "Diesen spiele ich gerade".</summary>
    public void Select(string name)
    {
        if (Characters.Find(c => c.Name == name) is not { } c) return;
        c.Mine = true;
        Current = name;
    }
}
