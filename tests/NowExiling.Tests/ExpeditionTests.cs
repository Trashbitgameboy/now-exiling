using NowExiling;
using Xunit;

public class ExpeditionTests
{
    private static readonly ExpeditionRules Rules = new(5, 150, 40);

    private static Mark At(MarkKind kind, double x, double y) => new(kind, new(x, y));

    private static double Distance(MapPoint a, MapPoint b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow((a.Y - b.Y) * ExpeditionPlanner.Tilt, 2));

    [Fact]
    public void Needs_a_detonator() => Assert.Null(ExpeditionPlanner.Plan([At(MarkKind.Monster, 0, 0)], Rules));

    [Fact]
    public void Without_targets_no_charges() =>
        Assert.Empty(ExpeditionPlanner.Plan([At(MarkKind.Detonator, 0, 0)], Rules)!.Charges);

    [Fact]
    public void One_charge_hits_two_close_targets()
    {
        var route = ExpeditionPlanner.Plan(
            [At(MarkKind.Detonator, 0, 0), At(MarkKind.Monster, 100, -30), At(MarkKind.Monster, 100, 30)], Rules)!;
        Assert.Single(route.Charges);
        Assert.Equal(2, route.Hit.Count);
    }

    [Fact]
    public void Bridges_gaps_longer_than_the_reach()
    {
        var route = ExpeditionPlanner.Plan([At(MarkKind.Detonator, 0, 0), At(MarkKind.Chest, 480, 0)], Rules)!;
        Assert.Single(route.Hit);
        Assert.Equal(3, route.Charges.Count);
    }

    [Fact]
    public void Unreachable_target_gives_no_route() => Assert.Empty(
        ExpeditionPlanner.Plan([At(MarkKind.Detonator, 0, 0), At(MarkKind.Chest, 2000, 0)], Rules)!.Charges);

    [Fact]
    public void Remnant_comes_before_monsters()
    {
        var remnant = At(MarkKind.Remnant, -100, 0);
        var route = ExpeditionPlanner.Plan(
            [At(MarkKind.Detonator, 0, 0), At(MarkKind.Monster, 100, 0), At(MarkKind.Monster, 200, 0), remnant], Rules)!;
        Assert.Equal(3, route.Hit.Count);
        Assert.True(Distance(route.Charges[0], remnant.At) <= Rules.Blast);
    }

    [Fact]
    public void Avoided_remnant_is_never_hit()
    {
        var bad = At(MarkKind.Avoid, 100, 0);
        var route = ExpeditionPlanner.Plan(
            [At(MarkKind.Detonator, 0, 0), bad, At(MarkKind.Monster, 130, 0), At(MarkKind.Monster, 200, 0)], Rules)!;
        Assert.DoesNotContain(bad, route.Hit);
        Assert.Equal(2, route.Hit.Count);
    }

    [Fact]
    public void Large_map_respects_the_rules_and_beats_the_nearest_neighbour()
    {
        for (var seed = 1; seed <= 5; seed++)
        {
            var random = new Random(seed);
            var marks = new List<Mark> { At(MarkKind.Detonator, 500, 350) };
            for (var i = 0; i < 40; i++)
                marks.Add(At((MarkKind)(1 + i % 4), random.Next(1000), random.Next(700)));
            var rules = Rules with { Charges = 15 };
            var route = ExpeditionPlanner.Plan(marks, rules)!;

            Assert.InRange(route.Charges.Count, 1, 15);
            var from = marks[0].At;
            foreach (var charge in route.Charges)
            {
                Assert.True(Distance(from, charge) <= rules.Reach + 1e-6);
                from = charge;
            }
            var hit = marks.Skip(1).Where(m => route.Charges.Any(c => Distance(c, m.At) <= rules.Blast + 1e-6)).ToHashSet();
            Assert.True(hit.SetEquals(route.Hit));
            Assert.DoesNotContain(route.Hit, m => m.Kind == MarkKind.Avoid);
            Assert.True(route.Hit.Count > NearestNeighbour(marks, rules));
        }
    }

    /// <summary>Einfaches Vorgehen zum Vergleich: immer zum nächsten erreichbaren Ziel.</summary>
    private static int NearestNeighbour(List<Mark> marks, ExpeditionRules rules)
    {
        var open = marks.Where(m => m.Kind is not (MarkKind.Detonator or MarkKind.Avoid)).ToList();
        var (at, total) = (marks[0].At, open.Count);
        for (var i = 0; i < rules.Charges && open.Count > 0; i++)
        {
            var next = open.MinBy(m => Distance(at, m.At))!.At;
            if (Distance(at, next) > rules.Reach) break;
            at = next;
            open.RemoveAll(m => Distance(at, m.At) <= rules.Blast);
        }
        return total - open.Count;
    }

    private static readonly Mark[] Field =
    [
        At(MarkKind.Detonator, 0, 0), At(MarkKind.Monster, 140, 0), At(MarkKind.Monster, 280, 0),
        At(MarkKind.Chest, 420, 0), At(MarkKind.Chest, 140, 100),
    ];

