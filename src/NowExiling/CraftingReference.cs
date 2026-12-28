using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace NowExiling;

/// <summary>Item eines anderen Charakters, dessen Stats als Vorlage dienen. OffHand: steckt in der zweiten Hand.</summary>
public record ReferenceItem(string Name, CraftItem Item, bool OffHand);

/// <summary>Magische und seltene Items eines Charakters und die Namen seiner Unikate. Skipped zählt die nicht lesbaren Items.</summary>
/// <summary>Ein getragenes Unikat mit seinen Modifiern und dem, was in den Sockeln steckt.</summary>
public record UniqueCopy(string Name, bool OffHand, List<string> Mods, List<string> Runes);

public record ReferenceBuild(string Code, string Name, List<ReferenceItem> Items, List<(string Name, string Base, bool OffHand)> Uniques, int Skipped)
{
    /// <summary>Jedes getragene Unikat einzeln, auch zwei gleiche mit verschiedenen Werten.</summary>
    public List<UniqueCopy> Copies { get; init; } = [];
    /// <summary>Anointments, je Item-Art.</summary>
    public List<(string Class, string Passive)> Anoints { get; init; } = [];
}

/// <summary>Ein Unikat und in wie vielen Builds es steckt.</summary>
public record UniqueUse(string Name, string Base, UniqueItem Item, bool OffHand, int Count);

/// <summary>Ein Stat aus den Vorlagen und auf wie vielen Items er liegt.</summary>
public record ReferenceStat(CraftTarget Target, int Count);

/// <summary>
/// Liest die Items aus einem Path-of-Building-Code, wie ihn auch poe.ninja je Charakter zum Kopieren anbietet.
/// Das Programm fragt poe.ninja nicht selbst ab, denn dort sind die Build-Daten für andere Programme gesperrt.
/// </summary>
public static partial class CraftingReference
{
    /// <summary>Grenze gegen beschädigte oder böswillige Codes, die sich riesig entpacken.</summary>
    private const int MaxSize = 20_000_000;

    [GeneratedRegex(@"^[A-Za-z0-9+/_-]{100,}={0,2}$")]
    private static partial Regex Code();

