using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    private IEnumerable<ActionHandle?> CollectStipend(QuestStep step)
    {
        uint npc = 0;
        foreach (var h in Approach(step.Target!, g => npc = g)) yield return h;
        if (PackView.ReceiveRoom(S.State) <= 0) Stop("stipend:room", "No free slot to receive a Stipend");

        var item = step.Expect.Item!.Wcid!.Value;
        var before = CountHeld(item);
        var mark = S.State.Chat.Total;
        var use = S.Actions.Use(npc, ActionSource.Host);
        yield return use;
        Log($"stipend: Use Monroe (0x{npc:X8}): {Describe(use)}");
        foreach (var h in Until(() => GiftArrived(item, before), AfterSeconds)) yield return h;
        if (GiftArrived(item, before))
        {
            _read = $"stipends={before}->{CountHeld(item)}";
            yield break;
        }

        if (MonroeStipend.Wait(S.State.Chat, mark, npc) is { } wait)
        {
            var next = S.Clock.Time.GetUtcNow() + wait;
            var timers = Context.QuestTimersInUse;
            timers.DeferStipend(next);
            if (Context.QuestStore is { } store) timers.Save(store);
            Log($"stipend: Monroe declined payment. Check again at {next:O}");
            if (!Ranged) foreach (var h in RecallHomeByCommand("stipend")) yield return h;
            Stop("talk:on-timer", $"Monroe declined payment. Check again at {next:O}");
        }

        Stop("stipend:no-gift", $"No new Stipend after talking to Monroe (held {before}){Said(mark)}");
    }
}