    private static Mark[] Seen(double dx, double dy, params MapPoint[] placed) =>
        Field.Concat(placed.Select(p => new Mark(MarkKind.Placed, p)))
            .Select(m => m with { At = new(m.At.X + dx, m.At.Y + dy) }).ToArray();

    [Fact]
    public void Placed_charges_are_continued()
    {
        var route = ExpeditionPlanner.Plan([.. Field, At(MarkKind.Placed, 140, 0)], Rules with { Charges = 3 })!;
        Assert.Equal(2, route.Charges.Count);
        Assert.Contains(Field[1], route.Hit);
        Assert.True(Distance(new(140, 0), route.Charges[0]) <= Rules.Reach);
    }

    [Fact]
    public void Tracker_follows_the_map_and_counts_placed_charges()
    {
        var tracker = new RouteTracker(Field, Rules, 10);
        var steps = tracker.Steps;
        Assert.Equal(TrackResult.Unchanged, tracker.Update(Seen(30, -20)));
        Assert.Equal(new(30, -20), tracker.Shift);
        Assert.Equal(TrackResult.Progress, tracker.Update(Seen(-50, 10, steps[0], steps[1])));
        Assert.Equal(new(-50, 10), tracker.Shift);
        Assert.Equal(2, tracker.Done);
        Assert.Equal(steps, tracker.Steps);
        tracker.Advance();
        Assert.Equal(3, tracker.Done);
    }

    [Fact]
    public void Tracker_replans_after_a_deviation()
    {
        var tracker = new RouteTracker(Field, Rules, 10);
        var wrong = new MapPoint(-100, 40);
        Assert.Equal(TrackResult.Replanned, tracker.Update(Seen(0, 0, wrong)));
        Assert.Equal((wrong, 1), (tracker.Steps[0], tracker.Done));
        Assert.True(tracker.Steps.Count is > 1 and <= 5);
    }

    [Fact]
    public void Replanning_keeps_the_order_of_placed_charges()
    {
        var tracker = new RouteTracker(Field, Rules, 10);
        var first = tracker.Steps[0];
        tracker.Update(Seen(0, 0, first));
        // Liegt näher am Zünder als die erste Ladung, wurde aber danach gelegt.
        var second = new MapPoint(first.X * 0.4, first.Y * 0.4 + 30);
        Assert.Equal(TrackResult.Replanned, tracker.Update(Seen(0, 0, first, second)));
        Assert.Equal([first, second], tracker.Steps.Take(2));
        Assert.Equal(2, tracker.Done);
    }

    [Fact]
    public void Tracker_ignores_false_hits_far_away()
    {
        var tracker = new RouteTracker(Field, Rules, 10);
        Assert.Equal(TrackResult.Unchanged, tracker.Update(Seen(0, 0, new MapPoint(900, 900))));
    }

    [Fact]
    public void Tracker_reports_a_missing_map()
    {
        var tracker = new RouteTracker(Field, Rules, 10);
        Assert.Equal(TrackResult.MapNotFound, tracker.Update([At(MarkKind.Monster, 77, 13)]));
        Assert.Equal(0, tracker.Done);
    }

    private static PixelImage Picture(params (int X, int Y)[] icons)
    {
        var random = new Random(1);
        var pixels = new int[400 * 300];
        // Unruhiger, dunkler Hintergrund wie hinter der halb durchsichtigen Karte.
        for (var i = 0; i < pixels.Length; i++) pixels[i] = random.Next(60) << 16 | random.Next(60) << 8 | random.Next(60);
        foreach (var (x, y) in icons)
            for (var dy = -8; dy <= 8; dy++)
                for (var dx = -8; dx <= 8; dx++)
                    if (Math.Abs(dx) + Math.Abs(dy) <= 9)
                        pixels[(y + dy) * 400 + x + dx] = dx > dy ? 0xE04030 : 0xF0E0C0;
        return new(400, 300, pixels);
    }

    [Fact]
    public void Finds_all_equal_symbols()
    {
        var picture = Picture((50, 60), (200, 150), (333, 222));
        var symbol = SymbolFinder.Cut(picture, MarkKind.Monster, 50, 60, 8)!;
        var found = SymbolFinder.Find(picture, symbol)!;
        Assert.Equal([new(50, 60), new(200, 150), new(333, 222)], found.OrderBy(p => p.X));
    }

    [Fact]
    public void Background_is_not_a_symbol()
    {
        var picture = Picture((50, 60));
        Assert.Null(SymbolFinder.Find(picture, SymbolFinder.Cut(picture, MarkKind.Chest, 250, 200, 8)!));
    }

    [Fact]
    public void No_symbol_at_the_edge() => Assert.Null(SymbolFinder.Cut(Picture(), MarkKind.Chest, 3, 100, 8));

    [Fact]
    public void Symbols_survive_saving()
    {
        var symbol = SymbolFinder.Cut(Picture((50, 60)), MarkKind.Monster, 50, 60, 8)!;
        var settings = new ExpeditionSettings { Symbols = [symbol] };
        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        var loaded = System.Text.Json.JsonSerializer.Deserialize<ExpeditionSettings>(json)!.Symbols.Single();
        Assert.Equal(symbol.Rgb, loaded.Rgb);
        Assert.Equal(symbol.Radius, loaded.Radius);
    }
}
