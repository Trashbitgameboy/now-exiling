namespace NowExiling;

/// <summary>Gewünschter Stat. MinTier ist die schlechteste Stufe, die noch reicht (0 ist die beste).</summary>
public record CraftTarget(ModFamily Family, bool IsPrefix, int MinTier)
{
    public int Level => Family.Tiers[MinTier].Level;
    public string Text => Family.Tiers[MinTier].Text;
}

/// <summary>Ein Schritt: was benutzt wird, welche Omen dabei aktiv sind, was herauskommen soll und was bei einem Fehlversuch hilft.</summary>
public record CraftStep(string Currency, string Goal, string Note = "", string OnMiss = "", bool Optional = false, params string[] Omens);

/// <summary>
/// Leitet die Reihenfolge aus den Spielregeln ab: schwere Stats zuerst, solange ein Fehlversuch nur ein weißes Item kostet,
/// dann die Essenz mit ihrem garantierten Stat, dann die freien Plätze. Chancen und Preise kennt sie nicht.
/// </summary>
public static class CraftingPlanner
{
    /// <summary>So viele Stats braucht ein Item für den Fracturing Orb.</summary>
    private const int FractureCount = 4;

    /// <summary>Fehlermeldung, wenn die Auswahl nicht auf ein Item passt, sonst null.</summary>
    public static string? Check(CraftItem item, IReadOnlyList<CraftTarget> targets)
    {
        var max = item.Pool.MaxPerSide;
        if (targets.Count(t => t.IsPrefix) > max || targets.Count(t => !t.IsPrefix) > max)
            return $"Dieses Item hat höchstens {max} Präfixe und {max} Suffixe.";
        if (targets.Count(t => t.Family.Perfect) > 1)
            return "Nur ein Stat kann aus einer Perfekten Essenz kommen, weil ein Item nur einen hergestellten Stat trägt.";
        for (var i = 0; i < targets.Count; i++)
            for (var j = i + 1; j < targets.Count; j++)
                if (targets[i].Family.ConflictsWith(targets[j].Family))
                    return $"Schließen sich aus: {targets[i].Family.Name} und {targets[j].Family.Name}";
        return null;
    }

