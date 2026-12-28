using System.Diagnostics;

namespace NowExiling;

/// <summary>Gewünschter Stat. MinTier ist die schlechteste Stufe, die noch reicht (0 ist die beste).</summary>
public record CraftTarget(ModFamily Family, bool IsPrefix, int MinTier)
{
    public int Level => Family.Tiers[MinTier].Level;
    public string Text => Family.Tiers[MinTier].Text;
}

/// <summary>Was ein vorhandener Stat für den Plan bedeutet.</summary>
public enum ModVerdict
{
    Wanted,
    /// <summary>Belegt einen Platz, den kein gewünschter Stat braucht.</summary>
    Placeholder,
    InTheWay,
}

/// <summary>Ein Schritt: was benutzt wird, welche Omen dabei aktiv sind, was herauskommen soll und was bei einem Fehlversuch hilft.</summary>
public record CraftStep(string Currency, string Goal, string Note = "", string OnMiss = "", bool Optional = false, params string[] Omens)
{
    /// <summary>Katalysator, mit dem vorher die Qualität aufgefüllt wird.</summary>
    public string? Catalyst { get; init; }
}

/// <summary>
/// Leitet die Reihenfolge aus den Spielregeln ab: schwere Stats zuerst, solange ein Fehlversuch nur ein weißes Item kostet,
/// dann die Essenz mit ihrem garantierten Stat, dann die freien Plätze. Der Plan beginnt bei dem, was schon auf dem Item liegt,
/// und nimmt für jeden Schritt an, dass er gelingt. Chancen und Preise kennt er nicht.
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

    /// <summary>Ordnet jeden Stat auf dem Item ein.</summary>
    public static List<(ItemMod Mod, ModVerdict Verdict)> Judge(CraftItem item, IReadOnlyList<CraftTarget> targets) =>
        new Run(item, targets, false).Judge();

    /// <param name="legacyOmens">Auch Omen für Regal Orb und Orb of Alchemy vorschlagen, die wohl nicht mehr zu bekommen sind.</param>
    public static List<CraftStep> Plan(CraftItem item, IReadOnlyList<CraftTarget> targets, bool legacyOmens = false) =>
        targets.Count == 0 ? [] : new Run(item, targets, legacyOmens).Plan();

    /// <summary>Spielt den Plan Schritt für Schritt durch.</summary>
    private sealed class Run(CraftItem item, IReadOnlyList<CraftTarget> targets, bool legacyOmens)
    {
        private readonly int _max = item.Pool.MaxPerSide;
        private readonly List<CraftStep> _steps = [];
        private readonly List<ItemMod> _mods = [.. item.Mods];
        private CraftRarity _rarity = item.Rarity;
        private bool _fractureOffered;

        /// <summary>Was noch fehlt, schwere Stats zuerst: Am Anfang ist ein Fehlversuch am billigsten.</summary>
        private List<CraftTarget> Open() => [.. targets.Where(t => !_mods.Exists(m => m.Fits(t))).OrderByDescending(t => t.Level)];

        private int Count(bool isPrefix) => _mods.Count(m => m.IsPrefix == isPrefix);

        public List<(ItemMod Mod, ModVerdict Verdict)> Judge()
        {
            var open = Open();
            var perfect = open.Find(t => t.Family.Perfect);
            var result = new List<(ItemMod, ModVerdict)>();
            foreach (var side in _mods.GroupBy(m => m.IsPrefix))
            {
                // Eine Perfekte Essenz opfert einen Stat ihrer Seite, deshalb darf dort einer mehr liegen.
                var room = _max - targets.Count(t => t.IsPrefix == side.Key);
                var spare = room + (perfect?.IsPrefix == side.Key ? 1 : 0);
                var junk = side.Where(m => !targets.Any(m.Fits)).ToList();
                var blocking = junk.Where(m => open.Exists(t => m.Family?.ConflictsWith(t.Family) == true) || perfect is not null && m.Crafted).ToList();
                var free = junk.Except(blocking).ToList();
                // Bei zu vielen zuerst die weglassen, die sich gezielt oder leicht entfernen lassen.
                var tooMany = Math.Max(0, free.Count - spare);
                var remove = free.OrderBy(m => m.Fractured).ThenBy(m => m.Level).Take(tooMany)
                    // Gesperrte Stats kann die Essenz nicht opfern.
                    .Concat(free.Where(m => m.Fractured).Skip(room)).ToList();
                result.AddRange(side.Select(m => (m, !junk.Contains(m) ? ModVerdict.Wanted
                    : blocking.Contains(m) || remove.Contains(m) ? ModVerdict.InTheWay : ModVerdict.Placeholder)));
            }
            return result;
        }

        public List<CraftStep> Plan()
        {
            // Jeder Schritt füllt einen Platz oder macht einen frei, die Grenze schützt nur vor einem Denkfehler.
            for (var i = 0; i < 40 && Next(); i++)
                Debug.Assert(Count(true) <= _max && Count(false) <= _max, "Zu viele Stats auf einer Seite");

            // Erst am Ende, weil Omen of Catalysing Exaltation die Qualität verbraucht.
            if ((item.Quality < 20 || _steps.Count > 0) && targets.OrderByDescending(t => t.Level).Select(t => (Target: t, Catalyst: Catalyst(t, item.Pool)))
                    .FirstOrDefault(x => x.Catalyst is not null) is { Catalyst: not null } finish)
                _steps.Add(new(finish.Catalyst, "Qualität auffüllen",
                    $"Verstärkt {finish.Target.Family.Name} und alle Stats der gleichen Art. Ein anderer Katalysator ersetzt die Qualität.") { Catalyst = finish.Catalyst });

            if (legacyOmens && item.Rarity == CraftRarity.Normal && Alchemy(targets, targets.FirstOrDefault(UsesEssence), _steps.Count) is { } alchemy)
                _steps.Add(alchemy);
            return _steps;
        }

        /// <summary>Greater Essenz, die mindestens die gewünschte Stufe gibt.</summary>
        private static bool UsesEssence(CraftTarget t) => !t.Family.Perfect && t.Family.Essence is not null && t.Family.EssenceTier <= t.MinTier;

        private void Hit(CraftTarget t, int? tier = null, bool crafted = false, bool desecrated = false)
        {
            var got = t.Family.Tiers[tier ?? t.MinTier];
            _mods.Add(new(t.Family, t.IsPrefix, got.Level, got.Text, Crafted: crafted, Desecrated: desecrated));
        }

        /// <summary>Ein Stat, dessen Art egal ist.</summary>
        private void Any(bool isPrefix) => _mods.Add(new(null, isPrefix, 0, "beliebiger Stat"));

        private bool StartOver(string goal, string note = "")
        {
            _steps.Add(new("Neues weißes Item", goal, note));
            _mods.Clear();
            _rarity = CraftRarity.Normal;
            return true;
        }

        private bool Next()
        {
            var open = Open();
            if (open.Count == 0) return false;
            if (_mods.Find(m => m.Hidden) is { } hidden) return Reveal(hidden, open);

            var inTheWay = Judge().Where(j => j.Verdict == ModVerdict.InTheWay).Select(j => j.Mod).ToList();
            if (inTheWay.Count > 0) return Remove(inTheWay, open);
            return _rarity == CraftRarity.Rare ? NextRare(open) : NextEarly(open);
        }

        private bool Reveal(ItemMod hidden, List<CraftTarget> open)
        {
            _mods.Remove(hidden);
            var choices = open.Where(t => t.IsPrefix == hidden.IsPrefix && !t.Family.Perfect).ToList();
            _steps.Add(new("Well of Souls", "Den verborgenen Stat aufdecken und einen von dreien wählen",
                choices.Count == 0 ? "" : $"Gesucht: {string.Join("; ", choices.Select(t => t.Text + (t.MinTier > 0 ? " oder besser" : "")))}",
                AfterBone));
            if (choices.Count > 0) Hit(choices[0], desecrated: true); else Any(hidden.IsPrefix);
            return true;
        }

        private const string AfterBone = "Omen of Abyssal Echoes vor dem Aufdecken erlaubt, die drei einmal neu zu würfeln. Danach entfernt Omen of Light mit "
            + "Orb of Annulment nur diesen Stat, und du versuchst es noch einmal.";

        /// <summary>Macht Platz für einen gewünschten Stat.</summary>
        private bool Remove(List<ItemMod> inTheWay, List<CraftTarget> open)
        {
            var loose = _mods.Where(m => !m.Fractured).ToList();
            if (inTheWay.Find(m => m.Fractured) is { } locked)
                return StartOver($"{locked.Text} ist gesperrt und nimmt einem gewünschten Stat den Platz");
            var hits = _mods.Count(m => targets.Any(m.Fits));
            if (hits == 0) return StartOver("Auf diesem Item liegt noch nichts Gewünschtes, und es ist Platz im Weg");

            int OnSide(ItemMod m) => loose.Count(x => x.IsPrefix == m.IsPrefix);
            bool Lowest(ItemMod m) => m.Family is not null && loose.All(x => x == m || x.Family is not null && x.Level > m.Level);

            if (_rarity == CraftRarity.Magic)
            {
                _steps.Add(new("Orb of Annulment", $"Entfernt hoffentlich {inTheWay[0].Text}",
                    "Chance 1 zu 2. Hat der andere Stat wenig gekostet, ist ein neues weißes Item billiger.", "Neues weißes Item nehmen."));
                _mods.Remove(inTheWay[0]);
                return true;
            }

            // Zuerst, was sich gezielt entfernen lässt.
            var junk = inTheWay.OrderBy(m => OnSide(m) == 1 ? 0 : m.Desecrated ? 1 : Lowest(m) ? 2 : 3).First();
            var side = Omen(junk.IsPrefix);
            if (OnSide(junk) > 1 && !junk.Desecrated && Lowest(junk) && open.Find(t => t.IsPrefix == junk.IsPrefix && !t.Family.Perfect) is { } wanted)
            {
                var chaos = Orb("Chaos Orb", wanted, 35, 50);
                _steps.Add(new(chaos, $"Ersetzt gezielt {junk.Text}",
                    Lines($"Der Stat hat das niedrigste Level auf dem Item, deshalb trifft das Omen genau ihn. Mit Glück kommt gleich {wanted.Text}.",
                        Cheaper(chaos), Restart),
                    "Der neue Stat ist zufällig. Item wieder kopieren, dann rechnet der Plan neu.", Omens: "Omen of Whittling"));
                _mods.Remove(junk);
                Hit(wanted);
                return true;
            }
            var (omen, chance) = OnSide(junk) == 1 ? ($"Omen of {side} Annulment", $"Garantiert, es ist das einzige lösbare {Side(junk.IsPrefix)}.")
                : junk.Desecrated ? ("Omen of Light", "Garantiert, das Omen entfernt nur den Stat vom Knochen.")
                : ($"Omen of {side} Annulment", $"Chance {inTheWay.Count(m => m.IsPrefix == junk.IsPrefix)} zu {OnSide(junk)}, sonst geht ein anderes {Side(junk.IsPrefix)} verloren.");
            _steps.Add(new("Orb of Annulment", $"Entfernt {junk.Text}", Lines(chance, Restart),
                chance.StartsWith("Garantiert") ? "" : "Item wieder kopieren, dann rechnet der Plan neu.", Omens: omen));
            _mods.Remove(junk);
            return true;
        }

        private const string Restart = "Haben die guten Stats wenig gekostet, ist ein neues Item oft billiger.";

        private static string Cheaper(string orb) =>
            orb.StartsWith("Perfect ") ? $"Viel billiger: Greater {orb["Perfect ".Length..]} geht auch, trifft aber öfter eine zu niedrige Stufe." : "";

        /// <summary>Weißes oder magisches Item, höchstens ein Präfix und ein Suffix.</summary>
        private bool NextEarly(List<CraftTarget> open)
        {
            // Nur eine Essenz, weil ein Item nur einen hergestellten Stat tragen kann.
            var perfect = open.Find(t => t.Family.Perfect);
            var essence = perfect is null && !targets.Any(t => t.Family.Perfect) ? open.Find(UsesEssence) : null;
            // Vor einer Perfekten Essenz bleibt deren Seite frei, dort wird ein Stat geopfert.
            var random = open.Where(t => t != perfect && t != essence && t.IsPrefix != perfect?.IsPrefix).ToList();
            string[] Coronation(bool isPrefix) => legacyOmens ? [$"Omen of {Omen(isPrefix)} Coronation"] : [];

            if (_rarity == CraftRarity.Normal)
            {
                _rarity = CraftRarity.Magic;
                if (random.FirstOrDefault() is { } first)
                {
                    _steps.Add(new(Orb("Orb of Transmutation", first, 44, 70), Describe(first),
                        AlsoGood(open.Where(t => t != first && t != perfect && t != essence && (perfect is null || t.IsPrefix == first.IsPrefix))),
                        "Neues weißes Item nehmen. Oder den Stat mit Orb of Annulment entfernen und mit "
                        + $"{Orb("Orb of Augmentation", first, 44, 70)} weitermachen."));
                    Hit(first);
                    return true;
                }
                _steps.Add(new("Orb of Transmutation", "Macht das Item magisch, der Stat ist egal", OnMiss: essence is null ? ""
                    : $"Nur {essence.Family.Name} darf es nicht sein. Dann mit Orb of Annulment entfernen und Orb of Augmentation benutzen."));
                Any(perfect?.IsPrefix ?? !essence!.IsPrefix);
                return true;
            }

            if (_mods.Count < 2)
            {
                // Augmentation füllt immer die andere Seite.
                bool? free = _mods.Count == 0 ? null : !_mods[0].IsPrefix;
                if (random.Find(t => free is null || t.IsPrefix == free) is { } second)
                {
                    _steps.Add(new(Orb("Orb of Augmentation", second, 44, 70), Describe(second),
                        AlsoGood(open.Where(t => t != second && t != perfect && t != essence && t.IsPrefix == second.IsPrefix)),
                        "Orb of Annulment entfernt einen der beiden Stats, aber zufällig welchen. Oft ist ein neues Item billiger."));
                    Hit(second);
                    return true;
                }
                if (perfect is not null)
                {
                    _steps.Add(new("Orb of Augmentation", "Zweiter Stat, egal welcher", $"Ein {Side(perfect.IsPrefix)} wird später von der Perfekten Essenz ersetzt."));
                    Any(free ?? perfect.IsPrefix);
                    return true;
                }
            }

            // Nur bei wirklich kopierten Stats, denn vor einer Perfekten Essenz kommen absichtlich beliebige darauf.
            if (random.Count > 0 && _mods.TrueForAll(m => m.Family is not null && !targets.Any(m.Fits)))
                return StartOver("Auf dem Item liegt noch nichts Gewünschtes, neu anfangen ist hier am billigsten");

            _rarity = CraftRarity.Rare;
            if (essence is not null)
            {
                _steps.Add(new(essence.Family.Essence!, $"{Side(essence.IsPrefix)} {essence.Family.Tiers[essence.Family.EssenceTier].Text}",
                    "Garantiert. Das Item wird dabei selten."));
                Hit(essence, essence.Family.EssenceTier, true);
            }
            else if (random.FirstOrDefault() is { } third)
            {
                _steps.Add(new(Orb("Regal Orb", third, 35, 50), Describe(third), Lines("Das Item wird dabei selten.",
                        AlsoGood(random.Where(t => t != third && (!legacyOmens || t.IsPrefix == third.IsPrefix))), Blocked(legacyOmens ? third.IsPrefix : null)),
                    (perfect is null ? "" : $"Ein falsches {Side(perfect.IsPrefix)} stört hier nicht, die Perfekte Essenz opfert eines. Sonst: ") + Miss(third),
                    Omens: Coronation(third.IsPrefix)));
                Hit(third);
            }
            else
            {
                var side = perfect?.IsPrefix ?? open[0].IsPrefix;
                // Auf der anderen Seite ist kein Stat gewünscht, dort stört er nicht.
                _steps.Add(new("Regal Orb", "Macht das Item selten, der Stat ist egal", OnMiss: "Item wieder kopieren, dann rechnet der Plan neu.", Omens: Coronation(!side)));
                Any(!side);
            }
            return true;
        }

        private bool NextRare(List<CraftTarget> open)
        {
            if (open.Find(t => t.Family.Perfect) is { } perfect) return Perfect(perfect);

            // Sind nur gewünschte Stats drauf, trifft der Orb immer einen davon. Danach schützt er ihn beim Reparieren.
            if (_mods.Count >= FractureCount && open.Count > 1 && !_fractureOffered && !_mods.Exists(m => m.Fractured)
                && _mods.TrueForAll(m => !m.Desecrated && targets.Any(m.Fits)))
            {
                _fractureOffered = true;
                _steps.Add(new("Fracturing Orb", "Sperrt einen der Stats für immer",
                    "Nur benutzen, wenn alle gewollt sind, dann passt jeder Treffer. Der gesperrte Stat kann beim Reparieren nicht mehr verloren gehen. "
                    + "Nimmt der Orb das Item nicht an, den nächsten Schritt vorziehen.", Optional: true));
            }

            var next = open[0];
            // Ist die andere Seite voll, kann der neue Stat nur noch auf die richtige kommen.
            var otherFull = Count(!next.IsPrefix) >= _max;
            var full = otherFull ? $"Ohne Omen für die Seite: Alle {Sides(!next.IsPrefix)} sind belegt, der Stat kann nur ein {Side(next.IsPrefix)} werden." : "";

            // Der Knochen zum Schluss: Er geht nur einmal je Item, lässt aber zwischen drei Stats wählen.
            if (open.Count == 1 && !_mods.Exists(m => m.Desecrated))
            {
                _steps.Add(new(Bone(item.Pool, next), Describe(next), Lines(
                        "Fügt einen verborgenen Stat hinzu. Beim Well of Souls einen von dreien wählen. Was schon auf dem Item liegt, ist geblockt und wird nicht angeboten.",
                        full),
                    AfterBone, Omens: otherFull ? [] : [$"Omen of {Omen(next.IsPrefix)} Necromancy"]));
                Hit(next, desecrated: true);
                return true;
            }

            var catalyst = item.Pool.IsJewel ? null : Catalyst(next, item.Pool);
            var sameSide = open.Where(t => t != next && t.IsPrefix == next.IsPrefix).ToList();
            var orb = Orb("Exalted Orb", next, 35, 50);
            var harmless = open.Exists(t => t.IsPrefix != next.IsPrefix) ? 0 : _max - Count(!next.IsPrefix);
            _steps.Add(new(orb, Describe(next), Lines(
                    catalyst is null ? "" : $"Vorher mit {catalyst} die Qualität auffüllen. Das Omen verbraucht sie und macht passende Stats wahrscheinlicher.",
                    Cheaper(orb),
                    AlsoGood(sameSide),
                    full,
                    Blocked(next.IsPrefix),
                    harmless == 0 ? "" : $"Platzhalter: {(harmless == 1 ? $"Ein {Side(!next.IsPrefix)} ist" : $"{harmless} {Sides(!next.IsPrefix)} sind")} noch frei und nicht verplant. "
                        + $"Ohne das Omen für die Seite kann der Stat dort landen. Das stört nicht, und sobald alle {_max} belegt sind, brauchst du das Omen nicht mehr.",
                    sameSide.Count == 0 ? "" : $"Spart einen Orb: Omen of Greater Exaltation dazu fügt gleich zwei {Sides(next.IsPrefix)} hinzu."),
                Miss(next), Omens:
                [
                    .. otherFull ? Array.Empty<string>() : [$"Omen of {Omen(next.IsPrefix)} Exaltation"],
                    .. catalyst is null ? Array.Empty<string>() : ["Omen of Catalysing Exaltation"],
                ]) { Catalyst = catalyst });
            Hit(next);
            return true;
        }

        private bool Perfect(CraftTarget perfect)
        {
            var side = _mods.Where(m => m.IsPrefix == perfect.IsPrefix && !m.Fractured).ToList();
            if (side.Count == 0)
            {
                _steps.Add(new("Exalted Orb", $"Ein {Side(perfect.IsPrefix)}, egal welches", "Die Perfekte Essenz braucht eines, das sie ersetzen kann.",
                    Omens: $"Omen of {Omen(perfect.IsPrefix)} Exaltation"));
                Any(perfect.IsPrefix);
                return true;
            }
            var junk = side.Where(m => !targets.Any(m.Fits)).ToList();
            _steps.Add(new(perfect.Family.Essence!, $"{Side(perfect.IsPrefix)} {perfect.Text}",
                Lines($"Garantiert. Das Omen sorgt dafür, dass dafür nur ein {Side(perfect.IsPrefix)} verschwindet.",
                    junk.Count == side.Count ? "" : $"Achtung: Mit Chance {side.Count - junk.Count} zu {side.Count} trifft es ein gewünschtes."),
                $"Liegt noch kein {Side(perfect.IsPrefix)} auf dem Item, zuerst eines mit Exalted Orb und Omen of {Omen(perfect.IsPrefix)} Exaltation holen.",
                Omens: $"Omen of {Omen(perfect.IsPrefix)} Crystallisation"));
            _mods.Remove(junk.FirstOrDefault() ?? side[0]);
            Hit(perfect, crafted: true);
            return true;
        }

        /// <summary>Wie viele Stats nicht mehr kommen können, weil einer ihrer Art schon auf dem Item liegt.</summary>
        private string Blocked(bool? isPrefix)
        {
            var possible = (isPrefix == false ? [] : item.Pool.Prefixes).Concat(isPrefix == true ? [] : item.Pool.Suffixes).Where(f => !f.Perfect).ToList();
            var blocked = possible.Count(f => _mods.Exists(m => m.Family?.ConflictsWith(f) == true));
            var name = isPrefix is { } side ? Sides(side) : "Stats";
            return blocked == 0 ? "" : $"Geblockt: {blocked} von {possible.Count} {name} können nicht mehr kommen, weil einer ihrer Art schon da ist.";
        }

        private string Miss(CraftTarget target)
        {
            var spare = _max - targets.Count(t => t.IsPrefix == target.IsPrefix) - Judge().Count(j => j.Verdict == ModVerdict.Placeholder && j.Mod.IsPrefix == target.IsPrefix);
            const string copy = "Item wieder kopieren, dann zeigt der Plan, wie du den falschen Stat loswirst.";
            return spare <= 0 ? copy
                : $"Für {Sides(target.IsPrefix)} {(spare == 1 ? "ist ein Platz" : $"sind {spare} Plätze")} übrig, so lange einfach wiederholen. Danach: {copy}";
        }
    }

    /// <summary>Anderer Anfang: vier zufällige Stats auf einmal, davon möglichst viele auf der gewünschten Seite.</summary>
    private static CraftStep? Alchemy(IReadOnlyList<CraftTarget> targets, CraftTarget? essence, int count)
    {
        var side = targets.Where(t => !t.Family.Perfect).GroupBy(t => t.IsPrefix).MaxBy(g => g.Count())?.ToList();
        if (count < 3 || side is not { Count: > 1 }) return null;
        return new("Orb of Alchemy", $"Anderer Anfang: vier zufällige Stats, so viele {Sides(side[0].IsPrefix)} wie möglich",
            $"Ersetzt die ersten Schritte, bis das Item selten ist. Lohnt sich nur mit vielen billigen weißen Items. Weitermachen, wenn mindestens zwei Stats passen.{(
                essence is null ? "" : $" {essence.Family.Essence} geht dann nicht mehr, weil sie ein magisches Item braucht.")}",
            "Neues weißes Item nehmen.", Optional: true, Omens: $"Omen of {Omen(side[0].IsPrefix)} Alchemy");
    }

    /// <summary>Passender Katalysator, der auf dieser Seite die wenigsten anderen Stats begünstigt. Null, wenn keiner passt.</summary>
    private static string? Catalyst(CraftTarget target, ModPool pool) =>
        target.Family.Catalysts?.MinBy(c => (target.IsPrefix ? pool.Prefixes : pool.Suffixes).Count(f => f.Catalysts?.Contains(c) == true));

    /// <summary>
    /// Größte Variante, die keine gewünschte Stufe ausschließt. Greater und Perfect geben nur Stats ab einem Mindestlevel.
    /// </summary>
    private static string Orb(string name, CraftTarget target, int greater, int perfect) =>
        target.Level >= perfect ? $"Perfect {name}" : target.Level >= greater ? $"Greater {name}" : name;

    private static string AlsoGood(IEnumerable<CraftTarget> others)
    {
        var names = others.Select(t => t.Family.Name).ToList();
        return names.Count == 0 ? "" : $"Auch gut, dann die Ziele tauschen: {string.Join("; ", names)}";
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines.Where(l => l.Length > 0));

    private static string Describe(CraftTarget t) => $"{Side(t.IsPrefix)} {t.Text}{(t.MinTier > 0 ? " oder besser" : "")}";

    private static string Side(bool isPrefix) => isPrefix ? "Präfix" : "Suffix";

    private static string Sides(bool isPrefix) => isPrefix ? "Präfixe" : "Suffixe";

    private static string Omen(bool isPrefix) => isPrefix ? "Sinistral" : "Dextral";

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
