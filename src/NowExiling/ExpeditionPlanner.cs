namespace NowExiling;

public enum MarkKind { Detonator, Monster, Chest, Remnant, Avoid, Placed }

public readonly record struct MapPoint(double X, double Y);

public record Mark(MarkKind Kind, MapPoint At);

/// <summary>Reichweite und Sprengradius in Bildpunkten, waagerecht gemessen.</summary>
public record ExpeditionRules(int Charges, double Reach, double Blast);

public record ExpeditionRoute(IReadOnlyList<MapPoint> Charges, IReadOnlySet<Mark> Hit);

/// <summary>
/// Sucht eine gute Kette von Sprengladungen. Jede Ladung liegt in Reichweite der vorherigen. Relikte
/// wirken auf alles, was mit ihnen oder danach gesprengt wird, darum zählt die Reihenfolge.
/// Schon gelegte Ladungen stehen in der Reihenfolge des Legens in der Liste, die Route setzt sie fort.
/// Es ist eine Strahlsuche: sehr gute, aber nicht beweisbar beste Ketten. Wände kennt sie nicht.
/// </summary>
public static class ExpeditionPlanner
{
    /// <summary>Die Karte ist gekippt: Senkrechte Bildpunkte zählen mehr als waagerechte.</summary>
    public const double Tilt = 1.25;

    public const int MaxTargets = 128;

    private const int BeamWidth = 250;
    private const int MaxCandidates = 4000;
    private const double RemnantValue = 0.1;
    private const double RemnantBonus = 0.25;
    private const double AvoidPenalty = 1000;
    // Kleiner Vorzug für mittige Treffer, damit ungenaues Legen verziehen wird.
    // Über alle Ziele zusammen bleibt er kleiner als jedes einzelne Ziel (RemnantValue).
    private const double CenterBonus = 0.0005;

    private record State(int At, UInt128 Hit, int Remnants, double Score, double Rank, State? Previous);

    public static ExpeditionRoute? Plan(IReadOnlyList<Mark> marks, ExpeditionRules rules)
    {
        if (marks.FirstOrDefault(m => m.Kind == MarkKind.Detonator) is not { } detonator) return null;
        // Wer mehr markiert, bekommt eine Route für die ersten 128 Ziele.
        var targets = marks.Where(m => m.Kind is not (MarkKind.Detonator or MarkKind.Placed)).Take(MaxTargets).ToArray();
        var goals = targets.Select(t => Flatten(t.At)).ToArray();
        var placed = marks.Where(m => m.Kind == MarkKind.Placed).Select(m => m.At).ToList();
        if (rules.Charges <= placed.Count || rules.Reach <= 0 || rules.Blast <= 0 || !targets.Any(t => t.Kind != MarkKind.Avoid))
            return new([], new HashSet<Mark>());

        var start = Flatten(placed.Count > 0 ? placed[^1] : detonator.At);
        var spots = Candidates(start, goals, targets, rules);
        var covers = spots.Select(s => Cover(s, goals, rules.Blast)).ToArray();
        var neighbours = new int[spots.Count][];

        var first = new State(0, 0, 0, 0, 0, null);
        foreach (var at in placed.Select(Flatten))
        {
            var cover = Cover(at, goals, rules.Blast);
            var (score, remnants) = Blow(at, goals, targets, cover & ~first.Hit, first, rules.Blast);
            first = first with { Hit = first.Hit | cover, Score = score, Remnants = remnants };
        }
        var beam = new List<State> { first };
        var best = beam[0];
        for (var left = rules.Charges - placed.Count - 1; left >= 0; left--)
        {
            var next = new Dictionary<(int, UInt128, int), State>();
            foreach (var state in beam)
            {
                neighbours[state.At] ??= Enumerable.Range(1, spots.Count - 1)
                    .Where(i => i != state.At && FlatDistance(spots[state.At], spots[i]) <= rules.Reach).ToArray();
                foreach (var spot in neighbours[state.At])
                {
                    var (score, remnants) = Blow(spots[spot], goals, targets, covers[spot] & ~state.Hit, state, rules.Blast);
                    var hit = state.Hit | covers[spot];
                    var key = (spot, hit, remnants);
                    if (next.TryGetValue(key, out var known) && known.Score >= score) continue;
                    var rank = score + Outlook(spots[spot], goals, targets, hit, remnants, left, rules);
                    next[key] = new(spot, hit, remnants, score, rank, state);
                }
            }
            beam = next.Values.OrderByDescending(s => s.Rank).Take(BeamWidth).ToList();
            // Nur echte Verbesserungen übernehmen, damit keine Ladung nutzlos in der Route steht.
            if (beam.MaxBy(s => s.Score) is { } top && top.Score > best.Score + CenterBonus * MaxTargets) best = top;
        }

        var charges = new List<MapPoint>();
        for (var s = best; s.Previous is not null; s = s.Previous)
            charges.Add(new(spots[s.At].X, spots[s.At].Y / Tilt));
        charges.Reverse();
        return new(charges, targets.Where((_, i) => Contains(best.Hit, i)).ToHashSet());
    }

