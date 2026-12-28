using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Autopilot;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What only casts burn calls no trip for a role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>), and what its own buffs burn is bought at a visit made for another reason.</summary>
[Collection(SharedComponentNeedsCollection.Name)]
public sealed class SwordsmanSuppliesTests : IDisposable
{
    private readonly BurnPlan _before = ComponentNeeds.Shared.Plan;

    public void Dispose() => ComponentNeeds.Shared.StatePlan(_before);

    private const int Level = 5;
    private const int Coins = 10_000;
    private const uint CopperScarab = 686;

    [Fact]
    public void His_starter_pack_calls_no_trip_on_any_ground_of_his_ladder_and_a_mages_would()
    {
        var (components, scrolls) = (0, 0);
        foreach (var ground in Grounds)
        {
            var counters = new LogisticsCounters(ground);
            var state = StarterPack(Policies.Swordsman(), more: SwordsmanSheet.StaminaTincture);
            var verdict = counters.Check(state);
            scrolls += counters.LearnDue(state) is null ? 0 : 1; // the plan names one and it calls no trip

            Assert.True(verdict.Kind == LogisticsKind.None, $"{ground.Key}: {verdict.Reason}");
            Assert.Equal(-1, counters.FirstCarriedShort());
            for (var i = 0; i < counters.LineCount; i++)
            {
                if (FociComponents.IsFociSlot(counters.LineAt(i).Wcid))
                {
                    components++;
                    Assert.True(counters.IsSuspended(i));
                    Assert.Equal((StockRule.NotCast, StockCall.None), (counters.OutlookOf(i).Rule, counters.OutlookOf(i).Call));
                }
            }
        }

        Assert.NotEmpty(Grounds);
        Assert.NotEqual(0, components);
        Assert.NotEqual(0, scrolls);
        Assert.Contains(Grounds, g => new LogisticsCounters(g).Check(StarterPack(Policies.Climber())).IsTrip);
    }

