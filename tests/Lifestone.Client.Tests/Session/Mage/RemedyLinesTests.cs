using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What the swordsman carries to heal himself and to drink: which ware and how many, when a trip is due for it, and what a sale leaves him (docs/hazzard.md, "What he carries").</summary>
public sealed class RemedyLinesTests
{
    private const uint Handy = 628, Adept = 629, Gifted = 630, Peerless = 632, Treated = 9229, Tincture = 27326, PotionOfHealing = 377;
    private const string Cave = "tusker-cave"; // home Holtburg, whose healer sells the first two kits
    private const string Lodge = "tusker-lodge"; // home Holtburg too, and a trip may spend 60 percent of the purse
    private const string Temple = "tusker-temple-fort-tethana"; // whose healer sells five

    // his Healing and health at level 6 on his own buffs, at 40 with a Healing of 160, and at 60 under the buff bot's round (tools/fight-sim.ps1 her)
    [Theory]
    [InlineData(90, 24, 0, "Handy Healing Kit", false)]
    [InlineData(90, 24, 100, "Handy Healing Kit", true)]
    [InlineData(90, 24, 400, "Adept Healing Kit", true)]
    [InlineData(90, 24, 20_000, "Gifted Healing Kit", true)]
    [InlineData(160, 171, 0, "Handy Healing Kit", false)]
    [InlineData(160, 171, 100, "Handy Healing Kit", true)]
    [InlineData(160, 171, 400, "Adept Healing Kit", true)]
    [InlineData(160, 171, 20_000, "Gifted Healing Kit", true)] // a hundred points on the skill beat the Peerless kit's larger heal
    [InlineData(318, 207, 0, "Handy Healing Kit", false)]
    [InlineData(318, 207, 400, "Adept Healing Kit", true)]
    [InlineData(318, 207, 3_000, "Excellent Healing Kit", true)]
    [InlineData(318, 207, 20_000, "Peerless Healing Kit", true)]
    public void The_kit_he_buys_follows_his_skill_and_what_the_trip_may_spend(int healing, int health, long budget, string kit, bool paid)
    {
        var him = new RemedyBuyer(healing, false, (uint)health, 100);
        var choice = RemedyPick.Choose(RemedyKind.Kit, GroundCatalog.Get(Temple), in him, CharacterRole.Fighter.Remedies!, null, 0, default, budget, callsTrips: true)!.Value;

        Assert.Equal((kit, paid), (choice.Ware.Name, choice.Paid));
    }

    /// <summary>Healing 160 at 102 of 171 health, where he heals: 69 missing are a difficulty of 152 in a fight, against (160 + boost) x 1.1 (Healer.cs DoSkillCheck), on the 0.03 curve.</summary>
    [Theory]
    [InlineData(Gifted, 286, 23.6)]
    [InlineData(Peerless, 198, 23.3)]
    [InlineData(Treated, 204, 24.4)]
    public void A_kit_is_weighed_by_its_chance_at_the_health_he_heals_at(uint wcid, int skill, double healedASecond)
    {
        var him = new RemedyBuyer(160, false, 171, 218);
        var use = RemedyPick.UseOf(HealerCatalog.Default.Ware(wcid)!, in him);

        Assert.Equal(102u, RemedyPick.At(in him).Health);
        Assert.Equal(1 - (1 / (1 + Math.Exp(0.03 * (skill - 152)))), use.Chance, 3);
        Assert.Equal(healedASecond, HealPick.Sustained(use), 1);
    }

    /// <summary>An hour and a quarter of the model's hour (23 times his 61 health) is 71 uses that heal 25, so 3 kits of 25 and the one the trip line keeps.</summary>
    [Fact]
    public void What_he_used_an_hour_sizes_the_stock_and_never_under_the_models_hour()
    {
        var him = new Him();
        Assert.Equal((Adept, 4), him.Kits());
        Assert.False(him.Counters.RemedyLines!.IsMeasured);

        PackRoomMemory.For(him.State).Carry(new SupplyUse(Cave, 12, 60, new Dictionary<uint, int> { [Adept] = 100, [Handy] = 20, [Tincture] = 9 }, 1));
        Assert.Equal((Adept, 7), him.Kits()); // 150 uses of either kit in 75 minutes
        Assert.Equal((Tincture, 12), him.Choice(RemedyKind.Stamina)); // 540 stamina an hour, 675 in 75 minutes
        Assert.True(him.Counters.RemedyLines!.IsMeasured);

        PackRoomMemory.For(him.State).Carry(new SupplyUse(Cave, 12, 60, new Dictionary<uint, int>(), 2));
        Assert.Equal((Adept, 4), him.Kits());
    }

