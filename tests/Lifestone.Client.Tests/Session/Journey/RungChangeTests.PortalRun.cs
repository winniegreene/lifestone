using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The portal run (<c>--walk-portal-run</c>; docs/session.md section 196.6) on the shape of sprint m6r6's stop at the Tusker Barracks (<c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>, 2026-12-07 20:03:57.101 UTC): she landed from the
/// Facility Hub at 0xF07E0040 (171.6, 188.8), 17 m by straight line from the front of the Barracks' entry, and in the walk's first frame (walk_s=0.0, no route yet) the as-they-come rule stood her for 'Armored Tusker' 0x8000A591
/// chasing her 24.2 m away. Here the hub's portals drop her where they did, and the same Armored Tusker comes 24.2 m from her in the walk's first frame, chasing her and not attacking (west of her, so it stands inside her landblock). The creature is priced at that line's
/// numbers (1.83 a second derived, a largest hit of 11.6, 435 health, 17.1 s to kill); the guard's race is run 10's (<see cref="WalkingRace"/>), which the as-they-come rule stands on as it did live. The walk's route is published
/// by the test in the walk's second frame, as the runner publishes its plan (live, each walk to an entry's front planned within 0.09 s). The rig's body runs along x at 4 m/s for 2 s, not along the route; the read counts her metres
/// off it.
/// </summary>
public sealed partial class RungChangeTests
{
    private const uint PortalChaser = 0x8000A591;

    // The Barracks' entry as its profile holds it (tusker-barracks.json: landblock_instance guid 0x7F07F000, weenie 22661, the front point 3 m along its facing, PropertyInt 86 of 40).
    private static GroundEntry BarracksEntry => new(22661, 0x7F07F000, 0xF07F0039, new Vector3(177.07f, 15.6767f, 12.005f), 0xF07F0039, new Vector3(176.8652f, 12.6837f, 12.01f), 40, null, false);

    private static HuntingGround Barracks => Ground("tusker-barracks", BarracksEntry, 0x5A4801B5) with { Name = "Tusker Barracks" };

