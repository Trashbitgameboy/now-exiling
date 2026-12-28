#!/usr/bin/env python3
"""Erzeugt assets/poe2-mods.json aus den Spieldaten von https://repoe-fork.github.io/poe2/.

Nach einem Patch erneut ausführen: python3 tools/update-poe2-mods.py [Ordner mit bereits geladenen Dateien]
"""
import json
import re
import sys
import urllib.request
from pathlib import Path

SOURCE = "https://repoe-fork.github.io/poe2/"
TARGET = Path(__file__).resolve().parent.parent / "assets" / "poe2-mods.json"

ARMOUR = ["Body Armours", "Helmets", "Gloves", "Boots", "Tower Shields", "Targes", "Crest Shields", "Bucklers", "Foci"]
SHIELDS = ["Tower Shields", "Targes", "Crest Shields", "Bucklers"]
JEWELLERY = ["Amulets", "Rings"]
ONE_HAND = ["One Hand Maces", "One Hand Swords", "One Hand Axes", "Daggers", "Claws", "Flails", "Spears", "Bows"]
TWO_HAND = ["Two Hand Maces", "Two Hand Swords", "Two Hand Axes", "Quarterstaves", "Talismans", "Crossbows", "Traps"]
RANGED = ["Bows", "Crossbows", "Traps"]
MARTIAL = ONE_HAND + TWO_HAND
MELEE = [c for c in MARTIAL if c not in RANGED]
CLASSES = ARMOUR + ["Quivers", "Belts"] + JEWELLERY + MARTIAL + ["Wands", "Staves", "Sceptres", "Jewels"]
RESISTANCE = ARMOUR + ["Belts"] + JEWELLERY

# Garantierter Stat je Essenz. Die Zuordnung fehlt in den Spieldaten und stammt von https://poe2db.tw/us/Essence.
# Essence of the Infinite fehlt in beiden Listen, weil sie eines von drei Attributen gibt.
ESSENCES = [
    ("Greater Essence of the Body", ["Belts", "Body Armours", "Helmets", *SHIELDS], r"\+\(120-139\) to maximum Life"),
    ("Greater Essence of the Body", ["Amulets", "Boots", "Gloves"], r"\+\(100-119\) to maximum Life"),
    ("Greater Essence of the Mind", ["Belts", "Boots", "Gloves", "Helmets"], r"\+\(80-89\) to maximum Mana"),
    ("Greater Essence of the Mind", JEWELLERY, r"\+\(90-104\) to maximum Mana"),
    ("Greater Essence of Enhancement", ARMOUR, r"\(68-79\)% increased (Armour|Evasion|Energy Shield).*"),
    ("Greater Essence of Abrasion", ONE_HAND, r"Adds \(16-24\) to \(28-42\) Physical Damage"),
    ("Greater Essence of Abrasion", TWO_HAND, r"Adds \(21-32\) to \(36-54\) Physical Damage"),
    ("Greater Essence of Flames", ONE_HAND, r"Adds \(35-44\) to \(56-71\) Fire Damage"),
    ("Greater Essence of Flames", TWO_HAND, r"Adds \(51-64\) to \(77-98\) Fire Damage"),
    ("Greater Essence of Ice", ONE_HAND, r"Adds \(31-38\) to \(47-59\) Cold Damage"),
    ("Greater Essence of Ice", TWO_HAND, r"Adds \(42-53\) to \(64-81\) Cold Damage"),
    ("Greater Essence of Electricity", ONE_HAND, r"Adds \(1-6\) to \(85-107\) Lightning Damage"),
    ("Greater Essence of Electricity", TWO_HAND, r"Adds \(1-8\) to \(117-149\) Lightning Damage"),
    ("Greater Essence of Ruin", RESISTANCE, r"\+\(16-19\)% to Chaos Resistance"),
    ("Greater Essence of Battle", [*MARTIAL, "Gloves", "Quivers"], r"\+\(237-346\) to Accuracy Rating"),
    ("Greater Essence of Sorcery", ["Wands"], r"\(42-46\)% more Spell Damage"),
    ("Greater Essence of Sorcery", ["Foci"], r"\(18-19\)% more Spell Damage"),
    ("Greater Essence of Sorcery", ["Staves"], r"\(67-76\)% more Spell Damage"),
    ("Greater Essence of Haste", MELEE, r"\(23-25\)% increased Attack Speed"),
    ("Greater Essence of Haste", RANGED, r"\(14-16\)% increased Attack Speed"),
    ("Greater Essence of Insulation", RESISTANCE, r"\+\(31-35\)% to Fire Resistance"),
    ("Greater Essence of Thawing", RESISTANCE, r"\+\(31-35\)% to Cold Resistance"),
    ("Greater Essence of Grounding", RESISTANCE, r"\+\(31-35\)% to Lightning Resistance"),
    ("Greater Essence of Opulence", ["Boots", "Gloves", "Helmets", *JEWELLERY], r"\(15-18\)% increased Rarity of Items found"),
    ("Greater Essence of Seeking", MARTIAL, r"\(37-46\)% increased Critical Hit Chance"),
    ("Greater Essence of Seeking", ["Foci", "Wands"], r"\(47-53\)% increased Critical Hit Chance for Spells"),
    ("Greater Essence of Seeking", ["Staves"], r"\(70-79\)% increased Critical Hit Chance for Spells"),
    ("Greater Essence of Alacrity", ["Foci", "Wands"], r"\(22-24\)% increased Cast Speed"),
    ("Greater Essence of Alacrity", ["Staves"], r"\(34-37\)% increased Cast Speed"),
    ("Greater Essence of Command", ["Sceptres"], r"Allies in your Presence deal \(75-89\)% increased Damage"),
]

