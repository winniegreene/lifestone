using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The quest's skill need, its locks, its levers and its deadlines (docs/session.md section 80, "A skill, a lock, a lever and a deadline"). Each act is check, act, check with one named recovery, then a stop by name.
/// </summary>
public sealed partial class QuestRun
{
    /// <summary>ACE's PropertyInt 38 ResistLockpick: a locked object's appraisal carries it (<c>AppraiseInfo</c>, <c>Network/Structure/AppraiseInfo.cs</c>).</summary>
    public const uint ResistLockpick = 38;

    private readonly QuestDeadlines _deadlines = new();

    /// <summary>
    /// The skill the quest needs (<see cref="Quest.NeedsSkill"/>), at the run's start before any walk: judged whole first (<see cref="QuestSkillPlan.Judge"/>), so a refusal changes nothing; then trained from her credits
    /// (<see cref="SkillTrainStep"/>) and raised with her unassigned experience. Check the same skill basis after spending.
    /// </summary>
    private IEnumerable<ActionHandle?> SkillNeedReady()
    {
        if (_quest.NeedsSkill is not { } need || Failure is not null)
        {
            yield break;
        }

        Stage = "start:skill";
        var name = need.Name;
        if (S.SkillTable is not { } skills || !skills.TryGetSkill(need.Skill, out var entry) || S.XpTable is not { } table)
        {
            Stop("skill:no-tables", $"TODO(quest-skill-tables): the session has no SkillTable or XpTable to price {name}: the order is refused, nothing changed");
            yield break;
        }

        var q = S.State.Self.Qualities;
        Require(Verify(q.IsKnown, "skill: the character's description has not arrived: her skills and credits are unknown"), "skill: unread");
        var trained = Trained(need.Skill);
        q.TryGetSkill(need.Skill, out var held);
        var list = held.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
        var verdict = QuestSkillPlan.ForCharacter(need, q, entry, list, _quest.Name);
        if (verdict is null)
        {
            Stop("skill:unread", $"An attribute of {name}'s formula is missing. Nothing spent.");
            yield break;
        }
        Log($"skill: check before: {verdict.Why} ({need.Source})");
        if (verdict.Refusal is { } refusal)
        {
            Say(verdict.Sentence);
            Stop(refusal, $"{verdict.Sentence} {verdict.Why}; nothing changed");
            yield break;
        }

        if (!trained)
        {
            Say(verdict.Sentence);
            var train = new SkillTrainStep(Context.Log);
            train.Begin(S, need.Skill, verdict.TrainCredits);
            while (!train.Tick())
            {
                yield return null; // SkillTrainStep bounds itself: the action's timeout, then ConfirmSeconds
            }

            Log($"skill: act: train {name}: ended {train.End}; credits {S.State.Self.Qualities.AvailableSkillCredits}");
            if (train.End != SkillTrainEnd.Trained)
            {
                Stop("skill:train-" + KebabCase(train.End.ToString()), $"{name}: {train.Failure ?? train.End.ToString()}");
                yield break;
            }

            // Training crossed a server round trip. Never buy extra ranks to replace a buff that just expired.
            var confirmed = QuestSkillPlan.ForCharacter(need, S.State.Self.Qualities, entry, list, _quest.Name);
            if (confirmed is not { Refusal: null, TrainCredits: 0 } || confirmed.XpCost > verdict.XpCost)
            {
                Stop("skill:changed", $"{name} changed during training. No XP spent. {confirmed?.Why}");
                yield break;
            }

            verdict = confirmed;
        }

        if (verdict.XpCost > 0)
        {
            Say(AutopilotPlain.RaisesSkillFor(name, need.AtLeast, _quest.Name));
            var left = verdict.XpCost;
            while (left > 0)
            {
                var chunk = (uint)Math.Min(left, uint.MaxValue);
                q = S.State.Self.Qualities;
                q.TryGetSkill(need.Skill, out var before);
                var raise = S.Actions.RaiseSkill(need.Skill, chunk, ActionSource.Host);
                yield return raise;
                foreach (var h in Until(() => S.State.Self.Qualities.TryGetSkill(need.Skill, out var now) && now.Experience > before.Experience, AfterSeconds)) { yield return h; }

                var risen = S.State.Self.Qualities.TryGetSkill(need.Skill, out var after) && after.Experience > before.Experience;
                Log(string.Create(CultureInfo.InvariantCulture, $"skill: act: raise {name} with {chunk:N0} experience: {Describe(raise)}; ranks {before.Ranks} -> {after.Ranks}"));
                if (!risen)
                {
                    Stop("skill:raise-unconfirmed", string.Create(CultureInfo.InvariantCulture, $"{name}: {chunk:N0} experience sent and the skill's experience did not rise in {AfterSeconds:0} s ({Describe(raise)})"));
                    yield break;
                }

                left -= chunk;
            }
        }

        q = S.State.Self.Qualities;
        var read = need.Skill == MageTemplate.Lockpick
            ? SkillRules.TryCurrent(q, need.Skill, entry.Formula, entry.MinLevel, out var afterSkill)
            : SkillRules.TryBase(q, need.Skill, entry.Formula, entry.MinLevel, out afterSkill);
        Log(string.Create(CultureInfo.InvariantCulture, $"skill: check after: {name} trained={Yes(Trained(need.Skill))} {afterSkill} of {need.AtLeast}; credits {q.AvailableSkillCredits}, unassigned {q.AvailableExperience:N0}"));
        if (!read || afterSkill < need.AtLeast || !Trained(need.Skill))
        {
            Stop("skill:short-after", string.Create(CultureInfo.InvariantCulture, $"{name} reads {afterSkill} after training and raising. The quest requires {need.AtLeast}."));
        }
    }

