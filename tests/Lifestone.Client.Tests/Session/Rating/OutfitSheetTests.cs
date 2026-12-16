using System.Collections.Immutable;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;
using Lifestone.Data.Animation;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The sheet of an outfit she is not wearing (<see cref="OutfitSheet"/>) and the live read it shares (<see cref="HerSheetLive"/>). Table tests that draw nothing: her state, the pieces and the spell rows are written here; the cantrips' values
/// are the world table's extract (<see cref="AceCantripStatMods"/>).
/// </summary>
public sealed class OutfitSheetTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private const uint Her = 0x50000001;
    private const uint Gauntlets = 0x80000101, Ring = 0x80000103, OtherRing = 0x80000104, NewGauntlets = 0x80000105, Gloves = 0x80000106;
    private const uint HandWear = 0x20, LeftRing = 0x40000, RightRing = 0x80000; // EquipMask
    private const uint Hands = 0x8000; // CoverageMask
    private const uint Cold = 0x8; // DamageType
    private const uint ArmourType = 0x2, JewelleryType = 0x8;

    // the extract's spell ids (ace-world-cantrip-stat-mods.json)
    private const uint MinorWar = 2569, MajorWar = 2534, MajorFocus = 2574, MajorEndurance = 2573, MajorFrostWard = 2612, MinorArmor = 2578, MajorArmor = 2571, MajorQuickness = 2575;

    // her own buffs in the live registry (ids and categories of this test's own table)
    private const ushort FocusSelf = 1428, ColdProtection = 1426, ArmorSelf = 1410;

    /// <summary>A spell row of this test's table: the cantrips' categories by line, a higher tier a higher power.</summary>
    private static SpellInfo Spell(uint id, uint category, uint power, MagicSchool school) => new()
    {
        Id = id, Name = AceCantripStatMods.Of(id)?.Name ?? "spell " + id, Description = string.Empty, School = school, IconId = 0, Category = category, Flags = default, BaseMana = 0, BaseRangeConstant = 0, BaseRangeMod = 0,
        Power = power, SpellEconomyMod = 0, FormulaVersion = 0, ComponentLoss = 0, MetaSpellType = default, MetaSpellId = 0, EncryptedFormula = [], Formula = [], CasterEffect = default, TargetEffect = default, FizzleEffect = default,
        RecoveryInterval = 0, RecoveryAmount = 0, DisplayOrder = 0, NonComponentTargetType = 0, ManaMod = 0,
    };

    private static readonly Dictionary<uint, SpellInfo> Table = new()
    {
        [MinorWar] = Spell(MinorWar, 9001, 50, MagicSchool.CreatureEnchantment),
        [MajorWar] = Spell(MajorWar, 9001, 150, MagicSchool.CreatureEnchantment),
        [MajorFocus] = Spell(MajorFocus, 9002, 150, MagicSchool.CreatureEnchantment),
        [MajorEndurance] = Spell(MajorEndurance, 9003, 150, MagicSchool.CreatureEnchantment),
        [MajorFrostWard] = Spell(MajorFrostWard, 9004, 150, MagicSchool.LifeMagic),
        [MinorArmor] = Spell(MinorArmor, 9005, 50, MagicSchool.LifeMagic),
        [MajorArmor] = Spell(MajorArmor, 9005, 150, MagicSchool.LifeMagic),
        [MajorQuickness] = Spell(MajorQuickness, 9006, 150, MagicSchool.CreatureEnchantment),
    };

    private static HerTables Tables() => new(id => Table.GetValueOrDefault(id));

    private static EnchantmentDesc Row(ushort spell, ushort category, uint power, uint caster, uint type, uint key, float value) =>
        new(spell, 1, category, 0, power, 0, -1, caster, 0, 0, 0, type, key, value, 0, (type & EnchantmentRules.Multiplicative) != 0 ? EnchantmentBucket.Multiplicative : EnchantmentBucket.Additive);

    /// <summary>An appraised piece: its armour level, its protections (one factor for every type), its spells, its item mana.</summary>
    private static Appraisal Appraised(uint guid, int armour, uint[] spells, int mana = 1000, int difficulty = 0)
    {
        var ints = new Dictionary<uint, int> { [28] = armour, [5] = 200, [107] = mana, [108] = 1000 };
        if (difficulty > 0)
        {
            ints[AppraisalIds.ArcaneLore] = difficulty;
        }

        return new(
            new IdentifyResponseMsg(
                guid,
                IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.SpellBook | IdentifyResponseFlags.ArmorProfile,
                true,
                ints.ToImmutableDictionary(),
                ImmutableDictionary<uint, long>.Empty,
                ImmutableDictionary<uint, bool>.Empty,
                ImmutableDictionary<uint, double>.Empty,
                ImmutableDictionary<uint, string>.Empty,
                ImmutableDictionary<uint, uint>.Empty,
                [.. spells],
                new AppraisalArmorProfile(1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f),
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            1,
            0);
    }

    private static WornPiece GauntletsOf(int armour, params uint[] spells) => new(Gauntlets, "Test Gauntlets", ArmourType, HandWear, Hands, Appraised(Gauntlets, armour, spells));

    private static WornPiece RingOf(params uint[] spells) => new(Ring, "Test Ring", JewelleryType, LeftRing, 0, Appraised(Ring, 0, spells));

    private static WornPiece OtherRingOf(params uint[] spells) => new(OtherRing, "Other Ring", JewelleryType, RightRing, 0, Appraised(OtherRing, 0, spells));

    private static WorldObject Item(uint guid, string name, uint itemType)
    {
        var weenie = new WeenieDesc { Header = WeenieHeaderFlags.None, Name = name, WeenieClassId = 100, IconId = 0x06000001, ItemType = itemType, ObjectDescriptionFlags = 0 };
        var physics = new PhysicsDesc { Flags = PhysicsDescFlags.None, State = PhysicsState.None, Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1) };
        return new WorldObject(new CreateObjectMsg(guid, ModelData.Empty, physics, weenie), isSelf: false, createdAt: 0);
    }

    /// <summary>
    /// A mage at level 60 with her own buffs on her (Focus Self +35, Cold Protection x0.5, Armor Self +150), wearing <paramref name="worn"/>. A worn piece lit on her has its spells in her registry, cast by it.
    /// </summary>
    private static GameState Mage(params (WornPiece Piece, bool Lit)[] worn)
    {
        var state = new GameState();
        var q = state.Self.Qualities;
        state.Self.Name = "Outfit Mage";
        state.Self.Guid = Her;
        q.IsKnown = true;
        q.Ints[25] = 60; // PropertyInt.Level
        foreach (var attribute in new[] { MageTemplate.Strength, MageTemplate.Endurance, MageTemplate.Coordination, MageTemplate.Quickness, MageTemplate.Focus, MageTemplate.Self })
        {
            q.Attributes[attribute] = new AttributeDesc(attribute, 90, 100, 0);
        }

        q.Vitals[MageTemplate.MaxHealth] = new VitalDesc(MageTemplate.MaxHealth, 120, 0, 0, 200);
        q.Vitals[MageTemplate.MaxStamina] = new VitalDesc(MageTemplate.MaxStamina, 120, 0, 0, 300);
        q.Vitals[MageTemplate.MaxMana] = new VitalDesc(MageTemplate.MaxMana, 120, 0, 0, 300);
        foreach (var skill in new[] { MageTemplate.WarMagic, MageTemplate.LifeMagic, MageTemplate.CreatureEnchantment, MageTemplate.ManaConversion, MageTemplate.MeleeDefense, MageTemplate.MagicDefense, MageTemplate.Run, MageTemplate.ArcaneLore })
        {
            q.Skills[skill] = new SkillDesc(skill, 150, 1, 3u, 0, 10u, 0, 0);
        }

        var registry = new List<EnchantmentDesc>
        {
            Row(FocusSelf, 1, 300, Her, 0x9001, MageTemplate.Focus, 35),
            Row(ColdProtection, 2, 300, Her, 0x5008, 68, 0.5f),
            Row(ArmorSelf, 3, 300, Her, 0xA080, 0, 150),
        };
        foreach (var (piece, lit) in worn)
        {
            state.Objects.Set(Item(piece.Guid, piece.Name, piece.ItemType));
            state.Self.Inventory.Equip(piece.Guid, piece.Location, piece.Coverage);
            state.Appraisals.Add(MessageOf(piece), 0);
            if (lit)
            {
                registry.AddRange(piece.Appraisal!.Spells.Select(id => RowOf(id, piece.Guid)));
            }
        }

        q.Enchantments = [.. registry];
        return state;
    }

    private static IdentifyResponseMsg MessageOf(WornPiece piece) => new(
        piece.Guid,
        piece.Appraisal!.Flags,
        true,
        piece.Appraisal.Ints.ToImmutableDictionary(),
        ImmutableDictionary<uint, long>.Empty,
        ImmutableDictionary<uint, bool>.Empty,
        ImmutableDictionary<uint, double>.Empty,
        ImmutableDictionary<uint, string>.Empty,
        ImmutableDictionary<uint, uint>.Empty,
        piece.Appraisal.SpellBook,
        piece.Appraisal.Armor,
        null,
        null,
        null,
        null,
        null,
        null,
        null);

    /// <summary>The row ACE puts on her for a lit cantrip of a worn piece: the extract's type, key and value under this table's category and power.</summary>
    private static EnchantmentDesc RowOf(uint id, uint caster)
    {
        var mod = AceCantripStatMods.Of(id)!.Value;
        var spell = Table[id];
        return Row((ushort)id, (ushort)spell.Category, spell.Power, caster, mod.Type, mod.Key, (float)mod.Value);
    }

    private static HerSheet Wearing(GameState state, int? loreAt, params WornPiece[] outfit) => OutfitSheet.With(state, Tables(), 0, outfit, loreAt);

    private static string Json(HerSheet sheet) => HerSheetJson.Write(sheet);

    private static int Part(string name) => ArmorReport.HitShares.Select((p, i) => (p.Part, i)).Single(p => p.Part == name).i;

    [Fact]
    public void FromState_reads_the_same_sheet_after_the_split()
    {
        var gauntlets = GauntletsOf(120, MajorWar, MajorFrostWard);
        var state = Mage((gauntlets, true));
        var q = state.Self.Qualities;
        var sheet = HerSheetLive.FromState(state, Tables(), 0);

        // each field from the reads the sheet always made (the same values as before the split, checked against a dump of the old code on this state)
        Assert.Equal((uint)new QualitiesSkills(q).Current(MageTemplate.WarMagic)!, sheet.WarMagic);
        Assert.Equal(279u, sheet.WarMagic); // Focus Self and the gauntlets' Major War Magic Aptitude in
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var health));
        Assert.Equal(health, sheet.HealthMax);
        Assert.Equal(DefenceRead.Of(q), sheet.Defence);
        Assert.Equal(150, sheet.BodyArmour);
        Assert.Equal(0.5 * 0.85f, sheet.Resistance[RatingElements.IndexOfBits(Cold)], 12); // Cold Protection x0.5 and the ward x0.85, two categories
        Assert.Equal(120 + 150, sheet.ArmourLevels[(RatingElements.IndexOfBits(Cold) * ArmorReport.HitShares.Count) + Part("hand")], 6);

        // the outfit she wears is the sheet she has, and taking it off is the sheet of her with nothing on
        Assert.Equal(Json(sheet), Json(Wearing(state, null, gauntlets)));
        Assert.Equal(Json(HerSheetLive.FromState(Mage(), Tables(), 0)), Json(Wearing(state, null)));
    }

    [Fact]
    public void A_frozen_frame_reads_the_live_sheet_and_keeps_it_while_the_state_changes()
    {
        var gauntlets = GauntletsOf(120, MajorWar, MajorFrostWard);
        var state = Mage((gauntlets, true));
        var frame = HerFrame.Frozen(state, 0, [Ring, OtherRing, NewGauntlets]);
        WornPiece[][] outfits = [[gauntlets], [], [RingOf(MajorWar)], [gauntlets, RingOf(MajorFocus), OtherRingOf(MinorWar)], [GauntletsOf(140, MajorArmor) with { Guid = NewGauntlets }]];
        foreach (var lore in new int?[] { null, 400 })
        {
            foreach (var outfit in outfits)
            {
                Assert.Equal(Json(Wearing(state, lore, outfit)), Json(OutfitSheet.With(frame, Tables(), outfit, lore)));
            }
        }

        var before = Json(OutfitSheet.With(frame, Tables(), [RingOf(MajorWar)], null));
        var q = state.Self.Qualities;
        q.Enchantments = [.. q.Enchantments, Row((ushort)MajorWar, 9001, 150, Her, 0x9010, MageTemplate.WarMagic, 30)];
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 250, 1, 3u, 0, 10u, 0, 0);
        Assert.NotEqual(before, Json(Wearing(state, null, RingOf(MajorWar))));
        Assert.Equal(before, Json(OutfitSheet.With(frame, Tables(), [RingOf(MajorWar)], null)));

        // a piece the frame did not list is named, never read as holding no lines
        var unlisted = Assert.Throws<InvalidOperationException>(() => OutfitSheet.With(frame, Tables(), [GauntletsOf(140) with { Guid = Gloves }], null));
        Assert.StartsWith(HerFrame.UnlistedTodo, unlisted.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_piece_of_a_line_changes_no_number()
    {
        var state = Mage();
        var bare = Wearing(state, null);
        var one = Wearing(state, null, RingOf(MajorWar));
        Assert.Equal(bare.WarMagic + 15, one.WarMagic); // the extract's Major War Magic Aptitude
        Assert.Equal(Json(one), Json(Wearing(state, null, RingOf(MajorWar), OtherRingOf(MajorWar))));
        Assert.Equal(Json(one), Json(Wearing(state, null, RingOf(MajorWar), OtherRingOf(MinorWar))));

        // and against a piece already lit on her: the Major she wears holds against a Minor going on, and a Major going on lifts her Minor by the difference
        var wearsMajor = Mage((RingOf(MajorWar), true));
        Assert.Equal(one.WarMagic, Wearing(wearsMajor, null, RingOf(MajorWar), OtherRingOf(MinorWar)).WarMagic);
        var wearsMinor = Mage((OtherRingOf(MinorWar), true));
        Assert.Equal(bare.WarMagic + 5, Wearing(wearsMinor, null, OtherRingOf(MinorWar)).WarMagic);
        Assert.Equal(one.WarMagic, Wearing(wearsMinor, null, OtherRingOf(MinorWar), RingOf(MajorWar)).WarMagic);
    }

    [Fact]
    public void A_ward_cuts_its_own_damage_type_and_no_other()
    {
        var state = Mage();
        var bare = Wearing(state, null);
        var ward = Wearing(state, null, RingOf(MajorFrostWard));
        var cold = RatingElements.IndexOfBits(Cold);
        for (var e = 0; e < RatingElements.Count; e++)
        {
            Assert.Equal(e == cold ? bare.Resistance[e] * 0.85f : bare.Resistance[e], ward.Resistance[e], 12); // the extract's Major Frost Ward, on her Cold Protection
        }

        Assert.Equal(bare.Armour.ToArray(), ward.Armour.ToArray());
        Assert.Equal(bare.WarMagic, ward.WarMagic);
    }

    [Fact]
    public void Armour_on_a_part_changes_strikes_and_no_spell()
    {
        var state = Mage();
        var bare = Wearing(state, null, GauntletsOf(0));
        var plated = Wearing(state, null, GauntletsOf(120));
        var hand = Part("hand");
        for (var i = 0; i < bare.Armour.Length; i++)
        {
            var onHand = i % ArmorReport.HitShares.Count == hand;
            Assert.True(onHand ? plated.Armour[i] < bare.Armour[i] : plated.Armour[i] == bare.Armour[i], $"armour factor {i}: {bare.Armour[i]} to {plated.Armour[i]}");
        }

        Assert.Equal(bare.Resistance.ToArray(), plated.Resistance.ToArray());
        Assert.Equal(bare.Defence, plated.Defence);
        Assert.Equal(bare.BodyArmour, plated.BodyArmour);

        // a body-armour cantrip adds to every part by the extract's value, its line's top layer once, beside her Armor Self
        var armour = Wearing(state, null, RingOf(MajorArmor), OtherRingOf(MinorArmor));
        Assert.Equal(bare.BodyArmour + 40, armour.BodyArmour);
        Assert.All(Enumerable.Range(0, bare.Armour.Length), i => Assert.True(armour.Armour[i] < bare.Armour[i]));
        Assert.Equal(bare.Resistance.ToArray(), armour.Resistance.ToArray());
    }

    [Fact]
    public void An_attribute_cantrip_reaches_skills_and_vitals_by_the_formula_tables()
    {
        var state = Mage();
        var q = state.Self.Qualities;
        var bare = Wearing(state, null);

        // the same row in her registry, read by the client's skill and vital tables
        var focus = Wearing(state, null, RingOf(MajorFocus));
        var withFocus = new QualitiesSkills(q, q.Enchantments.Add(RowOf(MajorFocus, Ring)));
        Assert.Equal((uint)withFocus.Current(MageTemplate.WarMagic)!, focus.WarMagic);
        Assert.Equal((uint)withFocus.Current(MageTemplate.ManaConversion)!, focus.ManaConversion);
        Assert.True(focus.WarMagic > bare.WarMagic && focus.WarMagic - bare.WarMagic < 15, "a fifteen-point Focus reaches War Magic through (Focus + Self) / 4");
        Assert.Equal(bare.HealthMax, focus.HealthMax);

        var endurance = Wearing(state, null, RingOf(MajorEndurance));
        Assert.True(q.TryGetAttributeLevels(MageTemplate.Endurance, out _, out var raw));
        Assert.Equal(bare.StaminaMax + 15, endurance.StaminaMax); // stamina's bonus is Endurance
        Assert.Equal(bare.HealthMax + ((raw + 15 + 1) / 2) - ((raw + 1) / 2), endurance.HealthMax); // health's is (Endurance + 1) / 2
        Assert.Equal(bare.WarMagic, endurance.WarMagic);
    }

    [Fact]
    public void A_Quickness_cantrip_reaches_the_defences_and_the_run_by_the_attribute_formulas()
    {
        var state = Mage();
        var q = state.Self.Qualities;
        var bare = Wearing(state, null);
        var quick = Wearing(state, null, RingOf(MajorQuickness));

        // the same row in her registry, read by the skill formulas: Melee Defense (Coordination + Quickness) / 3, Missile Defense / 5 (the dats' SkillTable), Run on Quickness; Magic Defense (Focus + Self) / 7 does not move
        var over = q.Enchantments.Add(RowOf(MajorQuickness, Ring));
        Assert.Equal(DefenceRead.Over(q, over), quick.Defence);
        Assert.Equal(bare.Defence.Melee + 5, quick.Defence.Melee); // 15 / 3
        Assert.Equal(bare.Defence.Missile + 3, quick.Defence.Missile); // 15 / 5
        Assert.Equal(bare.Defence.Magic, quick.Defence.Magic);
        Assert.True(quick.RunSpeed > bare.RunSpeed, $"run speed {bare.RunSpeed} to {quick.RunSpeed}");
    }

    [Fact]
    public void A_dark_piece_adds_its_armour_and_no_spell()
    {
        var state = Mage();
        var plain = Wearing(state, null, GauntletsOf(120));
        var dry = new WornPiece(Gauntlets, "Test Gauntlets", ArmourType, HandWear, Hands, Appraised(Gauntlets, 120, [MajorWar, MajorFrostWard], mana: 0));
        Assert.Equal(Json(plain), Json(Wearing(state, null, dry)));

        // a piece her Arcane Lore cannot light is dark at her lore, and lit at a lore that meets it
        var lore = new QualitiesSkills(state.Self.Qualities).Current(MageTemplate.ArcaneLore)!.Value;
        var hard = new WornPiece(Gauntlets, "Test Gauntlets", ArmourType, HandWear, Hands, Appraised(Gauntlets, 120, [MajorWar], difficulty: lore + 10));
        Assert.Equal(Json(plain), Json(Wearing(state, null, hard)));
        Assert.Equal(plain.WarMagic + 15, Wearing(state, lore + 10, hard).WarMagic);
        Assert.Equal(plain.Armour.ToArray(), Wearing(state, lore + 10, hard).Armour.ToArray());
    }

    [Fact]
    public void A_new_armour_piece_counts_her_impenetrability_line()
    {
        // her buff pass has her Impenetrability line on the gauntlets she wears (the ledger); a new pair, and a pair of plain gloves, the ledger holds nothing for
        var worn = GauntletsOf(120);
        var state = Mage((worn, true));
        var line = ArenaProfile.LineNamed("Impenetrability")!.Spells[^1].Id;
        var impenetrability = GearScore.StatOf(line)!.Value.Value;
        ArmourBuffLedger.For(state).RecordPresent(Gauntlets, "Impenetrability", line);
        var hand = (RatingElements.IndexOfBits(Cold) * ArmorReport.HitShares.Count) + Part("hand");
        Assert.Equal(120 + impenetrability + 150, Wearing(state, null, worn).ArmourLevels[hand], 6); // the piece the ledger holds it on, Armor Self 150 beside

        // a new armour piece carries her line as the one she wears does (WearScore.DamageFactor's rule)
        var fresh = new WornPiece(NewGauntlets, "New Gauntlets", ArmourType, HandWear, Hands, Appraised(NewGauntlets, 120, []));
        Assert.Equal(120 + impenetrability + 150, Wearing(state, null, fresh).ArmourLevels[hand], 6);
    }

    [Fact]
    public void A_new_piece_of_clothing_carries_her_impenetrability_line_as_the_tunic_she_wears_does()
    {
        // her buff pass enchants every worn piece of armour or clothing (BuffCycle.CollectExpected), a level-0 tunic among them: the ledger holds her line on it. A shirt she does not wear yet is weighed against it
        // with the same line, or the swap is scored against an outfit that lacks the armour the pass would give it (a Poet's Shirt over the Tunic: ClothingPriority 0x68 over 0x28, both ArmorLevel 0).
        const uint Tunic = 0x800003E0, Shirt = 0x80006954, ChestWear = 0x2, Underwear = 0x28, ShirtUnderwear = 0x68, ClothingType = 0x4;
        var tunic = new WornPiece(Tunic, "Tunic", ClothingType, ChestWear, Underwear, Appraised(Tunic, 0, []));
        var state = Mage((tunic, true));
        var line = ArenaProfile.LineNamed("Impenetrability")!.Spells[^1].Id;
        var impenetrability = GearScore.StatOf(line)!.Value.Value;
        ArmourBuffLedger.For(state).RecordPresent(Tunic, "Impenetrability", line);
        var chest = (RatingElements.IndexOfBits(Cold) * ArmorReport.HitShares.Count) + Part("chest");
        var worn = Wearing(state, null, tunic).ArmourLevels[chest];
        Assert.Equal(impenetrability + 150, worn, 6);

        var shirt = new WornPiece(Shirt, "Poet's Shirt", ClothingType, ChestWear, ShirtUnderwear, Appraised(Shirt, 0, []));
        Assert.Equal(worn, Wearing(state, null, shirt).ArmourLevels[chest], 6);
    }
    [Fact]
    [Trait("Tier", "Timing")] // a wall-clock read: the outfit search's cost a sheet (OutfitSearch.WaitSeconds), reported, never asserted
    public void An_outfit_sheet_is_timed_for_the_search()
    {
        var state = Mage((GauntletsOf(120, MajorWar), true), (RingOf(MajorFocus), true));
        var outfits = new[] { new[] { GauntletsOf(120, MajorWar) }, [GauntletsOf(150, MajorWar, MajorFrostWard), RingOf(MajorFocus)], [RingOf(MajorEndurance), OtherRingOf(MajorArmor)] };
        _ = Wearing(state, null, outfits[0]);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        const int Builds = 300;
        for (var i = 0; i < Builds; i++)
        {
            _ = Wearing(state, i % 2 == 0 ? null : 300, outfits[i % outfits.Length]);
        }

        output.WriteLine($"{Builds} outfit sheets in {clock.Elapsed.TotalMilliseconds:0} ms: {clock.Elapsed.TotalMilliseconds / Builds:0.###} ms a sheet");
    }
}
