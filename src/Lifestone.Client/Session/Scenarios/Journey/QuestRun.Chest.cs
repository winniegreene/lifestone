using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A chest one key opens once (docs/session.md section 218, "The chest"; <see cref="QuestChestPlan"/>). Before the key is used, every pick-up from the chest is decided on her burden now and the file's burdens. The first of them opens
/// the chest once and takes the pieces in that order, the quest's own first, each checked by her pack's count rising, every wait cut to the chest's reset (its clock starts at the open's send, so it ends early, never late), then
/// closes it. The later pick-ups read what the run did. A piece the file always takes still in the chest at the end stops the run by name: the key is used up and no second one comes to her.
/// </summary>
public sealed partial class QuestRun
{
    private readonly Dictionary<int, string> _chestDone = [];
    private IReadOnlyList<QuestChestTake>? _chestTakes;
    private QuestChest? _chest;

    /// <summary>The key's use step's check before (its <see cref="QuestStep.Chest"/>): the run's takes decided and said, before the key is used.</summary>
    private void PlanChest(QuestStep use)
    {
        var run = QuestChestPlan.RunAfter(_quest, use);
        if (run.Count == 0)
        {
            Stop("use:chest-no-pick-ups", $"the key's use on {use.Target!.Name} is followed by no pick-up from it: nothing to take in its {use.Chest!.ResetSeconds:0} s");
        }

        var load = Fighter.LootContext.Of(S.State);
        _chest = use.Chest;
        _chestTakes = QuestChestPlan.Decide(run, _quest.Carry, load.Burden, load.Capacity, w => CountHeld(w) > 0 || WornWcid(w));
        _chestDone.Clear();
        foreach (var t in _chestTakes)
        {
            Log($"chest: check before the key: step {t.Step.Index} {t.Step.Item!.Name}: {(t.Take ? "take" : "leave")}: {t.Why}");
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"chest: {use.Target!.Name} resets {_chest!.ResetSeconds:0} s after it first opens ({_chest.Source}); burden {load.Burden} of {load.Capacity}"));
        Say(AutopilotPlain.ChestTakes(use.Target.Name, [.. _chestTakes.Where(t => t.Take).Select(t => t.Step.Item!.Name)], (int)_chest.ResetSeconds));
    }

    /// <summary>The chest run's pieces already in her pack: never dropped to make room for the next.</summary>
    private HashSet<uint> KeptAside() => [.. _chestTakes!.Where(t => t.Take).Select(t => t.Step.Item!.Wcid!.Value).SelectMany(InPack)];

    /// <summary>True when <paramref name="step"/> is a pick-up of the planned chest run (<see cref="PlanChest"/>).</summary>
    private bool InChestRun(QuestStep step) => _chestTakes?.Any(t => t.Step.Index == step.Index) == true;

    /// <summary>A pick-up of the chest run: the first opens the chest and takes the run; a later one reads what the run did with its piece.</summary>
    private IEnumerable<ActionHandle?> ChestPickUp(QuestStep step)
    {
        if (_chestDone.TryGetValue(step.Index, out var done))
        {
            Log($"pick-up: {step.Item!.Name}: taken in the chest's one open: {done}");
            yield break;
        }

        foreach (var h in ChestRun(step)) { yield return h; }
    }

    private IEnumerable<ActionHandle?> ChestRun(QuestStep first)
    {
        var c = CultureInfo.InvariantCulture;
        var name = first.Target!.Name;
        uint chest = 0;
        foreach (var h in Approach(first.Target, g => chest = g)) { yield return h; }

        var mark = S.State.Chat.Total;
        var deadline = S.Clock.Now + _chest!.ResetSeconds; // from the open's send: ACE's clock starts at its open, a moment later
        var open = S.Actions.OpenContainer(chest, ActionSource.Host);
        yield return open;
        Log(string.Create(c, $"chest: open {name} (0x{chest:X8}) at {Distance(chest):0.0} m: {Describe(open)}; it shuts by t={deadline:0.0}"));
        if (open.Outcome is { Reason: ActionReason.Locked })
        {
            Stop("pick-up:locked", $"{name} (0x{chest:X8}) is still locked after the key (its sound 0x94){Said(mark)}");
        }

        foreach (var h in Until(() => S.State.Containers.ViewedGuid == chest, Math.Min(AfterSeconds, Math.Max(0, deadline - S.Clock.Now)))) { yield return h; }

        if (S.State.Containers.ViewedGuid != chest && open.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
        {
            Stop("pick-up:not-opened", $"{name} (0x{chest:X8}) did not open: {Describe(open)}{Said(mark)}");
        }

        Log(S.State.Containers.ViewedGuid == chest
            ? $"chest: {name} holds {S.State.Containers.Viewed!.Entries.Count} entries ({Contents(chest)})"
            : $"chest: {name} is not open after its open was confirmed ({Describe(open)}): it shut again (ACE's Reset)");
        var missed = new List<QuestStep>();
        foreach (var take in _chestTakes!)
        {
            var step = take.Step;
            var wcid = step.Item!.Wcid!.Value;
            if (!take.Take)
            {
                _chestDone[step.Index] = "left: " + take.Why;
                if (!take.Why.EndsWith("held already", StringComparison.Ordinal))
                {
                    Say(AutopilotPlain.LeavesInChest(step.Item.Name, name));
                }

                continue;
            }

            if (S.State.Containers.ViewedGuid != chest || S.Clock.Now >= deadline)
            {
                _chestDone[step.Index] = string.Create(c, $"not taken: the chest shut first (open {Yes(S.State.Containers.ViewedGuid == chest)}, t={S.Clock.Now:0.0} of t={deadline:0.0})");
                missed.Add(step);
                continue;
            }

            var piece = InContainer(wcid, chest);
            if (piece == 0)
            {
                _chestDone[step.Index] = "not taken: the chest holds none";
                missed.Add(step);
                continue;
            }

            if (_quest.Carry is { } carry && !carry.TakesAlways(wcid) && S.State.Objects.TryGet(piece, out var o) && o.Weenie.Burden is { } own && own != step.Burden)
            {
                var load = Fighter.LootContext.Of(S.State); // check: the object's own burden against the file's
                if (!carry.Fits(load.Burden, load.Capacity, own))
                {
                    _chestDone[step.Index] = string.Create(c, $"left: its burden is {own}, not the file's {step.Burden}, and does not fit");
                    Say(AutopilotPlain.LeavesInChest(step.Item.Name, name));
                    continue;
                }
            }

            var heldBefore = CountHeld(wcid);
            var stepMark = S.State.Chat.Total;
            var sent = S.Actions.PickUp(piece, 0, 0, ActionSource.Host);
            yield return sent;
            foreach (var h in Until(() => CountHeld(wcid) > heldBefore || S.State.Containers.ViewedGuid != chest, Math.Min(AfterSeconds, Math.Max(0, deadline - S.Clock.Now)))) { yield return h; }

            if (CountHeld(wcid) <= heldBefore && S.State.Containers.ViewedGuid == chest && S.Clock.Now < deadline)
            {
                var again = false;
                foreach (var h in FreeRoomForPickUp(step.Item.Name, piece, stepMark, sent, d => again = d, KeptAside())) { yield return h; }

                if (again && S.State.Containers.ViewedGuid == chest && S.Clock.Now < deadline)
                {
                    Recoveries++;
                    Log($"recovery=pick-up-again: {step.Item.Name} is refused for room; room is made, one more PickUp from {name} (it shuts by t={deadline:0.0})");
                    sent = S.Actions.PickUp(piece, 0, 0, ActionSource.Host);
                    yield return sent;
                    foreach (var h in Until(() => CountHeld(wcid) > heldBefore || S.State.Containers.ViewedGuid != chest, Math.Min(AfterSeconds, Math.Max(0, deadline - S.Clock.Now)))) { yield return h; }
                }
            }

            var arrived = CountHeld(wcid) > heldBefore;
            _chestDone[step.Index] = string.Create(c, $"{(arrived ? "arrived" : "not taken")}: held {heldBefore} -> {CountHeld(wcid)} at t={S.Clock.Now:0.0} ({Describe(sent)})");
            Log($"chest: {step.Item.Name} (0x{piece:X8}): {_chestDone[step.Index]}");
            if (!arrived)
            {
                PickUpRefusedCheck(step, stepMark);
                missed.Add(step);
            }
        }

        if (S.State.Containers.ViewedGuid == chest)
        {
            var close = S.Actions.CloseContainer(chest, ActionSource.Host);
            yield return close;
            foreach (var h in Until(() => S.State.Containers.ViewedGuid != chest, AfterSeconds)) { yield return h; }

            Verify(S.State.Containers.ViewedGuid != chest, $"chest: {name} is still open after the close ({Describe(close)})", chest, mark);
        }

        Log($"chest: check after: {string.Join("; ", _chestTakes.Select(t => $"{t.Step.Item!.Name}: {_chestDone.GetValueOrDefault(t.Step.Index, "?")}"))}");
        if (missed.FirstOrDefault(s => _quest.Carry is null || _quest.Carry.TakesAlways(s.Item!.Wcid!.Value)) is { } lost)
        {
            Say(AutopilotPlain.ChestShutOn(lost.Item!.Name, name));
            Stop("pick-up:chest-reset", $"{lost.Item.Name} is still in {name} ({_chestDone[lost.Index]}); the key was used up on the unlock (Structure 1, ACE UnlockerHelper.ConsumeUnlocker), so no second open comes to her: {_chest.Source}");
        }

        if (!_chestDone.TryGetValue(first.Index, out var mine) || !mine.StartsWith("arrived", StringComparison.Ordinal))
        {
            Log($"pick-up: {first.Item!.Name}: {_chestDone.GetValueOrDefault(first.Index, "not in the run")}");
        }
    }
}
