using System.Text.Json.Nodes;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The reply to "send her to this place" (<see cref="RouteReply"/>): route, odds at three levels, what is not proved or not known, tries. Made-up files beside an embedded hand profile; no dats, no SQL.</summary>
public sealed class RouteReplyTests
{
    private const string Key = "tusker-armory";

    private static string Profile => GroundCatalog.ResourceText(Key + ".json")!;

    private static TravelEdge Known => TravelRoutes.Default.Edges.First();

    private static string Travel => $$"""
        { "places": [], "edges": [ { "key": "auto-new-edge", "name": "A New Portal" } ],
          "grounds": { "{{Key}}": { "routes": [ { "key": "auto-way-in", "start": "holtburg",
            "steps": [ { "edge": "{{Known.Key}}", "walk_m": 80 }, { "edge": "auto-new-edge", "walk_m": 26.2 } ],
            "run": { "to": { "name": "The Entry" }, "metres": 737.3 }, "note": "generated" } ] } } }
        """;

    private const string Proof = """{ "key": "k", "refusals": [], "walk_passed": true, "way_in_passed": true }""";

    private const string Odds = """
        { "meaning": "A percent is her chance of dying in one fight.",
          "as_generated": { "way_in_risks": [], "tour_risks": [] },
          "levels": {
            "60": { "sheet": { "run": "r60", "sheet_level": 60, "finished_utc": "2026-11-27T16:12:53Z" },
                    "way_in": [ { "walk": "a to b", "danger": true, "line": "the fight against 11478x3 kills her 88.0 % of the time" }, { "walk": "b to c", "danger": false, "line": "clear" } ],
                    "spot": { "hold_spot": "0x5A43012E: she survives the packs she meets there", "tour_cells": 9, "tour_cells_cut": 4 } },
            "80": { "sheet": { "run": "r80", "sheet_level": 80, "finished_utc": "2026-11-27T15:17:54Z" }, "way_in": [], "spot": { "hold_spot": "none", "tour_cells": 9, "tour_cells_cut": 1 } },
            "100": { "not_known": "no dungeon-fit run holds Her's numbers at a level-100 sheet", "command": "pwsh -File tools\\dungeon-fit.ps1 -Her Her -Level 100" } },
          "way_out": "not known yet: TODO(route-exit-odds): nothing rates it" }
        """;

    [Fact]
    public void The_reply_gives_the_route_the_odds_at_three_levels_and_what_is_not_known_and_never_refuses_for_risk()
    {
        var reply = RouteReply.Compose(new RouteReply.GroundTexts(Key, Profile, Travel, Proof, Odds));

        Assert.True(reply["gets_through"]!.GetValue<bool>());
        Assert.Empty(reply["cannot_get_through"]!.AsArray());
        var steps = reply["route"]!["steps"]!.AsArray().Select(s => s!.GetValue<string>()).ToArray();
        Assert.Equal([$"1. walk 80 m, then take '{Known.Name}'", "2. walk 26.2 m, then take 'A New Portal'", "3. walk 737.3 m to 'The Entry' and take it: that is the dungeon's entry"], steps);

        // The danger is a line of the 60 column, and the route still goes.
        var levels = reply["odds"]!["levels"]!.AsObject();
        Assert.Equal(["60", "80", "100"], levels.Select(l => l.Key));
        Assert.Contains("88.0 %", levels["60"]!["way_in"]![0]!["line"]!.GetValue<string>(), StringComparison.Ordinal);

        // Level 100 and the way out are not known, each with what answers it.
        var notKnown = reply["not_known_yet"]!.AsArray().Select(n => n!.AsObject()).ToArray();
        Assert.Contains(notKnown, n => n["what"]!.GetValue<string>().Contains("level 100", StringComparison.Ordinal) && n["command"]!.GetValue<string>().Contains("dungeon-fit.ps1", StringComparison.Ordinal));
        Assert.Contains(notKnown, n => n["what"]!.GetValue<string>().Contains("on the way out", StringComparison.Ordinal));

        Assert.Equal("Tries 1: a death uses one of the order's tries and ends this order; add tries N (1 to 10) to go on after a death.", reply["tries"]!.GetValue<string>());
        var text = reply["text"]!.GetValue<string>();
        Assert.Contains("Her odds of dying (shown, never a gate): A percent is her chance of dying in one fight.", text, StringComparison.Ordinal);
        Assert.Contains("way in, a to b: the fight against 11478x3 kills her 88.0 % of the time", text, StringComparison.Ordinal);
        Assert.Contains("spot: hold spot 0x5A43012E: she survives the packs she meets there; 4 of 9 tour cell(s) are cut", text, StringComparison.Ordinal);
        Assert.Contains("Nothing has been sent.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_fact_she_cannot_get_past_keeps_the_place_out_and_a_walk_proof_not_run_is_not_proved_yet()
    {
        const string proof = """{ "refusals": [ "TODO(auto-ground-no-target): no target slot stands", "TODO(auto-ground-way-in-walk): the way in's walk proof has not run", "TODO(auto-ground-body-run): the dungeon's walk proof has not run" ] }""";
        var reply = RouteReply.Compose(new RouteReply.GroundTexts(Key, Profile, Travel, proof, Odds));

        Assert.False(reply["gets_through"]!.GetValue<bool>());
        Assert.Equal("TODO(auto-ground-no-target): no target slot stands", Assert.Single(reply["cannot_get_through"]!.AsArray())!.GetValue<string>());
        Assert.Equal(2, reply["not_proved_yet"]!.AsArray().Count);
        Assert.Contains("She cannot get through it, so it is out of the folder:", reply["text"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_ground_with_no_odds_file_says_so_and_names_the_command_and_the_tries_follow_the_order()
    {
        var reply = RouteReply.Compose(new RouteReply.GroundTexts(Key, Profile, null, null, null), tries: 3);

        var what = reply["not_known_yet"]!.AsArray().Single()!.AsObject();
        Assert.Contains("no odds file", what["what"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("grounds-ready.ps1", what["command"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("the ground has no proof file", reply["not_proved_yet"]![0]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("the ground has no travel overlay", reply["route"]!["note"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("Tries 3: a death uses one of the order's tries and the order sends her back while tries are left.", reply["tries"]!.GetValue<string>());
    }

    [Fact]
    public void A_profile_that_does_not_load_is_a_fact_she_cannot_get_past_by_name()
    {
        var reply = RouteReply.Compose(new RouteReply.GroundTexts("auto-made-up", """{ "key": "auto-made-up", "name": "Made Up" }""", null, null, null));
        Assert.False(reply["gets_through"]!.GetValue<bool>());
        Assert.StartsWith("the profile does not load:", Assert.Single(reply["cannot_get_through"]!.AsArray())!.GetValue<string>(), StringComparison.Ordinal);
    }
}
