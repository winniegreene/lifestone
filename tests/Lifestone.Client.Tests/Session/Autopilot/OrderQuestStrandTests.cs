using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// A death that drops a quest order's station leaves no stale quest flag (a quest order over the scripted ACE, the patterns of <see cref="OrderArmTests"/> and <see cref="OrderErrandTripTests"/>): a logistics trip after it (the
/// reconnect audit's supply trip) counts as a trip and is not read as the quest's end.
/// </summary>
public sealed class OrderQuestStrandTests(ITestOutputHelper output)
{
    private const string TuskKey = "tusk-female";

    /// <summary>
    /// The den world at home, the quest station scripted by <paramref name="quest"/>, the logistics station by <paramref name="logistics"/> (a null answer: the real station), and the trophy the test's own copy of the tusk file (no
    /// ladder band).
    /// </summary>
    private (ApWorld World, AutopilotScenario Autopilot) DenWorld(
        Func<StationSpec, ApWorld, IStationRun?>? quest,
        Func<StationSpec, ApWorld, IStationRun?>? logistics = null,
        AutopilotOptions? options = null,
        Action<ApWorld>? prepare = null,
        Func<ApWorld, IAutopilotSession>? host = null)
    {
        var w = new ApWorld(Den, output);
        prepare?.Invoke(w);
        w.Factory.Script = spec => spec.Kind switch
        {
            StationKinds.Quest => quest?.Invoke(spec, w),
            StationKinds.Logistics => logistics?.Invoke(spec, w),
            _ => null,
        };
        var autopilot = w.Autopilot(options ?? new AutopilotOptions(), null, host?.Invoke(w));
        autopilot.TrophyQuests = [TrophyQuestTests.TuskFemale()];
        return (w, autopilot);
    }

    private static int Made(ApWorld w, string kind) => w.Factory.Made.Count(s => s.Kind == kind);

    private static void Died(ApWorld w, string text) => w.Trip.Vendor.H.R.Bus.Publish(new PlayerDied(text, 0, DeathNoticeSource.VictimNotification));

    /// <summary>A quest order for the tusk, asked before the run's first step: the known state at home is its first safe point.</summary>
    private static ScenarioOrder AskTusk(AutopilotScenario autopilot, string id = "o-1")
    {
        var order = new ScenarioOrder(id, ScenarioOrderKind.Quest, TuskKey);
        Assert.Null(autopilot.AskOrder(order));
        return order;
    }

    // ------------------------------------------------------------------------------------------------ the stale quest flag after a death (predates M7)

    /// <summary>The host's double (as <c>AutopilotResumeTests</c>' own): a reconnect leaves the world; the login walks back into it after a few steps.</summary>
    private sealed class Host(ApWorld w) : IAutopilotSession
    {
        private int _steps;

        public string? LoginFailure => null;

        public void Reconnect()
        {
            _steps = 0;
            w.LeaveWorld();
        }

        public ScenarioStatus StepLogin(double now)
        {
            if (++_steps < 4)
            {
                return ScenarioStatus.Running;
            }

            w.Trip.Vendor.H.Phase(SessionPhase.Idle, SessionPhase.InWorld);
            w.Relogin();
            return ScenarioStatus.Succeeded;
        }
    }

    [Fact]
    public void A_logistics_trip_after_a_death_that_dropped_a_quest_station_counts_as_a_trip_and_is_not_read_as_the_quests_end()
    {
        var ground = GroundCatalog.Get(Den);
        var (w, autopilot) = DenWorld(
            (spec, world) => new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    Died(world, "You have been slain on the errand!");
                }

                return null; // the station never ends by itself: the death drops it
            }, () => $"key={TuskKey} from=home steps=0/3 done=no ok=no fail=none"),
            prepare: x => x.HeldAfterRelogin = l => ground.IsCarried(l.Wcid) ? l.Keep : Math.Max(l.StopUnder, l.TripUnder - 1), // the login after the drop delivers supply lines under their trip line: the reconnect audit makes a supply trip
            host: x => new Host(x));
        var order = AskTusk(autopilot);

        w.Run(autopilot, a => order.Ended || a.StopName is not null, 20000);
        Assert.Equal((ScenarioOrderState.Failed, "failed:quest:tusk-female:death"), (order.State, order.Outcome));
        Assert.True(order.Cut); // M7 slice S4: the death that dropped the station is a cut: its owner takes the order again once
        Assert.Contains(w.Lines, l => l.StartsWith("autopilot quest: the errand tusk-female was cut: it is not run again this trip (a death dropped its station; no trip is owed for it", StringComparison.Ordinal));
        var trips = autopilot.TripsMade;
        var deathAt = w.Lines.Count();

        w.Run(autopilot, a => (a.State == AutopilotState.KnownState && Made(w, StationKinds.Death) > 0) || a.StopName is not null, 20000);
        Assert.Equal(AutopilotState.KnownState, autopilot.State); // the death is over; the known state has not decided yet
        w.Drop(); // the session drops before it does: the reconnect's audit decides first
        w.Run(autopilot, a => (a.State != AutopilotState.Trip && w.Lines.Skip(deathAt).Any(l => l.StartsWith("autopilot trip: station logistics ended", StringComparison.Ordinal))) || a.StopName is not null, 30000);

        var after = w.Lines.Skip(deathAt).ToList();
        Assert.Contains(after, l => l.StartsWith("reconnect: try 1 of", StringComparison.Ordinal) && l.Contains(" ok: back in the world", StringComparison.Ordinal));
        Assert.Contains(after, l => l.Contains("audit: supplies short", StringComparison.Ordinal)); // the trip begun before any known state's decision
        Assert.Equal(trips + 1, autopilot.TripsMade); // counted as the trip it is
        Assert.DoesNotContain(after, l => l.StartsWith("autopilot quest: ended key=tusk-female", StringComparison.Ordinal)); // never read as the errand's end
        Assert.Equal(1, Made(w, StationKinds.Quest));
        Assert.Null(autopilot.StopName);
    }
}
