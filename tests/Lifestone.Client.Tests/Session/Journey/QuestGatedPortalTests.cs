using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The Blackmire Temple portal asks a quest (docs/session.md section 78): live sprint m6r5, 2026-12-06 18:09:29 UTC, the villa's writ run to the Minor Stinging Stone walked through the Town Network and the Facility Hub, and ACE
/// refused the portal's Use with WeenieError 0x0474 at 18:10:20, two Uses, 61 s of walking. The travel file now carries the portal's QuestRestriction (weenie 42151, PropertyString 37 <c>fachubblackmireportal_flag</c>), the trip
/// rule refuses a quest-gated hop she is not known to hold, and the quest station asks the server's registry before any walk.
/// </summary>
public sealed class QuestGatedPortalTests
{
    private const string Key = "minor-stinging-stone";
    private const string Edge = "facility-hub-to-blackmire";
    private const string Flag = "fachubblackmireportal_flag";

    /// <summary>Her level in the live sprint at 18:09:29 UTC, past the portal's MinLevel 45 (PropertyInt 86 of weenie 42151): the level gate passes, so only the quest refuses.</summary>
    private const int Level = 51;

    private static TownTripCandidate Stone(TravelRoutes routes)
    {
        var quest = QuestCatalog.Get(Key);
        var go = quest.Steps.Last(s => s.Kind == QuestStepKind.Go);
        return QuestRun.TripCandidate(quest, go, go.Place!, routes);
    }

    /// <summary>The fetch with the Warden's two steps left out (the go to the stone and the pick-up): the station's own check before the trip, as a file without the flag's steps meets it.</summary>
    private static Quest StoneOnly()
    {
        var quest = QuestCatalog.Get(Key);
        var talk = quest.Steps.Single(s => s.Kind == QuestStepKind.Talk).Index;
        return quest with { Steps = [.. quest.Steps.Skip(talk + 1).Select((s, i) => s with { Index = i })] };
    }

    /// <summary>The fetch asks the Warden for the portal's quest before the go through it: the go to him and the talk come first, and the talk's stamp is the portal's quest.</summary>
    [Fact]
    public void The_stinging_fetch_asks_the_warden_for_the_portals_quest_before_the_go_through_it()
    {
        var quest = QuestCatalog.Get(Key);
        var talk = quest.Steps.Single(s => s.Kind == QuestStepKind.Talk);
        var stone = quest.Steps.Last(s => s.Kind == QuestStepKind.Go);
        Assert.True(talk.Index < stone.Index);
        Assert.Equal(Flag, talk.Expect.Stamp);
        var toWarden = quest.Steps[0];
        var trip = TownNetworkTrip.Judge(QuestRun.TripCandidate(quest, toWarden, toWarden.Place!, TravelRoutes.Default), new TownTripInput("holtburg", Level, KnowsLifestoneRecall: true, HomeIsTravelStart: true), TravelRoutes.Default, LeverDoors.Default);
        Assert.Equal("holtburg-to-network,network-to-facility-hub", trip.Plan?.HopKeys); // the Warden stands in the hub: no quest asked on the way to him
    }

    [Fact]
    public void The_trip_to_the_stinging_stone_is_refused_at_the_Blackmire_Temple_portal_unless_she_is_known_to_hold_its_quest()
    {
        var routes = TravelRoutes.Default;
        var input = new TownTripInput("holtburg", Level, KnowsLifestoneRecall: true, HomeIsTravelStart: true);

        var refused = TownNetworkTrip.Judge(Stone(routes), input, routes, LeverDoors.Default);

        Assert.Null(refused.Plan); // before: admitted, hops holtburg-to-network,network-to-facility-hub,facility-hub-to-blackmire
        Assert.Equal(TownNetworkTrip.QuestGatePrefix + Edge, refused.Refusal);
        Assert.Contains("holds the quest " + Flag, refused.Why, StringComparison.Ordinal);
        var gate = TownNetworkTrip.QuestGate(refused, routes);
        Assert.Equal((Edge, Flag), (gate?.Edge.Key, gate?.Quest));

        var held = input with { QuestsHeld = new HashSet<string>([Flag], StringComparer.Ordinal) };
        Assert.NotEqual(input, held);
        var admitted = TownNetworkTrip.Judge(Stone(routes), held, routes, LeverDoors.Default);
        Assert.Equal("holtburg-to-network,network-to-facility-hub,facility-hub-to-blackmire", admitted.Plan?.HopKeys);
        Assert.Null(TownNetworkTrip.QuestGate(admitted, routes));
    }

