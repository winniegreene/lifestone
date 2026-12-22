using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>How a field re-check ended (<see cref="OutfitFieldCheck"/>).</summary>
public enum OutfitFieldOutcome
{
    /// <summary>Still running.</summary>
    Running,

    /// <summary>The wear pick ran to its end; the mark is spent.</summary>
    Ran,

    /// <summary>The moment passed while the outfit search still thought: nothing was worn, and the mark waits for the next quiet moment.</summary>
    Postponed,

    /// <summary>The moment passed while the search still thought, for the last time the mark waits (<see cref="OutfitField.MaxPostponed"/>): the mark is spent.</summary>
    Spent,

    /// <summary>The wear pick did not end within <see cref="OutfitField.RunSeconds"/>: the mark is spent.</summary>
    Late,
}

/// <summary>
/// One field re-check (<c>--outfit-field=on</c>; docs/session.md section 65, "The re-check in the field"), check, act, check: what she wears and the looted pieces of the mark; the wear pick alone (<see cref="ResupplyOptions.Wear"/>:
/// the equip pass with the outfit search and its set swap, no vendor); what the plan named and what she wears after. The fight steps it at a quiet moment and reads <see cref="Outcome"/>.
/// </summary>
public sealed class OutfitFieldCheck : IStationRun
{
    private readonly IStationRun _run;
    private readonly string _ground;
    private readonly ILogSink _log;
    private readonly Func<IGameSessionView, double, string?> _unquiet;
    private (uint Guid, string Name)[] _due = [];
    private HashSet<uint>? _before;
    private double _startedAt;
    private bool _passedTold;

    /// <param name="run">The wear pick alone, started (<see cref="ResupplyOptions.Wear"/>).</param>
    /// <param name="ground">The ground's name, for the HUD.</param>
    /// <param name="log">The log.</param>
    /// <param name="unquiet">Why the moment is not quiet now, or null (<see cref="OutfitField.Unquiet"/>).</param>
    public OutfitFieldCheck(IStationRun run, string ground, ILogSink log, Func<IGameSessionView, double, string?> unquiet) =>
        (_run, _ground, _log, _unquiet) = (run ?? throw new ArgumentNullException(nameof(run)), ground ?? throw new ArgumentNullException(nameof(ground)), log ?? throw new ArgumentNullException(nameof(log)), unquiet ?? throw new ArgumentNullException(nameof(unquiet)));

