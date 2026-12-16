using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 14 armory (the owner, 2026-11-14: try the Tusker Armory as the climber's next ground) and M6 barracks and armory (the owner's decision, 2026-11-21: the Armory as soon as she is level 50): the Armory is the rung of 50 to 126 and the
/// Holding, kept as an alternate only (run 10 found no path to its entry from the Barracks drop), its first alternate and the only one that records its approach. Proved: at the way out a held Armory (approach-held, approach-costly or
/// approach-abandoned) is replaced by its first alternate whose own approach is recorded, judged open on her live state, and whose portal and route admit her, on the Armory's band and gate; below 60 the Holding's portal refuses it, and
/// an alternate with no approach recorded (the Quarters, the Temple, the den) is never taken so; with the Holding held or unjudged too she hunts the Barracks, the rung before; a check that is not a way out keeps her where a way out put
/// her while the session holds the Armory (no move to it and back), and so does the host's restart; a way out that judges the Armory open again releases its hold; and the trial switch no longer reaches the Armory, her own rung from its
/// portal's 50.
/// </summary>
public sealed class ArmoryLadderTests(ITestOutputHelper output)
{
    private const string Armory = "tusker-armory";

    private const string Holding = "tusker-holding";

    private const string Barracks = "tusker-barracks";

    private static Ladder L => LadderLoader.WarMage;

    /// <summary>An open crossing (survivable, paid) of <paramref name="ground"/>.</summary>
    private static ApproachVerdict Open(string ground) => new(true, ground, ground + "'s approach is survivable", null, []);

    /// <summary>A crossing given up this run (approach-abandoned), the measured rule's hold.</summary>
    private static ApproachVerdict Abandoned(string ground) => Open(ground) with { Abandoned = "she will not reach the portal above the reserve" };

    /// <summary>A crossing she cannot survive (approach-held).</summary>
    private static ApproachVerdict Unsurvivable(string ground) => new(false, ground, ground + "'s approach is not survivable at her state", null, []);

