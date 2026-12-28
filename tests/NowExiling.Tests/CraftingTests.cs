using NowExiling;
using Xunit;

public class CraftingTests
{
    private static readonly CraftingData Data = CraftingData.Load();

    private static string Item(string name, int level, string rarity = "Normal", string extra = "") =>
        $"Item Class: Test\r\nRarity: {rarity}\r\n{name}\r\n--------\r\nItem Level: {level}\r\n{extra}";

    private static CraftItem Parsed(string name, int level) => Data.Parse(Item(name, level)).Item!;

    private static CraftTarget Target(CraftItem item, string name, int tier = 0)
    {
        var prefix = item.Pool.Prefixes.Find(f => f.Name == name);
        return new(prefix ?? item.Pool.Suffixes.Single(f => f.Name == name), prefix is not null, tier);
    }

    [Theory]
    [InlineData("Vaal Cuirass")]
    [InlineData("Superior Vaal Cuirass")]
    public void Reads_base_and_item_level(string name)
    {
        var item = Parsed(name, 80);
        Assert.Equal(("Vaal Cuirass", 80, "Body Armours"), (item.Base, item.Level, item.Pool.Class));
    }

    [Theory]
    [InlineData("hallo", "Kein Item")]
    [InlineData("Gegenstandsklasse: Ringe\r\nSeltenheit: Normal", "englischer")]
    public void Rejects_other_text(string text, string reason) => Assert.Contains(reason, Data.Parse(text).Error);

    [Fact]
    public void Rejects_items_that_cannot_be_planned()
    {
        Assert.Contains("weiße", Data.Parse(Item("Vaal Cuirass", 80, "Rare")).Error);
        Assert.Contains("korrumpiert", Data.Parse(Item("Vaal Cuirass", 80, extra: "--------\r\nCorrupted")).Error);
        Assert.Contains("nicht dabei", Data.Parse(Item("Superior Unsinn", 80)).Error);
        Assert.Contains("nicht dabei", Data.Parse(Item("Unsinn", 80)).Error);
    }

    [Fact]
    public void Item_level_hides_higher_tiers()
    {
        Assert.Equal("+(225-250) to maximum Life", Target(Parsed("Vaal Cuirass", 80), "+# to maximum Life").Text);
        Assert.Equal("+(200-224) to maximum Life", Target(Parsed("Vaal Cuirass", 79), "+# to maximum Life").Text);
    }

    [Fact]
    public void Essence_is_dropped_when_item_level_is_too_low()
    {
        Assert.Equal("Greater Essence of the Body", Target(Parsed("Vaal Cuirass", 54), "+# to maximum Life").Family.Essence);
        Assert.Null(Target(Parsed("Vaal Cuirass", 53), "+# to maximum Life").Family.Essence);
    }

    [Fact]
    public void Plans_full_item_with_one_essence()
    {
        var item = Parsed("Vaal Cuirass", 82);
        var steps = CraftingPlanner.Plan(item,
        [
            Target(item, "+# to maximum Life", 5), Target(item, "+# to Spirit"), Target(item, "#% increased Armour", 2),
            Target(item, "+#% to Fire Resistance", 2), Target(item, "+#% to Cold Resistance"), Target(item, "+#% to Chaos Resistance", 1),
        ]);
        Assert.Equal(
        [
            "Perfect Orb of Transmutation", "Perfect Orb of Augmentation", "Greater Essence of Insulation",
            "Perfect Exalted Orb", "Fracturing Orb", "Perfect Exalted Orb", "Ancient Rib",
        ], steps.Select(s => s.Currency));
        Assert.Equal(["Omen of Dextral Exaltation", "Omen of Sinistral Exaltation", "Omen of Sinistral Necromancy"], steps.SelectMany(s => s.Omens));
        Assert.True(steps.Single(s => s.Currency == "Fracturing Orb").Optional);
    }

    [Fact]
    public void Perfect_essence_replaces_a_sacrificed_stat_on_its_side()
    {
        var item = Parsed("Vaal Cuirass", 82);
        CraftTarget[] targets = [Target(item, "#% increased maximum Life"), Target(item, "+# to Spirit"), Target(item, "+#% to Fire Resistance", 2),
            Target(item, "+#% to Cold Resistance", 2)];
        Assert.Null(CraftingPlanner.Check(item, targets));
        var steps = CraftingPlanner.Plan(item, targets);
        Assert.Equal(
        [
            "Greater Orb of Transmutation", "Orb of Augmentation", "Perfect Regal Orb", "Perfect Essence of the Body", "Ancient Rib",
        ], steps.Select(s => s.Currency));
        Assert.Equal("Suffix +(31-35)% to Fire Resistance oder besser", steps[0].Goal);
        Assert.Equal(["Omen of Sinistral Crystallisation"], steps[3].Omens);
    }

    [Fact]
    public void Only_one_perfect_essence_fits()
    {
        var item = Parsed("Vaal Cuirass", 82);
        Assert.Contains("Perfekten Essenz", CraftingPlanner.Check(item,
            [Target(item, "#% increased maximum Life"), Target(item, "Hits against you have #% reduced Critical Damage Bonus")]));
    }

