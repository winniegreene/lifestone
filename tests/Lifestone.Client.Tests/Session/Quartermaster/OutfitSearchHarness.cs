using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Rating;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// A town visit's outfit search at the size the sprint met it (cache/m6/sprint/run-fresh-m6r13b/step3-levelup.log 11:11:43: 66 pieces owned, pool 65, covers 256, four profiles: tusker-abode, tusker-barracks,
/// tusker-armory and the reach). The pieces are test-made, each guid fixed; the sheet is the synthetic sheet of the rating's tests with presses, Revitalize Self and two health drains, each lit line's extract value added and each
/// part's armour read from the pieces over it; the packs are the reference packs that log names (3 Tusker Redeemers after 26 s idle, 6 Tusker Guards after 78 s, 12 Armored Tuskers at the pull), scored by the
/// real fast score (<see cref="OutfitScore.Fast(HerSheet, OutfitPack, CreatureAttackTimes, CreaturePaces)"/>) with no dats. No number of it is a game fact.
/// </summary>
internal static class OutfitSearchHarness
{
    private const uint Armour = OutfitSearchTests.ArmourType, Jewellery = OutfitSearchTests.JewelleryType;
    private const uint MajorWar = OutfitSearchTests.MajorWar, MajorLife = OutfitSearchTests.MajorLife, MinorWar = OutfitSearchTests.MinorWar, MajorEndurance = OutfitSearchTests.MajorEndurance;
    private const uint MajorFocus = OutfitSearchTests.MajorFocus, MajorFrostWard = OutfitSearchTests.MajorFrostWard, MajorWillpower = OutfitSearchTests.MajorWillpower;

    // ACE's CoverageMask: underwear 0x2 to 0x40, outerwear 0x100 to 0x10000; EquipMask for jewellery
    private const uint Chest = 0x400, Abdomen = 0x800, UpperArms = 0x1000, LowerArms = 0x2000, Head = 0x4000, Hands = 0x8000, Feet = 0x10000, UpperLegs = 0x100, LowerLegs = 0x200;
    private const uint Neck = 0x8000, Wrists = 0x30000, Fingers = 0xC0000, Trinket = 0x4000000;
    private const uint UnderShirt = 0x28, UnderPants = 0x16;

    private static uint _guid;

    private static OwnedArmour Piece(string name, uint type, uint coverage, uint slots, int armour, ArmourPlace place, int difficulty, uint[] spells)
    {
        var guid = ++_guid;
        var a = OutfitSearchTests.Appraised(guid, armour, difficulty, spells);
        return new OwnedArmour(new GearCandidate(guid, name, type, type == Jewellery ? slots : coverage, coverage, type == Jewellery ? 10 : 40, a), place, 0);
    }

