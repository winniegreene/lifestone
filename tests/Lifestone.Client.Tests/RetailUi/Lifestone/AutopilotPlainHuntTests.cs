using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>
/// An ordered hunt on the autopilot HUD (docs/session.md section 212): the way out to its ground and its fight say it was ordered, with the ground and its end in a player's words; the way back once it is over says why it is over.
/// Every sentence passes the jargon check. The ground names and counts are placeholders.
/// </summary>
public sealed class AutopilotPlainHuntTests
{
    private const string Ordered = "Tusker Quarters (the entrance a placeholder)";

    private static PlainFacts Facts(AutopilotState state, string? kind, PlainHunt? hunt, AutopilotState from = AutopilotState.KnownState, string? direction = null, string? stop = null, bool hunted = false, bool left = false) =>
        new(state, from, kind, direction, null, false, false, false, false, stop, null, Ordered, Ordered, true, hunted, left, false, Hunt: hunt);

    private static PlainHunt Running(bool chosen = false) => new(Ordered, AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Kills, 200)), null, chosen);

    [Fact]
    public void The_way_out_to_an_ordered_hunt_and_its_fight_say_it_was_ordered_with_the_ground_and_its_end()
    {
        var cases = new (PlainFacts Facts, PlainNow Expected)[]
        {
            (Facts(AutopilotState.Travel, StationKinds.RungChange, Running(), direction: "out"),
                new("Moving to Tusker Quarters.", "Ordered to hunt there until 200 kills.", "Ordered to hunt in Tusker Quarters until 200 kills.")),
            (Facts(AutopilotState.Travel, StationKinds.DenTravel, Running()),
                new("Travelling to Tusker Quarters.", "Ordered to hunt there until 200 kills.", "Ordered to hunt in Tusker Quarters until 200 kills.")),
            (Facts(AutopilotState.Stopped, null, Running(chosen: true), stop: "rung-moved:a-rung"),
                new("Moving to Tusker Quarters.", "Ordered to hunt there until 200 kills.", "Ordered to hunt in Tusker Quarters until 200 kills.")),
            (Facts(AutopilotState.Fight, StationKinds.DenFight, Running(), AutopilotState.Travel),
                new("Hunting in Tusker Quarters.", "Ordered to hunt here until 200 kills.", "Started hunting in Tusker Quarters.")),
            (Facts(AutopilotState.Fight, StationKinds.DenFight, Running(), AutopilotState.Upkeep, hunted: true),
                new("Hunting in Tusker Quarters.", "Ordered to hunt here until 200 kills.", null)),
        };
        foreach (var (facts, expected) in cases)
        {
            var plain = AutopilotPlain.Describe(facts);
            Assert.Equal(expected, plain);
            Assert.NotEqual("A better hunting ground for her level.", plain.Why);
            AssertPlain(plain);
        }

        // a trip's way back, a move-on not to the hunt, and a stop by a person keep their own words
        Assert.Equal("Supplies done; back to hunting.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.DenTravel, Running(), AutopilotState.Trip)).Why);
        Assert.Equal("The run ended.", AutopilotPlain.Describe(Facts(AutopilotState.Stopped, null, Running(), stop: "rung-moved:a-rung")).Why);
        Assert.Equal("Someone asked it to stop.", AutopilotPlain.Describe(Facts(AutopilotState.Stopped, null, Running(chosen: true), stop: "request:key")).Why);
    }

    [Fact]
    public void The_way_back_from_an_ordered_hunt_says_why_it_is_over()
    {
        var kills = new HuntUntil(HuntUntilKind.Kills, 200);
        var cases = new (string Outcome, HuntUntil Until, string? Item, string Over)[]
        {
            ("done:hunt:g:kills", kills, null, "she made 200 kills."),
            ("done:hunt:g:minutes", new HuntUntil(HuntUntilKind.Minutes, 30), null, "she hunted there for 30 minutes."),
            ("done:hunt:g:level", new HuntUntil(HuntUntilKind.Level, 12), null, "she reached level 12."),
            ("done:hunt:g:item", new HuntUntil(HuntUntilKind.Item, 5, 1234), "Prismatic Taper", "she holds 5 Prismatic Tapers."),
            ("done:hunt:g:item", new HuntUntil(HuntUntilKind.Item, 5, 1234), null, "she holds what she was sent for."),
            ("done:hunt:g:tapers", new HuntUntil(HuntUntilKind.Tapers, 0), null, "she was down to her last Prismatic Tapers."),
            ("cancelled:at-lull", kills, null, "the order was cancelled."),
            ("expired", kills, null, "the order ran out of time."),
            ("cancelled:person-stopped", kills, null, "she was stopped."),
            ("failed:hunt:g:death", kills, null, "she died."),
            ("failed:hunt:g:portal", kills, null, "the portal there no longer lets her in."),
            ("failed:hunt:g:run-ended", kills, null, "the run ended."),
            ("failed:hunt:g:unfightable", kills, null, "she can no longer hunt there."),
            ("failed:hunt:g:portal:no-entry", kills, null, "she can no longer hunt there."),
        };
        foreach (var (outcome, until, item, over) in cases)
        {
            Assert.Equal(over, AutopilotPlain.HuntOverWords(outcome, until, item));
            var hunt = new PlainHunt(Ordered, AutopilotPlain.HuntUntilWords(until, item), AutopilotPlain.HuntOverWords(outcome, until, item), false);
            var plain = AutopilotPlain.Describe(Facts(AutopilotState.Stopped, null, hunt, stop: "rung-moved:her-rung"));
            Assert.Equal(new PlainNow("Leaving Tusker Quarters.", "Her ordered hunt is over: " + over, "Ordered hunt in Tusker Quarters over: " + over), plain);
            AssertPlain(plain);

            var fight = AutopilotPlain.Describe(Facts(AutopilotState.Fight, StationKinds.DenFight, hunt, hunted: true)); // over: the fight is her own again
            Assert.Equal("Earning experience.", fight.Why);
        }
    }

    [Fact]
    public void An_ordered_hunts_end_reads_in_a_players_words()
    {
        Assert.Equal("1 kill", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Kills, 1)));
        Assert.Equal("1,500 kills", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Kills, 1500)));
        Assert.Equal("1 minute of hunting", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Minutes, 1)));
        Assert.Equal("45 minutes of hunting", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Minutes, 45)));
        Assert.Equal("level 30", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Level, 30)));
        var tapers = new PlainHunt(Ordered, AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Tapers, 0)), null, false);
        var way = AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.DenTravel, tapers));
        Assert.Equal(new PlainNow("Travelling to Tusker Quarters.", "Ordered to hunt there until her Prismatic Tapers run low.", "Ordered to hunt in Tusker Quarters until her Prismatic Tapers run low."), way);
        AssertPlain(way);
        Assert.Equal("1 Scarab of Lead", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Item, 1, 1234), "Scarab of Lead"));
        Assert.Equal("3 Scarabs of Lead", AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Item, 3, 1234), "Scarab of Lead"));
        var unnamed = AutopilotPlain.HuntUntilWords(new HuntUntil(HuntUntilKind.Item, 3, 1234));
        Assert.Equal("she holds 3 of what she was sent for", unnamed);
        Assert.DoesNotContain("1234", unnamed, StringComparison.Ordinal); // no weenie id on screen
    }

    [Fact]
    public void Her_own_switch_says_what_the_ground_pays_over_the_one_she_left_and_never_that_it_was_ordered()
    {
        var facts = new Lifestone.Client.Session.Rating.RatedSwitchFacts("the-armory", "Tusker Armory (a placeholder)", 1000, "the-quarters", Ordered, 1289, 0.289, false, 3);
        var until = new HuntUntil(HuntUntilKind.Rating, 0) { Rated = facts };
        var own = new PlainHunt(Ordered, AutopilotPlain.HuntUntilWords(until), null, true) { Self = facts };
        const string Why = "It pays 28 % more experience an hour than Tusker Armory at her level."; // rounded down from the live sums
        const string Story = "Moved to Tusker Quarters: it pays 28 % more experience an hour than Tusker Armory at her level.";
        var cases = new (PlainFacts Facts, PlainNow Expected)[]
        {
            (Facts(AutopilotState.Stopped, null, own, stop: "rung-moved:a-rung"), new("Moving to Tusker Quarters.", Why, Story)),
            (Facts(AutopilotState.Travel, StationKinds.RungChange, own, direction: "out"), new("Moving to Tusker Quarters.", Why, Story)),
            (Facts(AutopilotState.Travel, StationKinds.DenTravel, own), new("Travelling to Tusker Quarters.", Why, Story)),
            (Facts(AutopilotState.Fight, StationKinds.DenFight, own, AutopilotState.Travel), new("Hunting in Tusker Quarters.", Why, "Started hunting in Tusker Quarters.")),
            (Facts(AutopilotState.Stopped, null, own with { Over = AutopilotPlain.HuntOverWords("done:hunt:the-quarters:rating", until), Chosen = false }, stop: "rung-moved:a-rung"),
                new("Leaving Tusker Quarters.", "Her own pick of this ground is over: it no longer pays 20 % more experience an hour than Tusker Armory.", "Left Tusker Quarters: it no longer pays 20 % more experience an hour than Tusker Armory.")),
        };
        foreach (var (f, expected) in cases)
        {
            var plain = AutopilotPlain.Describe(f);
            Assert.Equal(expected, plain);
            AssertPlain(plain);
            Assert.DoesNotContain("rdered", plain.Doing + plain.Why + plain.Story, StringComparison.Ordinal);
        }

        Assert.Equal("you ordered another hunt.", AutopilotPlain.HuntOverWords("cancelled:hunt-order", until));
        Assert.Equal("she died.", AutopilotPlain.HuntOverWords("failed:hunt:the-quarters:death", until));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.StaysInTownFor(AutopilotPlain.SwitchJob)));
    }

    private static void AssertPlain(PlainNow plain)
    {
        foreach (var text in new[] { plain.Doing, plain.Why, plain.Story }.OfType<string>())
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
            Assert.DoesNotContain("order-hunt", text, StringComparison.Ordinal);
            Assert.DoesNotContain("lease", text, StringComparison.OrdinalIgnoreCase);
        }
    }
}