    /// <summary>
    /// An unlock: check (the door or chest in reach; open or unlocked already is done; Lockpick trained; its ResistLockpick appraised; a pick held), act (the pick on it, <see cref="IActionApi.UseOnTarget"/>), check (the server's
    /// line or error, <see cref="UnlockRead"/>). A lost pick is the one named recovery, <c>recovery=pick-again</c>: tries follow while picks remain, up to <see cref="Lockpicks.Tries"/>; then the stop by name.
    /// </summary>
    private IEnumerable<ActionHandle?> UnlockStep(QuestStep step)
    {
        var what = step.Target!.Name;
        if (step.Place is not null)
        {
            foreach (var h in Go(step)) { yield return h; }
        }

        uint door = 0;
        foreach (var h in Approach(step.Target, g => door = g)) { yield return h; }

        if (Unlocked(door))
        {
            Log($"unlock: check before: {what} (0x{door:X8}) is unlocked or open already (locked {LockedText(door)}): no pick used");
            _read = "opened=already picks_used=0";
            yield break;
        }

        var appraise = S.Actions.Identify(door, ActionSource.Host);
        yield return appraise;
        if (Unlocked(door))
        {
            Log($"unlock: check before: {what} (0x{door:X8}) reads unlocked on its appraisal (locked {LockedText(door)}): no pick used");
            _read = "opened=already picks_used=0";
            yield break;
        }

        if (!Trained(MageTemplate.Lockpick))
        {
            Stop("unlock:untrained", $"Lockpick is untrained: no pick is used on {what} (the quest's needs_skill trains it at the order's start)");
            yield break;
        }

        if (!(S.State.Appraisals.TryGet(door, out var appraisal) && appraisal.Int(ResistLockpick) is { } resist && resist > 0))
        {
            Stop("unlock:no-difficulty", $"{what} (0x{door:X8})'s appraisal carries no ResistLockpick ({Describe(appraise)}; locked {LockedText(door)}): its chance cannot be read");
            yield break;
        }

        var difficulty = (uint)resist;
        var used = 0;
        var tries = -1;
        for (var attempt = 0; tries < 0 || attempt < tries; attempt++)
        {
            var current = LockpickCurrent();
            if (_quest.NeedsSkill is { Skill: MageTemplate.Lockpick } need && current < need.AtLeast)
            {
                Stop("unlock:skill-short", $"Current Lockpick fell to {current} of {need.AtLeast} at {what}. Refresh buffs before trying again.");
                yield break;
            }

            var held = HeldPicks();
            if (Lockpicks.Choose(held) is not { } pick)
            {
                Stop(attempt == 0 ? "unlock:no-picks" : "unlock:out-of-picks", string.Create(CultureInfo.InvariantCulture, $"she holds no lockpick with a use left for {what}{(attempt == 0 ? string.Empty : $" after {used} tries")}"));
                yield break;
            }

            var kind = Lockpicks.Of(pick.Wcid)!;
            var chance = Lockpicks.Chance(current, kind.Bonus, difficulty);
            var usesHeld = held.Sum(p => Math.Max(0, p.UsesLeft));
            if (tries < 0)
            {
                tries = Lockpicks.Tries(chance, usesHeld);
                Log(string.Create(CultureInfo.InvariantCulture, $"unlock: check before: {what} (0x{door:X8}) ResistLockpick {difficulty}; Lockpick {current} + {kind.Name} {kind.Bonus:+0;-0;0} = {Lockpicks.Effective(current, kind.Bonus)}: chance {chance:0.000} a try (ACE SkillCheck.GetSkillChance); {usesHeld} uses held; at most {tries} tries (to {Lockpicks.Sure:0.00} that one opens it)"));
                if (tries == 0)
                {
                    Stop("unlock:no-chance", string.Create(CultureInfo.InvariantCulture, $"the chance on {what} is {chance:0.000}: no pick is used"));
                    yield break;
                }
            }
            else
            {
                Recoveries++;
                Log(string.Create(CultureInfo.InvariantCulture, $"recovery=pick-again: try {attempt + 1} of {tries} on {what} with {kind.Name} (0x{pick.Guid:X8}, {pick.UsesLeft} uses), chance {chance:0.000}"));
            }

            Say(AutopilotPlain.PicksLock(what, usesHeld));
            var mark = S.State.Chat.Total;
            var use = S.Actions.UseOnTarget(pick.Guid, door, ActSource);
            yield return use;
            var code = use.Outcome is { Kind: ActionOutcomeKind.ServerError } refused ? refused.Code : 0;
            foreach (var h in Until(() => UnlockRead.Of(code, LinesSince(mark).Select(l => l.Text)) != UnlockOutcome.None, AfterSeconds)) { yield return h; }

            var outcome = UnlockRead.Of(code, LinesSince(mark).Select(l => l.Text));
            used += outcome is UnlockOutcome.Opened or UnlockOutcome.Failed ? 1 : 0;
            Log(string.Create(CultureInfo.InvariantCulture, $"unlock: act: {kind.Name} (0x{pick.Guid:X8}) on {what} (0x{door:X8}): {Describe(use)}; check after: {outcome}, locked {LockedText(door)}{Said(mark)}"));
            switch (outcome)
            {
                case UnlockOutcome.Opened or UnlockOutcome.AlreadyUnlocked or UnlockOutcome.Open:
                    _read = string.Create(CultureInfo.InvariantCulture, $"opened={(outcome == UnlockOutcome.Opened ? "picked" : "already")} picks_used={used} tries={attempt + 1}");
                    yield break;
                case UnlockOutcome.Untrained:
                    Stop("unlock:untrained", $"the server says Lockpick is untrained ({Describe(use)}): nothing was used");
                    yield break;
                case UnlockOutcome.CannotPick:
                    Stop("unlock:cannot-pick", $"the server says {what} cannot be picked ({Describe(use)})");
                    yield break;
                case UnlockOutcome.None:
                    Stop("unlock:nothing-heard", $"no line and no error came {AfterSeconds:0} s after the pick on {what} ({Describe(use)})");
                    yield break;
            }
        }

        var left = Lockpicks.Choose(HeldPicks()) is null;
        Stop(left ? "unlock:out-of-picks" : "unlock:still-locked", string.Create(CultureInfo.InvariantCulture, $"{what} stayed locked after {used} tries{(left ? ", and she holds no lockpick with a use left" : $", the most the chance asks ({Lockpicks.Sure:0.00} that one opens it)")}"));
    }

