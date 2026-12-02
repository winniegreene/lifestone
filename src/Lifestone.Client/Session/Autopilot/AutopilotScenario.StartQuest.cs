using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// M6 14 the start quest (the owner's ruling, 2026-11-16: start the quest on request (a way to trigger the autopilot to start the quest at once); a forced trip after one kill was refused as a fake step): the level up job runs one quest's errand from home at the run's
/// start (<see cref="AutopilotOptions.StartQuest"/>, <c>--autopilot-start-quest</c>; the chat's <c>/auto level-up quest &lt;key&gt;</c> sets it through the task), with no trip from kills. Where: the first time she leaves home for the ground
/// after the run's start (its first audit, trip and buff pass have run: <see cref="BeginTravelOut"/>), or before her first fight when the run starts on the ground. Check before, each a refusal by name (<c>autopilot quest: start-quest:
/// refused: ...</c>): the key in the catalog, the level gate (a ladder band, a level range), a once-quest recorded done, its timer, the run's quest selection. Act: the errand's own start (<see cref="StartErrand"/>, from home, a ladder errand
/// when the file has a band, with its own checks: a stop due, the buffs, the job's bolt line); a wait there is named and the ordinary ways home ask the errand again. After: the errand's end goes back to the known state, so the ladder
/// resumes, and the errand's retry rules stand (a lost roll, a hunt that gained, a walk within its tries). Asked once a run.
/// </summary>
public sealed partial class AutopilotScenario
{
    private bool _startQuestAsked;

    /// <summary>The quest the run starts with: <see cref="AutopilotOptions.StartQuest"/>, else the level up task's quest (the chat's <c>/auto level-up quest &lt;key&gt;</c>), else null.</summary>
    internal string? StartQuestKey => _options.StartQuest ?? (_options.Task is { Kind: AutopilotTaskKind.Job, QuestKey: { } key } ? key : null);

    /// <summary>
    /// The start quest's errand now, or null (none named, asked already, refused by name, or the errand's own check holds it: the caller's way goes on). <paramref name="why"/> is the caller's moment.
    /// </summary>
    private ScenarioStatus? StartQuestNow(string why)
    {
        if (SubFightQuestAgain(why) is { } again)
        {
            return again; // M6 16 E3.1: a quest whose fight was left by a staying-alive ask is called again here, from home (AutopilotScenario.SubFightWatch.cs)
        }

        if (_startQuestAsked || _options.Job != AutopilotJob.LevelUp || StartQuestKey is not { } key || _session is not { } session || _questTripActive)
        {
            return null;
        }

        _startQuestAsked = true;
        var level = session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var read) ? read : 0;
        if (StartQuestRefusal(key, level, session.Clock.Time.GetUtcNow()) is { } refused)
        {
            _log.Warn(LogCategory, $"autopilot quest: start-quest: refused: key={key} level={level}: {refused}; the ladder goes on");
            return null;
        }

        if (QuestOf(key) is not { } quest)
        {
            _log.Warn(LogCategory, $"autopilot quest: start-quest: key={key}: the refusal passed but no quest of the book or the catalog has the key now; the ladder goes on");
            return null; // M7 S5 (B16): the one key-to-quest read; never a throw
        }

        var reason =string.Create(CultureInfo.InvariantCulture, $"{why}: the start quest {key} (--autopilot-start-quest, the owner 2026-11-16): its errand from home now, at level {level}, no trip from kills; the ladder after it");
        _log.Info(LogCategory, $"autopilot quest: start-quest: key={key} level={level}: {reason}");
        var started = StartErrand(QuestThen.Home, forced: false, key, JourneyPlans.FromHome, ladder: quest.Ladder is not null, QuestPurpose.StartQuest, reason);
        if (started is null)
        {
            _log.Info(LogCategory, $"autopilot quest: start-quest: key={key}: the errand's own check holds it (the line above names it); the ordinary ways home ask it again");
        }

