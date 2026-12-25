using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The daily kill tasks (<c>--daily-quests</c>, <see cref="DailyQuests"/>; docs/session.md section 115, "The daily kill tasks"). At each home pass, before the kill task's errand, every daily is judged and one line says
/// so. Report does nothing more. On records the go-ahead the kill task's arm reads for a daily (<see cref="KillTaskErrand"/>), and the HUD tells each change of a daily's call. In any mode but off, a giver's wait
/// reply and his time left are read into her quest timers, so a refused daily is set aside until its time.
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly HashSet<string> _dailyGoAhead = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DailyCall> _dailyCalls = new(StringComparer.Ordinal);
    private long _dailyChatMark = -1;
    private readonly DailyCircuit _dailyCircuit = new();
    private static FightStopReason DailyDepletedStop { get; } = new("daily-depleted");

    private bool DailyDepleted(IStoppableFight fight)
    {
        if (fight is not FightScenario hunt || _ground.Outdoor is not { MaxPullSize: > 0 } outdoor ||
            SteeringKillTask() is not { Phase: KillTaskPhase.Armed, DailyOn: true } task ||
            task.Ground != _ground.Key || !DailyQuests.Is(task.Key))
        {
            return false;
        }

        return _dailyCircuit.Dry(hunt, task.Counter, hunt.OutdoorStops, outdoor.Cells.Count)
            && hunt.Target == 0 && _departureWait.Quiet(_hostiles, _clock);
    }

    private int _dailyUpgradeCycle = -1;

    // A hand-over can carry a complete pass whose last upgrade fizzled. Give a
    // required, castable protection one fresh pass before the daily decision.
    private bool DailyUpgradeDue(IGameSessionView home)
    {
        if (!DailiesOn || _options.DailyQuests != DailyQuestMode.On || _dailyUpgradeCycle == _cycles)
        {
            return false;
        }

        var level = home.State.Self.Qualities.Level;
        foreach (var task in _options.KillTasks)
        {
            if (!task.DailyOn || task.TurnInDue || task.Quest.Level?.EarlyHunt is not { } early || level >= early.BeforeLevel ||
                (!task.InRound && ((_options.QuestsByFile && !Picks(level).Allows(task.Key)) ||
                    DailyQuests.Judge(task.Quest, level, _context.QuestTimersInUse, home.Clock.Time.GetUtcNow()).Call != DailyCall.NotReady)))
            {
                continue;
            }

            if (DailyHuntReadiness.NeedsUpgrade(early, BuffReads(home), home.Clock.Now))
            {
                _dailyUpgradeCycle = _cycles;
                return true;
            }
        }

        return false;
    }

    private Quest? _dailyWaitFrom;
    private int _dailyWaitLines;

    /// <summary>
    /// The lines after a giver's wait reply in which his time left is read: Lieutenant Rothe's set 52796 says the wait reply, two more lines, then the time left (weenie_properties_emote_action of emote 52796, orders 0-3).
    /// </summary>
    private const int DailyTimeLeftWithin = 3;

    /// <summary>True when the level up job's own loop reads the dailies.</summary>
    private bool DailiesOn => _options.DailyQuests != DailyQuestMode.Off && _options.Job == AutopilotJob.LevelUp && _options.Task.Kind == AutopilotTaskKind.Job;

    /// <summary>True when the daily rule gave <paramref name="key"/>'s arm its go-ahead at the last home pass.</summary>
    private bool DailyGoAhead(string key) => _dailyGoAhead.Contains(key);

    private IReadOnlyList<DailySpell> DailyShopping() => _session is { } session
        ? DailyHuntReadiness.Shopping(_options, _context.QuestTimersInUse, session.Clock.Time.GetUtcNow(),
            session.State, _context.Spells, _ground, _ladder ??= _options.RoleLadder)
        : [];

    /// <summary>The home pass: each daily judged (<see cref="DailyQuests.Judge"/>) and logged; under on, the go-ahead set and each change of a call told on the HUD.</summary>
    /// <param name="session">The session.</param>
    /// <param name="why">Who asks, for the log.</param>
    private void DailyPass(IGameSessionView session, string why)
    {
        if (!DailiesOn)
        {
            return;
        }

        var mode = _options.DailyQuests;
        var now = session.Clock.Time.GetUtcNow();
        var level = session.State.Self.Qualities.Level;
        foreach (var key in DailyQuests.Keys)
        {
            var task = _options.KillTasks.FirstOrDefault(t => t.Key == key);
            task?.SelectHunt(_options.GroundRules);
            if ((task?.Quest ?? QuestCatalog.For(_options.Role).FirstOrDefault(q => q.Key == key)) is not { } quest)
            {
                continue; // not one of the character's quests
            }

            if (task is { InRound: true })
            {
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{DailyQuests.LinePrefix}mode={DailyQuests.Word(mode)} key={key} level={level} call=in-round: its round runs ({task.State}): {(_options.ApproachHolds.GivenUpOf(task.Ground) is null ? "the kill task's own rule hunts and turns it in" : "its ground failed her and is set aside for one buff cycle, so her rung's ground stands")} ({why})"));
                continue;
            }

            var read = _options.QuestsByFile && Picks(level).Refusal(key) is { } word
                ? new DailyRead(quest, DailyCall.Settings, word, null) // her file's word for the daily (off, command, or once and done) comes before the rule's own reads
                : DailyQuests.Judge(quest, level, _context.QuestTimersInUse, now,
                    early => DailyHuntReadiness.Refusal(early, session.State, BuffReads(session), session.Clock.Now, _context.Spells, (_ladder ??= _options.RoleLadder).RequiredCastChance(), task?.Kill.Target?.Wcid));
            _log.Info(LogCategory, $"{read.Line(mode, level)} ({why}; her ground {_ground.Key})");
            if (mode != DailyQuestMode.On)
            {
                continue;
            }

            if (read.Takes)
            {
                _dailyGoAhead.Add(quest.Key);
            }
            else
            {
                _dailyGoAhead.Remove(quest.Key);
            }

            if (!_dailyCalls.TryGetValue(quest.Key, out var last) || last != read.Call)
            {
                _dailyCalls[quest.Key] = read.Call;
                _story.Add(_clock, AutopilotPlain.Daily(read, level, now));
            }
        }
    }

    /// <summary>
    /// Each tick while the dailies are read: a daily giver's wait reply records the quest's timer as seen now when her timers did not know it (<see cref="QuestTimers.HowServerStamp"/>, an upper bound), and his time left
    /// that follows it (<see cref="DailyQuests.TimeLeft"/>) records the server's own due time (<see cref="QuestTimers.DueIn"/>).
    /// </summary>
    private void DailyWatch(IGameSessionView session)
    {
        if (!DailiesOn)
        {
            return;
        }

        var chat = session.State.Chat;
        if (_dailyChatMark < 0)
        {
            _dailyChatMark = chat.Total;
            return;
        }

        var now = session.Clock.Time.GetUtcNow();
        foreach (var line in QuestReads.Since(chat, _dailyChatMark))
        {
            if (line.Text is not { Length: > 0 } text)
            {
                continue;
            }

            if (_dailyWaitFrom is not null && _dailyWaitLines++ >= DailyTimeLeftWithin)
            {
                _dailyWaitFrom = null; // no time left followed his wait reply: Zahir's and Corporal Massein's say none
            }

            if (_dailyWaitFrom is { } quest && DailyQuests.TimeLeft(text) is { } left)
            {
                var entry = _context.QuestTimersInUse.DueIn(quest, now, left);
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{DailyQuests.LinePrefix}key={quest.Key}: the giver's time left \"{text}\": next due {entry.NextDue:yyyy-MM-ddTHH:mm:ssZ} (the server's own)"));
                _dailyWaitFrom = null;
                continue;
            }

            if (DailyQuests.All.FirstOrDefault(q => q.Steps.Any(s => s.Kind == QuestStepKind.Talk && s.WaitReply is { } w && text.Contains(w, StringComparison.Ordinal))) is not { } waited)
            {
                continue;
            }

            _dailyWaitFrom = waited;
            _dailyWaitLines = 0;
            if (_context.QuestTimersInUse.IsDue(waited, now))
            {
                var entry = _context.CompleteQuest(waited, now, QuestTimers.HowServerStamp);
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{DailyQuests.LinePrefix}key={waited.Key}: the giver's wait \"{text}\": the timer recorded as seen now ({QuestTimers.HowServerStamp}, an upper bound: never early): next due {entry.NextDue:yyyy-MM-ddTHH:mm:ssZ}"));
            }
        }

        _dailyChatMark = chat.Total;
    }
}

/// <summary>Only completed patrol legs count. A fresh fight or new server credit starts a new circuit.</summary>
internal sealed class DailyCircuit
{
    private object? _visit;
    private int? _counter;
    private int _start;

    internal bool Dry(object visit, int? counter, int stops, int length)
    {
        if (!ReferenceEquals(visit, _visit) || counter != _counter)
        {
            _visit = visit;
            _counter = counter;
            _start = stops;
        }

        return length > 0 && stops - _start >= length;
    }
}
