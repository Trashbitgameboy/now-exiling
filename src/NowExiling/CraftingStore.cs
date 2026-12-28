using System.Text.Json;
using System.Text.Json.Serialization;

namespace NowExiling;

/// <summary>Ein gewählter Stat. Tier ist der Text der Mindeststufe.</summary>
public record SavedStat(string Name, bool IsPrefix, bool Perfect, string Tier);

/// <summary>Gespeicherter Plan mit dem zuletzt kopierten Text des Items, damit es an derselben Stelle weitergeht.</summary>
/// <param name="IsSuggestion">Das Item ist nur die häufigste Basis der Builds und nicht aus dem Spiel.</param>
public record SavedPlan(string Name, string ItemText, List<SavedStat> Stats, bool IsSuggestion = false);

/// <summary>Ein Ordner mit den Builds, die zusammen gezählt werden, und den Plänen dazu.</summary>
public class BuildFolder
{
    public string Name { get; set; } = "Mein Build";
    /// <summary>Path-of-Building-Codes.</summary>
    public List<string> Builds { get; set; } = [];
    public List<SavedPlan> Plans { get; set; } = [];
    /// <summary>Womit es nach dem Wechsel in diesen Ordner weitergeht.</summary>
    public SavedPlan? Last { get; set; }

    /// <summary>Ersetzt einen Plan gleichen Namens.</summary>
    public void Put(SavedPlan plan)
    {
        Remove(plan.Name);
        Plans.Add(plan);
        Plans.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
    }

    public void Remove(string name) => Plans.RemoveAll(p => p.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase));
}

/// <summary>Ordner mit Builds und Plänen und Liga und Währung für die Preise, in einer eigenen Datei neben den Einstellungen.</summary>
public class CraftingStore
{
    /// <summary>Nie leer.</summary>
    public List<BuildFolder> Folders { get; set; } = [];
    public string? ActiveFolder { get; set; }
    public string? League { get; set; }
    public PriceUnit PriceUnit { get; set; }

    /// <summary>Pläne aus der Zeit vor den Ordnern, wandern beim Laden in den ersten.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<SavedPlan>? Plans { get; set; }

    private string _path = "";

    [JsonIgnore]
    public BuildFolder Active => Folders.Find(f => f.Name == ActiveFolder) ?? Folders[0];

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
        if (store.Folders.Count == 0) store.Folders.Add(new());
        store.Folders[0].Plans.AddRange(store.Plans ?? []);
        store.Plans = null;
        return store;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Legt einen Ordner an und wechselt hinein. Falsch, wenn es den Namen schon gibt.</summary>
    public bool Add(string name)
    {
        if (Folders.Exists(f => f.Name.Equals(name, StringComparison.CurrentCultureIgnoreCase))) return false;
        Folders.Add(new() { Name = name });
        ActiveFolder = name;
        return true;
    }

    /// <summary>Löscht den aktiven Ordner. Danach gibt es immer noch mindestens einen.</summary>
    public void RemoveActive()
    {
        Folders.Remove(Active);
        if (Folders.Count == 0) Folders.Add(new());
        ActiveFolder = Folders[0].Name;
    }
}
