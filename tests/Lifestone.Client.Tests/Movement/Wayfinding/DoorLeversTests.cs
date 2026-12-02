using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Movement.Wayfinding;

/// <summary>The door-lever table (<c>door-levers.json</c>, <see cref="DoorLevers"/>): it parses, its rows hold together, and a bad file fails with the path of the field at fault.</summary>
public sealed class DoorLeversTests
{
    [Fact]
    public void The_table_parses_and_every_door_has_its_levers_in_its_own_landblock()
    {
        var table = DoorLevers.Default;

        // The counts of the file's own SELECT (its sources.rows_mean).
        Assert.Equal(966, table.Doors.Count);
        Assert.Equal(1418, table.Doors.Sum(d => d.Levers.Count));
        Assert.Equal(table.Doors.Count, table.Doors.Select(d => d.Guid).Distinct().Count());
        Assert.Equal(1418, table.Doors.SelectMany(d => d.Levers).Select(l => l.Link).Distinct().Count());
        Assert.All(table.Doors, door =>
        {
            Assert.NotEmpty(door.Levers);
            Assert.True(door.ResetSeconds > 0f, $"door 0x{door.Guid:X8} has a reset interval");
            Assert.NotEqual(0u, door.At.CellId & 0xFFFF);
            Assert.Same(door, table.Of(door.Guid));
            Assert.Contains(door, table.In((ushort)(door.At.CellId >> 16)));
            Assert.All(door.Levers, lever =>
            {
                Assert.True(lever.At.CellId >> 16 == door.At.CellId >> 16, $"lever 0x{lever.Guid:X8} stands in the landblock of its door 0x{door.Guid:X8}");
                Assert.NotEqual(door.Guid, lever.Guid);
                Assert.True(lever.UseRadius > 0f && lever.Scale > 0f && lever.SetupId >> 24 == 0x02);
            });
        });
        Assert.Null(table.Of(0x7A9B4015)); // a Holtburg house door: a player Uses it
    }

    /// <summary>Fort Tethana's gate, as the live log of 2026-12-01 and the trips' own file (<see cref="LeverDoors"/>, <c>lever-doors.json</c>) name it.</summary>
    [Fact]
    public void Fort_tethanas_gate_is_the_row_the_trips_file_names()
    {
        var gate = DoorLevers.Default.Of(0x72581042);
        Assert.NotNull(gate);
        var lever = Assert.Single(gate.Levers);
        var trips = Assert.Single(LeverDoors.Default.Doors, d => d.DoorGuid == gate.Guid);

        Assert.Equal(trips.DoorWcid, gate.Wcid);
        Assert.Equal(trips.DoorOrigin, gate.At.Origin);
        Assert.Equal(trips.LeverGuid, lever.Guid);
        Assert.Equal(trips.LeverWcid, lever.Wcid);
        Assert.Equal(trips.Link, lever.Link);
        Assert.Equal(0x2581003Cu, gate.At.CellId); // the cell the live body touched it in
        Assert.Equal(0x02000281u, gate.SetupId);
        Assert.Equal(300f, gate.ResetSeconds);
        Assert.Equal(2.5f, lever.UseRadius);
        Assert.Equal(4f, lever.At.Origin.Z - gate.At.Origin.Z, 3);

        // The gate's heading (the frame's +Y) lies along the passage, west: the crossing's way through.
        var heading = Vector3.Transform(Vector3.UnitY, gate.At.Frame.Orientation);
        Assert.Equal(-1f, heading.X, 3);
        Assert.Equal(0f, heading.Y, 3);
    }

    [Theory]
    [InlineData(0x25810000u, 173.712f, 83.9432f, 0x2581003Cu)] // x/24 = 7, y/24 = 3: 7 * 8 + 3 + 1
    [InlineData(0x25810000u, 0f, 0f, 0x25810001u)]
    [InlineData(0x25810000u, 191.9f, 191.9f, 0x25810040u)]
    [InlineData(0x00150111u, 16.8f, -30f, 0x00150111u)] // a row with a cell of its own keeps it
    public void A_row_without_a_cell_gets_the_outdoor_cell_of_its_origin(uint cell, float x, float y, uint expected) =>
        Assert.Equal(expected, DoorLevers.CellOf(cell, new Vector3(x, y, 0f)));

    [Theory]
    [InlineData("\"wcid\": 2179", "\"wcid\": 1", "$.doors[0].wcid", "is not in door_kinds")]
    [InlineData("\"wcid\": 2609", "\"wcid\": 1", "$.doors[0].levers[0].wcid", "is not in lever_kinds")]
    [InlineData("\"link\": 298488", "\"link\": 298488, \"note\": 1", "$.doors[0].levers[0].note", "is not a known field")]
    [InlineData("\"at\": [173.712, 83.9432, 220.005]", "\"at\": [173.712, 83.9432]", "$.doors[0].at", "does not hold 3 numbers")]
    [InlineData("\"guid\": \"0x72581042\"", "\"guid\": \"72581042\"", "$.doors[0].guid", "is not a 0x hex number")]
    [InlineData("\"levers\": [{", "\"levers\": [], \"x\": [{", "$.doors[0].x", "is not a known field")]
    [InlineData("\"use_radius\": 2.5", "\"use_radius\": 0", "$.lever_kinds.2609.use_radius", "is not a positive number")]
    public void A_bad_file_fails_with_the_path_of_the_field_at_fault(string from, string to, string path, string problem)
    {
        const string Good = """
            {
              "key": "door-levers", "name": "a test's table",
              "sources": { "world": "w", "rows": "r", "kinds": "k", "rule": "u" },
              "door_kinds": { "2179": { "name": "doorprisonactivated", "setup": "0x02000281", "reset_s": 300, "use_radius": 2 } },
              "lever_kinds": { "2609": { "name": "leverbigswitch", "setup": "0x0200031F", "use_radius": 2.5 } },
              "doors": [
                { "guid": "0x72581042", "wcid": 2179, "cell": "0x25810000", "at": [173.712, 83.9432, 220.005], "turn": [-0.707107, 0, 0, -0.707107],
                  "levers": [{ "guid": "0x72581044", "wcid": 2609, "cell": "0x25810000", "at": [175.031, 79.4203, 224.005], "turn": [-0.707107, 0, 0, -0.707107], "link": 298488 }] }
              ]
            }
            """;
        Assert.Single(DoorLevers.Parse(Good).Doors);
        Assert.Contains(from, Good, StringComparison.Ordinal);

        var e = Assert.Throws<DoorLeversException>(() => DoorLevers.Parse(Good.Replace(from, to, StringComparison.Ordinal)));
        Assert.Equal(path, e.JsonPath);
        Assert.Contains(problem, e.Message, StringComparison.Ordinal);
    }

    /// <summary>A door whose weenie has no reset interval gets ACE's 30 s (<c>Door.SetEphemeralValues</c>).</summary>
    [Fact]
    public void A_door_kind_without_a_reset_interval_has_aces_default()
    {
        var none = DoorLevers.Default.Doors.First(d => d.Wcid == 46292); // ace46292-door: no PropertyFloat 11 row
        Assert.Equal(DoorLevers.DefaultResetSeconds, none.ResetSeconds);
    }
}
