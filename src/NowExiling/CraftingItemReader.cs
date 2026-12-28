using System.Globalization;
using System.Text.RegularExpressions;

namespace NowExiling;

public enum CraftRarity { Normal, Magic, Rare }

/// <summary>Ein Stat, der schon auf dem Item liegt. Family ist null, wenn er nicht auf normalem Weg entsteht oder noch verborgen ist.</summary>
public record ItemMod(ModFamily? Family, bool IsPrefix, int Level, string Text, bool Fractured = false, bool Desecrated = false,
    bool Crafted = false, bool Hidden = false)
{
    public bool Fits(CraftTarget target) => Family is not null && IsPrefix == target.IsPrefix && Level >= target.Level
        && Family.Group == target.Family.Group && Family.Name == target.Family.Name && Family.Perfect == target.Family.Perfect;
}

/// <summary>
/// Erkennt die Stats im kopierten Text. Strg+Alt+C nennt Präfix, Suffix und Spannen. Strg+C nennt nur Summen,
/// daraus wird die Zerlegung mit den wenigsten Stats gesucht.
/// </summary>
internal static partial class CraftingItemReader
{
    private const string Number = @"\d+(?:\.\d+)?";

    [GeneratedRegex(@"\((\d+(?:\.\d+)?)[-–](\d+(?:\.\d+)?)\)|(\d+(?:\.\d+)?)(?:\((\d+(?:\.\d+)?)[-–](\d+(?:\.\d+)?)\))?")]
    private static partial Regex Values();

    [GeneratedRegex(@"\s*\((implicit|rune|enchant|fractured|desecrated|crafted|augmented)\)", RegexOptions.IgnoreCase)]
    private static partial Regex Tags();

    private readonly record struct Span(double Min, double Max);

    /// <summary>Eine Zeile mit # statt Zahlen und den Spannen oder Werten an diesen Stellen.</summary>
    private sealed record Pattern(string Shape, Span[] Spans)
    {
        public static Pattern Of(string line, bool rolled = false)
        {
            var spans = new List<Span>();
            var shape = Values().Replace(line, m =>
            {
                double G(int i) => double.Parse(m.Groups[i].Value, CultureInfo.InvariantCulture);
                // „107(101-110)“ ist ein Wert mit seiner Spanne, „(101-110)“ eine Spanne aus den Daten.
                var (a, b) = m.Groups[1].Success ? (G(1), G(2)) : rolled && m.Groups[4].Success ? (G(4), G(5)) : (G(3), G(3));
                spans.Add(new(Math.Min(a, b), Math.Max(a, b)));
                return "#";
            });
            return new(shape, [.. spans]);
        }
    }

    private sealed record Option(ModFamily Family, bool IsPrefix, ModTier Tier, Pattern[] Lines);

    private static List<Option> Options(ModPool pool) =>
    [
        .. from side in new[] { (Families: pool.Prefixes, IsPrefix: true), (Families: pool.Suffixes, IsPrefix: false) }
           from f in side.Families
           from t in f.Tiers
           select new Option(f, side.IsPrefix, t, [.. t.Text.Split(" / ").Select(l => Pattern.Of(l))])
    ];

    /// <summary>Bei Fehlern ist Mods null und Error sagt, warum.</summary>
    public static (List<ItemMod>? Mods, string Error) Read(List<string> lines, ModPool pool, bool loose)
    {
        var start = lines.FindIndex(l => l.StartsWith("Item Level:")) + 1;
        var options = Options(pool);
        return lines.Exists(l => l.StartsWith('{')) ? (ReadDetailed(lines[start..], options), "") : ReadPlain(lines[start..], options, pool.MaxPerSide, loose);
    }

    private static List<ItemMod> ReadDetailed(List<string> lines, List<Option> options)
    {
        var mods = new List<ItemMod>();
        for (var i = 0; i < lines.Count; i++)
        {
            var header = lines[i];
            var isPrefix = header.Contains("Prefix Modifier");
            if (!header.StartsWith('{') || !isPrefix && !header.Contains("Suffix Modifier")) continue;
            // Kursive Erklärungen stehen in Klammern und gehören nicht zum Stat.
            var body = lines.Skip(i + 1).TakeWhile(l => l.Length > 0 && l[0] != '{' && !l.StartsWith("---")).Where(l => l[0] != '(').ToList();
            var tags = header + string.Concat(body);
            var texts = body.Select(l => Tags().Replace(l, "")).ToList();
            var ranges = texts.Select(l => Pattern.Of(l, true)).ToArray();
            var values = texts.Select(l => Pattern.Of(Regex.Replace(l, $@"({Number})\({Number}[-–]{Number}\)", "$1"))).ToArray();
            var fits = options.Where(o => o.IsPrefix == isPrefix && o.Lines.Length == ranges.Length
                && o.Lines.Zip(ranges).All(p => p.First.Shape == p.Second.Shape)).ToList();
            // Die Spanne ist eindeutig. Der Wert allein kann durch Qualität verschoben sein.
            var found = fits.Find(o => o.Lines.Zip(ranges).All(p => p.First.Spans.SequenceEqual(p.Second.Spans)))
                ?? fits.Find(o => o.Lines.Zip(values).All(p => Inside(p.First.Spans, p.Second.Spans)))
                ?? fits.MinBy(o => o.Lines.Zip(values).Sum(p => p.First.Spans.Zip(p.Second.Spans).Sum(s => Math.Abs(s.First.Min - s.Second.Min))));
            mods.Add(Mod(found, isPrefix, string.Join(" / ", texts), tags));
        }
        return mods;
    }

