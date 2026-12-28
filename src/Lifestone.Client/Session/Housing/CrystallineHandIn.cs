using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Housing;

/// <summary>Only after Oorjit pays, redeem complete sets nearby. A refused or ambiguous gift is never repeated.</summary>
internal sealed class CrystallineHandIn(JourneyContext context) : HouseLeg("crystalline-shards", context)
{
    private static readonly PlacedThing Ando = new(0x7316D046, 40099, "Tokashi Ando",
        0x316D003A, new Vector3(172.035f, 41.7356f, 290.005f));
    private readonly List<uint> _scratch = [];
    internal int Redeemed { get; private set; }
    internal long Experience { get; private set; }
    protected override string Prefix => "crystalline-shards";
    protected override string Fields() => $"redeemed={Redeemed} xp={Experience} reason={Reason}";

    protected override IEnumerable<ActionHandle?> Script()
    {
        if (!InLandblock(Ando.Cell >> 16))
        {
            Fail("away", "outside the Crag");
            yield break;
        }

        Stage = "travel";
        uint npc = 0;
        foreach (var h in Meet(Ando, TravelPurpose.Cell, PathwardenRun.UseRange, QuestStepLeg.UseReachMetres, g => npc = g))
            yield return h;
        if (npc == 0)
        {
            Fail("unreached", LastTravelFailure ?? "Could not reach Tokashi Ando");
            yield break;
        }

        Stage = "give";
        foreach (var shard in CrystallineCrag.Shards)
        {
            int Held() => GearInventory.CountOf(S.State, _scratch, shard);
            int units = CrystallineCrag.Units(shard);
            for (var budget = CrystallineCrag.Limit(shard); budget >= units; budget -= units)
            {
                var before = Held();
                if (!CrystallineCrag.CanRedeem(shard, before)) break;
                var guid = S.State.Self.Inventory.Carried.Where(e =>
                    S.State.Objects.TryGet(e.Guid, out var obj) && obj.Weenie.WeenieClassId == shard).Select(e => e.Guid).FirstOrDefault();
                if (guid == 0 || LiveGuid(Ando) != npc || DistanceTo(npc) is not (<= QuestStepLeg.UseReachMetres))
                {
                    Fail("changed", "shard or Tokashi Ando no longer in reach");
                    yield break;
                }

                var mark = S.State.Chat.Total;
                var xp = S.State.Self.Qualities.TotalExperience;
                yield return S.Actions.Give(npc, guid, 1, ActionSource.Automation);
                bool Said(Func<string, bool> matches) => QuestReads.Since(S.State.Chat, mark).Any(l =>
                    l.Kind == ChatKind.Tell && l.SenderGuid == npc && matches(l.Text));
                bool Paid() => Held() == before - units && S.State.Self.Qualities.TotalExperience > xp
                    && Said(text => CrystallineCrag.PaidReply(shard, text));
                bool Full() => Said(text => text.StartsWith("I have enough of these crystals", StringComparison.Ordinal));
                foreach (var h in Until(() => Paid() || Full(), AfterSeconds)) yield return h;
                if (Full())
                {
                    Log($"crystalline-shards: Ando has enough of {shard} for now");
                    break;
                }
                if (!Paid())
                {
                    Fail("unconfirmed", $"stopped after offering {shard} 0x{guid:X8}{QuestReads.Said(S.State.Chat, mark)}");
                    yield break;
                }
                var earned = S.State.Self.Qualities.TotalExperience - xp;
                Experience += earned;
                Redeemed++;
                Log($"crystalline-shards: confirmed {units} of {shard}, +{earned} XP");
                foreach (var h in Pause(QuestRun.BusyQuietSeconds)) yield return h;
            }
        }
    }
}