    /// <summary>Entfernung auf der gekippten Karte.</summary>
    public static double Distance(MapPoint a, MapPoint b) => FlatDistance(Flatten(a), Flatten(b));

    /// <summary>Ordnet gelegte Ladungen vom Startpunkt aus, jeweils zur nächsten. Zu weit entfernte entfallen.</summary>
    public static List<MapPoint> Chain(MapPoint start, IEnumerable<MapPoint> placed, double reach)
    {
        var (open, chain, at) = (placed.ToList(), new List<MapPoint>(), start);
        while (open.Count > 0)
        {
            var next = open.MinBy(p => Distance(at, p));
            if (Distance(at, next) > reach) break;
            open.Remove(next);
            chain.Add(at = next);
        }
        return chain;
    }

    private static (double Score, int Remnants) Blow(MapPoint at, MapPoint[] goals, Mark[] targets,
        UInt128 fresh, State state, double blast)
    {
        var (score, remnants, loot) = (state.Score, state.Remnants, 0);
        for (var i = 0; fresh != 0; i++, fresh >>= 1)
        {
            if ((fresh & 1) == 0) continue;
            score += CenterBonus * (1 - FlatDistance(at, goals[i]) / blast);
            switch (targets[i].Kind)
            {
                case MarkKind.Remnant: remnants++; score += RemnantValue; break;
                case MarkKind.Avoid: score -= AvoidPenalty; break;
                default: loot++; break;
            }
        }
        return (score + loot * (1 + RemnantBonus * remnants), remnants);
    }

    /// <summary>Schätzt, was mit den übrigen Ladungen noch erreichbar ist; Nahes zählt mehr.</summary>
    private static double Outlook(MapPoint at, MapPoint[] goals, Mark[] targets, UInt128 hit, int remnants, int left,
        ExpeditionRules rules)
    {
        double sum = 0;
        for (var i = 0; i < goals.Length; i++)
        {
            if (targets[i].Kind == MarkKind.Avoid || Contains(hit, i)) continue;
            var steps = Math.Max(1, (FlatDistance(at, goals[i]) - rules.Blast) / rules.Reach);
            if (steps > left) continue;
            var value = targets[i].Kind == MarkKind.Remnant ? 1 : 1 + RemnantBonus * remnants;
            sum += 0.6 * value / steps;
        }
        return sum;
    }

    /// <summary>Platz 0 ist der Zünder, danach folgen mögliche Stellen für Ladungen.</summary>
    private static List<MapPoint> Candidates(MapPoint start, MapPoint[] goals, Mark[] targets, ExpeditionRules rules)
    {
        var spots = new List<MapPoint> { start };
        for (var i = 0; i < goals.Length; i++)
        {
            if (targets[i].Kind == MarkKind.Avoid) continue;
            spots.Add(goals[i]);
            // Zwischen zwei nahen Zielen trifft eine Ladung beide.
            for (var j = i + 1; j < goals.Length; j++)
                if (targets[j].Kind != MarkKind.Avoid && FlatDistance(goals[i], goals[j]) <= 2 * rules.Blast)
                    spots.Add(new((goals[i].X + goals[j].X) / 2, (goals[i].Y + goals[j].Y) / 2));
        }

        // Zu weiten Zielen führen Ladungen im vollen Abstand, sonst kostet der Weg eine mehr.
        foreach (var from in spots.Take(1).Concat(goals).ToArray())
            foreach (var to in goals.Where((_, i) => targets[i].Kind != MarkKind.Avoid)
                .Where(p => FlatDistance(from, p) > rules.Reach).OrderBy(p => FlatDistance(from, p)).Take(6))
            {
                var distance = FlatDistance(from, to);
                for (var d = rules.Reach * 0.999; d < distance && d <= rules.Reach * rules.Charges; d += rules.Reach * 0.999)
                    spots.Add(new(from.X + (to.X - from.X) * d / distance, from.Y + (to.Y - from.Y) * d / distance));
            }

        var all = goals.Append(start).ToArray();
        double left = all.Min(p => p.X), right = all.Max(p => p.X), top = all.Min(p => p.Y), bottom = all.Max(p => p.Y);
        var room = Math.Max(1, MaxCandidates - spots.Count);
        var step = Math.Max(rules.Blast / 2, Math.Sqrt((right - left + rules.Blast) * (bottom - top + rules.Blast) / room));
        for (var y = top; y <= bottom; y += step)
            for (var x = left; x <= right; x += step)
                spots.Add(new(x, y));
        return spots;
    }

    private static UInt128 Cover(MapPoint spot, MapPoint[] goals, double blast)
    {
        UInt128 cover = 0;
        for (var i = 0; i < goals.Length; i++)
            if (FlatDistance(spot, goals[i]) <= blast) cover |= UInt128.One << i;
        return cover;
    }

    private static bool Contains(UInt128 set, int i) => (set >> i & 1) != 0;

    private static MapPoint Flatten(MapPoint p) => new(p.X, p.Y * Tilt);

    private static double FlatDistance(MapPoint a, MapPoint b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