    /// <param name="legacyOmens">Auch Omen für Regal Orb und Orb of Alchemy vorschlagen, die wohl nicht mehr zu bekommen sind.</param>
    public static List<CraftStep> Plan(CraftItem item, IReadOnlyList<CraftTarget> targets, bool legacyOmens = false)
    {
        var steps = new List<CraftStep>();
        if (targets.Count == 0) return steps;

        var max = item.Pool.MaxPerSide;
        // Schwere Stats zuerst: Am Anfang ist ein Fehlversuch am billigsten.
        var open = targets.OrderByDescending(t => t.Level).ToList();
        // Nur eine Essenz, weil ein Item nur einen hergestellten Stat tragen kann.
        var perfect = open.Find(t => t.Family.Perfect);
        var essence = perfect is not null ? null : open.Find(t => t.Family.Essence is not null && t.Family.EssenceTier <= t.MinTier);
        if ((perfect ?? essence) is { } fixedTarget) open.Remove(fixedTarget);

        CraftTarget? Take(Predicate<CraftTarget> match)
        {
            var found = open.Find(match);
            if (found is not null) open.Remove(found);
            return found;
        }
        string Miss(CraftTarget t) => Repair(t, targets, max);
        string[] Coronation(CraftTarget t) => legacyOmens ? [$"Omen of {Omen(t)} Coronation"] : [];

        // 1. Magisch machen. Vor einer Perfekten Essenz bleibt deren Seite frei, dort wird ein Stat geopfert.
        var first = Take(t => perfect is null || t.IsPrefix != perfect.IsPrefix);
        steps.Add(first is null
            ? new("Orb of Transmutation", "Macht das Item magisch, der Stat ist egal", OnMiss: essence is null ? ""
                : $"Nur {essence.Family.Name} darf es nicht sein. Dann mit Orb of Annulment entfernen und Orb of Augmentation benutzen.")
            : new(Orb("Orb of Transmutation", first, 44, 70), Describe(first), AlsoGood(open.Where(t => perfect is null || t.IsPrefix == first.IsPrefix)),
                "Neues weißes Item nehmen. Oder den Stat mit Orb of Annulment entfernen und mit "
                + $"{Orb("Orb of Augmentation", first, 44, 70)} weitermachen."));

        if (perfect is not null)
            steps.Add(new("Orb of Augmentation", "Zweiter Stat, egal welcher", $"Ein {Side(perfect)} wird später von der Perfekten Essenz ersetzt."));
        else if (first is not null && Take(t => t.IsPrefix != first.IsPrefix) is { } second)
            steps.Add(new(Orb("Orb of Augmentation", second, 44, 70), Describe(second), AlsoGood(open.Where(t => t.IsPrefix == second.IsPrefix)),
                "Orb of Annulment entfernt einen der beiden Stats, aber zufällig welchen. Oft ist ein neues Item billiger."));

        // 2. Selten machen.
        if (essence is not null)
            steps.Add(new(essence.Family.Essence!, $"{Side(essence)} {essence.Family.Tiers[essence.Family.EssenceTier].Text}",
                "Garantiert. Das Item wird dabei selten."));
        else if (Take(t => perfect is null || t.IsPrefix != perfect.IsPrefix) is { } third)
            steps.Add(new(Orb("Regal Orb", third, 35, 50), Describe(third), "Das Item wird dabei selten." + Line(AlsoGood(open.Where(
                    t => !legacyOmens || t.IsPrefix == third.IsPrefix))),
                (perfect is null ? "" : $"Ein falsches {Side(perfect)} stört hier nicht, die Perfekte Essenz opfert eines. Sonst: ") + Miss(third),
                Omens: Coronation(third)));
        else if (perfect is not null)
            steps.Add(new("Regal Orb", "Macht das Item selten, der Stat ist egal",
                OnMiss: $"Liegen jetzt zwei {Sides(perfect)} darauf, eines mit Omen of {Omen(perfect)} Annulment und Orb of Annulment entfernen.",
                // Auf der anderen Seite ist kein Stat gewünscht, dort stört er nicht.
                Omens: Coronation(perfect with { IsPrefix = !perfect.IsPrefix })));

        if (perfect is not null)
            steps.Add(new(perfect.Family.Essence!, $"{Side(perfect)} {perfect.Text}",
                $"Garantiert. Das Omen sorgt dafür, dass dafür nur ein {Side(perfect)} verschwindet.",
                $"Liegt noch kein {Side(perfect)} auf dem Item, zuerst eines mit Exalted Orb und Omen of {Omen(perfect)} Exaltation holen.",
                Omens: $"Omen of {Omen(perfect)} Crystallisation"));

        // 3. Freie Plätze füllen. Gewollte Stats, die jetzt auf dem Item liegen:
        var done = targets.Count - open.Count;
        var fractured = false;
        while (open.Count > 1)
        {
            // Sind nur gewünschte Stats drauf, trifft der Orb immer einen davon. Danach schützt er ihn beim Reparieren.
            if (done >= FractureCount && !fractured)
            {
                fractured = true;
                steps.Add(new("Fracturing Orb", "Sperrt einen der vier Stats für immer",
                    "Nur benutzen, wenn alle vier gewollt sind, dann passt jeder Treffer. Der gesperrte Stat kann beim Reparieren nicht mehr verloren gehen. "
                    + "Nimmt der Orb das Item nicht an, den nächsten Schritt vorziehen.", Optional: true));
            }
            var next = Take(_ => true)!;
            var catalyst = item.Pool.IsJewel ? null : Catalyst(next, item.Pool);
            var sameSide = open.Where(t => t.IsPrefix == next.IsPrefix).ToList();
            string[] omens = [$"Omen of {Omen(next)} Exaltation", .. catalyst is null ? Array.Empty<string>() : ["Omen of Catalysing Exaltation"]];
            steps.Add(new(Orb("Exalted Orb", next, 35, 50), Describe(next),
                string.Join("\n", new[]
                {
                    catalyst is null ? "" : $"Vorher mit {catalyst} die Qualität auffüllen. Das Omen verbraucht sie und macht passende Stats wahrscheinlicher.",
                    AlsoGood(sameSide),
                    sameSide.Count == 0 ? "" : $"Spart einen Orb: Omen of Greater Exaltation dazu fügt gleich zwei {Sides(next)} hinzu.",
                }.Where(l => l.Length > 0)),
                Miss(next), Omens: omens));
            done++;
        }

        // Der Knochen zum Schluss: Er geht nur einmal je Item, lässt aber zwischen drei Stats wählen.
        if (Take(_ => true) is { } last)
            steps.Add(new(Bone(item.Pool, last), Describe(last), "Fügt einen verborgenen Stat hinzu. Beim Well of Souls einen von dreien wählen.",
                "Omen of Abyssal Echoes vor dem Aufdecken erlaubt, die drei einmal neu zu würfeln. Danach entfernt Omen of Light mit "
                + "Orb of Annulment nur diesen Stat, und du versuchst es noch einmal.", Omens: $"Omen of {Omen(last)} Necromancy"));

        // Erst am Ende, weil Omen of Catalysing Exaltation die Qualität verbraucht.
        if (targets.OrderByDescending(t => t.Level).Select(t => (Target: t, Catalyst: Catalyst(t, item.Pool)))
                .FirstOrDefault(x => x.Catalyst is not null) is { Catalyst: not null } finish)
            steps.Add(new(finish.Catalyst, "Qualität auffüllen",
                $"Verstärkt {finish.Target.Family.Name} und alle Stats der gleichen Art. Ein anderer Katalysator ersetzt die Qualität."));

        if (legacyOmens && Alchemy(targets, essence, steps.Count) is { } alchemy) steps.Add(alchemy);
        return steps;
    }