    private static ItemMod Mod(Option? found, bool isPrefix, string text, string tags)
    {
        bool Has(string word) => tags.Contains(word, StringComparison.OrdinalIgnoreCase);
        return new(found?.Family, isPrefix, found?.Tier.Level ?? 0, text, Has("fractured"), Has("desecrated"), Has("crafted"),
            found is null && Has("desecrated") && !text.Any(char.IsDigit));
    }

    private static bool Inside(Span[] allowed, Span[] value) =>
        allowed.Zip(value).All(p => p.Second.Min >= p.First.Min - 0.001 && p.Second.Min <= p.First.Max + 0.001);

    private static (List<ItemMod>? Mods, string Error) ReadPlain(List<string> lines, List<Option> options, int max, bool loose)
    {
        // Die Stats stehen im ersten Abschnitt nach dem Item-Level, der nicht nur aus Runen, Verzauberungen und Grundstats besteht.
        var section = new List<string>();
        foreach (var line in lines.Append("---"))
        {
            if (line.StartsWith("---")) { if (section.Count > 0) break; continue; }
            if (line.Length == 0 || line.StartsWith("Grants Skill") || line is "Unidentified" or "Mirrored" or "Fractured Item"
                || Regex.IsMatch(line, @"\((implicit|rune|enchant)\)$")) continue;
            section.Add(line);
        }
        if (loose) section.RemoveAll(l => Pattern.Of(Tags().Replace(l, "")) is var p && !options.Exists(o => o.Lines.Any(x => x.Shape == p.Shape)));
        var texts = section.Select(l => Tags().Replace(l, "")).ToList();
        var values = texts.Select(l => Pattern.Of(l)).ToList();
        var known = options.Where(o => o.Lines.All(p => values.Exists(v => v.Shape == p.Shape))).ToList();
        for (var i = 0; i < values.Count; i++)
            if (!known.Exists(o => o.Lines.Any(p => p.Shape == values[i].Shape)))
                return (null, $"Diese Zeile kenne ich nicht: „{texts[i]}“. Kopiere das Item mit Strg+Alt+C, dann steht dabei, ob es ein Präfix oder Suffix ist.");

        List<Option>? best = null;
        var chosen = new List<Option>();
        Search(0);
        if (best is null && loose) best = Nearest();
        if (best is null)
            return (null, "Die Stats lassen sich so nicht zuordnen. Kopiere das Item mit Strg+Alt+C, dann stehen die Stufen dabei.");
        return ([.. best.Select(o =>
        {
            var own = o.Lines.Select(p => values.FindIndex(v => v.Shape == p.Shape)).ToList();
            return Mod(o, o.IsPrefix, string.Join(" / ", own.Select(i => texts[i])), string.Concat(own.Select(i => section[i])));
        })], "");

        // Qualität auf Schmuck verschiebt die Werte aus jeder Spanne. Dann zählt je Zeile die beste Stufe, die der Wert erreicht.
        List<Option> Nearest()
        {
            var found = new List<Option>();
            foreach (var v in values)
            {
                var tiers = known.Where(o => o.Lines.Length == 1 && o.Lines[0].Shape == v.Shape && !found.Exists(f => f.Family.ConflictsWith(o.Family))).ToList();
                var match = tiers.Find(o => o.Lines[0].Spans.Zip(v.Spans).All(p => p.Second.Min >= p.First.Min)) ?? tiers.LastOrDefault();
                if (match is not null && found.Count(f => f.IsPrefix == match.IsPrefix) < max) found.Add(match);
            }
            return found;
        }

        void Search(int line)
        {
            if (best is not null && chosen.Count >= best.Count) return;
            if (line == values.Count) { best = [.. chosen]; return; }
            var (shape, wanted) = (values[line].Shape, values[line].Spans);
            Add(0);

            // Bis zu drei Stats können zur selben Zeile beitragen, etwa Rüstung aus einem reinen und einem gemischten Stat.
            void Add(int from)
            {
                var parts = chosen.SelectMany(o => o.Lines).Where(p => p.Shape == shape).ToList();
                if (parts.Count > 0 && wanted.Index().All(w => w.Item.Min >= parts.Sum(p => p.Spans[w.Index].Min) - 0.001
                        && w.Item.Min <= parts.Sum(p => p.Spans[w.Index].Max) + 0.001))
                    Search(line + 1);
                if (parts.Count == 3 || parts.Count > 0 && wanted.Length == 0) return;
                for (var i = from; i < known.Count; i++)
                {
                    var o = known[i];
                    // Frühere Zeilen sind schon vollständig erklärt.
                    if (!o.Lines.Any(p => p.Shape == shape) || o.Lines.Any(p => values.FindIndex(v => v.Shape == p.Shape) < line)
                        || chosen.Count(c => c.IsPrefix == o.IsPrefix) >= max || chosen.Exists(c => c.Family.ConflictsWith(o.Family))) continue;
                    chosen.Add(o);
                    var sum = chosen.SelectMany(c => c.Lines).Where(p => p.Shape == shape).ToList();
                    if (wanted.Index().All(w => sum.Sum(p => p.Spans[w.Index].Min) <= w.Item.Min + 0.001)) Add(i + 1);
                    chosen.RemoveAt(chosen.Count - 1);
                }
            }
        }
    }
}