    /// <summary>
    /// Level 40 to the Barracks by the Facility Hub, the Flame Bolt line, a bolt kills its target. The walk to the entry's front runs 2 s; in its first frame the Armored Tusker comes, and from its second frame the walk's route from
    /// where she stands to the front is published (<paramref name="routeAtOnce"/>: in the first frame, before any stop is judged).
    /// </summary>
    private static (RungRig Rig, JourneyContext Context) LandingRig(WalkPortalRunMode mode, (uint Cell, Vector3 At)? landing = null, bool routeAtOnce = false)
    {
        var t = new RungRig(level: 40, spells: [.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        t.Portals(Routes, "holtburg-to-network", "network-to-facility-hub", "hub-barracks");
        t.Entry(BarracksEntry, Barracks);
        t.CastAt = (_, target) => t.Kill(target);
        if (landing is { } drop)
        {
            t.DropOverride[Routes.Edge("hub-barracks").Guid] = drop; // in the hop's own landblock, so its check after holds
        }

        t.R.H.State.Objects.WalkAwareness.WalkPortalRun = mode;
        var context = t.Context(Barracks, new CreaturePaces(_ => 3.0));
        context.Facts.Race = (_, _) => WalkingRace();
        context.Facts.ComingRead = (_, _, guid, at, heard, chase) => new ComingCreature(guid, "Armored Tusker", at, heard, 1.83, 11.6, 435, 17.1, chase + "; m6r6's numbers at 20:03:57.101 (the test's guard)");
        var first = true;
        t.Travel.RunsFor = r =>
        {
            if (r.Destination.Name != "entry-front" || !first)
            {
                return null;
            }

            first = false;
            return 2;
        };
        var published = false;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            if (r.Destination.Name != "entry-front" || arrived)
            {
                return;
            }

            if (ran == 0 && !t.R.H.State.Objects.TryGet(PortalChaser, out _))
            {
                t.Bystander(PortalChaser, "Armored Tusker", -24.2f, wcid: ArmoredTuskerWcid); // west of her, inside her landblock
                Chases(t, PortalChaser);
            }

            if (!published && (ran > 0 || routeAtOnce))
            {
                published = true;
                var here = t.R.H.State.Self.Position!.Value;
                var front = new CellFrame(r.Destination.Location.Position.CellId, new AcFrame(r.Destination.Location.Position.Local, Quaternion.Identity));
                t.R.H.State.Objects.WalkAwareness.PublishRoute(r, new NavPath(NavPathStatus.Found, [new NavWaypoint(new CellFrame(here.CellId, new AcFrame(here.Origin, Quaternion.Identity)), false), new NavWaypoint(front, false)], null, []));
            }
        };
        return (t, context);
    }

    /// <summary>Off: as today. She stands for the Armored Tusker in the walk's first frame, fights it as it comes, and the walk is planned again; the portal run reads nothing and says nothing.</summary>
    [Fact]
    public void Off_the_chaser_at_the_landing_is_stood_for_as_today()
    {
        var (t, context) = LandingRig(WalkPortalRunMode.Off);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Single(t.Lines("the walk is stopped: 'Armored Tusker' 0x8000A591 is chasing her 24.2 m away and will catch her anyway: she stands and fights it as it comes (as-they-come;"));
        Assert.Single(t.Lines("fight-back 1 on the run leg: the walk is stopped;"));
        Assert.Equal(1, CastsAt(t, PortalChaser));
        Assert.Equal(2, t.Travel.Requests.Count(r => r.Destination.Name == "entry-front"));
        Assert.Empty(t.Lines("walk-portal-run"));
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
    }

    /// <summary>
    /// On: the stand of the walk's first frame waits for the walk's plan (17 m by straight line, the plan not come), and once the route is read she runs on into the portal instead: no fight-back, no bolt, one walk to the front, the
    /// Armored Tusker left behind by name, and the entry used. The HUD says why, with the portal, the creature and the metres read then.
    /// </summary>
    [Fact]
    public void On_she_runs_on_into_the_portal_with_the_chaser_behind_her()
    {
        var (t, context) = LandingRig(WalkPortalRunMode.On);
        var heard = new HeardStation(new RungChangeStation());
        var (run, status) = t.RunStation(heard, context, each: heard.Listen);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        var waits = Assert.Single(t.Lines(PortalRun.Line + "the stop waits for the walk's plan (Tusker Barracks entry: "));
        Assert.Contains("m off by straight line, under the 50 m, and the walk is not planned yet (0.0 s of at most 2 s)), instead of: 'Armored Tusker' 0x8000A591 chasing her 24.2 m away, stood for as it comes", waits, StringComparison.Ordinal);
        var runs = Assert.Single(t.Lines(PortalRun.Line + "she runs on into Tusker Barracks entry: "));
        Assert.Contains("m left on the walk's route, under the 50 m, instead of: 'Armored Tusker' 0x8000A591 chasing her", runs, StringComparison.Ordinal);
        Assert.Contains("(the owner's ruling of 2026-12-07; the safety lines stand)", runs, StringComparison.Ordinal);
        Assert.Empty(t.Lines("the walk is stopped:"));
        Assert.Empty(t.Lines("fight-back 1 on the run leg"));
        Assert.Equal(0, CastsAt(t, PortalChaser));
        Assert.Single(t.Travel.Requests, r => r.Destination.Name == "entry-front");
        Assert.Contains("use:" + BarracksEntry.Guid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture), t.Events);
        Assert.Equal(0x5A48u, t.Landblock);
        var said = Assert.Single(heard.Said, l => l.StartsWith("Running into", StringComparison.Ordinal));
        Assert.Matches(@"^Running into the Tusker Barracks portal: an Armored Tusker after her, \d+ m to go\.$", said);
        Assert.Null(AutopilotPlain.Jargon(said));
    }

    /// <summary>Report: the shadow line is written where on would hold the stop, and nothing else changes: the same stand, fight-back, bolt, walks and server orders as off.</summary>
    [Fact]
    public void Report_writes_the_shadow_line_and_changes_nothing()
    {
        var (off, offContext) = LandingRig(WalkPortalRunMode.Off);
        var (offRun, offStatus) = off.RunStation(new RungChangeStation(), offContext);
        var (t, context) = LandingRig(WalkPortalRunMode.Report);
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.Equal(offStatus, status);
        Assert.Equal(offRun.VerdictFields(), run.VerdictFields());
        Assert.Equal(off.Events, t.Events);
        Assert.Equal(off.Travel.Requests.Select(r => r.Destination.Name), t.Travel.Requests.Select(r => r.Destination.Name));
        var shadow = Assert.Single(t.Lines(PortalRun.Shadow));
        Assert.Contains(PortalRun.Shadow + "would hold this stop for the walk's plan (Tusker Barracks entry: ", shadow, StringComparison.Ordinal);
        Assert.Contains("instead of: 'Armored Tusker' 0x8000A591 chasing her 24.2 m away, stood for as it comes", shadow, StringComparison.Ordinal);
        Assert.Contains("nothing is decided by it (--walk-portal-run=report)", shadow, StringComparison.Ordinal);
        Assert.Single(t.Lines("the walk is stopped: 'Armored Tusker' 0x8000A591 is chasing her 24.2 m away"));
        Assert.Empty(t.Lines(PortalRun.Line));
    }

