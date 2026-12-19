using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class RedoubtOrderTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void The_eight_heirlooms_take_the_shortest_planned_walk_from_arrival_before_recall()
    {
        var graph = GroundRooms.Load(fixture.Dats, GroundCatalog.Get("holtburg-redoubt"));
        var quest = QuestCatalog.Get("worcer-heirlooms");
        var stops = quest.Steps.Take(quest.Hunt!.HoldBeforeStep!.Value)
            .Where(s => s.Place?.Cell >> 16 == quest.Hunt.Landblock).Select(s => s.Place!).ToArray();
        Assert.Equal(9, stops.Length);

        // Compare directed walks through doorways and stairs. The last pickup can go straight to recall.
        var metres = new double[stops.Length, stops.Length];
        for (var i = 0; i < stops.Length; i++)
        {
            for (var j = 1; j < stops.Length; j++)
            {
                if (i == j)
                {
                    continue;
                }

                var from = stops[i].Point!.Value;
                var to = stops[j].Point!.Value;
                var path = graph.Plan(stops[i].Cell, from, stops[j].Cell, to);
                if (path is null)
                {
                    metres[i, j] = double.PositiveInfinity;
                    continue;
                }

                foreach (var frame in path.Waypoints)
                {
                    metres[i, j] += Vector3.Distance(from, frame.Origin);
                    from = frame.Origin;
                }

                metres[i, j] += Vector3.Distance(from, to);
            }
        }

        var order = Enumerable.Range(1, stops.Length - 1).ToArray();
        var listed = order.Sum(j => metres[j - 1, j]);
        Assert.True(double.IsFinite(listed));
        Assert.Equal(Shortest(0, 0), listed, 1);

        double Shortest(int last, int next)
        {
            if (next == order.Length)
            {
                return 0;
            }

            var best = double.PositiveInfinity;
            for (var i = next; i < order.Length; i++)
            {
                (order[next], order[i]) = (order[i], order[next]);
                best = Math.Min(best, metres[last, order[next]] + Shortest(order[next], next + 1));
                (order[next], order[i]) = (order[i], order[next]);
            }

            return best;
        }
    }
}
