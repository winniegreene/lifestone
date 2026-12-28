using System.Numerics;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed partial class TownNetworkWalkDatTests
{
    [RequiresDatsFact]
    public void Menhir_fields_and_Cara_from_each_drop()
    {
        var steps = QuestCatalog.Get("menhir-research").Steps;
        var failures = new List<string>();
        var home = Routes.StartLifestone;
        foreach (var go in steps.Where(s => s.Kind == QuestStepKind.Go).Append(QuestCatalog.Get("golden-chest").Steps[0]))
        {
            var start = go.Place!;
            var goal = start.Point is null ? steps[go.Index + 1].Place! : start;
            var edge = Routes.PlaceOf($"0x{start.Cell >> 16:X4}")?.Key == "holtburg"
                ? home : Routes.Edges.First(e => e.DestCell >> 16 == start.Cell >> 16);
            var from = edge == home
                ? new CellFrame(PortalCell(edge.Cell, edge.Origin), new AcFrame(edge.Origin, Quaternion.Identity))
                : new CellFrame(edge.DestCell, new AcFrame(edge.DestOrigin, Quaternion.Identity));
            using var rig = Rig(from);
            if (go.Target is null && steps[go.Index + 1].Target!.Wcid == 80217)
            {
                var via = Lifestone.Client.Session.Scenarios.Journey.QuestRun.AunApproach(Dats);
                var detour = Walk(rig, from, rig.PointGoal(via.Cell, via.Point));
                Assert.True(detour.Ok, detour.Why);
                from = detour.End;
            }

            var walk = Walk(rig, from, go.Target is null
                ? rig.PointGoal(goal.Cell, goal.Point!.Value) with { StopTolerance = 2, PassTolerance = 2 }
                : rig.ObjectGoal(go.Target.Wcid == 9460 ? 0x7A9B200Au : 0x7934B430u, goal.Cell, goal.Point!.Value, 1.5f));
            var line = $"{goal.Name} from {from.CellId:X8} walked {walk.Metres:0.0} m, {walk.Why}";
            output.WriteLine(line);
            if (!walk.Ok) failures.Add(line);
            else if (go.Target is null)
            {
                Assert.Equal(goal.Cell >> 16, walk.End.CellId >> 16);
                Assert.InRange(Vector3.Distance(walk.End.Origin, goal.Point!.Value), 0f, 3f);
            }
        }

        Assert.Empty(failures);
    }
}
