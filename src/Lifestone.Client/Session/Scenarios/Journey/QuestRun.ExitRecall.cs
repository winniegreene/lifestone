using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Magic;
using Lifestone.Client.World;
using Lifestone.Data.World;

using Lifestone.Client.Session.Actions.Trackers;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    private int? _exitRecallResume;
    private double? _recallDelay;

    /// <summary>How long a recall refused as too busy is asked again, once a second, before the walk out: the bound of the wait for her last action to end.</summary>
    internal const double RecallBusySeconds = 10;

    /// <summary>A test's recall delay and run speed, for a run with no dats.</summary>
    internal (double DelaySeconds, double RunMetresPerSecond)? ExitReadForTest { get; set; }

    /// <summary>
    /// A go step: the walk (<see cref="Go"/>), or, with <c>--quest-exit-recall</c> on and the step the walk to a dungeon's exit portal whose next place is outside (<see cref="QuestExitRecallRule.IsDungeonExit"/>),
    /// <c>/lifestone</c> when its time is the shorter (<see cref="QuestExitRecallRule.Decide"/>). Check before (both times read and logged), act (<see cref="IActionApi.RecallLifestone"/>), check after (she stands in her
    /// bound lifestone's landblock). A refusal or a miss is one named recovery: the walk out.
    /// </summary>
    private IEnumerable<ActionHandle?> GoOrRecall(QuestStep step, int index)
    {
        if (Context.Facts.QuestExitRecall && QuestExitRecallRule.IsDungeonExit(_quest, index, out var resume) && ExitChoice(step, index) is { } choice)
        {
            if (choice.Recall && HomeNotNow() is { } lasts)
            {
                Log($"quest exit: {step.What}: check before: {choice.Text}; /lifestone is not sent: {lasts}: the walk out, which fights back on its way");
                Say(AutopilotPlain.WalksOutUnderAttack(AutopilotPlain.Place(PlaceKey(Here().CellId >> 16) ?? _quest.Name), S.State.Policy.Role));
            }
            else if (choice.Recall)
            {
                var c = CultureInfo.InvariantCulture;
                var bound = Context.Facts.BoundAt!.Value;
                var town = PlaceKey(bound.CellId >> 16) ?? "her";
                var dungeon = AutopilotPlain.Place(PlaceKey(Here().CellId >> 16) ?? _quest.Name);
                var mana = S.State.Self.Qualities.TryGetVitalLevels(Mage.MageTemplate.MaxMana, out var m, out _) ? m : 0;
                Log(string.Create(c, $"quest exit: {step.What}: check before: {choice.Text}; act: /lifestone (mana {mana} halves)"));
                var recall = S.Actions.RecallLifestone(ActionSource.Automation);
                yield return recall;
                var busySince = S.Clock.Now;
                while (recall.Outcome is { Code: AttackTrackerBase.TooBusyCode } && S.Clock.Now - busySince < RecallBusySeconds)
                {
                    // ACE refuses the recall while she is still in an action (Player_Location.cs TooBusyToRecall: IsBusy, as the last pick-up's motion runs): it is asked again once the action can have ended, each time logged
                    var asked = S.Clock.Now;
                    foreach (var h in Until(() => S.Clock.Now - asked >= 1, 1.5)) { yield return h; }

                    if (HomeNotNow() is { } now)
                    {
                        Log($"quest exit: {step.What}: /lifestone is not sent again: {now}");
                        break;
                    }

                    Log(string.Create(c, $"quest exit: {step.What}: the server answered too busy ({S.Clock.Now - busySince:0.0} s of {RecallBusySeconds:0}): /lifestone again"));
                    recall = S.Actions.RecallLifestone(ActionSource.Automation);
                    yield return recall;
                }

                var landed = S.State.Self.Position is { } at && at.CellId >> 16 == bound.CellId >> 16;
                Log(string.Create(c, $"quest exit: {step.What}: check after: {Describe(recall)}; landblock 0x{(S.State.Self.Position?.CellId ?? 0) >> 16:X4}, the lifestone's 0x{bound.CellId >> 16:X4}: {(landed ? "recalled" : "not recalled")}"));
                if (landed)
                {
                    Say(AutopilotPlain.RecalledOutOfDungeon(town, dungeon));
                    _exitRecallResume = resume;
                    _read = string.Create(c, $"via=lifestone-recall at=0x{S.State.Self.Position?.CellId ?? 0:X8} next={resume}");
                    yield break;
                }

                Context.Log.Warn("station", string.Create(c, $"[live {Name} t={S.Clock.Now:0.0}] quest exit: the recall did not take her out: recovery=walk-out (the dungeon's exit portal)"));
                Say(AutopilotPlain.RecallFailedWalksOut(dungeon));
            }
        }

        foreach (var h in Go(step)) { yield return h; }
    }

    private string? HomeNotNow() => Context.Facts.WayHomeShort?.Invoke(S);

    /// <summary>The decision of the walk to the exit portal at <paramref name="index"/>, or null (logged) when something it reads is not known: the walk is kept.</summary>
    private QuestExitRecallRule.Decision? ExitChoice(QuestStep step, int index)
    {
        var c = CultureInfo.InvariantCulture;
        if (Context.Facts.BoundAt is not { } bound)
        {
            Log($"quest exit: {step.What}: no bound lifestone known to this run (TODO(quest-exit-recall-bound)): the walk out");
            return null;
        }

        if (S.State.Self.Position is not { } here || Delay() is not { } delay || RunSpeed() is not { } speed)
        {
            Log($"quest exit: {step.What}: her place, the recall motion's length or her run speed is not read: the walk out");
            return null;
        }

        var (portal, arrival, next) = (step.Place!, _quest.Steps[index + 1].Place!, _quest.Steps[index + 2].Place!);
        var toExit = here.CellId >> 16 == portal.Cell >> 16 && portal.Point is { } front ? Vector3.Distance(here.Origin, front) : double.NaN;
        var outside = Metres(arrival.Cell, arrival.Point.GetValueOrDefault(), next.Cell, next.Point.GetValueOrDefault());
        var fromStone = Metres(bound.CellId, bound.Origin, next.Cell, next.Point.GetValueOrDefault());
        if (double.IsNaN(toExit) || outside is not { } leg2 || fromStone is not { } leg3)
        {
            Log($"quest exit: {step.What}: a leg's metres are not known (to the portal {toExit:0}, out {outside}, from the lifestone {fromStone}): the walk out");
            return null;
        }

        var decision = QuestExitRecallRule.Decide(new QuestExitRecallRule.Input(toExit, leg2.Metres, leg3.Metres, speed, delay));
        Log(string.Create(c, $"quest exit: {step.What}: to the portal {toExit:0} m (straight line, a lower bound), out to {next.Name} {leg2.Metres:0} m ({leg2.How}), from the lifestone {leg3.Metres:0} m ({leg3.How}); run {speed:0.0} m/s; ACE's recall delay {delay:0.0} s (LifestoneRecall motion length, Player_Location.cs HandleActionTeleToLifestone); {decision.Text}"));
        return decision;
    }

    /// <summary>Metres between two places: the land graph's route when both are outdoor cells, else the straight line over the global plane.</summary>
    private static (double Metres, string How)? Metres(uint fromCell, Vector3 fromPoint, uint toCell, Vector3 toPoint)
    {
        var (a, b) = (new CellFrame(fromCell, new AcFrame(fromPoint, Quaternion.Identity)).ToGlobal(), new CellFrame(toCell, new AcFrame(toPoint, Quaternion.Identity)).ToGlobal());
        var route = WalkStops.RouteLeft(Movement.Wayfinding.LandGraph.Routes, fromCell, new Vector2((float)a.X, (float)a.Y), toCell, new Vector2((float)b.X, (float)b.Y));
        if (route is { } metres)
        {
            return (metres, "the land graph's route");
        }

        var straight = Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
        return double.IsFinite(straight) ? (straight, "straight line, no route") : null;
    }

    /// <summary>ACE's delay: <c>GetAnimationLength(MotionCommand.LifestoneRecall)</c> over her motion table (<c>Player_Location.cs</c>, <c>HandleActionTeleToLifestone</c>); null when the dats or her table are not at hand.</summary>
    private double? Delay()
    {
        if (ExitReadForTest is { } test)
        {
            return test.DelaySeconds;
        }

        if (_recallDelay is { } known)
        {
            return known;
        }

        if (Context.Dats is not { } dats || !S.State.Objects.TryGet(S.State.Self.Guid, out var self) || self.Physics.MotionTableId is not (> 0 and var tableId))
        {
            return null;
        }

        var source = new DatAnimationSource(dats);
        return source.GetMotionTable(tableId) is { } table ? _recallDelay = CastGesturePlanner.AceAnimationLength(table, source, MotionCommands.NonCombat, QuestExitRecallRule.LifestoneRecallMotion) : null;
    }

    private double? RunSpeed()
    {
        if (ExitReadForTest is { } test)
        {
            return test.RunMetresPerSecond;
        }

        if (Context.Dats is not { } dats)
        {
            return null;
        }

        var run = QualitiesWeenie.FromSkillTable(S.State.Self.Qualities, SkillTableData.Load(dats), Context.Log).RunSkill;
        return run > 0 ? CreaturePace.RunSpeed(run) : null;
    }
}
