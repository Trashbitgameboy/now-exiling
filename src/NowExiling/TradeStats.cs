using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NowExiling;

/// <summary>Ordnet Modifier-Zeilen den Nummern der Handelsseite zu, vor allem die besonderen von Unikaten.</summary>
public static partial class TradeStats
{
    /// <param name="Ids">Nummer(n) auf der Handelsseite, mehrere mit Komma.</param>
    /// <param name="Min">Null bei Stats ohne Zahl.</param>
    public sealed record Filter(string Ids, double? Min, bool Exact = false);

    private static readonly Lazy<Dictionary<string, string>> Stats = new(Load);

    public static (List<Filter> Filters, List<string> Unknown) Match(IReadOnlyList<string> lines)
    {
        var filters = new List<Filter>();
        var unknown = new List<string>();
        for (var i = 0; i < lines.Count; i++)
        {
            // Manche Stats gehen über zwei Zeilen.
            var found = false;
            for (var count = Math.Min(3, lines.Count - i); count > 0 && !found; count--)
                if (Find(string.Join("\n", lines.Skip(i).Take(count).Select(l => Origin().Replace(l, "")))) is { } filter)
                {
                    filters.Add(filter);
                    i += count - 1;
                    found = true;
                }
            if (!found) unknown.Add(lines[i]);
        }
        return (filters, unknown);
    }

    private static Filter? Find(string text)
    {
        var sign = 1;
        if (!Stats.Value.TryGetValue(Key(text), out var ids))
        {
            // „reduced“ steht auf der Handelsseite als negatives „increased“.
            if (!text.Contains("reduced") || !Stats.Value.TryGetValue(Key(text.Replace("reduced", "increased")), out ids)) return null;
            sign = -1;
        }
        var numbers = Number().Matches(text).Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();
        // Bei Auswahl-Stats ist die Zahl eine Kennung, etwa bei zeitlosen Juwelen: nur genau diese passt.
        return new(ids, numbers.Count == 0 ? null : Math.Round(sign * numbers.Average(), 2), ids.Contains('|'));
    }

    private static string Key(string text) => Number().Replace(text.Replace("+", ""), "#").ToLowerInvariant();

    private static Dictionary<string, string> Load()
    {
        using var stream = typeof(TradeStats).Assembly.GetManifestResourceStream("poe2-trade-stats.json")!;
        var result = new Dictionary<string, string>();
        foreach (var (text, ids) in JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!) result.TryAdd(Key(text), ids);
        return result;
    }

    [GeneratedRegex(@" \((desecrated|fractured|crafted)\)$")]
    private static partial Regex Origin();

    [GeneratedRegex(@"-?\d+(\.\d+)?")]
    private static partial Regex Number();
}
