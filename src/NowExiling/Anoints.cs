using System.Text.Json;

namespace NowExiling;

/// <summary>Ein Anointment: ein Passiv-Punkt, den Delirium-Flüssigkeiten auf ein Item legen.</summary>
public static class Anoints
{
    /// <param name="Recipe">Die drei Zutaten in der Reihenfolge des Spiels.</param>
    public sealed record Passive(string[] Recipe, string[] Stats);

    private static readonly Lazy<Dictionary<string, Passive>> All = new(() =>
    {
        using var stream = typeof(Anoints).Assembly.GetManifestResourceStream("poe2-anoints.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Passive>>(stream)!;
    });

    public static Passive? Find(string name) => All.Value.GetValueOrDefault(name);

    /// <summary>Die Namen aus den Zeilen „{enchant}Allocates …“ eines Items. Runen zählen nicht dazu.</summary>
    public static IEnumerable<string> Read(IEnumerable<string> lines) =>
        from line in lines
        let at = line.IndexOf("Allocates ", StringComparison.Ordinal)
        where at > 0 && line.StartsWith("{enchant}") && !line.Contains("{rune}")
        select line[(at + "Allocates ".Length)..].Trim();
}
