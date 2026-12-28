using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The level stop's hold (<c>--autopilot-finish</c>, docs/session.md section 213): while an end goal the option names is open (<see cref="FinishRule"/>), the level rule of <see cref="StopDue"/> is not due. Under the
/// hold she works the goals: a step that can start now ends the fight in the next lull and starts at the cycle's check; while every goal waits, she hunts. This file reads the rule's inputs from the live state,
/// names at the run's start a goal the launch cannot reach, and writes the hold's lines.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The seconds one read of the finish rule stands for (Lifestone's own: the stop rules are read many times a frame, and no goal moves faster than an errand's end).</summary>
    public const double FinishReadSeconds = 1;

    /// <summary>The seconds an unanswered house status is waited for under the hold before the HouseQuery is sent again (Lifestone's own; the villa stays open the whole time).</summary>
    public const double FinishReadWaitSeconds = 60;

    /// <summary>The prefix of the hold's log lines.</summary>
    public const string FinishLinePrefix = "autopilot finish: ";

    private FinishVerdict? _finish;
    private FinishVerdict? _finishWatched; // the verdict FinishWatch last looked at: one read is worded once
    private double _finishAt = double.NaN;
    private double _finishStatusUnreadAt = double.NaN; // when the hold first read the house status unread; NaN while read
    private double _finishHeldAt = double.NaN;
    private string? _finishHeldFields; // the fields of the standing hold as last logged; null while no hold stands
    private string? _finishHeldTokens; // each goal's reason token under the standing hold, as last logged
    private FinishGoals _finishStayedFor; // every goal a hold of this run stood for
    private bool _levelStopDue; // the level rule was read due: it stays due for the run, so a goal that opens later holds nothing
    private string? _finishHoldPlain;
    private bool _finishStartRead; // the run's first read of the goals was made (FinishStartOnce)
    private bool _finishStartUnread; // that read left the villa unread (the pack, the house status): FinishWatch reads again until it is read
    private readonly HashSet<FinishGoals> _finishUnreachableSaid = []; // the goals named out of reach or off in a WARN, each once a run
    private int _finishRollSpendCycle = -1; // the cycle whose check last owed a spend for the wand's roll
    private readonly HashSet<string> _finishWorkHeld = new(StringComparer.Ordinal); // the work the hold asked for that started nothing, each villa step it started, an errand that was cut or ended still callable, and a turn-in the fight ended for that started nothing: not asked again in the fight until a town trip ends or a set-aside passes
    private double _finishWorkReadAt = double.NaN;
    private FinishWork? _finishWork; // the fight's last read of the work that can start now
    private string? _finishWorkWaitLogged;
    private string? _errandDueWhy; // why the fight ended for an errand: the hold's work, else null (a ladder errand due at a level-up)

    /// <summary>A step of a held goal that can start now.</summary>
    /// <param name="Goal">The goal.</param>
    /// <param name="Key">The step: a quest's key, or a villa step's set-aside key.</param>
    /// <param name="Why">Why it can start, for the log.</param>
    private sealed record FinishWork(FinishGoals Goal, string Key, string Why);

    /// <summary>
    /// The hold in a player's words while it stands (<see cref="AutopilotPlain.FinishHold"/>), else null: also null once a stop request, the minutes rule or the final way home has taken over. <see cref="FinishWatch"/>
    /// reads its counts again every <see cref="FinishReadSeconds"/>.
    /// </summary>
    public string? FinishHoldPlain => _stopAsked is null && _finalStop is null && !MinutesDue() ? _finishHoldPlain : null;

    /// <summary>True while the level stop is held for an open end goal.</summary>
    public bool FinishHolds => _finishHeldFields is not null;

    /// <summary>The level rule: her level has reached the stop level and no asked end goal is open. Once due it stays due.</summary>
    private bool LevelStopDue(IGameSessionView session, int level)
    {
        if (_levelStopDue)
        {
            return true;
        }

        if (_options.Finish != FinishGoals.None)
        {
            FinishStartOnce(session, level);
            var verdict = FinishRead(session, level, fresh: false);
            if (verdict.Holds)
            {
                FinishHeld(verdict, level);
                return false;
            }

            FinishNotHeld(verdict, level);
        }

        _levelStopDue = true;
        return true;
    }

    /// <summary>
    /// Each tick. At the run's first read of her level: a goal the launch cannot reach (out of reach at the stop level, or switched off) is named in one WARN, so a wrong launch is seen at once and not first at the stop; a
    /// goal that waits for a level inside the run is said on the HUD with that level.
    /// While the hold stands: its sentence and its change lines from a read at most <see cref="FinishReadSeconds"/> old, and an unanswered house status asked again. It releases nothing: the stop rules do.
    /// </summary>
    private void FinishWatch(IGameSessionView session)
    {
        if (_options.Finish == FinishGoals.None || !session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level))
        {
            return;
        }

        FinishStartOnce(session, level);
        if (_finishStartUnread)
        {
            var read = FinishRead(session, level, fresh: false); // a goal that reads out of reach or off now is warned by the read itself
            _finishStartUnread = FinishUnread(read);
            if (!_finishStartUnread)
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}start: the villa is read now at level {level}: {read.Fields}: {read.Clauses}"));
            }
        }

        if (_finishHeldFields is null || FinishHoldPlain is null)
        {
            return;
        }

        var verdict = FinishRead(session, level, fresh: false);
        if (!ReferenceEquals(verdict, _finishWatched) && verdict.Holds)
        {
            FinishHeld(verdict, level);
        }

        _finishWatched = verdict;
        FinishStatusAgain(session);
    }

    private void FinishStartOnce(IGameSessionView session, int level)
    {
        if (_finishStartRead)
        {
            return;
        }

        var verdict = FinishRead(session, level, fresh: true);
        _finishStartRead = true;
        _finishStartUnread = FinishUnread(verdict);
        if (verdict.Waiting.Count > 0)
        {
            _story.Add(_clock, AutopilotPlain.FinishWaits(verdict));
        }

        var stop = _options.Level > 0 ? _options.Level.ToString(CultureInfo.InvariantCulture) : "none";
        if (verdict.Unreachable.Count == 0)
        {
            var reach = _finishStartUnread ? "no asked goal reads out of reach yet, and the villa is not read yet (it is read again until it is, and warned then if this run cannot finish it)" : "every asked goal is in reach of this run";
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}start: level {level}, --autopilot-level={stop}, {AutopilotOptions.FinishOption}={FinishRule.Text(_options.Finish)}: {reach}: {verdict.Fields}: {verdict.Clauses}"));
            return;
        }

        _finishUnreachableSaid.UnionWith(verdict.Unreachable.Select(g => g.Goal));
        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}start: level {level}, --autopilot-level={stop}, {AutopilotOptions.FinishOption}={FinishRule.Text(_options.Finish)}: this run cannot finish {string.Join(", ", verdict.Unreachable.Select(g => g.Name))} as it was launched, and its level stop will not wait for them: {string.Join("; ", verdict.Unreachable.Select(g => g.Clause))}"));
        _story.Add(_clock, AutopilotPlain.FinishUnreachable(verdict));
    }

    /// <summary>True while the villa's goal cannot be decided: the pack or the house status is unread.</summary>
    private static bool FinishUnread(FinishVerdict verdict) => verdict.Goals.Any(g => g is { Goal: FinishGoals.Villa, End: FinishEnd.Open, Token: "pack-unread" or "status-unread" });

    /// <summary>A goal that first reads out of reach or off after the run's start read (the villa once its pack and status are read, the wand's band passing undone) is named in one WARN then, not first at the stop.</summary>
    private void FinishUnreachableLater(FinishVerdict verdict, int level)
    {
        if (!_finishStartRead)
        {
            return; // the start's own line names them
        }

        var late = verdict.Unreachable.Where(g => _finishUnreachableSaid.Add(g.Goal)).ToList();
        if (late.Count == 0)
        {
            return;
        }

        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}level {level}, --autopilot-level={_options.Level}, {AutopilotOptions.FinishOption}={FinishRule.Text(_options.Finish)}: this run cannot finish {string.Join(", ", late.Select(g => g.Name))}, read after its start, and its level stop will not wait for them: {string.Join("; ", late.Select(g => g.Clause))}"));
        _story.Add(_clock, AutopilotPlain.FinishUnreachable(new FinishVerdict(late)));
    }

    /// <summary>True while the last read of the rule (at most <see cref="FinishReadSeconds"/> old) has <paramref name="goal"/> open, with <paramref name="token"/> as its reason when one is given.</summary>
    private bool FinishOpen(IGameSessionView session, FinishGoals goal, string? token = null) =>
        session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level)
        && FinishRead(session, level, fresh: false).Goals.Any(g => g.Goal == goal && g.End == FinishEnd.Open && (token is null || g.Token == token));

    /// <summary>Under the hold with the house status unread past <see cref="FinishReadWaitSeconds"/>: the session's HouseQuery is sent again (<see cref="VillaWatch"/>), once a wait, so the villa never waits on a lost answer.</summary>
    private void FinishStatusAgain(IGameSessionView session)
    {
        if (!_options.Finish.HasFlag(FinishGoals.Villa) || !VillaOn || session.State.HouseStatus != HouseOwnership.Unknown)
        {
            _finishStatusUnreadAt = double.NaN;
            return;
        }

        if (double.IsNaN(_finishStatusUnreadAt))
        {
            _finishStatusUnreadAt = _clock;
            return;
        }

        if (_clock - _finishStatusUnreadAt >= FinishReadWaitSeconds && VillaMemory.For(session.State).Queried)
        {
            _finishStatusUnreadAt = _clock;
            VillaMemory.For(session.State).Queried = false;
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the house status is unanswered after {FinishReadWaitSeconds:0} s under the hold: the HouseQuery is sent again; the villa stays open"));
        }
    }

    /// <summary>The level the villa's purchase asks, for a scripted test whose climber stands under it; null reads the block's own (<see cref="VillaBlock.MinLevel"/>).</summary>
    internal int? VillaMinLevelForTest { get; set; }

    /// <summary>A rig's start level for the villa schedule (<see cref="VillaInput.FromLevel"/>), or null: the rig's low villa level, else <see cref="VillaSchedule.FromLevel"/>.</summary>
    internal int? VillaFromLevelForTest { get; set; }

    private int VillaMinLevel => VillaMinLevelForTest ?? VillaFacts.Block1401.MinLevel;

    /// <summary>The rule's verdict from the live state; one read stands for <see cref="FinishReadSeconds"/> unless <paramref name="fresh"/>.</summary>
    private FinishVerdict FinishRead(IGameSessionView session, int level, bool fresh)
    {
        if (!fresh && _finish is { } last && _clock - _finishAt < FinishReadSeconds)
        {
            return last;
        }

        var asked = FinishAsked;
        var loop = _options.Job == AutopilotJob.LevelUp && _options.Task.Kind == AutopilotTaskKind.Job;
        var packRead = session.State.Self.Inventory.IsKnown;
        var weapon = FinishErrand?.Key;
        var wand = new FinishWand(false, null, false) { Goal = FinishWeapon, Errand = weapon };
        if (loop && asked.HasFlag(FinishWeapon) && weapon is not null)
        {
            var runs = _options.LadderQuests && Picks(level).Allows(weapon);
            var waits = _options.LadderQuests ? Picks(level).WaitsForLevel(weapon) : null;
            var call = runs || waits is not null ? WeaponCall() : null;
            var due = runs && call is { Runs: true };
            wand = new(runs, call, call is not null && TownNetworkTrip.PlaceKeyOf(AutopilotQuestRule.FirstPlace(call.Quest).Cell >> 16, _context.Routes) is not null, due ? ErrandRoll(weapon)?.Wait : null, due ? AsideWaitsForVitae(session, weapon) : null, due ? ErrandWield(weapon) : null, waits) { WeaponWait = due ? WeaponWait(weapon, tell: false) : null, Goal = FinishWeapon, Errand = weapon };
        }

        var villa = new FinishVilla(false, null, VillaMinLevel, false);
        if (loop && asked.HasFlag(FinishGoals.Villa))
        {
            villa = new(VillaOn, VillaOn && packRead ? VillaRead(session) : null, VillaMinLevel, _options.LootOn, VillaMoneyPerHour(session));
        }

        var owed = new List<FinishTurnIn>();
        string? unread = null;
        if (loop && asked.HasFlag(FinishGoals.TurnIns))
        {
            if (_options.LadderQuests)
            {
                var trophies = TrophyInput();
                unread = !packRead ? "the pack is unread" : trophies is null ? "no rung with a ground is chosen yet" : null;
                if (unread is null)
                {
                    // A no-route refusal comes after the held and due checks (AutopilotQuestRule.Decide): with the turn-in place in a travel place it is only where she stands now, so the trophy is still owed.
                    foreach (var call in AutopilotQuestRule.Calls(trophies!).Where(c => Picks(level).Allows(c.Quest.Key) && (c.Runs || (c.Refusal == "no-route" && TrophyPlaceKnown(c)))))
                    {
                        owed.Add(new(call.Quest.Key, false, _aside.Standing(call.Quest.Key, _clock)?.Text(_clock), null));
                    }
                }
            }

            if (KillTasksOn)
            {
                foreach (var task in _options.KillTasks.Where(t => t.TurnInDue))
                {
                    owed.Add(new(task.Key, true, _aside.Standing(task.Key, _clock)?.Text(_clock), KillTaskErrandRefusal(task, level) is { Token: "band" } refusal ? refusal.Why : null));
                }
            }
        }

        _finishAt = _clock;
        _finish = FinishRule.Decide(new FinishInput(asked, loop, level, _options.Level, wand, villa, owed, unread));
        FinishUnreachableLater(_finish, level);
        return _finish;
    }

    /// <summary>The goals the option names, as her role has them.</summary>
    private FinishGoals FinishAsked => FinishRule.For(_options.Finish, _options.Role);

    private FinishGoals FinishWeapon => FinishRule.WeaponOf(_options.Role);

    /// <summary>The errand whose reward is the Atlan weapon of her ladder, or null when no quest of hers makes it. A scripted errand need not name its reward: then the catalog's names the key.</summary>
    private Quest? FinishErrand => FinishRule.ErrandOf(FinishWeapon, HerQuests) ?? FinishRule.ErrandOf(FinishWeapon, QuestCatalog.For(_options.Role));

    /// <summary>The weapon's errand as its own rule decides it now, or null when the quests are not read or the catalog holds no such errand.</summary>
    private LadderErrandCall? WeaponCall() =>
        FinishErrand is { Key: var key } && LadderInput() is { } input
            ? AutopilotQuestRule.LadderCalls(input with { Quests = [.. input.Quests.Where(q => q.Key == key)] }, QuestsAside).FirstOrDefault()
            : null;

    private bool TrophyPlaceKnown(TrophyQuestCall call) =>
        call.Quest.Steps.FirstOrDefault(s => s.Kind == QuestStepKind.HuntUntil && s.Item?.Wcid == call.Item) is { } hunt
        && TownNetworkTrip.PlaceKeyOf(AutopilotQuestRule.TurnInPlace(call.Quest, hunt).Cell >> 16, _context.Routes) is not null;

    // ------------------------------------------------------------------------------------------------ the hold works its goals

    /// <summary>
    /// Under the hold, at the cycle's check: while the weapon is open and its start waits for its wield rule or its roll (the rule's <see cref="FinishRule.WaitsForWield"/> and <see cref="FinishRule.WaitsForRoll"/>), a spend is owed to this check (once a cycle), so the experience
    /// earned since the last level-up buys the wield skill's or the roll skill's ranks by the spend's own rules (<see cref="Mage.WieldSpend"/>; <see cref="Mage.RecipeSpend"/>, the credit order's training). Without it the spend runs once a level, and at the stop level
    /// the next level may be far. A raise or a train the server refused in such a spend sets it aside for one buff cycle (<see cref="FinishRollSpendRefused"/>); it never stops the run.
    /// </summary>
    private void FinishRollSpend(IGameSessionView session, int level)
    {
        if (!FinishHolds || !FinishAsked.HasFlag(FinishWeapon) || _finishRollSpendCycle == _cycle || level <= 0 || _ladderSpend is not null || AsideNow(RollSpendKey)
            || FinishSpendWait(session) is not var (what, wait))
        {
            return;
        }

        _finishRollSpendCycle = _cycle;
        (_ladderSpendOwed, _ladderSpendOwedBy) = (true, ($"owed by the level stop's hold: the {FinishRule.Name(FinishWeapon)}'s start waits for its {what}", SpendCause.Finish));
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the {FinishRule.Name(FinishWeapon)}'s start waits for its {what} ({wait}): a spend is owed to this cycle's check at level {level}, so the experience earned under the hold buys toward it"));
    }

    /// <summary>What the open weapon's start waits for that a spend buys toward, the wield rule before the roll, with the wait in words; null when it waits for neither.</summary>
    private (string What, string Wait)? FinishSpendWait(IGameSessionView session) =>
        FinishErrand is not { Key: var key } ? null
        : FinishOpen(session, FinishWeapon, FinishRule.WaitsForWield) && ErrandWield(key) is { } wield ? ("wield rule", wield)
        : FinishOpen(session, FinishWeapon, FinishRule.WaitsForRoll) && ErrandRoll(key) is { } roll ? ("roll", roll.Wait)
        : null;

    /// <summary>The set-aside key of the spend the hold owes for the weapon's roll.</summary>
    private string RollSpendKey => $"spend:{FinishErrand?.Key}-roll";

    /// <summary>
    /// A spend the hold owed ended refused (a train or a raise the server did not take): under the hold that is a failure of the spend, not of the run. It is set aside for one buff cycle and owed again after it.
    /// </summary>
    private void FinishRollSpendRefused(string stop, string why)
    {
        var aside = SetAsideNow(RollSpendKey, stop);
        _log.Warn(LogCategory, $"{FinishLinePrefix}the spend the hold owed for the {FinishRule.Name(FinishWeapon)}'s roll was refused ({stop}: {why}): the run goes on; {aside.Text(_clock)}");
    }

    /// <summary>
    /// The first step of a held goal that can start now, or null while every held goal waits: a complete kill task's talk not refused, the weapon's errand due with its wield rule met and its roll at the floor, a villa step the schedule would
    /// run at a new boundary. Only an open goal's step counts. Work the hold asked for that started nothing, a villa step it started, and an errand that was cut or ended still callable with nothing set aside
    /// (<see cref="QuestCut"/>, <see cref="QuestEnded"/>) are left out until a town trip ends or a set-aside passes (<c>_finishWorkHeld</c>); a lost roll alone starts again at the next check. An objective whose last failure was her death waits while vitae is on her (<see cref="AsideWaitsForVitae"/>). It logs nothing.
    /// </summary>
    /// <param name="session">The session view.</param>
    /// <param name="atTripEnd">True for the read at a trip's end at home (<see cref="HomeJobAtTripEnd"/>): the trip that runs and the work held until a trip ends are not counted, as the trip's end clears both before the cycle's check reads this again.</param>
    private FinishWork? FinishWorkNow(IGameSessionView session, bool atTripEnd = false)
    {
        // The vitae burn's own hunt is not ended for a goal's step: the burn is bounded by the corpse's rot, and the work is read again when it is over.
        if (!FinishHolds || _questTripActive || _villaActive || (_tripPending && !atTripEnd) || _errandPending is not null || _finalStop is not null || Burn.Burning)
        {
            return null;
        }

        IReadOnlySet<string> held = atTripEnd ? new HashSet<string>() : _finishWorkHeld;

        // Each goal's work is the hold's only while that goal is open: a step of a goal that is done, out of reach or off waits for the town trip's own call, as without the hold.
        var asked = FinishAsked;
        var level = session.State.Self.Qualities.Level;
        if (asked.HasFlag(FinishGoals.TurnIns) && KillTasksOn && _options.LadderQuests && FinishOpen(session, FinishGoals.TurnIns))
        {
            foreach (var task in _options.KillTasks)
            {
                if (TurnInCanStart(session, task, held))
                {
                    return new(FinishGoals.TurnIns, task.Key, $"the kill task {task.Key} reads complete and its talk is owed");
                }
            }
        }

        if (asked.HasFlag(FinishWeapon) && FinishErrand?.Key is { } weapon && _options.LadderQuests && Picks(level).Allows(weapon) && !held.Contains(weapon) && FinishOpen(session, FinishWeapon)
            && WeaponCall() is { Runs: true } call && ErrandRoll(weapon) is null && ErrandWield(weapon) is null && WeaponWait(weapon, tell: false) is null && AsideWaitsForVitae(session, weapon) is null)
        {
            return new(FinishWeapon, weapon, $"the ladder errand {weapon} is due ({call.Quest.Ladder}) and its start waits for nothing");
        }

        if (asked.HasFlag(FinishGoals.Villa) && VillaOn && session.State.Self.Inventory.IsKnown && FinishOpen(session, FinishGoals.Villa))
        {
            var step = VillaSchedule.Decide(VillaRead(session, newBoundary: true));
            if (step.Runs && step.Token != "status-unread" && SetAsides.VillaKey(VillaSchedule.Name(step.Step)) is var key && !held.Contains(key) && AsideWaitsForVitae(session, key) is null)
            {
                return new(FinishGoals.Villa, key, $"the villa step {VillaSchedule.Name(step.Step)} ({step.Token}) would run: {step.Why}");
            }
        }

        return null;
    }

    /// <summary>
    /// In the fight, under the hold: a held goal's step that can start now ends the fight in the next lull, as a ladder errand due at a level-up does (<see cref="LadderErrandDueAtLevel"/>, <see cref="ErrandDue"/>); the
    /// cycle's check starts it (<see cref="FinishWorkAtCycle"/>). Read at most once every <see cref="FinishReadSeconds"/>.
    /// </summary>
    private bool FinishWorkDue(IGameSessionView session)
    {
        if (!FinishHolds || _rung is null)
        {
            return false;
        }

        if (double.IsNaN(_finishWorkReadAt) || _clock - _finishWorkReadAt >= FinishReadSeconds)
        {
            _finishWorkReadAt = _clock;
            _finishWork = FinishWorkNow(session);
        }

        if (_finishWork is not { } work)
        {
            _finishWorkWaitLogged = null;
            return false;
        }

        if (!_departureWait.Quiet(_hostiles, _clock))
        {
            if (_finishWorkWaitLogged != work.Key)
            {
                _finishWorkWaitLogged = work.Key;
                _log.Info(LogCategory, $"{FinishLinePrefix}work: check before: {work.Why}: the fight ends in the next lull ({_departureWait.Holding(_hostiles, _clock)}) and the cycle's check starts it");
            }

            return false;
        }

        _finishWork = null;
        _finishWorkWaitLogged = null;
        _errandDueWhy = $"the hold's goal {FinishRule.Name(work.Goal)} can go on ({work.Key})";
        _log.Info(LogCategory, $"{FinishLinePrefix}work: act: {work.Why}, and the lull came ({LastHitNow()}): the fight ends and the cycle's check starts it");
        _story.Add(_clock, AutopilotPlain.FinishWork(FinishPlain(work.Goal)));
        return true;
    }

    private static string FinishPlain(FinishGoals goal) => goal switch
    {
        FinishGoals.TurnIns => "a hand-in",
        _ => FinishRule.PlainOf(goal),
    };

    /// <summary>
    /// The cycle's check under the hold: the step <see cref="FinishWorkNow"/> names starts by its own way: the kill task's talk (<see cref="KillTaskErrand"/>), the weapon's errand (<see cref="StartErrand"/>), the villa
    /// schedule at a new boundary (<see cref="VillaErrand"/>). Null when nothing can start, or its own check before held it: then that work waits for the next town trip's own call, named once.
    /// </summary>
    private ScenarioStatus? FinishWorkAtCycle(IGameSessionView session, int level)
    {
        if (StopDue() is not null || FinishWorkNow(session) is not { } work)
        {
            return null;
        }

        var why = string.Create(CultureInfo.InvariantCulture, $"the level stop's hold at level {level}: {work.Why}");
        _log.Info(LogCategory, $"{FinishLinePrefix}work: {why}: it starts at this check, not at the next town trip");
        ScenarioStatus? started = null;
        switch (work.Goal)
        {
            case FinishGoals.TurnIns:
                started = KillTaskErrand(QuestThen.Home, why);
                break;
            case FinishGoals.Wand or FinishGoals.Sword when WeaponCall() is { Runs: true } call:
                started = StartErrand(QuestThen.Home, forced: false, call.Quest.Key, call.From!, ladder: true, ErrandReason(call.Quest), $"{why}: the quest station from={call.From} first");
                break;
            case FinishGoals.Villa:
                // One boundary a step for the hold: the schedule chains the steps that follow it (a fetch's hand-in, the lockpick's purchase), and the same step is the hold's again only after a town trip.
                _finishWorkHeld.Add(work.Key);
                started = VillaErrand(why, boundary: true);
                break;
        }

        if (started is null)
        {
            _finishWorkHeld.Add(work.Key);
            _log.Info(LogCategory, $"{FinishLinePrefix}work: {work.Key} did not start (its own check before said why): the hold asks for it again after the next town trip, whose own call asks it too");
        }

        return started;
    }

    // ------------------------------------------------------------------------------------------------ the hold's lines

    private void FinishHeld(FinishVerdict verdict, int level)
    {
        var plain = AutopilotPlain.FinishHold(level, verdict);
        var tokens = string.Join(' ', verdict.Goals.Select(g => g.Token));
        if (_finishHeldFields is null)
        {
            _finishHeldAt = _clock;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the level stop is held: level {level} has reached --autopilot-level={_options.Level}, and {AutopilotOptions.FinishOption}={FinishRule.Text(_options.Finish)} names goals still open: {verdict.Fields}: {verdict.Clauses}; a stop request and the minutes rule stop the run as always"));
            _story.Add(_clock, plain);
        }
        else if (!string.Equals(_finishHeldFields, verdict.Fields, StringComparison.Ordinal))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the open goals changed at level {level}: {_finishHeldFields} -> {verdict.Fields}: {verdict.Clauses}"));
            _story.Add(_clock, plain);
        }
        else if (!string.Equals(_finishHeldTokens, tokens, StringComparison.Ordinal))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the open goals' reasons changed at level {level}: {verdict.Fields}: {verdict.Clauses}"));
        }

        _finishHeldFields = verdict.Fields;
        _finishHeldTokens = tokens;
        _finishStayedFor |= verdict.Open.Aggregate(FinishGoals.None, (all, g) => all | g.Goal);
        _finishHoldPlain = plain;
    }

    private void FinishNotHeld(FinishVerdict verdict, int level)
    {
        if (_finishHeldFields is null)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the level stop is not held: level {level} has reached --autopilot-level={_options.Level}, and no goal {AutopilotOptions.FinishOption}={FinishRule.Text(_options.Finish)} names is open: {verdict.Fields}: {verdict.Clauses}"));
            return;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}the hold is released at level {level} after {_clock - _finishHeldAt:0} s: {verdict.Fields}: {verdict.Clauses}; the level stop goes on"));
        _story.Add(_clock, AutopilotPlain.FinishOver(verdict, _finishStayedFor));
        _finishHeldFields = null;
        _finishHoldPlain = null;
    }

    private string FinishHoldField => FinishHolds ? "yes" : _levelStopDue ? "over" : "no";

    /// <summary>The cycle's line: each asked goal's end as read now, whether the hold stands or not.</summary>
    private void FinishCycleLine()
    {
        if (_options.Finish == FinishGoals.None || _session is not { } session || !session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level))
        {
            return;
        }

        var verdict = FinishRead(session, level, fresh: true);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{FinishLinePrefix}cycle n={_cycle} hold={FinishHoldField} level={level}/{_options.Level} {verdict.Fields}: {verdict.Clauses}"));
    }

    /// <summary>
    /// The stop's line: each asked goal done or not as the run ends, so the run's verdict reads from the log. A goal still open reads <c>undone</c>: the run was stopped. A move-on's stop does not end the climb (the host
    /// starts the next rung's run, which reads the goals again), so its line keeps the goals as they stand and says so.
    /// </summary>
    private void FinishStopLine(string stop, bool ok)
    {
        if (_options.Finish == FinishGoals.None)
        {
            return;
        }

        var verdict = _session is { } session && session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level) ? FinishRead(session, level, fresh: true) : _finish;
        var held = double.IsNaN(_finishHeldAt) ? "no" : "yes";
        _finishHoldPlain = null;
        var moveOn = ok && stop.StartsWith(AutopilotHostLogic.MoveOnReason + ":", StringComparison.Ordinal);
        Emit(verdict is null
            ? $"{FinishLinePrefix}stop={stop} asked={FinishRule.Text(_options.Finish)} held={held}: the goals were never read (no session at the stop)"
            : moveOn
                ? $"{FinishLinePrefix}stop={stop} asked={FinishRule.Text(_options.Finish)} held={held} {verdict.Fields}: the climb goes on (the move-on starts the next rung's run, which reads the goals again): {verdict.Clauses}"
                : $"{FinishLinePrefix}stop={stop} asked={FinishRule.Text(_options.Finish)} held={held} {verdict.StopFields}: {verdict.StopClauses(stop)}");
    }

    // The scheduler can release an unreachable goal. Only observed possessions count as evidence.
    private string FinishEvidence()
    {
        if (!FinishAsked.HasFlag(FinishWeapon | FinishGoals.Villa) || _session is not { } session)
        {
            return string.Empty;
        }

        var state = session.State;
        var level = state.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var n) ? n.ToString(CultureInfo.InvariantCulture) : "?";
        var weapon = state.Self.Inventory.IsKnown && FinishErrand?.Done.Item?.Wcid is { } wcid && HeldCountOf(wcid) > 0;
        var villa = state.HouseStatus == HouseOwnership.Owned && state.House?.Type == Lifestone.Net.Messages.HouseType.Villa;
        var rules = session.Actions is ActionApi { PlayerRules.On: true };
        static string Flag(bool on) => on ? "yes" : "no";
        return $" proof_character={_context.Character} proof_level={level} {FinishRule.Name(FinishWeapon)}={Flag(weapon)} villa={Flag(villa)} cheat_free={Flag(state.Policy.CheatFree)} player_rules={Flag(rules)}";
    }
}
