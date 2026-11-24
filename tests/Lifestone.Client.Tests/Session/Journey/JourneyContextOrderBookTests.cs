using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M7 S5 item B7 (found on the way: an M6 omission): <see cref="JourneyContext.WithDungeon"/> copies every member but the ground, so a rung change's or a quest go's sub-run context keeps the run's creature paces (M6 14 run past,
/// D137) and the run's order quest book (the base commit's member). Before, the copy dropped <see cref="JourneyContext.Paces"/>: a sub-run read the dats' paces (none without dats) in place of the run's own.
/// </summary>
public sealed class JourneyContextOrderBookTests
{
    [Fact]
    public void WithDungeon_keeps_the_paces_and_the_order_book()
    {
        var paces = new CreaturePaces(_ => null); // the run's own paces (a test's: no motion's speed is claimed)
        var context = JourneyScenario.NewContext(JourneyPlans.Mage, NullLogSink.Instance, new Dictionary<uint, SpellInfo>());
        context = new JourneyContext
        {
            Character = context.Character,
            Account = context.Account,
            Log = context.Log,
            Travel = context.Travel,
            Spells = context.Spells,
            Facts = context.Facts,
            Dungeon = context.Dungeon,
            Paces = paces,
        };
        var quest = QuestCatalog.Get("pathwarden") with { Key = ErrandCompiler.KeyPrefix + "g5.1", Compiled = true };
        context.OrderQuests.Put(quest);

        var other = context.WithDungeon(GroundCatalog.All.First(g => !ReferenceEquals(g, context.Dungeon)));

        Assert.NotSame(context, other);
        Assert.Same(paces, other.Paces); // before: null, so the sub-run read the dats' paces
        Assert.Same(context.OrderQuests, other.OrderQuests);
        Assert.Same(quest, other.OrderQuests.Find(quest.Key));
    }

    [Fact]
    public void WithDungeon_keeps_no_paces_when_the_run_has_none()
    {
        var context = JourneyScenario.NewContext(JourneyPlans.Mage, NullLogSink.Instance, new Dictionary<uint, SpellInfo>());

        var other = context.WithDungeon(GroundCatalog.All.First(g => !ReferenceEquals(g, context.Dungeon)));

        Assert.Null(context.Paces);
        Assert.Null(other.Paces); // the host's own default (the dats' answer) stands
    }
}
