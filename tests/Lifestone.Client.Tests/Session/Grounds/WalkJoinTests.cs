using System.Numerics;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// Walk-only joins of two places (<see cref="AutoPlace.Join"/>, docs/session.md section 217.8, "Joins") on made-up places of Aerlinthe's shape beside the hand travel file: the edge's reading, a trip planned across it, a join
/// whose walk proof failed, the hand file's edge winning, and the hop that walks it. No dats, no SQL, no disk.
/// </summary>
public sealed class WalkJoinTests
{
    private static readonly IReadOnlyDictionary<string, string> NoKey = new Dictionary<string, string>();
    private static readonly (uint Cell, Vector3 At) BelowFoundry = (0xB4EE001A, new(92.422f, 45.823f, 47.192f));
    private static readonly (uint Cell, Vector3 At) CraterShore = (0xB6EB003C, new(179.859f, 80.599f, 25.018f));
    private static readonly (uint Cell, Vector3 At) Rim = (0xB9F0001A, new(88.75f, 44.66f, 93.68f));
    private static readonly (uint Cell, Vector3 At) FoundryArrival = (0x0116042F, new(71.28f, -114, -5.995f));

    private static string F(float v) => v.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static string Place(string key, params string[] landblocks) =>
        $$$"""{"key":"{{{key}}}","name":"{{{key}}}","landblocks":[{{{string.Join(",", landblocks.Select(l => $"\"{l}\""))}}}],"source":"test"}""";

    private static string Overlay(string key, string places, string edges = "") =>
        $$$"""{"kind":"place","key":"{{{key}}}","name":"{{{key}}}","start":{"cell":"0xBAE8001D","point":{"x":84,"y":105,"z":26} },"goals":[],"places":[{{{places}}}],"edges":[{{{edges}}}],"extends":{},"ways_home":[]}""";

    private const string FoundryPortal = """{"key":"a-foundry-portal","name":"Tenkarrdun Foundry Portal","from":"a-landing","to":"a-foundry","wcid":7488,"guid":"0x7B4EE003","cell":"0xB4EE0100","origin":{"x":171.4,"y":108.2,"z":164.8},"facing":{"w":1,"x":0,"y":0,"z":0},"dest_cell":"0x0116042F","dest_origin":{"x":71.28,"y":-114,"z":-5.995},"min_level":40,"max_level":null,"bitmask":49,"source":"test"}""";

    /// <summary>The island's three places as the quest places make them: the landing, the Foundry by its portal (which adds 0xB4EE to the landing), and the crater.</summary>
    private static GeneratedGroundFiles[] Island()
    {
        var foundry = JsonNode.Parse(Overlay("a-foundry", Place("a-foundry", "0x0116"), FoundryPortal))!.AsObject();
        foundry["extends"] = new JsonObject { ["a-landing"] = new JsonArray("0xB4EE") };
        return
        [
            Files("a-landing", JsonNode.Parse(Overlay("a-landing", Place("a-landing", "0xBAE8")))!.AsObject()),
            Files("a-foundry", foundry),
            Files("a-crater", JsonNode.Parse(Overlay("a-crater", Place("a-crater", "0xB6EB", "0xB9F0", "0xB8EB")))!.AsObject()),
        ];
    }

    private static GeneratedGroundFiles Files(string key, JsonObject overlay, bool? passed = true)
    {
        var text = overlay.ToJsonString();
        return new GeneratedGroundFiles(key, null, GeneratedGrounds.PlaceProofJson(key, text, [], passed, NoKey, []), text);
    }

    private static GeneratedGrounds.Read Read(params GeneratedGroundFiles[] files) => GeneratedGrounds.ReadFiles(files, GroundCatalog.EmbeddedKeys(), TravelRoutes.ResourceText());

    private static TravelRoutes Routes(params GeneratedGroundFiles[] files)
    {
        var read = Read(files);
        Assert.True(read.Refused.Count == 0, string.Join("; ", read.Refused.Select(r => $"{r.Key}: {r.Value}")));
        return TravelRoutes.Parse(TravelRoutes.FileName, read.TravelJson!);
    }

    private static (JsonObject Overlay, List<string> Refusals) Join(string key, (uint Cell, Vector3 At) from, (uint Cell, Vector3 At) to, TravelRoutes known, params AutoPlaceGoal[] goals)
    {
        var refusals = new List<string>();
        var overlay = AutoPlace.Join(key, key, from, new AutoPlaceGoal("the join's end", to.Cell, to.At), goals, known, new HashSet<string>(known.Places.Select(p => p.Key).Where(k => k.StartsWith("a-", StringComparison.Ordinal))), refusals);
        return (overlay, refusals);
    }

    private static TownTripVerdict Trip(TravelRoutes routes, string from, (uint Cell, Vector3 At) to, string[]? also = null) =>
        TownNetworkTrip.Judge(
            new TownTripCandidate("the goal", "the goal", 0, new ScrivenerPlace("the goal", 0, to.Cell, to.Cell, to.At)),
            new TownTripInput(from, 80, KnowsLifestoneRecall: true, HomeIsTravelStart: true) { AlsoStart = also ?? [] },
            routes,
            LeverDoors.None);

