using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The wake rule with a creature she cannot beat on the road (docs/session.md section 200.6), replaying the villa trip's walk to the Mire Hill Portal (<c>cache/m6/sprint/run-fresh-m6r7l/step3-levelup.log</c>, 2026-12-09 18:32:54
/// and 19:46:41 UTC): a Mosswart Cynic (weenie 87769, level 240: sight 24 m by the bestiary) stands 60 m along the route and 10 m off. On master the race read it won (her heal held its derived incoming) and the walk stopped to pull it;
/// she died the first time and lost the race the second. The guard's read of it is given as the autopilot gives it: her race on the walk at run 10's numbers (health 245, the heal she can sustain 9.4 a second, the next heal 3.8 s), and
/// the Cynic as the one threat model reads its book (<see cref="Vitals.CasterThreatTests.CynicOnHer"/>: a largest hit of 221, its Incantation of Lightning Bolt's top of 204 through her protection of 0.35 under its own Lightning
/// Vulnerability of 3.1); a beatable read is the same creature at 2.96 a second with a largest hit of 11. Each walk to the entry's front on the straight road runs 30 s.
/// </summary>
public sealed partial class RungChangeTests
{
    private const uint MosswartCynicWcid = 87769;
    private const uint Cynic = 0x800199F2;

    /// <summary>The rig (see the class): the route straight ahead at each walk's start, or, when <paramref name="detour"/>, round the Cynic's far side from the second walk on, which runs 2 s and arrives.</summary>
    private static (RungRig Rig, JourneyContext Context) CynicRig(bool detour) => CynicRig(Vitals.CasterThreatTests.CynicOnHer(), detour);