# Stats der Perfekten Essenzen. Es gibt sie nur so, daher stehen sie als eigene Stats im Pool.
PERFECT = [
    ("Perfect Essence of the Body", ["Body Armours"], "EssenceIncreasedLifePercent1"),
    ("Perfect Essence of the Mind", ["Rings"], "EssenceIncreasedManaPercent1"),
    ("Perfect Essence of Enhancement", ["Amulets"], "EssenceGlobalDefences1"),
    ("Perfect Essence of Abrasion", ONE_HAND, "EssenceDamageasExtraPhysical1"),
    ("Perfect Essence of Abrasion", TWO_HAND, "EssenceDamageasExtraPhysical2H"),
    ("Perfect Essence of Flames", ONE_HAND, "EssenceDamageasExtraFire1"),
    ("Perfect Essence of Flames", TWO_HAND, "EssenceDamageasExtraFire2H"),
    ("Perfect Essence of Ice", ONE_HAND, "EssenceDamageasExtraCold1"),
    ("Perfect Essence of Ice", TWO_HAND, "EssenceDamageasExtraCold2H"),
    ("Perfect Essence of Electricity", ONE_HAND, "EssenceDamageasExtraLightning1"),
    ("Perfect Essence of Electricity", TWO_HAND, "EssenceDamageasExtraLightning2H"),
    ("Perfect Essence of Ruin", ["Body Armours"], "EssencePhysicalDamageTakenAsChaos1"),
    ("Perfect Essence of Battle", ONE_HAND, "EssenceAttackSkillLevel1H1"),
    ("Perfect Essence of Battle", TWO_HAND, "EssenceAttackSkillLevel2H1"),
    ("Perfect Essence of Sorcery", ["Wands"], "EssenceSpellSkillLevel1HPrefix1"),
    ("Perfect Essence of Sorcery", ["Staves"], "EssenceSpellSkillLevel2HPrefix1"),
    ("Perfect Essence of Haste", MARTIAL, "EssenceOnslaughtonKill1"),
    ("Perfect Essence of Seeking", ["Body Armours"], "EssenceReducedCriticalDamageAgainstYou1"),
    ("Perfect Essence of Insulation", ["Belts"], "EssenceFireRecoupLife1"),
    ("Perfect Essence of Thawing", ["Helmets"], "EssenceColdRecoupLife1"),
    ("Perfect Essence of Grounding", ["Gloves"], "EssenceLightningRecoupLife1"),
    ("Perfect Essence of Alacrity", ["Foci", "Wands"], "EssenceManaCostReduction"),
    ("Perfect Essence of Alacrity", ["Staves"], "EssenceManaCostReduction2H"),
    ("Perfect Essence of Opulence", ["Gloves"], "EssenceGoldDropped1"),
    ("Perfect Essence of Command", ["Sceptres"], "EssenceAuraEffect1"),
]

