using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The outfit's re-check in the field (<c>--outfit-field</c>; docs/session.md section 65, "The re-check in the field"): the loot step marks the outfit due for a piece the outfit search could weigh (<see cref="NoteFieldFinds"/>),
/// and starts a frozen search without taking control from combat. Only a finished, current plan can take the next quiet moment (<see cref="BeginFieldWear"/>, <see cref="FieldUnquiet"/>).
/// The wear pick may leave the magic mode for a swap, so she enters it again after.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>Starts the field re-check over the journey (<see cref="OutfitFieldCheck.Start"/>), given the fight's quiet rule; null in a host with no journey, where the mark waits for the town visit.</summary>
    public Func<Func<IGameSessionView, double, string?>, OutfitFieldCheck>? FieldWear { get; init; }

    private OutfitFieldCheck? _fieldCheck;
    private OutfitFieldCheck? _fieldPending;
    private double _fieldRetryAt;
    private ActionHandle? _fieldMagic;
    private double _fieldMagicAt;
    private bool _fieldNoJourneyTold;

    /// <summary>The field re-check asked for in a host whose fight has no journey to run the wear pick.</summary>
    public const string FieldNoJourneyTodo = "TODO(outfit-field-no-journey): this fight runs outside a journey, so it has no wear pick to run; a looted piece waits for the next town visit";

    /// <summary>
    /// After a corpse's pick-ups, with the outfit search on or in report and a rating desk: each appraised armour, clothing or jewellery piece taken (no caster) is weighed for the search's pool on the thinking thread
    /// (<see cref="OutfitWeighing"/>), her skills frozen here, so the town visit's pool reads it ready. Nothing waits for it: a piece not weighed yet is weighed in the pool.
    /// </summary>
    private void WeighFinds(IGameSessionView session, IEnumerable<uint> kept)
    {
        var state = session.State;
        var desk = OutfitScoreDesk.For(state);
        if (desk.SearchMode == GearJudgeMode.Off || desk.Rating is not { } rating)
        {
            return;
        }

        var pieces = new List<GearCandidate>();
        foreach (var guid in kept)
        {
            if (!state.Self.Inventory.Find(guid).Held || !state.Objects.TryGet(guid, out var item) || item is null)
            {
                continue;
            }

            var piece = SelfEquipJudge.CandidateOf(state, item);
            if (piece.Appraisal is { IsNotFound: false } && (piece.ItemType & SelfEquipJudge.CasterType) == 0 && GearScore.SlotOf(piece.ItemType, piece.Coverage, piece.ValidLocations) is GearSlot.Armour or GearSlot.Jewellery)
            {
                pieces.Add(piece);
            }
        }

        if (pieces.Count == 0)
        {
            return;
        }

        var skills = new QualitiesSkills(state.Self.Qualities.Copy());
        var weighing = OutfitWeighing.For(state);
        _log.Info(OutfitScoreDesk.LogCategory, string.Create(CultureInfo.InvariantCulture, $"outfit weigh: {pieces.Count} looted piece(s) go to the thinking thread to be weighed for the outfit search: {string.Join(", ", pieces.Select(p => $"'{p.Name}' 0x{p.Guid:X8}"))}"));
        _ = rating.Think("outfit weigh: looted pieces", () => weighing.Weigh(pieces, skills));
    }

    /// <summary>After a corpse's pick-ups: each piece taken that the outfit search could weigh (<see cref="OutfitField.Weighs"/>) marks the outfit due, said once a piece. Nothing with <c>--outfit-field=off</c>.</summary>
    private void NoteFieldFinds(IGameSessionView session, IEnumerable<uint> kept)
    {
        var state = session.State;
        var mode = OutfitScoreDesk.For(state).FieldMode;
        if (mode == GearJudgeMode.Off)
        {
            return;
        }

        var skills = new QualitiesSkills(state.Self.Qualities);
        var mark = OutfitField.For(state);
        foreach (var guid in kept)
        {
            var place = state.Self.Inventory.Find(guid);
            if (!place.Held || place.Kind == InventoryPlaceKind.Equipped || !state.Objects.TryGet(guid, out var item) || item is null)
            {
                continue;
            }

            var piece = SelfEquipJudge.CandidateOf(state, item);
            var name = string.Create(CultureInfo.InvariantCulture, $"'{item.Name}' 0x{guid:X8}");
            if (!OutfitField.Weighs(piece, skills, out var why))
            {
                if (!ArmourStore.IsWeighed(piece) || (piece.ItemType & SelfEquipJudge.CasterType) != 0)
                {
                    continue;
                }

                var goals = SalvageGoals.For(state);
                if (mode != GearJudgeMode.On || OutfitScoreDesk.For(state).KeepMode != GearJudgeMode.On || !goals.Acting
                    || !goals.TakesHeld(state, item) || piece.Appraisal is not { IsNotFound: false })
                {
                    _log.Info(OutfitField.LogCategory, $"outfit field: {name} looted marks nothing: {why}");
                    continue;
                }

                why = "check for future use before salvage, " + why;
            }

            if (mark.Mark(guid, item.Name ?? "piece"))
            {
                _log.Info(OutfitField.LogCategory, mode == GearJudgeMode.Report ? OutfitField.WouldLine(name) : $"outfit field: {name} looted ({why}): the outfit is due a background re-check");
            }
        }

        if (mode == GearJudgeMode.On && mark.Due.Count > 0)
        {
            PrepareFieldWear(session, session.Clock.Now);
        }
    }

    private void PrepareFieldWear(IGameSessionView session, double clock)
    {
        if (_fieldPending is not null || FieldWear is null || clock < _fieldRetryAt || clock < OutfitField.For(session.State).RecheckAt)
        {
            return;
        }

        var check = FieldWear(FieldUnquiet);
        if (check.Prepare(session))
        {
            _fieldPending = check;
            _log.Info(OutfitField.LogCategory, "outfit field: search started, the hunt continues");
        }
        else
        {
            // Reuse the loot settling interval while waiting for a buff, appraisal or reference map.
            _fieldRetryAt = clock + CombineSettleSeconds;
        }
    }

    /// <summary>Why the moment is not quiet for the wear pick, or null: the fight's own reads (<see cref="OutfitField.Unquiet"/>).</summary>
    private string? FieldUnquiet(IGameSessionView session, double clock)
    {
        var hostile = CombineUnsafe(session, clock) ?? (RefreshHostileOwn(session, clock, out var what) ? what : null);
        var busy = LootBusy || SplashPending || _killPendingAt >= 0 || CastUnanswered() is not null;
        return OutfitField.Unquiet(new OutfitFieldMoment(AttackersNow(session, clock), hostile, HealthUnderFloor(session, clock), busy, _stopRequest is not null || _spotRecall is not null, clock - _lootStepAt, CombineSettleSeconds));
    }

    /// <summary>At the choice, between kills: begins the field re-check when the outfit is due and the moment is quiet. Null when none begins (the choice goes on).</summary>
    private ScenarioStatus? BeginFieldWear(IGameSessionView session, double clock)
    {
        var state = session.State;
        var mark = OutfitField.For(state);
        var mode = OutfitScoreDesk.For(state).FieldMode;
        if (mark.Due.Count == 0 || mode == GearJudgeMode.Off)
        {
            _fieldPending = null;
            return null;
        }

        if (mode == GearJudgeMode.On && FieldWear is not null)
        {
            PrepareFieldWear(session, clock);
            if (_fieldPending is not { Ready: true })
            {
                return null; // no station step, stance change or wait for the worker
            }
        }

        if (FieldUnquiet(session, clock) is not null)
        {
            return null;
        }

        var gone = DropGone(state, mark);
        if (mark.Due.Count == 0)
        {
            _fieldPending = null;
            _log.Info(OutfitField.LogCategory, $"outfit field: {OutfitField.Names(gone)} worn already or no longer in her packs: no re-check");
            return null;
        }

        var quiet = $"a quiet moment between kills: no attacker, no hostile within {PackPeakReachMetres:0} m, no hit for {RefreshQuietSeconds:0} s, her health over the heal line, nothing in flight";
        if (mode == GearJudgeMode.Report)
        {
            _log.Info(OutfitField.LogCategory, $"outfit field (report): would run the wear pick now ({quiet}) for {OutfitField.Names(mark.Due)}; nothing is worn");
            mark.Clear();
            return null;
        }

        if (FieldWear is null)
        {
            if (!_fieldNoJourneyTold)
            {
                _fieldNoJourneyTold = true;
                _log.Warn(OutfitField.LogCategory, "outfit field: " + FieldNoJourneyTodo);
            }

            return null;
        }

        if (_fieldPending is not { Current: true } ready)
        {
            _log.Info(OutfitField.LogCategory, "outfit field: gear or character changed during the search, refreshing the plan");
            _fieldPending = null;
            PrepareFieldWear(session, clock);
            return null;
        }

        _log.Info(OutfitField.LogCategory, $"outfit field: {quiet}: the finished plan is checked for {OutfitField.Names(mark.Due)}");
        _fieldCheck = ready;
        _fieldPending = null;
        _phase = Phase.FieldWear;
        return FieldWearStep(session, clock);
    }

    /// <summary>Drops from the mark the pieces worn already or no longer in her packs, and returns them. Its own method: a lambda over the caller's locals would allocate at every choice.</summary>
    private static List<(uint Guid, string Name)> DropGone(GameState state, OutfitField mark)
    {
        var gone = mark.Due.Where(d => !state.Self.Inventory.Find(d.Guid).Held || state.Self.Inventory.Find(d.Guid).Kind == InventoryPlaceKind.Equipped).ToList();
        mark.Retain(guid => !gone.Exists(g => g.Guid == guid));
        return gone;
    }

    /// <summary>The field re-check's phase, one step a frame: the check's run, then the magic mode again if the wear pick left it (bounded by the stance's own wait).</summary>
    private ScenarioStatus FieldWearStep(IGameSessionView session, double clock)
    {
        if (_fieldCheck is { } check)
        {
            if (check.Step(session, clock) == ScenarioStatus.Running)
            {
                return ScenarioStatus.Running;
            }

            _fieldCheck = null;
            if (session.State.Self.Qualities.CombatMode != CombatModes.Magic)
            {
                _fieldMagic = session.Actions.SetCombatMode(CombatMode.Magic, ActionSource.Automation);
                _fieldMagicAt = clock;
                return ScenarioStatus.Running;
            }

            _phase = Phase.Choose;
            return ScenarioStatus.Running;
        }

        if (_fieldMagic is { Outcome: null } && clock - _fieldMagicAt < StanceAskSeconds)
        {
            return ScenarioStatus.Running;
        }

        if (_fieldMagic is not { Outcome.Succeeded: true })
        {
            _log.Warn(OutfitField.LogCategory, string.Create(CultureInfo.InvariantCulture, $"outfit field: the magic mode was not entered again after the wear pick ({(_fieldMagic?.Outcome is { } o ? Describe(o) : $"no answer in {StanceAskSeconds:0} s")}); the fight's own stance ask takes over"));
        }

        _fieldMagic = null;
        _phase = Phase.Choose;
        return ScenarioStatus.Running;
    }
}