    /// <summary>The Academy's kit, one from a shop elsewhere and two that quests give: no healer of his sells them, and their uses are his use of kits all the same.</summary>
    [Theory]
    [InlineData(13233)]
    [InlineData(22449)]
    [InlineData(27671)]
    [InlineData(43479)]
    public void The_uses_of_a_kit_he_was_given_size_the_stock_too(uint wcid)
    {
        var him = new Him();
        PackRoomMemory.For(him.State).Carry(new SupplyUse(Cave, 12, 60, new Dictionary<uint, int> { [wcid] = 120 }, 1));

        Assert.Equal((Adept, 7), him.Kits());
    }

    [Theory]
    [InlineData("own", 4, 1)]
    [InlineData("9", 9, 1)]
    [InlineData("1", 1, 1)]
    [InlineData("0", 0, 0)]
    public void His_settings_file_may_say_how_many(string word, int keep, int tripUnder)
    {
        var him = new Him();
        him.State.Policy = Policies.Of("plays_as = fighter", "healing_kits_to_carry = " + word);
        him.Drinks(Tincture, 1);
        him.Check();

        var kits = him.Counters.RemedyLines!.Choice(RemedyKind.Kit)!.Value;
        Assert.Equal((keep, tripUnder), (kits.Keep, kits.TripUnder));

        // with no kits to carry the drinks are what heals him, and they call the trip
        var verdict = him.Check();
        Assert.Equal((LogisticsKind.Trip, true, keep == 0 ? PotionOfHealing : Adept), (verdict.Kind, verdict.IsUnderStop, verdict.Line?.Wcid ?? 0));
        him.Drinks(PotionOfHealing, 1);
        Assert.Equal((keep > 0, false), (him.Check().IsTrip, him.Check().IsUnderStop));
    }

    // the kits' trip line is half of one kit's 25 uses; the health drinks call no trip of their own, and what is left to heal with decides how fast he leaves
    [Theory]
    [InlineData(13, 0, false, false, null)]
    [InlineData(12, 1, true, false, "healing kits nearly used up (12 uses left).")]
    [InlineData(1, 0, true, false, "healing kits nearly used up (1 use left).")]
    [InlineData(0, 1, true, false, "out of healing kits.")]
    [InlineData(0, 0, true, true, "out of healing kits and health drinks.")]
    public void A_trip_is_due_under_half_a_kit_and_presses_with_nothing_left_to_heal_with(int uses, int healthDrinks, bool trip, bool presses, string? why)
    {
        var him = new Him();
        him.Kit(Adept, uses);
        him.Drinks(Tincture, 1);
        him.Drinks(PotionOfHealing, healthDrinks);
        var verdict = him.Check();

        Assert.Equal((trip, presses), (verdict.IsTrip, verdict.IsUnderStop));
        if (why is not null)
        {
            var said = AutopilotPlain.TripDue(verdict, default);
            Assert.Equal("A trip to town is due: " + why, said);
            Assert.Null(AutopilotPlain.Jargon(said));
        }
    }

    /// <summary>With no stamina his kits heal nothing. So with the last stamina drink gone he goes for more, kits or not, and never in a hurry. A purse that pays none calls no trip, and neither does the 0 of his settings file.</summary>
    [Theory]
    [InlineData(0, 10_000, "own", true)]
    [InlineData(1, 10_000, "own", false)]
    [InlineData(0, 0, "own", false)]
    [InlineData(0, 10_000, "0", false)]
    public void The_last_stamina_drink_gone_calls_a_trip_by_itself(int drinks, int coins, string word, bool trip)
    {
        var him = new Him(coins);
        him.State.Policy = Policies.Of("plays_as = fighter", "stamina_drinks_to_carry = " + word);
        for (var kit = 0; kit < 4; kit++)
        {
            him.Kit(Adept, 25);
        }

        him.Drinks(Tincture, drinks);
        him.Drinks(PotionOfHealing, 2);
        var verdict = him.Check();

        Assert.Equal((trip, false), (verdict.IsTrip, verdict.IsUnderStop));
        if (trip)
        {
            var said = AutopilotPlain.TripDue(verdict, default);
            Assert.Equal("A trip to town is due: low on Stamina Tinctures (0 left).", said);
            Assert.Null(AutopilotPlain.Jargon(said));
        }
    }