        return started;
    }

    /// <summary>
    /// Why the start quest <paramref name="key"/> is refused at <paramref name="level"/>, or null, read in order: the key (the order quest book, then the run's quests: <see cref="QuestOf"/>), the ladder band, the quest's own level range,
    /// a once-quest recorded done, its timer, the run's quest selection, a failure this run; and for an order, a step ground with no profile.
    /// </summary>
    /// <param name="key">The quest's key.</param>
    /// <param name="level">Her level (0 unread).</param>
    /// <param name="now">Now (UTC), for the timer.</param>
    /// <param name="order">
    /// M7 S5 (S3 amendment 12, docs/instructions.md section 3's quest row): true for a quest order's own refusal rules, the same check with a flag, never a copy: the ladder band is lifted (owner ruling 2; the quest's own level range
    /// stays: every quest file's range is its entry portals' MinLevel and MaxLevel, which ACE refuses a portal by, <c>Portal.CheckUseRequirements</c>, ACE.Server/WorldObjects/Portal.cs:166-176), the run's quest selection is ignored
    /// (owner decision 4: the selection governs what she does unprompted, an instruction is an explicit override), and, after every other rule, a step ground in range with no ground profile refuses
    /// <c>no-profile</c> (<see cref="QuestOrderGroundFact"/>: the quest station cannot hunt it). A step ground's gate is never a refusal of an order: the owner's ruling 5 (2026-11-22) makes it the order's warning at its take
    /// (<see cref="QuestOrderWarning"/>). False (the start-quest path, <see cref="StartQuestNow"/>): today's rules and text.
    /// </param>
    /// <param name="steps">An order's step range (<c>&lt;from&gt;-&lt;to&gt;</c>, 0-based, inclusive; null or malformed: every step), read only for the step grounds.</param>
    internal string? StartQuestRefusal(string key, int level, DateTimeOffset now, bool order = false, string? steps = null)
    {
        if (QuestOf(key) is not { } quest)
        {
            return "no quest of the catalog has the key";
        }

        if (!order && quest.Ladder is { } band && (level < band.FromLevel || level >= band.BeforeLevel))
        {
            return string.Create(CultureInfo.InvariantCulture, $"level-out-of-band: its ladder band is {band.FromLevel} to before {band.BeforeLevel}");
        }

        if (quest.Level is { } range && !range.Fits(level))
        {
            return $"level-out-of-range: its level gate is {range}";
        }

        if (quest.Ladder is { Once: true } && LadderQuestDone(key))
        {
            return "done-once: it is recorded done and the file runs it once";
        }

        if (!_context.QuestTimersInUse.IsDue(quest, now))
        {
            return "not-due: " + _context.QuestTimersInUse.Line(quest, now);
        }

        if (_options.GroundRules?.QuestRefusal(key, QuestTaker.Order, level) is { } off)
        {
            return off; // the settings file's off refuses an order and the start quest too: nothing runs it
        }

        if (!order && Picks(level).Refusal(key) is { } notPicked && !string.Equals(key, StartQuestKey, StringComparison.Ordinal))
        {
            // the run's own start quest is asked by name, as an order is: the selection governs what she does unprompted (docs/instructions.md decision 4), so a sprint can start an on-demand quest
            return "not-selected: " + (Picks(level).ByFile ? notPicked : $"{AutopilotOptions.LadderQuestsOption}={_options.Quests.Text} leaves it out");
        }

        if (AsideNow(key))
        {
            return AutopilotQuestRule.SetAsideRefusal + ": " + AsideText(key); // an order asked again after its cut skips this once and reads the step grounds' fact alone (QuestOrderGroundFact)
        }

        if (!order && _questHeldCycle.TryGetValue(key, out var held))
        {
            return AutopilotQuestRule.HeldThisCycle + ": " + held; // the cycle's pacing of her own quest calls; an order is an explicit override, as with the selection (owner decision 4)
        }

        return order ? QuestOrderGroundFact(quest, steps) : null;
    }

    /// <summary>The order refusal's token for a step ground with no ground profile: <c>no-profile</c>.</summary>
    internal const string NoProfileToken = "no-profile";

    /// <summary>
    /// The owner's ruling 5 (2026-11-22): a fact a quest order cannot run against, a step in <paramref name="steps"/> whose ground has no ground profile (<see cref="GroundCatalog.TryGet"/>: the quest station reads the profile to hunt
    /// it, so it cannot run), as <c>no-profile: ...</c>; else null. The quest loader refuses such a ground in a file (<see cref="QuestCatalog"/>), so only a quest built in memory reaches it.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="steps">The order's step range, or null for every step.</param>
    internal static string? QuestOrderGroundFact(Quest quest, string? steps)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (quest.Steps.Count == 0)
        {
            return null;
        }

        var (first, last) = StepRange(steps, quest.Steps.Count);
        for (var i = first; i <= last; i++)
        {
            if (quest.Steps[i].Ground is { } ground && GroundCatalog.TryGet(ground) is null)
            {
                return string.Create(CultureInfo.InvariantCulture, $"{NoProfileToken}: step {i} ({QuestStepKinds.Word(quest.Steps[i].Kind)}) on {ground}: {ground} has no ground profile, so the quest station cannot hunt it");
            }
        }

        return null;
    }

    /// <summary>
    /// The owner's ruling 5 (2026-11-22): the warning a quest order runs past, <c>&lt;token&gt;: &lt;detail&gt;</c> (<c>gate-shut:&lt;rung&gt;: ...</c> naming the step, its ground and each line read shut, or <c>gate:none: ...</c> with the
    /// reason no gate holds the ground), from <see cref="QuestOrderGate"/>; null when every gate stands. Read at the order's take, never a refusal.
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="steps">The order's step range, or null for every step.</param>
    internal string? QuestOrderWarning(Quest quest, string? steps)
    {
        if (QuestOrderGate(quest, steps) is not { } gate)
        {
            return null;
        }

        var token = QuestOrderToken(gate, _context.QuestTimersInUse, quest);
        var rest = gate.StartsWith(token + ": ", StringComparison.Ordinal) ? gate[(token.Length + 2)..] : gate;
        return token + ": " + rest;
    }

    /// <summary>The order warning's token for a gate that reads shut: <c>gate-shut:&lt;rung&gt;</c>.</summary>
    internal const string GateShutToken = "gate-shut:";

    /// <summary>The order warning's token for a step ground no gate holds (owner decision 2): <c>gate:none</c>.</summary>
    internal const string GateNoneToken = "gate:none";

    /// <summary>
    /// M7 S5 (S3 amendment 12): the token of a quest order's refusal <paramref name="why"/> (<see cref="StartQuestRefusal"/>'s text): <c>not-due:&lt;next due UTC&gt;</c> (the timers' own next due time, <c>never</c> for a quest recorded
    /// done once), <c>gate-shut:&lt;rung&gt;</c>, <c>gate:none</c>, else the first word (as the order's token was before: <c>set-aside</c>, <c>level-out-of-range</c>, <c>done-once</c>).
    /// </summary>
    /// <param name="why">The refusal's text.</param>
    /// <param name="timers">The quest timers the refusal read.</param>
    /// <param name="quest">The quest.</param>
    internal static string QuestOrderToken(string why, QuestTimers timers, Quest quest)
    {
        ArgumentNullException.ThrowIfNull(why);
        ArgumentNullException.ThrowIfNull(timers);
        ArgumentNullException.ThrowIfNull(quest);
        if (why.StartsWith("not-due", StringComparison.Ordinal))
        {
            return "not-due:" + (timers.NextDue(quest) is { } due ? due.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) : "never");
        }

        if (why.StartsWith(GateShutToken, StringComparison.Ordinal))
        {
            return GateShutToken + JourneyVerdict.Token(why[GateShutToken.Length..].Split(':')[0]);
        }

        return why.StartsWith(GateNoneToken, StringComparison.Ordinal) ? GateNoneToken : JourneyVerdict.Token(why.Split(':')[0]);
    }

    /// <summary>
    /// M7 S5 (owner decision 2, decision E13): the gate of every step of <paramref name="quest"/> in <paramref name="steps"/> that names a ground (<see cref="QuestStep.Ground"/>: a kill or a hunt-until), read live as a way out reads
    /// one (<see cref="RungGateRule.Check"/> over her qualities, her book, the buffs standing and in reach, and what stands in a learned line's place): the first gate whose lines read shut answers <c>gate-shut:&lt;rung&gt;: ...</c>, naming
    /// the step, the ground and each line with what was read; a ground no gate holds (<see cref="OrderGate.Of"/>) answers <c>gate:none: ...</c> with the reason. Null when every gate stands, when no step names a ground, or before the
    /// first session (nothing is read yet). The order's take names the answer a warning (<see cref="QuestOrderWarning"/>, owner ruling 5).
    /// </summary>
    /// <param name="quest">The quest.</param>
    /// <param name="steps">The order's step range, or null for every step.</param>
    internal string? QuestOrderGate(Quest quest, string? steps)
    {
        ArgumentNullException.ThrowIfNull(quest);
        if (_session is not { } session || quest.Steps.Count == 0)
        {
            return null;
        }

        var (first, last) = StepRange(steps, quest.Steps.Count);
        var ladder = _ladder ??= LadderLoader.WarMage;
        RungBuffRead? buffs = null;
        for (var i = first; i <= last; i++)
        {
            var step = quest.Steps[i];
            if (step.Ground is not { } ground)
            {
                continue;
            }

            var at = string.Create(CultureInfo.InvariantCulture, $"step {i} ({QuestStepKinds.Word(step.Kind)}) on {ground}");
            if (OrderGate.Of(ladder, ground, out var none) is not { } gate)
            {
                return $"{GateNoneToken}: {at}: {none}";
            }

            buffs ??= GateBuffs(session);
            var read = RungGateRule.Check(gate, session.State.Self.Qualities, GateKnows(session), buffs.Active, buffs.Reach, GateStandsNow());
            var shut = read.Where(c => !c.Met).ToList();
            if (shut.Count > 0)
            {
                return $"{GateShutToken}{gate.Rung}: {at}: the {gate.Rung} gate reads shut live: {string.Join(", ", shut.Select(c => $"{c.Name} ({c.Read})"))}";
            }
        }

        return null;
    }

    /// <summary>A step range's first and last index (<c>&lt;from&gt;-&lt;to&gt;</c>, 0-based, inclusive): the same reading as the errand room's (<see cref="ErrandRoomRule.GainOf"/>): null or malformed is every step.</summary>
    private static (int First, int Last) StepRange(string? steps, int count)
    {
        var parts = steps?.Split('-');
        return parts is { Length: 2 }
               && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var from)
               && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var to)
               && from <= to && to < count
            ? (from, to)
            : (0, count - 1);
    }
}