    private static (RungRig Rig, JourneyContext Context) CynicRig((double Incoming, double Largest) read, bool detour)
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 30);
        var runs = 0;
        t.Travel.RunsFor = r => r.Destination.Name != "entry-front" ? null : ++runs == 1 || (!detour && runs <= 4) ? 30 : detour && runs == 2 ? 2 : null; // the rig's walker runs her cell's straight line whatever the route: the way round runs 2 s, still clear of the disc, then arrives
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Mosswart Cynic", at, heard, read.Incoming, read.Largest, 4275, 102.5, chase + "; the live log's numbers (the test's guard)");
        var owner = new object();
        var (walks, east, side) = (0, 0f, 0f);
        var start = Vector3.Zero;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (ran != 0 || arrived || r.Destination.Name != "entry-front")
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            if (++walks == 1)
            {
                (east, side, start) = (here.Origin.X > 96 ? -1f : 1f, here.Origin.Y > 96 ? -1f : 1f, here.Origin); // away from the landblock's nearer edges
                StandsAt(t, Cynic, "Mosswart Cynic", new Vector3(east * 60f, -side * 10f, 0), MosswartCynicWcid);
            }

            CellFrame At(float along, float off) => new(here.CellId, new AcFrame(start + new Vector3(east * along, side * off, 0), Quaternion.Identity));
            List<NavWaypoint> points = walks > 1 && detour
                ? [new NavWaypoint(here, false), new NavWaypoint(At(20f, 30f), false), new NavWaypoint(At(100f, 30f), false)]
                : [new NavWaypoint(here, false), new NavWaypoint(At(100f, 0f), false)];
            t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, points, null, []));
        };
        return (t, context);
    }

    /// <summary>
    /// The bug fix: a creature she cannot beat (alone on her from a full bar of 245, after its largest hit of 221 she lasts under the 8.25 s the next heal and the way out need) is never pulled. Its disc is avoided harder
    /// and the walk planned again; the new route keeps out of its disc, so it is bypassed by name and the walk arrives with no cast. On master the race read it won and the walk stopped to pull it.
    /// </summary>
    [Fact]
    public void A_creature_she_cannot_beat_beside_the_route_is_walked_round_not_pulled()
    {
        var (t, context) = CynicRig(detour: true);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal)).Take(16));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var group = Assert.Single(t.Lines("aggro: group: 'Mosswart Cynic' 0x800199F2 (class 87769)"));
        Assert.Contains("1 at once: deadly (0 of 1: 'Mosswart Cynic' 0x800199F2 is one she cannot beat: alone on her from a full bar of 245 the race reads a death risk: its largest hit 221 leaves her ", group, StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: aggro: reroute: the group of 'Mosswart Cynic' 0x800199F2 (1, level 240) holds one she cannot beat"));
        Assert.Single(t.Lines("aggro: bypass: 'Mosswart Cynic' 0x800199F2 (class 87769)"));
        Assert.Empty(t.Lines("aggro: pull"));
        Assert.Empty(t.Lines("aggro: " + WakeReachWalk.DeadlyOnRoute));
        Assert.Contains(" reroutes=1 ", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
        Assert.Equal(0, CastsAt(t, Cynic));
        Assert.Equal(0, t.R.H.State.Objects.WalkAwareness.Harder);
    }

    /// <summary>
    /// The same creature on a road no other way goes round: after its one reroute the route still enters its disc, so the walk stops before it by name, with the creature, its level and the race's numbers, and the leg fails by
    /// that name: no fight, no cast, no run past.
    /// </summary>
    [Fact]
    public void A_creature_she_cannot_beat_on_the_only_route_stops_the_walk_by_name()
    {
        var (t, context) = CynicRig(detour: false);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("FAILED", StringComparison.Ordinal)).Take(16));
        Assert.True(status == ScenarioStatus.Failed, trace);
        Assert.Contains("aggro:" + WakeReachWalk.DeadlyOnRoute, run.VerdictFields(), StringComparison.Ordinal);
        var stop = Assert.Single(t.Lines("the walk is stopped: aggro: deadly-on-route: 'Mosswart Cynic' 0x800199F2 (class 87769, level 240) and its group of 1: the route enters its disc of "));
        Assert.Contains("after its reroute, and she cannot beat it: 'Mosswart Cynic' 0x800199F2 is one she cannot beat", stop, StringComparison.Ordinal);
        Assert.Empty(t.Lines("aggro: pull"));
        Assert.Empty(t.Lines("the run past stands for it"));
        Assert.Contains(" left=0 deadly=1 ", Assert.Single(t.Lines("aggro: the run leg to entry-front: ")), StringComparison.Ordinal);
        Assert.Equal(0, CastsAt(t, Cynic));
    }

    /// <summary>A creature she beats (2.96 a second, a largest hit of 11: after it she lasts 79 s) is pulled as before.</summary>
    [Fact]
    public void A_creature_she_beats_on_the_route_is_still_pulled()
    {
        var (t, context) = CynicRig((14.8 / 5, 11), detour: false);
        var (_, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains("1 at once: pull (1 of 1: all 1 at once: the race with them reads winning", Assert.Single(t.Lines("aggro: group: 'Mosswart Cynic' 0x800199F2 (class 87769)")), StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: aggro: pull: she stops at the spot "));
        Assert.Equal(1, CastsAt(t, Cynic));
        Assert.Empty(t.Lines("aggro: " + WakeReachWalk.DeadlyOnRoute));
    }

    /// <summary>The stop's sentence for the HUD: the why first, the creature by name and level, no jargon.</summary>
    [Fact]
    public void The_stop_short_of_a_creature_she_cannot_beat_is_told_in_a_players_words()
    {
        Assert.Equal("Too dangerous to pass (a Mosswart Cynic, level 240), and no way around it: stopping short and leaving this errand for later.", AutopilotPlain.DeadlyOnRoute("Mosswart Cynic", 240));
        Assert.Equal("Too dangerous to pass (an Armored Tusker), and no way around it: stopping short and leaving this errand for later.", AutopilotPlain.DeadlyOnRoute("Armored Tusker", null));
        foreach (var line in new[] { AutopilotPlain.DeadlyOnRoute("Mosswart Cynic", 240), AutopilotPlain.DeadlyOnRoute("Armored Tusker", null) })
        {
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }
    }

    /// <summary>
    /// One she cannot beat already chasing her (the as-they-come rig's creature at 6 m, read as the Cynic is): the race with it reads won (her heal holds its incoming), so the old rule stood and fought it. Now it is never stood for:
    /// the line names it, the leg's retreat is set due by its name and taken (the rig's book holds no Lifestone Recall, so the walk back), and no bolt is cast at it.
    /// </summary>
    [Fact]
    public void A_creature_she_cannot_beat_chasing_her_is_not_fought_and_she_leaves()
    {
        var (t, context) = ChaseRig(incoming: 14.8 / 5, 6f);
        var (incoming, largest) = Vitals.CasterThreatTests.CynicOnHer();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Armored Tusker", at, heard, incoming, largest, 517, 22.6, chase + "; read as the Cynic (the test's guard)");
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("aggro", StringComparison.Ordinal) || l.Contains("retreat", StringComparison.Ordinal)).Take(12));
        Assert.True(status == ScenarioStatus.Failed, trace);
        Assert.Contains(" fail=retreat:run:walked-back ", run.VerdictFields(), StringComparison.Ordinal);
        var line = Assert.Single(t.Lines("] aggro: " + TravelLeg.DeadlyChaserWhy + ": 'Armored Tusker' 0x80001970 (class 11540, "));
        Assert.Contains("is chasing her 6.0 m away and will catch her, and she cannot beat it: 'Armored Tusker' 0x80001970 is one she cannot beat: alone on her from a full bar of 245 the race reads a death risk: its largest hit 221 ", line, StringComparison.Ordinal);
        Assert.Single(t.Lines("retreat due on the walk: why=" + TravelLeg.DeadlyChaserWhy + ": "));
        Assert.Empty(t.Lines("she stands and fights it as it comes"));
        Assert.Equal(0, CastsAt(t, Chaser));
        Assert.Equal("Chased by one too dangerous to fight (a Mosswart Cynic, level 240): leaving rather than fighting it.", AutopilotPlain.DeadlyChaser("Mosswart Cynic", 240));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.DeadlyChaser("Mosswart Cynic", 240)));
    }

    /// <summary>
    /// The villa trip on that road: the Cynic stands on the walk to Holtburg's Portal to Town Network, the first hop of the way to 1423 at Mire Hill (holtburg-to-network, network-to-sawato, sawato-to-mire-hill), with no other way.
    /// The block is Block1401's own houses at no price and level 1, so the purchase rule passes; the rig's book holds Lifestone Recall, the way home from Mire Hill.
    /// </summary>
    private static (RungRig Rig, IStationRun Run, ScenarioStatus Status) VillaTrip(int houses)
    {
        var t = HopRig();
        t.Portals(Routes, "network-to-sawato", "sawato-to-mire-hill");
        t.R.Server((p, seq) => AceM3Writers.MagicUpdateSpell(p, seq, (ushort)RecallHome.LifestoneRecallSpell));
        t.Caster.Table[RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, DatReaderWriter.Enums.SpellType.Enchantment) with { Name = "Lifestone Recall", BaseMana = 50 };
        var context = t.Context(Burrow, new CreaturePaces(_ => 3.0));
        var (incoming, largest) = Vitals.CasterThreatTests.CynicOnHer();
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Mosswart Cynic", at, heard, incoming, largest, 4275, 102.5, chase + "; read as the Cynic (the test's guard)");
        const string Front = "holtburg-to-network-front";
        t.Travel.RunsFor = r => r.Destination.Name == Front ? 30 : null;
        var owner = new object();
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (ran != 0 || arrived || r.Destination.Name != Front)
            {
                return;
            }

            var here = t.R.H.State.Self.Position!.Value;
            var east = here.Origin.X > 96 ? -1f : 1f;
            var side = here.Origin.Y > 96 ? -1f : 1f;
            if (!t.R.H.State.Objects.TryGet(Cynic, out _))
            {
                StandsAt(t, Cynic, "Mosswart Cynic", new Vector3(east * 60f, -side * 10f, 0), MosswartCynicWcid);
            }

            var end = new CellFrame(here.CellId, new AcFrame(here.Origin + new Vector3(east * 100f, 0, 0), Quaternion.Identity));
            t.R.H.State.Objects.WalkAwareness.PublishRoute(owner, new NavPath(NavPathStatus.Found, [new NavWaypoint(here, false), new NavWaypoint(end, false)], null, []));
        };
        t.R.H.State.HouseStatus = HouseOwnership.None;
        var block = VillaFacts.Block1401 with { Price = new HousePrice(0, 0, 0), MinLevel = 1, Houses = [.. VillaFacts.Block1401.Houses.Take(houses)] };
        var (run, status) = t.RunStation(new VillaPurchaseStation(block, DateTimeOffset.MinValue, back: false), context);
        return (t, run, status);
    }

    /// <summary>
    /// With another house in the block: the way to 1423 stops before the Cynic by name, so the next house (1426, landblock 0x9DAF, which no travel place holds: walked to from Holtburg, where she stands) is tried by its own way. No bolt is cast. The rig
    /// places no guardian there, so that try ends unmet; the point is the order.
    /// </summary>
    [Fact]
    public void The_villa_trip_tries_the_next_house_when_a_creature_she_cannot_beat_blocks_the_way()
    {
        var (t, run, _) = VillaTrip(houses: 2);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("villa", StringComparison.Ordinal)).Take(12));
        Assert.True(run.VerdictFields().Contains(" tried=2 ", StringComparison.Ordinal), run.VerdictFields() + " :: " + trace);
        var next = Assert.Single(t.Lines("villa: recovery=next-house: house 1423 "));
        Assert.Contains("is not reached: the hop holtburg-to-network to mire-hill: ", next, StringComparison.Ordinal);
        Assert.Contains("aggro: deadly-on-route: 'Mosswart Cynic' 0x800199F2 (class 87769, level 240)", next, StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: aggro: deadly-on-route: 'Mosswart Cynic' 0x800199F2"));
        Assert.Contains("0x79DAF03A", run.VerdictFields(), StringComparison.Ordinal); // the step went on to 1426's guardian, by its own way
        Assert.Equal(0, CastsAt(t, Cynic));
    }

    /// <summary>On the block's last house the same stop fails the step by its name, <c>hop:aggro:deadly-on-route</c>, which the autopilot sets aside; no house is passed on to.</summary>
    [Fact]
    public void On_the_last_house_the_villa_trip_fails_by_the_name()
    {
        var (t, run, status) = VillaTrip(houses: 1);

        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("villa", StringComparison.Ordinal)).Take(12));
        Assert.True(status == ScenarioStatus.Failed, trace);
        Assert.True(run.VerdictFields().Contains(" tried=1 ok=no reason=hop:aggro:" + WakeReachWalk.DeadlyOnRoute, StringComparison.Ordinal), run.VerdictFields() + " :: " + trace);
        Assert.Empty(t.Lines("villa: recovery=next-house:"));
        Assert.Equal(0, CastsAt(t, Cynic));
    }
}