    /// <summary>A visit buys the two kits he lacks of four first. The drinks call no trip until his purse pays three of them too, which lift their line clear.</summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    public void The_drinks_wait_for_the_coin_that_the_kits_leave(int more, bool trip)
    {
        var ground = new Him().Ground;
        var both = (2 * ground.SupplyPriceOf(Adept)!.Value) + (3 * ground.SupplyPriceOf(Tincture)!.Value);
        var him = new Him(both + more);
        him.Kit(Adept, 25);
        him.Kit(Adept, 25);

        Assert.Equal(trip, him.Check().IsTrip);
        Assert.Equal(((Adept, 4), (Tincture, 4)), (him.Kits(), him.Choice(RemedyKind.Stamina)));
        var line = him.Counters.LineCount - RemedyLines.Kinds.Count + 1;
        Assert.Equal(trip ? (StockCall.Due, 0L) : (StockCall.HeldBack, both), (him.Counters.OutlookOf(line).Call, him.Counters.HeldBackCoin(line)));
    }

    [Fact]
    public void A_fight_that_asked_for_no_heal_hurries_nobody_home()
    {
        var him = new Him();
        PackRoomMemory.For(him.State).Carry(new SupplyUse(Cave, 12, 60, new Dictionary<uint, int> { [Tincture] = 2 }, 1));

        Assert.Equal((true, false), (him.Check().IsTrip, him.Check().IsUnderStop));
    }

    /// <summary>His last ground asked for no heal. That says nothing of this one, so with nothing left he goes at once; what the last one took still sizes the stock.</summary>
    [Fact]
    public void Another_grounds_fights_do_not_say_that_these_need_no_heal()
    {
        var him = new Him();
        PackRoomMemory.For(him.State).Carry(new SupplyUse("holtburg-redoubt", 12, 60, new Dictionary<uint, int> { [Tincture] = 9 }, 1));

        Assert.Equal((true, true), (him.Check().IsTrip, him.Check().IsUnderStop));
        Assert.Equal((Tincture, 12), him.Choice(RemedyKind.Stamina));
        Assert.Contains(him.Counters.RemedyLines!.Why(), w => w.EndsWith("measured 540.0 points an hour on holtburg-redoubt", StringComparison.Ordinal));
    }

    /// <summary>The least a trip is worth is three of the cheapest kit: of the five he keeps, the one of the trip line and half of the other four.</summary>
    [Fact]
    public void No_trip_is_called_that_his_purse_cannot_use()
    {
        var kit = new Him().Ground.SupplyPriceOf(Handy)!.Value;
        Assert.Equal(Enumerable.Repeat(LogisticsKind.None, 3 * kit).Append(LogisticsKind.Trip), Enumerable.Range(0, (3 * kit) + 1).Select(coins => new Him(coins).Check().Kind));

        var poor = new Him((3 * kit) - 1);
        poor.Check();
        Assert.Equal((Handy, 5, false), poor.Counters.RemedyLines!.Choice(RemedyKind.Kit) is { } c ? (c.Ware.Wcid, c.Keep, c.Paid) : default);
        Assert.Equal(StockCall.HeldBack, poor.Counters.OutlookOf(poor.Counters.LineCount - RemedyLines.Kinds.Count).Call);
        Assert.Equal(3 * kit, poor.Counters.HeldBackCoin(poor.Counters.LineCount - RemedyLines.Kinds.Count));
    }

    /// <summary>
    /// Three Handy kits cost 42. With a health drink left the Lodge's trip may spend 60 percent, so it goes from 70 pyreals, and with nothing left from 42. A gem in his pack counts by what the jeweler pays, which is nine tenths of its value.
    /// </summary>
    [Theory]
    [InlineData(69, 0, 1, false)]
    [InlineData(70, 0, 1, true)]
    [InlineData(10, 66, 1, false)]
    [InlineData(10, 67, 1, true)]
    [InlineData(41, 0, 0, false)]
    [InlineData(42, 0, 0, true)]
    [InlineData(0, 46, 0, false)]
    [InlineData(0, 47, 0, true)]
    public void The_loot_he_carries_pays_too_and_with_nothing_left_all_of_it(int coins, int gem, int healthDrinks, bool trip)
    {
        var him = new Him(coins, ground: Lodge);
        him.Drinks(PotionOfHealing, healthDrinks);
        him.Gem(gem);

        Assert.Equal((trip, trip && healthDrinks == 0), (him.Check().IsTrip, him.Check().IsUnderStop));
        Assert.Equal((Handy, trip), him.Counters.RemedyLines!.Choice(RemedyKind.Kit) is { } kit ? (kit.Ware.Wcid, kit.Paid) : default);
    }