    /// <summary>The 66 pieces she owns, worn ones as <see cref="ArmourPlace.Worn"/>: the same guids every call.</summary>
    public static List<OwnedArmour> Owned()
    {
        _guid = 0x80070000;
        var owned = new List<OwnedArmour>();
        void A(string name, uint coverage, int armour, ArmourPlace place = ArmourPlace.Pack, int difficulty = 0, params uint[] spells) => owned.Add(Piece(name, Armour, coverage, coverage, armour, place, difficulty, spells));
        void J(string name, uint slots, ArmourPlace place = ArmourPlace.Pack, int difficulty = 0, params uint[] spells) => owned.Add(Piece(name, Jewellery, 0, slots, 0, place, difficulty, spells));

        // worn: the trinket, the robe, a tunic and trousers under it, gauntlets, two rings, a necklace and two bracelets
        J("Pathwarden Trinket", Trinket, ArmourPlace.Worn);
        A("Pathwarden Robe", OutfitSearchTests.RobeMask, 50, ArmourPlace.Worn);
        A("Tunic", UnderShirt, 10, ArmourPlace.Worn);
        A("Trousers", UnderPants, 10, ArmourPlace.Worn);
        A("Leather Gauntlets", Hands, 60, ArmourPlace.Worn, 0, MinorWar);
        J("Ring", Fingers, ArmourPlace.Worn, 0, MajorFocus);
        J("Ring", Fingers, ArmourPlace.Worn, 0, MajorWillpower);
        J("Necklace", Neck, ArmourPlace.Worn, 0, MajorEndurance);
        J("Bracelet", Wrists, ArmourPlace.Worn, 0, MajorLife);
        J("Bracelet", Wrists, ArmourPlace.Worn);

        // her packs: armour of every shape the log's finalists name, plain and with cantrips, a few lit only at a higher Arcane Lore
        A("Studded Leather Coat", Chest | Abdomen | UpperArms | LowerArms, 90, spells: MajorEndurance);
        A("Leather Shirt", Chest | UpperArms, 70);
        A("Leather Cuirass", Chest | Abdomen, 80, difficulty: 240, spells: MajorWar);
        A("Leather Vest", Chest, 75);
        A("Chainmail Hauberk", Chest | Abdomen | UpperArms | LowerArms, 120, difficulty: 230, spells: MajorFrostWard);
        A("Studded Leather Girth", Abdomen, 85);
        A("Chainmail Girth", Abdomen, 110);
        A("Leather Pauldrons", UpperArms, 70, spells: MinorWar);
        A("Chainmail Pauldrons", UpperArms, 115);
        A("Chainmail Bracers", LowerArms, 112);
        A("Leather Bracers", LowerArms, 65, spells: MajorLife);
        A("Chainmail Sleeves", UpperArms | LowerArms, 108);
        A("Studded Leather Sleeves", UpperArms | LowerArms, 88, difficulty: 250, spells: MajorWar);
        A("Chainmail Tassets", UpperLegs, 110);
        A("Studded Leather Tassets", UpperLegs, 86);
        A("Chainmail Greaves", LowerLegs, 112, spells: MajorEndurance);
        A("Leather Greaves", LowerLegs, 66);
        A("Studded Leather Leggings", UpperLegs | LowerLegs, 87);
        A("Chainmail Leggings", UpperLegs | LowerLegs, 114, difficulty: 230, spells: MajorFocus);
        A("Chainmail Basinet", Head, 115);
        A("Bandana", Head, 20, spells: MajorWillpower);
        A("Turban", Head, 22);
        A("Turban", Head, 24, spells: MinorWar);
        A("Leather Cap", Head, 60);
        A("Studded Leather Boots", Feet, 88);
        A("Shoes", Feet, 30, spells: MajorFocus);
        A("Slippers", Feet, 20);
        A("Chainmail Boots", Feet, 112, difficulty: 245, spells: MajorEndurance);
        A("Gloves", Hands, 25, spells: MajorWar);
        A("Gloves", Hands, 28);
        A("Gloves", Hands, 30, spells: MajorLife);
        A("Long Leather Gauntlets", Hands, 70);
        A("Chainmail Gauntlets", Hands, 113);
        A("Leather Gauntlets", Hands, 62, difficulty: 260, spells: MajorFrostWard);
        A("Flared Tunic", UnderShirt, 12, spells: MajorFocus);
        A("Shirt", UnderShirt, 8);
        A("Pants", UnderPants, 9, spells: MajorEndurance);
        A("Breeches", UnderPants, 11);
        A("Platemail Breastplate", Chest, 150, ArmourPlace.Pack, 235, MajorWar, MajorEndurance);
        A("Scalemail Cuirass", Chest | Abdomen, 140);

        // jewellery in her packs
        J("Ring", Fingers, spells: MinorWar);
        J("Ring", Fingers, spells: MajorWar);
        J("Ring", Fingers);
        J("Ring", Fingers, difficulty: 240, spells: MajorLife);
        J("Ring", Fingers, spells: MajorFrostWard);
        J("Bracelet", Wrists, spells: MajorFocus);
        J("Bracelet", Wrists, spells: MajorWillpower);
        J("Bracelet", Wrists);
        J("Bracelet", Wrists, difficulty: 250, spells: MajorWar);
        J("Bracelet", Wrists, spells: MinorWar);
        J("Necklace", Neck, spells: MajorLife);
        J("Necklace", Neck);
        J("Necklace", Neck, spells: MajorFrostWard);
        J("Necklace", Neck, difficulty: 245, spells: MajorWar);
        J("Mechanical Scarab", Trinket, spells: MajorFocus);
        J("Amulet", Neck, spells: MinorWar);
        return owned;
    }

