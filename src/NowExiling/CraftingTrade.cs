using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace NowExiling;

/// <summary>
/// Baut Links zur Suche auf der offiziellen Handelsseite. Das Programm fragt dort selbst nichts ab, gesucht wird erst im Browser.
/// </summary>
public static class CraftingTrade
{
    private const string TotalLife = "pseudo.pseudo_total_life", TotalResistance = "pseudo.pseudo_total_elemental_resistance";

    /// <summary>Anteil der Werte, der bei Vorbildern aus Builds genügt, wie in der Handels-Suche von poe.ninja.</summary>
    private const double Share = 0.8;

    /// <summary>Stats, die die Handelsseite auch als Summe kennt, und wie viele Elemente jeder davon abdeckt.</summary>
    private static readonly Dictionary<string, (string Total, int Times)> Totals = new()
    {
        ["explicit.stat_3299347043"] = (TotalLife, 1),
        ["explicit.stat_3372524247"] = (TotalResistance, 1),
        ["explicit.stat_4220027924"] = (TotalResistance, 1),
        ["explicit.stat_1671376347"] = (TotalResistance, 1),
        ["explicit.stat_2901986750"] = (TotalResistance, 3),
    };

    private static readonly Dictionary<string, string> Categories = new()
    {
        ["Body Armours"] = "armour.chest", ["Helmets"] = "armour.helmet", ["Gloves"] = "armour.gloves", ["Boots"] = "armour.boots",
        ["Tower Shields"] = "armour.towershield", ["Targes"] = "armour.shield", ["Crest Shields"] = "armour.crestshield",
        ["Bucklers"] = "armour.buckler", ["Foci"] = "armour.focus", ["Quivers"] = "armour.quiver",
        ["Amulets"] = "accessory.amulet", ["Rings"] = "accessory.ring", ["Belts"] = "accessory.belt", ["Jewels"] = "jewel",
        ["One Hand Swords"] = "weapon.onesword", ["One Hand Axes"] = "weapon.oneaxe", ["One Hand Maces"] = "weapon.onemace",
        ["Two Hand Swords"] = "weapon.twosword", ["Two Hand Axes"] = "weapon.twoaxe", ["Two Hand Maces"] = "weapon.twomace",
        ["Daggers"] = "weapon.dagger", ["Claws"] = "weapon.claw", ["Flails"] = "weapon.flail", ["Spears"] = "weapon.spear",
        ["Bows"] = "weapon.bow", ["Crossbows"] = "weapon.crossbow", ["Traps"] = "weapon.trap", ["Talismans"] = "weapon.talisman",
        ["Quarterstaves"] = "weapon.warstaff", ["Staves"] = "weapon.staff", ["Wands"] = "weapon.wand", ["Sceptres"] = "weapon.sceptre",
    };

    /// <summary>Sucht ein Unikat nach Namen, auf Wunsch nur mit bestimmten Modifiern.</summary>
    public static string UniqueUrl(string league, string name, string baseName, IReadOnlyList<TradeStats.Filter>? stats = null)
    {
        var query = new Dictionary<string, object> { ["status"] = new { option = "available" }, ["name"] = name, ["type"] = baseName };
        if (stats is { Count: > 0 }) query["stats"] = Groups(stats.Select(s => (s.Ids, s.Min, s.Exact)));
        return Url(league, query);
    }

    /// <summary>Manche Stats führt die Handelsseite mehrfach. Dann genügt einer davon.</summary>
    private static List<object> Groups(IEnumerable<(string Ids, double? Limit, bool Exact)> wanted)
    {
        var list = wanted.ToList();
        var groups = new List<object>
        {
            new { type = "and", filters = list.Where(w => !w.Ids.Contains(',')).Select(w => One(w.Ids, w.Limit, w.Exact)).ToList() },
        };
        groups.AddRange(list.Where(w => w.Ids.Contains(','))
            .Select(w => new { type = "count", value = new { min = 1 }, filters = w.Ids.Split(',').Select(id => One(id, w.Limit, w.Exact)).ToList() }));
        return groups;

        // Bei „reduced“ rechnet die Handelsseite mit negativen Werten, und kleiner ist besser.
        static object One(string id, double? limit, bool exact) =>
            limit is not { } value ? new { id } : exact ? new { id, value = new { min = value, max = value } } : value < 0 ? new { id, value = new { max = value } } : new { id, value = new { min = value } };
    }

    /// <summary>Sucht Items einer Art, die alle Stats mindestens in der gewählten Stufe tragen.</summary>
    /// <param name="loose">
    /// Für Vorbilder aus Builds: 80 % der Werte genügen, Leben und Elementarwiderstände zählen als Summe, egal aus welchem Stat sie kommen.
    /// </param>
    public static string ItemUrl(string league, string itemClass, IEnumerable<CraftTarget> targets, bool loose)
    {
        // Mehrere Stats können dieselbe Zeile auf dem Item ergeben, etwa Leben allein und zusammen mit Rüstung. Das Item zeigt die Summe.
        var wanted = new List<(string Ids, double Value)>();
        foreach (var target in targets)
            foreach (var (ids, value) in (target.Family.Trade ?? []).Zip(target.Family.Tiers[target.MinTier].Trade ?? []))
            {
                var (key, times) = loose && Totals.TryGetValue(ids, out var total) ? total : (ids, 1);
                var index = wanted.FindIndex(w => w.Ids == key);
                if (index < 0) wanted.Add((key, value * times));
                else wanted[index] = (key, wanted[index].Value + value * times);
            }

        // 0 steht für Stats ohne Zahl.
        var groups = Groups(wanted.Select(w => { var limit = Math.Round(loose ? w.Value * Share : w.Value, 2); return (w.Ids, limit == 0 ? (double?)null : limit, false); }));
        return Url(league, new()
        {
            ["status"] = new { option = "available" },
            ["stats"] = groups,
            ["filters"] = new { type_filters = new { filters = new { category = new { option = Categories[itemClass] } } } },
        });
    }

    public static void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    /// <summary>Die Handelsseite nimmt die Suche als gepacktes JSON am Ende der Adresse an.</summary>
    private static string Url(string league, Dictionary<string, object> query)
    {
        using var packed = new MemoryStream();
        using (var zip = new GZipStream(packed, CompressionLevel.Optimal, true)) zip.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(query)));
        return $"https://www.pathofexile.com/trade2/search/poe2/{Uri.EscapeDataString(league)}/{Convert.ToBase64String(packed.ToArray()).Replace('+', '-').Replace('/', '_')}";
    }
}
