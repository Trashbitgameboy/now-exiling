namespace NowExiling;

/// <summary>Gewünschter Stat. MinTier ist die schlechteste Stufe, die noch reicht (0 ist die beste).</summary>
public record CraftTarget(ModFamily Family, bool IsPrefix, int MinTier)
{
    public int Level => Family.Tiers[MinTier].Level;
    public string Text => Family.Tiers[MinTier].Text;
}

public record CraftStep(string Currency, string Action, string OnMiss);

/// <summary>
/// Leitet die Reihenfolge aus den Spielregeln ab: schwere Stats zuerst, solange ein Fehlversuch nur ein weißes Item kostet,
/// dann die Essenz mit ihrem garantierten Stat, dann die freien Plätze. Chancen und Preise kennt sie nicht.
/// </summary>
public static class CraftingPlanner
{
    public const int MaxPerSide = 3;

    /// <summary>Fehlermeldung, wenn die Auswahl nicht auf ein Item passt, sonst null.</summary>
    public static string? Check(IReadOnlyList<CraftTarget> targets)
    {
        if (targets.Count(t => t.IsPrefix) > MaxPerSide || targets.Count(t => !t.IsPrefix) > MaxPerSide)
            return "Ein Item hat höchstens 3 Präfixe und 3 Suffixe.";
        for (var i = 0; i < targets.Count; i++)
            for (var j = i + 1; j < targets.Count; j++)
                if (targets[i].Family.ConflictsWith(targets[j].Family))
                    return $"Schließen sich aus: {targets[i].Family.Name} und {targets[j].Family.Name}";
        return null;
    }

    public static List<CraftStep> Plan(CraftItem item, IReadOnlyList<CraftTarget> targets)
    {
        var steps = new List<CraftStep>();
        if (targets.Count == 0) return steps;

        // Schwere Stats zuerst: Am Anfang ist ein Fehlversuch am billigsten.
        var open = targets.OrderByDescending(t => t.Level).ToList();
        // Nur eine Essenz, weil ein Item nur einen hergestellten Stat tragen kann.
        var essence = open.Find(t => t.Family.Essence is not null && t.Family.EssenceTier <= t.MinTier);
        if (essence is not null) open.Remove(essence);

        CraftTarget? Take(Predicate<CraftTarget> match)
        {
            var found = open.Find(match);
            if (found is not null) open.Remove(found);
            return found;
        }

        var first = Take(_ => true);
        steps.Add(first is null
            ? new("Orb of Transmutation", $"Macht das Item magisch. Der Stat ist egal, nur nicht {essence!.Family.Name}.",
                "Kommt genau dieser Stat, mit Orb of Annulment entfernen und Orb of Augmentation benutzen.")
            : new(Orb("Orb of Transmutation", first, 44, 70), $"Ziel: {Describe(first)}{AlsoGood(open)}",
                "Neues weißes Item nehmen. Oder den Stat mit Orb of Annulment entfernen und mit "
                + $"{Orb("Orb of Augmentation", first, 44, 70)} weitermachen."));

        if (first is not null && Take(t => t.IsPrefix != first.IsPrefix) is { } second)
            steps.Add(new(Orb("Orb of Augmentation", second, 44, 70),
                $"Ziel: {Describe(second)}{AlsoGood(open.Where(t => t.IsPrefix == second.IsPrefix))}",
                "Orb of Annulment entfernt einen der beiden Stats, aber zufällig welchen. Oft ist ein neues Item billiger."));

        if (essence is not null)
            steps.Add(new(essence.Family.Essence!,
                $"Macht das Item selten und gibt garantiert: {Side(essence)} {essence.Family.Tiers[essence.Family.EssenceTier].Text}", ""));
        else if (Take(_ => true) is { } third)
            steps.Add(new(Orb("Regal Orb", third, 35, 50), $"Macht das Item selten. Ziel: {Describe(third)}{AlsoGood(open)}",
                Miss(third, targets)));

        while (open.Count > 1)
        {
            var next = Take(_ => true)!;
            var catalyst = Catalyst(next, item.Pool);
            var sameSide = open.Where(t => t.IsPrefix == next.IsPrefix).ToList();
            steps.Add(new(
                $"{Orb("Exalted Orb", next, 35, 50)} mit Omen of {Omen(next)} Exaltation{(catalyst is null ? "" : " und Omen of Catalysing Exaltation")}",
                (catalyst is null ? "" : $"Vorher mit {catalyst} die Qualität auffüllen. Das Omen verbraucht sie und macht passende Stats wahrscheinlicher.\n")
                + $"Fügt nur ein {Side(next)} hinzu. Ziel: {Describe(next)}{AlsoGood(sameSide)}"
                + (sameSide.Count == 0 ? "" : $"\nSpart einen Orb: Omen of Greater Exaltation dazu fügt gleich zwei {Sides(next)} hinzu."),
                Miss(next, targets)));
        }

        // Der Knochen zum Schluss: Er geht nur einmal je Item, lässt aber zwischen drei Stats wählen.
        if (Take(_ => true) is { } last)
            steps.Add(new($"{(last.Level >= 40 ? "Ancient" : "Preserved")} {Bone(item.Pool.Class)} mit Omen of {Omen(last)} Necromancy",
                $"Fügt ein verborgenes {Side(last)} hinzu. Beim Well of Souls eines von dreien wählen. Ziel: {Describe(last)}",
                "Omen of Abyssal Echoes vor dem Aufdecken erlaubt, die drei einmal neu zu würfeln. Danach entfernt Omen of Light mit "
                + "Orb of Annulment nur diesen Stat, und du versuchst es noch einmal."));

        // Erst am Ende, weil Omen of Catalysing Exaltation die Qualität verbraucht.
        if (targets.OrderByDescending(t => t.Level).Select(t => (Target: t, Catalyst: Catalyst(t, item.Pool)))
                .FirstOrDefault(x => x.Catalyst is not null) is { Catalyst: not null } finish)
            steps.Add(new(finish.Catalyst, $"Zum Schluss die Qualität auffüllen. Das verstärkt {finish.Target.Family.Name} "
                + "und alle Stats der gleichen Art. Ein anderer Katalysator ersetzt die Qualität.", ""));
        return steps;
    }

