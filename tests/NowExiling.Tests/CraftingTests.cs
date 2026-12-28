using System.Text;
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
        Assert.Contains("weiße", Data.Parse(Item("Vaal Cuirass", 80, "Unique")).Error);
        Assert.Contains("identifiziert", Data.Parse(Item("Vaal Cuirass", 80, "Rare", "--------\r\nUnidentified")).Error);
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
        Assert.Equal(["Omen of Dextral Exaltation"], steps.SelectMany(s => s.Omens));
        Assert.True(steps.Single(s => s.Currency == "Fracturing Orb").Optional);
        // Alle Suffixe sind belegt, deshalb braucht es für die letzten Präfixe kein Omen.
        Assert.All(steps.TakeLast(2), s => Assert.Contains("Alle Suffixe sind belegt", s.Note));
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

    private static CraftItem Rare(string name, params string[] mods) => Read(Item($"Loath Curtain\r\n{name}", 82, "Rare", "--------\r\n" + string.Join("\r\n", mods)));

    private static CraftItem Read(string text)
    {
        var (item, error) = Data.Parse(text);
        Assert.True(item is not null, error);
        return item;
    }

    [Fact]
    public void Reads_stats_with_tiers_from_detailed_copy()
    {
        var item = Rare("Vaal Cuirass",
            "{ Prefix Modifier \"Unfaltering\" (Tier: 1) — Defences }", "107(101-110)% increased Armour",
            "{ Prefix Modifier \"Beetle's\" (Tier: 6) — Life, Defences }", "8(6–13)% increased Armour", "+9(7–10) to maximum Life",
            "{ Fractured Suffix Modifier \"of the Volcano\" (Tier: 3) — Fire, Resistance }", "+38(36-40)% to Fire Resistance",
            "{ Desecrated Suffix Modifier \"of Kurgal\" }", "12% increased Something Abyssal");
        Assert.Equal((CraftRarity.Rare, 4), (item.Rarity, item.Mods.Count));
        Assert.Equal(["DefencesPercent", "BaseLocalDefencesAndLife", "FireResistance", null], item.Mods.Select(m => m.Family?.Group));
        Assert.Equal([true, true, false, false], item.Mods.Select(m => m.IsPrefix));
        Assert.Equal(75, item.Mods[0].Level);
        Assert.True(item.Mods[2].Fractured);
        Assert.True(item.Mods[3].Desecrated);
    }

    [Fact]
    public void Splits_summed_lines_of_plain_copy()
    {
        // 150 % geht nur als reiner Stat (höchstens 110 %) plus gemischter Stat (39 bis 42 %).
        var item = Rare("Vaal Cuirass", "150% increased Armour", "+45 to maximum Life", "+38% to Fire Resistance (fractured)", "--------", "Fractured Item");
        Assert.Equal(["BaseLocalDefencesAndLife", "DefencesPercent", "FireResistance"], item.Mods.Select(m => m.Family!.Group).Order());
        Assert.True(item.Mods.Single(m => m.Fractured).Family!.Group == "FireResistance");
    }

    [Fact]
    public void Plain_copy_skips_runes_and_implicits_and_reports_unknown_lines()
    {
        var item = Read(Item("Hale Sapphire Ring of the Brute", 82, "Magic",
            "--------\r\n+25% to Cold Resistance (implicit)\r\n--------\r\n+15 to maximum Life\r\n+6 to Strength"));
        Assert.Equal(("Sapphire Ring", 2), (item.Base, item.Mods.Count));
        Assert.Contains("Strg+Alt+C", Data.Parse(Item("X\r\nVaal Cuirass", 82, "Rare", "--------\r\n5% of Unsinn")).Error);
    }

    [Fact]
    public void Continues_from_the_copied_item()
    {
        var item = Rare("Vaal Cuirass", "+60 to Spirit", "+43% to Fire Resistance", "+12 to Strength");
        CraftTarget[] targets = [Target(item, "+# to Spirit"), Target(item, "+#% to Fire Resistance"), Target(item, "+#% to Cold Resistance")];
        Assert.Equal([ModVerdict.Wanted, ModVerdict.Wanted, ModVerdict.Placeholder], CraftingPlanner.Judge(item, targets).OrderBy(j => j.Verdict).Select(j => j.Verdict));
        var step = Assert.Single(CraftingPlanner.Plan(item, targets));
        Assert.Equal("Ancient Rib", step.Currency);
    }

    [Fact]
    public void Low_tier_of_a_wanted_stat_blocks_it()
    {
        var item = Rare("Vaal Cuirass", "+60 to Spirit", "+43% to Fire Resistance", "+8% to Cold Resistance");
        CraftTarget[] targets = [Target(item, "+# to Spirit"), Target(item, "+#% to Fire Resistance"), Target(item, "+#% to Cold Resistance")];
        Assert.Contains(CraftingPlanner.Judge(item, targets), j => j.Verdict == ModVerdict.InTheWay && j.Mod.Text.Contains("Cold"));
        // Das niedrigste Level auf dem Item, also trifft Whittling genau diesen Stat.
        Assert.Equal(["Omen of Whittling"], CraftingPlanner.Plan(item, targets)[0].Omens);
    }

    [Fact]
    public void Desecrated_and_fractured_stats_in_the_way()
    {
        CraftTarget[] Targets(CraftItem i) => [Target(i, "+#% to Fire Resistance"), Target(i, "+#% to Cold Resistance"), Target(i, "+#% to Lightning Resistance")];
        var bone = Rare("Vaal Cuirass", "+43% to Fire Resistance", "+44% to Cold Resistance", "+12 to Strength (desecrated)");
        Assert.Equal(["Omen of Light"], CraftingPlanner.Plan(bone, Targets(bone))[0].Omens);
        var locked = Rare("Vaal Cuirass", "+43% to Fire Resistance", "+44% to Cold Resistance", "+12 to Strength (fractured)");
        Assert.Equal("Neues weißes Item", CraftingPlanner.Plan(locked, Targets(locked))[0].Currency);
    }

    [Fact]
    public void Finished_item_needs_nothing()
    {
        var item = Rare("Vaal Cuirass", "+60 to Spirit", "+43% to Fire Resistance");
        Assert.Empty(CraftingPlanner.Plan(item, [Target(item, "+# to Spirit"), Target(item, "+#% to Fire Resistance")]));
    }

    /// <summary>Von jedem zufälligen Zwischenstand aus muss der Plan enden und jeden fehlenden Stat nennen.</summary>
    [Fact]
    public void Every_random_state_leads_to_the_targets()
    {
        var random = new Random(1);
        var names = Data.Bases.GroupBy(b => b.Value).Select(g => g.First().Key).ToList();
        for (var run = 0; run < 20000; run++)
        {
            var item = Parsed(names[random.Next(names.Count)], 82);
            var rarity = (CraftRarity)random.Next(3);
            List<CraftTarget> Pick(int side, bool perfect)
            {
                var picked = new List<CraftTarget>();
                foreach (var isPrefix in new[] { true, false })
                    for (var n = random.Next(side + 1); n > 0; n--)
                    {
                        var pool = isPrefix ? item.Pool.Prefixes : item.Pool.Suffixes;
                        var f = pool[random.Next(pool.Count)];
                        if (!perfect && f.Perfect || picked.Exists(p => p.Family.ConflictsWith(f))) continue;
                        picked.Add(new(f, isPrefix, random.Next(f.Tiers.Count)));
                    }
                return picked;
            }
            var targets = Pick(item.Pool.MaxPerSide, true);
            if (targets.Count == 0 || CraftingPlanner.Check(item, targets) is not null) continue;
            var mods = Pick(rarity switch { CraftRarity.Normal => 0, CraftRarity.Magic => 1, _ => item.Pool.MaxPerSide }, false)
                .Select(t => new ItemMod(t.Family, t.IsPrefix, t.Level, t.Text, random.Next(8) == 0, random.Next(8) == 0)).ToList();
            item = item with { Rarity = rarity, Mods = mods };

            var plan = CraftingPlanner.Plan(item, targets);
            if (plan.Count > 25) Assert.Fail(string.Join("\n", mods.Select(m => m.ToString())) + "\n--\n" + string.Join("\n", targets.Select(t => t.Text + t.Family.Perfect + t.IsPrefix)) + "\n--\n" + string.Join("\n", plan.Take(12).Select(s => s.Currency + ": " + s.Goal)));
            foreach (var t in targets.Where(t => !mods.Exists(m => m.Fits(t))))
                Assert.Contains(plan, s => (s.Goal + s.Note).Contains(t.Text) || s.Currency == t.Family.Essence);
        }
    }

    private static byte[] Trades(string league, params (string Item, string Money, double Got, double Paid)[] trades) =>
        Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(new
        {
            markets = trades.Select(t => new
            {
                league, market_id = $"{Data.Currency[t.Item]}|{Data.Currency[t.Money]}", market_pair = new[] { Data.Currency[t.Item], Data.Currency[t.Money] },
                volume_traded = new Dictionary<string, double> { [Data.Currency[t.Item]] = t.Got, [Data.Currency[t.Money]] = t.Paid },
            }),
        }));

    [Fact]
    public void Prices_are_volume_weighted_across_currencies()
    {
        var file = Trades("Test", ("Divine Orb", "Exalted Orb", 10, 3000), ("Ancient Rib", "Exalted Orb", 1, 600), ("Ancient Rib", "Divine Orb", 3, 7), ("Omen of Light", "Chaos Orb", 1, 9));
        var prices = Assert.Single(CraftingPrices.Read([file], Data.Currency));
        Assert.Equal(300, prices.InExalted["Divine Orb"]);
        Assert.Equal(675, prices.InExalted["Ancient Rib"]);
        // Ohne Kurs für Chaos Orbs lässt sich nichts umrechnen.
        Assert.False(prices.InExalted.ContainsKey("Omen of Light"));
    }

    [Fact]
    public void Shopping_list_counts_orbs_omens_and_catalysts()
    {
        var ring = Parsed("Sapphire Ring", 82);
        var steps = CraftingPlanner.Plan(ring,
        [
            Target(ring, "+# to maximum Life"), Target(ring, "+# to maximum Mana"), Target(ring, "+# to Accuracy Rating"),
            Target(ring, "+#% to Fire Resistance"), Target(ring, "+#% to Chaos Resistance"),
        ]);
        var list = CraftingPrices.List(steps, new("Test", new Dictionary<string, double> { ["Perfect Regal Orb"] = 23 }), Data.Currency);
        Assert.Equal(20, list.Single(l => l.Name == "Reaver Catalyst").Count);
        Assert.Contains(list, l => l.Name == "Omen of Catalysing Exaltation" && l is { Count: 1, Price: null });
        Assert.DoesNotContain(list, l => l.Name == "Fracturing Orb");
    }

    /// <summary>Alles, was ein Schritt verbraucht, muss in den Handelsdaten zu finden sein.</summary>
    [Fact]
    public void Every_used_currency_has_an_internal_name()
    {
        foreach (var name in Data.Bases.GroupBy(b => b.Value).Select(g => g.First().Key))
        {
            var item = Parsed(name, 82);
            foreach (var tier in new[] { 0, 100 })
                for (var skip = 0; skip < 12; skip++)
                {
                    List<CraftTarget> Some(List<ModFamily> families, bool isPrefix) =>
                        [.. families.Where(f => !f.Perfect || skip % 3 == 0).DistinctBy(f => f.Group).Skip(skip).Take(item.Pool.MaxPerSide)
                            .Select(f => new CraftTarget(f, isPrefix, Math.Min(tier, f.Tiers.Count - 1)))];
                    foreach (var step in CraftingPlanner.Plan(item, [.. Some(item.Pool.Prefixes, true), .. Some(item.Pool.Suffixes, false)], true))
                        Assert.All(step.Omens.Append(step.Currency).Append(step.Catalyst ?? "Chaos Orb"), n => Assert.Contains(n, Data.Currency.Keys));
                }
        }
    }

    [Fact]
    public void Plans_are_saved_and_replaced_by_name()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "neu", "plans.json");
        var store = CraftingStore.Load(path);
        store.Active.Put(new("Ring", "alt", []));
        store.Active.Put(new("ring", "neu", [new("+# to maximum Life", true, false, "+(1-2) to maximum Life")]));
        store.Save();
        store = CraftingStore.Load(path);
        var plan = Assert.Single(store.Active.Plans);
        Assert.Equal(("neu", "+(1-2) to maximum Life"), (plan.ItemText, plan.Stats[0].Tier));
        store.Active.Remove("RING");
        Assert.Empty(store.Active.Plans);
        File.WriteAllText(path, "{ kaputt");
        Assert.Empty(CraftingStore.Load(path).Active.Plans);
        Assert.True(File.Exists(path + ".defekt"));
    }

    private static string Code(params string[] items) => CodeWithSlots("", items);

    private static string CodeWithSlots(string slots, params string[] items)
    {
        using var packed = new MemoryStream();
        using (var zip = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, true))
            zip.Write(Encoding.UTF8.GetBytes("<PathOfBuilding2><Build level=\"95\" className=\"Warrior\" ascendClassName=\"Smith of Kitava\"/><Items>" + string.Concat(items.Select((t, i) => $"<Item id=\"{i}\">\n{t}\n<ModRange id=\"1\" range=\"0.5\"/></Item>")) + slots + "</Items></PathOfBuilding2>"));
        return Convert.ToBase64String(packed.ToArray()).Replace('+', '-').Replace('/', '_');
    }

    private const string Ring = "Rarity: RARE\nDoom Loop\nSapphire Ring\nUnique ID: abc\nItem Level: 81\nQuality: 20\nLevelReq: 60\nImplicits: 2\n{enchant}{rune}+5 to Strength\n{tags:cold}{range:0.5}+(20-30)% to Cold Resistance\n";

    [Fact]
    public void Reads_rare_items_from_a_build_code()
    {
        var code = Code(Ring + "{range:1}+(100-119) to maximum Life\n{desecrated}+44% to Fire Resistance\n12% increased Unsinn\nCorrupted",
            "Rarity: UNIQUE\nSvalinn\nCrescent Targe\nImplicits: 0\n+50 to maximum Life",
            "Rarity: MAGIC\nUltimate Life Flask of the Abundant\nImplicits: 0\n30% increased Charges");
        Assert.True(CraftingReference.IsCode(code));
        var build = CraftingReference.Read(code, Data).Build!;
        var items = build.Items;
        Assert.Equal(("Smith of Kitava, Level 95", 1, 0), (build.Name, items.Count, build.Skipped));
        Assert.Equal([("Svalinn", "Crescent Targe", true)], build.Uniques);
        Assert.Equal(("Doom Loop", "Sapphire Ring", 81), (items[0].Name, items[0].Item.Base, items[0].Item.Level));
        Assert.Equal(["+# to maximum Life", "+#% to Fire Resistance"], items[0].Item.Mods.Select(m => m.Family!.Name).Order());
        Assert.True(items[0].Item.Mods.Single(m => m.Family!.Group == "FireResistance").Desecrated);
    }

    [Fact]
    public void Values_beyond_every_tier_count_as_the_best_reached()
    {
        var items = CraftingReference.Read(Code(Ring + "+400 to maximum Life\n+30% to Fire Resistance"), Data).Build!.Items;
        var life = items[0].Item.Mods.Single(m => m.Family!.Name == "+# to maximum Life");
        Assert.Equal(life.Family!.Tiers[0].Level, life.Level);
    }

    [Fact]
    public void Most_common_stats_of_several_builds_become_targets()
    {
        var items = new[] { "+80 to maximum Life\n+44% to Fire Resistance", "+80 to maximum Life\n+30% to Cold Resistance", "+80 to maximum Life\n+44% to Fire Resistance\n+30 to Dexterity" }
            .SelectMany(mods => CraftingReference.Read(Code(Ring + mods), Data).Build!.Items).Select(r => r.Item).ToList();
        var ring = Parsed("Ruby Ring", 82);
        var stats = CraftingReference.Stats(items, ring.Pool);
        Assert.Equal([3, 2, 1, 1], stats.Select(s => s.Count));
        Assert.Equal(("+# to maximum Life", true), (stats[0].Target.Family.Name, stats[0].Target.IsPrefix));
        var chosen = CraftingReference.Choose(stats, ring.Pool);
        Assert.Null(CraftingPlanner.Check(ring, chosen));
        Assert.Equal(4, chosen.Count);
        Assert.NotEmpty(CraftingPlanner.Plan(ring, chosen));
    }

    [Fact]
    public void Broken_codes_are_rejected()
    {
        Assert.False(CraftingReference.IsCode("https://poe.ninja/poe2/builds/x?class=Knight"));
        Assert.Contains("kein lesbarer", CraftingReference.Read(new string('A', 200), Data).Error);
        Assert.Contains("kein lesbarer", CraftingReference.Read(Code(Ring)[..150], Data).Error);
        Assert.Contains("keine Items", CraftingReference.Read(Code("Rarity: UNIQUE\nX\nY"), Data).Error);
    }

    [Fact]
    public void Folders_keep_their_builds_apart()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "plans.json");
        // Datei aus der Zeit vor den Ordnern.
        File.WriteAllText(path, """{"Plans":[{"Name":"Alt","ItemText":"x","Stats":[]}],"League":"L"}""");
        var store = CraftingStore.Load(path);
        Assert.Equal("Alt", Assert.Single(store.Active.Plans).Name);
        store.Active.Builds.Add("a");
        Assert.True(store.Add("Monk"));
        Assert.False(store.Add("monk"));
        store.Active.Builds.Add("b");
        store.Save();

        store = CraftingStore.Load(path);
        Assert.Equal(("Monk", "b"), (store.Active.Name, Assert.Single(store.Active.Builds)));
        store.RemoveActive();
        Assert.Equal(("Mein Build", "a"), (store.Active.Name, Assert.Single(store.Active.Builds)));
        Assert.Single(store.Active.Plans);
        store.RemoveActive();
        Assert.Empty(store.Active.Builds);
    }

    [Fact]
    public void Uniques_count_once_per_build_and_only_when_common()
    {
        ReferenceBuild Build(int id, params string[] uniques) =>
            CraftingReference.Read(Code([Ring + $"+{10 + id} to Strength", .. uniques.Select(u => $"Rarity: UNIQUE\n{u}\nBase")]), Data).Build!;
        var builds = new[] { Build(0, "Svalinn", "Svalinn", "Greentusk"), Build(1, "Svalinn"), Build(2, "For Utopia"), Build(3, "For Utopia", "Svalinn"), Build(4), Build(5) };
        var common = CraftingReference.CommonUniques(builds, Data);
        Assert.Equal([("Svalinn", 3), ("For Utopia", 2)], common.Select(u => (u.Name, u.Count)));
        Assert.Equal(["Tower Shields", "Charms"], common.Select(u => u.Item.Class));
    }

    [Fact]
    public void Second_weapon_goes_to_the_off_hand()
    {
        var sword = Data.Bases.First(b => Data.Pools[b.Value].Class == "Two Hand Swords").Key;
        string Sword(string name) => $"Rarity: RARE\n{name}\n{sword}\nImplicits: 0\n+30 to Strength";
        var code = CodeWithSlots("""<ItemSet id="1"><Slot name="Weapon 1" itemId="0"/><Slot name="Weapon 2" itemId="1"/></ItemSet>""", Sword("A"), Sword("B"), "Rarity: UNIQUE\nSvalinn\nCrescent Targe");
        var build = CraftingReference.Read(code, Data).Build!;
        Assert.Equal([("A", false), ("B", true)], build.Items.Select(i => (i.Name, i.OffHand)));
        Assert.Equal([("Svalinn", "Crescent Targe", true)], build.Uniques);
    }

    /// <summary>Entpackt die Suche aus einem Link zur Handelsseite.</summary>
    private static System.Text.Json.JsonElement Query(string url)
    {
        const string start = "https://www.pathofexile.com/trade2/search/poe2/Fate%20of%20the%20Vaal/";
        Assert.StartsWith(start, url);
        using var zip = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(url[start.Length..].Replace('-', '+').Replace('_', '/'))),
            System.IO.Compression.CompressionMode.Decompress);
        return System.Text.Json.JsonDocument.Parse(zip).RootElement;
    }

    private static List<(string Id, double Value)> Filters(System.Text.Json.JsonElement query, int group = 0) =>
    [
        .. query.GetProperty("stats")[group].GetProperty("filters").EnumerateArray()
            .Select(f => (f.GetProperty("id").GetString()!, f.GetProperty("value").EnumerateObject().Single().Value.GetDouble()))
    ];

    [Fact]
    public void Trade_link_asks_for_the_chosen_tiers()
    {
        var item = Parsed("Vaal Cuirass", 82);
        var query = Query(CraftingTrade.ItemUrl("Fate of the Vaal", "Body Armours",
            [Target(item, "+# to maximum Life"), Target(item, "+#% to Fire Resistance", 1)], false));
        Assert.Equal("armour.chest", query.GetProperty("filters").GetProperty("type_filters").GetProperty("filters").GetProperty("category").GetProperty("option").GetString());
        Assert.Equal([("explicit.stat_3299347043", 225), ("explicit.stat_3372524247", 36)], Filters(query));
    }

    [Fact]
    public void Trade_link_from_builds_adds_up_resistances_and_accepts_less()
    {
        var item = Parsed("Vaal Cuirass", 82);
        CraftTarget fire = Target(item, "+#% to Fire Resistance"), cold = Target(item, "+#% to Cold Resistance");
        double Low(CraftTarget t) => t.Family.Tiers[0].Trade![0];
        var filters = Filters(Query(CraftingTrade.ItemUrl("Fate of the Vaal", "Body Armours", [fire, cold], true)));
        Assert.Equal([("pseudo.pseudo_total_elemental_resistance", Math.Round((Low(fire) + Low(cold)) * 0.8, 2))], filters);
    }

    [Fact]
    public void Trade_link_accepts_any_of_several_numbers_for_one_stat()
    {
        var ring = Parsed("Gold Amulet", 82);
        var query = Query(CraftingTrade.ItemUrl("Fate of the Vaal", "Amulets", [Target(ring, "+# to all Attributes")], false));
        Assert.Empty(Filters(query));
        Assert.Equal("count", query.GetProperty("stats")[1].GetProperty("type").GetString());
        Assert.Equal(2, Filters(query, 1).Count);
    }

    [Fact]
    public void Trade_link_finds_uniques_by_name()
    {
        var query = Query(CraftingTrade.UniqueUrl("Fate of the Vaal", "Svalinn", "Crescent Targe"));
        Assert.Equal(("Svalinn", "Crescent Targe"), (query.GetProperty("name").GetString(), query.GetProperty("type").GetString()));
    }

    /// <summary>Ohne Nummer fehlt der Stat in der Suche, ohne dass es jemand merkt.</summary>
    [Fact]
    public void Every_stat_and_class_is_known_to_the_trade_site()
    {
        var families = Data.Pools.SelectMany(p => p.Prefixes.Concat(p.Suffixes)).ToList();
        Assert.Empty(families.Where(f => f.Trade is null || f.Tiers.Exists(t => t.Trade?.Length != f.Trade.Length)).Select(f => f.Name).Distinct());
        foreach (var kind in Data.Pools.Select(p => p.Class).Distinct()) CraftingTrade.ItemUrl("Standard", kind, [], false);
    }

    [Theory]
    [InlineData(1250, PriceUnit.ExaltedAndChaos, "1.250 ex / 500 chaos")]
    [InlineData(0.2, PriceUnit.ExaltedAndChaos, "0,2 ex / <0,1 chaos")]
    [InlineData(0, PriceUnit.ExaltedAndChaos, "0 ex / 0 chaos")]
    [InlineData(1250, PriceUnit.Exalted, "1.250 ex")]
    [InlineData(1250, PriceUnit.Chaos, "500 chaos")]
    [InlineData(1250, PriceUnit.Divine, "3,13 div")]
    [InlineData(1, PriceUnit.Divine, "<0,01 div")]
    public void Prices_show_the_chosen_currency(double exalted, PriceUnit unit, string text) =>
        Assert.Equal(text, CraftingPrices.Format(exalted, new("Test", new Dictionary<string, double> { ["Chaos Orb"] = 2.5, ["Divine Orb"] = 400 }), unit));

    [Theory]
    [InlineData(PriceUnit.ExaltedAndChaos)]
    [InlineData(PriceUnit.Chaos)]
    [InlineData(PriceUnit.Divine)]
    public void Prices_without_a_rate_fall_back_to_exalted(PriceUnit unit) =>
        Assert.Equal("12 ex", CraftingPrices.Format(12, new("Test", new Dictionary<string, double>()), unit));
}