    /// <summary>
    /// A lever's use (<see cref="QuestStep.Opens"/>): the use as any use step (<see cref="UseStep"/>), then check: the door reads open (Ethereal) within <see cref="QuestStepLeg.AfterSeconds"/>, else the stop <c>lever:door-not-open</c>.
    /// The window opens at the pull (ACE's door starts its close timer there, <c>Door.ActOnUse</c>), and the next step must end inside it (<see cref="QuestDeadlines"/>, <c>lever:window-passed</c>).
    /// </summary>
    private IEnumerable<ActionHandle?> LeverStep(QuestStep step, long stepMark)
    {
        var opens = step.Opens!;
        var pulled = S.Clock.Now;
        foreach (var h in UseStep(step, stepMark)) { yield return h; }

        var doorWcid = opens.Door.Wcid!.Value;
        uint DoorNow() => opens.Door.Guid ?? NearestOfWcid(doorWcid); // the file's placed door, else the nearest of its class
        foreach (var h in Until(() => DoorOpen(DoorNow()), AfterSeconds)) { yield return h; }

        var door = DoorNow();
        if (!DoorOpen(door))
        {
            Stop("lever:door-not-open", $"{opens.Door} is not open {AfterSeconds:0} s after the use of {step.Target!.Name} (0x{door:X8})");
            yield break;
        }

        var until = pulled + opens.Seconds;
        _deadlines.Add(new QuestDeadline("lever:window-passed", $"{opens.Door.Name} stays open {opens.Seconds:0} s ({opens.Source})", until, step.Index + 1));
        Say(AutopilotPlain.LeverOpensDoor(opens.Door.Name, (int)opens.Seconds));
        Log(string.Create(CultureInfo.InvariantCulture, $"lever: check after: {opens.Door.Name} (0x{door:X8}) open; step {step.Index + 1} must end by t={until:0.0} ({opens.Seconds:0} s from the pull)"));
        _read = string.Create(CultureInfo.InvariantCulture, $"door=open window_s={opens.Seconds:0}");
    }

