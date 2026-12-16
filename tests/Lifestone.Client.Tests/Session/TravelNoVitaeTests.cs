using System.Text.Json.Nodes;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Tests.Session;

/// <summary>A portal whose PortalBitmask carries NoVitae (0x100) refuses a character with vitae (ACE Portal.CheckUseRequirements, Portal.cs:221-225 @95ef426d): the planner skips the route or way, or refuses it by name.</summary>
public sealed class TravelNoVitaeTests
{
    private const int Level = 80;

    private static TravelRoutes WithNoVitae(string edgeKey)
    {
        var root = JsonNode.Parse(TravelRoutes.ResourceText()!)!;
        var edge = root["edges"]!.AsArray().First(e => e!["key"]!.GetValue<string>() == edgeKey)!;
        edge["bitmask"] = edge["bitmask"]!.GetValue<int>() | TravelEdge.NoVitaeBit;
        return TravelRoutes.Parse(TravelRoutes.FileName, root.ToJsonString());
    }

    [Fact]
    public void ARouteThroughANoVitaePortalIsRefusedForAWearerOfVitae()
    {
        var plain = TravelRoutes.Default;
        var ground = plain.GroundKeys.First(g => plain.RoutesFor(g).Any(r => r.Steps.Count > 0 && r.Admits(Level) && r.Start == plain.StartPlace));
        var only = plain.RoutesFor(ground).Where(r => r.Start == plain.StartPlace && r.Admits(Level)).ToArray();
        var first = only[0];
        var edge = first.Steps[0].Edge;
        var gated = WithNoVitae(edge.Key);

        Assert.Equal(first.Key, gated.FirstAdmitted(ground, Level).Route!.Key); // no vitae: unchanged
        var choice = gated.FirstAdmitted(ground, Level, hasVitae: true);
        Assert.NotEqual(first.Key, choice.Route?.Key); // vitae: another way, or a refusal
        if (choice.Outcome == TravelOutcome.Refused)
        {
            Assert.Contains($"NoVitae at {edge.Key}", choice.Stop);
        }
        else
        {
            Assert.Null(choice.Route!.VitaeRefuser(true));
        }
    }

    [Fact]
    public void AWayHomeThroughANoVitaePortalIsRefusedForAWearerOfVitae()
    {
        var plain = TravelRoutes.Default;
        var way = plain.WaysHome.First(w => w.Steps.Count > 0 && w.Admits(Level));
        var gated = WithNoVitae(way.Steps[0].Edge.Key);
        var gatedWay = gated.WaysHome.First(w => w.Key == way.Key);

        Assert.True(gatedWay.Admits(Level, hasVitae: false));
        Assert.False(gatedWay.Admits(Level, hasVitae: true));
        var choice = gated.WayHomeFrom(way.From, Level, hasVitae: true);
        Assert.NotEqual(way.Key, choice.WayHome?.Key);
    }
}
