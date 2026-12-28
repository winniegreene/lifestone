using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The published grounds are process-wide: a test that publishes one runs alone and puts the old catalogue back.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PublishedGroundsCollection
{
    public const string Name = "The published grounds (not parallel)";
}

/// <summary>A run's context reads the grounds and their routes from the same published catalogue, so what the pick admits the walk knows.</summary>
[Collection(PublishedGroundsCollection.Name)]
public sealed class PublishedGroundRoutesTests
{
    public static TheoryData<string> Players() => ["no policy", "climber", "fighter"];

    [Theory]
    [MemberData(nameof(Players))]
    public void A_ground_published_during_the_run_has_its_routes_in_the_runs_context(string plays)
    {
        var policy = plays switch { "climber" => Policies.Climber(), "fighter" => Policies.Swordsman(), _ => null };
        var context = JourneyScenario.NewContext(JourneyPlans.Mage, NullLogSink.Instance, new Dictionary<uint, SpellInfo>(), policy: policy);
        var quests = context.Routes.OfQuests.Count;
        Assert.Empty(context.Routes.RoutesFor(GroundLibraryTests.Key));

        var library = GeneratedGrounds.Library;
        var before = library.Active;
        Assert.True(library.Publish(library.Prepare([GroundLibraryTests.Bundle()])!));
        try
        {
            var ground = Assert.Single(context.Grounds, g => g.Key == GroundLibraryTests.Key);
            Assert.NotEmpty(context.Routes.RoutesFor(ground.Key));
            Assert.NotEmpty(context.WithDungeon(ground).Routes.RoutesFor(ground.Key));
            Assert.Equal(quests, context.Routes.OfQuests.Count);
            Assert.Equal(plays == "fighter", quests > 0);
        }
        finally
        {
            Assert.True(library.Publish(new GroundLibrary.Change(library.Active, before, [], [])));
        }

        Assert.Empty(context.Routes.RoutesFor(GroundLibraryTests.Key));
    }
}
