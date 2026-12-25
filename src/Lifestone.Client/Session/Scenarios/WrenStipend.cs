using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Wren visits Monroe between workshop jobs. Her Academy placement leaves ACE recalls disabled.</summary>
internal sealed class WrenStipend(JourneyContext context)
{
    private static readonly Quest Quest = QuestCatalog.Get(MonroeStipend.Key);
    private readonly RungPortal _arwic = RungPortal.Of(context.Routes.Edge("arwic-to-network"), context.Routes);
    private readonly RungPortal _network = RungPortal.Of(context.Routes.Edge("network-to-holtburg"), context.Routes);
    private IScenario? _leg;
    private double _retryAfter;
    private double _returnAfter;

    internal string? Stage => _leg is QuestRun ? "collecting stipend" : _leg is null ? null : "returning from Arwic";

    internal static WrenStipend Create(ILogSink log, HeadlessJourneyRunnerHost runner, IAutopilotCheckpointStore? store, uint guid) =>
        new(CreateContext(log, runner, store, guid));

    internal static JourneyContext CreateContext(ILogSink log, HeadlessJourneyRunnerHost runner, IAutopilotCheckpointStore? store, uint guid)
    {
        const string name = TestAccounts.WrenCharacter;
        var facts = new JourneyFacts();
        var context = new JourneyContext
        {
            Character = name, Account = TestAccounts.Wren, Log = log, Facts = facts,
            // Portal approaches can stand in the corridor next to the portal's room.
            // The hop needs the same cell geometry as Wren's walker to resolve that corridor.
            Dats = runner.Dats, Runners = runner, Travel = new JourneyTravel(name, facts, log, runner),
            Spells = SpellTableData.Load(runner.Dats).Spells,
            QuestStore = store, Quests = store is null ? new QuestTimers(name) : QuestTimers.Load(store, name),
        };
        context.BindQuestTimers(guid);
        return context;
    }

    // Called only at the post, after the Leadership round and with no outstanding transfer.
    internal bool TryStart(IGameSessionView session, double now)
    {
        if (_leg is not null || now < _retryAfter || !context.QuestTimersInUse.IsDue(Quest, session.Clock.Time.GetUtcNow()) ||
            PackView.ReceiveRoom(session.State) <= 0) return false;

        // Both steps, including the done check and timer save. Wren handles the return instead of /lifestone.
        _leg = new QuestRun(context, Quest, JourneyPlans.FromHome, null, steps: "0-1");
        return true;
    }

    internal bool Step(IGameSessionView session, double now)
    {
        if (_leg is null)
        {
            // Recover from a failed visit or a restart in either town, even after the timer was saved.
            if (session.State.Self.Position is not { } here || ReturnPortal(here.CellId) is not { } portal) return false;
            if (now < _returnAfter) return true;
            _leg = new PortalHopLeg(context, portal, "return to Wren's workshop");
        }

        if (_leg.Step(session, now) == ScenarioStatus.Running) return true;
        if (_leg is QuestRun visit)
        {
            context.Log.Info("wren", $"Monroe: {visit.VerdictFields()}");
            if (!visit.Ok) _retryAfter = now + BuffBotRule.HourSeconds;
            visit.Dispose();
        }
        else if (_leg.Failure is { } failure)
        {
            context.Log.Info("wren", $"Stipend return failed: {failure}. Retrying in 30 seconds.");
            _returnAfter = now + 30;
        }
        _leg = null;
        return true;
    }

    private RungPortal? ReturnPortal(uint cell)
    {
        var block = (ushort)(cell >> 16);
        return _arwic.FromLandblocks.Contains(block) ? _arwic : _network.FromLandblocks.Contains(block) ? _network : null;
    }
}
