using System.Text.Json;

namespace NowExiling;

/// <summary>Ein gewählter Stat. Tier ist der Text der Mindeststufe.</summary>
public record SavedStat(string Name, bool IsPrefix, bool Perfect, string Tier);

/// <summary>Gespeicherter Plan mit dem zuletzt kopierten Text des Items, damit es an derselben Stelle weitergeht.</summary>
public record SavedPlan(string Name, string ItemText, List<SavedStat> Stats);

/// <summary>Gespeicherte Pläne und die Liga für die Preise, in einer eigenen Datei neben den Einstellungen.</summary>
public class CraftingStore
{
    public List<SavedPlan> Plans { get; set; } = [];
    public string? League { get; set; }

    private string _path = "";

    public static CraftingStore Load(string path)
    {
        CraftingStore? store = null;
        try
        {
            if (File.Exists(path)) store = JsonSerializer.Deserialize<CraftingStore>(File.ReadAllText(path));
        }
        catch (JsonException)
        {
            // Unlesbare Datei aufheben statt beim nächsten Speichern überschreiben.
            File.Move(path, path + ".defekt", true);
        }
        store ??= new();
        store._path = path;
        return store;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Ersetzt einen Plan gleichen Namens.</summary>
    public void Put(SavedPlan plan)
    {
        Remove(plan.Name);
        Plans.Add(plan);
        Plans.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        Save();
    }

    public void Remove(string name)
    {
        if (Plans.RemoveAll(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase)) > 0) Save();
    }
}
