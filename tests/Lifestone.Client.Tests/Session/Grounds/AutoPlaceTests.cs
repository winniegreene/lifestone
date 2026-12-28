using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The quest places (<see cref="AutoPlace"/>, docs/session.md section 217.8) on made-up portals beside the hand travel file: the way's search, the overlay, its proof and its merge. No dats, no SQL, no disk.
/// </summary>
public sealed class AutoPlaceTests
{
    private const string Key = "temple-test";
    private const uint Goal = 0x5D48016B;
    private static readonly Vector3 GoalAt = new(42.1f, 4.5f, 18f);
    private static readonly IReadOnlyDictionary<string, string> NoKey = new Dictionary<string, string>();
    private static readonly TravelRoutes Hand = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);

    private static MapPortal P(uint guid, string name, uint cell, Vector3 at, uint dest, Vector3 destAt) => new(guid, guid, name, cell, at, dest, destAt, null, null, null) { Facing = Quaternion.Identity };

    /// <summary>Holtburg's portal to the Town Network as the hand file holds it, and a made-up Network portal to the temple's landblock.</summary>
    private static MapPortal[] World()
    {
        var first = Hand.Edge("holtburg-to-network");
        return
        [
            P(first.Guid, first.Name, first.Cell, first.Origin, first.DestCell, first.DestOrigin),
            P(0x70070099, "Portal to the Temple", 0x00070180, new(75, -60, 0), 0x5D480020, new(40, 10, 20)),
        ];
    }

    private static (JsonObject Overlay, List<string> Refusals) Make(string key, uint goal, Vector3 at, MapPortal[]? world = null, (uint, Vector3)? from = null, TravelRoutes? known = null, IReadOnlySet<string>? generated = null)
    {
        var start = from ?? (Hand.StartLifestone.Cell, Hand.StartLifestone.Origin);
        var route = AutoGround.WayTo(world ?? World(), start.Item1, start.Item2, goal, at, "the goal", 80, new HashSet<string>(), known: known ?? Hand);
        var refusals = new List<string>();
        return (AutoPlace.Overlay(key, "a place", route, [new("the goal", goal, at)], start, known ?? Hand, generated ?? new HashSet<string>(), refusals), refusals);
    }

    private static GeneratedGroundFiles Files(string key, JsonObject overlay, bool? passed = true, string? proofFor = null)
    {
        var text = overlay.ToJsonString();
        return new GeneratedGroundFiles(key, null, GeneratedGrounds.PlaceProofJson(key, proofFor ?? text, [], passed, NoKey, []), text);
    }

    private static GeneratedGrounds.Read Read(params GeneratedGroundFiles[] files) => GeneratedGrounds.ReadFiles(files, GroundCatalog.EmbeddedKeys(), TravelRoutes.ResourceText());

    [Fact]
    public void Reloading_a_proved_quest_place_adds_travel_only_and_a_failed_update_preserves_the_route()
    {
        var library = new GroundLibrary([]);
        var (overlay, _) = Make(Key, Goal, GoalAt);
        var change = library.Prepare([Files(Key, overlay)])!;
        Assert.True(library.Publish(change));
        var current = library.Active;
        Assert.Equal(Key, TownNetworkTrip.PlaceKeyOf(Goal >> 16, current.Routes));
        Assert.DoesNotContain(Key, current.Keys);
        Assert.Throws<InvalidDataException>(() => library.Prepare([Files(Key, overlay, passed: false)]));
        Assert.Same(current, library.Active);
    }

    [Fact]
    public void A_place_is_made_from_the_way_and_its_landblock_is_a_travel_place_a_trip_reaches()
    {
        var (overlay, refusals) = Make(Key, Goal, GoalAt);
        Assert.Empty(refusals);
        Assert.Equal(AutoPlace.Kind, overlay["kind"]!.GetValue<string>());
        var place = Assert.Single(overlay["places"]!.AsArray())!;
        Assert.Equal((Key, "0x5D48"), (place["key"]!.GetValue<string>(), Assert.Single(place["landblocks"]!.AsArray())!.GetValue<string>()));
        var edge = Assert.Single(overlay["edges"]!.AsArray())!; // Holtburg's portal is the hand file's own edge
        Assert.Equal(("town-network", Key), (edge["from"]!.GetValue<string>(), edge["to"]!.GetValue<string>()));

        var read = Read(Files(Key, overlay));
        Assert.Empty(read.Refused);
        Assert.Equal([Key], read.Places);
        var merged = TravelRoutes.Parse(TravelRoutes.FileName, read.TravelJson!);
        Assert.Equal(Key, TownNetworkTrip.PlaceKeyOf(Goal >> 16, merged));
        var trip = TownNetworkTrip.Judge(new TownTripCandidate("a place", "the goal", 0, new ScrivenerPlace("a place", 0, Goal, Goal, GoalAt)), new TownTripInput("holtburg", 80, true, true), merged, LeverDoors.None);
        Assert.True(trip.Plan is not null, trip.Why);
        Assert.Equal(["holtburg-to-network", edge["key"]!.GetValue<string>()], trip.Plan!.Hops.Select(h => h.Key));
    }

    /// <summary>The hand travel file with a made-up temple place merged in, for the downgrade quests' test.</summary>
    internal static TravelRoutes TempleRoutes()
    {
        var (overlay, _) = Make(Key, Goal, GoalAt);
        return TravelRoutes.Parse(TravelRoutes.FileName, Read(Files(Key, overlay)).TravelJson!);
    }

    /// <summary>A travel file missing the Guardian's landblock, for the no-route refusal.</summary>
    internal static TravelRoutes WithoutGuardian()
    {
        var json = JsonNode.Parse(TravelRoutes.ResourceText()!)!;
        var guardian = json["places"]!.AsArray().Single(p => p!["key"]!.GetValue<string>() == "temple-guardian")!;
        guardian["landblocks"] = new JsonArray("0x81E9");
        return TravelRoutes.Parse(TravelRoutes.FileName, json.ToJsonString());
    }

    [Fact]
    public void A_place_only_entry_is_never_a_hunting_ground()
    {
        // Even an overlay that carries a ground's routes under its key gives none: a place merges places and edges alone, and the catalog gets no profile.
        var (overlay, _) = Make(Key, Goal, GoalAt);
        overlay["grounds"] = new JsonObject { [Key] = JsonNode.Parse(TravelRoutes.ResourceText()!)!["grounds"]!["tusker-armory"]!.DeepClone() };
        var read = Read(Files(Key, overlay));
        Assert.Empty(read.Grounds);
        Assert.Equal([Key], read.Places);
        var merged = TravelRoutes.Parse(TravelRoutes.FileName, read.TravelJson!);
        Assert.Empty(merged.RoutesFor(Key));
        Assert.DoesNotContain(Key, merged.GroundKeys);
        Assert.Equal($"unknown: {Key} has no ground profile", RungOwner.NoProfileRefusal(Key, read.Refused));
    }

    [Fact]
    public void A_place_is_refused_by_name_without_a_proof_with_a_walk_not_passed_or_for_another_text()
    {
        var (overlay, _) = Make(Key, Goal, GoalAt);
        var text = overlay.ToJsonString();
        Assert.StartsWith("TODO(auto-ground-way-in-walk): no proof", Read(new GeneratedGroundFiles(Key, null, null, text)).Refused[Key], StringComparison.Ordinal);
        Assert.StartsWith("TODO(auto-ground-way-in-walk): the place's walk proof did not arrive", Read(Files(Key, overlay, passed: false)).Refused[Key], StringComparison.Ordinal);
        Assert.Contains("not the one its proof was made for", Read(Files(Key, overlay, proofFor: "{}")).Refused[Key], StringComparison.Ordinal);
        Assert.Contains("not a place's", Read(new GeneratedGroundFiles(Key, null, GeneratedGrounds.ProofJson(Key, text, [], true, true, NoKey, []), text)).Refused[Key], StringComparison.Ordinal);
        var none = Read(new GeneratedGroundFiles(Key, null, null, text));
        Assert.Null(none.TravelJson);
        Assert.Empty(none.Places);
    }

    [Fact]
    public void A_hand_place_wins()
    {
        // A goal in a landblock the hand file holds is nothing to make; a place under a hand key adds nothing; an overlay that extends a hand place is refused.
        var (inHoltburg, why) = Make(Key, 0xA9B40150, new(80, 10, 94));
        Assert.Contains("the hand file wins", Assert.Single(why), StringComparison.Ordinal);
        Assert.Empty(inHoltburg["places"]!.AsArray());

        var (overlay, _) = Make(Key, Goal, GoalAt);
        overlay["places"]![0]!["key"] = "holtburg";
        overlay["edges"]![0]!["to"] = "holtburg";
        var merged = TravelRoutes.Parse(TravelRoutes.FileName, Read(Files(Key, overlay)).TravelJson ?? TravelRoutes.ResourceText()!);
        Assert.Equal(["0xA9B4", "0xABB1", "0xAAB1", "0xA7B3"], merged.PlaceOf("holtburg")!.Landblocks.Select(l => $"0x{l:X4}"));
        Assert.Null(TownNetworkTrip.PlaceKeyOf(Goal >> 16, merged));

        var (extending, _) = Make(Key, Goal, GoalAt);
        extending["extends"] = new JsonObject { ["holtburg"] = new JsonArray("0x5D48") };
        Assert.Contains("a place of the hand file: the hand file wins", Read(Files(Key, extending)).Refused[Key], StringComparison.Ordinal);
    }

    [Fact]
    public void A_place_made_from_a_generated_place_extends_it_and_merges_after_it_whatever_the_keys_order()
    {
        // The first place: the landing on an island no portal of the world reaches, a walk alone from its own start. The second starts there and walks to a portal on the next landblock: the first place is extended by it.
        var landing = (0xBAE8001Du, new Vector3(84, 105, 26));
        var (first, r1) = Make("z-landing", 0xBAE80030, new(90, 120, 26), world: [], from: landing);
        Assert.Empty(r1);
        var firstFiles = Files("z-landing", first);
        var known = TravelRoutes.Parse(TravelRoutes.FileName, Read(firstFiles).TravelJson!);
        MapPortal[] island = [P(0x7B4EE003, "Foundry Portal", 0xB4EE0010, new(171.4f, 108.2f, 164.8f), 0x0116042F, new(71.3f, -114, -6))];
        var (second, r2) = Make("a-foundry", 0x0116042F, new(71.3f, -114, -6), world: island, from: landing, known: known, generated: new HashSet<string> { "z-landing" });
        Assert.True(r2.Count == 0, string.Join("; ", r2));
        Assert.Equal(["0xB4EE"], second["extends"]!["z-landing"]!.AsArray().Select(l => l!.GetValue<string>()));

        var read = Read(firstFiles, Files("a-foundry", second));
        Assert.Empty(read.Refused);
        Assert.Equal(["z-landing", "a-foundry"], read.Places);
        var merged = TravelRoutes.Parse(TravelRoutes.FileName, read.TravelJson!);
        Assert.Equal(("z-landing", "z-landing", "a-foundry"), (TownNetworkTrip.PlaceKeyOf(0xBAE8, merged), TownNetworkTrip.PlaceKeyOf(0xB4EE, merged), TownNetworkTrip.PlaceKeyOf(0x0116, merged)));

        // Without the place it extends, the second waits and is refused by name.
        Assert.Contains("which no place taken holds", Read(Files("a-foundry", second)).Refused["a-foundry"], StringComparison.Ordinal);
    }

    [Fact]
    public void A_way_not_found_and_a_portal_inside_the_place_are_refused_by_name()
    {
        // A walk with no portal from a hand place is a place and a join (WalkJoinTests); a goal no chain reaches is refused.
        var (_, far) = Make(Key, 0x10100010, new(90, 90, 90), world: []);
        Assert.StartsWith("TODO(auto-ground-way-in): no chain of portals", Assert.Single(far), StringComparison.Ordinal);
        Assert.Contains("0x10100010 (the goal)", far[0], StringComparison.Ordinal);

        // A portal inside the place's own landblock (the Temple of Forgetfulness's Inner Sanctum): a trip plans no hop inside a place, so the way is refused.
        var drop = (0x5D48017Fu, new Vector3(50, -120, 18));
        var inner = new AutoRoute(
        [
            new AutoHop(drop.Item1, P(0x75D483EC, "Inner Sanctum", 0x5D480100, new(-3.6f, -53.6f, 18), 0x5D480183, new(60.8f, -20.2f, 18)), 87.2),
            new AutoHop(0x5D480183, new MapPortal(AutoGround.PlaceGoal, 0, "the goal", Goal, GoalAt, AutoGround.PlaceGoal, GoalAt, null, null, null), 15.7),
        ], null, []);
        var refusals = new List<string>();
        AutoPlace.Overlay(Key, "a place", inner, [new("the goal", Goal, GoalAt)], drop, Hand, new HashSet<string>(), refusals);
        Assert.StartsWith("TODO(auto-place-inner-portal)", Assert.Single(refusals), StringComparison.Ordinal);
    }
}
