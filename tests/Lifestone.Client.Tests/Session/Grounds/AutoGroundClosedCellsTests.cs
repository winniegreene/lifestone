using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Tests.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The generator's closed cells (docs/session.md section 217.1): a ranked hold spot in a cell the no-go set holds is passed over for the next ranked one she can reach, or for none; a door the server places locked
/// closes the cells behind it, so no tour stop and no hold spot is there. Over the synthetic rooms of <see cref="S3RoomKit"/> (A, B, C in a row; C reached only through B), with an exit portal in B (C is cut off
/// from the arrival A), or with a door in the doorway between B and C.
/// </summary>
public sealed class AutoGroundClosedCellsTests
{
    private const uint Slave = 10;
    private const uint Generator = 0x74040001;

    private const uint DoorGuid = 0x7404000A;

    /// <summary>A door in B's north doorway, the one into C (its sill at (96, 111, 0)), as ACE makes it from its weenie.</summary>
    private static PlacedObject Door(bool locked, bool defaultOpen = false) =>
        new(DoorGuid, 30652, "Door", new CellFrame(S3RoomKit.B, new AcFrame(new Vector3(96f, 110.8f, 0f), Quaternion.Identity)), 0, 1f, 0, new PlacedDoor(locked, defaultOpen, Usable: true, ResetSeconds: 30, UseRadius: 2));

    private static AutoGroundInputs Inputs(IReadOnlyList<AutoSpot> spots, bool exitInB = true, PlacedObject? door = null)
    {
        var all = S3RoomKit.Rooms(withOutside: false);
        var cells = new DraftCells(0x4040, S3RoomKit.A, 0f, [new GroundStorey("z 0", 0, 0, CellSet.Of([S3RoomKit.A, S3RoomKit.B, S3RoomKit.C]))], [], [], 3);
        var world = new DraftWorld(
            [new DraftGenerator(Generator, 1, S3RoomKit.A, 60, 60)],
            [new DraftSlot(Generator, 0x74040002, S3RoomKit.A, Slave), new DraftSlot(Generator, 0x74040003, S3RoomKit.C, Slave)],
            [new DraftCreature(Slave, "Slave", 20)],
            exitInB ? [new DraftPortal(0x74040004, 2, S3RoomKit.B, 0x12340001)] : [],
            null,
            [])
        {
            ExitOrigins = new Dictionary<uint, Vector3> { [0x74040004] = new(96f, 106f, 0f) },
        };
        return new AutoGroundInputs("closed-cells-test", all, cells, world) { Spots = spots, Placed = door is null ? [] : [door] };
    }

    private static AutoSpot Spot(uint cell) => new(cell, new Vector3(96f, (cell - S3RoomKit.A) * 10f + 96f, 0f), 1000, $"the test's spot in 0x{cell:X8}");

    private static JsonObject Profile(AutoGroundInputs inputs) => JsonNode.Parse(AutoGround.Generate(inputs).Json)!.AsObject();

    private static string[] Cells(JsonNode? list) => [.. list!.AsArray().Select(c => c!.GetValue<string>())];

    private static string? HoldCell(JsonObject profile) => profile["hold_spots"]!.AsArray() is { Count: > 0 } held ? held[0]!["cell"]!.GetValue<string>() : null;