    /// <summary>
    /// Of the travel file's portals only the Blackmire Temple asks a quest (<c>TravelRoutesSqlTests</c> checks each row), and no ground route or way home steps through it: <see cref="TravelRoutes.FirstAdmitted"/> and
    /// <see cref="TravelRoutes.WayHomeFrom"/> read levels, not quests, so a gated portal on one of them would be walked to.
    /// </summary>
    [Fact]
    public void Only_Blackmire_and_the_Waterfall_require_quests_and_only_Food_Storage_uses_the_Waterfall()
    {
        var routes = TravelRoutes.Default;
        const string waterfall = "island-to-waterfall";
        Assert.Equal([waterfall, Edge], routes.Edges.Where(e => e.QuestRestriction is not null).Select(e => e.Key));
        Assert.Equal("KingOolutangaEnter", routes.Edge(waterfall).QuestRestriction);
        Assert.Equal(Flag, RungPortal.Of(routes.Edge(Edge), routes).QuestRestriction);
        foreach (var ground in routes.GroundKeys)
        {
            foreach (var route in routes.RoutesFor(ground))
            {
                var gated = route.Steps.Where(s => s.Edge.QuestRestriction is not null).Select(s => s.Edge.Key);
                Assert.Equal(ground == "tusker-food-storage" && route.Key == "by-waterfall" ? new[] { waterfall } : [], gated);
            }
        }

        foreach (var way in routes.WaysHome)
        {
            Assert.DoesNotContain(way.Steps, s => s.Edge.QuestRestriction is not null);
        }
    }

    /// <summary>
    /// The quest station asks the registry (<c>quest has</c>, a read) before the trip, and a quest not held, or a registry not read, stops the go by name with nothing walked and no portal used (before: the walk to Holtburg's portal
    /// began at once, as live).
    /// </summary>
    [Theory]
    [InlineData(false, "the registry says she does not")]
    [InlineData(null, "the registry was not read")]
    public void The_stone_fetch_stops_before_any_walk_when_the_portal_quest_is_not_held(bool? held, string why)
    {
        var rig = new QuestRig(level: Level);
        var asked = new List<string>();
        var seen = 0;
        void AnswerQuestHas()
        {
            var requests = rig.R.H.Net.ToolRequests();
            for (; seen < requests.Count; seen++)
            {
                if (requests[seen] is not { } text || !ToolsWire.TryParseRequest(text["@lifestone ".Length..], out var request, out _) || request is not QuestRequest quest)
                {
                    continue;
                }

                asked.Add(quest.Action + " " + quest.Name);
                if (held is { } h)
                {
                    var data = new QuestData("has", quest.Name, h, h ? 1 : 0, h, h ? 1 : 0);
                    rig.R.H.ServerMessage(ToolsWire.Reply(ToolReply.Success(quest.Id, ToolVerbs.Quest, data), data.Describe()));
                }
                else
                {
                    var refused = new ToolError(ToolErrors.NotInWorld, "the scripted mod refuses the quest verb");
                    rig.R.H.ServerMessage(ToolsWire.Reply(ToolReply.Failure(quest.Id, ToolVerbs.Quest, refused), refused.Message));
                }
            }
        }

        var (run, status) = rig.Run(new QuestRun(rig.Context(), StoneOnly(), JourneyPlans.FromHome, null), pump: AnswerQuestHas);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.Equal("go:" + TownNetworkTrip.QuestGatePrefix + Edge, ((QuestRun)run).FailName);
        Assert.Equal([QuestAction.Has + " " + Flag], asked);
        Assert.Empty(rig.Travel.Requests); // nothing walked
        Assert.DoesNotContain(rig.Events, e => e.StartsWith("use:", StringComparison.Ordinal)); // no portal used
        Assert.Single(rig.Lines($"go: check before the trip: Facility Hub: Blackmire Temple ({Edge}) asks the quest {Flag}: `quest has` {(held is null ? "unread" : "held=no")}"));
        Assert.Contains(rig.Lines("CHECK FAILED"), l => l.Contains(why + ": nothing was walked", StringComparison.Ordinal));
    }
}
