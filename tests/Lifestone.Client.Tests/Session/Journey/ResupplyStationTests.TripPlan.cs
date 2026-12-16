using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The trip's one plan (docs/session.md sections 68 and 149), replayed on Qwinnie's sprint of 2026-12-07 (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>):
/// <list type="bullet">
/// <item>at 11:53:10 UTC the trip's plan over the Tusker Burrow (the burrow rung's alternate, hunted for a trophy job at level 21) read "no rung of the ladder 'war-mage' names the ground tusker-burrow" and planned nothing, while the
/// counters over the Lodge, the trip's own ground, still said "learn Revitalize Self IV" (11:57:03), and a second trip went for it at 12:03:15;</item>
/// <item>at 12:50:05 the Cave's visit kept a Cowl and a Bracelet "not appraised this visit: not sold blind", though the fight had asked their appraisal at 12:31: the store held ACE's not-found answer, which the gear phase's
/// appraisal pass counted as read and its keep did not; the next visit sold them to Monyra and Ecutha (12:51:00, 12:51:20).</item>
/// </list>
/// </summary>
public sealed partial class ResupplyStationTests
{
    /// <summary>A level-21 character: Focus and Self 100, Life Magic and Item Enchantment trained, an empty book.</summary>
    private static PlayerDescriptionMsg Level21() => new()
    {
        IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerQualities.LevelProperty, 21),
        Attributes = [new AttributeDesc(1, 0, 100, 0), new AttributeDesc(MageTemplate.Focus, 0, 100, 0), new AttributeDesc(MageTemplate.Self, 0, 100, 0)],
        Skills = [new SkillDesc(MageTemplate.LifeMagic, 150, 1, 2u, 0, 0u, 0, 0), new SkillDesc(MageTemplate.ItemEnchantment, 120, 1, 2u, 0, 0u, 0, 0)],
        Spells = ImmutableDictionary<uint, float>.Empty,
    };

    [Theory]
    [InlineData(MageTemplate.ModelClimberName, "cave")] // the climber: the rung of her level (21: the cave's band)
    [InlineData("BSD Mage", null)] // any other character: the ground's own list, as before
    public void On_a_ground_no_rung_names_the_counters_and_the_plan_read_one_rung_and_one_list(string name, string? rung)
    {
        var home = new Home("tusker-burrow", 2_000_000, notes: false, description: Level21());
        var state = home.Vendor.State;
        state.Self.Name = name;
        state.Policy = name == MageTemplate.ModelClimberName ? Policies.ModelClimber() : CharacterPolicy.Other; // the row's file: the sprint's, or none
        var ladder = LadderLoader.WarMage;
        Assert.Null(ScrivenerLearnPlan.RungOf(ladder, home.Ground.Key, 21)); // no rung names the Burrow: the burrow rung plays the Retreat

        var read = ScrivenerLearnPlan.RungOf(ladder, home.Ground.Key, state);
        var due = new LogisticsCounters(home.Ground, learnHolds: new LearnHolds()).LearnDue(state);

        Assert.Equal(rung, read?.Key);
        if (read is null)
        {
            Assert.Null(due);
            return;
        }

        // before: the counters over the Burrow had no learn trigger (no rung named it) and the plan planned nothing there
        Assert.NotNull(due);
        var plan = ScrivenerLearnPlan.Needs(home.Ground, read, ladder.PlanCastChance, state.Self.Qualities, state.Self.Spellbook, ScrivenerCatalog.Default, ladder, BuffBotCover.For(state).Covering)
            .Where(n => n.Kind == LearnNeedKind.Due)
            .SelectMany(n => new[] { n.Spell?.SpellId, n.GateSpell?.SpellId })
            .ToList();
        Assert.Contains(due!.Spell!.SpellId, plan); // the counters' trip is one of the plan's own scrolls
    }

    [Fact]
    public void A_piece_whose_stored_appraisal_is_aces_not_found_answer_is_appraised_again_and_judged_this_visit()
    {
        var f = new FloorHome(level: 9);
        f.OwnSpareWand();
        var cowl = f.Home.OwnPiece("Cowl", 119, HeadWear, Head);
        NotFound(f.Home, cowl); // the field's ask, answered as ACE answers a guid FindObject cannot find (Player.cs:265-271 @95ef426d)
        Assert.True(f.Home.Vendor.State.Appraisals.TryGet(cowl, out var stored) && stored.IsNotFound);

        var run = f.Home.Start(new ResupplyOptions(true, () => [], Gear: true));

        Assert.Equal(ScenarioStatus.Succeeded, f.Run(run));
        Assert.Contains(f.Home.Vendor.H.Net.Of(FakeSendKind.Identify), s => s.Guid == cowl); // before: skipped, since an answer was held
        Assert.False(f.Home.Logged("'Cowl' 0x" + cowl.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) + " kept for the review at the next visit (not appraised this visit: not sold blind)"), string.Join("\n", f.Home.Lines.Where(l => l.Contains("Cowl", StringComparison.Ordinal))));
    }

    /// <summary>ACE's answer to an appraisal of a guid it cannot find: no section and no success.</summary>
    private static void NotFound(Home home, uint guid)
    {
        var r = home.Vendor.R;
        r.H.R.Reducer.OnIdentifyResponse(r.H.R.Context, new GameEventHeader(VendorRig.Player, ++_appraisalSeq, 0x00C9), new IdentifyResponseMsg(
            guid,
            IdentifyResponseFlags.None,
            false,
            ImmutableDictionary<uint, int>.Empty,
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty,
            ImmutableDictionary<uint, double>.Empty,
            ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty,
            [],
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null));
    }
}