    [Fact]
    public void A_ranked_spot_cut_off_from_the_arrival_is_passed_over_for_the_next_she_can_reach()
    {
        var profile = Profile(Inputs([Spot(S3RoomKit.C), Spot(S3RoomKit.A)]));

        Assert.Contains("0x40400102", profile["no_go"]!.AsArray().Select(c => c!.GetValue<string>())); // C: cut off by the exit's cell B
        Assert.Equal("0x40400100", HoldCell(profile));
        var source = profile["sources"]!["hold_spots"]!.GetValue<string>();
        Assert.Contains("rank 2", source, StringComparison.Ordinal);
        Assert.Contains("rank 1 0x40400102", source, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_ranked_spot_she_can_reach_there_is_no_hold_spot_and_the_source_names_each()
    {
        var profile = Profile(Inputs([Spot(S3RoomKit.C), Spot(S3RoomKit.B)]));

        Assert.Null(HoldCell(profile));
        var source = profile["sources"]!["hold_spots"]!.GetValue<string>();
        Assert.StartsWith("none:", source, StringComparison.Ordinal);
        Assert.Contains("0x40400102", source, StringComparison.Ordinal);
        Assert.Contains("0x40400101", source, StringComparison.Ordinal);
    }

    [Fact]
    public void With_nothing_closed_the_best_spot_is_the_hold_spot()
    {
        var profile = Profile(Inputs([Spot(S3RoomKit.C), Spot(S3RoomKit.A)], exitInB: false));

        Assert.Equal("0x40400102", HoldCell(profile));
        Assert.Contains("rank 1", profile["sources"]!["hold_spots"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_door_the_server_places_locked_closes_the_cells_behind_it_and_the_tour_stops_there_are_left_out_by_name()
    {
        var made = AutoGround.Generate(Inputs([Spot(S3RoomKit.C), Spot(S3RoomKit.A)], exitInB: false, door: Door(locked: true)));
        var profile = JsonNode.Parse(made.Json)!.AsObject();

        Assert.Contains("0x40400102", Cells(profile["no_go"])); // C, behind the door
        Assert.DoesNotContain("0x40400102", Cells(profile["tour"]));
        Assert.Contains("0x40400100", Cells(profile["tour"]));
        Assert.Equal("0x40400100", HoldCell(profile));
        Assert.Contains("rank 1 0x40400102 is no-go: behind the locked door 0x7404000A", profile["sources"]!["hold_spots"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("0x7404000A", profile["sources"]!["no_go"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains(made.Notes, n => n.StartsWith("tour stops left out behind the locked door 0x7404000A 'Door' (wcid 30652) between 0x40400101 and 0x40400102: 0x40400102", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, false)] // a door with no lock opens on use
    [InlineData(true, true)] // a locked door that stands open (DefaultOpen) is walked through
    public void A_door_she_can_pass_closes_nothing(bool locked, bool defaultOpen)
    {
        var made = AutoGround.Generate(Inputs([Spot(S3RoomKit.C)], exitInB: false, door: Door(locked, defaultOpen)));
        var profile = JsonNode.Parse(made.Json)!.AsObject();

        Assert.DoesNotContain("0x40400102", Cells(profile["no_go"]));
        Assert.Contains("0x40400102", Cells(profile["tour"]));
        Assert.Equal("0x40400102", HoldCell(profile));
    }

    [Fact]
    public void Under_exit_portal_cells_clearance_the_exit_s_cell_and_the_cells_past_it_stay_walkable()
    {
        var off = Profile(Inputs([Spot(S3RoomKit.C), Spot(S3RoomKit.A)]));
        var on = AutoGround.Generate(Inputs([Spot(S3RoomKit.C), Spot(S3RoomKit.A)]) with { ExitPortalCellsByClearance = true });
        var profile = JsonNode.Parse(on.Json)!.AsObject();

        Assert.Equal(["0x40400101", "0x40400102"], Cells(off["no_go"])); // off: B, the exit's cell, and C past it, as before
        Assert.Empty(Cells(profile["no_go"]));
        Assert.Contains("0x40400102", Cells(profile["tour"]));
        Assert.Equal("0x40400102", HoldCell(profile));
        Assert.Contains("--exit-portal-cells=clearance", profile["sources"]!["no_go"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_locked_door_shuts_the_doorway_it_stands_in()
    {
        var notes = new List<string>();
        var shut = AutoGround.ShutDoors(S3RoomKit.Rooms(withOutside: false), 0f, [Door(locked: true)], null, notes);

        var door = Assert.Single(shut);
        Assert.Equal((S3RoomKit.B, S3RoomKit.C), (Math.Min(door.A, door.B), Math.Max(door.A, door.B)));
        Assert.Contains(notes, n => n.StartsWith("TODO(auto-ground-door-extent)", StringComparison.Ordinal)); // no extent was read: the fallback is named
    }
}