    /// <summary>An armour line is cast at what he wears and at the shield, so it counts twice. The keep is the plan's, over the ground's and over a ruled taper keep, which are a mage's.</summary>
    [Fact]
    public void What_his_own_buffs_burn_is_bought_to_the_plans_count_and_calls_no_trip()
    {
        const double Margin = BuffOptions.DefaultRebuffMarginSeconds;
        var spell = BurnPlanTests.AtLevel("Impenetrability", 1); // his skill at the level casts it
        var state = StarterPack(Policies.Swordsman(), more: SwordsmanSheet.StaminaTincture);
        state.Self.Spellbook.Learn(spell.Id);
        Dictionary<uint, SpellInfo> table = new() { [spell.Id] = spell };

        var plan = BurnPlan.Of(state, table, null, Margin); // no account's name: the starter Foci of Artifice makes the formula everyone's
        var casts = 2 * BurnPlan.CastsPerCycle(spell.Duration, Margin, PackBudgetRule.SupplyMinutes);
        var tapers = AccountFormula.Counts(spell, holdsFocus: true, string.Empty).Single(c => ComponentWeenies.TryGetByComponent(c.Key, out var w) && w.Wcid == FociComponents.PrismaticTaperWcid).Value * casts;
        Assert.Equal((tapers, casts), (plan.FloorOf(FociComponents.PrismaticTaperWcid), plan.FloorOf(CopperScarab)));
        Assert.Null(plan.Unknown);
        Assert.Empty(BurnPlan.Read(new BurnPlanInput(CharacterRole.Fighter.Buffs, table, _ => true, _ => false, "someone", _ => 400, 0.75, new HashSet<string>(), [], Margin) { OwnBuffsOnly = true }).Components); // a school waits for its focus
        state.Policy = Policies.Swordsman(ownBuffs: false);
        Assert.Empty(BurnPlan.Of(state, table, null, Margin).Components);
        state.Policy = Policies.Swordsman();

        var needs = new ComponentNeeds();
        needs.StatePlan(plan);
        BuffBotCover.For(state).SetTapers(TaperRule.WithBot);
        foreach (var ground in Grounds)
        {
            var counters = new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: needs);
            for (var check = 0; check < 2; check++)
            {
                var verdict = counters.Check(state);
                Assert.True(verdict.Kind == LogisticsKind.None, $"{ground.Key}, check {check}: {verdict.Reason}");
                for (var i = 0; i < counters.LineCount; i++)
                {
                    var line = counters.LineAt(i);
                    if (FociComponents.IsFociSlot(line.Wcid))
                    {
                        var count = plan.FloorOf(line.Wcid);
                        var call = count > 0 && counters.HeldOf(i) < line.TripUnder ? StockCall.WaitsForTrip : StockCall.None;
                        Assert.Equal((count > 0 ? StockRule.SkipOnly : StockRule.NotCast, call, count == 0), (counters.OutlookOf(i).Rule, counters.OutlookOf(i).Call, counters.IsSuspended(i)));
                        Assert.True(count == 0 || line.Keep == count, $"{ground.Key}: {line.Name} keep {line.Keep}, the plan's {count}");
                        Assert.Equal(count > 0, counters.OutlookOf(i).OwnBuffs); // the panel names the use
                    }
                }
            }
        }
    }

    /// <summary>
    /// The two lines that give stamina and health have no set count: they burn what the mana of the stretch leaves beside his armour lines. By hand: 60 mana and 900 back in 75 minutes (1 in 5 s), less four casts of Impenetrability II on
    /// four pieces (36) and at the shield (20), leave 736, and one cast of each of the two at II costs 40. With no focus of Life Magic nothing is counted for them.
    /// </summary>
    [Fact]
    public void His_stamina_spell_and_his_heal_burn_what_the_mana_of_the_stretch_leaves_beside_his_armour_lines()
    {
        SpellInfo Two(string line) => CharacterRole.Fighter.Buffs.LineNamed(line) is { } his
            ? WorldActionRig.Spell(his.Spells[1].Id, SpellType.Enchantment) with
            {
                School = his.School, Power = his.Spells[1].Power, Duration = his.Spells[1].DurationSeconds, Category = his.IsBuff ? 160u : 1, BaseMana = 20, ManaMod = 4, Formula = [BurnPlanTests.CopperScarabId], // the spell table's mana at II
            }
            : throw new InvalidOperationException(line);
        SpellInfo[] book = [Two("Impenetrability"), Two("Health to Stamina Self"), Two("Heal Self")];
        BurnPlan Read(bool life, double mana) => BurnPlan.Read(new BurnPlanInput(CharacterRole.Fighter.Buffs, book.ToDictionary(s => s.Id), _ => true, school => life || school == MagicSchool.ItemEnchantment, null, _ => 80, 0.75, new HashSet<string>(), [], BuffOptions.DefaultRebuffMarginSeconds)
        {
            OwnBuffsOnly = true,
            CycleMana = mana,
            ArmourPieces = 4,
        });
        Assert.Equal(4, BurnPlan.CastsPerCycle(book[0].Duration, BuffOptions.DefaultRebuffMarginSeconds, PackBudgetRule.SupplyMinutes));
        var armour = Read(life: false, 960).FloorOf(CopperScarab);
        Assert.Equal(8, armour);
        Assert.Equal(armour + (2 * 18), Read(life: true, 960).FloorOf(CopperScarab)); // 736 / 40
        Assert.Equal(armour, Read(life: true, 224).FloorOf(CopperScarab)); // the armour lines take it all
    }

    [Fact]
    public void The_bots_fee_line_stands_from_the_fees_level_and_a_role_that_casts_keeps_every_line()
    {
        uint[] wcids = [691, 20631, BuffBotWire.FeeWcid]; // Lead Scarab, Prismatic Taper, the fee's Platinum Scarab
        Assert.Equal([true, true, true], wcids.Select(w => LogisticsCounters.IsNotCast(w, CharacterRole.Fighter, BuffBotWire.FeeLevel - 1)));
        Assert.Equal([true, true, false], wcids.Select(w => LogisticsCounters.IsNotCast(w, CharacterRole.Fighter, BuffBotWire.FeeLevel)));
        Assert.Equal([false, false, false], wcids.Select(w => LogisticsCounters.IsNotCast(w, CharacterRole.WarMage, Level)));
        Assert.False(LogisticsCounters.IsNotCast(SwordsmanSheet.HealingKit.Wcid, CharacterRole.Fighter, Level));
    }

    /// <summary>What a mage's ground lists is hers. Of it he takes what his own buffs burn, to the buff plan's count, and from its level on the buff bot's fee.</summary>
    [Fact]
    public void The_coin_the_sale_and_the_town_stops_read_his_own_lines_and_a_mage_has_her_grounds()
    {
        var spell = BurnPlanTests.AtLevel("Impenetrability", 1);
        var him = StarterPack(Policies.Swordsman());
        him.Self.Spellbook.Learn(spell.Id);
        var plan = BurnPlan.Of(him, new Dictionary<uint, SpellInfo> { [spell.Id] = spell }, null, BuffOptions.DefaultRebuffMarginSeconds);
        ComponentNeeds.Shared.StatePlan(plan);
        var platinum = 0;
        foreach (var ground in GroundCatalog.All)
        {
            foreach (var mage in new[] { CharacterPolicy.Other, Policies.Climber() })
            {
                var her = StarterPack(mage);
                Assert.Same(ground.Supplies.Stock, SupplyLines.Home(her, ground));
                Assert.Same(ground.TownStock, SupplyLines.Town(her, ground));
                Assert.Null(RemedyLines.Of(her, ground));
                var counters = new LogisticsCounters(ground);
                counters.Check(her);
                Assert.Equal((ground.Supplies.Stock.Count, true), (counters.LineCount, counters.RemedyLines is null));
            }

            foreach (var level in new[] { Level, BuffBotWire.FeeLevel - 1, BuffBotWire.FeeLevel })
            {
                him.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;
                var home = SupplyLines.Home(him, ground);
                var burned = ground.Supplies.Stock.Where(l => plan.FloorOf(l.Wcid) > 0).Select(l => (l.Wcid, plan.FloorOf(l.Wcid), 0));
                var fee = level < BuffBotWire.FeeLevel ? [] : ground.Supplies.Stock.Where(l => l.Wcid == BuffBotWire.FeeWcid).Select(l => (l.Wcid, l.Keep, l.TripUnder)).ToArray();
                Assert.Equal([.. burned, .. fee], home.SkipLast(RemedyLines.Kinds.Count).Select(l => (l.Wcid, l.Keep, l.TripUnder)).OrderBy(l => l.Wcid == BuffBotWire.FeeWcid));
                Assert.Equal(RemedyLines.Kinds, home.TakeLast(RemedyLines.Kinds.Count).Select(l => HealerCatalog.Default.Ware(l.Wcid)!.Kind));

                var town = SupplyLines.Town(him, ground);
                Assert.Equal(level < BuffBotWire.FeeLevel ? [] : ground.TownStock.Where(l => l.Wcid == BuffBotWire.FeeWcid), town);
                platinum += town.Count;

                // the coin kept for a visit, and the coin no scroll may spend
                _ = CoinFloat.Spend(ground, _ => 0, allFociHeld: false, out var coinHome, out var coinTown, level, him);
                Assert.Equal((home.Sum(l => (long)l.Keep * (ground.SupplyPriceOf(l.Wcid) ?? 0)), 0L), (coinHome, coinTown));
                EverySpellReserve Reserve(GameState? of) => EverySpellPlan.ReserveOf(ground, level, botOn: true, villaOn: false, HouseOwnership.None, planned: 0, "none", state: of);
                Assert.Equal(home.Where(l => l.Wcid != BuffBotWire.FeeWcid).Sum(l => (long)l.Keep * (ground.SupplyPriceOf(l.Wcid) ?? 0)), Reserve(him).Supplies);
                Assert.Equal(Reserve(null).BuffBot, Reserve(him).BuffBot);
            }
        }

        Assert.NotEqual(0, platinum);
        him.Self.Spellbook.Learn(BurnPlanTests.AtLevel("Impenetrability", 6).Id);
        Assert.Same(ScarabStock.None, ScarabStock.Of(him, new Dictionary<uint, SpellInfo>())); // no stock of scarabs over the plan's count
    }

    /// <summary>Under the fee's level a stop in another town has nothing to buy for him; from it on the stop buys the fee's ware as hers does.</summary>
    [Fact]
    public void The_bots_fee_is_the_one_ware_he_goes_to_another_town_for()
    {
        var ground = GroundCatalog.Get("tusker-cave");
        IReadOnlyList<TownStockVerdict> At(CharacterPolicy policy, int level)
        {
            var state = StarterPack(policy, level, coins: 10_000_000);
            return TownStock.Outlook(ground, state, new JourneyFacts { BuffBotOn = () => true }, new Dictionary<uint, SpellInfo>());
        }

        Assert.Empty(At(Policies.Swordsman(), BuffBotWire.FeeLevel - 1));
        var fee = Assert.Single(At(Policies.Swordsman(), BuffBotWire.FeeLevel));
        Assert.Equal((BuffBotWire.FeeWcid, TownStockKind.Due, BuffBotFee.Keep), (fee.Line.Wcid, fee.Kind, fee.Count));
        Assert.Contains(At(Policies.Climber(), BuffBotWire.FeeLevel), v => (v.Line.Wcid, v.Kind) == (BuffBotWire.FeeWcid, TownStockKind.Due));
    }

    /// <summary>His pack holds the focus of his one school. What no buff of his burns is sold, and what they burn is kept; a mage who lacks a focus keeps every component.</summary>
    [Fact]
    public void A_scarab_none_of_his_buffs_burns_is_sold_and_theirs_are_kept()
    {
        const uint silver = 688; // of a corpse
        var ground = GroundCatalog.Get("tusker-cave");
        PackVerdict? Of(CharacterPolicy policy, uint wcid, params uint[] trained)
        {
            var state = StarterPack(policy, trained: trained, more: new HandItem("Silver Scarab", silver, 0x1000, 0, 4 * 4) { Stack = 4, Value = 4 * 250 });
            var spell = BurnPlanTests.AtLevel("Impenetrability", 1);
            state.Self.Spellbook.Learn(spell.Id);
            Dictionary<uint, SpellInfo> table = new() { [spell.Id] = spell };
            ComponentNeeds.Shared.StatePlan(BurnPlan.Of(state, table, null, BuffOptions.DefaultRebuffMarginSeconds));
            var book = SaleContext.For(state, ground, null, table);
            var item = SaleVerdict.Read(state).Single(i => i.Item.Weenie.WeenieClassId == wcid);
            return book.Component(item.Guid, item.Item);
        }

        Assert.Equal(PackAction.Sell, Of(Policies.Swordsman(), silver)!.Value.Action);
        Assert.Equal(PackAction.Keep, Of(Policies.Swordsman(), FociComponents.PrismaticTaperWcid)!.Value.Action);
        Assert.Equal(FociComponents.RuleFociMissing, Of(Policies.Swordsman(), silver, MageTemplate.LifeMagic)!.Value.Rule); // trained, and its focus is still to buy
        Assert.Equal(FociComponents.RuleFociMissing, Of(Policies.Climber(), silver)!.Value.Rule);
    }

    /// <summary>He buys the focus of a school as soon as the school is trained and his purse pays it: Life's at 9, Creature's at 26 (the role's credit order).</summary>
    [Fact]
    public void The_focus_of_a_school_is_bought_once_the_school_is_trained()
    {
        const uint creature = 15268, life = 15270;
        var ground = GroundCatalog.Get("tusker-cave");
        FocusNeed? At(int coins, params uint[] trained)
        {
            var state = StarterPack(Policies.Swordsman(), coins: coins, trained: trained, supplied: true);
            return new LogisticsCounters(ground, learnHolds: new LearnHolds(), componentNeeds: new ComponentNeeds()).Check(state).Focus;
        }

        var price = ground.PriceOf(life)!.Value;
        Assert.Equal(25_000, price); // 500 at the scriveners' rate of 50 (Vendor.cs GetSellCost)
        Assert.Null(At(price));
        Assert.Equal(life, At(price, MageTemplate.LifeMagic)!.Focus.Wcid);
        Assert.Null(At(price - 1, MageTemplate.LifeMagic));
        Assert.Equal(creature, At(price, MageTemplate.CreatureEnchantment)!.Focus.Wcid);
    }

    [Fact]
    public void No_mana_potion_is_carried_for_casts_he_does_not_make()
    {
        Assert.False(ManaPotionRule.Carries(StarterPack(Policies.Swordsman())));
        Assert.True(ManaPotionRule.Carries(StarterPack(Policies.Climber())));
    }

    /// <summary>Every ground of his ladder that stands.</summary>
    private static IEnumerable<HuntingGround> Grounds => LadderLoader.For(CharacterRole.Fighter).Rungs
        .SelectMany(r => r.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey).Prepend(r.Pending ? null : r.GroundKey))
        .OfType<string>().Where(k => k.Length > 0).Distinct().Select(GroundCatalog.Get);

    private static GameState StarterPack(CharacterPolicy policy, int level = Level, int coins = Coins, uint[]? trained = null, HandItem? more = null, bool supplied = false)
    {
        var r = new WorldActionRig();
        var sheet = SwordsmanSheet.Description(level, coins: coins);
        r.H.Describe(sheet with { Skills = [.. sheet.Skills, .. (trained ?? []).Select(s => new SkillDesc(s, 0, 1, SkillRules.TrainedClass, 0, 5, 0, 0))] });
        r.H.State.Policy = policy;
        var hands = new HandsServer(r);
        SwordsmanSheet.StarterPack(hands);
        if (more is not null)
        {
            hands.Give(more);
        }

        if (supplied)
        {
            SwordsmanSheet.Supplies(hands);
        }

        return r.H.State;
    }
}
