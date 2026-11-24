using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M7 S5, the base commit: the journey's order quest book holds only compiled order errands under an order key, finds and removes them by key, and is shared by every <see cref="JourneyContext.WithDungeon"/> copy, as the facts are.
/// The quest is a catalog file's quest, re-keyed and marked compiled here by <c>with</c>, as the errand compiler marks its own.
/// </summary>
public sealed class OrderQuestBookTests
{
    private static Quest Compiled(string key) => QuestCatalog.Get("pathwarden") with { Key = key, Compiled = true };

    [Fact]
    public void Put_refuses_a_file_quest_and_a_key_without_the_order_prefix()
    {
        var book = new OrderQuestBook();

        var notCompiled = Assert.Throws<ArgumentException>(() => book.Put(QuestCatalog.Get("pathwarden") with { Key = ErrandCompiler.KeyPrefix + "g1.1" }));
        Assert.Contains("not compiled", notCompiled.Message, StringComparison.Ordinal);

        var noPrefix = Assert.Throws<ArgumentException>(() => book.Put(Compiled("pathwarden")));
        Assert.Contains(ErrandCompiler.KeyPrefix, noPrefix.Message, StringComparison.Ordinal);

        Assert.Equal(0, book.Count);
    }

    [Fact]
    public void Find_answers_the_quest_put_and_null_for_any_other_key()
    {
        var book = new OrderQuestBook();
        var quest = Compiled(ErrandCompiler.KeyPrefix + "g1.1");

        book.Put(quest);

        Assert.Same(quest, book.Find(quest.Key));
        Assert.Null(book.Find(ErrandCompiler.KeyPrefix + "g1.2"));
        Assert.Null(book.Find("pathwarden")); // a catalog key is never in the book
        Assert.Equal(1, book.Count);

        var again = Compiled(quest.Key) with { Name = "the same key, compiled again" };
        book.Put(again);
        Assert.Same(again, book.Find(quest.Key)); // a key put again replaces the earlier quest
        Assert.Equal(1, book.Count);
    }

    [Fact]
    public void Remove_takes_the_quest_out_once()
    {
        var book = new OrderQuestBook();
        var quest = Compiled(ErrandCompiler.KeyPrefix + "e7.1");
        book.Put(quest);

        Assert.True(book.Remove(quest.Key));
        Assert.Null(book.Find(quest.Key));
        Assert.Equal(0, book.Count);
        Assert.False(book.Remove(quest.Key));
    }

    [Fact]
    public void WithDungeon_shares_the_order_book()
    {
        var context = JourneyScenario.NewContext(JourneyPlans.Mage, NullLogSink.Instance, new Dictionary<uint, SpellInfo>());
        var quest = Compiled(ErrandCompiler.KeyPrefix + "g2.1");
        context.OrderQuests.Put(quest);

        var other = context.WithDungeon(GroundCatalog.All.First(g => !ReferenceEquals(g, context.Dungeon)));

        Assert.NotSame(context, other);
        Assert.Same(context.OrderQuests, other.OrderQuests);
        Assert.Same(quest, other.OrderQuests.Find(quest.Key));
    }
}
