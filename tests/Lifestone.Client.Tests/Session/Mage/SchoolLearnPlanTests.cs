using DatReaderWriter.Enums;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The school order's rule (<see cref="SchoolLearnPlan"/>) over a shop of real stock rows (<c>scrivener-stock.json</c>): Frost Bolt and Flame Streak (War), Harm Other (Life), Strength Other (Creature) and Blade Lure (Item), levels I to VI.
/// Holtburg's scriveners sell I to IV of each (Values 1, 5, 20 and 100, so 50, 250, 1,000 and 5,000 pyreals at a scrivener's SellPrice 50: 6,300 a line); V and VI are sold only off home. Proved: every level of every line of the school is
/// a pick and no spell of another school; a known spell leaves the price; the all-or-nothing question; a school not trained plans nothing; a read ACE would refuse, a refused read, a held scroll and the trip's own spell each their way; the trip's room
/// splits the buying and never the price; the words the chat takes.
/// </summary>
public sealed class SchoolLearnPlanTests
{
    /// <summary>The levels' powers of a I to VI line (the SpellTable's pattern for these lines: 1, 50, 100, 150, 200, 250).</summary>
    private static readonly uint[] Powers = [1, 50, 100, 150, 200, 250];

    private static readonly Dictionary<string, MagicSchool> Lines = new(StringComparer.Ordinal)
    {
        ["Frost Bolt"] = MagicSchool.WarMagic,
        ["Flame Streak"] = MagicSchool.WarMagic,
        ["Harm Other"] = MagicSchool.LifeMagic,
        ["Strength Other"] = MagicSchool.CreatureEnchantment,
        ["Blade Lure"] = MagicSchool.ItemEnchantment, // a spell that only weakens: the every-spell rule leaves it, the school order asks for every spell
    };

    /// <summary>The price of a line's levels I to IV at a Holtburg scrivener, summed (the stock's Values 1, 5, 20, 100 at SellPrice 50).</summary>
    private const long HomeLine = 50 + 250 + 1_000 + 5_000;

    private static ScrivenerCatalog Catalog { get; } = ScrivenerCatalog.Default.WithStock(ScrivenerStock.Of(ScrivenerStock.Default.Spells.Where(s => Lines.ContainsKey(s.Line))));

    private static readonly HashSet<uint> Holtburg = [.. ScrivenerCatalog.Default.Scriveners.Where(s => s.Places.Any(p => p.Town == "Holtburg")).Select(s => s.Wcid)];

    private static EverySpellFact? Fact(uint id) =>
        Catalog.Stock.Spell(id) is { } spell && Lines.TryGetValue(spell.Line, out var school) ? new EverySpellFact(spell.Name, school, Powers[spell.Level - 1], false, false) : null;

    private static EverySpellInput Input(long purse = 1_000_000, Func<uint, bool>? knows = null, uint? skill = 300) => new()
    {
        Knows = knows ?? (_ => false),
        Fact = Fact,
        Skill = _ => skill,
        Catalog = Catalog,
        AtHome = Holtburg.Contains,
        Purse = purse,
    };

    /// <summary>The Town Network says no town admits a trip: the order buys at home and names the rest.</summary>
    private static readonly Func<ScrivenerStockSpell, SchoolFarChoice> NoTown = _ => new SchoolFarChoice(null, "no trip", "town-network:no-town");

    /// <summary>The Town Network as the trip reads it for a level 45 character who holds Lifestone Recall, starting from Holtburg (travel-routes.json).</summary>
    private static Func<ScrivenerStockSpell, SchoolFarChoice> Network(int level = 45) =>
        TownScrollChoice.SchoolFar(Catalog, new TownTripInput("holtburg", level, KnowsLifestoneRecall: true, HomeIsTravelStart: true), TravelRoutes.Default, LeverDoors.Default);

