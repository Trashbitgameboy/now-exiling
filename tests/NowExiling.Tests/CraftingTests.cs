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
            "Perfect Exalted Orb mit Omen of Dextral Exaltation", "Perfect Exalted Orb mit Omen of Sinistral Exaltation",
            "Ancient Rib mit Omen of Sinistral Necromancy",
        ], steps.Select(s => s.Currency));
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
        Assert.Contains("Omen of Sinistral Exaltation und Omen of Catalysing Exaltation", exalt.Currency);
        Assert.Contains("Reaver Catalyst", exalt.Action);
        Assert.Equal("Xoph's Catalyst", steps[^1].Currency);
    }

    [Fact]
    public void Armour_never_uses_catalysts()
    {
        var item = Parsed("Vaal Cuirass", 82);
        var steps = CraftingPlanner.Plan(item, [.. item.Pool.Suffixes.Take(3).Select(f => new CraftTarget(f, false, 0))]);
        Assert.DoesNotContain(steps, s => (s.Currency + s.Action).Contains("Cataly"));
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
        Assert.NotNull(CraftingPlanner.Check([Skill(""), Skill("Fire ")]));
        Assert.NotNull(CraftingPlanner.Check([Skill("Fire "), Target(wand, "#% increased Freeze Buildup")]));
        Assert.Null(CraftingPlanner.Check([Skill("Cold "), Target(wand, "#% increased Freeze Buildup")]));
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
                    Assert.Contains(plan, s => s.Action.Contains(best));
                }
        }
    }
}
