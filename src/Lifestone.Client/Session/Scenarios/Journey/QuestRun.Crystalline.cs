using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    // The surface exit drops at 258 m. Its destination shares a landblock with the giver at 290 m.
    // Reach the upper landing before the ordinary same-place walk takes over.
    internal static RungPortal? CragHop(CellFrame here, HuntingGround dungeon, TravelRoutes routes)
    {
        if (dungeon.Key != CrystallineCrag.Dungeon) return null;
        if (CrystallineCrag.InDungeon(here.CellId) && dungeon.Exit is { Origin: { } origin } exit)
            return new RungPortal("exit:" + dungeon.Key, dungeon.Name + " exit", exit.Wcid, 0,
                exit.Cell, origin, exit.Destination >> 16, null, null, dungeon.Landblocks);
        var lift = routes.Edge("resonant-portal");
        if (!here.IsOutdoor || here.CellId >> 16 != lift.Cell >> 16 ||
            System.Numerics.Vector3.DistanceSquared(here.Origin, lift.Origin) >=
            System.Numerics.Vector3.DistanceSquared(here.Origin, lift.DestOrigin)) return null;

        // No Fort Tethana approach from the exit. The portal is eight metres away.
        return RungPortal.Of(lift, routes) with { WalkIn = [], FromLandblocks = [(ushort)(lift.Cell >> 16)] };
    }

    private IEnumerable<ActionHandle?> ApproachCragGiver(List<string> via)
    {
        var dungeon = GroundCatalog.Get(CrystallineCrag.Dungeon);
        if (Here().CellId >> 16 == dungeon.Home.LifestoneCell >> 16 &&
            Context.Facts.TieOf(dungeon) == PortalTie.Tied && dungeon.Portal is { } portal &&
            RecallReadiness.PortalRecall(S.State, Context.Facts, Context.Spells, portal.RecallSpell).Castable)
        {
            via.Add("tied-dungeon");
            foreach (var h in ToGround(dungeon, "crag-return")) yield return h;
        }

        for (var n = 0; n < 2 && CragHop(Here(), dungeon, Context.Routes) is { } hop; n++)
        {
            via.Add(hop.Key);
            foreach (var h in Hop(hop, "return to Oorjit on the plateau", "go:crag")) yield return h;
            if (hop.UseSpell.HasValue) break;
        }
    }

    private IEnumerable<ActionHandle?> RedeemCrystallineShards()
    {
        if (!CrystallineCrag.Shards.Any(wcid => CrystallineCrag.CanRedeem(wcid, CountHeld(wcid)))) yield break;
        Stage = "crystalline-shards";
        var trade = new CrystallineHandIn(Context);
        foreach (var h in SubRunOf(trade)) yield return h;
        _rewardXp += trade.Experience;
        _rewardLines += trade.Redeemed;
        // Oorjit already paid and stamped the timer. A separate shard refusal cannot undo it.
        Log($"crystalline-shards: {trade.VerdictFields()}");
    }
}
