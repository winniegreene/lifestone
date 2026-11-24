using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 villa survey (the owner, 2026-11-22: every villa neighbourhood through the trip planner): a list of walks, each planned and confirmed exactly as <see cref="Walk"/> plans the villa's own steps
/// (the journeys' leg planner over the headless streamer's tiles, the walker's physics confirming). Report-only: it runs only with <c>LIFESTONE_VILLA_SURVEY</c> naming the input (a JSON array of walks,
/// made from read-only SELECTs on the world database) and writes one JSON line a walk to <c>LIFESTONE_VILLA_SURVEY_OUT</c>. It asserts nothing about the world: a walk that fails is a result.
/// </summary>
public sealed partial class TownNetworkWalkDatTests
{
    /// <summary>The survey: every walk of the input file, one rig a start landblock (the <c>group</c> field), each walk's result a JSON line.</summary>
    [RequiresDatsFact]
    [Trait("Tier", "Soak")]
    public void Villa_survey_plans_every_walk_of_the_input()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_VILLA_SURVEY") is not { Length: > 0 } input)
        {
            output.WriteLine("LIFESTONE_VILLA_SURVEY is not set: nothing to survey");
            return;
        }

        var outPath = Environment.GetEnvironmentVariable("LIFESTONE_VILLA_SURVEY_OUT") ?? input + ".out.jsonl";
        using var doc = JsonDocument.Parse(File.ReadAllText(input));
        var walks = doc.RootElement.EnumerateArray().ToList();
        using var writer = new StreamWriter(outPath, append: false);
        StreamRig? rig = null;
        string? rigGroup = null;
        try
        {
            foreach (var w in walks)
            {
                var name = w.GetProperty("name").GetString()!;
                var group = w.GetProperty("group").GetString()!;
                var fromCell = w.GetProperty("from_cell").GetUInt32();
                var f = Vec(w.GetProperty("f"));
                var toCell = w.GetProperty("to_cell").GetUInt32();
                var t = Vec(w.GetProperty("t"));
                var start = new CellFrame(PortalCell(fromCell, f), new AcFrame(f, Quaternion.Identity));
                if (rig is null || rigGroup != group)
                {
                    rig?.Dispose();
                    rig = Rig(start);
                    rigGroup = group;
                }

                start = rig.RealRoom(start);
                var target = PortalCell(toCell, t);
                var goal = w.GetProperty("kind").GetString() == "object"
                    ? rig.ObjectGoal(w.GetProperty("guid").GetUInt32(), target, t, w.GetProperty("range").GetString() == "chest" ? StorageTripStation.ChestRange : DenTravelStation.PortalRangeMetres)
                    : rig.PointGoal(target, t);
                var clock = Stopwatch.StartNew();
                WalkResult walk;
                try
                {
                    walk = Walk(rig, start, goal);
                }
                catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException)
                {
                    walk = new WalkResult(false, 0, start, $"exception {e.GetType().Name}: {e.Message}");
                }

                var line = JsonSerializer.Serialize(new
                {
                    name,
                    from = start.CellId.ToString("X8", CultureInfo.InvariantCulture),
                    to = target.ToString("X8", CultureInfo.InvariantCulture),
                    ok = walk.Ok,
                    metres = Math.Round(walk.Metres, 1),
                    end = walk.End.CellId.ToString("X8", CultureInfo.InvariantCulture),
                    end_xy = new[] { Math.Round(walk.End.Origin.X, 2), Math.Round(walk.End.Origin.Y, 2), Math.Round(walk.End.Origin.Z, 2) },
                    plan_ms = Math.Round(clock.Elapsed.TotalMilliseconds),
                    why = walk.Why,
                });
                writer.WriteLine(line);
                writer.Flush();
                output.WriteLine(line);
            }
        }
        finally
        {
            rig?.Dispose();
        }
    }

    private static Vector3 Vec(JsonElement e) => new(e[0].GetSingle(), e[1].GetSingle(), e[2].GetSingle());
}