    /// <summary>What he would learn takes none of the coin of his kits and drinks. The focus is paid from the whole purse and costs 25,000.</summary>
    [Fact]
    public void No_scroll_and_no_focus_comes_before_what_heals_him()
    {
        var focus = ScrivenerCatalog.Default.Foci[0].Wcid;
        foreach (var coins in new[] { 42, 60, 120, 300, 900, 1_200, 2_000, 25_600, 100_000 })
        {
            var him = new Him(coins, ground: Lodge);
            him.Check();
            ResupplyBuy[] learns =
            [
                .. him.Ground.Scriveners.SelectMany(v => v.Sells.Where(w => w.Price is > 0 and <= 300 || w.Wcid == focus).Select(w => new ResupplyBuy(new StockLine(w.Wcid, w.Name, 1, 1, 1), v, 0, 1))).DistinctBy(b => b.Line.Wcid),
            ];
            var beside = ResupplyPlanner.BuyList(him.Ground, him.Counters, coins, learns, []);
            var heals = beside.Where(b => b.Remedy is not null).Select(b => (b.Line.Name, b.Count)).ToList();

            Assert.Equal(ResupplyPlanner.BuyList(him.Ground, him.Counters, coins).Where(b => b.Remedy is not null).Select(b => (b.Line.Name, b.Count)), heals);
            Assert.True(heals.Count > 0 && ResupplyPlanner.Price(beside) <= coins, $"{coins}: {string.Join(", ", heals)}");
            Assert.True(coins < 2_000 || beside.Any(b => b.Remedy is null && b.Line.Wcid != focus));
            Assert.Equal(coins == 100_000, beside.Any(b => b.Line.Wcid == focus));
        }
    }

    /// <summary>He has three Handy kits of the five he keeps. No session starts with a trip for the other two when the purse does not pay one.</summary>
    [Theory]
    [InlineData(13, null)]
    [InlineData(14, "Handy Healing Kit 3<5 (its keep: no measure of her use)")]
    public void A_session_starts_with_a_trip_only_when_it_can_buy_a_kit(int coins, string? shortOf)
    {
        var him = new Him(coins);
        for (var kit = 0; kit < 3; kit++)
        {
            him.Kit(Handy, 20);
        }

        Assert.Equal(LogisticsKind.None, him.Check().Kind);
        Assert.Equal(shortOf, SupplyTopUp.Read(him.Counters, PackRoomMemory.For(him.State), Cave).Short.SingleOrDefault()?.Text);
    }

    [Fact]
    public void A_visit_buys_the_kits_first_then_what_he_drinks()
    {
        var him = new Him(coins: 100_000);
        him.Check();
        var bought = ResupplyPlanner.BuyList(him.Ground, him.Counters, 100_000).Where(b => him.Counters.RemedyLines!.Lines.Any(l => l.Wcid == b.Line.Wcid));

        Assert.Equal([(Adept, 4), (Tincture, 4), (PotionOfHealing, 2)], bought.Select(b => (b.Line.Wcid, b.Count)));
        Assert.Equal(["0 healing kit uses (town under 13).", "Drinks for 0 stamina.", "Drinks for 0 health.", "100,000 pyreals."], AutopilotHostLogic.RemedySupplies(him.Counters.RemedyLines!, 100_000, 0));
    }

    /// <summary>He keeps 4 Adept kits a trip, so the sale leaves 200 uses. Of 293 the worst kits go first and the emptiest of them before the others.</summary>
    [Fact]
    public void A_sale_leaves_two_trips_of_kits_and_drinks_and_takes_the_worst_first()
    {
        var him = new Him();
        uint[] handy = [him.Kit(Handy, 20), him.Kit(Handy, 3), him.Kit(Handy, 20)];
        uint[] adept = [.. Enumerable.Range(0, 10).Select(_ => him.Kit(Adept, 25))];
        him.Drinks(Tincture, 8); // twice the four he keeps
        var spare = him.Drinks(378, 5); // the Stamina Potion gives less a second
        him.Check();

        var over = him.Counters.RemedyLines!.Surplus(him.State);
        Assert.Equal([.. handy, .. adept[..2], spare], over.Order());

        Assert.Empty(new Him().Counters.RemedyLines?.Surplus(him.State) ?? []);
    }

    /// <summary>A kit no healer of his home town sells counts by its uses all the same, and by the server's word for what it is.</summary>
    [Fact]
    public void A_kit_out_of_a_corpse_stands_in_for_one_from_the_shop()
    {
        var him = new Him();
        him.Kit(Peerless, 40);
        him.Kit(Peerless, 40);
        him.Drinks(Tincture, 1);
        Assert.Equal(LogisticsKind.None, him.Check().Kind);
        Assert.Equal((80, 3), (him.Counters.RemedyLines!.Amount(RemedyKind.Kit), him.Counters.RemedyLines!.Choice(RemedyKind.Kit)!.Value.Held));
    }

