using System.Text.Json;
using System.Text.RegularExpressions;

namespace NowExiling;

public record ModTier(int Level, string Text);

/// <summary>Ein Stat mit allen Stufen, die beste zuerst. Perfect: gibt es nur durch die genannte Perfekte Essenz.</summary>
public record ModFamily(string Group, List<ModTier> Tiers, string[]? Blocks = null, string[]? BlockedBy = null,
    string? Essence = null, int EssenceTier = 0, string[]? Catalysts = null, bool Perfect = false)
{
    /// <summary>Text der besten Stufe mit # statt Zahlen.</summary>
    public string Name { get; } = Regex.Replace(Tiers[0].Text, @"\([\d.]+-[\d.]+\)|\d+(\.\d+)?", "#");

    public bool ConflictsWith(ModFamily other) =>
        Group == other.Group || Limits(this, other) || Limits(other, this);

    private static bool Limits(ModFamily a, ModFamily b) => a.Blocks?.Intersect(b.BlockedBy ?? []).Any() == true;
}

public record ModPool(string Class, List<ModFamily> Prefixes, List<ModFamily> Suffixes)
{
    public bool IsJewel => Class == "Jewels";

    /// <summary>Höchstzahl an Präfixen und ebenso an Suffixen auf einem seltenen Item.</summary>
    public int MaxPerSide => IsJewel ? 2 : 3;
}

/// <summary>Kopiertes Basis-Item mit den Stats, die sein Item-Level erlaubt.</summary>
public record CraftItem(string Base, int Level, ModPool Pool);

/// <summary>Mögliche Stats je Basis in Path of Exile 2, erzeugt von tools/update-poe2-mods.py.</summary>
public class CraftingData
{
    public required List<ModPool> Pools { get; init; }
    public required Dictionary<string, int> Bases { get; init; }

    public static CraftingData Load()
    {
        using var stream = typeof(CraftingData).Assembly.GetManifestResourceStream("poe2-mods.json")!;
        return JsonSerializer.Deserialize<CraftingData>(stream)!;
    }

    /// <summary>Liest den im Spiel mit Strg+C kopierten Text. Bei Fehlern ist Item null und Error sagt, warum.</summary>
    public (CraftItem? Item, string Error) Parse(string text)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        string? Value(string key) => lines.Find(l => l.StartsWith(key))?[key.Length..].Trim();

        if (lines.Exists(l => l.StartsWith("Gegenstandsklasse:")))
            return (null, "Das geht bisher nur mit englischer Spielsprache.");
        var rarity = lines.FindIndex(l => l.StartsWith("Rarity:"));
        if (rarity < 0 || rarity + 1 >= lines.Count || !int.TryParse(Value("Item Level:"), out var level))
            return (null, "Kein Item in der Zwischenablage. Im Spiel auf das Item zeigen und Strg+C drücken.");
        if (lines[rarity] != "Rarity: Normal")
            return (null, "Bisher gehen nur weiße Basis-Items (Rarity: Normal).");
        if (lines.Contains("Corrupted"))
            return (null, "Das Item ist korrumpiert und lässt sich nicht mehr verändern.");

        var name = lines[rarity + 1];
        // Items mit Qualität heißen „Superior …“.
        if (!Bases.TryGetValue(name, out var index) && name.StartsWith("Superior "))
        {
            name = name["Superior ".Length..];
            if (!Bases.TryGetValue(name, out index)) index = -1;
        }
        else if (!Bases.ContainsKey(name)) index = -1;
        if (index < 0)
            return (null, $"„{name}“ ist nicht dabei. Es gehen Waffen, Rüstungen, Schmuck und Juwelen aus Path of Exile 2.");

        var pool = Pools[index];
        return (new(name, level, pool with { Prefixes = Reachable(pool.Prefixes, level), Suffixes = Reachable(pool.Suffixes, level) }), "");
    }

    /// <summary>Nur Stufen, die das Item-Level erlaubt.</summary>
    private static List<ModFamily> Reachable(List<ModFamily> families, int level) =>
    [
        .. from f in families
           let hidden = f.Tiers.Count(t => t.Level > level)
           where hidden < f.Tiers.Count
           // Liegt die Stufe der Essenz über dem Item-Level, wird sie nicht vorgeschlagen.
           let essence = f.EssenceTier >= hidden ? f.Essence : null
           select new ModFamily(f.Group, f.Tiers[hidden..], f.Blocks, f.BlockedBy,
               essence, essence is null ? 0 : f.EssenceTier - hidden, f.Catalysts, f.Perfect)
    ];
}
