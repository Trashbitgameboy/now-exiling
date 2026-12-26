namespace NowExiling;

public enum TrackResult { MapNotFound, Unchanged, Progress, Replanned }

/// <summary>
/// Verfolgt eine Route über mehrere Aufnahmen. Alle Punkte gelten im Bild der Planung; <see cref="Shift"/> sagt,
/// wie weit die Karte seitdem gewandert ist, weil sie sich mit dem Charakter bewegt.
/// </summary>
public class RouteTracker
{
    private readonly List<Mark> _marks;
    private readonly ExpeditionRules _rules;
    private readonly double _tolerance;

    /// <summary>Alle Ladungen in Reihenfolge, die gelegten zuerst.</summary>
    public IReadOnlyList<MapPoint> Steps { get; private set; } = [];
    public int Done { get; private set; }
    public MapPoint Shift { get; private set; }
    public MapPoint Detonator { get; }
    public double Blast => _rules.Blast;

    public RouteTracker(IEnumerable<Mark> marks, ExpeditionRules rules, double symbolRadius)
    {
        (_rules, _tolerance) = (rules, symbolRadius);
        _marks = marks.Where(m => m.Kind != MarkKind.Placed).ToList();
        Detonator = _marks.First(m => m.Kind == MarkKind.Detonator).At;
        Replan(Chain(Detonator, marks.Where(m => m.Kind == MarkKind.Placed).Select(m => m.At)));
    }

    /// <summary>Von Hand gemeldet: Die nächste Ladung liegt.</summary>
    public void Advance() => Done = Math.Min(Done + 1, Steps.Count);

    /// <summary>Gleicht die Route mit den Symbolen einer neuen Aufnahme ab.</summary>
    public TrackResult Update(IReadOnlyList<Mark> seen)
    {
        if (FindShift(seen) is not { } shift) return TrackResult.MapNotFound;
        Shift = shift;
        var placed = seen.Where(m => m.Kind == MarkKind.Placed)
            .Select(m => new MapPoint(m.At.X - shift.X, m.At.Y - shift.Y)).ToList();
        bool Lies(MapPoint step) => placed.Any(p => ExpeditionPlanner.Distance(p, step) <= Snap);

        var before = Done;
        while (Done < Steps.Count && Lies(Steps[Done])) Done++;

        var known = Steps.Take(Done).ToList();
        var strays = placed.Where(p => !known.Any(k => ExpeditionPlanner.Distance(p, k) <= Snap)).ToList();
        // Nur was die Kette wirklich fortsetzt, ist eine Ladung. Alles andere ist falsch erkannt.
        var added = Chain(known.LastOrDefault(Detonator), strays);
        if (added.Count > 0)
        {
            Replan([.. known, .. added]);
            return TrackResult.Replanned;
        }
        return Done > before ? TrackResult.Progress : TrackResult.Unchanged;
    }

    private double Snap => Math.Max(_tolerance, _rules.Blast * 0.6);

    // Etwas Spielraum, weil Symbole nur ungefähr erkannt werden.
    private List<MapPoint> Chain(MapPoint start, IEnumerable<MapPoint> placed) =>
        ExpeditionPlanner.Chain(start, placed, _rules.Reach * 1.1);

    private void Replan(List<MapPoint> placed)
    {
        var route = ExpeditionPlanner.Plan([.. _marks, .. placed.Select(p => new Mark(MarkKind.Placed, p))], _rules)!;
        Steps = [.. placed, .. route.Charges];
        Done = placed.Count;
    }

    /// <summary>Die Verschiebung, bei der die meisten Symbole aufeinander liegen.</summary>
    private MapPoint? FindShift(IReadOnlyList<Mark> seen)
    {
        var fixedMarks = seen.Where(m => m.Kind != MarkKind.Placed).ToList();
        var (best, votes) = (new MapPoint(), 0);
        foreach (var mark in _marks)
            foreach (var other in fixedMarks.Where(m => m.Kind == mark.Kind))
            {
                var shift = new MapPoint(other.At.X - mark.At.X, other.At.Y - mark.At.Y);
                var count = _marks.Count(m => fixedMarks.Any(o => o.Kind == m.Kind
                    && Math.Abs(o.At.X - m.At.X - shift.X) <= 3 && Math.Abs(o.At.Y - m.At.Y - shift.Y) <= 3));
                if (count > votes || count == votes && Length(shift) < Length(best)) (best, votes) = (shift, count);
            }
        // Ein einzelnes passendes Symbol kann Zufall sein.
        return votes >= Math.Max(2, _marks.Count / 4) ? best : null;
    }

    private static double Length(MapPoint p) => Math.Abs(p.X) + Math.Abs(p.Y);
}
