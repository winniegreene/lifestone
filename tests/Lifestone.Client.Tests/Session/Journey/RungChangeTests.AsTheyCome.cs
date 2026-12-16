using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 fight as they come (the owner's ruling of 2026-11-22, amending the run past on travel legs narrowly; docs/session.md section 196). Sprint run 10 (<c>cache/m6/sprint/run10/step3-levelup.log</c>): on the Holding's approach the
/// walk ran 34 s with no attack from 09:01:18.996 UTC, and the first Reaper's bite at 09:01:52.908 found 11 within 38 m; the race was lost at 09:02:21.547. Over the run past rig (<see cref="RunPastRig"/>: her Run untrained, 4 m/s; the
/// tuskers' motion 3 m/s, an Armored Tusker 8.6 m/s, so it keeps pace), creatures stand off her and chase her (the server's MoveToObject naming her, ACE's <c>Monster_Navigation.StartTurn</c>) without attacking. The vitals guard's race and
/// its read of each are given as the autopilot gives them (<see cref="JourneyFacts.Race"/>, <see cref="JourneyFacts.ComingRead"/>), at run 10's live numbers: nothing on her yet, her health 245, the heal she can sustain 9.4 a second, the
/// next heal 3.8 s (09:02:21.547); a creature's 517 health, her 22.6 s to kill one and a largest hit of 11 (the same line). On master the walk runs past every one of them, as no attack is heard: these tests fail there.
/// </summary>
public sealed partial class RungChangeTests
{
    private const uint Chaser = 0x80001970;

    /// <summary>The Armored Tusker's weenie class (its facts: Run 200, motion 0x0900000C, scale 1.2; the run past tests' own).</summary>
    private const uint ArmoredTuskerWcid = 11540;

    /// <summary>Her race on the walk with nothing on her yet, at run 10's live heal (09:02:21.547 UTC).</summary>
    private static (LosingRaceInput Input, LosingRaceAnswer Answer) WalkingRace()
    {
        var input = new LosingRaceInput(245, 0, 0, 9.4, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on her" };
        return (input, LosingRace.Decide(in input));
    }

    /// <summary>The server's order to <paramref name="guid"/> to move to her (a monster chasing its attack target), at an Armored Tusker's run rate for Run 200 (2.375).</summary>
    private static void Chases(RungRig t, uint guid)
    {
        var here = t.R.H.State.Self.Position!.Value;
        var motion = new ServerMotionState
        {
            MovementType = MovementType.MoveToObject,
            MoveTo = new MoveToData(t.R.H.State.Self.Guid, here.CellId, here.Origin, new MoveToParameters(0x1EE0F, 0.6f, 0f, float.MaxValue, 1f, 15f, 0f), 2.375f),
        };
        t.R.H.R.Reducer.OnUpdateMotion(t.R.H.R.Context, new UpdateMotionMsg(guid, 1, 2, 1, false, motion));
    }

    /// <summary>
    /// The rig with <paramref name="metres"/>' creatures (Armored Tuskers by their body) standing east of her at the run's start, each chasing her and none attacking; each priced by the guard's read at <paramref name="incoming"/> a second.
    /// </summary>
    private static (RungRig Rig, JourneyContext Context) ChaseRig(double incoming, params float[] metres) => ChaseRig(incoming, null, metres);

    /// <summary>As <see cref="ChaseRig(double, float[])"/>, her mana set to <paramref name="mana"/> as the creatures appear (null: the rig's).</summary>
    private static (RungRig Rig, JourneyContext Context) ChaseRig(double incoming, uint? mana, params float[] metres)
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 20);
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Armored Tusker", at, heard, incoming, 11, 517, 22.6, chase + "; run 10's numbers (the test's guard)");
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (ran != 0 || r.Destination.Name != "entry-front" || t.R.H.State.Objects.TryGet(Chaser, out _) || t.Lines("fight-back").Count > 0)
            {
                return;
            }

            if (mana is { } held)
            {
                t.Caster.SetVitals(held, t.Caster.Stamina);
            }

            for (var i = 0; i < metres.Length; i++)
            {
                t.Bystander(Chaser + (uint)i, "Armored Tusker", metres[i], wcid: ArmoredTuskerWcid);
                Chases(t, Chaser + (uint)i);
            }
        };
        return (t, context);
    }

    private static int CastsAt(RungRig t, uint guid) => t.Events.Count(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"@{guid:X8}"), StringComparison.Ordinal));

    /// <summary>
    /// A race she wins: one creature chasing her at 6 m that keeps pace and has not attacked. She stops at once and fights it as it comes (no train forms): the walk is stopped for it by name, the fight-back bolts it though no attack was
    /// heard, it dies, and the walk is planned again and arrives. The check before names it with both speeds and its numbers.
    /// </summary>
    [Fact]
    public void A_creature_chasing_her_that_will_catch_her_is_fought_as_it_comes_when_she_wins_its_race()
    {
        var (t, context) = ChaseRig(incoming: 14.8 / 5, 6f);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var before = Assert.Single(t.Lines("run past: as-they-come: check before: 1 creature(s) will catch her anyway: 'Armored Tusker' 0x80001970 at 6.0 m: "));
        Assert.Contains("it chases her (its order to move to her) at 8.6 m/s (its MoveTo's run rate 2.375 x its motion 0x0900000C's run 3 m/s x scale 1.2) against her 4.0 m/s (her Run 0: rate 1 x 4 m/s), not yet heard attacking her", before, StringComparison.Ordinal);
        var act = Assert.Single(t.Lines("run past: as-they-come: act: "));
        Assert.Contains("she stands and fights as they come: 1 of the 1 that will catch her are fought as they come (0 heard on her, 1 added to the race); the race with them: winning:", act, StringComparison.Ordinal);
        Assert.Contains(t.Lines("the walk is stopped: 'Armored Tusker' 0x80001970 is chasing her 6.0 m away and will catch her anyway: she stands and fights it as it comes (as-they-come;"), _ => true);
        Assert.Single(t.Lines("fight-back 1 on the run leg: the walk is stopped;"));
        Assert.Equal(1, CastsAt(t, Chaser));
        Assert.Single(t.Lines("fight-back: 'Armored Tusker' 0x80001970 is dead"));
        Assert.Single(t.Lines("no corpse is opened on a travel leg (m6-travel-no-loot"));
        Assert.Equal(2, t.Travel.Requests.Count(r => r.Destination.Name == "entry-front")); // planned again after the one fight-back
        Assert.Empty(t.Lines("run past: measuring:")); // nothing was heard: the run past's own rule never judged it
        Assert.Empty(t.Lines("aggro: " + TravelLeg.DeadlyChaserWhy)); // one she beats: its largest hit of 11 leaves her time
    }

    /// <summary>
    /// A race she loses: the same creature priced at 30 a second (the heal of 9.4 a second does not hold it, her health lasts 3.4 s at it above the way out's need and it takes 22.6 s to kill): she does not stand for it; she runs on as
    /// before, no fight-back and no cast at it, and the run arrives.
    /// </summary>
    [Fact]
    public void A_creature_whose_race_she_loses_is_left_to_the_run()
    {
        var (t, context) = ChaseRig(incoming: 30, 6f);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var act = Assert.Single(t.Lines("run past: as-they-come: act: "));
        Assert.StartsWith("run past: as-they-come: act: she runs on as before: 0 of the 1 that will catch her are fought as they come", act[act.IndexOf("run past: ", StringComparison.Ordinal)..], StringComparison.Ordinal);
        Assert.Contains("with 'Armored Tusker' 0x80001970 at 6.0 m too the race reads lost: ", act, StringComparison.Ordinal);
        Assert.Empty(t.Lines("fight-back 1 on the run leg"));
        Assert.Equal(0, CastsAt(t, Chaser));
        Assert.Empty(t.Lines("no corpse is opened on a travel leg (m6-travel-no-loot"));
        Assert.Single(t.Travel.Requests, r => r.Destination.Name == "entry-front"); // never stopped, never planned again
    }

    /// <summary>
    /// A race she wins, but no mana for a bolt. The live case of <c>cache/m6/sprint/run-fresh-m6r7/one-window.log</c>, 2026-12-08 03:30:10.216 to 03:30:14.396 UTC: she stood for a Drudge Prowler 0x800078EC chasing her, her one
    /// Flame Bolt III came to nothing, and at mana 2 under its 15 the fight-back set <c>why=no-mana</c>. Here the creature of the winning race above chases her with her mana at 2, under every bolt of the book: the skirmish's bolt read
    /// says her mana does not pay it, so she does not stand for it; no fight-back, no cast and no retreat, and the run arrives.
    /// </summary>
    [Fact]
    public void With_no_mana_for_a_bolt_she_does_not_stand_for_a_creature_chasing_her()
    {
        var (t, context) = ChaseRig(incoming: 14.8 / 5, mana: 2, 6f);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("as-they-come", StringComparison.Ordinal) || l.Contains("fight-back", StringComparison.Ordinal) || l.Contains("retreat", StringComparison.Ordinal)).Take(16));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var unpaid = Assert.Single(t.Lines("run past: as-they-come: check before: no mana for a bolt: 'Armored Tusker' 0x80001970 at 6.0 m: mana 2 is under "));
        Assert.Contains("she does not stand for it; the walk goes on", unpaid, StringComparison.Ordinal);
        Assert.Empty(t.Lines("run past: as-they-come: act: she stands"));
        Assert.Empty(t.Lines("fight-back 1 on the run leg"));
        Assert.Equal(0, CastsAt(t, Chaser));
        Assert.Empty(t.Lines("why=no-mana"));
        Assert.Single(t.Travel.Requests, r => r.Destination.Name == "entry-front"); // never stopped, never planned again
    }

    /// <summary>
    /// The count follows the live numbers: three chasing her at 6, 8 and 10 m, each priced at 4.5 a second. Two (9.0 a second) are held by her heal of 9.4; with the third (13.5) her health lasts 42 s above the way out's need at the net
    /// loss of 4.1 a second while the three take 67.8 s to kill: lost. So she stands for the nearest two, and the third is left to the run. When the two are dead the run past judges again where she stands: the third alone is a race she
    /// wins, so the same fight-back goes on through it as it comes, no peace and no new walk, and the walk is planned again once, after it.
    /// </summary>
    [Fact]
    public void The_count_she_stands_for_follows_the_race_and_the_rest_are_fought_as_they_come()
    {
        var (t, context) = ChaseRig(incoming: 4.5, 6f, 8f, 10f);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("as-they-come", StringComparison.Ordinal) || l.Contains("fight-back", StringComparison.Ordinal)).Take(30));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var acts = t.Lines("run past: as-they-come: act: she stands and fights as they come: ");
        Assert.Equal(2, acts.Count);
        Assert.Contains("2 of the 3 that will catch her are fought as they come (0 heard on her, 2 added to the race)", acts[0], StringComparison.Ordinal);
        Assert.Contains("with 'Armored Tusker' 0x80001972 at 10.0 m too the race reads lost: ", acts[0], StringComparison.Ordinal);
        Assert.Contains("1 of the 1 that will catch her are fought as they come (0 heard on her, 1 added to the race)", acts[1], StringComparison.Ordinal);
        Assert.Single(t.Lines("fight-back 1 on the run leg: the walk is stopped;"));
        Assert.Empty(t.Lines("fight-back 2 on the run leg"));
        Assert.Single(t.Lines("fight-back 1 on the run leg: the attackers it was stopped for are spent, but the run past judges again and must fight on: 'Armored Tusker' 0x80001972"));
        var events = t.Events;
        var (first, second, third) = (events.FindIndex(e => e.EndsWith("@80001970", StringComparison.Ordinal)), events.FindIndex(e => e.EndsWith("@80001971", StringComparison.Ordinal)), events.FindIndex(e => e.EndsWith("@80001972", StringComparison.Ordinal)));
        Assert.True(first >= 0 && first < second && second < third, string.Join(" ", events)); // nearest first, the third after the two
        Assert.DoesNotContain(events.Skip(first).Take(third - first), e => e.StartsWith("mode:", StringComparison.Ordinal)); // no peace through the three
        Assert.Equal(2, t.Travel.Requests.Count(r => r.Destination.Name == "entry-front"));
    }
}