    /// <summary>What she wears: the owned pieces in their places.</summary>
    /// <param name="owned">The pieces.</param>
    public static List<WornPiece> Worn(IReadOnlyList<OwnedArmour> owned) => [.. owned.Where(p => p.Place == ArmourPlace.Worn).Select(p => OutfitSearchTests.AsWorn(p, p.Piece.ValidLocations))];

    /// <summary>Her body armour on every part (her Armor Self line), beside the pieces' levels.</summary>
    private const double BodyArmour = 450;

    /// <summary>The base sheet: the synthetic sheet at a mage's numbers, with presses and Revitalize Self so the kills past her bar are paid by the dance, and Drain Health Other I and II as the sprint's log casts them (ACE's rows, synthetic seconds).</summary>
    public static HerSheet Base() => RatingFixtures.Synthetic() with
    {
        WarMagic = 400,
        HealthMax = 580,
        ManaMax = 1150,
        Heal = RatingFixtures.Synthetic().Heal with { Heal = 180 },
        Presses = [new FillLevel(0, 6, 60, 250, 3.0, BuffStatMods.StaminaToMana[5])],
        Revitalizes = [new BoostLevel(0, 6, 70, 250, 3.0, BuffStatMods.Revitalize[5])],
        HealthDrains = [new FillLevel(0, 1, 10, 1, 3.0, DrainPicker.Rows[0], 1.0), new FillLevel(1, 2, 20, 50, 3.0, DrainPicker.Rows[1], 1.0)],
    };

    /// <summary>
    /// Her sheet in <paramref name="outfit"/>: the base sheet with the top value of each line lit at <paramref name="lore"/> (209 when null) added to War and Life Magic, health (half the Endurance), mana (Focus
    /// and Willpower) and her cold resistance, and each part's armour the factor of the levels over it, underwear in, with her body armour.
    /// </summary>
    public static HerSheet SheetOf(IReadOnlyList<WornPiece> outfit, int? lore) => SheetOf(outfit, lore, Base(), BodyArmour);

    /// <summary>The sheet of <see cref="SheetOf(IReadOnlyList{WornPiece}, int?)"/> on another base sheet and body armour.</summary>
    public static HerSheet SheetOf(IReadOnlyList<WornPiece> outfit, int? lore, HerSheet her, double bodyArmour)
    {
        var at = lore ?? 209;
        var top = new Dictionary<(uint, uint), double>();
        foreach (var p in outfit.Where(p => (p.Appraisal!.Int(AppraisalIds.ArcaneLore) ?? 0) <= at))
        {
            foreach (var id in p.Appraisal!.Spells)
            {
                if (AceCantripStatMods.Of(id) is { } m)
                {
                    var key = (m.Type, m.Key);
                    top[key] = (m.Type & EnchantmentRules.Multiplicative) != 0 ? Math.Min(top.GetValueOrDefault(key, 1), m.Value) : Math.Max(top.GetValueOrDefault(key), m.Value);
                }
            }
        }

        double Line(uint type, uint key) => top.GetValueOrDefault((type, key));
        var parts = ArmorReport.HitShares;
        var armour = new double[RatingElements.Count * parts.Count];
        for (var j = 0; j < parts.Count; j++)
        {
            var level = bodyArmour + outfit.Where(p => (HerSheet.LayerCoverage(p.Coverage) & parts[j].Coverage) != 0).Sum(p => p.Appraisal!.Int(28) ?? 0);
            for (var e = 0; e < RatingElements.Count; e++)
            {
                armour[(e * parts.Count) + j] = ArmorReport.FactorOf(level);
            }
        }

        var cold = RatingElements.IndexOf("cold");
        var mana = (Line(0x9001, MageTemplate.Focus) + Line(0x9001, MageTemplate.Self)) * 2;
        return her with
        {
            WarMagic = her.WarMagic + (uint)Line(0x9010, MageTemplate.WarMagic),
            LifeMagic = her.LifeMagic + (uint)Line(0x9010, MageTemplate.LifeMagic),
            HealthMax = her.HealthMax + (uint)(Line(0x9001, MageTemplate.Endurance) / 2),
            ManaMax = her.ManaMax + (uint)mana,
            Armour = [.. armour],
            Resistance = her.Resistance.SetItem(cold, her.Resistance[cold] * top.GetValueOrDefault((0x5008u, 68u), 1)),
            Heal = her.Heal with { CastChance = GearCasts.Chance(her.LifeMagic + (uint)Line(0x9010, MageTemplate.LifeMagic), 300) },
        };
    }

