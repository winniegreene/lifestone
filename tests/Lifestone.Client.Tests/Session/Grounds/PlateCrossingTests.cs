using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Tests.Movement.Wayfinding;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The priced plate crossing (<c>--plate-crossing=priced</c>, docs/session.md section 217.4, "Plate crossings"): the price of a plate on her from the server's spell table and her sheet, and the room graph's crossing over the
/// synthetic rooms of <see cref="S3RoomKit"/> (A, B, C in a row) with a plate whose wall fills B, so no walk from A to C keeps off it. The plate casts Mount Lethe's Flame Trap's Flame Bolt V 84 (68 to 136 fire,
/// <see cref="WarProjectileRows"/>; ItemSpellcraft 100 and ResetInterval 30 s, <c>MapWorld.PlateFacts</c> on 0x70146079).
/// </summary>
public sealed class PlateCrossingTests
{
    private const string PlateName = "the plate 0x7404000B in 0x40400101";

    /// <summary>A wall that fills B: the footprint 4.5 m, so with her body's 0.48 m and any stop it reaches past B's doorways, 5 m from its middle.</summary>
    private static readonly KeptPlate Plate = new(PlateName, S3RoomKit.B, new Vector3(96f, 106f, 0f), 4.5f, 0.08f);

    private static readonly Vector3 Start = new(96f, 96f, 0f), Goal = new(96f, 116f, 0f);

    private static GroundPlates Lethe(uint spell = 84, string name = "Flame Bolt V") =>
        new(2131, "Pressure Plate", 0x02000450, [new GroundPlateSpell(spell, name, 100, 30f)], [new GroundPlate(0x7404000B, S3RoomKit.B, new Vector3(96f, 106f, 0f))], "test");

    /// <summary>Her figures with <paramref name="fire"/> her resistance to fire and 1 to every other type.</summary>
    private static PlateCrossingHer Her(double health, double fire = 1.0, double regen = 0.0)
    {
        var resistance = Enumerable.Repeat(1.0, RatingElements.Count).ToArray();
        resistance[RatingElements.IndexOf("fire")] = fire;
        return new PlateCrossingHer(health, 200, [.. resistance], regen, "test sheet");
    }