    [Fact]
    public void A_walk_edge_reads_with_no_portal_and_a_portal_s_field_on_it_is_refused()
    {
        var known = Routes(Island());
        var (overlay, refusals) = Join("join-crater-landing", CraterShore, BelowFoundry, known);
        Assert.Empty(refusals);
        var routes = Routes([.. Island(), Files("join-crater-landing", overlay)]);
        var edge = routes.Edge("join-crater-landing");
        Assert.Equal((true, 0u, 0u, "a-crater", "a-landing", BelowFoundry.Cell), (edge.Walk, edge.Wcid, edge.Guid, edge.From, edge.To, edge.DestCell));
        var portal = RungPortal.Of(edge, routes);
        Assert.Equal((true, BelowFoundry.Cell, 0xB4EEu), (portal.Walk, portal.Cell, portal.DestLandblock)); // the hop walks to the join's end

        foreach (var (field, value) in new[] { ("wcid", (JsonNode)7488), ("facing", JsonNode.Parse("""{"w":1,"x":0,"y":0,"z":0}""")!), ("kind", (JsonNode)"door") })
        {
            var bad = (JsonObject)overlay.DeepClone();
            bad["edges"]![0]![field] = value;
            Assert.Contains("does not merge", GeneratedGrounds.MergePlace(Read(Island()).TravelJson!, bad, out _), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_trip_is_planned_across_a_walk_only_join_alone_and_before_a_portal()
    {
        var known = Routes(Island());
        Assert.Equal("no-route", Trip(known, "a-crater", FoundryArrival).Refusal); // step 32 before the joins
        Assert.Equal("no-route", Trip(known, "a-landing", Rim).Refusal); // step 42

        var (toLanding, r1) = Join("join-crater-landing", CraterShore, BelowFoundry, known, new AutoPlaceGoal("the Foundry's arrival", FoundryArrival.Cell, FoundryArrival.At));
        var (toCrater, r2) = Join("join-landing-crater", BelowFoundry, Rim, known);
        Assert.Empty(r1.Concat(r2));
        Assert.Equal("the Foundry's arrival", Assert.Single(toLanding["goals"]!.AsArray())!["name"]!.GetValue<string>()); // the proof walks on through the portal
        Assert.Equal("the join's end", Assert.Single(toCrater["goals"]!.AsArray())!["name"]!.GetValue<string>());

        // The joins merge after the places they join and after the Foundry's overlay, which adds the join's 0xB4EE to the landing, whatever the keys' order.
        var routes = Routes([Files("join-crater-landing", toLanding), Files("join-landing-crater", toCrater), .. Island()]);
        var step32 = Trip(routes, "a-crater", FoundryArrival);
        Assert.True(step32.Plan is not null, step32.Why);
        Assert.Equal(["join-crater-landing", "a-foundry-portal"], step32.Plan!.Hops.Select(h => h.Key));
        Assert.Equal([true, false], step32.Plan.Hops.Select(h => h.Walk));

        var step42 = Trip(routes, "a-landing", Rim);
        Assert.True(step42.Plan is not null, step42.Why);
        Assert.Equal((Rim.Cell, 0.0), (step42.Plan!.DropCell, Math.Round(step42.Plan.DropMetres, 3)));
        Assert.Equal("join-landing-crater", Assert.Single(step42.Plan.Hops).Key);
    }

    [Fact]
    public void A_join_whose_walk_did_not_arrive_or_that_joins_nothing_makes_no_edge()
    {
        var known = Routes(Island());
        var (overlay, _) = Join("join-crater-landing", CraterShore, BelowFoundry, known);
        var read = Read([.. Island(), Files("join-crater-landing", overlay, passed: false)]);
        Assert.StartsWith("TODO(auto-ground-way-in-walk): the place's walk proof did not arrive", read.Refused["join-crater-landing"], StringComparison.Ordinal);
        var routes = TravelRoutes.Parse(TravelRoutes.FileName, read.TravelJson!);
        Assert.DoesNotContain(routes.Edges, e => e.Walk);
        Assert.Equal("no-route", Trip(routes, "a-crater", FoundryArrival).Refusal);

        // Without the places it joins, a proved join waits and is refused by name.
        Assert.Contains("'a-crater', 'a-landing', are not all taken", Read(Files("join-crater-landing", overlay)).Refused["join-crater-landing"], StringComparison.Ordinal);

        foreach (var (from, to, why) in new[]
        {
            (CraterShore, Rim, "nothing to join"), // one place
            ((0x10100010u, new Vector3(90, 90, 90)), BelowFoundry, "TODO(auto-place-join)"), // a start in no place
            (CraterShore, (0x10100010u, new Vector3(90, 90, 90)), "TODO(auto-place-join)"), // an end in no place
        })
        {
            var (none, refusals) = Join("join-x", from, to, known);
            Assert.Contains(why, Assert.Single(refusals), StringComparison.Ordinal);
            Assert.Empty(none["edges"]!.AsArray());
        }
    }

    [Fact]
    public void An_edge_of_the_hand_file_wins_over_a_join()
    {
        var hand = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);
        var network = hand.Edge("holtburg-to-network");
        var (_, refusals) = Join("join-holtburg-network", (hand.StartLifestone.Cell, hand.StartLifestone.Origin), (network.DestCell, network.DestOrigin), hand);
        Assert.Contains("(the hand file wins)", Assert.Single(refusals), StringComparison.Ordinal);

        // A join written by hand over the same two places is refused at the merge, and the hop planned is the portal.
        var forced = JsonNode.Parse(Overlay("join-holtburg-network", string.Empty, $$$"""{"key":"join-holtburg-network","kind":"walk","name":"a walk","from":"holtburg","to":"town-network","cell":"0xA9B40019","origin":{"x":84,"y":7.7,"z":94},"dest_cell":"0x{{{network.DestCell:X8}}}","dest_origin":{"x":{{{F(network.DestOrigin.X)}}},"y":{{{F(network.DestOrigin.Y)}}},"z":{{{F(network.DestOrigin.Z)}}} },"source":"test"}"""))!.AsObject();
        var read = Read(Files("join-holtburg-network", forced));
        Assert.Contains("doubles an edge of the hand file: the hand file wins", read.Refused["join-holtburg-network"], StringComparison.Ordinal);

        // Planned beside a portal into the same place, the portal comes first.
        Assert.Null(GeneratedGrounds.MergePlace(TravelRoutes.ResourceText()!, forced, out var both));
        var trip = Trip(TravelRoutes.Parse(TravelRoutes.FileName, both!), "holtburg", (network.DestCell, network.DestOrigin));
        Assert.Equal("holtburg-to-network", Assert.Single(trip.Plan!.Hops).Key);
    }

    [Fact]
    public void A_walk_alone_from_a_hand_place_is_a_place_of_the_goals_and_a_join_to_it()
    {
        var hand = TravelRoutes.Parse(TravelRoutes.FileName, TravelRoutes.ResourceText()!);
        var start = (hand.StartLifestone.Cell, hand.StartLifestone.Origin);
        var goal = new AutoPlaceGoal("the goal", 0xA9B60010, new(90, 90, 90));
        var route = AutoGround.WayTo([], start.Cell, start.Origin, goal.Cell, goal.Point, goal.Name, 80, new HashSet<string>(), known: hand);
        var refusals = new List<string>();
        var overlay = AutoPlace.Overlay("a-field", "a field", route, [goal], start, hand, new HashSet<string>(), refusals);
        Assert.Empty(refusals);
        Assert.Equal(["0xA9B6"], Assert.Single(overlay["places"]!.AsArray())!["landblocks"]!.AsArray().Select(l => l!.GetValue<string>()));
        var join = Assert.Single(overlay["edges"]!.AsArray())!;
        Assert.Equal(("walk", "holtburg", "a-field"), (join["kind"]!.GetValue<string>(), join["from"]!.GetValue<string>(), join["to"]!.GetValue<string>()));

        var routes = Routes(Files("a-field", overlay));
        var trip = Trip(routes, "holtburg", (goal.Cell, goal.Point));
        Assert.True(trip.Plan is not null, trip.Why);
        Assert.True(Assert.Single(trip.Plan!.Hops).Walk);
    }

    [Fact]
    public void The_hop_of_a_join_walks_to_its_end_and_sends_no_use()
    {
        var rig = new RungRig(80);
        var join = new RungPortal("join-test", "the walk north", 0, 0, 0xA9B50010, new Vector3(60, 60, 90), 0xA9B5, null, null, [0xA9B4], Walk: true);
        var (leg, status) = rig.RunHop(new PortalHopLeg(rig.ContextWithBody(GroundCatalog.Get("tusker-barracks")), join, "the test's trip"));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(0xA9B5u, rig.Landblock);
        Assert.Single(rig.Travel.Requests, r => r.Destination.Name == "join-test-walk");
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("use:", StringComparison.Ordinal));
        Assert.Single(rig.Lines("hop join-test: check after: in cell 0xA9B5"));
        Assert.True(leg.Outcome.WalkMetres > 0);

        // A walk that ends outside the join's place fails by name.
        var off = new RungRig(80);
        var (wrong, failed) = off.RunHop(new PortalHopLeg(off.ContextWithBody(GroundCatalog.Get("tusker-barracks")), join with { DestLandblock = 0xA9B6 }, "the test's trip"));
        Assert.Equal(ScenarioStatus.Failed, failed);
        Assert.Contains("join-test:walk-off", wrong.FailureName, StringComparison.Ordinal);
    }
}