    /// <summary>Passender Katalysator, der auf dieser Seite die wenigsten anderen Stats begünstigt. Null, wenn keiner passt.</summary>
    private static string? Catalyst(CraftTarget target, ModPool pool) =>
        target.Family.Catalysts?.MinBy(c => (target.IsPrefix ? pool.Prefixes : pool.Suffixes).Count(f => f.Catalysts?.Contains(c) == true));

    /// <summary>
    /// Größte Variante, die keine gewünschte Stufe ausschließt. Greater und Perfect geben nur Stats ab einem Mindestlevel.
    /// </summary>
    private static string Orb(string name, CraftTarget target, int greater, int perfect) =>
        target.Level >= perfect ? $"Perfect {name}" : target.Level >= greater ? $"Greater {name}" : name;

    private static string Miss(CraftTarget target, IReadOnlyList<CraftTarget> all)
    {
        var spare = MaxPerSide - all.Count(t => t.IsPrefix == target.IsPrefix);
        var repair = $"Omen of {Omen(target)} Annulment mit Orb of Annulment entfernt eines der {Sides(target)}, aber zufällig welches. "
            + "Hat der falsche Stat das niedrigste Level auf dem Item, ersetzt ihn Omen of Whittling mit Chaos Orb gezielt.";
        return spare == 0 ? repair
            : $"Für {Sides(target)} {(spare == 1 ? "ist ein Platz" : $"sind {spare} Plätze")} übrig, so lange einfach wiederholen. Danach: {repair}";
    }

    private static string AlsoGood(IEnumerable<CraftTarget> others)
    {
        var names = others.Select(t => t.Family.Name).ToList();
        return names.Count == 0 ? "" : $"\nAuch gut, dann die Ziele tauschen: {string.Join("; ", names)}";
    }

    private static string Describe(CraftTarget t) => $"{Side(t)} {t.Text}{(t.MinTier > 0 ? " oder besser" : "")}";

    private static string Side(CraftTarget t) => t.IsPrefix ? "Präfix" : "Suffix";

    private static string Sides(CraftTarget t) => t.IsPrefix ? "Präfixe" : "Suffixe";

    private static string Omen(CraftTarget t) => t.IsPrefix ? "Sinistral" : "Dextral";

    private static string Bone(string itemClass) => itemClass switch
    {
        "Amulets" or "Rings" or "Belts" => "Collarbone",
        "Body Armours" or "Helmets" or "Gloves" or "Boots" or "Tower Shields" or "Targes" or "Crest Shields" or "Bucklers" or "Foci" => "Rib",
        _ => "Jawbone",
    };
}
