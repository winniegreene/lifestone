using System.Numerics;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M7 slice S3, the review's scenario#0 (docs/instructions.md section 16 amendment 10: the sub-fight's call again is a deferral a quest order survives). Over the rig of <see cref="SubFightWatchTests"/> (the climber, a REAL
/// <see cref="FightScenario"/> inside the scripted quest station, on the fight's own scripted caster), with a quest order in place of the start quest and a quest with no ladder band: the leave of the errand's fight for mana
/// keeps the quest callable and is called again from home, so the order stays taken over the leave; the errand's second run fails, and that failure ends the order by its own name on the order's road (no station failure, no
/// recovery spent), where before the leave had ended the order and the second run, with no order in hand, went through the station failure's recovery.
/// </summary>
public sealed class OrderSubFightTests(ITestOutputHelper output)
{
    private const string Key = "order-subfight-test";
    private const string Slave = "Tusker Slave";
    private static readonly string[] Drinks = ["Potion", "Draught", "Tonic", "Tincture", "Elixir", "Brew", "Stew"];

    /// <summary>A hunt-until on the Lodge with no ladder band (a failed run of it took the station failure's road with no order in hand).</summary>
    private static Quest Hunt() => new()
    {
        Key = Key,
        Name = "An ordered hunt",
        Giver = null,
        Start = new QuestPlace(0xA9B40019, Vector3.Zero, "Holtburg"),
        Steps = [TrophyQuestTests.Step(0, QuestStepKind.HuntUntil, "the motes") with { Item = new QuestThing(6353, "Pyreal Mote"), Count = 16, Ground = "tusker-lodge" }],
        Done = new QuestDone(null, null, new QuestThing(6353, "Pyreal Mote")),
        TimerSeconds = null,
        Sources = ["the test's own record"],
    };

    /// <summary>The quest station's first run, scripted around the real fight (as <see cref="SubFightWatchTests"/>'s own): it steps the fight inside it and shows it.</summary>
    private sealed class QuestFight(string name, ApWorld w, FightManaTests.Rig rig) : IStationRun, IStationSubFight, IStationWorking, IDisposable
    {
        private ScenarioStatus _status = ScenarioStatus.Running;

        public FightScenario? Fight { get; private set; }

        public uint Tusker { get; private set; }

        public string Name => name;

        public string Stage => "fight";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => _status == ScenarioStatus.Succeeded;

        public IStoppableFight? SubFight => _status == ScenarioStatus.Running ? Fight : null;

        public double? WorkedAt => _status == ScenarioStatus.Running ? w.Now : null;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (_status != ScenarioStatus.Running)
            {
                return _status;
            }

            if (Fight is null)
            {
                w.Trip.Vendor.StandAt(FightManaTests.Den, new Vector3(FightManaTests.PlayerX, FightManaTests.PlayerY, 30));
                Tusker = rig.AddTusker();
                Fight = rig.Scenario();
            }

            var status = Fight.Step(session, now);
            return status == ScenarioStatus.Running ? status : _status = status;
        }

        public string VerdictFields() => $"key={Key} from=home steps=0/1 done=no xp=+0 reward_line=0 timer=none ok=no fail=none";

        public void Dispose() => Fight?.Dispose();
    }

    private sealed class World
    {
        public required ApWorld W { get; init; }

        public required AutopilotScenario Autopilot { get; init; }

        public required FightManaTests.Rig Rig { get; init; }

        public QuestFight? Run { get; set; }

        public int Quests { get; set; }
    }

    /// <summary>The climber of <see cref="SubFightWatchTests"/> (the Lodge's level, the fight rig's caster over the same world, Lifestone Recall in her book), with no start quest: the order asks the errand.</summary>
    private World Climber()
    {
        FightManaTests.Rig? rig = null;
        World? world = null;
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp };
        var (w, _) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec => ++world!.Quests == 1
                ? world.Run = new QuestFight(spec.Name, world.W, rig!) // the first run: the hunt's fight, left for mana
                : new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => $"key={Key} from=home steps=0/1 done=no xp=+0 reward_line=0 timer=none ok=no fail=give:no-answer") { Failure = "give:no-answer" }, // the call again: it fails
            new QuestTimers("Winnie"),
            prepare: made =>
            {
                var state = made.Trip.View.State;
                var held = state.Self.Inventory.Pack.Select(e => e.Guid).Where(g => !state.Objects.TryGet(g, out var o) || !Drinks.Any(d => (o.Name ?? string.Empty).Contains(d, StringComparison.Ordinal))).ToList();
                rig = new FightManaTests.Rig(mana: 400, stamina: 200, knowsDrain: true, world: made.Trip.Vendor.R) { HitsToKill = 400, TuskerFlags = WorldObjectTable.AttackableFlag };
                foreach (var guid in held)
                {
                    made.Trip.Vendor.Put(guid);
                }

                made.Trip.Vendor.R.Tick();
            },
            options: options);
        rig!.Caster.HealthPerCast = 18;
        rig.Caster.AnswerWields = true;
        w.Spells = new Dictionary<uint, SpellInfo>(rig.Caster.Table)
        {
            [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 50 },
        };
        w.Trip.Vendor.State.Self.Spellbook.Learn(RecallHome.LifestoneRecallSpell);
        var autopilot = w.Autopilot(options);
        autopilot.BuffsForTest = new RungBuffRead(static _ => 8, static _ => 4);
        autopilot.TrophyQuests = [Hunt()];
        world = new World { W = w, Autopilot = autopilot, Rig = rig };
        rig.Caster.TargetedCastHook = (_, _) => false;
        rig.Caster.CastHook = _ => false;
        return world;
    }

    private static void Pump(World x)
    {
        x.Rig.Caster.Pump();
        x.W.Trip.Vendor.R.Tick();
    }

    private static void Hit(World x, uint damage) => x.W.Trip.Vendor.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, Slave, 4, 0.1, damage, 4, false, 0));

    private static void TuskerHealth(World x, float fraction)
    {
        var h = x.W.Trip.Vendor.H;
        h.R.Reducer.OnUpdateHealth(h.R.Context, h.Header, new UpdateHealthEvent(x.Run!.Tusker, fraction));
    }

    private static string Tail(World x) => string.Join(" | ", x.W.Lines.Where(l => l.StartsWith("survival", StringComparison.Ordinal) || l.StartsWith("guard:", StringComparison.Ordinal) || l.StartsWith("retreat", StringComparison.Ordinal) || l.StartsWith("way out", StringComparison.Ordinal) || l.StartsWith("emergency", StringComparison.Ordinal)).TakeLast(14));

    /// <summary>At home after the leave the server's bars are back (no keeper in this world); in the trip nothing is touched.</summary>
    private static void HomeBars(World x)
    {
        if (x.Autopilot.State != AutopilotState.Trip)
        {
            x.Rig.Caster.SetVitals(400, 200);
            x.Rig.Caster.SetHealth(170);
        }
    }

}