    /// <summary>No floor of value leaves them, and what he does not use stays: the mana potion always, and all of it once his pack holds what a sale would leave him. A mage takes none for this.</summary>
    [Fact]
    public void He_takes_a_kit_and_a_drink_off_a_corpse_until_his_stock_is_full()
    {
        var him = new Him();
        him.Check();
        Assert.Equal([Peerless, Tincture, PotionOfHealing], him.TakesOffACorpse());

        him.Drinks(Tincture, 8);
        him.Drinks(PotionOfHealing, 3);
        for (var kit = 0; kit < 8; kit++)
        {
            him.Kit(Adept, 25);
        }

        him.Check();
        Assert.Equal([PotionOfHealing], him.TakesOffACorpse());
        him.Drinks(PotionOfHealing, 1);
        him.Check();
        Assert.Empty(him.TakesOffACorpse());

        var mage = new Him();
        mage.Check();
        mage.State.Policy = Policies.Climber();
        Assert.Empty(mage.TakesOffACorpse());
    }

    /// <summary>The swordsman at level 12 on a ground, and what he carries.</summary>
    private sealed class Him
    {
        private readonly WorldActionRig _r = new();
        private readonly HandsServer _hands;
        private byte _seq;

        public Him(int coins = 10_000, int level = 12, string ground = Cave)
        {
            _r.H.Describe(SwordsmanSheet.Grown(coins, level));
            State.Policy = Policies.Swordsman();
            _hands = new HandsServer(_r);
            Ground = GroundCatalog.Get(ground);
            Counters = new LogisticsCounters(Ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds());
        }

        public GameState State => _r.H.State;

        public HuntingGround Ground { get; }

        public LogisticsCounters Counters { get; }

        public LogisticsVerdict Check() => Counters.Check(State);

        public (uint Wcid, int Keep) Kits() => Choice(RemedyKind.Kit);

        public (uint Wcid, int Keep) Choice(RemedyKind kind)
        {
            Check();
            var choice = Counters.RemedyLines!.Choice(kind)!.Value;
            return (choice.Ware.Wcid, choice.Keep);
        }

        public uint Kit(uint wcid, int uses)
        {
            var guid = uses == 0 ? 0 : Give(wcid, 1);
            if (uses > 0)
            {
                _r.Raw(AceM3Writers.PublicUpdatePropertyInt(++_seq, guid, 92, uses));
            }

            return guid;
        }

        /// <summary>What he takes of a corpse with a kit, two drinks that help him and a mana potion on it, each worth less than the floor of value.</summary>
        public uint[] TakesOffACorpse()
        {
            uint[] corpse = [Peerless, Tincture, PotionOfHealing, ManaPotionRule.Wcid];
            var items = corpse.Select(wcid =>
            {
                var guid = 0x90000000 + wcid;
                var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: "ware " + wcid, itemType: 0x80);
                var weenie = basis.Weenie with { Header = WeenieHeaderFlags.Value | WeenieHeaderFlags.Burden, WeenieClassId = wcid, Value = 1, Burden = 50, ObjectDescriptionFlags = wcid == Peerless ? 0 : MageLootRules.ConsumableFlag };
                _r.H.R.Reducer.OnCreateObject(_r.H.R.Context, basis with { Weenie = weenie }, isUpdate: false);
                return MageLootRules.ItemOf(State.Objects.TryGet(guid, out var item) ? item : throw new InvalidOperationException(), null, held: false);
            }).ToList();
            var plan = new MageLootRules().Plan("Corpse of Tusker Guard", "Hazzard", MageLootRules.WithPackMarks(items, State), burden: 0, capacity: 20_000, freeSlots: 50);
            return [.. plan.Kept.Select(guid => guid - 0x90000000)];
        }

        public uint Drinks(uint wcid, int count) => count == 0 ? 0 : Give(wcid, count);

        public uint Gem(int value) => value == 0 ? 0 : _hands.Give(new HandItem("Ruby", 2413, 0x800, 0, 5) { Value = (uint)value });

        private uint Give(uint wcid, int count)
        {
            var ware = HealerCatalog.Default.Ware(wcid)!;
            return _hands.Give(new HandItem(ware.Name, wcid, ware.Kind == RemedyKind.Kit ? 0x80u : 0x20u, 0, (uint)(ware.Burden * count)) { Stack = (ushort)count, Value = (uint)(ware.Value * count) });
        }
    }
}