    private static SchoolLearnResult War(EverySpellInput input, Func<uint, string?>? refusal = null, Func<ScrivenerStockSpell, SchoolFarChoice>? far = null) => SchoolLearnPlan.Plan(input, MagicSchool.WarMagic, refusal ?? (_ => null), far ?? NoTown);

    private static uint IdOf(string name) => Catalog.Stock.Spells.Single(s => s.Name == name).SpellId;

    [Fact]
    public void Every_level_of_every_line_of_the_school_is_a_pick_and_no_spell_of_another_school()
    {
        var result = War(Input());

        Assert.True(result.Trained);
        Assert.Equal(12, result.Picks.Count); // two War lines, six levels each: not the one level a line the every-spell rule buys
        Assert.Equal(["Frost Bolt I", "Frost Bolt II", "Frost Bolt III", "Frost Bolt IV", "Flame Streak I", "Flame Streak II", "Flame Streak III", "Flame Streak IV"], result.Buys.Select(p => p.Spell.Name));
        Assert.Equal(["Frost Bolt V", "Frost Bolt VI", "Flame Streak V", "Flame Streak VI"], result.Picks.Where(p => p.Verdict == SchoolVerdict.OffHome).Select(p => p.Spell.Name)); // the Town Network's: named, left, never priced
        Assert.All(result.Picks, p => Assert.Equal(MagicSchool.WarMagic, Fact(p.Spell.SpellId)!.Value.School));
        Assert.Equal(2 * HomeLine, result.Cost);
        Assert.Equal(8, result.ToLearn);
        Assert.All(result.Buys, p => Assert.NotEqual(0u, p.VendorWcid));
        Assert.Contains("sold only off home", result.Picks.First(p => p.Verdict == SchoolVerdict.OffHome).Why, StringComparison.Ordinal);
        Assert.Contains("no trip by the Town Network is admitted (town-network:no-town: no trip)", result.Picks.First(p => p.Verdict == SchoolVerdict.OffHome).Why, StringComparison.Ordinal);

        Assert.Equal(6, SchoolLearnPlan.Plan(Input(), MagicSchool.LifeMagic, _ => null, NoTown).Picks.Count);
        Assert.Equal(6, SchoolLearnPlan.Plan(Input(), MagicSchool.ItemEnchantment, _ => null, NoTown).Picks.Count); // a weakening line too: the order asks for every spell
    }

