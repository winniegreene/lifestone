using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Client.Tests.Session.Autopilot;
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
        StationKinds.TownSale,
    ];

    private static PlainFacts Facts(AutopilotState state, string? kind, AutopilotState from = AutopilotState.KnownState, string? direction = null, string? trip = null, bool retreating = false, bool urgent = false, bool stopPending = false, string? stop = null, TripOrder? order = null, bool inGround = false, bool hunted = false, bool left = false, bool supplies = false, string? questName = null, QuestReason quest = default) =>
        new(state, from, kind, direction, trip, retreating, urgent, stopPending, stop, order, "Crater Caves", "Tusker Retreat", inGround, hunted, left, supplies, questName, quest);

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_buff_pass_passed_over_says_that_it_is_turned_off_whatever_the_role(bool swings)
    {
        var plain = AutopilotPlain.Describe(Facts(AutopilotState.Buff, StationKinds.Buff) with { OwnPassSkipped = true, Role = swings ? CharacterRole.Fighter : null });

        Assert.Equal(new PlainNow("Going on without casting buffs.", "Casting this character's own buffs is turned off.", "Cast no buffs: they are turned off for this character."), plain);
        Assert.All(new[] { plain.Doing, plain.Why, plain.Story! }, text => Assert.Null(AutopilotPlain.Jargon(text)));
    }

    [Theory]
    [InlineData(true, "Getting ready to resume the hunt.")] // her buffs cast where she hunts, between two fights
    [InlineData(false, "Getting ready to leave for the hunt.")]
    public void Casting_her_buffs_says_whether_she_is_already_where_she_hunts(bool inGround, string why) =>
        Assert.Equal(new PlainNow("Casting her buffs.", why, "Started casting her buffs."), AutopilotPlain.Describe(Facts(AutopilotState.Buff, StationKinds.Buff, inGround: inGround)));

    /// <summary>A character that puts its weapon away to cast is told of as he is, and the story waits for what his hands do.</summary>
    [Theory]
    [InlineData(AutopilotState.Buff, true, null, "Getting ready to resume the hunt.")]
    [InlineData(AutopilotState.Buff, false, null, "Getting ready to leave for the hunt.")]
    [InlineData(AutopilotState.Upkeep, true, null, "Some of his buffs are off or about to wear off, and he has the mana to cast.")]
    [InlineData(AutopilotState.Upkeep, true, 1, "One of his buffs is off or has less than 5m left, and he has the mana to cast it.")]
    [InlineData(AutopilotState.Upkeep, true, 3, "3 of his buffs are off or have less than 5m left, and he has the mana to cast.")]
    public void His_own_buffs_say_why_he_casts_them_now(AutopilotState state, bool inGround, int? due, string why)
    {
        var plain = HisWords.Of(AutopilotPlain.Describe(Facts(state, StationKinds.Buff, inGround: inGround) with { RebuffDue = due, RebuffMarginSeconds = 300, Role = CharacterRole.Fighter }));

        Assert.Equal(new PlainNow("Seeing to his buffs.", why, null), plain);
        Assert.Null(AutopilotPlain.Jargon(plain.Why));
    }

    /// <summary>A buff that stands with time left and that he casts at a higher level now is told of as that, and never as one that runs out.</summary>
    [Theory]
    [InlineData(1, 1, "He can cast one of his buffs at a higher level now, and he has the mana to cast it.")]
    [InlineData(4, 4, "He can cast 4 of his buffs at a higher level now, and he has the mana to cast.")]
    [InlineData(2, 1, "One of his buffs is off or has less than 5m left, he can cast another at a higher level now, and he has the mana to cast.")]
    [InlineData(5, 3, "2 of his buffs are off or have less than 5m left, he can cast 3 others at a higher level now, and he has the mana to cast.")]
    public void His_buffs_that_are_due_for_a_higher_level_are_told_as_that(int due, int stronger, string why)
    {
        var plain = HisWords.Of(AutopilotPlain.Describe(Facts(AutopilotState.Upkeep, StationKinds.Buff, inGround: true) with { RebuffDue = due, RebuffStronger = stronger, RebuffMarginSeconds = 300, Role = CharacterRole.Fighter }));

        Assert.Equal(new PlainNow("Seeing to his buffs.", why, null), plain);
        Assert.All(new[] { plain.Why, AutopilotPlain.StrongerBuffsWaitWhy }, text => Assert.Null(AutopilotPlain.Jargon(text)));
    }

    /// <summary>His hands are filled again with nothing cast: the wand was refused, or the server cast nothing. The panel does not say that a casting is over, whatever else is so.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Hands_that_come_back_with_nothing_cast_are_told_as_that(bool spent, bool cut)
    {
        var plain = HisWords.Of(AutopilotPlain.Hands(HandsMove.TakingBack, "the Academy Dirk", spent, cut, uncast: true)!.Value);

        Assert.Equal(new PlainNow("Taking back the Academy Dirk.", "No buff could be cast, so he goes on with the ones he has.", "Took back the Academy Dirk: no buff could be cast."), plain);
        Assert.All(new[] { plain.Doing, plain.Why, plain.Story! }, text => Assert.Null(AutopilotPlain.Jargon(text)));
    }

    /// <summary>A pass of his that would cast nothing now is passed over, and the panel says why.</summary>
    [Theory]
    [InlineData(AutopilotPlain.BuffsUnpaidWhy)]
    [InlineData(AutopilotPlain.NoBuffDueWhy)]
    public void A_pass_of_his_with_nothing_to_cast_now_says_why_he_goes_on_without(string why)
    {
        var plain = AutopilotPlain.Describe(Facts(AutopilotState.Buff, StationKinds.Buff) with { OwnPassWhy = why, Role = CharacterRole.Fighter });

        Assert.Equal(new PlainNow("Going on without casting buffs.", why, null), plain);
        Assert.All(new[] { plain.Doing, plain.Why }, text => Assert.Null(AutopilotPlain.Jargon(text)));
    }

    [Fact]
    public void Filling_an_empty_hand_is_told_with_its_why()
    {
        var told = HisWords.Of(AutopilotPlain.Hands(HandsMove.TakingUp, "the Round Shield", spent: false, cut: false)!.Value);

        Assert.Equal(("Taking up the Round Shield.", "Took up the Round Shield: one of his hands was empty."), (told.Doing, told.Story));
        Assert.All(new[] { told.Doing, told.Why, told.Story! }, t => Assert.Null(AutopilotPlain.Jargon(t)));
    }

    [Fact]
    public void Each_move_of_his_hands_for_a_buff_pass_is_told_with_its_why()
    {
        const string Hands = "the Academy Dirk and the Round Shield";
        PlainNow?[] raw =
        [
            AutopilotPlain.Hands(HandsMove.PuttingAway, Hands, spent: false, cut: false),
            AutopilotPlain.Hands(HandsMove.Aside, Hands, spent: false, cut: false),
            AutopilotPlain.Hands(HandsMove.TakingBack, Hands, spent: true, cut: false),
            AutopilotPlain.Hands(HandsMove.TakingBack, Hands, spent: false, cut: false),
            AutopilotPlain.Hands(HandsMove.TakingBack, Hands, spent: false, cut: true),
            new PlainNow("Hunting.", AutopilotPlain.BuffsWaitWhy, null),
        ];
        PlainNow?[] told = [.. raw.Select(p => HisWords.Of(p!.Value))];

        Assert.Equal(["Putting away " + Hands + ".", "Casting his buffs.", "Taking back " + Hands + ".", "Taking back " + Hands + ".", "Taking back " + Hands + "."], told.SkipLast(1).Select(p => p!.Value.Doing));
        Assert.Equal("His mana is spent, so he goes on with the buffs it paid for.", told[2]!.Value.Why);
        Assert.Equal(
            ["Put away " + Hands + " to cast his buffs.", "Took back " + Hands + ": his mana paid for some of his buffs, and he goes on with those.", "Took back " + Hands + ".", "Took back " + Hands + " with buffs still to cast: something could attack him."],
            told.Select(p => p!.Value.Story).OfType<string>());
        Assert.Null(AutopilotPlain.Hands(HandsMove.None, Hands, spent: false, cut: false));
        foreach (var text in told.SelectMany(p => new[] { p!.Value.Doing, p.Value.Why, p.Value.Story ?? string.Empty }))
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }

    [Fact]
    public void The_town_stops_sale_says_why_first_with_her_load_and_the_burden_read_at_the_move()
    {
        // the numbers stand for what the stop read from the live state (as a live log read them at home, cache/m6/sprint/run-fresh-m6r6/one-window.log: 108% of her capacity at 18:14:05 UTC, 3,845 burden that sells at 18:11:32)
        var plain = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.TownSale) with { TownSale = new PlainTownSale("Holtburg", 108, 3_845) });

        Assert.Equal(new PlainNow("Selling loot in Holtburg.", "Her load is 108%. Selling this loot would free 3,845 burden.", "Stopped to sell in Holtburg at 108% load."), plain);
        foreach (var text in new[] { plain.Doing, plain.Why, plain.Story! })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }

    [Fact]
    public void The_outfit_search_says_why_first_with_the_ground_and_the_count()
    {
        // the counts and names stand for what the station reads from the live state
        var lines = new[]
        {
            AutopilotPlain.OutfitWorn("Crater Caves", 3),
            AutopilotPlain.OutfitWorn("Crater Caves", 1),
            AutopilotPlain.OutfitFetched("Crater Caves", "Koji the Enchanter", 2),
            AutopilotPlain.OutfitFetched("Crater Caves", null, 1),
            AutopilotPlain.OutfitUndone("Crater Caves"),
            AutopilotPlain.WardWorn("the Mite Maze", AutopilotPlain.DamageOfWard(68)!, "Frost Ward Ring"),
            AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.SetWorn, 2, 0, "Crater Caves")),
            AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.FetchedFromBot, 2, 0, "Crater Caves")),
            AutopilotPlain.ArmourStory(new ArmourStoreEvent(ArmourStoreEventKind.SwapFailed, 1, 0, "Crater Caves")),
            AutopilotPlain.GearKept(4, "Crater Caves", "Koji the Enchanter"),
            AutopilotPlain.GearLetGo("Studded Leather Boots", "Koji the Enchanter"),
            AutopilotPlain.GearNeverWorks("Kite Shield"),
            AutopilotPlain.GearToVilla("Koji the Enchanter", 2),
            AutopilotPlain.GearTooFar("Gold Necklace", 30),
            AutopilotPlain.GearTrimmedVilla("Gold Necklace", 80),
            AutopilotPlain.GearSpareOutdone("Gold Necklace", "Heavy Necklace"),
            AutopilotPlain.BuffForGear("Arcane Enlightenment Self", "Gold Necklace"),
            AutopilotPlain.GearWeakSpare("Gold Necklace", "Silver Necklace"),
            AutopilotPlain.FoundPieceWorn("Gold Necklace", "Crater Caves"),
            AutopilotPlain.GearTrimmed("Studded Leather Boots", "Koji the Enchanter", 80),
        };
        foreach (var line in lines)
        {
            Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
        }

        Assert.Equal("Her gear for Crater Caves earns more than what she wore: changed 3 pieces.", lines[0]);
        Assert.Equal("Her best gear for Crater Caves was with Koji the Enchanter: took back 2 pieces.", lines[2]);
        Assert.Equal("The creatures of the Mite Maze hit with cold: put on the Frost Ward Ring against it.", lines[5]);
        Assert.Equal(lines[0].Replace("3 pieces", "2 pieces", StringComparison.Ordinal), lines[6]);
        Assert.Equal("Put on the Gold Necklace she just found: her gear for Crater Caves earns more with it.", lines[^2]);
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

    /// <summary>Her portal tie on the HUD: the way back from town by Primary Portal Recall, and the way in that ties at the ground's portal, each says why.</summary>
    [Fact]
    public void The_recall_by_her_portal_tie_and_the_tie_on_the_way_in_say_why()
    {
        var recall = AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.DenTravel, AutopilotState.Trip) with { PortalRecall = true });
        Assert.Equal(new PlainNow("Recalling to Crater Caves.", "Supplies done; her portal tie takes her straight back.", "Started recalling to Crater Caves by her portal tie."), recall);

        var walk = AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.DenTravel, AutopilotState.Trip));
        Assert.Equal("Travelling to Crater Caves.", walk.Doing); // no tie: the walk's words, as before

        var ties = AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RungChange, direction: "out") with { TiesPortal = true });
        Assert.Equal(new PlainNow("Moving to Tusker Retreat.", "She ties to its portal on the way in, so after town she can recall straight back.", "Moving on to Tusker Retreat; tying to its portal on the way in."), ties);
    }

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
                    Facts(state, kind, urgent: true, quest: quest),
                    Facts(state, kind, stopPending: true, quest: quest),
                    Facts(state, kind, AutopilotState.Trip, direction: "out", quest: quest) with { PortalRecall = true },
                    Facts(state, kind, direction: "out", quest: quest) with { TiesPortal = true },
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
        Assert.Equal(new PlainNow("Hunting in Crater Caves.", "Earning experience.", "Back in Crater Caves."), AutopilotPlain.Describe(Facts(AutopilotState.Fight, StationKinds.DenFight, AutopilotState.Buff, hunted: true, left: true)));
        Assert.Null(AutopilotPlain.Describe(Facts(AutopilotState.Fight, StationKinds.DenFight, AutopilotState.Upkeep, hunted: true)).Story); // a heal in place is no news
        Assert.Equal("Left Crater Caves: too dangerous to stay.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome, retreating: true, inGround: true)).Story);
        Assert.Equal("Went home: the next stone's cave cannot be reached from here: home first.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome) with { NextStoneFromHome = true }).Story);
        Assert.Equal("Left Crater Caves: to sell and bank first, then the quest Nen Ai's Errand.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome, inGround: true) with { ErrandAfterHome = "the quest Nen Ai's Errand" }).Story); // an errand called on the ground waits for her visit at home
        Assert.Equal("To sell first, then the quest Nen Ai's Errand.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome, inGround: true) with { ErrandAfterHome = "the quest Nen Ai's Errand", NoBank = true }).Why);
        Assert.Equal("Too dangerous to stay.", AutopilotPlain.Describe(Facts(AutopilotState.Travel, StationKinds.RecallHome, retreating: true) with { ErrandAfterHome = "the quest Nen Ai's Errand" }).Why); // a retreat's reason comes first
        Assert.Equal("In town before heading out: she sells and banks first, then the quest Nen Ai's Errand.", AutopilotPlain.TownStopFirst("the quest Nen Ai's Errand")); // an errand called at home before her stop there
        Assert.Equal("In town before heading out: she sells first, then the quest Nen Ai's Errand.", AutopilotPlain.TownStopFirst("the quest Nen Ai's Errand", banks: false));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.TownStopFirst("the quest Nen Ai's Errand")));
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
    public void A_trip_made_for_a_school_order_says_so_by_the_schools_name()
    {
        var plain = AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Logistics, AutopilotState.Fight, trip: JourneyPlans.TripForced, inGround: true) with { LearnSchool = "War Magic" });

        Assert.Equal(new PlainNow("On a trip to town.", "Ordered to buy every War Magic spell she does not know yet.", "Left Crater Caves: ordered to buy every War Magic spell she does not know yet."), plain);
        foreach (var text in new[] { plain.Doing, plain.Why, plain.Story! })
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }
    }

    [Fact]
    public void A_trip_says_what_called_it_with_its_numbers()
    {
        var taper = new StockLine(0x1234, "Prismatic Taper", 500, 300, 50);
        Assert.Equal("Low on Prismatic Tapers (43 left).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, taper, 43, 300, 0, 0))));
        Assert.Equal("Almost out of Prismatic Tapers (12 left).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Stop, LogisticsCause.StockStop, taper, 12, 50, 0, 0))));
        Assert.Equal("Low on Scarabs of Lead (3 left).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, new StockLine(1, "Scarab of Lead", 10, 5, 1), 3, 5, 0, 0))));
        Assert.Equal("Her pack is too heavy (152% load).", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Burden, null, 0, 0, 152, 150))));
        Assert.Equal("Time to sell after 61 minutes of hunting.", AutopilotPlain.TripReason(Order(LogisticsVerdict.HourUp(61, 60, 120, 150))));
        Assert.Equal("To sell loot (about 3,600 pyreals) and buy supplies.", AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Sale, null, 0, 0, 0, 0) { SalePayout = 3600 })));
        Assert.Equal("Her buffs from the buff bot are running out.", AutopilotPlain.TripReason(Order(LogisticsVerdict.AllWell, "buff-bot")));
        Assert.Equal("Her regular trip to sell loot.", AutopilotPlain.TripReason(null, JourneyPlans.TripForced));
        Assert.Equal("Left Crater Caves: low on Prismatic Tapers (43 left).", AutopilotPlain.Describe(Facts(AutopilotState.Trip, StationKinds.Logistics, AutopilotState.Fight, order: Order(new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, taper, 43, 300, 0, 0)), inGround: true)).Story);

        foreach (var cause in Enum.GetValues<LogisticsCause>())
        {
            var text = AutopilotPlain.TripReason(Order(new LogisticsVerdict(LogisticsKind.Trip, cause, taper, 43, 300, 152, 150)));
            Assert.True(AutopilotPlain.Jargon(text) is null, $"{cause}: jargon in: {text}");
        }

        foreach (var argument in new[] { JourneyPlans.TripForced, JourneyPlans.TripErrandStock, JourneyPlans.TripTopUp, JourneyStations.TripByCounters, null })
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
        Assert.Equal("A quest for levels 1 to 275, done again every 6 days.", AutopilotPlain.QuestWhy(AutopilotScenario.LadderReason(QuestCatalog.Get("monroe-stipend"))));
        Assert.Equal("A quest for levels 80 to 275, done again whenever she can.", AutopilotPlain.QuestWhy(AutopilotScenario.LadderReason(QuestCatalog.Get("diamond-heart-trade"))));
        Assert.Equal("A quest for her level, done again every 20 hours.", AutopilotPlain.QuestWhy(new QuestReason(QuestPurpose.Ladder, AgainSeconds: 72000)));
        Assert.Equal("A quest for her level, done again every day.", AutopilotPlain.QuestWhy(new QuestReason(QuestPurpose.Ladder, AgainSeconds: 86400)));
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

    [Fact]
    public void A_stop_and_every_place_name_read_plain()
    {
        Assert.Equal("She reached her target level.", AutopilotPlain.StopReason("level"));
        Assert.Equal("The run's time is up.", AutopilotPlain.StopReason("minutes"));
        Assert.Equal("Someone asked it to stop.", AutopilotPlain.StopReason("request:key"));
        Assert.Equal("She is short of a required supply.", AutopilotPlain.StopReason("logistics-stop:Prismatic Taper"));
        Assert.Equal("Prismatic Taper stock is low. Her settings say to stop instead of restocking.",
            AutopilotPlain.StopReason(AutopilotRestockRule.StopName(new StockLine(1, "Prismatic Taper", 500, 300, 50))));
        Assert.Equal("Lifestone recall timed out without confirmation.", AutopilotPlain.StopReason(LastResortRule.Stop("timed-out")));
        Assert.Equal("She has no lifestone to recall to.", AutopilotPlain.StopReason(LastResortRule.Stop("no-sanctuary")));
        Assert.Equal("She could not reconnect to the game.", AutopilotPlain.StopReason(AutopilotScenario.ReconnectFailedStop));
        Assert.Equal("Autopilot could not recover from an error.", AutopilotPlain.StopReason("failed:fight:factory"));
        Assert.Equal(AutopilotPlain.SwingsUnanswered, AutopilotPlain.StopReason("failed:fight:" + FightScenario.SwingStalled + ":_the_server_did_not_answer"));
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
        Assert.Equal(("42s", "4m", "1h 05m"), (PlainNumbers.Ago(42), PlainNumbers.Ago(250), PlainNumbers.Ago(3900)));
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

    /// <summary>The clock above the band reads plain: counting, stopped at its level, past it with her level beside it, and a stop time not known.</summary>
    [Theory]
    [InlineData(80, 0L, 1, "Time to Lvl 80: 00:00:00")]
    [InlineData(80, 43_471L, 47, "Time to Lvl 80: 12:04:31")]
    [InlineData(80, 179_739L, 80, "Time to Lvl 80: 49:55:39")]
    [InlineData(80, 179_739L, 82, "Time to Lvl 80: 49:55:39 (now Lvl 82)")]
    [InlineData(80, null, 82, "Time to Lvl 80: not known (now Lvl 82)")]
    [InlineData(10, 400_000L, 10, "Time to Lvl 10: 111:06:40")]
    public void The_clock_to_a_level_reads_plain(int stopLevel, long? seconds, int level, string text)
    {
        var line = AutopilotPlain.Clock(stopLevel, seconds, level);
        Assert.Equal(text, line);
        Assert.True(AutopilotPlain.Jargon(line) is null, $"jargon '{AutopilotPlain.Jargon(line)}' in: {line}");
    }

    [Theory]
    [InlineData(800, 600, 500, null, 20, 180, 476)] // the dat layout's chat at 800x600: (0,500); no timer
    [InlineData(800, 600, 500, 60, 64, 180, 432)] // the video timer under the indicators: the band starts under it
    [InlineData(1280, 720, 620, null, 20, 240, 596)] // 1280 wide: the widest panel
    [InlineData(1920, 1080, 678, 60, 64, 240, 610)] // --video-chat at 1080: the chat's top at 678
    public void The_band_runs_from_the_timer_or_the_indicators_down_to_the_chat(int width, int height, int chatTop, int? timerBottom, int top, int panelWidth, int panelHeight)
    {
        var band = AutopilotHudPlace.Band(width, height, (4, 4, 120, 12), (0, chatTop, 410, height - chatTop), timerBottom, 150);
        Assert.Equal((4, top, panelWidth, panelHeight), band);
    }

    [Fact]
    public void The_band_is_as_wide_as_the_indicators_or_the_timer_within_its_limits_the_widest_from_1280_and_hides_when_short()
    {
        Assert.Equal(220, AutopilotHudPlace.Band(800, 600, (4, 4, 220, 12), null, null, 0)!.Value.Width);
        Assert.Equal(AutopilotHudPlace.MaxWidth, AutopilotHudPlace.Band(800, 600, (4, 4, 400, 12), null, null, 0)!.Value.Width);
        Assert.Equal(200, AutopilotHudPlace.Band(800, 600, (4, 4, 100, 12), null, null, 200)!.Value.Width);
        Assert.Equal(AutopilotHudPlace.MinWidth, AutopilotHudPlace.Band(AutopilotHudPlace.WideFrom - 1, 720, (4, 4, 120, 12), null, null, 0)!.Value.Width);
        Assert.Equal(AutopilotHudPlace.MaxWidth, AutopilotHudPlace.Band(AutopilotHudPlace.WideFrom, 720, (4, 4, 120, 12), null, null, 0)!.Value.Width);
        Assert.Equal(600 - 20 - 4, AutopilotHudPlace.Band(800, 600, (4, 4, 120, 12), (600, 300, 200, 300), null, 0)!.Value.Height); // a chat moved to the right is not under the band
        Assert.Null(AutopilotHudPlace.Band(800, 600, (4, 4, 120, 12), (0, 100, 410, 500), null, 0)); // 76 px: too short
    }

    [Theory]
    [InlineData(AttackHeight.High, "high swings")]
    [InlineData(AttackHeight.Medium, "swings at the middle")]
    [InlineData(AttackHeight.Low, "low swings")]
    public void A_fight_with_a_weapon_in_hand_names_the_swings_and_the_walk_up_to_the_creature(AttackHeight height, string swings)
    {
        var input = Input(AutopilotMode.Running) with { TargetName = "Armored Tusker", TargetHealth = 0.62f, SpellName = AutopilotPlain.SwingsAt(height) };
        var fighting = AutopilotHudModel.Format(input).Now;
        var walking = AutopilotHudModel.Format(input with { ClosesIn = true, SpellName = null }).Now;
        Assert.Equal($"Hunting in Crater Caves.\nFighting an Armored Tusker (62%) with {swings}.", fighting);
        Assert.Equal("Hunting in Crater Caves.\nWalking up to an Armored Tusker (62%), to swing at it.", walking);
        Assert.All([fighting, walking, AutopilotPlain.SwingsUnanswered], text => Assert.Null(AutopilotPlain.Jargon(text)));
    }

    [Fact]
    public void Right_now_times_the_task_names_the_target_its_health_the_spell_and_who_attacks_her()
    {
        var input = Input(AutopilotMode.Running) with { TargetName = "Armored Tusker", TargetHealth = 0.62f };
        var view = AutopilotHudModel.Format(input);
        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker (62%).", view.Now); // no start time read: no timer
        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker.", AutopilotHudModel.Format(input with { TargetHealth = null }).Now); // no health read: no share
        Assert.Equal(["Hunting in Crater Caves.", "Fighting an Armored Tusker (62%) with Flame Bolt VI.", "3 creatures are attacking her."], AutopilotHudModel.Format(input with { SpellName = "Flame Bolt VI", Attackers = 3 }).NowLines);
        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker with Flame Bolt VI.", AutopilotHudModel.Format(input with { TargetHealth = null, SpellName = "Flame Bolt VI", Attackers = 1 }).Now); // her target is the one attacker
        Assert.Equal("Hunting in Crater Caves.\n1 creature is attacking her.", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Attackers = 1 }).Now);
        Assert.Equal("Hunting in Crater Caves.\n2 creatures are attacking her.", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Attackers = 2, SpellName = "Flame Bolt VI" }).Now); // no target: no spell
        Assert.Equal("Right now", view.NowHeading); // no start time read: no timer
        var timed = AutopilotHudModel.Format(Input(AutopilotMode.Running) with { PlainSince = 1010 - 735 });
        Assert.Equal("Hunting in Crater Caves.", timed.Now); // the timer is in the heading, not the body
        Assert.Equal("Right now  00:12:15", timed.NowHeading);
        Assert.Equal("Right now  01:02:05", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { PlainSince = 1010 - 3725 }).NowHeading);
        Assert.Equal("Right now  00:00:10", AutopilotHudModel.Format(Input(AutopilotMode.Running) with { PlainSince = 1000 }).NowHeading);
        Assert.Equal("123:00:01", AutopilotHudModel.Clock((123 * 3600) + 1));
        Assert.Equal("00:00:00", AutopilotHudModel.Clock(-5));

        Assert.Equal("Earning experience.", view.Why);
        var paused = AutopilotHudModel.Format(Input(AutopilotMode.Interrupted));
        Assert.Equal("Autopilot: paused", paused.Title);
        Assert.StartsWith("You have the controls.", paused.Why, StringComparison.Ordinal);
        Assert.Equal(["Back to town when Prismatic Tapers drop under 300 (412 left).", "Stops at level 80."], view.NextLines);
        Assert.Empty(AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Next = [] }).NextLines);
        Assert.Equal(["10s  Back in Crater Caves.", "7m  Left Crater Caves: low on Prismatic Tapers (43 left)."], view.Story);
        Assert.Empty(AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Story = [] }).Story);
    }

    [Theory]
    [InlineData(AutopilotMode.Interrupted)]
    [InlineData(AutopilotMode.Halted)]
    [InlineData(AutopilotMode.Done)]
    public void Inactive_modes_drop_the_old_combat_clock_predictions_and_shop_plans(AutopilotMode mode)
    {
        var input = Busy() with { Mode = mode };
        var view = AutopilotHudModel.Format(input);
        Assert.Equal("Right now", view.NowHeading);
        Assert.Single(view.NowLines);
        Assert.Empty(view.NextLines);
        Assert.Empty(view.SuppliesLines);
        Assert.DoesNotContain("XP/hr", view.Progress, StringComparison.Ordinal);
        Assert.Contains("412 kills, 1 death.", view.ProgressLines);
        Assert.NotEmpty(view.Story);
    }

    [Fact]
    public void A_stop_request_replaces_the_schedule_but_keeps_the_live_action()
    {
        var view = AutopilotHudModel.Format(Busy() with { Mode = AutopilotMode.Stopping });
        Assert.Contains("Armored Tusker", view.Now, StringComparison.Ordinal);
        Assert.Equal("Stopping at the next safe point.", Assert.Single(view.NextLines));
        Assert.Empty(view.SuppliesLines);
        Assert.DoesNotContain("Est.", view.Progress, StringComparison.Ordinal);
        Assert.Equal(20, AutopilotHudFit.Keep([[10], [], [], [], [], []], 10, 4, 20).Height);
    }

    [Fact]
    public void The_health_of_a_living_target_never_rounds_to_zero_and_unread_health_is_omitted()
    {
        Assert.Contains("(1%)", AutopilotHudModel.Format(Busy() with { TargetHealth = 0.001f }).Now, StringComparison.Ordinal);
        Assert.DoesNotContain("%", AutopilotHudModel.Format(Busy() with { TargetHealth = float.NaN }).Now, StringComparison.Ordinal);
    }

    private static readonly HudProgress Run = new(LevelShare: 0.62, XpPerHour: 840_000, KillsPerHour: 95, Kills: 412, Deaths: 1, VitaePercent: 5, VitaeXpOwed: 120_000, RunSeconds: 7800);

    [Fact]
    public void Progress_says_only_what_was_read_most_telling_first_and_supplies_come_as_given()
    {
        var full = Input(AutopilotMode.Running) with { XpToNext = 1_190_000, Progress = Run };
        Assert.Equal(
            ["Level 38 (62%): 1.2M XP left.", "840k XP/hr. Est. 1h 25m to level 39.", "Vitae 5%: 120k XP to clear.", "412 kills (95 an hour), 1 death.", "Run time 2h 10m. Goal: level 80."],
            AutopilotHudModel.Format(full).ProgressLines); // 1,190,000 xp at 840,000 an hour: 5,100 s

        (AutopilotHudInput Input, string[] Lines)[] cases =
        [
            (Input(AutopilotMode.Running), ["Level 38: 1.2M XP left.", "Goal: level 80."]), // nothing of the run read: what is known
            (Input(AutopilotMode.Running) with { StopLevel = 0 }, ["Level 38: 1.2M XP left."]),
            (Input(AutopilotMode.Running) with { Level = 80 }, ["Level 80: 1.2M XP left.", "Reached her goal: level 80."]),
            (Input(AutopilotMode.Running) with { Level = 81, XpToNext = null }, ["Level 81.", "Reached her goal: level 80."]),
            (Input(AutopilotMode.Running) with { Level = 0, XpToNext = null, StopLevel = 0 }, []),
            (full with { XpToNext = null, Progress = Run with { VitaeXpOwed = null } }, ["Level 38 (62%).", "840k XP/hr.", "Vitae 5%.", "412 kills (95 an hour), 1 death.", "Run time 2h 10m. Goal: level 80."]),
            (full with { Progress = Run with { XpPerHour = null, KillsPerHour = null, Kills = 0, Deaths = 0, VitaePercent = null, RunSeconds = 30 } }, ["Level 38 (62%): 1.2M XP left.", "No kills yet, no deaths.", "Run time 30s. Goal: level 80."]),
            (full with { Mode = AutopilotMode.Interrupted, Progress = Run with { XpPerHour = null, Kills = 1, KillsPerHour = null, Deaths = 2, VitaePercent = null, RunSeconds = 720 } }, ["Level 38 (62%): 1.2M XP left.", "1 kill, 2 deaths.", "Run time 12m. Goal: level 80."]), // paused: no pace is being measured
            (full with { StopLevel = 0, Progress = Run with { LevelShare = 0.999, XpPerHour = 0, Kills = 1_204, KillsPerHour = null, Deaths = 0, VitaePercent = null } }, ["Level 38 (99%): 1.2M XP left.", "1,204 kills, no deaths.", "Run time 2h 10m."]), // a level nearly done never reads 100%
        ];
        foreach (var (input, lines) in cases)
        {
            Assert.Equal(lines, AutopilotHudModel.Format(input).ProgressLines);
        }

        Assert.Empty(AutopilotHudModel.Format(Input(AutopilotMode.Running)).SuppliesLines);
        Assert.Equal(Supplies, AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Supplies = Supplies }).SuppliesLines);
        Assert.Equal(string.Join("\n", Supplies), AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Supplies = Supplies }).Supplies);
    }

    [Theory]
    [InlineData(1, "Rare: Zefir's Crystal", "Rare found!")]
    [InlineData(3, "3 rares found", "3 rares found")]
    public void The_rare_notice_names_one_find_or_counts_them_in_plain_words(int count, string notice, string brief)
    {
        var view = AutopilotHudModel.Format(Input(AutopilotMode.Running) with { Rares = [.. Enumerable.Repeat("Zefir's Crystal", count)] });

        Assert.Equal((notice, brief), (view.Notice, view.ShortNotice));
        Assert.Null(AutopilotPlain.Jargon(view.Notice));
    }

    [Fact]
    public void Every_sentence_the_view_builds_passes_the_jargon_check()
    {
        var full = Busy();
        var progress = new[]
        {
            Run, Run with { XpPerHour = null, KillsPerHour = null, VitaeXpOwed = null }, Run with { XpPerHour = 0, Kills = 0, Deaths = 0, VitaePercent = null, RunSeconds = 20 },
            Run with { Kills = 1, Deaths = 3, RunSeconds = 400_000 },
        };
        var inputs = new List<AutopilotHudInput>();
        foreach (var mode in Enum.GetValues<AutopilotMode>())
        {
            foreach (var p in progress)
            {
                inputs.Add(full with { Mode = mode, Progress = p });
                inputs.Add(full with { Mode = mode, Progress = p, XpToNext = null, Level = 0, StopLevel = 0 });
                inputs.Add(full with { Mode = mode, Progress = p, Level = 80 });
            }

            inputs.Add(full with { Mode = mode, Progress = null, TargetHealth = null, SpellName = null, Attackers = 1 });
            inputs.Add(full with { Mode = mode, Progress = null, TargetName = null, Attackers = 1, Supplies = null, Next = [], Story = [] });
            inputs.Add(full with { Mode = mode, Progress = null, Level = 0, XpToNext = null, StopLevel = 0, PlainSince = null });
        }

        foreach (var input in inputs)
        {
            var view = AutopilotHudModel.Format(input);
            foreach (var text in new[] { view.Title, view.NowHeading }.Concat(Enumerable.Range(0, AutopilotHudFit.Sections).SelectMany(s => view.Lines(s))))
            {
                Assert.False(string.IsNullOrWhiteSpace(text));
                Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
            }
        }
    }

    [Fact]
    public void The_fit_cuts_in_its_order_keeps_its_floors_and_never_keeps_less_with_more_room()
    {
        // Six sections of 10 px lines: right now 3, why 1, up next 3, progress 5, supplies 6, the story 8; headings 10, gaps 4. Everything: 6 headings, 26 lines and 5 gaps, 340 px.
        int[] counts = [3, 1, 3, 5, 6, 8];
        var even = counts.Select(n => (IReadOnlyList<int>)Enumerable.Repeat(10, n).ToArray()).ToArray();
        (int Room, int[] Kept, int Height, bool Clipped)[] table =
        [
            (1000, [3, 1, 3, 5, 6, 8], 340, false),
            (339, [3, 1, 3, 5, 6, 7], 330, false), // the story keeps its newest lines that fit
            (290, [3, 1, 3, 5, 6, 3], 290, false),
            (289, [3, 1, 3, 5, 5, 3], 280, false), // supplies lose a line at a time, down to 2
            (259, [3, 1, 3, 5, 2, 3], 250, false),
            (249, [3, 1, 3, 4, 2, 3], 240, false), // then progress, down to 2
            (229, [3, 1, 3, 2, 2, 3], 220, false),
            (219, [3, 1, 2, 2, 2, 3], 210, false), // up next to 2
            (209, [3, 1, 2, 2, 2, 2], 200, false), // the story to 2, then 1
            (199, [3, 1, 2, 2, 2, 1], 190, false),
            (189, [2, 1, 2, 2, 2, 1], 180, false), // right now to 1
            (179, [1, 1, 2, 2, 2, 1], 170, false),
            (169, [1, 1, 2, 2, 2, 0], 146, false), // the story hidden, its heading and gap too
            (145, [1, 1, 2, 2, 1, 0], 136, false), // supplies to 1, then hidden
            (135, [1, 1, 2, 2, 0, 0], 112, false),
            (111, [1, 1, 2, 1, 0, 0], 102, false), // progress to 1, then hidden
            (101, [1, 1, 2, 0, 0, 0], 78, false),
            (77, [1, 1, 2, 0, 0, 0], 78, true), // nothing left to cut: the window clips
        ];
        foreach (var (room, kept, height, clipped) in table)
        {
            var fit = AutopilotHudFit.Keep(even, 10, 4, room);
            Assert.True(kept.SequenceEqual(fit.Kept), $"room {room}: kept {string.Join(",", fit.Kept)}, wanted {string.Join(",", kept)}");
            Assert.Equal((height, clipped), (fit.Height, fit.Clipped));
        }

        // A wrapped line counts its whole height: the 30 px second story line does not fit the 19 px the first leaves.
        Assert.Equal(1, AutopilotHudFit.Keep([[10], [10], [10], [10], [10], [10, 30]], 10, 4, 6 * 20 + 20 + 29).Kept[AutopilotHudFit.Story]);

        // The floors and more-room-never-less, over the table's layout and seeded layouts of mixed heights.
        var random = new Random(212);
        var layouts = new List<IReadOnlyList<int>[]> { even };
        for (var i = 0; i < 40; i++)
        {
            layouts.Add(Enumerable.Range(0, AutopilotHudFit.Sections).Select(_ => (IReadOnlyList<int>)Enumerable.Range(0, random.Next(1, 9)).Select(_ => 10 * random.Next(1, 4)).ToArray()).ToArray());
        }

        foreach (var layout in layouts)
        {
            int[]? before = null;
            for (var room = 0; room <= 500; room++)
            {
                var fit = AutopilotHudFit.Keep(layout, 10, 4, room);
                Assert.Equal(layout[AutopilotHudFit.Why].Count, fit.Kept[AutopilotHudFit.Why]); // why is never cut
                Assert.InRange(fit.Kept[AutopilotHudFit.Now], 1, layout[AutopilotHudFit.Now].Count);
                Assert.InRange(fit.Kept[AutopilotHudFit.Next], Math.Min(2, layout[AutopilotHudFit.Next].Count), layout[AutopilotHudFit.Next].Count);
                Assert.Equal(AutopilotHudFit.Height(layout, fit.Kept, 10, 4), fit.Height);
                Assert.True(fit.Clipped || fit.Height <= room, $"room {room}: {fit.Height} px kept");
                if (before is not null)
                {
                    for (var s = 0; s < AutopilotHudFit.Sections; s++)
                    {
                        Assert.True(fit.Kept[s] >= before[s], $"room {room}, section {s}: {fit.Kept[s]} lines kept, {before[s]} with a pixel less");
                    }
                }

                before = [.. fit.Kept];
            }
        }
    }

    private static readonly string[] Supplies =
    [
        "18 Prismatic Tapers (town under 25).", "Pack 62% (town over 85%), 31 slots free.", "48,210 pyreals.", "1 Mana Potion.", "50 Platinum Scarabs.",
    ];

    private static AutopilotHudInput Input(AutopilotMode mode) => new(
        mode,
        new PlainNow("Hunting in Crater Caves.", "Earning experience.", "Back in Crater Caves."),
        null,
        null,
        ["Back to town when Prismatic Tapers drop under 300 (412 left).", "Stops at level 80."],
        80,
        38,
        1_234_567,
        [new StoryEntry(1000, "Back in Crater Caves."), new StoryEntry(580, "Left Crater Caves: low on Prismatic Tapers (43 left).")],
        1010);

    // ------------------------------------------------------------------ dats

    private sealed class FakeFeed(AutopilotHudInput input) : IAutopilotHudFeed
    {
        public AutopilotMode Mode { get; set; } = input.Mode;

        public long StoryVersion => 1;

        public event Action? Changed;

        public AutopilotHudInput Read() => input with { Mode = Mode, Rares = Dismissed ? null : input.Rares };

        public bool Dismissed { get; private set; }

        public void DismissRares() => Dismissed = true;

        public void Raise() => Changed?.Invoke();
    }

    /// <summary>A fight in progress with every field filled: layout test data only, not numbers of the game.</summary>
    private static AutopilotHudInput Busy()
    {
        string[] lines =
        [
            "Back in Crater Caves.", "Bought 1,000 Prismatic Tapers in Uziz.", "Left Crater Caves: low on Prismatic Tapers (18 left).", "Reached level 38.",
            "Started hunting in Crater Caves.", "Went to Uziz for Platinum Scarabs: 0 left to pay the buff bot.", "Her gear for Crater Caves earns more than what she wore: changed 3 pieces.", "Moving on to Crater Caves.",
        ];
        const double backInCaves = 4010 - 735;
        var story = lines.Select((text, i) => new StoryEntry(backInCaves - (i * 300), text)).ToList();
        return Input(AutopilotMode.Running) with
        {
            TargetName = "Armored Tusker",
            TargetHealth = 0.62f,
            SpellName = "Flame Bolt VI",
            Attackers = 3,
            Next = ["A trip to town is due: low on Prismatic Tapers (18 left). She waits for a break in the fight.", "Stops at level 80."],
            XpToNext = 1_190_000,
            Progress = Run,
            Supplies = Supplies,
            Story = story,
            Now = 4010,
            PlainSince = backInCaves,
        };
    }

    [RequiresLocalDatsTheory]
    [InlineData(800, 600, new[] { 3, 1, 2, 2, 2, 2 })] // 180 px wide: the long lines wrap, so supplies, progress and the story are cut
    [InlineData(1280, 720, new[] { 3, 1, 2, 2, 2, 2 })] // 240 px wide over the chat's default place, 266 tall here: a band of 416, so two lines each of progress, supplies and the story
    public void Over_the_dats_the_window_shows_in_its_band_and_fits_its_sections_to_it(int width, int height, int[] kept)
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

        output.WriteLine($"{width}x{height}: the HUD at ({window.Box.X0}, {window.Box.Y0}) {window.Box.Width}x{window.Box.Height}; kept {string.Join(",", hud.Kept)}; bodies {string.Join(",", hud.BodyHeights)} px");
        Assert.False(hud.Clipped);
        Assert.Equal(kept, hud.Kept);
        for (var s = 0; s < AutopilotHud.Sections; s++)
        {
            var heading = (UiTextElement)window.GetChildRecursive(AutopilotHud.FirstHeadingId + (uint)s)!;
            var body = (UiTextElement)window.GetChildRecursive(AutopilotHud.FirstBodyId + (uint)s)!;
            Assert.Equal(kept[s] > 0, heading.Visible && body.Visible);
            if (kept[s] == 0)
            {
                continue;
            }

            // The section's lines joined by hard breaks lay out as tall as their heights measured one by one.
            Assert.Equal(string.Join("\n", hud.View!.Lines(s).Take(kept[s])), body.Text);
            body.RecalculateGlyphList();
            Assert.Equal(hud.BodyHeights[s], body.Glyphs.Lines.Sum(l => l.Height));
            Assert.True(body.Box.Y0 + hud.BodyHeights[s] <= window.Box.Height - AutopilotHud.Pad, $"section {s} ends at {body.Box.Y0 + hud.BodyHeights[s]} in a window {window.Box.Height} tall");
        }

        Assert.Equal("Hunting in Crater Caves.\nFighting an Armored Tusker (62%) with Flame Bolt VI.\n3 creatures are attacking her.", (window.GetChildRecursive(AutopilotHud.FirstBodyId) as UiTextElement)!.Text);
        Assert.Equal("Right now  00:12:15", (window.GetChildRecursive(AutopilotHud.FirstHeadingId) as UiTextElement)!.Text);
        if (UiReviewFrames.Save(rig, fixture, $"autopilot-hud-{width}x{height}", width, height) is { } frame)
        {
            output.WriteLine($"wrote {frame}");
        }

        // the rare notice: at the right end of the title line, gone when clicked
        var title = (UiTextElement)window.GetChildRecursive(AutopilotHud.TitleId)!;
        var notice = (UiTextElement)window.GetChildRecursive(AutopilotHud.NoticeId)!;
        Assert.False(notice.Visible);
        var found = new FakeFeed(Busy() with { Rares = ["Zefir's Crystal"] });
        hud.Wire(found);
        rig.Frame();
        Assert.True(notice.Visible);
        Assert.Contains(notice.Text, (string[])["Rare: Zefir's Crystal", "Rare found!"]);
        Assert.Equal(title.Box.Y0, notice.Box.Y0);
        Assert.Equal(window.Box.Width - AutopilotHud.Pad, notice.Box.X0 + notice.Box.Width);
        output.WriteLine($"{width}x{height}: the notice '{notice.Text}' at x {notice.Box.X0}, {notice.Box.Width} wide");
        if (UiReviewFrames.Save(rig, fixture, $"autopilot-hud-rare-{width}x{height}", width, height) is { } noticed)
        {
            output.WriteLine($"wrote {noticed}");
        }

        rig.Click(notice);
        rig.Frame();
        Assert.True(found.Dismissed);
        Assert.False(notice.Visible);
        hud.Wire(feed);
        rig.Frame();

        hud.Toggle();
        rig.Frame();
        Assert.False(hud.IsShown); // the Apps key hid it
        hud.Toggle();
        feed.Mode = AutopilotMode.Interrupted;
        feed.Raise();
        rig.Frame();
        Assert.Equal(0, hud.Kept[AutopilotHudFit.Next]);
        Assert.Equal(0, hud.Kept[AutopilotHudFit.Supplies]);
        Assert.False(window.GetChildRecursive(AutopilotHud.FirstHeadingId + AutopilotHudFit.Next)!.Visible);
        Assert.Equal("Right now", hud.View!.NowHeading);
        feed.Mode = AutopilotMode.Running;
        feed.Raise();
        rig.Frame();
        Assert.Equal(kept, hud.Kept);

        feed.Mode = AutopilotMode.Off;
        rig.Frame();
        Assert.False(hud.IsShown); // the dial is off
    }
}