    [Fact]
    public void Jewels_have_two_stats_per_side_and_their_own_bone()
    {
        var jewel = Parsed("Ruby", 82);
        Assert.Equal(2, jewel.Pool.MaxPerSide);
        CraftTarget Prefix(int i) => new(jewel.Pool.Prefixes[i], true, 0);
        Assert.NotNull(CraftingPlanner.Check(jewel, [Prefix(0), Prefix(1), Prefix(2)]));
        var steps = CraftingPlanner.Plan(jewel, [Prefix(0), Prefix(3), new(jewel.Pool.Suffixes[0], false, 0), new(jewel.Pool.Suffixes[1], false, 0)]);
        Assert.Equal(["Orb of Transmutation", "Orb of Augmentation", "Regal Orb", "Preserved Cranium"],
            steps.SkipLast(1).Select(s => s.Currency));
        Assert.StartsWith("Refined ", steps[^1].Currency);
    }

    [Fact]
    public void Legacy_omens_only_on_request()
    {
        var item = Parsed("Vaal Cuirass", 82);
        CraftTarget[] targets = [Target(item, "+# to Spirit"), Target(item, "+#% to Fire Resistance"), Target(item, "+#% to Cold Resistance")];
        bool Legacy(CraftStep s) => s.Omens.Any(o => o.Contains("Coronation") || o.Contains("Alchemy"));
        Assert.DoesNotContain(CraftingPlanner.Plan(item, targets), Legacy);
        Assert.Equal(["Omen of Dextral Coronation", "Omen of Dextral Alchemy"],
            CraftingPlanner.Plan(item, targets, true).Where(Legacy).SelectMany(s => s.Omens));
    }

    [Fact]
    public void Essence_below_wanted_tier_is_not_used()
    {
        var item = Parsed("Vaal Cuirass", 82);
        Assert.Equal(["Perfect Orb of Transmutation"],
            CraftingPlanner.Plan(item, [Target(item, "+# to maximum Life")]).Select(s => s.Currency));
        Assert.Equal(["Orb of Transmutation", "Greater Essence of the Body"],
            CraftingPlanner.Plan(item, [Target(item, "+# to maximum Life", 5)]).Select(s => s.Currency));
    }

    [Fact]
    public void Jewellery_combines_catalyst_with_side_omen()
    {
        var ring = Parsed("Sapphire Ring", 82);
        var steps = CraftingPlanner.Plan(ring,
        [
            Target(ring, "+# to maximum Life"), Target(ring, "+# to maximum Mana"), Target(ring, "+# to Accuracy Rating"),
            Target(ring, "+#% to Fire Resistance"), Target(ring, "+#% to Chaos Resistance"),
        ]);
        var exalt = Assert.Single(steps, s => s.Currency.Contains("Exalted Orb"));
        Assert.Equal(["Omen of Sinistral Exaltation", "Omen of Catalysing Exaltation"], exalt.Omens);
        Assert.Contains("Reaver Catalyst", exalt.Note);
        Assert.Equal("Xoph's Catalyst", steps[^1].Currency);
    }

    [Fact]
    public void Armour_never_uses_catalysts()
    {
        var item = Parsed("Vaal Cuirass", 82);
        var steps = CraftingPlanner.Plan(item, [.. item.Pool.Suffixes.Take(3).Select(f => new CraftTarget(f, false, 0))]);
        Assert.DoesNotContain(steps, s => (s.Currency + s.Note + string.Concat(s.Omens)).Contains("Cataly"));
    }

    [Fact]
    public void Low_tiers_do_not_need_greater_orbs()
    {
        var item = Parsed("Vaal Cuirass", 82);
        var spirit = Target(item, "+# to Spirit");
        var easy = spirit with { MinTier = spirit.Family.Tiers.Count - 1 };
        Assert.Equal("Orb of Transmutation", CraftingPlanner.Plan(item, [easy])[0].Currency);
    }

    [Fact]
    public void Same_group_and_blocked_elements_conflict()
    {
        var wand = Parsed("Attuned Wand", 82);
        CraftTarget Skill(string kind) => Target(wand, $"+# to Level of all {kind}Spell Skills");
        Assert.NotNull(CraftingPlanner.Check(wand, [Skill(""), Skill("Fire ")]));
        Assert.NotNull(CraftingPlanner.Check(wand, [Skill("Fire "), Target(wand, "#% increased Freeze Buildup")]));
        Assert.Null(CraftingPlanner.Check(wand, [Skill("Cold "), Target(wand, "#% increased Freeze Buildup")]));
    }

    /// <summary>Jede Basis und jeder Stat muss einen Plan ergeben, der den Stat auch nennt.</summary>
    [Fact]
    public void Every_stat_on_every_base_has_a_plan()
    {
        foreach (var name in Data.Bases.GroupBy(b => b.Value).Select(g => g.First().Key))
        {
            var item = Parsed(name, 82);
            foreach (var (family, isPrefix) in item.Pool.Prefixes.Select(f => (f, true)).Concat(item.Pool.Suffixes.Select(f => (f, false))))
                for (var tier = 0; tier < family.Tiers.Count; tier++)
                {
                    var target = new CraftTarget(family, isPrefix, tier);
                    var plan = CraftingPlanner.Plan(item, [target]);
                    var best = family.Essence is not null && family.EssenceTier <= tier ? family.Tiers[family.EssenceTier].Text : target.Text;
                    Assert.Contains(plan, s => s.Goal.Contains(best));
                }
        }
    }
}