    /// <summary>Anderer Anfang: vier zufällige Stats auf einmal, davon möglichst viele auf der gewünschten Seite.</summary>
    private static CraftStep? Alchemy(IReadOnlyList<CraftTarget> targets, CraftTarget? essence, int count)
    {
        var side = targets.Where(t => !t.Family.Perfect).GroupBy(t => t.IsPrefix).MaxBy(g => g.Count())?.ToList();
        if (count < 3 || side is not { Count: > 1 }) return null;
        return new("Orb of Alchemy", $"Anderer Anfang: vier zufällige Stats, so viele {Sides(side[0])} wie möglich",
            $"Ersetzt die ersten Schritte, bis das Item selten ist. Lohnt sich nur mit vielen billigen weißen Items. Weitermachen, wenn mindestens zwei Stats passen.{(
                essence is null ? "" : $" {essence.Family.Essence} geht dann nicht mehr, weil sie ein magisches Item braucht.")}",
            "Neues weißes Item nehmen.", Optional: true, Omens: $"Omen of {Omen(side[0])} Alchemy");
    }

    /// <summary>Passender Katalysator, der auf dieser Seite die wenigsten anderen Stats begünstigt. Null, wenn keiner passt.</summary>
    private static string? Catalyst(CraftTarget target, ModPool pool) =>
        target.Family.Catalysts?.MinBy(c => (target.IsPrefix ? pool.Prefixes : pool.Suffixes).Count(f => f.Catalysts?.Contains(c) == true));

    /// <summary>
    /// Größte Variante, die keine gewünschte Stufe ausschließt. Greater und Perfect geben nur Stats ab einem Mindestlevel.
    /// </summary>
    private static string Orb(string name, CraftTarget target, int greater, int perfect) =>
        target.Level >= perfect ? $"Perfect {name}" : target.Level >= greater ? $"Greater {name}" : name;

    private static string Repair(CraftTarget target, IReadOnlyList<CraftTarget> all, int max)
    {
        var spare = max - all.Count(t => t.IsPrefix == target.IsPrefix);
        var repair = $"Omen of {Omen(target)} Annulment mit Orb of Annulment entfernt eines der {Sides(target)}, aber zufällig welches. "
            + "Hat der falsche Stat das niedrigste Level auf dem Item, ersetzt ihn Omen of Whittling mit Chaos Orb gezielt.";
        return spare == 0 ? repair
            : $"Für {Sides(target)} {(spare == 1 ? "ist ein Platz" : $"sind {spare} Plätze")} übrig, so lange einfach wiederholen. Danach: {repair}";
    }

    private static string AlsoGood(IEnumerable<CraftTarget> others)
    {
        var names = others.Select(t => t.Family.Name).ToList();
        return names.Count == 0 ? "" : $"Auch gut, dann die Ziele tauschen: {string.Join("; ", names)}";
    }

    private static string Line(string text) => text.Length == 0 ? "" : $"\n{text}";

    private static string Describe(CraftTarget t) => $"{Side(t)} {t.Text}{(t.MinTier > 0 ? " oder besser" : "")}";

    private static string Side(CraftTarget t) => t.IsPrefix ? "Präfix" : "Suffix";

    private static string Sides(CraftTarget t) => t.IsPrefix ? "Präfixe" : "Suffixe";

    private static string Omen(CraftTarget t) => t.IsPrefix ? "Sinistral" : "Dextral";

    private static string Bone(ModPool pool, CraftTarget target)
    {
        // Für Juwelen gibt es nur eine Sorte.
        if (pool.IsJewel) return "Preserved Cranium";
        var kind = pool.Class switch
        {
            "Amulets" or "Rings" or "Belts" => "Collarbone",
            "Body Armours" or "Helmets" or "Gloves" or "Boots" or "Tower Shields" or "Targes" or "Crest Shields" or "Bucklers" or "Foci" => "Rib",
            _ => "Jawbone",
        };
        return $"{(target.Level >= 40 ? "Ancient" : "Preserved")} {kind}";
    }
}
