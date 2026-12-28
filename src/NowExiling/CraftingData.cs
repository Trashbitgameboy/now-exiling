using System.Text.Json;
using System.Text.RegularExpressions;

namespace NowExiling;

/// <summary>Trade: kleinster Wert je Eintrag in ModFamily.Trade.</summary>
public record ModTier(int Level, string Text, double[]? Trade = null);

/// <summary>Ein Stat mit allen Stufen, die beste zuerst. Perfect: gibt es nur durch die genannte Perfekte Essenz.
/// Trade: Nummern der Zeilen auf der Handelsseite, mit Komma, wenn es für eine Zeile mehrere gibt.</summary>
public record ModFamily(string Group, List<ModTier> Tiers, string[]? Blocks = null, string[]? BlockedBy = null,
    string? Essence = null, int EssenceTier = 0, string[]? Catalysts = null, bool Perfect = false, string[]? Trade = null)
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

/// <summary>Kopiertes Item. Pool enthält nur die Stats, die sein Item-Level erlaubt, Mods die schon vorhandenen.</summary>
public record CraftItem(string Base, int Level, ModPool Pool)
{
    public CraftRarity Rarity { get; init; }
    public IReadOnlyList<ItemMod> Mods { get; init; } = [];
    public int Quality { get; init; }
}

/// <summary>Class ist eine Item-Art, die denselben Platz belegt, Art der Pfad des Bildes ohne Endung.</summary>
public record UniqueItem(string Class, string Art);

/// <summary>Mögliche Stats je Basis in Path of Exile 2, erzeugt von tools/update-poe2-mods.py.</summary>
public class CraftingData
{
    public required List<ModPool> Pools { get; init; }
    public required Dictionary<string, int> Bases { get; init; }

    /// <summary>Interne Namen der Währungen, wie sie in den Handelsdaten stehen.</summary>
    public required Dictionary<string, string> Currency { get; init; }

    public required Dictionary<string, UniqueItem> Uniques { get; init; }

    public static CraftingData Load()
    {
        using var stream = typeof(CraftingData).Assembly.GetManifestResourceStream("poe2-mods.json")!;
        return JsonSerializer.Deserialize<CraftingData>(stream)!;
    }

    /// <summary>Liest den im Spiel mit Strg+C kopierten Text. Bei Fehlern ist Item null und Error sagt, warum.</summary>
    /// <param name="loose">Unbekannte Stats weglassen und verschobene Werte der nächsten Stufe zuordnen, statt einen Fehler zu melden.</param>
    public (CraftItem? Item, string Error) Parse(string text, bool loose = false)
    {
        var lines = text.Split('\n').Select(l => l.Trim()).ToList();
        string? Value(string key) => lines.Find(l => l.StartsWith(key))?[key.Length..].Trim();

        if (lines.Exists(l => l.StartsWith("Gegenstandsklasse:")))
            return (null, "Das geht bisher nur mit englischer Spielsprache.");
        var rarity = lines.FindIndex(l => l.StartsWith("Rarity:"));
        if (rarity < 0 || rarity + 1 >= lines.Count || !int.TryParse(Value("Item Level:"), out var level))
            return (null, "Kein Item in der Zwischenablage. Im Spiel auf das Item zeigen und Strg+C drücken.");
        if (!Enum.TryParse<CraftRarity>(lines[rarity]["Rarity:".Length..], out var kind))
            return (null, "Es gehen nur weiße, magische und seltene Items.");
        if (lines.Contains("Corrupted"))
            return (null, "Das Item ist korrumpiert und lässt sich nicht mehr verändern.");
        if (lines.Contains("Unidentified"))
            return (null, "Das Item ist noch nicht identifiziert.");

        // Seltene Items haben einen eigenen Namen, die Basis steht darunter.
        var name = lines[rarity + (kind == CraftRarity.Rare && rarity + 2 < lines.Count && !lines[rarity + 2].StartsWith("---") ? 2 : 1)];
        if (FindBase(name, kind) is not { } found)
            return (null, $"„{name}“ ist nicht dabei. Es gehen Waffen, Rüstungen, Schmuck und Juwelen aus Path of Exile 2.");

        var pool = Pools[Bases[found]];
        List<ItemMod>? mods = [];
        if (kind != CraftRarity.Normal)
        {
            (mods, var error) = CraftingItemReader.Read(lines, pool, loose);
            if (mods is null) return (null, error);
        }
        var quality = lines.Select(l => Regex.Match(l, @"^Quality.*?\+(\d+)%")).FirstOrDefault(m => m.Success);
        return (new(found, level, pool with { Prefixes = Reachable(pool.Prefixes, level), Suffixes = Reachable(pool.Suffixes, level) })
        {
            Rarity = kind, Mods = mods, Quality = quality is null ? 0 : int.Parse(quality.Groups[1].Value),
        }, "");
    }

    internal string? FindBase(string name, CraftRarity rarity)
    {
        if (Bases.ContainsKey(name)) return name;
        // Items mit Qualität heißen „Superior …“.
        if (name.StartsWith("Superior ") && Bases.ContainsKey(name["Superior ".Length..])) return name["Superior ".Length..];
        // Magische Items tragen ihre Stats im Namen, etwa „Hale Vaal Cuirass of the Brute“.
        return rarity != CraftRarity.Magic ? null
            : Bases.Keys.Where(b => $" {name} ".Contains($" {b} ")).MaxBy(b => b.Length);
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
               essence, essence is null ? 0 : f.EssenceTier - hidden, f.Catalysts, f.Perfect, f.Trade)
    ];
}
