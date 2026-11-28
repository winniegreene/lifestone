using System.Globalization;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The Lady Aerfalle quest's go steps over the quest places as a run reads them (docs/session.md section 218, "One route"; 217.8): for each go step whose place is another travel place than where the step before left her, the Town
/// Network trip the station would plan (<see cref="TownNetworkTrip.Choose"/>, the station's own candidate). Every trip is written; a step with no trip must be one the file names a TODO for. A tool: <c>Tier=Tool</c>, skipped without
/// <c>LIFESTONE_PLACES_DIR</c> (the folder of the places, <c>cache\auto-ground\places</c>).
/// </summary>
public sealed class LadyAerfalleTripsToolTests(ITestOutputHelper output)
{
    [Fact]
    [Trait("Tier", "Tool")]
    public void Every_go_step_to_another_place_has_a_trip_or_names_why_not()
    {
        if (Environment.GetEnvironmentVariable("LIFESTONE_PLACES_DIR") is not { Length: > 0 } root)
        {
            output.WriteLine("LIFESTONE_PLACES_DIR is not set: skipped");
            return;
        }

        if (Environment.GetEnvironmentVariable("LIFESTONE_LAND_GRAPH") is { Length: > 0 } graph && Lifestone.Client.Movement.Wayfinding.LandGraph.Routes is null)
        {
            using var file = File.OpenRead(graph);
            Lifestone.Client.Movement.Wayfinding.LandGraph.Supply(Lifestone.Client.Movement.Wayfinding.LandGraph.Load(graph, file)); // the places proved with the land graph are taken only by a run that has it (217.8)
        }

        var (routes, _, _, refused) = AutoPlaceFiles.Known(root, except: null);
        foreach (var (key, why) in refused)
        {
            output.WriteLine($"refused place {key}: {why}");
        }

        var quest = QuestCatalog.Get("lady-aerfalle-easy");
        var here = quest.Start.Cell;
        var missing = new List<string>();
        foreach (var step in quest.Steps)
        {
            if (step.Kind == QuestStepKind.Go && step.Place is { } place)
            {
                var from = TownNetworkTrip.PlaceKeyOf(here >> 16, routes);
                var to = TownNetworkTrip.PlaceKeyOf(place.Cell >> 16, routes);
                if ((here >> 16) != (place.Cell >> 16) && (from is null || from != to))
                {
                    var input = new TownTripInput(from, 80, KnowsLifestoneRecall: true, HomeIsTravelStart: true) { AlsoStart = [.. routes.PlacesAt((ushort)(here >> 16)).Select(p => p.Key).Where(k => k != from)] };
                    var choice = TownNetworkTrip.Choose([QuestRun.TripCandidate(quest, step, place, routes)], input, routes, LeverDoors.None);
                    var line = string.Create(CultureInfo.InvariantCulture, $"step {step.Index} ({step.What}): 0x{here:X8} ({from ?? "no place"}) -> {place} ({to ?? "no place"}): {choice.Why}");
                    output.WriteLine(line);
                    if (choice.Chosen is null && step.Todo is null)
                    {
                        missing.Add(line);
                    }
                }
            }

            here = step.Place?.Cell ?? here;
        }

        Assert.True(missing.Count == 0, string.Join('\n', missing));
    }
}

/// <summary>
/// A trip from a landblock two quest places list (docs/session.md section 217.8): the places tenkarrdun-foundry and aerlinthe-reservoir both take 0xB4EE, and the first in the file answers <see cref="TravelRoutes.PlaceAt"/>; the edge
/// that leaves from the other is found too (<see cref="TownTripInput.AlsoStart"/>).
/// </summary>
public sealed class SharedLandblockTripTests
{
    private const string Landing = """{"kind":"place","key":"a-landing","name":"a-landing","start":{"cell":"0xBAE8001D","point":{"x":84,"y":105,"z":26}},"goals":[],"places":[{"key":"a-landing","name":"a-landing","landblocks":["0xBAE8","0xB4EE"],"source":"test"}],"edges":[],"extends":{},"ways_home":[],"where":"a-landing"}""";

    private const string Reservoir = """{"kind":"place","key":"a-reservoir","name":"a-reservoir","start":{"cell":"0xB4EE001A","point":{"x":92.422,"y":45.823,"z":47.192}},"goals":[],"places":[{"key":"a-b4ee-b5ea","name":"a-b4ee-b5ea","landblocks":["0xB4EE","0xB5EA"],"source":"test"},{"key":"a-reservoir","name":"a-reservoir","landblocks":["0x02EE"],"source":"test"}],"edges":[{"key":"a-reservoir-portal","name":"Aerlinthe Reservoir Portal","from":"a-b4ee-b5ea","to":"a-reservoir","wcid":7289,"guid":"0x7B5EA00A","cell":"0xB5EA0102","origin":{"x":131.879,"y":67.007,"z":34.8},"facing":{"w":1,"x":0,"y":0,"z":0},"dest_cell":"0x02EE03D2","dest_origin":{"x":80,"y":-110,"z":6},"min_level":40,"max_level":null,"bitmask":49,"source":"test"}],"extends":{},"ways_home":[],"where":"a-reservoir"}""";

    [Fact]
    public void A_trip_from_a_landblock_two_places_list_takes_the_edge_of_either()
    {
        var text = Lifestone.Client.Session.Travel.TravelRoutes.ResourceText()!;
        foreach (var overlay in new[] { Landing, Reservoir })
        {
            Assert.Null(Lifestone.Client.Session.Grounds.GeneratedGrounds.MergePlace(text, System.Text.Json.Nodes.JsonNode.Parse(overlay)!.AsObject(), out var merged));
            text = merged!;
        }

        var routes = Lifestone.Client.Session.Travel.TravelRoutes.Parse(Lifestone.Client.Session.Travel.TravelRoutes.FileName, text);
        Assert.Equal("a-landing", routes.PlaceAt(0xB4EE)!.Key); // the first listing answers
        var place = new QuestPlace(0x02EE03D2, new System.Numerics.Vector3(80, -110, 6), "the Reservoir's arrival");
        var candidate = new TownTripCandidate("a-reservoir", "the Reservoir's arrival", 0, new Lifestone.Client.Session.Grounds.ScrivenerPlace("a-reservoir", 0, place.Cell, place.Cell, place.Point!.Value));
        var alone = new TownTripInput("a-landing", 80, KnowsLifestoneRecall: true, HomeIsTravelStart: true);

        Assert.Equal("no-route", TownNetworkTrip.Judge(candidate, alone, routes, LeverDoors.None).Refusal);
        var both = alone with { AlsoStart = [.. routes.PlacesAt(0xB4EE).Select(p => p.Key).Where(k => k != "a-landing")] };
        Assert.Equal(["a-b4ee-b5ea"], both.AlsoStart);
        Assert.Equal("a-reservoir-portal", Assert.Single(TownNetworkTrip.Judge(candidate, both, routes, LeverDoors.None).Plan!.Hops).Key);
    }
}
