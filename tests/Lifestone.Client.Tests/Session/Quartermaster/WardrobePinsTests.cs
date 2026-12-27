using System.Collections.Immutable;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The pins in the one wear judge (docs/instructions.md section 4, "Pins and keeps"): a piece the session's wardrobe holds pinned (<see cref="Wardrobe.StatePins"/>) is never taken off by her own choices, and its slot counts
/// as taken. Each case is judged with and without the pin on one state: the held caster's swap, the armour rule's replace, the wear pick's displacement and a ring side. A pinned piece the great-cantrip guard also keeps names
/// the guard first. A pin on a piece in no one's way changes no answer.
/// </summary>
/// <remarks>The pieces, their numbers and guids are test arguments (illustrative, not world data); the session is the climber at level 82 of <c>WearWhatWorksTests</c>, her caster session the level 6 climber of <c>WardrobeTests</c>.</remarks>
public sealed class WardrobePinsTests
{
    private const uint MajorFocus = 2574, MajorEndurance = 2573;
    private const uint ArmourType = 0x2, JewelleryType = 0x8;
    private const uint Chest = 0x200, ChestCoverage = 0x400;
    private const uint LeftFinger = 0x00040000, RightFinger = 0x00080000, Ring = LeftFinger | RightFinger;
    private const uint FlameBoltI = 27, Fire = 0x10;
    private const string Pinned = "is pinned (policy): never taken off";