    private static readonly CreatureAttackTimes Times = CreatureAttackTimes.For(null);
    private static readonly CreaturePaces Paces = CreaturePaces.For(null);

    /// <summary>The reference packs of the log: the Tusker Abode's, the Tusker Barracks' and the Tusker Armory's.</summary>
    public static (string Ground, OutfitPack Pack)[] Packs() =>
    [
        ("tusker-abode", new OutfitPack("tusker-abode", [(Bestiary.All.Where(k => k.Identity.Name == "Tusker Redeemer").OrderBy(k => k.Wcid).First(), 3)], "harness") { IdleSeconds = 26 }),
        ("tusker-barracks", new OutfitPack("tusker-barracks", [(Bestiary.Find(1629)!, 6)], "harness") { IdleSeconds = 78 }),
        ("tusker-armory", new OutfitPack("tusker-armory", [(Bestiary.Find(11540)!, 12)], "harness") { IdleSeconds = 0 }),
    ];

    /// <summary>The four profiles of the log's visit: now, next 1, next 2 and the reach at Arcane Lore 260.</summary>
    public static List<OutfitProfile> Profiles() => Profiles(Base(), BodyArmour);

    /// <summary>The four profiles on another base sheet and body armour.</summary>
    public static List<OutfitProfile> Profiles(HerSheet her, double bodyArmour) => Profiles([(her, bodyArmour), (her, bodyArmour), (her, bodyArmour)]);

    /// <summary>
    /// The live visit's size (run m6r13b, step3-levelup.log 2026-12-11T10:59:50.348Z: every ground won with heals): the base sheet on the Tusker Abode, and on the Barracks and the Armory a sheet whose fight
    /// the healed chain plays and she survives (Barracks: 580 health, heals of 200, War Magic 350, body armour 450; Armory: 800 health, heals of 300, War Magic 350, body armour 1300). One sheet cannot do both
    /// here: the stand-in sheet's two fights are close at different numbers.
    /// </summary>
    public static List<OutfitProfile> LiveSized()
    {
        var b = Base();
        return Profiles([(b, BodyArmour), (b with { HealthMax = 580, Heal = b.Heal with { Heal = 200 }, WarMagic = 350 }, 450), (b with { HealthMax = 800, Heal = b.Heal with { Heal = 300 }, WarMagic = 350 }, 1300)]);
    }

    /// <summary>The four profiles, each ground on its own base sheet and body armour: the Abode's, the Barracks' and the Armory's.</summary>
    public static List<OutfitProfile> Profiles((HerSheet Her, double BodyArmour)[] byGround)
    {
        var packs = Packs();
        OutfitTerms Terms(int g) => new(GearJudgeMode.On, packs[g].Ground, (o, l) => SheetOf(o, l, byGround[g].Her, byGround[g].BodyArmour), sheet => OutfitScore.Fast(sheet, packs[g].Pack, Times, Paces));
        var now = Terms(0); // the visit gives the reach profile the now profile's terms
        return
        [
            new("now", packs[0].Ground, "the Tusker Abode", now, null),
            new("next 1", packs[1].Ground, "the Tusker Barracks", Terms(1), null),
            new("next 2", packs[2].Ground, "the Tusker Armory", Terms(2), null),
            new("reach", packs[0].Ground, "the Tusker Abode", now, 260),
        ];
    }
}
