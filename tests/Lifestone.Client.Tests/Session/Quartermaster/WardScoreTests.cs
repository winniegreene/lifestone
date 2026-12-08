using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Rating;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// A ward is a line of the outfit score (docs/rating.md section 14, "The sale asks the score"): the dat's SpellTable gives a ward and a protection two spell categories, so both stand and multiply, and a Bludgeoning Ward raises the
/// fast score against the Armored Tusker (weenie 11540, bludgeon: its <c>DamageTypes</c> 0x4) while a Frost Ward does not. Needs the retail dats (skipped without them). The values are the world table's
/// (<c>SELECT id, name, stat_Mod_Type, stat_Mod_Key, stat_Mod_Val FROM ace_world.spell WHERE id IN (1023, 2610, 2612, 2617)</c>: 1023 x0.4, 2610 x0.85, 2612 x0.85, 2617 x0.9, each type 0x5008).
/// </summary>
public sealed class WardScoreTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint MajorBludgeonWard = 2610, MinorBludgeonWard = 2617, MajorFrostWard = 2612, BludgeonProtectionSelf6 = 1023;
    private const uint Her = 0x50000001, Ring = 0x80000103;
    private const uint Bludgeon = 0x4, Cold = 0x8;

    [RequiresDatsFact]
    public void A_ward_and_a_protection_are_two_categories_so_both_stand()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var (major, minor, protection) = (spells[MajorBludgeonWard], spells[MinorBludgeonWard], spells[BludgeonProtectionSelf6]);
        output.WriteLine($"{major.Name}: category {major.Category}, power {major.Power}; {minor.Name}: category {minor.Category}, power {minor.Power}; {protection.Name}: category {protection.Category}, power {protection.Power}");

        // a Minor and a Major ward share one line (the higher power stands); the Protection Self line is another, so ACE's top layer of each multiplies (EnchantmentManager.GetProtectionResistanceMod)
        Assert.Equal(major.Category, minor.Category);
        Assert.NotEqual(major.Category, protection.Category);
        Assert.True(major.Power > minor.Power);

        // and the client's read of her registry multiplies them the same way
        Row[] both = [new(BludgeonProtectionSelf6, protection, Her, 0.4f), new(MajorBludgeonWard, major, Ring, 0.85f)];
        Assert.Equal(0.4f * 0.85f, FightLines.ResistanceMod([.. both.Select(r => r.Desc)], FightLines.ResistanceKey(Bludgeon)), 6);
    }

    [RequiresDatsFact]
    public void A_bludgeoning_ward_raises_the_score_against_the_armored_tusker_and_a_frost_ward_does_not()
    {
        var spells = SpellTableData.Load(fixture.Dats).Spells;
        var tables = new HerTables(id => spells.GetValueOrDefault(id));
        var state = Mage(new Row(BludgeonProtectionSelf6, spells[BludgeonProtectionSelf6], Her, 0.4f));
        HerSheet Wearing(params uint[] ward) => OutfitSheet.With(state, tables, 0, ward.Length == 0 ? [] : [RingOf(ward)], null);
        var (bare, bludgeon, frost) = (Wearing(), Wearing(MajorBludgeonWard), Wearing(MajorFrostWard));
        var (b, c) = (RatingElements.IndexOfBits(Bludgeon), RatingElements.IndexOfBits(Cold));

        // the outfit's sheet: the ward stands beside her Protection Self VI on its own type and on no other
        Assert.Equal(0.4f, bare.Resistance[b], 6);
        Assert.Equal(0.4f * 0.85f, bludgeon.Resistance[b], 6);
        Assert.Equal(bare.Resistance.ToArray(), frost.Resistance.ToArray()); // her cold resistance is her natural one, x0.7, which the Frost Ward's x0.85 does not beat
        Assert.Equal(bare.Resistance[c], bludgeon.Resistance[c]);

        // the fast score on one Armored Tusker: the synthetic sheet's fight (no number of it is a game fact) with each outfit's resistances
        var tusker = Bestiary.Find(11540)!;
        Assert.Equal(Bludgeon, tusker.Offence.DamageTypes);
        OutfitVerdict Fast(HerSheet outfit)
        {
            var her = Rebuilt(RatingFixtures.Synthetic()) with { Resistance = outfit.Resistance };
            return OutfitScore.Fast(her, new OutfitPack("tusker", [(tusker, 1)], "the test's").Members(her, CreatureAttackTimes.For(null), CreaturePaces.For(null)), FightStart.Full(her, 0));
        }

        var (vBare, vBludgeon, vFrost) = (Fast(bare), Fast(bludgeon), Fast(frost));
        output.WriteLine($"bare {vBare}\nbludgeoning ward {vBludgeon}\nfrost ward {vFrost}");
        Assert.True(vBare.Survives && vBare.XpPerHour > 0, vBare.Why);
        Assert.True(OutfitScore.Compare(vBludgeon, vBare) > 0 && OutfitScore.Gain(vBare, vBludgeon) > 0, $"{vBludgeon} over {vBare}");
        Assert.Equal(0, OutfitScore.Compare(vFrost, vBare));
    }

    /// <summary>One row of her registry: a bludgeon resistance spell with the dat's category and power and the world table's value.</summary>
    private sealed record Row(uint Id, SpellInfo Spell, uint Caster, float Value)
    {
        public EnchantmentDesc Desc => new((ushort)Id, 1, (ushort)Spell.Category, 0, Spell.Power, 0, -1, Caster, 0, 0, 0, 0x5008, FightLines.ResistanceKey(Bludgeon), Value, 0, EnchantmentBucket.Multiplicative);
    }

    /// <summary>The synthetic sheet with bars deep enough for a tusker, as <c>OutfitScoreTests</c> rebuilds it.</summary>
    private static HerSheet Rebuilt(HerSheet her) => her with
    {
        ManaMax = 5000,
        HealthMax = her.HealthMax + 1300,
        Bolts = [.. her.Bolts.Select(x => x with { CastChance = GearCasts.Chance(her.WarMagic, x.Power) })],
        Heal = her.Heal with { CastChance = GearCasts.Chance(her.LifeMagic, 200) },
        Vulnerabilities = [.. her.Vulnerabilities.Select(v => v with { CastChance = GearCasts.Chance(her.LifeMagic, v.Power) })],
    };

    /// <summary>A mage at level 60, Strength and Endurance base 190 each (natural resistance x0.7 by ACE's Player.GetNaturalResistance), with <paramref name="registry"/> on her.</summary>
    private static GameState Mage(params Row[] registry)
    {
        var state = new GameState();
        var q = state.Self.Qualities;
        state.Self.Name = "Ward Mage";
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

        q.Enchantments = [.. registry.Select(r => r.Desc)];
        return state;
    }

    /// <summary>A ring she does not wear, appraised with its item mana and <paramref name="spells"/>, lit at any lore (no ItemDifficulty).</summary>
    private static WornPiece RingOf(params uint[] spells) => new(
        Ring,
        "Test Ring",
        0x8,
        0x40000,
        0,
        new Appraisal(
            new IdentifyResponseMsg(
                Ring,
                IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.SpellBook,
                true,
                new Dictionary<uint, int> { [5] = 10, [107] = 1000, [108] = 1000 }.ToImmutableDictionary(),
                ImmutableDictionary<uint, long>.Empty,
                ImmutableDictionary<uint, bool>.Empty,
                ImmutableDictionary<uint, double>.Empty,
                ImmutableDictionary<uint, string>.Empty,
                ImmutableDictionary<uint, uint>.Empty,
                [.. spells],
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null),
            1,
            0));
}