    /// <summary>The re-check over the journey's context: the wear pick alone on its ground.</summary>
    /// <param name="context">The journey's context.</param>
    /// <param name="unquiet">Why the moment is not quiet now, or null.</param>
    public static OutfitFieldCheck Start(JourneyContext context, Func<IGameSessionView, double, string?> unquiet)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new OutfitFieldCheck(new ResupplyStation(new ResupplyOptions(Wear: true)).Start(context), context.Dungeon.Name, context.Log, unquiet);
    }

    public string Name => "outfit-field";

    // The fight calls this before giving the station control. Preparing must never step
    // the station: a step is allowed to issue inventory and stance actions.
    internal bool Prepare(IGameSessionView session) =>
        _run is ResupplyRun run && run.PrepareField(session, _unquiet);

    internal bool Ready => _run is ResupplyRun { FieldReady: true };

    internal bool Current => _run is ResupplyRun { FieldCurrent: true };

    internal bool SalvageChecked { get; private set; }

    // Revalidate on each press. The field plan can be pending for more than one
    // material and a new pickup or a level can change which pieces it needs.
    internal bool TryReviewSalvage(out IReadOnlySet<uint>? releases)
    {
        SalvageChecked = true;
        releases = null;
        if (!Ready || !Current)
        {
            return false;
        }

        releases = (_run as ResupplyRun)?.FieldReleases;
        return true;
    }

    public string Stage => _run.Stage;

    public string? Failure { get; private set; }

    public double? WhereMaxMetres => null;

    public long Unmatched => 0;

    /// <summary>How it ended.</summary>
    public OutfitFieldOutcome Outcome { get; private set; }

    /// <summary>The looted pieces of the mark now worn, after the run.</summary>
    public IReadOnlyList<(uint Guid, string Name)> PutOn { get; private set; } = [];

    public bool Ok => Outcome == OutfitFieldOutcome.Ran;

    public string VerdictFields() => "outfit_field=" + Outcome.ToString().ToLowerInvariant();

    public ScenarioStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        var mark = OutfitField.For(session.State);
        var c = CultureInfo.InvariantCulture;
        if (_before is null)
        {
            _startedAt = now;
            _due = [.. mark.Due];
            _before = [.. SelfEquipJudge.Worn(session.State).Select(w => w.Guid)];
            _log.Info(OutfitField.LogCategory, string.Create(c, $"outfit field: check before: {OutfitField.Names(_due)} looted; she wears {_before.Count} piece(s); the wear pick runs alone, the outfit search in"));
        }

        if (now - _startedAt > OutfitField.RunSeconds)
        {
            mark.Clear();
            Failure = OutfitField.LateTodo;
            _log.Warn(OutfitField.LogCategory, string.Create(c, $"outfit field: {OutfitField.LateTodo} ({OutfitField.RunSeconds:0} s, stage {_run.Stage})"));
            return End(OutfitFieldOutcome.Late, ScenarioStatus.Failed);
        }

        if (_unquiet(session, now) is { } why)
        {
            if (_run is ResupplyRun { OutfitThinking: true })
            {
                var spent = mark.Postpone();
                if (spent)
                {
                    mark.Clear();
                }

                Failure = spent ? OutfitField.NoQuietTodo : "the moment passed: " + why;
                _log.Info(OutfitField.LogCategory, string.Create(c, $"outfit field: the moment passed ({why}) while the outfit search was still thinking; nothing was worn; {(spent ? "WARNING: " + OutfitField.NoQuietTodo : $"the re-check waits for the next quiet moment ({mark.Postponed} of {OutfitField.MaxPostponed})")}"));
                return End(spent ? OutfitFieldOutcome.Spent : OutfitFieldOutcome.Postponed, ScenarioStatus.Failed);
            }

            if (!_passedTold)
            {
                _passedTold = true;
                _log.Info(OutfitField.LogCategory, $"outfit field: the moment passed ({why}) while she was changing her gear (stage {_run.Stage}): the change finishes first");
            }
        }

        var status = _run.Step(session, now);
        if (status == ScenarioStatus.Running)
        {
            return ScenarioStatus.Running;
        }

        var after = SelfEquipJudge.Worn(session.State).Select(w => w.Guid).ToHashSet();
        if (_run is ResupplyRun { FieldRefreshAt: { } retry })
        {
            mark.RecheckAt = retry;
        }
        else if (_run is ResupplyRun { FieldInterrupted: true })
        {
            mark.Retain(guid => !after.Contains(guid) && session.State.Self.Inventory.Find(guid).Held);
            _log.Info(OutfitField.LogCategory, "outfit field: interrupted, remaining finds will be reconsidered after combat");
        }
        else
        {
            mark.Clear();
        }
        PutOn = [.. _due.Where(d => after.Contains(d.Guid))];
        var resupply = _run as ResupplyRun;
        var named = _due.Count(d => resupply?.OutfitNames(d.Guid) == true);
        _log.Info(OutfitField.LogCategory, string.Create(c, $"outfit field: check after: the wear pick ended {status}; the plan: {resupply?.OutfitPlanned ?? "unread"}, {named} of the {_due.Length} looted piece(s) named; {resupply?.EquipLine ?? "no equip line"}; {PutOn.Count} of them now worn{(PutOn.Count == 0 ? string.Empty : " (" + OutfitField.Names(PutOn) + ")")}; she wears {after.Count} piece(s), {after.Except(_before).Count()} put on, {_before.Except(after).Count()} taken off"));
        foreach (var piece in PutOn)
        {
            ArmourSetMemory.For(session.State).Say(AutopilotPlain.FoundPieceWorn(piece.Name, _ground));
        }

        Failure = status == ScenarioStatus.Succeeded ? null : _run.Failure ?? "the wear pick failed";
        return End(OutfitFieldOutcome.Ran, status);
    }

    private ScenarioStatus End(OutfitFieldOutcome outcome, ScenarioStatus status)
    {
        Outcome = outcome;
        return status;
    }
}
