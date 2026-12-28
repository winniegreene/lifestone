using System.Text.Json;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Quests;

/// <summary>A quest's own places and portals, merged into the routes of the roles that are given the quest (<see cref="QuestPlaces"/>, docs/session.md section 217.8).</summary>
public sealed class QuestPlacesTests
{
    private const string Travel = """
        {"places":[{"key":"town","name":"Town","landblocks":["0x1111","0x1112"]},{"key":"far","name":"Far","landblocks":["0x3333"]}],
         "edges":[{"key":"out","from":"town","to":"far","guid":"0x70000001"}],"ways_home":[]}
        """;

    [Fact]
    public void A_place_of_the_quest_whose_first_landblock_is_known_widens_that_place_and_its_portals_are_joined_to_it()
    {
        var merged = Merge("""
            {"places":[{"key":"outskirts","name":"Outskirts","landblocks":["0x1112","0x2222","0x3333"]},{"key":"cave","name":"Cave","landblocks":["0x4444"]}],
             "edges":[{"key":"in","from":"outskirts","to":"cave","guid":"0x70000002"},{"key":"back","from":"cave","to":"outskirts","guid":"0x70000003"},{"key":"over","from":"cave","to":"far","kind":"walk"}]}
            """);

        Assert.Equal(["town: 0x1111 0x1112 0x2222 0x3333", "far: 0x3333", "cave: 0x4444"], Places(merged));
        Assert.Equal(["out: town > far", "in: town > cave", "back: cave > town", "over: cave > far"], Edges(merged));
    }

    [Fact]
    public void A_portal_the_routes_hold_already_is_not_added_again()
    {
        var merged = Merge("""{"places":[{"key":"cave","name":"Cave","landblocks":["0x4444"]}],"edges":[{"key":"again","from":"cave","to":"far","guid":"0X70000001"}]}""");

        Assert.Equal(["out: town > far"], Edges(merged));
    }

    [Fact]
    public void Anything_but_places_and_portals_is_refused_by_name()
    {
        var refused = Assert.Throws<TravelRoutesException>(() => Merge("""{"places":[],"ways_home":[]}"""));

        Assert.Equal("travel routes a-quest $.travel.ways_home: is no field of a quest's travel (places, edges)", refused.Message);
    }

    [Fact]
    public void A_role_whose_quests_bring_no_places_has_the_travel_file_itself()
    {
        Assert.Same(TravelRoutes.Default, TravelRoutes.For(CharacterRole.WarMage));
    }

    private static JsonElement Merge(string overlay) => JsonDocument.Parse(QuestPlaces.Merge(Travel, "a-quest", overlay)).RootElement;

    private static IEnumerable<string> Places(JsonElement travel) =>
        travel.GetProperty("places").EnumerateArray().Select(p => $"{p.GetProperty("key").GetString()}: {string.Join(' ', p.GetProperty("landblocks").EnumerateArray().Select(b => b.GetString()))}");

    private static IEnumerable<string> Edges(JsonElement travel) =>
        travel.GetProperty("edges").EnumerateArray().Select(e => $"{e.GetProperty("key").GetString()}: {e.GetProperty("from").GetString()} > {e.GetProperty("to").GetString()}");
}