    [Fact]
    public void A_spell_sold_only_off_home_is_bought_in_the_town_the_Town_Network_takes_her_to_at_that_scriveners_price_one_town_a_trip()
    {
        var result = War(Input(), far: Network());

        // Frost Bolt V and Flame Streak V are Dryreach's, VI Stonehold's (travel-routes.json admits both from Holtburg at level 45; the first town in name order is the trip's)
        Assert.Equal(["Frost Bolt V", "Flame Streak V"], result.Fars.Select(p => p.Spell.Name));
        Assert.All(result.Fars, p => Assert.Equal(("Dryreach", 10_000), (p.Far!.Town, p.Price))); // Value 200 at SellPrice 50
        var later = result.Picks.Where(p => p.Spell.Level == 6).ToList();
        Assert.All(later, p => Assert.Equal((SchoolVerdict.Room, "Stonehold", 50_000), (p.Verdict, p.Far!.Town, p.Price))); // Value 1,000 at SellPrice 50; waits for a trip of its own
        Assert.Contains("a trip goes to one town and this one's is Dryreach", later[0].Why, StringComparison.Ordinal);
        Assert.Equal(0, result.Count(SchoolVerdict.OffHome));
        Assert.Equal((2 * HomeLine) + (2 * 10_000) + (2 * 50_000), result.Cost); // every town's scrolls are in the price, whichever trip buys them
        Assert.Equal(12, result.ToLearn);
        Assert.Contains("in Dryreach, sold only off home", result.Fars[0].Why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_whole_price_of_a_school_with_towns_in_it_is_the_one_question_not_the_home_scrolls_alone()
    {
        var cost = War(Input(), far: Network()).Cost;

        Assert.True(War(Input(purse: cost), far: Network()).Affordable);
        Assert.False(War(Input(purse: cost - 1), far: Network()).Affordable);
        Assert.False(War(Input(purse: 2 * HomeLine), far: Network()).Affordable); // pays every home scroll and no town's
        Assert.Contains($"the order costs {cost} against the purse {2 * HomeLine}", War(Input(purse: 2 * HomeLine), far: Network()).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void The_trips_room_limits_the_towns_scrolls_as_it_limits_the_home_ones_and_the_price_stays_whole()
    {
        var whole = War(Input(), far: Network());
        var room = War(Input() with { Room = 1 }, far: Network());

        Assert.Equal(["Frost Bolt I"], room.Buys.Select(p => p.Spell.Name));
        Assert.Equal(["Frost Bolt V"], room.Fars.Select(p => p.Spell.Name)); // one scroll of the room, then the home walk's scrolls are read and its place is free again
        Assert.Equal(SchoolVerdict.Room, room.Picks.Single(p => p.Spell.Name == "Flame Streak V").Verdict);
        Assert.Equal(whole.Cost, room.Cost);
        Assert.Equal(whole.ToLearn, room.ToLearn);
    }

    [Fact]
    public void A_spell_ACE_would_refuse_to_let_her_read_is_not_priced_though_a_town_sells_it()
    {
        var result = War(Input(), power => power >= 200 ? $"War Magic skill 99, power {power} needs {power - 50}" : null, Network());

        Assert.Equal(4, result.Count(SchoolVerdict.Unreadable)); // V and VI of both lines
        Assert.Empty(result.Fars);
        Assert.Equal(2 * HomeLine, result.Cost);
    }

    [Fact]
    public void A_spell_the_book_holds_is_not_bought_and_leaves_the_price()
    {
        var known = new HashSet<uint> { IdOf("Frost Bolt III"), IdOf("Frost Bolt IV") };
        var result = War(Input(knows: known.Contains));

        Assert.Equal(2, result.Known);
        Assert.Equal(SchoolVerdict.Known, result.Picks.Single(p => p.Spell.Name == "Frost Bolt III").Verdict);
        Assert.Equal((2 * HomeLine) - 1_000 - 5_000, result.Cost);
        Assert.Equal(6, result.ToLearn);
    }

    [Fact]
    public void The_order_is_all_or_nothing_the_purse_pays_the_whole_cost_or_the_order_is_not_affordable()
    {
        var cost = War(Input()).Cost;

        Assert.True(War(Input(purse: cost)).Affordable);
        Assert.False(War(Input(purse: cost - 1)).Affordable);
        Assert.False(War(Input(purse: 0)).Affordable);
        Assert.Contains($"the order costs {cost} against the purse {cost - 1}", War(Input(purse: cost - 1)).Summary, StringComparison.Ordinal);
    }

    [Fact]
    public void A_school_that_is_not_trained_plans_nothing()
    {
        var result = War(Input(skill: null));

        Assert.False(result.Trained);
        Assert.Empty(result.Picks);
        Assert.Equal(0, result.Cost);
    }

    [Fact]
    public void A_spell_ACE_would_refuse_to_let_her_read_is_named_and_left_not_priced()
    {
        var result = War(Input(), power => power >= 150 ? $"War Magic skill 99, power {power} needs {power - 50}" : null);

        Assert.Equal(["Frost Bolt I", "Frost Bolt II", "Frost Bolt III", "Flame Streak I", "Flame Streak II", "Flame Streak III"], result.Buys.Select(p => p.Spell.Name));
        Assert.Equal(6, result.Count(SchoolVerdict.Unreadable)); // IV, V and VI of both lines, whoever sells them
        Assert.Equal(2 * (50 + 250 + 1_000), result.Cost);
        Assert.Contains("ACE would refuse the read", result.Picks.First(p => p.Verdict == SchoolVerdict.Unreadable).Why, StringComparison.Ordinal);
    }

    [Fact]
    public void A_read_refused_earlier_a_scroll_held_and_the_trips_own_spell_are_each_left_to_their_own_rule()
    {
        var refused = IdOf("Frost Bolt I");
        var onTrip = IdOf("Frost Bolt II");
        var heldScroll = Catalog.Stock.Spell(IdOf("Frost Bolt III"))!.ScrollWcid;
        var result = War(Input() with { RefusedBefore = id => id == refused, OnTrip = new HashSet<uint> { onTrip }, Held = w => w == heldScroll });

        Assert.Equal(SchoolVerdict.RefusedBefore, result.Picks.Single(p => p.Spell.Name == "Frost Bolt I").Verdict);
        Assert.Equal(SchoolVerdict.OnTrip, result.Picks.Single(p => p.Spell.Name == "Frost Bolt II").Verdict);
        var held = result.Picks.Single(p => p.Spell.Name == "Frost Bolt III");
        Assert.Equal((SchoolVerdict.ReadHeld, 0), (held.Verdict, held.Price)); // read, nothing bought, nothing to pay
        Assert.Equal(2 * HomeLine - 50 - 250 - 1_000, result.Cost); // the refused, the trip's own and the held one are none of the order's price
        Assert.Equal(7, result.ToLearn); // Frost Bolt IV and Flame Streak I-IV bought, III read, II the trip's own
    }

    [Fact]
    public void The_trips_room_and_burden_split_the_buying_over_trips_but_not_the_price()
    {
        var whole = War(Input());
        var room = War(Input() with { Room = 3 });
        var burden = War(Input() with { BurdenRoom = 60 }); // a stock scroll's burden is 30

        Assert.Equal(["Frost Bolt I", "Frost Bolt II", "Frost Bolt III"], room.Buys.Select(p => p.Spell.Name));
        Assert.Equal(5, room.Count(SchoolVerdict.Room));
        Assert.Equal(2, burden.Buys.Count);
        Assert.Equal(6, burden.Count(SchoolVerdict.Room));
        Assert.Equal(whole.Cost, room.Cost); // the order's question is the whole price, whatever one trip carries
        Assert.Equal(whole.Cost, burden.Cost);
        Assert.Equal(whole.ToLearn, room.ToLearn);
        Assert.Contains("waits for the next trip", room.Picks.First(p => p.Verdict == SchoolVerdict.Room).Why, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("war", MagicSchool.WarMagic)]
    [InlineData("WAR", MagicSchool.WarMagic)]
    [InlineData("War-Magic", MagicSchool.WarMagic)]
    [InlineData("war_magic", MagicSchool.WarMagic)]
    [InlineData("warmagic", MagicSchool.WarMagic)]
    [InlineData("life", MagicSchool.LifeMagic)]
    [InlineData("item", MagicSchool.ItemEnchantment)]
    [InlineData("item-enchantment", MagicSchool.ItemEnchantment)]
    [InlineData("creature", MagicSchool.CreatureEnchantment)]
    [InlineData(" creature ", MagicSchool.CreatureEnchantment)]
    public void The_chat_names_a_school_by_its_short_word_or_its_name(string word, MagicSchool school)
    {
        Assert.True(SchoolLearnPlan.TryParse(word, out var read));
        Assert.Equal(school, read);
        Assert.Equal(school, SchoolLearnPlan.Schools.Single(s => s.Word == SchoolLearnPlan.WordOf(school)).School);
    }

    [Theory]
    [InlineData("void")] // no skill of the character's template: not a school she can train
    [InlineData("fire")]
    [InlineData("magic")]
    [InlineData("")]
    [InlineData(null)]
    public void A_word_that_names_no_school_she_can_learn_is_not_read(string? word)
    {
        Assert.False(SchoolLearnPlan.TryParse(word, out _));
    }
}