    /// <summary>
    /// A fight-back already under way: she lands 60 m south of the front (in the hop's landblock 0xF07E), the walk's route is read in its first frame (60 m, over the limit), and she stands for the Armored Tusker as today. Her first
    /// bolt leaves it alive, and she is 20 m from the front on the route when it lands (the test moves her, as a step for a line does). Under on the fight-back ends by name before its next cast, the walk is planned again and runs on into the portal; under off it
    /// goes on, the second bolt kills, as today; under report it goes on too, with one shadow line.
    /// </summary>
    [Theory]
    [InlineData(WalkPortalRunMode.Off, 2, null)]
    [InlineData(WalkPortalRunMode.Report, 2, PortalRun.Shadow + "would end fight-back 1 here and run on into Tusker Barracks entry: 20.0 m left on the walk's route, under the 50 m; nothing is decided by it (--walk-portal-run=report)")]
    [InlineData(WalkPortalRunMode.On, 1, PortalRun.Line + "fight-back 1 ends: she runs on into Tusker Barracks entry: 20.0 m left on the walk's route, under the 50 m (the owner's ruling of 2026-12-07; the safety lines stand)")]
    public void A_fight_back_under_way_ends_by_name_when_the_portal_comes_within_the_limit(WalkPortalRunMode mode, int casts, string? line)
    {
        // the front stands at 0xF07F0039 (176.9, 12.7): 60 m south of it is 0xF07E003F (176.9, 144.7), 20 m south 0xF07E0040 (176.9, 172.7)
        var front = BarracksEntry.Front;
        var (t, context) = LandingRig(mode, landing: (0xF07E003F, new Vector3(front.X, front.Y + 192 - 60, 12)), routeAtOnce: true);
        var cast = 0;
        t.CastAt = (_, target) =>
        {
            if (++cast == 1)
            {
                var step = new Vector3(front.X, front.Y + 192 - 20, 12);
                t.Put(0xF07E0040, step); // her step during the fight: 20 m left on the route
                t.MoveObject(PortalChaser, 0xF07E0040, step - new Vector3(6, 0, 0)); // and it chases her there
                return;
            }

            t.Kill(target);
        };
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", t.R.H.Log.Lines.TakeLast(14)));
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Single(t.Lines("fight-back 1 on the run leg: the walk is stopped;"));
        Assert.Equal(casts, CastsAt(t, PortalChaser));
        Assert.Equal(line is null ? [] : new[] { line }, t.Lines("walk-portal-run").Select(l => l[l.IndexOf("walk-portal-run", StringComparison.Ordinal)..]));
        var ended = t.Lines("fight-back 1 on the run leg: it ends before its next cast: ");
        if (mode == WalkPortalRunMode.On)
        {
            Assert.Contains("fight-back 1 on the run leg: it ends before its next cast: she runs on into Tusker Barracks entry: 20.0 m left on the walk's route, under the 50 m (1 cast(s), 0 kill(s) so far)", Assert.Single(ended), StringComparison.Ordinal);
            Assert.True(t.R.H.State.Objects.TryGet(PortalChaser, out _)); // left behind alive
            Assert.Empty(t.Lines("fight-back 2 on the run leg"));
        }
        else
        {
            Assert.Empty(ended);
            Assert.Single(t.Lines("fight-back: 'Armored Tusker' 0x8000A591 is dead"));
        }

        Assert.Equal(2, t.Travel.Requests.Count(r => r.Destination.Name == "entry-front")); // planned again after the fight-back, either way
        Assert.Equal(0x5A48u, t.Landblock);
    }

    /// <summary>A station whose HUD sentences are kept as they are said (<see cref="IStationSays"/>), each step.</summary>
    private sealed class HeardStation(IStation inner) : IStation
    {
        private IStationRun? _run;
        private double _at = double.NaN;

        public List<string> Said { get; } = [];

        public string Name => inner.Name;

        public StationNeeds Needs => inner.Needs;

        public IStationRun Start(JourneyContext context) => _run = inner.Start(context);

        public void Listen()
        {
            if (_run is IStationSays { Said: { } said } && said.At != _at)
            {
                _at = said.At;
                Said.Add(said.Text);
            }
        }
    }
}