# Schlagworte, deren Stats der Katalysator auf Ringen und Amuletten (als „Refined …“ auf Juwelen) verstärkt, aus den Beschreibungen in base_items.
CATALYSTS = {
    "Flesh Catalyst": ["life"], "Neural Catalyst": ["mana"], "Carapace Catalyst": ["armour", "evasion", "energy_shield"],
    "Uul-Netol's Catalyst": ["physical"], "Xoph's Catalyst": ["fire"], "Tul's Catalyst": ["cold"],
    "Esh's Catalyst": ["lightning"], "Chayula's Catalyst": ["chaos"], "Reaver Catalyst": ["attack"],
    "Sibilant Catalyst": ["caster"], "Skittering Catalyst": ["speed"], "Adaptive Catalyst": ["attribute"],
    "Necrotic Catalyst": ["minion"],
}


# Was die Crafting-Schritte verbrauchen, für die Preise. Die Handelsdaten nennen nur die internen Namen.
CURRENCY = re.compile(
    r"((Greater |Perfect )?(Orb of (Transmutation|Augmentation)|(Regal|Exalted|Chaos) Orb)|Orb of (Annulment|Alchemy)|Divine Orb|Fracturing Orb"
    r"|(Greater |Perfect )Essence of .+|(Preserved|Ancient) (Rib|Jawbone|Collarbone|Cranium)|.+ Catalyst"
    r"|Omen of (Light|Whittling|(Greater|Catalysing) Exaltation|(Sinistral|Dextral) \w+))")


# Item-Art der Unikate und eine Art aus CLASSES, die denselben Platz im Inventar belegt. Charms und Flaschen haben eigene Plätze.
UNIQUES = {
    "Body Armour": "Body Armours", "Helmet": "Helmets", "Ring": "Rings", "Gloves": "Gloves", "Amulet": "Amulets", "Shield": "Tower Shields",
    "Boots": "Boots", "Belt": "Belts", "Mace": "One Hand Maces", "Jewel": "Jewels", "Sword": "One Hand Swords", "Sceptre": "Sceptres",
    "Bow": "Bows", "Staff": "Staves", "Charm": "Charms", "Wand": "Wands", "Spear": "Spears", "Quiver": "Quivers", "Crossbow": "Crossbows",
    "Focii": "Foci", "Warstaff": "Quarterstaves", "Flask": "Flasks", "Talisman": "Talismans", "Dagger": "Daggers",
}


def load(name):
    if len(sys.argv) > 1:
        return json.loads((Path(sys.argv[1]) / f"{name}.json").read_text("utf-8"))
    with urllib.request.urlopen(f"{SOURCE}{name}.min.json") as response:
        return json.load(response)


def plain(text):
    """[Resistances|Fire Resistance] wird Fire Resistance, [Physical] wird Physical."""
    return re.sub(r"\[(?:[^\]|]*\|)?([^\]]*)\]", r"\1", text).replace("\n", " / ")


NUMBER = r"(-?[\d.]+|\(-?[\d.]+-[\d.]+\))"


def trade_stats(translations):
    """Stat aus den Spieldaten -> {Nummer auf der Handelsseite: Text dort}."""
    result = {}
    for entry in translations:
        for stat in entry["ids"]:
            result.setdefault(stat, {}).update({t["id"]: t["text"] for t in entry.get("trade_stats", []) if t["type"] == "explicit"})
    return result


def low(text):
    """Kleinster Wert aus 5 oder (5-8), bei „reduced“ steht der größere vorn."""
    return min(float(v) for v in re.fullmatch(r"\(?(-?[\d.]+)(?:-([\d.]+)\))?", text).groups() if v)


def trade(mod):
    """Je Zeile des Stats die Nummern auf der Handelsseite und der kleinste Wert, bei zwei Zahlen wie dort deren Mittel."""
    known = {number: text for stat in mod["stats"] for number, text in TRADE.get(stat["id"], {}).items()}
    lines = plain(mod["text"]).split(" / ")
    result = []
    for line in lines:
        for sign, text in ((1, line), (-1, line.replace("reduced", "increased"))):
            hits = {number: match for number, wanted in known.items()
                    if (match := re.fullmatch(re.escape(wanted.replace("+", "")).replace(r"\#", NUMBER), text.replace("+", "")))}
            if hits:
                break
        if hits:
            values = [low(v) for v in next(iter(hits.values())).groups()]
        elif len(lines) == len(known) == 1:
            # Die Handelsseite nennt nur die Einzahl, etwa „Loads an additional bolt“.
            hits, sign, values = known, 1, [low(v) for v in re.findall(NUMBER, line)[:1]]
        else:
            continue
        value = round(sign * sum(values) / len(values), 2) if values else 0
        result.append((",".join(sorted(hits)), int(value) if value == int(value) else value))
    return result


