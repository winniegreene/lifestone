using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The give-ups the stations keep end after one buff cycle (docs/session.md section 213.4): a town stock ware whose stops failed (the buff bot's fee stop reads the same memory), and a crossing a run leg gave up. A ground
/// held at launch has no end. And the roll's Mastery Self: which level she casts and what it adds (<see cref="RollMastery"/>). Pure: a clock the test moves, no session. Not proved here: the cast itself at the roll,
/// which needs the server's answer.
/// </summary>
public sealed class StationSetAsideTests
{
    private const uint Ware = 2457;
    private const string Holding = "tusker-holding";

    [Fact]
    public void A_town_stock_ware_is_set_aside_for_one_buff_cycle_after_its_tries_and_then_counts_from_nothing()
    {
        var now = 100.0;
        var facts = new JourneyFacts { Clock = () => now };
        for (var stop = 1; stop <= JourneyFacts.TownStockTries; stop++)
        {
            Assert.Null(facts.TownStockGivenUp(Ware));
            facts.TownStockStopBegins();
            facts.TownStockFailed(Ware, "shop: nothing bought", "Prismatic Taper");
        }

        Assert.Equal("shop: nothing bought; 3 stops failed, the bound 3; set aside for one buff cycle and weighed again in 45 min", facts.TownStockGivenUp(Ware));
        var news = Assert.Single(facts.TownStockSetAsideNews());
        Assert.Equal((Ware, "Prismatic Taper", 3, 45), (news.Wcid, news.Name, news.Stops, news.Minutes));
        Assert.Empty(facts.TownStockSetAsideNews()); // told once
        Assert.Empty(facts.TownStockTakeBack());

        now += SetAsides.CycleSeconds - 1;
        Assert.EndsWith("weighed again in 1 min", facts.TownStockGivenUp(Ware), StringComparison.Ordinal);
        Assert.Empty(facts.TownStockTakeBack());

        now += 1;
        Assert.Null(facts.TownStockGivenUp(Ware)); // the cycle has passed: the next way out tries the stop
        var back = Assert.Single(facts.TownStockTakeBack());
        Assert.Equal((Ware, 3, 0), (back.Wcid, back.Stops, back.Minutes));
        Assert.Empty(facts.TownStockTakeBack()); // handed back once
        Assert.Null(facts.TownStockFailure(Ware)); // forgotten: it counts from nothing

        facts.TownStockStopBegins();
        facts.TownStockFailed(Ware, "hop: a new failure");
        Assert.Null(facts.TownStockGivenUp(Ware)); // one of three again
        Assert.Equal("hop: a new failure", facts.TownStockFailure(Ware));
    }

    [Fact]
    public void A_failure_after_the_cycle_that_nobody_took_back_counts_from_nothing()
    {
        var now = 0.0;
        var facts = new JourneyFacts { Clock = () => now };
        for (var stop = 0; stop < JourneyFacts.TownStockTries; stop++)
        {
            facts.TownStockStopBegins();
            facts.TownStockFailed(Ware, "shop: nothing bought");
        }

        now = SetAsides.CycleSeconds;
        facts.TownStockStopBegins();
        facts.TownStockFailed(Ware, "shop: later");
        Assert.Null(facts.TownStockGivenUp(Ware));
        Assert.Equal("shop: later", facts.TownStockFailure(Ware));
    }

    [Fact]
    public void A_ground_given_up_is_weighed_again_after_one_buff_cycle()
    {
        const string held = "held for the session by --autopilot-hold-grounds (named at launch)";
        var now = 50.0;
        var facts = new JourneyFacts { Clock = () => now };
        var holds = facts.Holds; // a journey's own, on its clock
        holds.GiveUp(Holding, "the race was lost on the trip out", overReport: true, kind: GroundFailure.LostRace);
        holds.GiveUp(Holding, "a later reason", kind: GroundFailure.Death); // the first reason and the first kind stand
        Assert.Equal("the race was lost on the trip out", holds.GivenUpOf(Holding));
        Assert.Equal(GroundFailure.LostRace, holds.KindOf(Holding));
        Assert.Equal("the race was lost on the trip out", holds.OverReportOf(Holding));
        holds.NoteLaunch("tusker-armory", held);
        holds.GiveUp("tusker-armory", "retreated from a ground held at launch");
        Assert.Equal(45, holds.MinutesLeft(Holding));
        Assert.Equal((Holding, "the race was lost on the trip out", 45, GroundFailure.LostRace), Assert.Single(holds.SetAsideNews())); // a ground held at launch has none
        Assert.Empty(holds.SetAsideNews()); // told once
        Assert.Empty(holds.TakeBack());

        now += SetAsides.CycleSeconds - 0.5;
        Assert.True(holds.IsHeld(Holding));
        Assert.NotNull(holds.OverReportOf(Holding));

        now += 0.5;
        Assert.False(holds.IsHeld(Holding));
        Assert.Null(holds.AbandonedOf(Holding));
        Assert.Null(holds.OverReportOf(Holding));
        Assert.Equal((Holding, "the race was lost on the trip out", GroundFailure.LostRace), Assert.Single(holds.TakeBack()));
        Assert.Empty(holds.TakeBack()); // handed back once
        Assert.True(holds.IsHeld("tusker-armory")); // a ground held at launch stands for the process
        Assert.Equal(held, holds.AbandonedOf("tusker-armory"));

        holds.GiveUp(Holding, "given up again");
        Assert.Equal("given up again", holds.GivenUpOf(Holding));
        Assert.Null(holds.OverReportOf(Holding)); // the old exception does not ride on the new give-up
    }

    [Fact]
    public void With_no_clock_a_give_up_stands()
    {
        var holds = new JourneyFacts().Holds;
        holds.GiveUp(Holding, "measured");
        Assert.True(holds.IsHeld(Holding));
        Assert.Empty(holds.TakeBack());
    }

    /// <summary>
    /// The roll's Mastery Self rows (<c>RollMastery</c>, read by the SELECT in its summary on ace_world.spell) stand for every skill a catalog recipe rolls on, so the station's
    /// <c>TODO(m6-roll-mastery-rows)</c> warning is reachable by no quest she can be sent on: a recipe that rolls on a new skill fails here by name until its rows are read.
    /// </summary>
    [Fact]
    public void Every_skill_a_catalog_recipe_rolls_on_has_its_mastery_rows()
    {
        var rolled = Lifestone.Client.Session.Quests.QuestCatalog.All
            .SelectMany(q => q.Steps.Where(st => st.RecipeSkill is not null).Select(st => (q.Key, Skill: st.RecipeSkill!.Value)))
            .ToList();

        Assert.NotEmpty(rolled);
        Assert.All(rolled, r => Assert.True(RollMastery.Covers(r.Skill), $"quest {r.Key} rolls on skill {r.Skill}, which has no Mastery Self rows in RollMastery (TODO(m6-roll-mastery-rows))"));
    }

    [Fact]
    public void The_rolls_mastery_is_the_strongest_level_her_book_holds_less_what_stands()
    {
        const uint skill = MageTemplate.Alchemy;
        Assert.True(RollMastery.Covers(skill));
        Assert.False(RollMastery.Covers(MageTemplate.WarMagic));

        var book = new Spellbook();
        var q = new PlayerQualities();
        Assert.Empty(RollMastery.Known(book, skill));
        Assert.Equal(0, RollMastery.Gain(book, q, skill));

        book.Learn(1761); // Alchemy Mastery Other V: not a self spell, not hers to cast before a roll
        book.Learn(1767);
        book.Learn(1768);
        Assert.Equal([(1768u, 35), (1767u, 30)], RollMastery.Known(book, skill).Select(r => (r.Spell, r.Value)));
        Assert.Equal(0, RollMastery.Standing(q, skill));
        Assert.Equal(35, RollMastery.Gain(book, q, skill));

        // 0x9010: an additive skill enchantment, as the world database's rows are typed (stat_Mod_Type 36880)
        q.Enchantments = [Enchant(2501, skill, 15f), Enchant(557, MageTemplate.WarMagic, 30f)];
        Assert.Equal(15, RollMastery.Standing(q, skill)); // a cantrip on Alchemy stands; the War Magic line is another skill
        Assert.Equal(20, RollMastery.Gain(book, q, skill));

        q.Enchantments = [Enchant(4506, skill, 45f)];
        Assert.Equal(0, RollMastery.Gain(book, q, skill)); // a stronger one stands: nothing to gain
    }

    /// <summary>One book, two roles: a Mastery Self is cast at a roll, and counted before it, only by a character that casts in the field.</summary>
    [Fact]
    public void A_role_that_casts_nothing_in_the_field_casts_no_mastery_at_a_roll()
    {
        (int Known, int Gain) AtRoll(CharacterPolicy policy)
        {
            var state = new GameState { Policy = policy };
            state.Self.Spellbook.Learn(1768);
            return (RollMastery.AtRoll(state, MageTemplate.Alchemy).Count, RollMastery.GainAtRoll(state, MageTemplate.Alchemy));
        }

        Assert.Equal((1, 35), AtRoll(Policies.Climber()));
        Assert.Equal((0, 0), AtRoll(Policies.Swordsman()));
    }

    [Theory]
    [InlineData("the way to the Tusker Holding")]
    [InlineData("the hunt at the Tusker Holding")]
    [InlineData("the stop to buy Platinum Scarab")]
    [InlineData("a supply stop")]
    public void The_sentences_for_a_station_give_up_hold_no_jargon(string what)
    {
        foreach (var text in (string[])[AutopilotPlain.SetAsideFor(what, 45), AutopilotPlain.TryingAgain(what)])
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon in: {text}");
        }

        Assert.Equal("Could not finish the stop to buy Platinum Scarab. Trying again in 45 minutes.", AutopilotPlain.SetAsideFor("the stop to buy Platinum Scarab", 45));
    }

    private static EnchantmentDesc Enchant(ushort spell, uint skill, float value) =>
        new(spell, 1, 0, 0, 0, 0.0, 1800.0, 1, 0f, 0f, 0.0, 0x9010, skill, value, 0, EnchantmentBucket.Additive);
}