    /// <summary>The file's timed part opens when its first step starts.</summary>
    private void OpenTimedPart(int step)
    {
        if (_quest.TimedPart is { } part && part.FromStep == step)
        {
            var until = S.Clock.Now + part.Seconds;
            _deadlines.Add(new QuestDeadline("deadline:passed", $"steps {part.FromStep}-{part.ToStep} within {part.Seconds:0} s ({part.Source})", until, part.ToStep));
            Log(string.Create(CultureInfo.InvariantCulture, $"deadline: steps {part.FromStep}-{part.ToStep} must end by t={until:0.0} ({part.Seconds:0} s; {part.Source})"));
        }
    }

    /// <summary>A step ended: a deadline it closes late stops the run by name.</summary>
    private void EndDeadlines(int step)
    {
        if (_deadlines.End(step, S.Clock.Now) is { } late)
        {
            DeadlinePassed(late);
        }
    }

    /// <summary>A deadline passed: the run's failure by name, with the HUD's sentence.</summary>
    private void DeadlinePassed(QuestDeadline late)
    {
        _failName ??= late.Name;
        Failure ??= string.Create(CultureInfo.InvariantCulture, $"{Stage}: {late.Name}: {late.What}: passed at t={S.Clock.Now:0.0} (due t={late.Until:0.0})");
        Check(false, "the step failed: " + Failure);
        Warn(Stage, Failure);
        Say(AutopilotPlain.OutOfTime(_quest.Name));
    }

    private bool DoorOpen(uint door) => door != 0 && S.State.Objects.TryGet(door, out var d) && (d.State & PhysicsState.Ethereal) != 0;

    // Use the same full-pick count for resuming the quest and for topping up at the shop.
    private int ReadyCount(uint wcid) => Lockpicks.Of(wcid) is { } pick
        ? Lockpicks.FullCount(pick, HeldPicks(assumeFull: false)) : CountHeld(wcid);

    private List<HeldPick> HeldPicks(bool assumeFull = true)
    {
        var held = new List<HeldPick>();
        foreach (var pick in Lockpicks.All)
        {
            foreach (var guid in InPack(pick.Wcid))
            {
                var uses = S.State.Self.Inventory.TryGetInt(guid, AppraisalIds.Structure, out var u) ? u
                    : S.State.Objects.TryGet(guid, out var o) && o.Weenie.Structure is { } s ? s
                    : assumeFull ? pick.Uses : 0;
                held.Add(new HeldPick(guid, pick.Wcid, uses));
            }
        }

        return held;
    }

    /// <summary>Her current Lockpick (the SkillTable's formula over her live qualities), or 0 when the table is not in the session.</summary>
    private uint LockpickCurrent()
    {
        if (S.SkillTable is { } skills && skills.TryGetSkill(MageTemplate.Lockpick, out var entry) && SkillRules.TryCurrent(S.State.Self.Qualities, MageTemplate.Lockpick, entry.Formula, entry.MinLevel, out var value))
        {
            return value;
        }

        Warn(Stage, "unlock: TODO(quest-skill-tables): no SkillTable in the session: her Lockpick is read as 0 for the chance (the server's roll decides)");
        return 0;
    }
}
