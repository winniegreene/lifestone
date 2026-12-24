using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What only casts burn calls no trip for a role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>), and what its own buffs burn is bought at a visit made for another reason.</summary>
public sealed class SwordsmanSuppliesTests
{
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
            var state = StarterPack(Policies.Swordsman());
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
        var state = StarterPack(Policies.Swordsman());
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

    private static GameState StarterPack(CharacterPolicy policy)
    {
        var r = new WorldActionRig();
        r.H.Describe(SwordsmanSheet.Description(level: Level, coins: Coins));
        r.H.State.Policy = policy;
        SwordsmanSheet.StarterPack(new HandsServer(r));
        return r.H.State;
    }
}