    /// <summary>
    /// A climber whose gates read open (every line in the book, up at VIII on the run's read): the gate is the band's, not the question here. War Magic specialised at base 400 (Focus and Self 100, as <c>LadderBandsTests</c>' climber).
    /// </summary>
    private static RungAsk Ask(int level, string? run, bool leaving)
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 340, 1, 3u, 0, 10u, 0, 0);
        return new RungAsk(level, null, q, static (_, _) => true, new RungBuffRead(static _ => 8, static _ => 4)) { RunGround = run, Leaving = leaving };
    }

    /// <summary>The ladder's choice at <paramref name="level"/> with <paramref name="holds"/>, every gate met: a check that is not a way out, which reads no approach, only the holds.</summary>
    internal static RungChoice Choice(ApproachHolds holds, int level, Ladder? ladder = null) => RungOwner.Decide(ladder ?? L, Ask(level, null, leaving: false) with { AheadHeld = holds.IsHeld });

    private static Func<string, ApproachVerdict?> Judge(ApproachVerdict? armory, ApproachVerdict? holding) => key => key == Armory ? armory : key == Holding ? holding : null;

    [Fact]
    public void The_Armory_is_the_rung_from_50_and_the_Holding_its_first_alternate_the_one_a_held_crossing_can_send_her_to()
    {
        var armory = L.Rungs.Single(r => r.Key == "armory");
        Assert.Equal((Armory, (ushort?)0x5948, 50, 126), (armory.GroundKey, armory.Landblock, armory.Band.From, armory.Band.To));
        Assert.Equal([Holding, "tusker-quarters", "tusker-temple-fort-tethana", "black-spawn-den-aluvian"], armory.Alternates.Select(a => a.GroundKey));
        Assert.Equal(((ushort?)0x5B48, false), (armory.Alternates[0].Landblock, armory.Alternates[0].Pending));
        Assert.Null(RungOwner.AlternateRefusal(armory.Alternates[0], 65));
        Assert.StartsWith("portal: ", RungOwner.AlternateRefusal(armory.Alternates[0], 59), StringComparison.Ordinal); // the Holding's entry 22680: MinLevel 60
        Assert.Null(RungOwner.AlternateRefusal(armory.Alternates[0], 60));
        Assert.All(armory.Alternates.Skip(1), a => Assert.StartsWith("no-approach: ", RungOwner.AlternateRefusal(a, 65), StringComparison.Ordinal)); // unknown never sends her
        Assert.Contains("RungOwner.TakeAlternate", armory.Sources["alternates"], StringComparison.Ordinal);
        Assert.Same(L.GateOf("armory"), RungOwner.KillTaskGate(L, Armory)); // its own gate guards it (VI armour lines)
        Assert.Same(L.GateOf("armory"), RungOwner.KillTaskGate(L, Holding)); // and its alternate, the Holding
        Assert.Equal(RungOwner.RunGuard(L, Holding), RungOwner.RunGuard(L, Armory));
    }

    [Fact]
    public void A_held_Armory_at_65_hunts_the_Holding_at_the_way_out_on_the_Armorys_band_and_gate_when_the_Holdings_crossing_is_open()
    {
        // the run was built on the Armory: the way out holds it and moves her to its alternate (the one the run of 2026-11-21 found no path to: the launch's -HoldGrounds is what keeps her off it)
        var moved = RungOwner.Decide(L, Ask(65, Armory, leaving: true) with { Approach = Judge(Abandoned(Armory), Open(Holding)) });
        output.WriteLine(moved.Why);
        Assert.Equal(("approach-abandoned:armory", Holding), (moved.Reason, moved.Alternate));
        Assert.Equal((LadderStepKind.Moved, "rung-moved:armory", "armory", Holding, (ushort?)0x5B48), (moved.Decision.Kind, moved.Decision.Stop, moved.Decision.Rung!.Key, moved.Decision.Rung.GroundKey, moved.Decision.Rung.Landblock));
        Assert.Equal(AutopilotScenario.AlternateReason, moved.Decision.Reason);
        Assert.Equal((50, 126, 50), (moved.Decision.Rung.Band.From, moved.Decision.Rung.Band.To, moved.Decision.Rung.TargetMargin)); // the rung's band, bolt plan and margin
        Assert.Contains(moved.Gates, g => g.Gate.Rung == "armory" && g.Open);
        Assert.Contains("the rung armory is held and she hunts its alternate tusker-holding in its place", moved.Why, StringComparison.Ordinal);
        Assert.Equal([Holding], moved.ApproachOpened);
        Assert.Empty(moved.HeldAlternates);
        Assert.Equal("armory", ApproachHolds.HeldRungOf(moved.Reason)); // the session holds the Armory

        // the next run, on the Holding: its way out reads the Armory again, held, and stays
        var stays = RungOwner.Decide(L, Ask(65, Holding, leaving: true) with { Approach = Judge(Unsurvivable(Armory), Open(Holding)) });
        Assert.Equal((LadderStepKind.Hunt, Holding, "approach-held:armory"), (stays.Decision.Kind, stays.Ground?.Key, stays.Reason));
    }

    [Fact]
    public void A_set_aside_ground_that_records_no_approach_is_held_at_the_way_out_and_she_hunts_the_rung_before()
    {
        // docs/autopilot-rules.md, "A ground that fails her is set aside once for a buff cycle": a retreat from a ground sets it aside; a ground whose profile records no approach is held by the same verdict (ApproachCrossing.SetAside).
        var lodge = L.Rungs.Single(r => r.Key == "lodge");
        var ground = lodge.GroundKey!;
        Assert.Null(GroundCatalog.Get(ground).Approach); // the case: no approach recorded
        var aside = ApproachCrossing.SetAside(ground, "fight-retreat:" + ground + ": the retreat from " + ground);
        Assert.True(aside.Holds);
        Assert.Equal(ApproachCost.AbandonedPrefix, aside.Kind);

        var held = RungOwner.Decide(L, Ask(17, ground, leaving: true) with { Approach = key => key == ground ? aside : null });
        Assert.Equal(("approach-abandoned:lodge", "burrow", LadderStepKind.Moved), (held.Reason, held.Decision.Rung?.Key, held.Decision.Kind));

        var weighed = RungOwner.Decide(L, Ask(17, ground, leaving: true) with { Approach = _ => null }); // the cycle passed: no verdict, the ladder's own rung
        Assert.Equal(("lodge", LadderStepKind.Hunt), (weighed.Decision.Rung?.Key, weighed.Decision.Kind));
    }

    [Fact]
    public void With_the_Holding_held_unjudged_or_refused_by_its_portal_she_hunts_the_Barracks()
    {
        var both = RungOwner.Decide(L, Ask(65, Armory, leaving: true) with { Approach = Judge(Abandoned(Armory), Unsurvivable(Holding)) });
        Assert.Equal(("approach-abandoned:armory", "barracks", (string?)null), (both.Reason, both.Decision.Rung?.Key, both.Alternate));
        Assert.Equal([(Holding, "approach-held")], both.HeldAlternates);
        Assert.Contains("tusker-holding approach: tusker-holding's approach is not survivable", both.Why, StringComparison.Ordinal);

        var unjudged = RungOwner.Decide(L, Ask(65, Armory, leaving: true) with { Approach = Judge(Abandoned(Armory), null) });
        Assert.Equal(("barracks", (string?)null), (unjudged.Decision.Rung?.Key, unjudged.Alternate)); // no verdict: unknown never sends her
        Assert.Contains("tusker-holding not judged", unjudged.Why, StringComparison.Ordinal);

        // from 50 to 59 the Holding's portal refuses her: a held Armory leaves her on the Barracks
        var young = RungOwner.Decide(L, Ask(55, Armory, leaving: true) with { Approach = Judge(Abandoned(Armory), Open(Holding)) });
        Assert.Equal(("approach-abandoned:armory", "barracks", (string?)null), (young.Reason, young.Decision.Rung?.Key, young.Alternate));
        Assert.Contains("tusker-holding portal: no entry portal and route admit level 55", young.Why, StringComparison.Ordinal);

        // the Armory's own crossing open: the Armory (its alternates are not read)
        var open = RungOwner.Decide(L, Ask(65, Armory, leaving: true) with { Approach = Judge(Open(Armory), Open(Holding)) });
        Assert.Equal((LadderStepKind.Hunt, Armory, (string?)null), (open.Decision.Kind, open.Ground?.Key, open.Alternate));

        // the Armory's band starts at the level its entry portal admits, so no level takes it ahead of its band
        Assert.Null(RungOwner.Ahead(L, 49, Ask(49, Barracks, leaving: true).Qualities, static _ => 200u, out var refused));
        Assert.StartsWith("portal: ", refused, StringComparison.Ordinal);
    }

    [Fact]
    public void A_check_that_is_not_a_way_out_keeps_her_on_the_Holding_while_the_session_holds_the_Armory()
    {
        var holds = new ApproachHolds();
        // before any hold: the cycle's check on the Holding names the Armory (the band's own ground)
        var before = RungOwner.Decide(L, Ask(65, Holding, leaving: false) with { AheadHeld = holds.IsHeld });
        Assert.Equal((LadderStepKind.Moved, "rung-moved:armory"), (before.Decision.Kind, before.Decision.Stop));

        Assert.True(holds.Note("armory", "approach-abandoned:armory"));
        var check = RungOwner.Decide(L, Ask(65, Holding, leaving: false) with { AheadHeld = holds.IsHeld });
        output.WriteLine(check.Why);
        Assert.Equal((LadderStepKind.Hunt, Holding, "approach-session:armory", Holding), (check.Decision.Kind, check.Ground?.Key, check.Reason, check.Alternate));
        Assert.Null(check.Decision.Stop);

        // the host's restart after the way out's rung-moved:armory (no run, no buffs read, the named rung): the Holding's ground is built
        var host = RungOwner.Decide(L, Ask(65, null, leaving: false) with { Buffs = null, NamedRung = "armory", AheadHeld = holds.IsHeld });
        Assert.Equal((Holding, "approach-session:armory"), (host.Ground?.Key, host.Reason));

        // the Holding held too this session: the Barracks, and no move from it while both stay held
        Assert.True(holds.Note(Holding, "approach-held:" + Holding));
        var barracks = RungOwner.Decide(L, Ask(65, Barracks, leaving: false) with { AheadHeld = holds.IsHeld });
        Assert.Equal((LadderStepKind.Hunt, Barracks, "approach-session:armory"), (barracks.Decision.Kind, barracks.Ground?.Key, barracks.Reason));
        Assert.Contains("tusker-holding held by its approach this session", barracks.Why, StringComparison.Ordinal);

        // a way out that judges the Armory open again releases its hold: the checks take the Armory again
        var reopened = RungOwner.Decide(L, Ask(65, Barracks, leaving: true) with { AheadHeld = holds.IsHeld, Approach = Judge(Open(Armory), Open(Holding)) });
        Assert.Equal((LadderStepKind.Moved, "armory", Armory), (reopened.Decision.Kind, reopened.Decision.Rung?.Key, reopened.Decision.Rung?.GroundKey));
        Assert.Equal(["armory"], reopened.ApproachOpened);
        Assert.All(reopened.ApproachOpened, k => Assert.True(holds.Release(k)));
        Assert.False(holds.IsHeld("armory"));
        Assert.True(holds.IsHeld(Holding)); // judged only when the Armory is held again
    }

    [Fact]
    public void The_trial_switch_no_longer_reaches_the_Armory_her_own_rung_from_its_portals_50()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        var on = Parse("--autopilot-job=level-up", "--autopilot-trial-ground=tusker-armory", "--autopilot-trial-minutes=30");
        Assert.Empty(on.Errors); // the switch still parses: its rules are read at the run
        Assert.Equal((Armory, 30.0), (on.Trial!.Ground, on.Trial.Minutes));

        Assert.StartsWith("portal: the entry portal 22657 of tusker-armory admits levels 50 and up; level 49 is not admitted", RungOwner.TrialRefusal(L, Armory, 49, out var rung), StringComparison.Ordinal);
        Assert.Equal("armory", rung!.Key); // the rung after the Barracks
        Assert.Same(L.GateOf("armory"), RungOwner.TrialGate(L, rung));
        Assert.StartsWith("not-later: tusker-armory is no ground of a rung after her own (armory, levels 50-126)", RungOwner.TrialRefusal(L, Armory, 55, out _), StringComparison.Ordinal);
        Assert.StartsWith("not-later: tusker-holding is no ground of a rung after her own (armory, levels 50-126)", RungOwner.TrialRefusal(L, Holding, 65, out _), StringComparison.Ordinal);

        var trial = RungOwner.Decide(L, Ask(55, Armory, leaving: true) with { Trial = new LadderTrial(Armory), Approach = Judge(Open(Armory), null) });
        Assert.False(trial.Trial!.Steers);
        Assert.Equal((LadderStepKind.Hunt, Armory), (trial.Decision.Kind, trial.Ground?.Key)); // the ladder's own choice: the Armory
    }
}
