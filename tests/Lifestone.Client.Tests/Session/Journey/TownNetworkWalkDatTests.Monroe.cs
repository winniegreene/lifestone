using System.Numerics;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class TownNetworkWalkDatTests
{
    [RequiresDatsFact]
    public void Monroe_from_the_Arwic_drop_to_the_Stipend_Officer()
    {
        var edge = Routes.Edges.Single(e => e.Key == "network-to-arwic");
        var from = new CellFrame(edge.DestCell, new AcFrame(edge.DestOrigin, Quaternion.Identity));
        using var rig = Rig(from);
        var goal = QuestCatalog.Get("monroe-stipend").Steps[0].Place!;
        var walk = Walk(rig, from, rig.ObjectGoal(0x7C6A9070, goal.Cell, goal.Point!.Value, 1.5f));
        Assert.True(walk.Ok, walk.Why);
        Assert.InRange(Vector3.Distance(walk.End.Origin, goal.Point.Value), 0, 2);
        var back = HopWalk(rig, walk.End, Routes.Edge("arwic-to-network"));
        Assert.True(back.Ok, back.Why);
    }
}