    [Fact]
    public void The_armour_rule_and_the_wear_pick_never_take_a_pinned_piece_off_for_a_better_one()
    {
        // The state: a plain breastplate worn, one of eight times its armour in the pack
        var rig = Session();
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var worn = Piece(rig, "Worn Breastplate", ArmourType, Chest, ChestCoverage, Chest, Ints(armour: 100), null);
        var better = Piece(rig, "Better Breastplate", ArmourType, Chest, ChestCoverage, 0, Ints(armour: 800), null);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var wardrobe = Wardrobe.For(rig.State);
        foreach (var site in new Func<SelfEquipJudge>[] { () => wardrobe.JudgeOn(ground, spells), () => wardrobe.JudgeOn(ground, spells).WithWear(terms) })
        {
            wardrobe.StatePins(new HashSet<uint>(), 0);
            var free = site().Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills);
            Assert.True(free.Kind == SelfEquipKind.Replace && free.Replaces == worn, free.Why);

            wardrobe.StatePins(new HashSet<uint> { worn }, 1);
            var pinned = site().Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills);
            Assert.True(pinned.Kind == SelfEquipKind.None, pinned.Why);
            Assert.Contains($"the worn 'Worn Breastplate' 0x{worn:X8} {Pinned}; 'Better Breastplate' not worn", pinned.Why, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_pinned_piece_the_great_cantrip_guard_keeps_too_names_the_guard_first_then_the_pin()
    {
        // The state of WearWhatWorksTests case b: a worn breastplate casting Major Endurance she can activate, a plain one of twice the armour in the pack
        const string Guard = "casts a great cantrip useful to her and this piece casts none: never taken off for it";
        var rig = Session();
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var keeper = Piece(rig, "Tenassa Breastplate", ArmourType, Chest, ChestCoverage, Chest, LogInts(armour: 400), [MajorEndurance]);
        var plain = Piece(rig, "Plain Breastplate", ArmourType, Chest, ChestCoverage, 0, Ints(armour: 800), null);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var wardrobe = Wardrobe.For(rig.State);
        wardrobe.StatePins(new HashSet<uint> { keeper }, 1);
        foreach (var site in new[] { wardrobe.JudgeOn(ground, spells).WithWear(terms), wardrobe.JudgeOn(ground, spells) })
        {
            var choice = site.Judge(Held(rig, plain), SelfEquipJudge.Worn(rig.State), skills);
            Assert.True(choice.Kind == SelfEquipKind.None, choice.Why);
            Assert.Contains($"the worn 'Tenassa Breastplate' 0x{keeper:X8} {Guard}, and it is pinned (policy): never taken off", choice.Why, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_pinned_ring_side_counts_as_taken_so_the_other_side_comes_off_and_both_pinned_take_none()
    {
        // The state: a plain ring on each finger, a ring casting Major Focus in the pack: the wear pick puts it on in place of one
        var rig = Session();
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var right = Piece(rig, "Right Ring", JewelleryType, Ring, 0, RightFinger, Ints(armour: 0), null);
        var left = Piece(rig, "Left Ring", JewelleryType, Ring, 0, LeftFinger, Ints(armour: 0), null);
        var focus = Piece(rig, "Focus Ring", JewelleryType, Ring, 0, 0, Ints(armour: 0), [MajorFocus]);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var wardrobe = Wardrobe.For(rig.State);
        SelfEquipChoice Judge() => wardrobe.JudgeOn(ground, spells).WithWear(terms).Judge(Held(rig, focus), SelfEquipJudge.Worn(rig.State), skills);

        var free = Judge();
        Assert.True(free.Kind == SelfEquipKind.Replace && free.Displaced.Count <= 1 && free.Replaces is not 0, free.Why);
        var first = free.Replaces;
        var other = first == right ? left : right;

        wardrobe.StatePins(new HashSet<uint> { first }, 1);
        var one = Judge();
        Assert.True(one.Kind == SelfEquipKind.Replace && one.Replaces == other && one.Displaced.Count <= 1, one.Why);
        Assert.Equal(first == right ? LeftFinger : RightFinger, one.Location);

        wardrobe.StatePins(new HashSet<uint> { right, left }, 2);
        var both = Judge();
        Assert.True(both.Kind == SelfEquipKind.None, both.Why);
        Assert.Contains($"the worn 'Right Ring' 0x{right:X8} {Pinned}", both.Why, StringComparison.Ordinal);
        Assert.Contains($"the worn 'Left Ring' 0x{left:X8} {Pinned}", both.Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pinned_held_caster_is_never_swapped_by_the_pick_or_the_judge()
    {
        // The state: the level 6 climber on the outskirts (Flame Bolt I her bolt) wielding a plain wand, a fire sceptre of x1.3 on her element in the pack
        var rig = new VendorRig(1000, CasterClimber());
        rig.State.Self.Name = MageTemplate.ClimberName;
        rig.State.Policy = Policies.Climber();
        var spells = new Dictionary<uint, SpellInfo> { [FlameBoltI] = WorldActionRig.Spell(FlameBoltI, SpellType.Projectile) with { Name = "Flame Bolt I", Power = 1, BaseMana = 10 } };
        var ground = GroundCatalog.Get("holtburg-outskirts");
        var wand = Caster(rig, "Plain Wand", 0, 1.0, wielded: true);
        var sceptre = Caster(rig, "Fire Sceptre", Fire, 1.3);
        var wardrobe = Wardrobe.For(rig.State);
        wardrobe.StateGround(ground, spells);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);

        var pick = wardrobe.JudgeOn(ground, spells).BestCaster([Held(rig, sceptre)], SelfEquipJudge.Worn(rig.State), skills, out var why);
        Assert.True(pick is { Kind: SelfEquipKind.Swap } && pick.Guid == sceptre, why);
        Assert.Equal(SelfEquipKind.Swap, wardrobe.JudgeOn(ground, spells).Judge(Held(rig, sceptre), SelfEquipJudge.Worn(rig.State), skills).Kind);

        wardrobe.StatePins(new HashSet<uint> { wand }, 1);
        Assert.Null(wardrobe.JudgeOn(ground, spells).BestCaster([Held(rig, sceptre)], SelfEquipJudge.Worn(rig.State), skills, out var pinnedWhy));
        Assert.Equal($"gear: caster pick: the held caster 'Plain Wand' 0x{wand:X8} is pinned (policy): never swapped", pinnedWhy);
        var judged = wardrobe.JudgeOn(ground, spells).Judge(Held(rig, sceptre), SelfEquipJudge.Worn(rig.State), skills);
        Assert.Equal((SelfEquipKind.None, $"the held caster 'Plain Wand' 0x{wand:X8} is pinned (policy): never swapped; 'Fire Sceptre' not worn"), (judged.Kind, judged.Why));
    }

    [Fact]
    public void A_role_that_keeps_its_first_armour_wears_no_better_piece_in_its_place_and_another_role_does()
    {
        // The state: the starting chest's hauberk worn, a breastplate of more than six times its armour in the pack, and no pin stated
        foreach (var (policy, keeps) in new[] { (Policies.Climber(), false), (Policies.Swordsman(), true) })
        {
            var rig = Session();
            rig.State.Policy = policy;
            var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
            var hauberk = Piece(rig, "Pathwarden Plate Hauberk", ArmourType, Chest, ChestCoverage, Chest, Ints(armour: 120), null, wcid: ArmourSet.FirstOf(CharacterRole.Fighter)!.Pieces[0].Wcid);
            var better = Piece(rig, "Better Breastplate", ArmourType, Chest, ChestCoverage, 0, Ints(armour: 800), null);
            var skills = new QualitiesSkills(rig.State.Self.Qualities);
            var wardrobe = Wardrobe.For(rig.State);
            foreach (var judge in new[] { wardrobe.JudgeOn(ground, spells), wardrobe.JudgeOn(ground, spells).WithWear(terms) })
            {
                var choice = judge.Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills);
                Assert.True(choice.Kind == (keeps ? SelfEquipKind.None : SelfEquipKind.Replace), choice.Why);
            }

            Assert.Equal((keeps, false), (wardrobe.IsPinned(hauberk), wardrobe.IsPinned(better)));
            Assert.Equal(keeps ? Chest : 0, wardrobe.PinnedMask());
        }
    }

    [Fact]
    public void A_pin_on_a_piece_in_no_ones_way_changes_no_answer()
    {
        var rig = Session();
        var (ground, spells, terms) = (GroundCatalog.Get("tusker-abode"), Spells(), AbodeTerms());
        var worn = Piece(rig, "Worn Breastplate", ArmourType, Chest, ChestCoverage, Chest, Ints(armour: 100), null);
        var ring = Piece(rig, "Right Ring", JewelleryType, Ring, 0, RightFinger, Ints(armour: 0), null);
        var better = Piece(rig, "Better Breastplate", ArmourType, Chest, ChestCoverage, 0, Ints(armour: 800), null);
        var skills = new QualitiesSkills(rig.State.Self.Qualities);
        var wardrobe = Wardrobe.For(rig.State);
        var before = (wardrobe.JudgeOn(ground, spells).Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills), wardrobe.JudgeOn(ground, spells).WithWear(terms).Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills));

        wardrobe.StatePins(new HashSet<uint> { ring }, 1);
        var after = (wardrobe.JudgeOn(ground, spells).Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills), wardrobe.JudgeOn(ground, spells).WithWear(terms).Judge(Held(rig, better), SelfEquipJudge.Worn(rig.State), skills));
        Assert.Equal((before.Item1.Kind, before.Item1.Why, before.Item2.Kind, before.Item2.Why), (after.Item1.Kind, after.Item1.Why, after.Item2.Kind, after.Item2.Why));
        Assert.Equal(worn, before.Item1.Replaces);
    }

    /// <summary>The wear pick's terms of the Abode rung, as <c>WearWhatWorksTests</c> states them.</summary>
    private static WearTerms AbodeTerms()
    {
        var ladder = LadderLoader.WarMage;
        return new WearTerms(ladder.WearScore, new CasterTerms(ladder.CasterScore, new CasterBolt("Flame Bolt V", 25, 200), CasterAuras.None), 171, ladder.RungFor(49).Health!.Hitter, ArmourLines.Of(ladder.GateOf("abode"))) { Capacity = 17_250 };
    }

    private static Dictionary<uint, SpellInfo> Spells() => new()
    {
        [MajorFocus] = WorldActionRig.Spell(MajorFocus, SpellType.Enchantment) with { Name = "Major Focus" },
        [MajorEndurance] = WorldActionRig.Spell(MajorEndurance, SpellType.Enchantment) with { Name = "Major Endurance" },
    };

    /// <summary>The climber at level 82 of <c>WearWhatWorksTests</c>: Arcane Lore 275, War Magic specialised, Quickness and Coordination 225.</summary>
    private static VendorRig Session()
    {
        var rig = new VendorRig(1000, new PlayerDescriptionMsg
        {
            IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, 82).Add(SelfEquipJudge.HeritageGroupInt, 1),
            Attributes =
            [
                new AttributeDesc(MageTemplate.Strength, 0, 100, 0), new AttributeDesc(MageTemplate.Endurance, 0, 100, 0), new AttributeDesc(MageTemplate.Quickness, 0, 225, 0),
                new AttributeDesc(MageTemplate.Coordination, 0, 225, 0), new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0),
            ],
            Skills =
            [
                new SkillDesc(MageTemplate.WarMagic, 329, 1, 3u, 0, 0u, 0, 0), new SkillDesc(MageTemplate.ArcaneLore, 242, 1, 2u, 0, 0u, 0, 0), new SkillDesc(MageTemplate.ManaConversion, 253, 1, 2u, 0, 0u, 0, 0),
            ],
        });
        rig.State.Self.Name = MageTemplate.ClimberName;
        rig.State.Policy = Policies.Climber();
        return rig;
    }

    /// <summary>The level 6 climber of <c>WardrobeTests</c>: Focus and Self 100, War Magic trained with 35 ranks, Mana Conversion trained, Flame Bolt I in the book.</summary>
    private static PlayerDescriptionMsg CasterClimber() => new()
    {
        IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, 6),
        Attributes = [new AttributeDesc(1, 0, 100, 0), new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0)],
        Skills = [new SkillDesc(MageTemplate.WarMagic, 35, 1, 2u, 0, 0u, 0, 0), new SkillDesc(MageTemplate.ManaConversion, 0, 1, 2u, 0, 0u, 0, 0)],
        Spells = ImmutableDictionary<uint, float>.Empty.Add(FlameBoltI, 2f),
    };

    /// <summary>A piece's appraisal numbers: its armour level, burden 400, mana 600 of 600 and no ItemDifficulty.</summary>
    private static Dictionary<uint, int> Ints(int armour)
    {
        var ints = new Dictionary<uint, int> { [5] = 400, [AppraisalIds.ManaCurrent] = 600, [AppraisalIds.ManaMax] = 600 };
        if (armour > 0)
        {
            ints[28] = armour;
        }

        return ints;
    }

    /// <summary>The live log's piece as <c>WearWhatWorksTests</c> rebuilt it, with no limit on a skill: ItemDifficulty 240, met by her Arcane Lore 275.</summary>
    private static Dictionary<uint, int> LogInts(int armour)
    {
        var ints = Ints(armour);
        ints[AppraisalIds.ArcaneLore] = 240;
        return ints;
    }

    private static uint _event = 13_000;

    private static uint Caster(VendorRig rig, string name, uint element, double bonus, bool wielded = false) =>
        Piece(rig, name, SelfEquipJudge.CasterType, SelfEquipJudge.Held, 0, wielded ? SelfEquipJudge.Held : 0, element == 0 ? [] : new() { [SelfEquipJudge.DamageTypeInt] = (int)element }, null, new() { [AppraisalIds.ElementalDamageMod] = bonus });

    /// <summary>A piece she holds, appraised: in the main pack, or worn at <paramref name="wornAt"/>.</summary>
    private static uint Piece(VendorRig rig, string name, uint itemType, uint valid, uint coverage, uint wornAt, Dictionary<uint, int> ints, uint[]? spells, Dictionary<uint, double>? floats = null, uint wcid = 9_301)
    {
        var guid = rig.NextGuid();
        rig.Arrive(guid, name, wcid, itemType, 200, validLocations: valid, priority: coverage == 0 ? null : coverage); // 9301: a weenie class no ground's stock, kit or quest names
        rig.Put(guid);
        if (wornAt != 0)
        {
            rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)wornAt));
        }

        rig.Tick();
        rig.R.H.R.Reducer.OnIdentifyResponse(rig.R.H.R.Context, new GameEventHeader(VendorRig.Player, ++_event, 0x00C9), new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable | (spells is null ? 0 : IdentifyResponseFlags.SpellBook),
            true,
            ints.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            (floats ?? new Dictionary<uint, double> { [13] = 1, [14] = 1, [15] = 1, [16] = 1, [17] = 1, [18] = 1, [19] = 1 }).ToImmutableDictionary(), // unlisted floats: the protections read at 1
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [.. spells ?? []],
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null));
        return guid;
    }

    private static GearCandidate Held(VendorRig rig, uint guid) => SelfEquipJudge.CandidateOf(rig.State, rig.State.Objects.TryGet(guid, out var o) ? o : throw new InvalidOperationException("no such piece"));
}