def family(item_class, tiers, mods, used):
    entries = sorted(((mods[key]["required_level"], key) for key in tiers), reverse=True)
    first = mods[entries[0][1]]
    # „no_…“-Schlagworte sperren auf Zaubererwaffen Stats anderer Elemente.
    blocked = {w["tag"] for w in first["spawn_weights"] if w["weight"] == 0 and w["tag"].startswith("no_")}
    result = {"Group": first["groups"][0], "Tiers": [{"Level": level, "Text": plain(mods[key]["text"])} for level, key in entries]}
    # Stufen mit anderem Wortlaut, etwa Einzahl statt Mehrzahl, haben auf der Handelsseite trotzdem dieselbe Nummer.
    traded = [trade(mods[key]) for _, key in entries]
    if traded[0]:
        result["Trade"] = [numbers for numbers, _ in traded[0]]
        for tier, values in zip(result["Tiers"], traded):
            assert len(values) == len(traded[0]), tier
            tier["Trade"] = [value for _, value in values]
    if first["adds_tags"]:
        result["Blocks"] = sorted(first["adds_tags"])
    if blocked:
        result["BlockedBy"] = sorted(blocked)
    catalysts = [c for c, tags in CATALYSTS.items() if set(tags) & set(first["implicit_tags"])]
    if item_class in JEWELLERY and catalysts:
        result["Catalysts"] = catalysts
    if item_class == "Jewels" and catalysts:
        result["Catalysts"] = [f"Refined {c}" for c in catalysts]
    for index, (essence, classes, pattern) in enumerate(ESSENCES):
        if item_class not in classes:
            continue
        for tier, (_, key) in enumerate(entries):
            if re.fullmatch(pattern, plain(mods[key]["text"])):
                result["Essence"], result["EssenceTier"] = essence, tier
                used.add((index, item_class))
    return result


def perfect(item_class, side, mods):
    for essence, classes, key in PERFECT:
        if item_class in classes and mods[key]["generation_type"] == side:
            yield {**family(item_class, [key], mods, set()), "Essence": essence, "Perfect": True}


TRADE = {}


def main():
    mods, bases, by_base = load("mods"), load("base_items"), load("mods_by_base")
    TRADE.update(trade_stats(load("stat_translations/stat_descriptions")))
    pools, pool_index, names, used = [], {}, {}, set()
    for item_class in CLASSES:
        for group in by_base[item_class].values():
            pool = {
                "Class": item_class,
                **{side.capitalize() + "es": [family(item_class, tiers, mods, used)
                                              for tiers in group["mods"].get(side, {}).values()]
                   + list(perfect(item_class, side, mods))
                   for side in ("prefix", "suffix")},
            }
            wanted = {bases[b]["name"] for b in group["bases"]
                      if bases[b]["release_state"] == "released" and "demigods" not in bases[b]["tags"]}
            if not wanted or not pool["Prefixes"]:
                continue
            index = pool_index.setdefault(json.dumps(pool, sort_keys=True), len(pools))
            if index == len(pools):
                pools.append(pool)
            for name in wanted:
                names.setdefault(name, set()).add(index)

    # Gleichnamige Basen mit verschiedenen Stats kann der kopierte Text nicht unterscheiden.
    ambiguous = sorted(n for n, found in names.items() if len(found) > 1)
    missing = [(e[0], c) for i, e in enumerate(ESSENCES) for c in e[1] if (i, c) not in used]
    print(f"{len(names)} Basen, {len(pools)} Pools, mehrdeutig: {ambiguous}, Essenzen ohne Treffer: {missing}")
    currency = {b["name"]: key for key, b in sorted(bases.items())
                if key.startswith("Metadata/Items/Currency/") and CURRENCY.fullmatch(b["name"])}
    uniques = {}
    for item in load("uniques").values():
        art = item["visual_identity"]["dds_file"].removesuffix(".dds")
        uniques.setdefault(item["name"], {"Class": UNIQUES[item["item_class"]], "Art": art})
    TARGET.write_text(json.dumps(
        {"Pools": pools, "Bases": {n: sorted(names[n])[0] for n in sorted(names) if n not in ambiguous},
         "Currency": currency, "Uniques": dict(sorted(uniques.items()))},
        ensure_ascii=False, separators=(",", ":")), "utf-8")


if __name__ == "__main__":
    main()
