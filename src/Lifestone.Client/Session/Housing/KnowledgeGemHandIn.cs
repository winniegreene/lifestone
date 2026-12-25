using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Housing;

/// <summary>Redeem only the Gems of Knowledge just collected with Cara's key at the writ Agent.</summary>
internal sealed class KnowledgeGemHandIn(JourneyContext context, IReadOnlyList<KnowledgeGemHandIn.Gift> gifts)
    : HouseLeg("knowledge-gems", context)
{
    // ACE World v0.9.296, Agent 12050, Give emote 47566. XP bonuses can raise the award.
    internal const uint GemWcid = 43185;
    internal const string Reply = "Knowledge earned is a great gift. Use it wisely.";
    internal readonly record struct Gift(uint Guid, int Stack);
    internal int Redeemed { get; private set; }
    internal long Experience { get; private set; }
    protected override string Prefix => "knowledge";
    protected override string Fields() => $"redeemed={Redeemed} xp={Experience} reason={Reason}";

    internal static Dictionary<uint, int> Stacks(GameState state)
    {
        var stacks = new Dictionary<uint, int>();
        foreach (var entry in state.Self.Inventory.Carried)
        {
            if (state.Objects.TryGet(entry.Guid, out var item) && item.Weenie.WeenieClassId == GemWcid)
                stacks[entry.Guid] = GearInventory.StackOf(state, item);
        }
        return stacks;
    }

    // Each chest entry is a single gem. Don't substitute an older copy when the pickup is ambiguous.
    internal static Gift? Pickup(IReadOnlyDictionary<uint, int> before, IReadOnlyDictionary<uint, int> after)
    {
        if (before.Any(p => after.GetValueOrDefault(p.Key) < p.Value)) return null;
        return after.Where(p => p.Value > before.GetValueOrDefault(p.Key)).Take(2).ToArray() is [var gained]
            && gained.Value == before.GetValueOrDefault(gained.Key) + 1 ? new(gained.Key, gained.Value) : null;
    }

    protected override IEnumerable<ActionHandle?> Script()
    {
        if (gifts.Count == 0) yield break;
        var agent = WritFacts.HoltburgAgent;
        if (!InLandblock(agent.Cell >> 16))
        {
            Fail("away", "Holtburg recall did not finish");
            yield break;
        }

        Stage = "travel";
        uint npc = 0;
        foreach (var h in Meet(agent, TravelPurpose.Cell, PathwardenRun.UseRange, QuestStepLeg.UseReachMetres, g => npc = g))
            yield return h;
        if (npc == 0)
        {
            Fail("unreached", LastTravelFailure ?? "Could not reach Holtburg's Agent of the Arcanum");
            yield break;
        }

        Stage = "give";
        // Reverse pickup order also unwinds two pickups merged into the same stack.
        for (var i = gifts.Count - 1; i >= 0 && Failure is null; i--)
            foreach (var h in GiveGem(npc, gifts[i])) yield return h;
    }

    private IEnumerable<ActionHandle?> GiveGem(uint npc, Gift gift)
    {
        var agent = WritFacts.HoltburgAgent;
        int Remaining() => Stacks(S.State).GetValueOrDefault(gift.Guid);
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (LiveGuid(agent) != npc || DistanceTo(npc) is not (<= QuestStepLeg.UseReachMetres) ||
                Remaining() != gift.Stack)
            {
                Fail("changed", $"Agent or Gem of Knowledge 0x{gift.Guid:X8} changed before the give");
                yield break;
            }

            var mark = S.State.Chat.Total;
            var xp = S.State.Self.Qualities.TotalExperience;
            var give = S.Actions.Give(npc, gift.Guid, 1, ActionSource.Automation);
            yield return give;
            Log($"knowledge: Gem of Knowledge 0x{gift.Guid:X8} to Agent 0x{npc:X8}: {Describe(give)}");

            bool Replied() => QuestReads.Since(S.State.Chat, mark).Any(l =>
                l.Kind == ChatKind.Tell && l.SenderGuid == npc && l.Text == Reply);
            bool Paid() => Remaining() == gift.Stack - 1 && Replied() &&
                QuestReads.Reward(S.State.Chat, mark) is { Experience: > 0 } reward &&
                S.State.Self.Qualities.TotalExperience - xp >= reward.Experience;
            QuestGive? Refusal() => QuestReads.Give(S.State.Chat, mark, agent.Name) is { Accepted: false } refused ? refused : null;
            foreach (var h in Until(() => Paid() || Refusal() is not null, AfterSeconds)) yield return h;
            if (Paid())
            {
                var earned = QuestReads.Reward(S.State.Chat, mark)!.Experience;
                Experience += earned;
                Redeemed++;
                Log($"knowledge: redeemed 0x{gift.Guid:X8}, earned {earned} XP ({Redeemed}/{gifts.Count})");
                yield break;
            }

            if (attempt == 0 && Refusal()?.Outcome == QuestGiveOutcome.Busy && !Replied() &&
                Remaining() == gift.Stack && S.State.Self.Qualities.TotalExperience == xp)
            {
                foreach (var h in Pause(QuestRun.BusyQuietSeconds)) yield return h;
                continue;
            }

            Fail("unconfirmed", $"Stopped at gem 0x{gift.Guid:X8} after {Redeemed} confirmed exchanges{QuestReads.Said(S.State.Chat, mark)}");
            yield break;
        }
    }
}