    [GeneratedRegex(@"\{([^}]*)\}")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\((-?[\d.]+)-(-?[\d.]+)\)")]
    private static partial Regex Range();

    public static bool IsCode(string text) => Code().IsMatch(text.Trim());

    /// <summary>Bei Fehlern ist Build null und Error sagt, warum.</summary>
    public static (ReferenceBuild? Build, string Error) Read(string code, CraftingData data)
    {
        XDocument xml;
        try
        {
            var bytes = Convert.FromBase64String(Pad(code.Trim().TrimEnd('=').Replace('-', '+').Replace('_', '/')));
            using var zip = new ZLibStream(new MemoryStream(bytes), CompressionMode.Decompress);
            using var plain = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = zip.Read(buffer)) > 0;)
            {
                plain.Write(buffer, 0, read);
                if (plain.Length > MaxSize) return (null, "Der Code ist zu groß.");
            }
            using var reader = XmlReader.Create(new StringReader(Encoding.UTF8.GetString(plain.ToArray())),
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, CheckCharacters = false });
            xml = XDocument.Load(reader);
        }
        catch (Exception e) when (e is FormatException or InvalidDataException or XmlException)
        {
            return (null, "Das ist kein lesbarer Path-of-Building-Code. Kopiere ihn noch einmal vollständig.");
        }

        var items = new List<ReferenceItem>();
        var uniques = new List<(string Name, string Base, bool OffHand)>();
        var secondHand = SecondHand(xml);
        var copies = new List<UniqueCopy>();
        var anoints = new List<(string Class, string Passive)>();
        var skipped = 0;
        foreach (var element in xml.Descendants("Item"))
        {
            bool OffHand(string kind) => OffHandClasses.Contains(kind) || element.Attribute("id")?.Value is { } id && secondHand.Contains(id);
            var lines = string.Concat(element.Nodes().OfType<XText>().Select(t => t.Value)).Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            var rarity = lines.FindIndex(l => l.StartsWith("Rarity:"));
            if (rarity < 0 || rarity + 1 >= lines.Count) continue;
            var kind = lines[rarity]["Rarity:".Length..].Trim();
            if (kind.Equals("Unique", StringComparison.OrdinalIgnoreCase))
            {
                var unique = lines[rarity + 1];
                if (data.Uniques.TryGetValue(unique, out var known) && (unique, lines[Math.Min(rarity + 2, lines.Count - 1)], OffHand(known.Class)) is var use && !uniques.Contains(use)) uniques.Add(use);
                if (known is not null)
                {
                    copies.Add(new(unique, OffHand(known.Class), UniqueMods(lines), Runes(lines)));
                    anoints.AddRange(NowExiling.Anoints.Read(lines).Select(a => (known.Class, a)));
                }
                continue;
            }
            if (!kind.Equals("Rare", StringComparison.OrdinalIgnoreCase) && !kind.Equals("Magic", StringComparison.OrdinalIgnoreCase)) continue;
            // Flakons, Charms und Ähnliches haben keine Stats in den Daten.
            var baseLine = lines[Math.Min(lines.Count - 1, rarity + (kind[0] is 'R' or 'r' ? 2 : 1))];
            if (data.FindBase(baseLine, kind[0] is 'R' or 'r' ? CraftRarity.Rare : CraftRarity.Magic) is null) continue;
            if (data.Parse(GameText(lines, rarity, kind), true).Item is { Mods.Count: > 0 } item) 
            {
                items.Add(new(lines[rarity + 1], item, OffHand(item.Pool.Class)));
                anoints.AddRange(NowExiling.Anoints.Read(lines).Select(a => (item.Pool.Class, a)));
            }
            else skipped++;
        }
        if (items.Count + uniques.Count == 0) return (null, "In diesem Code stecken keine Items, die ich lesen kann.");
        var build = xml.Descendants("Build").FirstOrDefault();
        string? Value(string key) => build?.Attribute(key)?.Value is { Length: > 0 } value and not "None" and not "nil" ? value : null;
        var name = Value("ascendClassName") ?? Value("className") ?? "Unbekannte Klasse";
        return (new(code.Trim(), Value("level") is { } level ? $"{name}, Level {level}" : name, items, uniques, skipped) { Copies = copies, Anoints = anoints }, "");
    }

    /// <summary>Diese Arten gehören immer in die zweite Hand.</summary>
    public static readonly string[] OffHandClasses = ["Tower Shields", "Targes", "Crest Shields", "Bucklers", "Foci", "Quivers"];

    /// <summary>
    /// Nummern der Items in der zweiten Hand, auch im Waffenwechsel. Nur so sind zwei gleiche Waffen von zwei Builds mit je einer
    /// zu unterscheiden. Fehlt die Angabe, gelten Waffen als Haupthand.
    /// </summary>
    private static HashSet<string> SecondHand(XDocument xml)
    {
        var sets = xml.Descendants("ItemSet").ToList();
        var active = xml.Descendants("Items").FirstOrDefault()?.Attribute("activeItemSet")?.Value;
        var slots = (sets.Find(s => s.Attribute("id")?.Value == active) ?? sets.FirstOrDefault())?.Elements("Slot") ?? xml.Descendants("Slot");
        return [.. slots.Where(s => s.Attribute("name")?.Value.StartsWith("Weapon 2") == true).Select(s => s.Attribute("itemId")?.Value ?? "")];
    }

    private static string Pad(string text) => text.PadRight((text.Length + 3) / 4 * 4, '=');

    /// <summary>Bringt den Item-Text von Path of Building in die Form, die das Spiel kopiert.</summary>
    private static string GameText(List<string> lines, int rarity, string kind)
    {
        var rare = kind[0] is 'R' or 'r';
        var level = lines.Find(l => l.StartsWith("Item Level:")) ?? "Item Level: 82";
        var implicits = lines.FindIndex(l => l.StartsWith("Implicits:"));
        // Nach „Implicits: 2“ kommen zwei Zeilen mit Runen und Grundstats, erst danach die Präfixe und Suffixe.
        var start = implicits >= 0 && int.TryParse(lines[implicits]["Implicits:".Length..], out var count)
            ? implicits + 1 + count : rarity + (rare ? 3 : 2);
        var mods = lines.Skip(start).Select(Plain).Where(l => l is not null and not "Corrupted" and not "Mirrored" and not "Sanctified");
        return string.Join('\n', [$"Rarity: {(rare ? "Rare" : "Magic")}", .. lines.Skip(rarity + 1).Take(rare ? 2 : 1), "---", level, "---", .. mods]);
    }

    /// <summary>Die eigenen Modifier eines Unikats in der gewählten Variante, ohne Runen und Grundstats.</summary>
    private static List<string> UniqueMods(List<string> lines)
    {
        var implicits = lines.FindIndex(l => l.StartsWith("Implicits:"));
        if (implicits < 0 || !int.TryParse(lines[implicits]["Implicits:".Length..], out var count)) return [];
        var chosen = lines.Find(l => l.StartsWith("Selected Variant:"))?["Selected Variant:".Length..].Trim();
        return
        [
            .. from line in lines.Skip(implicits + 1 + count)
               let variant = Tag().Matches(line).Select(m => m.Groups[1].Value).FirstOrDefault(t => t.StartsWith("variant:"))
               where variant is null || chosen is null || variant["variant:".Length..].Split(',').Contains(chosen)
               let plain = Plain(line)
               where plain is not null and not "Corrupted" and not "Mirrored" and not "Sanctified"
               select plain
        ];
    }

    private static List<string> Runes(List<string> lines) =>
        [.. lines.Where(l => l.StartsWith("Rune:")).Select(l => l["Rune:".Length..].Trim()).Where(r => r is not "" and not "None")];

    /// <summary>Eine Zeile ohne die Angaben von Path of Building, oder null bei Grundstats und Runen.</summary>
    private static string? Plain(string line)
    {
        var tags = Tag().Matches(line).Select(m => m.Groups[1].Value).ToList();
        if (tags.Exists(t => t is "implicit" or "rune" or "enchant" or "disabled")) return null;
        line = Tag().Replace(line, "");
        // „{range:0.5}(10-20)“ steht für den Wert in der Mitte der Spanne.
        var roll = tags.Find(t => t.StartsWith("range:"))?["range:".Length..].Split(',')[0];
        var part = double.TryParse(roll, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : 0.5;
        line = Range().Replace(line, m =>
        {
            double from = Number(m.Groups[1].Value), to = Number(m.Groups[2].Value);
            return Math.Round(from + (to - from) * part, m.Value.Contains('.') ? 1 : 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        });
        foreach (var tag in new[] { "fractured", "desecrated", "crafted" })
            if (tags.Contains(tag)) line += $" ({tag})";
        return line;
    }

    private static double Number(string text) => double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var value) ? value : 0;

    /// <summary>Unikate, die mindestens jeder fünfte Build trägt, die häufigsten zuerst.</summary>
    public static List<UniqueUse> CommonUniques(IReadOnlyCollection<ReferenceBuild> builds, CraftingData data) =>
    [
        .. from unique in builds.SelectMany(b => b.Uniques)
           group unique by (unique.Name, unique.OffHand) into same
           where same.Count() * 5 >= builds.Count
           orderby same.Count() descending, same.Key.Name
           select new UniqueUse(same.Key.Name, same.First().Base, data.Uniques[same.Key.Name], same.Key.OffHand, same.Count())
    ];

    /// <summary>
    /// Alle Stats der Vorlagen, die es auf dieser Basis gibt, die häufigsten zuerst. Die Stufe ist die mittlere der Vorlagen,
    /// aber keine, die das Item-Level ausschließt.
    /// </summary>
    public static List<ReferenceStat> Stats(IEnumerable<CraftItem> references, ModPool pool) =>
    [
        .. from mod in references.SelectMany(r => r.Mods)
           where mod.Family is not null
           group mod by (mod.Family!.Group, mod.Family.Name, mod.IsPrefix, mod.Family.Perfect) into same
           let family = (same.Key.IsPrefix ? pool.Prefixes : pool.Suffixes)
               .Find(f => f.Group == same.Key.Group && f.Name == same.Key.Name && f.Perfect == same.Key.Perfect)
           where family is not null
           let level = same.Select(m => m.Level).Order().ElementAt((same.Count() - 1) / 2)
           let tier = family.Tiers.FindIndex(t => t.Level <= level)
           orderby same.Count() descending, level descending
           select new ReferenceStat(new(family, same.Key.IsPrefix, tier < 0 ? family.Tiers.Count - 1 : tier), same.Count())
    ];

    /// <summary>Die häufigsten Stats, die zusammen auf ein Item passen.</summary>
    public static List<CraftTarget> Choose(IEnumerable<ReferenceStat> stats, ModPool pool)
    {
        var chosen = new List<CraftTarget>();
        foreach (var (target, _) in stats)
            if (chosen.Count(c => c.IsPrefix == target.IsPrefix) < pool.MaxPerSide && !(target.Family.Perfect && chosen.Exists(c => c.Family.Perfect))
                && !chosen.Exists(c => c.Family.ConflictsWith(target.Family))) chosen.Add(target);
        return chosen;
    }
}
