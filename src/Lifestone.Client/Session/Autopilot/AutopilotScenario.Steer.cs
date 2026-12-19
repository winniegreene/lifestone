using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What a re-seat carries that a hand-back does not, so a seat never looks like a new run (the steer contract, section 5).</summary>
/// <param name="LadderChecked">The rung was already checked: a fresh scenario's first check treats a due move-on as <c>failed:rung-ground-mismatch</c>.</param>
/// <param name="LadderSpentLevel">The level the experience was last spent for: each seat would spend again.</param>
/// <param name="LadderSpendOwed">A spend that failed or was cut is owed to the next cycle's start.</param>
/// <param name="PassBook">The spellbook's size when the last whole pass ended: without it the known state runs a whole start pass again.</param>
/// <param name="PassHomeWalked">She walked home for a pass that has not run yet.</param>
/// <param name="WatchdogRecoveries">The watchdog recoveries this cycle.</param>
/// <param name="TripLoop">The trip loop guard's state.</param>
/// <param name="SetAside">The quests and villa steps set aside after a failure, each with its time left and its count; null: none.</param>
/// <param name="BuyTripTried">The buy-trip was queued once this run.</param>
/// <param name="ErrandWalks">Each errand's failed walks; null: none.</param>
public sealed record AutopilotSeatCarry(
    bool LadderChecked,
    int LadderSpentLevel,
    bool LadderSpendOwed,
    int? PassBook,
    bool PassHomeWalked,
    int WatchdogRecoveries,
    (int Idle, long HoldUntilKills, int Holds) TripLoop,
    IReadOnlyList<SetAsideCarry>? SetAside,
    bool BuyTripTried,
    IReadOnlyList<ErrandWalkCarry>? ErrandWalks = null);

/// <summary>The scenario's side of a re-seat: the two safe points, and what the fresh scenario must carry.</summary>
public sealed partial class AutopilotScenario
{
    private bool _seatAsked;
    private double _seatPointAt = double.NaN; // the frame a safe point was reached: a later frame must reach its own

    /// <summary>Asks for a re-seat at the next safe point.</summary>
    public void AskSeat() => _seatAsked = true;

    /// <summary>True when this frame reached a safe point and nothing has since made it unsafe: the dial re-seats straight after the step.</summary>
    public bool SeatReady => _seatPointAt == _clock && _seatAsked && _end == ScenarioStatus.Running && ControlAvailable && _state is AutopilotState.KnownState or AutopilotState.Fight;

    /// <summary>True when someone asked this run to stop: a stop that was asked must not be outrun by a move-on, which would restart the run and lose it.</summary>
    private bool StopRequested => _stopAsked?.StartsWith("request:", StringComparison.Ordinal) == true;

    /// <summary>What a fresh scenario must carry.</summary>
    public AutopilotSeatCarry SeatCarry => new(
        _ladderChecked,
        _ladderSpentLevel,
        _ladderSpendOwed,
        _passBook,
        _passHomeWalked,
        _watchdogs.Recoveries,
        _tripLoop.State,
        _seatAside ?? _aside.Carry(_clock),
        _buyTripTried,
        _seatWalks ?? ErrandWalksNow);

    private void ApplySeat(AutopilotSeatCarry carry)
    {
        (_ladderChecked, _ladderSpentLevel, _ladderSpendOwed) = (carry.LadderChecked, carry.LadderSpentLevel, carry.LadderSpendOwed);
        (_passBook, _passHomeWalked) = (carry.PassBook, carry.PassHomeWalked);
        _watchdogs.RestoreRecoveries(carry.WatchdogRecoveries);
        _tripLoop.Restore(carry.TripLoop);
        _seatAside = carry.SetAside; // taken at the first tick, when the clock is read (AsideSeated)
        _seatWalks = carry.ErrandWalks; // taken with them
        _buyTripTried = carry.BuyTripTried;
    }

    // Orders and task changes share these gates. Recheck at handoff, since a spend
    // or a stop can begin between the fight's lull and the end of this frame.
    private bool ControlAvailable => _stopAsked is null && !_tripPending && !_deathPending && _ladderSpend is null;

    private bool CanSwitchAt(AutopilotPlace place) =>
        place is AutopilotPlace.Home or AutopilotPlace.Ground && _inPlaceWait.Quiet(_hostiles, _clock);

    private bool CanSwitchInFight(IStoppableFight fight) =>
        ControlAvailable && _keeperBack is null && fight is not FightScenario { PullRunning: true } && _hostiles is not null;

    private bool SeatAtKnownState(IGameSessionView session)
    {
        if (!_seatAsked || !ControlAvailable || _audit is not null || !CanSwitchAt(Classify(session.State, _ground)))
        {
            return false;
        }

        _seatPointAt = _clock;
        return true;
    }

    private void SeatAtLull(IStoppableFight fight)
    {
        if (_seatAsked && CanSwitchInFight(fight) && _inPlaceWait.Quiet(_hostiles, _clock))
        {
            _seatPointAt = _clock;
        }
    }
}
