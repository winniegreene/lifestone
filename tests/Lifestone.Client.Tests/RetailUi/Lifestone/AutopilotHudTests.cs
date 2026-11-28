using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.RetailUi.LifestonePanels;

/// <summary>
/// The autopilot HUD (docs/session.md section 212): its words are a player's (every move, trip reason, stop and place name passes the jargon check), its band sits between the indicators or the video timer and the main chat,
/// its story keeps the newest lines, and over the dats its window builds, shows and fits its story to the band.
/// </summary>
public sealed class AutopilotHudTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private static readonly string[] Kinds =
    [
        StationKinds.DenFight, StationKinds.Logistics, StationKinds.BuyTrip, StationKinds.DenTravel, StationKinds.RecallHome, StationKinds.RungChange, StationKinds.Buff, StationKinds.BuffBot,
        StationKinds.HarmHeal, StationKinds.Bind, StationKinds.Death, StationKinds.Quest, StationKinds.Pathwarden, StationKinds.Academy, StationKinds.DenRun, StationKinds.Villa,
    ];

    private static PlainFacts Facts(AutopilotState state, string? kind, AutopilotState from = AutopilotState.KnownState, string? direction = null, string? trip = null, bool retreating = false, bool mana = false, bool urgent = false, bool stopPending = false, string? stop = null, TripOrder? order = null, bool inGround = false, bool hunted = false, bool left = false, bool supplies = false, string? questName = null, QuestReason quest = default) =>
        new(state, from, kind, direction, trip, retreating, mana, urgent, stopPending, stop, order, "Crater Caves", "Tusker Retreat", inGround, hunted, left, supplies, questName, quest);

    private static readonly QuestReason[] Reasons =
    [
        new(QuestPurpose.Ladder, BandFrom: 75, BandBefore: 126), QuestPurpose.Ladder, QuestPurpose.Trophy, new(QuestPurpose.KillTask, HandIn: true), QuestPurpose.KillTask,
        new(QuestPurpose.VillaWrit, WritsHeld: 4, WritsWanted: 7, WritGoal: "purchase+rent"), new(QuestPurpose.VillaWrit, WritsHeld: 1, WritsWanted: 2, WritGoal: "next-rent"), QuestPurpose.Order, QuestPurpose.StartQuest, QuestPurpose.Resume,
    ];

    /// <summary>
    /// The move as it is, and with each villa step it can run (every step at a villa station, the stone fetch in a quest), her own and ordered; and at a villa station the storage trip for a retrieve or a discard, of one piece
    /// and of several.
    /// </summary>
    private static IEnumerable<PlainFacts> WithVilla(PlainFacts f)
    {
        yield return f;
        VillaStep[] steps = f.Kind == StationKinds.Villa ? Enum.GetValues<VillaStep>() : f.Kind == StationKinds.Quest ? [VillaStep.WritFetch] : [];
        foreach (var step in steps)
        {
            yield return f with { Villa = step };
            yield return f with { Villa = step, VillaOrdered = true };
        }

        if (f.Kind == StationKinds.Villa)
        {
            foreach (var (discard, count) in new[] { (false, 1), (false, 3), (true, 1), (true, 26) })
            {
                yield return f with { Villa = VillaStep.Storage, Storage = new PlainStorage(discard, count) };
            }
        }
    }

    [Fact]
    public void A_retrieve_and_a_discard_say_why_first_with_the_count_and_the_drop_at_home_has_its_line()
    {
        var retrieve = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Villa) with { Villa = VillaStep.Storage, Storage = new PlainStorage(false, 3) });
        Assert.Equal(new PlainNow("Taking pieces out of the villa's chests.", "You asked for 3 pieces back.", "Went to the villa: you asked for 3 pieces back."), retrieve);
        var discard = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Villa) with { Villa = VillaStep.Storage, Storage = new PlainStorage(true, 1) });
        Assert.Equal(("You marked 1 piece to throw away.", "Went to the villa: you marked 1 piece to throw away."), (discard.Why, discard.Story));
        foreach (var line in new[] { AutopilotPlain.DiscardsDropped(1), AutopilotPlain.DiscardsDropped(2), AutopilotPlain.CarriedDropped(["Gnarled Staff"]), AutopilotPlain.CarriedDropped(["Gnarled Staff", "Iron Ring"]) })
        {
            Assert.Null(AutopilotPlain.Jargon(line));
        }

        Assert.Equal("Dropped Gnarled Staff: you asked her to discard it.", AutopilotPlain.CarriedDropped(["Gnarled Staff"]));
        Assert.Equal("Dropped 2 pieces: you asked her to discard them.", AutopilotPlain.CarriedDropped(["Gnarled Staff", "Iron Ring"]));

        Assert.Equal("Left 2 pieces at home to decay: you marked them to throw away.", AutopilotPlain.DiscardsDropped(2));
    }

    private static TripOrder Order(LogisticsVerdict verdict, string? trigger = null) =>
        new("crater-caves", verdict, trigger ?? verdict.Trigger, "x", [], 0, 0, null, null, 0);

    // ------------------------------------------------------------------ no dats

    [Fact]
    public void Every_move_is_described_in_plain_words_and_an_unknown_one_says_so()
    {
        var states = new[] { AutopilotState.Fight, AutopilotState.Trip, AutopilotState.Travel, AutopilotState.Buff, AutopilotState.Upkeep, AutopilotState.Death };
        foreach (var kind in Kinds)
        {
            foreach (var state in states)
            {
                var quest = kind == StationKinds.Quest ? Reasons[0] : default; // a quest's start always names its reason (StartErrand's caller)
                foreach (var variant in new[]
                {
                    Facts(state, kind, quest: quest),
                    Facts(state, kind, AutopilotState.Trip, direction: "out", inGround: true, quest: quest),
                    Facts(state, kind, AutopilotState.Fight, direction: "home", retreating: true, inGround: true, quest: quest),
                    Facts(state, kind, retreating: true, mana: true, quest: quest),
                    Facts(state, kind, urgent: true, quest: quest),
                    Facts(state, kind, stopPending: true, quest: quest),
                }.SelectMany(WithVilla))
                {
                    var plain = AutopilotPlain.Describe(variant);
                    foreach (var text in new[] { plain.Doing, plain.Why, plain.Story ?? "-" })
                    {
                        Assert.False(string.IsNullOrWhiteSpace(text));
                        Assert.True(AutopilotPlain.Jargon(text) is null, $"{kind} {variant.Villa} ordered={variant.VillaOrdered}: jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
                    }

                    Assert.NotEqual(AutopilotPlain.NotExplained, plain.Why);
                    if (kind == StationKinds.Villa && variant.Villa is { } step && AutopilotPlain.VillaWords(step) is not null)
                    {
                        Assert.NotEqual(AutopilotPlain.VillaUnnamed, plain.Why); // a step the HUD can name never shows the generic villa words
                    }
                }
            }
        }

        Assert.Equal(AutopilotPlain.NotExplained, AutopilotPlain.Describe(Facts(AutopilotState.Travel, "no-such-kind")).Why);
        Assert.Equal(new PlainNow("Hunting in Crater Caves.", "Earning experience.", "Started hunting in Crater Caves."), AutopilotPlain.Describe(Facts(AutopilotState.Fight, StationKinds.DenFight, AutopilotState.Travel)));
        Assert.Equal(new PlainNow("Hunting in Crater Caves.", "Back to hunting.", "Back in Crater Caves."), AutopilotPlain.Describe(Facts(AutopilotState.Fight, StationKinds.DenFight, AutopilotState.Buff, hunted: true, left: true)));
        Assert.Null(AutopilotPlain.Describe(Facts(AutopilotState.Fight, StationKinds.DenFight, AutopilotState.Upkeep, hunted: true)).Story); // a heal in place is no news
        Assert.Equal("Left Crater Caves: too dangerous to stay.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome, retreating: true, inGround: true)).Story);
        Assert.Equal("Left Crater Caves: low on mana with enemies close.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome, retreating: true, mana: true, inGround: true)).Story);
        var tapers = Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, new StockLine(0x1234, "Prismatic Taper", 500, 300, 50), 2, 300, 0, 0));
        Assert.Equal("Left Crater Caves: low on Prismatic Tapers (2 left).", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RungChange, direction: "home", retreating: true, order: tapers, inGround: true, supplies: true)).Story); // a quest's fight left for its trip
        Assert.Equal("Moving on to Tusker Retreat.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RungChange, direction: "out")).Story);
        Assert.Equal("Heading back to Crater Caves.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.DenTravel, AutopilotState.Trip)).Story);
        Assert.Null(AutopilotPlain.Describe(Facts(AutopilotState.KnownState, null)).Story);
    }

    [Fact]
    public void The_stop_for_the_buff_bots_fee_names_the_town_the_scarabs_and_the_count_she_holds()
    {
        // The owner's ruling of 2026-11-23 (she carries a lot of Platinum Scarabs): the bot's stop goes to Uziz for them first, inside the town trip or the stop at home alike.
        foreach (var (state, kind) in new[] { (AutopilotState.Trip, StationKinds.Logistics), (AutopilotState.Buff, StationKinds.BuffBot) })
        {
            var plain = AutopilotPlain.Describe(Facts(state, kind) with { Fee = new FeeStopAsk(0, 4, "Platinum Scarab", "Uziz") });
            Assert.Equal(new PlainNow("Buying Platinum Scarabs in Uziz.", "The buff bot charges one a visit, and she has 0 left.", "Went to Uziz for Platinum Scarabs: 0 left to pay the buff bot."), plain);
            foreach (var text in new[] { plain.Doing, plain.Why, plain.Story! })
            {
                Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
            }
        }

        Assert.Equal("Went to Uziz for Platinum Scarabs: 3 left to pay the buff bot.", AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Logistics) with { Fee = new FeeStopAsk(3, 6, "Platinum Scarab", "Uziz") }).Story);
        Assert.Equal("On a trip to town.", AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Logistics)).Doing); // with no fee stop the station's own words
    }

    [Fact]
    public void A_trip_says_what_called_it_with_its_numbers()
    {
        var taper = new StockLine(0x1234, "Prismatic Taper", 500, 300, 50);
        Assert.Equal("Low on Prismatic Tapers (43 left).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, taper, 43, 300, 0, 0))));
        Assert.Equal("Almost out of Prismatic Tapers (12 left).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Stop, LogisticsCause.StockStop, taper, 12, 50, 0, 0))));
        Assert.Equal("Low on Scarabs of Lead (3 left).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, new StockLine(1, "Scarab of Lead", 10, 5, 1), 3, 5, 0, 0))));
        Assert.Equal("Her pack is too heavy (152% load).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Burden, null, 0, 0, 152, 150))));
        Assert.Equal("An hour of hunting done (61 min); time to sell.", AutopilotPlain.TripReason(Order(LogisticsVerdict.HourUp(61, 60, 120, 150))));
        Assert.Equal("To sell loot (about 3,600 pyreals) and buy supplies.", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Sale, null, 0, 0, 0, 0) { SalePayout = 3600 })));
        Assert.Equal("Her buffs from the buff bot are running out.", AutopilotPlain.TripReason(Order(LogisticsVerdict.AllWell, "buff-bot")));
        Assert.Equal("Her regular trip to sell loot.", AutopilotPlain.TripReason(null, JourneyPlans.TripForced));
        Assert.Equal("Left Crater Caves: low on Prismatic Tapers (43 left).", AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Logistics, AutopilotState.Fight, order: Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, taper, 43, 300, 0, 0)), inGround: true)).Story);

        foreach (var cause in Enum.GetValues<LogisticsCause>())
        {
            var text = AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, cause, taper, 43, 300, 152, 150)));
            Assert.True(AutopilotPlain.Jargon(text) is null, $"{cause}: jargon in: {text}");
        }

        foreach (var argument in new[] { JourneyPlans.TripForced, JourneyPlans.TripErrandRoom, JourneyPlans.TripErrandStock, JourneyPlans.TripTopUp, JourneyStations.TripByCounters, null })
        {
            Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.TripReason(null, argument)));
        }

        // the trip that buys a hunt's stock before an errand: the why first, the counts read from the live need
        var stock = new PlainErrandStock("Prismatic Taper", 1131, "Pyreal Mote", 16, 663);
        var buys = AutopilotPlain.TripReason(null, JourneyPlans.TripErrandStock, stock);
        Assert.Equal("A long hunt is next (16 more Pyreal Motes take about 663 kills): buying 1,131 more Prismatic Tapers first.", buys);
        Assert.Null(AutopilotPlain.Jargon(buys));
        var told = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Logistics) with { TripArgument = JourneyPlans.TripErrandStock, ErrandStock = stock });
        Assert.Equal(("On a trip to town.", buys), (told.Doing, told.Why));
        Assert.Null(AutopilotPlain.Jargon(told.Story!));
        Assert.Equal("A long hunt is next: buying the supplies it burns first.", AutopilotPlain.TripReason(null, JourneyPlans.TripErrandStock));
    }

    [Fact]
    public void A_quest_names_itself_and_why_it_runs()
    {
        var villa = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Quest, questName: "The Minor Smoldering Stone (the stone from the cave south-west of the Yinar drop)", quest: Reasons[5]));
        Assert.Equal("On a quest: The Minor Smoldering Stone.", villa.Doing);
        Assert.Equal("Two stones buy a Writ of Refuge, and writs buy the villa and its first rent: 4 of 7 writs held.", villa.Why);
        Assert.Equal("Quest: The Minor Smoldering Stone. " + villa.Why, villa.Story);
        Assert.Equal("A quest for levels 75 to 125, done once on the way up.", AutopilotPlain.QuestWhy(Reasons[0]));
        Assert.Equal("To hand in a finished kill task.", AutopilotPlain.QuestWhy(Reasons[3]));
        Assert.Equal("To take a kill task.", AutopilotPlain.QuestWhy(Reasons[4]));

        // a quest whose caller named no reason says so, and the scenario logs it (TODO(hud-plain-why))
        Assert.Equal(AutopilotPlain.NotExplained, AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Quest, questName: "Tusks")).Why);
        foreach (var purpose in Enum.GetValues<QuestPurpose>().Where(p => p != QuestPurpose.None))
        {
            Assert.Contains(Reasons, r => r.Purpose == purpose); // the table names every purpose
        }

        var names = QuestCatalog.All.Select(q => q.Name).ToList();
        Assert.NotEmpty(names);
        foreach (var reason in Reasons)
        {
            foreach (var name in names)
            {
                var plain = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Quest, questName: name, quest: reason));
                Assert.NotEqual(AutopilotPlain.NotExplained, plain.Why);
                foreach (var text in new[] { plain.Doing, plain.Why, plain.Story! })
                {
                    Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text} (the quest {name})");
                    Assert.DoesNotContain("(", text, StringComparison.Ordinal); // the file's note in brackets is cut
                }
            }
        }
    }

    [Theory]
    [InlineData(10, 4, 10, false, 0.0)] // the outskirts' Lead Scarab right after town: full, so never named
    [InlineData(10, 4, 7, false, 0.5)] // half its room used: named from here
    [InlineData(10, 4, 4, false, 1.0)] // at its trip line
    [InlineData(10, 4, 3, false, 7 / 6.0)] // past it
    [InlineData(60, 15, 20, false, 40 / 45.0)] // tapers near their line outrank a full small line
    [InlineData(4, 4, 4, false, 0.0)] // no room: not named while held at the line
    [InlineData(4, 4, 3, false, 1.0)] // and named once under it
    [InlineData(10, 0, 0, false, 0.0)] // no trip line: never calls a trip
    [InlineData(200, 4, 50, true, 150 / 196.0)] // a carried line reads its stop line
    public void Up_next_names_a_supply_by_the_share_of_its_room_used_not_by_the_count_left(int keep, int line, int held, bool carried, double used)
    {
        var stock = new StockLine(1, "Lead Scarab", keep, carried ? 0 : line, carried ? line : 0);
        Assert.Equal(used, AutopilotHostLogic.Used(stock, held, carried), 6);
        Assert.Equal(used >= AutopilotHostLogic.ShownFrom, AutopilotHostLogic.Used(stock, held, carried) >= AutopilotHostLogic.ShownFrom);
    }

    [Theory]
    [InlineData(480, false, false, 10, "Back to town when Prismatic Tapers drop under 300 (480 left).")] // tapers barely used: still named, with the count
    [InlineData(480, false, false, 7, "Back to town when Prismatic Tapers drop under 300 (480 left).")] // a scarab half used does not take their place
    [InlineData(480, false, false, 4, "Back to town when Lead Scarabs drop under 4 (4 left).")] // a scarab at its line calls the trip first
    [InlineData(480, false, false, 3, "Back to town when Lead Scarabs drop under 4 (3 left).")] // and past it
    [InlineData(300, false, false, 3, "Back to town when Prismatic Tapers drop under 300 (300 left).")] // tapers at their line too: they are named
    [InlineData(290, false, false, 3, "Back to town when Prismatic Tapers drop under 300 (290 left).")]
    [InlineData(391, true, false, 10, "Stops when Prismatic Tapers drop under 50 (391 left).")] // a carried taper line reads its stop line
    [InlineData(480, false, true, 10, "Her supplies are stocked.")] // a taper line that calls nothing (floor-only, suspended): the old rule
    [InlineData(480, false, true, 7, "Back to town when Lead Scarabs drop under 4 (7 left).")]
    [InlineData(null, false, false, 10, "Her supplies are stocked.")] // no taper line (a fighter): the share of its room used, from half
    [InlineData(null, false, false, 7, "Back to town when Lead Scarabs drop under 4 (7 left).")]
    public void Up_next_names_the_tapers_unless_another_line_calls_the_trip_first(int? taperHeld, bool taperCarried, bool taperSkipped, int scarabHeld, string expected)
    {
        var lines = new List<StockReading> { new(new StockLine(691, "Lead Scarab", 10, 4, 1), scarabHeld, false, false) };
        if (taperHeld is { } held)
        {
            lines.Add(new(new StockLine(FociComponents.PrismaticTaperWcid, "Prismatic Taper", 500, 300, 50), held, taperCarried, taperSkipped));
        }

        var line = AutopilotHostLogic.SupplyLine(lines);
        Assert.Equal(expected, line);
        Assert.Null(AutopilotPlain.Jargon(line));
    }

    [Fact]
    public void Of_the_lines_past_their_own_the_one_most_used_is_named_and_the_first_on_a_tie()
    {
        StockReading Scarab(string name, int held) => new(new StockLine(1, name, 10, 4, 1), held, false, false);
        var taper = new StockReading(new StockLine(FociComponents.PrismaticTaperWcid, "Prismatic Taper", 500, 300, 50), 480, false, false);
        Assert.Equal(2, AutopilotHostLogic.NamedLine([taper, Scarab("Lead Scarab", 3), Scarab("Iron Scarab", 2)]));
        Assert.Equal(1, AutopilotHostLogic.NamedLine([taper, Scarab("Lead Scarab", 3), Scarab("Iron Scarab", 3)]));
        Assert.Equal(0, AutopilotHostLogic.NamedLine([taper, Scarab("Lead Scarab", 3) with { Skipped = true }]));
    }

    [Fact]
    public void A_stop_and_every_place_name_read_plain()
    {
        Assert.Equal("She reached her target level.", AutopilotPlain.StopReason("level"));
        Assert.Equal("The run's time is up.", AutopilotPlain.StopReason("minutes"));
        Assert.Equal("Someone asked it to stop.", AutopilotPlain.StopReason("request:key"));
        Assert.Equal("She ran out of a supply she cannot buy.", AutopilotPlain.StopReason("logistics-stop:Prismatic Taper"));
        Assert.Equal("Something went wrong that it could not fix.", AutopilotPlain.StopReason("failed:fight:factory"));
        Assert.Equal("The run ended.", AutopilotPlain.StopReason(null));

        Assert.Equal("Black Spawn Den", AutopilotPlain.Place("Black Spawn Den (Sho, the entrance at 60.0S 57.6W)"));
        Assert.Equal("Glenden Wood", AutopilotPlain.Place("Glenden Wood and the walk to the Highland Manors portal"));
        Assert.Equal("an unnamed place", AutopilotPlain.Place(null));
        var names = GroundCatalog.All.Select(g => g.Name).Concat(TravelRoutes.Default.Places.Select(p => p.Name)).ToList();
        Assert.NotEmpty(names);
        foreach (var name in names)
        {
            var place = AutopilotPlain.Place(name);
            Assert.True(AutopilotPlain.Jargon(place) is null, $"jargon '{AutopilotPlain.Jargon(place)}' in the place {place} (from {name})");
            Assert.DoesNotContain("(", place, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("bind 0x049E", "0x049E")]
    [InlineData("the forced trip after 5 kills (D52)", "D52")]
    [InlineData("the buff bot's trip (m6-buffbot-trip)", "m6-")]
    [InlineData("fight:den-fight", "fight:d")]
    [InlineData("the rung change", "rung")]
    [InlineData("the counters' trip", "counters")]
    [InlineData("TODO(hud-plain-why)", "TODO")]
    public void The_jargon_check_finds_internal_words(string text, string found) => Assert.Equal(found, AutopilotPlain.Jargon(text));

    [Fact]
    public void The_jargon_check_passes_plain_sentences()
    {
        Assert.Null(AutopilotPlain.Jargon("Left Black Spawn Den: low on Prismatic Tapers (43 left)."));
        Assert.Null(AutopilotPlain.Jargon("To buy a new spell: Flame Bolt IV."));
        Assert.Null(AutopilotPlain.Jargon("12m  Back in Crater Caves."));
    }

    [Fact]
    public void Counts_and_spans_are_short()
    {
        Assert.Equal(("950", "1.2k", "12k", "1.2M", "34M"), (PlainNumbers.Short(950), PlainNumbers.Short(1_234), PlainNumbers.Short(12_400), PlainNumbers.Short(1_234_567), PlainNumbers.Short(34_000_000)));
        Assert.Equal(("now", "4m", "1h 05m"), (PlainNumbers.Ago(42), PlainNumbers.Ago(250), PlainNumbers.Ago(3900)));
    }

    [Fact]
    public void The_story_keeps_the_newest_lines_and_drops_a_repeat()
    {
        var story = new AutopilotStory();
        var changes = 0;
        story.Changed += () => changes++;
        story.Add(1, "one");
        story.Add(2, "one");
        Assert.Equal((1, 1L, 1), (story.Count, story.Version, changes));
        for (var i = 0; i < AutopilotStory.Capacity + 5; i++)
        {
            story.Add(10 + i, "line " + i);
        }

        Assert.Equal(AutopilotStory.Capacity, story.Count);
        Assert.Equal("line " + (AutopilotStory.Capacity + 4), story.Back(0).Text);
        Assert.Equal("line 5", story.Back(AutopilotStory.Capacity - 1).Text);
        Assert.Throws<ArgumentOutOfRangeException>(() => story.Back(AutopilotStory.Capacity));
    }

    [Theory]
    [InlineData(800, 600, 500, null, 20, 180, 476)] // the dat layout's chat at 800x600: (0,500); no timer
    [InlineData(800, 600, 500, 60, 64, 180, 432)] // the video timer under the indicators: the band starts under it
    [InlineData(1280, 720, 620, null, 20, 180, 596)]
    [InlineData(1920, 1080, 678, 60, 64, 180, 610)] // --video-chat at 1080: the chat's top at 678
    public void The_band_runs_from_the_timer_or_the_indicators_down_to_the_chat(int width, int height, int chatTop, int? timerBottom, int top, int panelWidth, int panelHeight)
    {
        var band = AutopilotHudPlace.Band(width, height, (4, 4, 120, 12), (0, chatTop, 410, height - chatTop), timerBottom, 150);
        Assert.Equal((4, top, panelWidth, panelHeight), band);
    }

    [Fact]
    public void The_band_is_as_wide_as_the_indicators_or_the_timer_within_its_limits_and_hides_when_short()
    {
        Assert.Equal(220, AutopilotHudPlace.Band(800, 600, (4, 4, 220, 12), null, null, 0)!.Value.Width);
        Assert.Equal(AutopilotHudPlace.MaxWidth, AutopilotHudPlace.Band(800, 600, (4, 4, 400, 12), null, null, 0)!.Value.Width);
        Assert.Equal(200, AutopilotHudPlace.Band(800, 600, (4, 4, 100, 12), null, null, 200)!.Value.Width);
        Assert.Equal(600 - 20 - 4, AutopilotHudPlace.Band(800, 600, (4, 4, 120, 12), (600, 300, 200, 300), null, 0)!.Value.Height); // a chat moved to the right is not under the band
        Assert.Null(AutopilotHudPlace.Band(800, 600, (4, 4, 120, 12), (0, 100, 410, 500), null, 0)); // 76 px: too short
    }

    [Fact]
    public void The_view_times_the_task_puts_the_fight_target_under_it_and_says_when_a_person_has_the_controls()
    {
        var input = Input(AutopilotMode.Running) with { TargetName = "Armored Tusker", TargetHealth = 0.62f };
        var view = AutopilotHudModel.Format(input);
        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker (62%).", view.Now); // no start time read: no timer
        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker.", AutopilotHudModel.Format(input with { TargetHealth = null }).Now); // no health read: no share
        Assert.Equal("Right now", view.NowHeading); // no start time read: no timer
        var timed = AutopilotHudModel.Format(Input(AutopilotMode.Running) with { PlainSince = 1010 - 735 });
        Assert.Equal("Hunting in Crater Caves.", timed.Now); // the timer is in the heading, not the body
        Assert.Equal("Right now  00:12:15", timed.NowHeading);
        Assert.Equal("Right now  01:02:05", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { PlainSince = 1010 - 3725 }).NowHeading);
        Assert.Equal("Right now  00:00:10", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { PlainSince = 1000 }).NowHeading);
        Assert.Equal("123:00:01", AutopilotHudModel.Clock((123 * 3600) + 1));
        Assert.Equal("00:00:00", AutopilotHudModel.Clock(-5));
        Assert.Equal("Back to hunting.", view.Why);
        Assert.Equal("Reach level 80 (now 38).\nHunting here until level 42.", view.Goal);
        Assert.Equal("Reached level 80.", AutopilotHudModel.Format(input with { Level = 80, MoveOnLevel = null }).Goal);
        Assert.Equal("Reached level 80 (now 81).", AutopilotHudModel.Format(input with { Level = 81, MoveOnLevel = null }).Goal);
        Assert.Equal("Level 38: 1.2M xp to the next.\n71 free pack slots.\n48,210 pyreals.", view.Character); // no taper count read: no taper line
        Assert.Equal("Level 38: 1.2M xp to the next.\n71 free pack slots.\n48,210 pyreals.\n1,391 Prismatic Tapers.", AutopilotHudModel.Format(input with { Tapers = new SupplyCount("Prismatic Tapers", 1_391) }).Character);
        Assert.EndsWith("\n1 Prismatic Taper.", AutopilotHudModel.Format(input with { Tapers = new SupplyCount("Prismatic Taper", 1) }).Character, StringComparison.Ordinal);
        Assert.Equal(["now  Back in Crater Caves.", "7m  Left Crater Caves: low on Prismatic Tapers (43 left)."], view.Story);

        var paused = AutopilotHudModel.Format(Input(AutopilotMode.Interrupted));
        Assert.Equal("Autopilot: paused", paused.Title);
        Assert.StartsWith("You have the controls.", paused.Why, StringComparison.Ordinal);
        Assert.Equal("Keep hunting.", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { StopLevel = 0, MoveOnLevel = null }).Goal);
        Assert.Equal(["Nothing yet."], AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Story = [] }).Story);
    }

    private static AutopilotHudInput Input(AutopilotMode mode) => new(
        mode,
        new PlainNow("Hunting in Crater Caves.", "Back to hunting.", "Back in Crater Caves."),
        null,
        null,
        ["Back to town when Prismatic Tapers drop under 300 (412 left).", "Stops at level 80."],
        80,
        42,
        38,
        1_234_567,
        71,
        48_210,
        [new StoryEntry(1000, "Back in Crater Caves."), new StoryEntry(580, "Left Crater Caves: low on Prismatic Tapers (43 left).")],
        1010);

    // ------------------------------------------------------------------ dats

    private sealed class FakeFeed(AutopilotHudInput input) : IAutopilotHudFeed
    {
        public AutopilotMode Mode { get; set; } = input.Mode;

        public long StoryVersion => 1;

        public event Action? Changed;

        public AutopilotHudInput Read() => input;

        public void Raise() => Changed?.Invoke();
    }

    private static AutopilotHudInput Busy()
    {
        var story = new List<StoryEntry>();
        for (var i = 0; i < 20; i++)
        {
            story.Add(new StoryEntry(4000 - (i * 300), i % 2 == 0 ? "Back in Crater Caves." : "Left Crater Caves: low on Prismatic Tapers (43 left)."));
        }

        return Input(AutopilotMode.Running) with { TargetName = "Armored Tusker", TargetHealth = 0.62f, Story = story, Now = 4010, PlainSince = 4010 - 735 };
    }

    [RequiresLocalDatsTheory]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void Over_the_dats_the_window_shows_in_its_band_and_fits_as_much_story_as_there_is_room_for(int width, int height)
    {
        var rig = new LoginRig(fixture, liveGame: true, window: width, windowHeight: height);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var hud = Assert.IsType<AutopilotHud>(screen.AutopilotHud);
        Assert.False(hud.IsShown); // nothing is wired: hidden

        if (screen.MainChat?.GetChildRecursive(0x10000011) is UiTextElement { CurrentFont: { } chatFont })
        {
            output.WriteLine($"the chat log's font: 0x{chatFont.Did:X8}, line height {chatFont.MaxCharHeight}");
        }

        var feed = new FakeFeed(Busy());
        hud.Wire(feed);
        rig.Frame();
        Assert.True(hud.IsShown);
        var window = hud.Window!;
        var chat = screen.MainChat!.Box;
        Assert.True(window.Box.Y0 + window.Box.Height <= chat.Y0, $"the HUD ends at {window.Box.Y0 + window.Box.Height}, the chat starts at {chat.Y0}");
        Assert.InRange(window.Box.Width, AutopilotHudPlace.MinWidth, AutopilotHudPlace.MaxWidth);
        if ((window.GetChildRecursive(AutopilotHud.FirstBodyId) as UiTextElement)?.CurrentFont is { } bodyFont)
        {
            output.WriteLine($"the HUD's body font: 0x{bodyFont.Did:X8}, line height {bodyFont.MaxCharHeight}");
        }

        Assert.InRange(hud.StoryShown, 1, 19); // the band holds some of the twenty lines, never all of them
        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker (62%).", (window.GetChildRecursive(AutopilotHud.FirstBodyId) as UiTextElement)!.Text);
        Assert.Equal("Right now  00:12:15", (window.GetChildRecursive(AutopilotHud.FirstHeadingId) as UiTextElement)!.Text);
        output.WriteLine($"{width}x{height}: the HUD at ({window.Box.X0}, {window.Box.Y0}) {window.Box.Width}x{window.Box.Height}, {hud.StoryShown} story lines shown");
        if (UiReviewFrames.Save(rig, fixture, $"autopilot-hud-{width}x{height}", width, height) is { } frame)
        {
            output.WriteLine($"wrote {frame}");
        }

        hud.Toggle();
        rig.Frame();
        Assert.False(hud.IsShown); // the Apps key hid it
        hud.Toggle();
        feed.Mode = AutopilotMode.Off;
        rig.Frame();
        Assert.False(hud.IsShown); // the dial is off
    }
}