    /// <summary>
    /// The worst touch is Flame Bolt V's MaxDamage 136 with ACE's PvE critical (x 1.5, 204) times her fire resistance, the resist roll taken as failed. She crosses under 5% of her maximum health (M6 D146 ruling 1), or when
    /// her health back while running makes it good within the trap's 30 s; a spell that is no damage projectile of the spell table is not priced.
    /// </summary>
    [Theory]
    [InlineData(5000.0, 1.0, 0.0, 204.0, true)] // 4.1% of her health
    [InlineData(2000.0, 0.4, 0.0, 81.6, true)] // her fire protection: 4.1%; at resistance 1 it would be 10.2%
    [InlineData(2000.0, 1.0, 0.0, 204.0, false)] // 10.2%, and no health back
    [InlineData(1000.0, 1.0, 10.0, 204.0, true)] // 20.4%, made good in 20.4 s, within the 30 s reset
    [InlineData(1000.0, 1.0, 5.0, 204.0, false)] // 40.8 s to make good, past the reset
    [InlineData(200.0, 1.0, 100.0, 204.0, false)] // her whole health: never, however fast she heals
    public void A_plate_is_priced_by_its_worst_touch_against_her_health(double health, double fire, double regen, double worst, bool crosses)
    {
        var verdict = PlateCrossingPrice.Judge(PlateName, Lethe(), Her(health, fire, regen), Trivial.DefaultShare);
        Assert.Equal(crosses, verdict.Crosses);
        Assert.Equal(worst, verdict.WorstDamage!.Value, 6);
        Assert.StartsWith(PlateName, verdict.Line, StringComparison.Ordinal);
        Assert.Contains("Flame Bolt V 84: 68 to 136 fire", verdict.Line, StringComparison.Ordinal);
        Assert.EndsWith(crosses ? "crossed" : "a wall", verdict.Line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_spell_the_spell_table_holds_no_projectile_for_is_not_priced_and_stays_a_wall()
    {
        var verdict = PlateCrossingPrice.Judge(PlateName, Lethe(1878, "Nullify All Magic Other"), Her(5000), Trivial.DefaultShare);
        Assert.False(verdict.Crosses);
        Assert.Null(verdict.WorstDamage);
        Assert.Contains("TODO(plate-crossing-kind)", verdict.Line, StringComparison.Ordinal);
    }

    /// <summary>
    /// The room graph: with no crossing (the option off) the plate's wall leaves no plan from A to C. Priced cheap, the plate is a crossing and the plan walks over it, and the runner arrives, logging the plate and its price
    /// before she reaches it. Priced dear, the plate gives no crossing: no plan, and its verdict names it as a wall.
    /// </summary>
    [Fact]
    public void A_cheap_plate_is_crossed_and_a_dear_one_is_still_refused_by_name()
    {
        var cells = S3RoomKit.Rooms(withOutside: false);
        var off = new RoomGraph(cells) { PlateList = [Plate] };
        Assert.Null(off.Plan(S3RoomKit.A, Start, S3RoomKit.C, Goal));
        Assert.Same(off.Plates, off.UncrossedPlates);

        var dear = PlateCrossingPrice.Price([Plate], Lethe(), Her(2000), Trivial.DefaultShare);
        var refused = new RoomGraph(cells) { PlateList = [Plate], PlateCrossings = PlateCrossingPrice.Crossings(dear) };
        Assert.Empty(refused.PlateCrossings);
        Assert.Null(refused.Plan(S3RoomKit.A, Start, S3RoomKit.C, Goal));
        Assert.StartsWith($"{PlateName} ('Pressure Plate', wcid 2131): a touch takes at most 204 of her 2000 health", Assert.Single(dear).Line, StringComparison.Ordinal);

        var cheap = PlateCrossingPrice.Price([Plate], Lethe(), Her(5000), Trivial.DefaultShare);
        var log = new RecordingLogSink();
        var rig = new IndoorRig(cells, 0f, S3RoomKit.A, new Vector2(Start.X, Start.Y), heading: 0f, log: log);
        rig.Graph.PlateList = [Plate];
        rig.Graph.PlateCrossings = PlateCrossingPrice.Crossings(cheap);
        Assert.Equal([S3RoomKit.A, S3RoomKit.B, S3RoomKit.C], rig.Graph.Plan(S3RoomKit.A, Start, S3RoomKit.C, Goal)!.Cells);
        Assert.Null(rig.Graph.UncrossedPlates);

        var report = rig.Run(S3RoomKit.C, Goal, 30);

        Assert.True(rig.Runner.State == NavRunState.Arrived, rig.Runner.FailureReason + " " + report);
        Assert.Equal([PlateName], rig.Runner.PricedCrossings);
        var line = Assert.Single(log.Entries, e => e.Message.StartsWith("the plan walks over a priced pressure plate", StringComparison.Ordinal));
        Assert.Contains(line.Fields, f => f.Key == "price" && Equals(f.Value, Assert.Single(cheap).Line));
    }

    /// <summary>A plan walks over a priced plate only when no plan keeps off it: with a way round, the crossing is not taken.</summary>
    [Fact]
    public void A_crossing_is_taken_only_when_no_plan_keeps_off_the_plate()
    {
        // The ring of four rooms: the shorter way from the south-west room to the north-east one is through the north-west room, which the plate's wall fills; the other is through the south-east room.
        var cells = IndoorRoomKit.Ring();
        var (from, to) = (new Vector3(93f, 99f, 0f), new Vector3(103f, 109f, 0f));
        var inNorthWest = Plate with { Cell = IndoorRoomKit.RingNorthWest };
        var bare = new RoomGraph(cells).Plan(IndoorRoomKit.RingSouthWest, from, IndoorRoomKit.RingNorthEast, to)!;
        var walled = new RoomGraph(cells) { PlateList = [inNorthWest] }.Plan(IndoorRoomKit.RingSouthWest, from, IndoorRoomKit.RingNorthEast, to)!;
        var priced = new RoomGraph(cells) { PlateList = [inNorthWest], PlateCrossings = new Dictionary<string, string> { [PlateName] = "test price" } }.Plan(IndoorRoomKit.RingSouthWest, from, IndoorRoomKit.RingNorthEast, to)!;

        Assert.Equal([IndoorRoomKit.RingSouthWest, IndoorRoomKit.RingNorthWest, IndoorRoomKit.RingNorthEast], bare.Cells);
        Assert.Equal([IndoorRoomKit.RingSouthWest, IndoorRoomKit.RingSouthEast, IndoorRoomKit.RingNorthEast], walled.Cells);
        Assert.Equal(walled.Cells, priced.Cells); // the longer way round, not over the priced plate
        Assert.Equal(walled.Waypoints, priced.Waypoints);
    }

    /// <summary>A proof that crossed a plate names it, the ground is taken with the plates named, and a run without <c>--plate-crossing=priced</c> is refused it by name; the option is read from the arguments' last word on it.</summary>
    [Fact]
    public void A_proof_that_crossed_a_plate_needs_the_option()
    {
        var proof = JsonNode.Parse(GeneratedGrounds.ProofJson("k", "{}", [], true, true, new Dictionary<string, string>(), [], null, [PlateName]))!;
        Assert.Equal("--plate-crossing=priced", proof[PlateCrossingPrice.ProofField]!["option"]!.GetValue<string>());
        Assert.Equal(PlateName, Assert.Single(proof[PlateCrossingPrice.ProofField]!["plates"]!.AsArray())!.GetValue<string>());
        Assert.Null(JsonNode.Parse(GeneratedGrounds.ProofJson("k", "{}", [], true, true, new Dictionary<string, string>(), [], null, []))![PlateCrossingPrice.ProofField]);

        const string key = "auto-test-5457";
        var profile = GroundCatalog.ResourceText("tusker-armory.json")!.Replace("\"key\": \"tusker-armory\"", $"\"key\": \"{key}\"", StringComparison.Ordinal);
        var crossed = GeneratedGrounds.ProofJson(key, profile, [], true, true, new Dictionary<string, string>(), [], null, [PlateName]);
        Assert.Null(GeneratedGrounds.Check(key, profile, crossed, null, out var ground));
        Assert.Equal(key, ground!.Key);
        Assert.Equal([PlateName], ground.ProofPlateCrossings);
        Assert.Empty(ground.ProofRecallPlates);

        Assert.Equal(
            $"TODO(auto-ground-plate-crossing): its walk proof crosses the priced plate(s) {PlateName} under --plate-crossing=priced, which this run does not have",
            GroundSwitches.Defaults.Refusal(ground));
        Assert.Null((GroundSwitches.Defaults with { Plates = PlateCrossingMode.Priced }).Refusal(ground));

        Assert.Equal(PlateCrossingMode.Priced, GroundSwitches.Of(CommandLineArgument.ParseAll(["--plate-crossing=priced"])).Plates);
        Assert.Equal(PlateCrossingMode.Off, GroundSwitches.Of(CommandLineArgument.ParseAll(["--plate-crossing=priced", "--plate-crossing=off"])).Plates);
        Assert.Equal(PlateCrossingMode.Off, GroundSwitches.Of(CommandLineArgument.ParseAll(["--plate-crossings=priced"])).Plates);
        Assert.Equal(PlateCrossingMode.Off, GroundSwitches.Of(CommandLineArgument.ParseAll([])).Plates);
    }
}
