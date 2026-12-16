using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-gear-lore</c>; docs/session.md section 146): the worn-mana watch's line for a piece that holds mana and burns none names the true cause when ACE's activation refuses it. Run 10
/// (<c>cache/m6/sprint/run10/step3-levelup.log</c>, 2026-11-21 08:31:03.769) said of the Shoes 0x8000DB5B (ItemDifficulty 268, her Arcane Lore 238) that ACE removes the spells at 0 and that the next home visit wears it again;
/// the home visit at 08:49:23.503 left it on, its re-wear reading the activation rule (<c>spells-stay-off</c>). The two cases are the live log's: those Shoes (mana 1284 of 1284, 1 point per 18 s), and the Koujia Leggings
/// of 08:02:01 (Missile Defense 68 against a limit of 205); the rest of each appraisal is the rig's. A piece whose activation is met keeps the line of before (<c>ResupplyStationTests.Refill</c> pins it).
/// </summary>
public sealed class WornManaWatchCauseTests
{
    /// <summary>Her numbers as run 10 read them: Arcane Lore 238, Missile Defense 68 (untrained), level 60.</summary>
    private sealed class Her : IGearSkills
    {
        public int Level => 60;

        public int AdvancementClass(uint skill) => skill == 7 ? 1 : 2;

        public int? Current(uint skill) => skill switch { MageTemplate.ArcaneLore => 238, 7 => 68, _ => 300 };

        public int? Base(uint skill) => Current(skill);
    }

    private static Appraisal Piece(uint guid, Dictionary<uint, int> ints) => new(
        new IdentifyResponseMsg(
            guid, IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.FloatStatsTable, true, ints.ToImmutableDictionary(), ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty,
            new Dictionary<uint, double> { [5] = -1.0 / 18 }.ToImmutableDictionary(), ImmutableDictionary<uint, string>.Empty, ImmutableDictionary<uint, uint>.Empty, [], null, null, null, null, null, null, null, null),
        1,
        0);

    [Theory]
    [InlineData(0x8000DB5Bu, "Shoes", 268, 0, 0, "activation: Arcane Lore 238 < 268 (its spells would stay off; retail: \"Your Arcane Lore is too low to use that item's magic.\")")]
    [InlineData(0x8000DD1Cu, "Koujia Leggings", 100, 7, 205, "activation: Missile Defense 68 < 205 (its spells would stay off; retail: \"Your Missile Defense is too low to use that item's magic.\")")]
    public void A_silent_piece_whose_activation_ACE_refuses_is_said_so_with_no_promise_of_a_wear(uint guid, string name, int difficulty, int limitSkill, int limit, string cause)
    {
        var ints = new Dictionary<uint, int> { [AppraisalIds.ManaCurrent] = 1284, [AppraisalIds.ManaMax] = 1284, [AppraisalIds.ArcaneLore] = difficulty };
        if (limitSkill != 0)
        {
            ints[SelfEquipJudge.ItemSkillLevelLimitInt] = limit;
            ints[SelfEquipJudge.AppraisalItemSkillInt] = limitSkill;
        }

        var log = new RecordingLogSink();
        var dropped = new CasterSpellsDropped();
        var watch = new WornManaWatch(log, "autopilot") { Memory = new WornManaMemory(), Dropped = dropped };
        var piece = Piece(guid, ints);

        watch.Read(guid, name, piece, 0, new Her());
        watch.Read(guid, name, piece, 300, new Her());

        var line = Assert.Single(log.Entries, e => e.Message.Contains("burned none", StringComparison.Ordinal)).Message;
        Assert.Equal(
            $"gear mana: '{name}' 0x{guid:X8} holds 1284/1284 and burned none in 300 s (its rate would have burned 17): its spells are off, and ACE's activation refuses them ({cause}; CheckUseRequirements, WorldObject_Use.cs:191-324, asked once at the wield by TryActivateSpells, Player_Inventory.cs:313-334): neither a refill nor a re-wield lights them until that is met (named: spells-stay-off)",
            line);
        Assert.DoesNotContain("the next home visit wears it again", line, StringComparison.Ordinal);
        Assert.DoesNotContain("ACE removes them at 0", line, StringComparison.Ordinal);
        Assert.True(dropped.IsDropped(guid, name)); // still marked: the home visit's re-wear reads the same rule and says it leaves the piece on
    }

    [Fact]
    public void A_silent_piece_whose_activation_her_numbers_meet_keeps_the_mana_cause_and_the_home_visit()
    {
        var log = new RecordingLogSink();
        var watch = new WornManaWatch(log, "autopilot") { Memory = new WornManaMemory(), Dropped = new CasterSpellsDropped() };
        var piece = Piece(0x80007000, new() { [AppraisalIds.ManaCurrent] = 1216, [AppraisalIds.ManaMax] = 1400, [AppraisalIds.ArcaneLore] = 214 });

        watch.Read(0x80007000, "Shoes", piece, 0, new Her());
        watch.Read(0x80007000, "Shoes", piece, 300, new Her());

        Assert.Contains(log.Entries, e => e.Message == "gear mana: 'Shoes' 0x80007000 holds 1216/1400 and burned none in 300 s (its rate would have burned 17): its spells are off (ACE removes them at 0 and a refill does not bring them back, Player_Inventory.cs:313-315): the next home visit wears it again");
    }

    [Fact]
    public void An_out_of_mana_alarm_for_a_piece_ACE_refuses_promises_no_wear()
    {
        var log = new RecordingLogSink();
        var watch = new WornManaWatch(log, "autopilot") { Memory = new WornManaMemory(), Dropped = new CasterSpellsDropped() };
        var piece = Piece(0x8000DB5B, new() { [AppraisalIds.ManaCurrent] = 5, [AppraisalIds.ManaMax] = 1284, [AppraisalIds.ArcaneLore] = 268 });

        watch.Read(0x8000DB5B, "Shoes", piece, 0, new Her());
        Assert.True(watch.OnChat("Your Shoes is out of Mana.", 10));

        var line = Assert.Single(log.Entries, e => e.Message.Contains("ALARM", StringComparison.Ordinal)).Message;
        Assert.Contains("ACE's activation refuses its spells (activation: Arcane Lore 238 < 268", line, StringComparison.Ordinal);
        Assert.DoesNotContain("and wears it again", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_rewield_line_reads_the_activation_rule_and_not_the_wield_alone()
    {
        var refused = Piece(0x8000DB5B, new() { [AppraisalIds.ManaCurrent] = 1284, [AppraisalIds.ManaMax] = 1284, [AppraisalIds.ArcaneLore] = 268 });
        var met = Piece(0x80007000, new() { [AppraisalIds.ManaCurrent] = 1284, [AppraisalIds.ManaMax] = 1284, [AppraisalIds.ArcaneLore] = 214 });

        Assert.Contains("refuses its spells", SelfEquipJudge.RewieldSpellsLine(refused, new Her()), StringComparison.Ordinal);
        Assert.Equal("held, its spells back with its mana", SelfEquipJudge.RewieldSpellsLine(met, new Her()));
        Assert.Contains("not known", SelfEquipJudge.RewieldSpellsLine(null, new Her()), StringComparison.Ordinal);
    }
}
