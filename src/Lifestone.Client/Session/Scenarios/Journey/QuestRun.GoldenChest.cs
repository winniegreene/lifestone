using Lifestone.Client.Session.Actions.Trackers;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    // Never fall back to an older key after a missing, repeated or ambiguous payment.
    internal static uint NewRewardKey(HashSet<uint> before, IEnumerable<uint> after) =>
        after.Except(before).Take(2).ToArray() is [var only] ? only : 0;

    internal static bool CanSpendReward(uint earned, uint held, int uses, int opening) =>
        earned != 0 && held == earned && opening is 1 or 2 && uses == 3 - opening;

    private int Charges(uint guid)
    {
        var inventory = S.State.Self.Inventory;
        if (!inventory.Contains(guid)) return 0;
        if (inventory.TryGetInt(guid, 92, out var uses)) return uses;
        return S.State.Objects.TryGet(guid, out var item) ? item.Weenie.Structure ?? 0 : 0;
    }

    // Called only after DoneCheck has saved Cara's timer. Both opens belong
    // to the same quest and do not depend on scheduling a separate chest order.
    private IEnumerable<ActionHandle?> CollectMenhirReward()
    {
        var earned = _earnedKey;
        _earnedKey = 0;
        if (earned == 0) Stop("golden:ambiguous", "No unique new Golden Key after turn-in");
        var steps = QuestCatalog.Get("golden-chest").Steps;
        foreach (var h in GoldenChestStep(steps[0], earned, 1)) yield return h;
        var gems = new List<KnowledgeGemHandIn.Gift>();
        for (var opening = 1; opening <= 2; opening++)
        {
            foreach (var h in GoldenChestStep(steps[1], earned, opening, gems)) yield return h;
        }

        if (gems.Count == 0) yield break;
        Stage = "knowledge-gems";
        foreach (var h in ResearchHome()) yield return h;
        var trade = new KnowledgeGemHandIn(Context, gems);
        foreach (var h in SubRunOf(trade)) yield return h;
        _rewardXp += trade.Experience;
        _rewardLines += trade.Redeemed;
        if (!trade.Ok) Stop("menhir:knowledge", trade.Failure ?? trade.VerdictFields());
    }

    // The standalone order spends one use. ACE Chest.Close resets the generator.
    private IEnumerable<ActionHandle?> GoldenChestStep(QuestStep step, uint earned = 0, int opening = 0,
        List<KnowledgeGemHandIn.Gift>? gems = null)
    {
        var keys = InPack(QuestCatalog.Get("golden-chest").Steps[1].Item!.Wcid!.Value);
        var key = opening == 0 ? keys.FirstOrDefault() : keys.FirstOrDefault(g => g == earned);
        var charges = Charges(key);
        if (opening != 0 && !CanSpendReward(earned, key, charges, opening))
            Stop("golden:changed", $"Expected reward 0x{earned:X8} for opening {opening}, found 0x{key:X8} with {charges} uses");
        if (key == 0) Stop("golden:no-key", "No Golden Key held");
        if (step.Kind == QuestStepKind.Go)
        {
            foreach (var h in ResearchHome()) yield return h;
            foreach (var h in Go(step)) yield return h;
            yield break;
        }

        uint chest = 0;
        foreach (var h in Approach(step.Target!, g => chest = g)) yield return h;
        int Room() => PackView.ReceiveRoom(S.State) - (Context.Facts.PackSlotsKeptFree ?? 0);
        var load = Fighter.LootContext.Of(S.State);
        Log($"golden: before unlock: room={Room()} burden={load.Burden}/{load.Capacity}");
        if (Room() < 20 || load.Capacity <= 0 || load.Burden * 4L > load.Capacity * (opening == 2 ? 5L : 4L))
            Stop("golden:room", "Leave 20 free slots beyond the reserve and enough carrying capacity before using the key");
        if (opening == 2)
        {
            bool Relocked() => S.State.Objects.TryGet(chest, out var obj) && obj.Locked == true;
            foreach (var h in Until(Relocked, AfterSeconds)) yield return h;
            if (!Relocked()) Stop("golden:reset", "The chest has not reset");
        }

        if (S.State.Containers.ViewedGuid == chest || Unlocked(chest))
            Stop("golden:open", "Chest already open or unlocked");
        var mark = S.State.Chat.Total;
        // The close and relock arrive before the server finishes the pickup motion.
        // Only an explicit busy refusal with the same unspent key can be retried.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            if (opening == 2 || attempt != 0)
            {
                var since = S.Clock.Now;
                foreach (var h in Until(() => S.Clock.Now - since >= 2.5, 3)) yield return h;
            }

            if (Replied(step.Expect, mark)) break;
            if (Charges(key) != charges || !S.State.Self.Inventory.Contains(key) || Unlocked(chest))
                Stop("golden:changed", "Key or chest changed before the unlock");
            var unlock = S.Actions.UseWithTarget(key, chest, ActSource);
            yield return unlock;
            Log($"golden: key 0x{key:X8} on 0x{chest:X8}: {Describe(unlock)}{Said(mark)}");
            if (unlock.Outcome is not { Code: AttackTrackerBase.TooBusyCode } || attempt == 2) break;
            Recoveries++;
        }

        foreach (var h in Until(() => Replied(step.Expect, mark), AfterSeconds)) yield return h;
        if (!Replied(step.Expect, mark)) Stop("golden:locked", "No unlock confirmation");

        var open = S.Actions.OpenContainer(chest, ActionSource.Host);
        yield return open;
        bool Ready() => S.State.Containers.ViewedGuid == chest &&
            S.State.Containers.Viewed is { ContentsNamed: true, Unresolved: 0, Entries.Count: > 0 };
        foreach (var h in Until(Ready, AfterSeconds)) yield return h;
        var items = Ready() ? S.State.Containers.Viewed!.Entries.Select(e => e.Guid).ToArray() : Array.Empty<uint>();
        Log($"golden: open {Describe(open)} entries={items.Length} ({Contents(chest)})");
        var taken = 0;
        // Keep usable Forge keys first, then other bonus rewards and light items if burden becomes tight.
        int Priority(uint id) => !S.State.Objects.TryGet(id, out var item) ? int.MaxValue
            : MageResearch.IsManaForgeKey(item.Weenie.WeenieClassId) ? -2
            : MageResearch.KeepReason(item.Weenie.WeenieClassId) is not null
                || item.Weenie.WeenieClassId is 30260 or KnowledgeGemHandIn.GemWcid ? -1 : item.Weenie.Burden ?? 0;
        foreach (var id in items.OrderBy(Priority))
        {
            if (S.State.Containers.ViewedGuid != chest || Room() <= 0) break;
            if (!S.State.Objects.TryGet(id, out var item) || item.ContainerId != chest) continue;
            load = Fighter.LootContext.Of(S.State);
            var name = item.Name;
            // Quest loot is carried home immediately. Keep a margin below the server's 300% limit.
            if ((load.Burden + (item.Weenie.Burden ?? 0)) * 2L > load.Capacity * 3L)
            {
                Log($"golden: leaving {name} (burden)");
                continue;
            }

            var before = CountHeld(item.Weenie.WeenieClassId);
            var prior = gems is not null && item.Weenie.WeenieClassId == KnowledgeGemHandIn.GemWcid
                ? KnowledgeGemHandIn.Stacks(S.State) : null;
            var pick = S.Actions.PickUp(id, 0, 0, ActionSource.Host);
            yield return pick;
            bool Held() => S.State.Self.Inventory.Contains(id) || CountHeld(item.Weenie.WeenieClassId) > before;
            foreach (var h in Until(Held, AfterSeconds)) yield return h;
            if (Held()) taken++;
            if (prior is not null && Held())
            {
                // A pickup can merge into an existing stack. Only its increase belongs to this key.
                var gift = KnowledgeGemHandIn.Pickup(prior, KnowledgeGemHandIn.Stacks(S.State));
                if (gift is { } confirmed) gems!.Add(confirmed);
                else Log($"golden: unclear Gem of Knowledge pickup 0x{id:X8}, keeping it for review");
            }
            Log($"golden: {name} 0x{id:X8}: {Describe(pick)} held={Yes(Held())}");
            if (S.State.Self.Inventory.Contains(id) && MageResearch.IsManaForgeKey(item.Weenie.WeenieClassId))
                Log($"golden: saved Mana Forge key 0x{id:X8} wcid={item.Weenie.WeenieClassId} charges={MageResearch.Charges(S.State, item)?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unread"}");
        }

        if (S.State.Containers.ViewedGuid == chest)
        {
            yield return S.Actions.CloseContainer(chest, ActionSource.Host);
            foreach (var h in Until(() => S.State.Containers.ViewedGuid != chest, AfterSeconds)) yield return h;
        }

        var left = Charges(key);
        _read = $"key=0x{key:X8} uses={charges}->{left} collected={taken}/{items.Length}";
        if (opening != 0 && left != charges - 1) Stop("golden:charge", _read);
        Log($"golden: {_read}");
        if (taken == 0 || taken != items.Length || S.State.Containers.ViewedGuid == chest)
            Stop("golden:incomplete", _read);
    }
}
