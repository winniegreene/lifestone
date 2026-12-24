using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Scenarios;

/// <summary>
/// Dora's build one step at a time (<see cref="DoraBuildSteps.Next"/>, docs/session.md section 219), over a fresh, a half-built, a whole and a wrong Dora: the experience, the trained skills, the raises, the spells, the
/// items and the caster in hand, each asked only while still needed; anything on her that cannot be lowered to the build asks for her re-creation. The XpTable is the scripted tests' synthetic one
/// (<see cref="StandInStatsTests.SyntheticTable"/>); nothing here draws a creature or needs a backend.
/// </summary>
public sealed class DoraBuildStepsTests
{
    private const uint Wand = 2366, Taper = GearKit.PrismaticTaperWcid, Starter = 12748;
    private const uint Held = 0x01000000; // a caster's hand, as ACE's ValidLocations names it
    private static readonly XpTableData Xp = StandInStatsTests.SyntheticTable();

    private static readonly CharacterBuild Build = DoraBuild.Default;

    private static readonly StatTarget Focus = new(MageStatKind.Attribute, MageTemplate.Focus, "Focus", false, 3);
    private static readonly StatTarget Mana = new(MageStatKind.Vital, MageTemplate.MaxMana, "Mana", false, 2);
    private static readonly StatTarget War = new(MageStatKind.Skill, MageTemplate.WarMagic, "War Magic", true, 4);
    private static readonly StatTarget Life = new(MageStatKind.Skill, MageTemplate.LifeMagic, "Life Magic", false, 2);

    private static readonly long RaisesCost = (long)(Focus.XpRemaining(Xp, 0) + Mana.XpRemaining(Xp, 0) + War.XpRemaining(Xp, 0) + Life.XpRemaining(Xp, 0));

    /// <summary>A level 3 build: Life Magic trained by her credits, four raises, a wand and tapers; Item Enchantment is left untrained.</summary>
    private static readonly DoraBuildPlan Plan = new(
        Build, 3, RaisesCost + 500, [Focus, Mana, War, Life], [new CreditLine(MageTemplate.LifeMagic, 12)], [MageTemplate.ItemEnchantment],
        [new DoraGrant(Wand, 1, "a wand"), new DoraGrant(Taper, 300, "Prismatic Taper")], Wand, "holtburg-redoubt");

    private static Dictionary<(MageStatKind, uint), DoraStat> Stats(bool raised, bool lifeTrained)
    {
        DoraStat Of(StatTarget t) => raised ? new DoraStat(t.Ranks, (uint)t.XpRemaining(Xp, 0), false) : new DoraStat(0, 0, false);
        var stats = CharacterBuild.AttributeNames.ToDictionary(a => (MageStatKind.Attribute, a.Id), _ => new DoraStat(0, 0, false));
        stats[(Focus.Kind, Focus.Id)] = Of(Focus);
        stats[(Mana.Kind, Mana.Id)] = Of(Mana);
        stats[(War.Kind, War.Id)] = Of(War);
        stats[(Life.Kind, Life.Id)] = raised ? Of(Life) : new DoraStat(0, 0, !lifeTrained);
        stats[(MageStatKind.Skill, MageTemplate.ItemEnchantment)] = new DoraStat(0, 0, true);
        return stats;
    }

    /// <summary>Dora just created: level 1, nothing raised, her starter wand in the pack.</summary>
    private static DoraSnapshot Fresh => new(1, 0, 0, 0, Build.Start.ToDictionary(), Stats(raised: false, lifeTrained: false), [], 0, [new DoraHeld(0x80000001, Starter, 1, Held, 0)]);

    /// <summary>Dora with the build's level, skills, raises, spells, items and caster.</summary>
    private static DoraSnapshot Whole => new(
        Plan.Level, Plan.TotalXp, 500, 0, Build.Start.ToDictionary(), Stats(raised: true, lifeTrained: true), [], 40,
        [new DoraHeld(0x80000001, Starter, 1, Held, 0), new DoraHeld(0x80000002, Wand, 1, Held, Held), new DoraHeld(0x80000003, Taper, 300, 0, 0)]);

    public static TheoryData<string, DoraStepKind, long, uint> Cases() => new()
    {
        { "in-academy", DoraStepKind.LeaveAcademy, 0, 0 },
        { "fresh", DoraStepKind.Xp, RaisesCost + 500, 0 },
        { "levelled", DoraStepKind.Train, 12, MageTemplate.LifeMagic },
        { "trained", DoraStepKind.Raise, (long)Focus.XpRemaining(Xp, 0), 0 },
        { "half-raised", DoraStepKind.Raise, (long)War.XpRemaining(Xp, 0), 0 },
        { "raised", DoraStepKind.Learn, 0, 0 },
        { "learned", DoraStepKind.Spawn, 1, Wand },
        { "half-stocked", DoraStepKind.Spawn, 200, Taper },
        { "stocked", DoraStepKind.Wield, 0, 0 },
        { "hand-taken", DoraStepKind.Unwield, 0, 0 },
        { "unbound", DoraStepKind.Bind, 0, 0 },
        { "whole", DoraStepKind.Done, 0, 0 },
    };

    private static DoraSnapshot Named(string name)
    {
        var levelled = Fresh with { Level = Plan.Level, TotalXp = Plan.TotalXp, AvailableXp = Plan.TotalXp, Credits = 14 };
        var trained = levelled with { Credits = 2, Stats = Stats(raised: false, lifeTrained: true) };
        var half = Stats(raised: false, lifeTrained: true);
        half[(Focus.Kind, Focus.Id)] = new DoraStat(Focus.Ranks, (uint)Focus.XpRemaining(Xp, 0), false);
        half[(Mana.Kind, Mana.Id)] = new DoraStat(Mana.Ranks, (uint)Mana.XpRemaining(Xp, 0), false);
        var raised = trained with { Stats = Stats(raised: true, lifeTrained: true), AvailableXp = 500 };
        var learned = raised with { SpellsKnown = 40 };
        return name switch
        {
            "in-academy" => Fresh with { InAcademy = true }, // before the experience: the exit awards some
            "unbound" => Whole with { Bound = false },
            "fresh" => Fresh,
            "levelled" => levelled,
            "trained" => trained,
            "half-raised" => trained with { Stats = half, AvailableXp = Plan.TotalXp - (long)(Focus.XpRemaining(Xp, 0) + Mana.XpRemaining(Xp, 0)) },
            "raised" => raised with { SpellsWanted = [27, 28, 29] },
            "learned" => learned,
            "half-stocked" => learned with { Held = [.. learned.Held, new DoraHeld(0x80000002, Wand, 1, Held, 0), new DoraHeld(0x80000003, Taper, 100, 0, 0)] },
            "stocked" => learned with { Held = [.. learned.Held, new DoraHeld(0x80000002, Wand, 1, Held, 0), new DoraHeld(0x80000003, Taper, 300, 0, 0)] },
            "hand-taken" => learned with { Held = [new DoraHeld(0x80000001, Starter, 1, Held, Held), new DoraHeld(0x80000002, Wand, 1, Held, 0), new DoraHeld(0x80000003, Taper, 300, 0, 0)] },
            _ => Whole,
        };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Each_state_names_the_one_step_still_needed(string state, DoraStepKind kind, long amount, uint id)
    {
        var step = DoraBuildSteps.Next(Plan, Xp, Named(state));

        Assert.Equal(kind, step.Kind);
        if (kind is DoraStepKind.Xp or DoraStepKind.Train or DoraStepKind.Raise or DoraStepKind.Spawn)
        {
            Assert.Equal(amount, step.Amount);
        }

        if (kind is DoraStepKind.Train or DoraStepKind.Spawn)
        {
            Assert.Equal(id, step.Id);
        }
    }

    [Fact]
    public void The_raises_go_in_plan_order_the_spells_in_chunks_and_the_caster_into_a_free_hand()
    {
        Assert.Same(Focus, DoraBuildSteps.Next(Plan, Xp, Named("trained")).Raise);
        Assert.Same(War, DoraBuildSteps.Next(Plan, Xp, Named("half-raised")).Raise);

        var many = Named("raised") with { SpellsWanted = [.. Enumerable.Range(1, PlayerTools.MaxSpellIds + 5).Select(i => (uint)i)] };
        Assert.Equal(PlayerTools.MaxSpellIds, DoraBuildSteps.Next(Plan, Xp, many).Spells!.Count);

        var wield = DoraBuildSteps.Next(Plan, Xp, Named("stocked"));
        Assert.Equal((0x80000002u, Held), (wield.Item, wield.Mask));
        Assert.Equal(0x80000001u, DoraBuildSteps.Next(Plan, Xp, Named("hand-taken")).Item); // the starter wand leaves the hand first
    }

    [Fact]
    public void A_supply_line_waits_for_her_pack_budget_is_capped_by_it_and_is_asked_a_stack_at_a_time()
    {
        var plan = Plan with { Items = [new DoraGrant(Wand, 1, "a wand"), new DoraGrant(Taper, 850, "Prismatic Taper", Supply: true), new DoraGrant(688, 20, "Silver Scarab", Supply: true)] };
        var held = Named("learned") with { Held = [new DoraHeld(0x80000002, Wand, 1, Held, 0), new DoraHeld(0x80000003, Taper, 50, 0, 0, MaxStack: 100)], Clear = [] };

        // Everything before her supplies is held, her pack is cleared and the budget is not read: nothing is asked of the server yet.
        Assert.Equal(DoraStepKind.Budget, DoraBuildSteps.Next(plan, Xp, held).Kind);
        Assert.Equal(DoraStepKind.Spawn, DoraBuildSteps.Next(plan, Xp, Named("learned") with { Caps = new Dictionary<uint, int>() }).Kind); // the wand is no supply: it never waits for the budget

        // The budget leaves the tapers at 400 of their keep 850: 350 are still to come, in stacks of at most the weenie's 100.
        var capped = held with { Caps = new Dictionary<uint, int> { [Taper] = 400 } };
        var step = DoraBuildSteps.Next(plan, Xp, capped);
        Assert.Equal((DoraStepKind.Spawn, Taper, 100L), (step.Kind, step.Id, step.Amount));
        Assert.Contains("holds 50 of 400 (its keep 850, capped by her supply fit), asks 100", step.Label, StringComparison.Ordinal);

        // At the cap the line is done; a ware the budget does not cut keeps its keep; a cap over the keep never raises it.
        var atCap = capped with { Held = [capped.Held[0], capped.Held[1] with { Stack = 400 }] };
        var scarab = DoraBuildSteps.Next(plan, Xp, atCap);
        Assert.Equal((DoraStepKind.Spawn, 688u, 20L), (scarab.Kind, scarab.Id, scarab.Amount));
        var generous = atCap with { Caps = new Dictionary<uint, int> { [Taper] = 400, [688] = 500 }, Held = [.. atCap.Held, new DoraHeld(0x80000004, 688, 20, 0, 0)] };
        Assert.Equal(DoraStepKind.Wield, DoraBuildSteps.Next(plan, Xp, generous).Kind);
    }

    [Fact]
    public void Her_outfit_is_held_and_worn_before_her_supplies_and_a_piece_the_wear_rule_leaves_off_is_not_asked_again()
    {
        const uint robe = 40439, sollerets = 33605;
        var plan = Plan with { Outfit = [new DoraGrant(robe, 1, "Pathwarden Robe"), new DoraGrant(sollerets, 1, "Pathwarden Sollerets")] };
        var learned = Named("learned");

        // Not held: asked of the item verb, before the wand of her items.
        var spawn = DoraBuildSteps.Next(plan, Xp, learned);
        Assert.Equal((DoraStepKind.Spawn, robe, 1L), (spawn.Kind, spawn.Id, spawn.Amount));

        // Held in the pack: worn next, by its guid and where it may go.
        var inPack = learned with { Held = [.. learned.Held, new DoraHeld(0x80000010, robe, 1, 0x7F00, 0)] };
        var wear = DoraBuildSteps.Next(plan, Xp, inPack);
        Assert.Equal((DoraStepKind.Wear, robe, 0x80000010u, 0x7F00u), (wear.Kind, wear.Id, wear.Item, wear.Mask));

        // Worn already: skipped, and the next piece is asked.
        var worn = learned with { Held = [.. learned.Held, new DoraHeld(0x80000010, robe, 1, 0x7F00, 0x7F00)] };
        Assert.Equal((DoraStepKind.Spawn, sollerets), (DoraBuildSteps.Next(plan, Xp, worn).Kind, DoraBuildSteps.Next(plan, Xp, worn).Id));

        // The sollerets are held and the wear rule left them in the pack (the robe covers the feet): the build goes on to her items.
        var left = worn with { Held = [.. worn.Held, new DoraHeld(0x80000011, sollerets, 1, 0x100, 0)], OutfitLeft = new HashSet<uint> { sollerets } };
        var next = DoraBuildSteps.Next(plan, Xp, left);
        Assert.Equal((DoraStepKind.Spawn, Wand), (next.Kind, next.Id));
        Assert.Equal(DoraStepKind.Wear, DoraBuildSteps.Next(plan, Xp, left with { OutfitLeft = null }).Kind);
    }

    public static TheoryData<string, string> WrongBuilds() => new()
    {
        { "start", "she was created with Endurance 10, the build starts at 100" },
        { "level", "above the build's level 3" },
        { "ranks", "she has Focus at 5 ranks, above the build's 3" },
        { "skill", "she has Item Enchantment trained" },
        { "spent", "her experience went to something the build does not raise" },
        { "book", "her book holds 3 spell(s) that are no player spell of the build (spell 4411 among them" },
    };

    [Theory]
    [MemberData(nameof(WrongBuilds))]
    public void A_Dora_who_is_not_the_build_and_cannot_be_lowered_to_it_is_re_created(string what, string why)
    {
        var start = Build.Start.ToDictionary();
        start[MageTemplate.Endurance] = 10;
        var over = Stats(raised: true, lifeTrained: true);
        over[(Focus.Kind, Focus.Id)] = new DoraStat(5, 1500, false);
        var skill = Stats(raised: true, lifeTrained: true);
        skill[(MageStatKind.Skill, MageTemplate.ItemEnchantment)] = new DoraStat(0, 0, false);
        var her = what switch
        {
            "start" => Whole with { Start = start },
            "level" => Whole with { Level = 4, TotalXp = Plan.TotalXp + 1 },
            "ranks" => Whole with { Stats = over },
            "skill" => Whole with { Stats = skill },
            "book" => Whole with { ForeignSpells = 3, ForeignSpell = 4411 }, // a book filled before the build taught only what a scroll teaches
            _ => Named("trained") with { AvailableXp = 10 },
        };

        var step = DoraBuildSteps.Next(Plan, Xp, her);

        Assert.Equal(DoraStepKind.Recreate, step.Kind);
        Assert.Contains(why, step.Label, StringComparison.Ordinal);
    }

    private const string Temple = "tusker-temple-fort-tethana";

    /// <summary>
    /// Her buff pass's needs (<see cref="DoraBuild.NeedGrants"/>), counted as the game's rule counts them (<see cref="ComponentNeeds.PassesKept"/> passes): a component the ground's list lacks (the Silver and Gold Scarabs on
    /// the Temple, live 2026-12-02) at the shopping list's want; one the list carries (the Copper Scarab) at its line raised as the counters raise it. They go before her supplies, so the fit after them weighs them as held.
    /// </summary>
    [Fact]
    public void The_components_her_pass_lacked_are_granted_by_the_games_own_count_before_her_supplies()
    {
        var ground = Lifestone.Client.Session.Grounds.GroundCatalog.Get(Temple);
        var needs = new ComponentNeeds();
        needs.Note(688, "Silver Scarab", "Focus Self", 1);
        needs.Note(688, "Silver Scarab", "Willpower Self", 1);
        needs.Note(687, "Gold Scarab", "Focus Self", 1);
        needs.Note(686, "Copper Scarab", "Creature Enchantment Mastery Self", 30);
        var copper = ground.Supplies.Stock.First(l => l.Wcid == 686);

        var grants = DoraBuild.NeedGrants(needs, ground);

        Assert.Equal([(686u, Math.Max(copper.Keep, Math.Max(copper.TripUnder, 30) + 60)), (687u, 2), (688u, 4)], grants.Select(g => (g.Wcid, g.Count)));
        Assert.All(grants, g => Assert.False(g.Supply));
        Assert.Contains("no stock line of 'tusker-temple-fort-tethana' carries it", grants.Single(g => g.Wcid == 688).What, StringComparison.Ordinal);

        DoraGrant[] items = [new(Wand, 1, "a wand"), new(GearKit.PyrealWcid, 500, "coin"), new(Taper, 1000, "Prismatic Taper", true), new(686, copper.Keep, "Copper Scarab", true)];
        var merged = DoraBuild.WithNeeds(items, grants);
        Assert.Equal([Wand, GearKit.PyrealWcid, 686u, 687u, 688u, Taper], merged.Select(i => i.Wcid));
        Assert.Equal(grants[0].Count, merged.Single(i => i.Wcid == 686).Count); // the copper's line takes the need's count, uncapped
        Assert.EndsWith("; Silver Scarab 688 (one pass 2, two 4; holds 3)", DoraBuild.NeedsText(needs, w => w == 688 ? 3 : 0), StringComparison.Ordinal);
    }

    /// <summary>
    /// The build's start guard over the run's own start under grant (<see cref="DoraBuild.StartFault"/>): a trip still made and grant refused fail by name; grants in place are named; a burden over the counters' sale line is
    /// named and does not fail, since the run's start under grant says it and calls no trip, and the fit holds her under the line where the game slows her (live 2026-12-02 20:23:25 UTC: 8998 planned against the 90% line 8775,
    /// 92% of her 9750, where ACE's GetBurdenMod is still 1.0).
    /// </summary>
    [Fact]
    public void The_build_fails_by_name_when_the_runs_start_would_still_go_to_town()
    {
        var line = new Lifestone.Client.Session.Grounds.StockLine(686, "Copper Scarab", 20, 5, 2);
        RestockStart Start(string? burden = null, string? trip = null, string? floor = null, RestockStartGrant[]? grants = null) => new(grants ?? [], burden, trip, floor);

        Assert.Contains("restock = grant is refused for her", DoraBuild.StartFault(Temple, null, out _), StringComparison.Ordinal);
        Assert.Equal("the game's start check on tusker-temple-fort-tethana would still send her to town: 1 free slot(s), under the floor 3", DoraBuild.StartFault(Temple, Start(trip: "1 free slot(s), under the floor 3"), out _));
        Assert.Contains("would still send her to town: gear floor", DoraBuild.StartFault(Temple, Start(floor: "gear floor: 1 caster(s) held, 2 wanted"), out _), StringComparison.Ordinal);
        Assert.Null(DoraBuild.StartFault(Temple, Start(burden: "burden 92% over the line 90%"), out var over));
        Assert.Equal("over the counters' sale line, said at the start with no trip: burden 92% over the line 90%", over);
        Assert.Equal(100, StockFitRule.GameSlowsPercent);
        Assert.Null(DoraBuild.StartFault(Temple, Start(grants: [new RestockStartGrant(line, 19, 20, "under the session's start target 20")]), out var note));
        Assert.Equal("Copper Scarab 19 -> 20 (under the session's start target 20)", note);
        Assert.Null(DoraBuild.StartFault(Temple, Start(), out var none));
        Assert.Null(none);
    }

    /// <summary>
    /// The build's second grant pass runs after her buff pass, and her play earns experience (live 2026-12-02 18:01:35 UTC: 20,502,939 after the pass, the build's 20,502,261), so that pass reads the experience as hers:
    /// the first pass's own check still re-creates an old copy that is above the build.
    /// </summary>
    [Fact]
    public void Experience_her_play_earned_after_the_grants_is_not_an_old_copy()
    {
        var played = Whole with { TotalXp = Plan.TotalXp + 678 };

        Assert.Equal(DoraStepKind.Recreate, DoraBuildSteps.Next(Plan, Xp, played).Kind);
        Assert.Equal(DoraBuildSteps.Next(Plan, Xp, Whole).Kind, DoraBuildSteps.Next(Plan, Xp, played, played: true).Kind);
        Assert.Equal(DoraBuildSteps.Next(Plan, Xp, Whole).Kind, DoraBuildSteps.Next(Plan, Xp, played with { Level = Plan.Level + 1 }, played: true).Kind);
    }

    [Fact]
    public void A_missing_stat_a_short_credit_and_a_level_the_table_does_not_give_fail_by_name()
    {
        var noLife = Stats(raised: false, lifeTrained: false);
        noLife.Remove((MageStatKind.Skill, MageTemplate.LifeMagic));
        var levelled = Named("levelled");
        Assert.Contains("Life Magic is not in the character's description", DoraBuildSteps.Next(Plan, Xp, levelled with { Stats = noLife }).Label, StringComparison.Ordinal);

        var poor = DoraBuildSteps.Next(Plan, Xp, levelled with { Credits = 3 });
        Assert.Equal(DoraStepKind.Fault, poor.Kind);
        Assert.Contains("costs 12 credits and she holds 3", poor.Label, StringComparison.Ordinal);

        var level = DoraBuildSteps.Next(Plan, Xp, levelled with { Level = 2 });
        Assert.Equal(DoraStepKind.Fault, level.Kind);
        Assert.Contains("reads level 2", level.Label, StringComparison.Ordinal);
    }

    [Fact]
    public void Dora_plays_by_the_climbers_rules_on_her_own_account_and_may_be_granted()
    {
        var policy = Policies.TestClimber(); // her first file (AutopilotSettingsFile.FirstTestClimber), the one her launcher puts in her slot
        Assert.True(policy.WarLadder && policy.BuffsByPlay && policy.StarterFoci && policy.ManaBySum && policy.EnduranceForCoordination);
        Assert.False(policy.CheatFree);
        Assert.True(Policies.ModelClimber().CheatFree); // the climbers stay cheat-free

        Assert.Equal(TestAccounts.Dora, TestAccounts.AccountOf("Dora"));
        Assert.True(AutomatedAccountRule.TryCharacters(TestAccounts.Dora, "Dora", "Dora", out _));
        Assert.False(AutomatedAccountRule.TryCharacters(TestAccounts.Dora, "Qwinnie", null, out var other));
        Assert.Contains("only Dora", other, StringComparison.Ordinal);
        Assert.False(AutomatedAccountRule.TryCharacters(TestAccounts.Qwinnie, "Dora", null, out _));

        // Her default build is the model climber's creation: the six values of the dungeon fit's own build file of her.
        Assert.Equal("Strength 10, Endurance 100, Coordination 10, Quickness 10, Focus 100, Self 100", DoraBuild.Default.StartLine);
        var plan = Lifestone.Client.Session.Scenarios.Journey.JourneyPlans.ClimberFor("dora");
        Assert.Equal(("Dora", "dora"), (plan.Character, plan.Account));
    }

    /// <summary>
    /// Whether the build ties her Primary Portal Recall before the hop (<see cref="DoraBuild.PortalTieOf"/>), on the hand profile of tusker-temple-fort-tethana and that profile changed one fact at a time: the portal and its
    /// tie point are the profile's (guid 0x72A80000, tie point cell 0x2A800013; its entry admits level 40 and up).
    /// </summary>
    [Theory]
    [InlineData("tethana", true, true, 40, "tie", "tie Primary Portal Recall to the portal of 'tusker-temple-fort-tethana'")]
    [InlineData("no-hop", true, true, 40, "skip", "no hop is asked for")]
    [InlineData("outdoor", true, true, 40, "skip", "an outdoor ground")]
    [InlineData("no-portal", true, true, 40, "skip", "names no portal")]
    [InlineData("untieable", true, true, 40, "skip", "cannot be tied (NoRecall)")]
    [InlineData("tethana", false, true, 40, "skip", "her book holds no Primary Portal Tie 47")]
    [InlineData("tethana", true, false, 40, "skip", "her book holds no Primary Portal Recall 48")]
    [InlineData("tethana", true, true, 39, "refuse", "refuses her level (gate:entry:tusker-temple-fort-tethana:39<40)")] // ACE's tie reads the portal's use requirements
    public void The_hop_ties_her_portal_recall_only_where_the_runs_way_in_has_a_portal_tie(string given, bool knowsTie, bool knowsRecall, int level, string outcome, string why)
    {
        var tethana = Lifestone.Client.Session.Grounds.GroundCatalog.Get("tusker-temple-fort-tethana");
        var hop = given switch
        {
            "no-hop" => null,
            "outdoor" => tethana with { Kind = Lifestone.Client.Session.Grounds.GroundKind.Outdoor },
            "no-portal" => tethana with { Portal = null },
            "untieable" => tethana with { Entry = tethana.Entry! with { Tieable = false } },
            _ => tethana,
        };

        var plan = DoraBuild.PortalTieOf(hop, knowsTie, knowsRecall, level);

        Assert.Contains(why, plan.Why, StringComparison.Ordinal);
        Assert.Equal(outcome == "refuse", plan.Refused);
        Assert.Equal(outcome == "tie", plan.Portal is not null);
        if (plan.Portal is { } portal)
        {
            Assert.Equal(0x72A80000u, portal.Guid);
            Assert.Equal(0x2A800013u, portal.FrontCell);
            Assert.Equal(47u, portal.TieSpell);
        }
    }

    /// <summary>
    /// Her Primary Portal Tie one step at a time (<see cref="DoraBuild.PortalTieNext"/>): the portal waited for after the place, her mana filled by the mod as the Lifestone Tie's is, the cast at the portal, ACE's line,
    /// and one cast more as the one recovery. The portal's guid, the mana and the tie's cost (50 here) are test arguments.
    /// </summary>
    [Theory]
    [InlineData(0u, 1, 300, null, false, 0, 0, 0, 0, DoraTieKind.Wait)] // the portal not yet in sight after the place
    [InlineData(0u, 12, 300, null, false, 0, 0, 0, 0, DoraTieKind.Unlinked)] // not in sight within its bound
    [InlineData(0x72A80000u, 1, 17, null, false, 0, 0, 0, 0, DoraTieKind.Fill)] // her mana under the tie's: the server fills it
    [InlineData(0x72A80000u, 1, 17, null, false, 0, 1, 29, 0, DoraTieKind.Wait)] // the fill's read is waited for
    [InlineData(0x72A80000u, 1, 17, null, false, 0, 1, 30, 0, DoraTieKind.Fill)] // its one recovery
    [InlineData(0x72A80000u, 1, 17, null, false, 0, 2, 30, 0, DoraTieKind.Unlinked)] // then a stop by name
    [InlineData(0x72A80000u, 1, 300, null, false, 0, 0, 0, 0, DoraTieKind.Cast)]
    [InlineData(0x72A80000u, 1, null, null, false, 0, 0, 0, 0, DoraTieKind.Cast)] // mana not read: the cast's own refusal names it
    [InlineData(0x72A80000u, 1, 10, CastEnd.Running, false, 1, 0, 0, 0, DoraTieKind.Wait)] // in flight: the mana it spent is no shortfall
    [InlineData(0x72A80000u, 1, 10, CastEnd.Unproven, false, 1, 0, 0, 4.9, DoraTieKind.Wait)] // sent: ACE's line is waited for
    [InlineData(0x72A80000u, 1, 10, CastEnd.Unproven, true, 1, 0, 0, 1, DoraTieKind.Tied)]
    [InlineData(0x72A80000u, 1, 10, CastEnd.Running, true, 1, 0, 0, 0, DoraTieKind.Tied)] // the line comes before the cast's own end
    [InlineData(0x72A80000u, 1, 300, CastEnd.Unproven, false, 1, 0, 0, 5, DoraTieKind.Cast)] // no line within its bound: the one recovery
    [InlineData(0x72A80000u, 1, 10, CastEnd.Fizzled, false, 1, 0, 0, 5, DoraTieKind.Fill)] // the recovery fills her mana first
    [InlineData(0x72A80000u, 1, 300, CastEnd.Unproven, false, 2, 0, 0, 5, DoraTieKind.Unlinked)] // the recovery ended with no line: a stop by name
    [InlineData(0x72A80000u, 1, 300, CastEnd.Unproven, true, 2, 0, 0, 9, DoraTieKind.Tied)] // a line read late still counts
    public void The_portal_tie_waits_for_the_portal_fills_her_mana_casts_and_ends_on_ACEs_line_with_one_recovery(uint found, double sinceArrived, int? mana, CastEnd? cast, bool linked, int casts, int fills, double sinceFill, double ended, DoraTieKind kind)
    {
        var portal = Lifestone.Client.Session.Grounds.GroundCatalog.Get("tusker-temple-fort-tethana").Portal!;

        var step = DoraBuild.PortalTieNext(portal, found, sinceArrived, mana is { } m ? (uint)m : null, 50, cast, linked, casts, fills, sinceFill, ended);

        Assert.Equal(kind, step.Kind);
        Assert.False(string.IsNullOrWhiteSpace(step.Why));
        Assert.True(kind != DoraTieKind.Cast || step.Why.StartsWith(cast is null ? "cast Primary Portal Tie 47" : "recovery:", StringComparison.Ordinal), step.Why);
    }

    [Theory]
    [InlineData(DoraTieKind.Unlinked, true)] // after a recall home she would walk back in
    [InlineData(DoraTieKind.Tied, false)]
    public void A_portal_tie_that_did_not_link_fails_the_hop(DoraTieKind kind, bool fails)
    {
        var fault = DoraBuild.PortalTieFault(new DoraTie(kind, "why"), "tusker-temple-fort-tethana");

        Assert.Equal(fails, fault is not null);
        Assert.True(fault is null || (fault.StartsWith("portal tie: why", StringComparison.Ordinal) && fault.Contains("'tusker-temple-fort-tethana'", StringComparison.Ordinal)), fault);
    }
}

/// <summary>Her plan on the retail XpTable and creation, with the ladder's ground for the level (skipped without the dats).</summary>
public sealed class DoraBuildDatTests(Lifestone.Data.Tests.DatSetFixture fixture, Xunit.Abstractions.ITestOutputHelper output) : IClassFixture<Lifestone.Data.Tests.DatSetFixture>
{
    [Lifestone.Data.Tests.RequiresDatsTheory]
    [InlineData(10, "tusker-retreat")]
    [InlineData(40, "tusker-barracks")]
    [InlineData(80, "tusker-armory")]
    public void The_default_build_at_a_level_spends_what_the_level_earned_and_is_stocked_by_its_rungs_ground(int level, string rungGround)
    {
        var table = XpTableData.Load(fixture.Dats);
        var ladder = Lifestone.Client.Session.Grounds.LadderLoader.WarMage;
        var creation = ClimberCreateScenario.PlanFromDats(fixture.Dats, buffBot: false);
        var spells = Lifestone.Data.Magic.SpellTableData.Load(fixture.Dats).Spells;
        var ground = DoraBuild.GroundFor(table, ladder, DoraBuild.Default, level, creation);
        var plan = DoraBuild.Plan(table, ladder, DoraBuild.Default, level, creation, CharGenData.Load(fixture.Dats).GetHeritage(HeadlessCharacter.Heritage).AttributeCredits, ground, Lifestone.Client.Session.Grounds.ScrivenerCatalog.Default, spells);
        output.WriteLine(plan.Describe());
        output.WriteLine($"level {level}: the rung owner's ground '{ground.Key}'; {plan.Spells.Count} player spells");

        // The rung's one owner gives the build its level's own ground: every spell known and every buff up open the gates a climber of that level has passed.
        Assert.Equal(rungGround, ground.Key);
        // Every player spell and no other: each spell a scroll in the world teaches (scroll-spells.json: 2,413 by its query), at every level; her skill decides what she casts.
        var scrolls = Lifestone.Client.Session.Grounds.ScrollSpells.Default;
        Assert.Equal(2413, scrolls.Ids.Count);
        Assert.Contains("WHERE w.type = 34", scrolls.Source, StringComparison.Ordinal);
        Assert.Empty(plan.Spells.Except(scrolls.Ids));
        Assert.Equal(scrolls.Ids.Count(spells.ContainsKey), plan.Spells.Count);
        output.WriteLine($"level {level}: player spells {plan.Spells.Count} of the spell table's {spells.Count}; scroll spells the table lacks: {scrolls.Ids.Count(id => !spells.ContainsKey(id))}");
        Assert.Contains(plan.Spells, id => spells[id].Name.StartsWith("Lifestone Recall", StringComparison.Ordinal));
        var exit = DoraBuild.AcademyExitFacts();
        Assert.Equal((29324u, 29335u, 0x01B0u), (exit.NpcWcid, exit.TokenWcid, exit.RoomCell & 0xFFFFu)); // Jonathan, the Exit Token, his room (quests/academy-skip.json)

        Assert.Equal((long)table.XpForLevel(level), plan.TotalXp);
        Assert.Equal(plan.Raises.Count, plan.Raises.Select(r => (r.Kind, r.Id)).Distinct().Count()); // one raise a stat
        var cost = plan.Raises.Sum(r => (long)r.XpRemaining(table, 0));
        output.WriteLine($"level {level}: the raises cost {cost:N0} of {plan.TotalXp:N0}");
        Assert.True(cost <= plan.TotalXp, $"the raises cost {cost:N0}, over the level's {plan.TotalXp:N0}");
        Assert.Contains(plan.Items, i => i.Wcid == GearKit.PrismaticTaperWcid && i.Count > 0);
        Assert.NotEqual(0u, plan.CasterWcid);
        Assert.All(plan.Items.Where(i => i.Wcid is GearKit.PrismaticTaperWcid), i => Assert.True(i.Supply));
        Assert.DoesNotContain(plan.Items, i => i.Supply && i.Wcid == GearKit.PyrealWcid);

        // Her Strength floor (StrengthFloor.Want over her kit's burden, held to the planner's cap), and what her own trip's budget (PackBudgetRule.Plan) then leaves each line at, worked here on her base
        // Strength with nothing held but her kit's caster, foci and coin at their known burdens: the live read (DoraBuild.SupplyCaps, the supply fit) adds her starting outfit.
        var strength = (int)DoraBuild.Default.Start[MageTemplate.Strength] + (plan.Raises.FirstOrDefault(r => r.Kind == MageStatKind.Attribute && r.Id == MageTemplate.Strength)?.Ranks ?? 0);
        var capacity = Lifestone.Data.Motion.EncumbranceSystem.EncumbranceCapacity(strength, 0);
        var fixedBurden = plan.Items.Where(i => !i.Supply).Sum(i => (long)i.Count * PackBudgetRule.UnitBurdenOf(i.Wcid, ground));
        var lines = new List<PackLine>();
        foreach (var l in ground.Supplies.Stock)
        {
            lines.Add(new PackLine(l.Wcid, l.Name, ground.IsCarried(l.Wcid) ? PackLineKind.Held : PackLineKind.Stock, 0, l.Keep, Math.Max(l.TripUnder, l.StopUnder), PackBudgetRule.UnitBurdenOf(l.Wcid, ground), false));
        }

        foreach (var t in ground.TownStock.Where(t => lines.All(l => l.Wcid != t.Wcid)))
        {
            lines.Add(new PackLine(t.Wcid, t.Name, PackLineKind.Town, 0, t.Keep, t.TripUnder, t.Burden, false));
        }

        var budget = PackBudgetRule.Plan(capacity, MageLootThresholds.LoadLineOf(ground), fixedBurden, 0, lines, new PackUseMeasure(0, new Dictionary<uint, int>(), 0, 0, 0, 0, 0));
        output.WriteLine($"level {level}: Strength {strength}, capacity {capacity}, load line {budget.LoadLinePercent}% = {budget.Line}, fixed {budget.Fixed}, budget {budget.Budget}, at keeps {budget.AtTop}, at needs {budget.AtLow}, verdict {budget.Verdict}, planned {budget.Planned}");
        foreach (var cut in budget.Cuts)
        {
            output.WriteLine($"level {level}:   {cut.Line.Name} ({cut.Line.Wcid}) keep {cut.Line.Keep} line {cut.Line.Floor} unit {cut.Line.Unit} -> {cut.Target}");
        }
        Assert.DoesNotContain(plan.Items, i => GearKit.FloorWeenieOf(i.Wcid) is { } w && (w.ItemType & (GearKit.ItemTypeArmor | GearKit.ItemTypeClothing)) != 0); // no armour among her items
        Assert.Equal([40439u, 33606u, 33605u, 41513u], plan.Outfit.Select(o => o.Wcid)); // the Pathwarden chest's four, in quests/pathwarden.json's order: the robe, the gauntlets, the sollerets, the trinket

        // A Dora just created is this build's start, so the first step is the level's experience, never a re-creation.
        var intent = DoraBuild.Intent(HeadlessCharacter.RetailSkillClasses(fixture.Dats), creation, DoraBuild.Default);
        Assert.Equal((10u, 100u, 10u, 10u, 100u, 100u), (intent.Strength, intent.Endurance, intent.Coordination, intent.Quickness, intent.Focus, intent.Self));
    }

    /// <summary>The files of a generated ground under <paramref name="key"/>: a hand profile's text under that key, with a proof made for it. The proof's cache key names a land graph, as a proved walk's does.</summary>
    private static Lifestone.Client.Session.Grounds.GeneratedGroundFiles HopFiles(string key, string? refusal = null, bool arrival = true, bool proof = true)
    {
        var profile = System.Text.Json.Nodes.JsonNode.Parse(Lifestone.Client.Session.Grounds.GroundCatalog.ResourceText("tusker-armory.json")!)!.AsObject();
        profile["key"] = key;
        if (!arrival)
        {
            profile.Remove("arrival");
        }

        var text = profile.ToJsonString();
        var cacheKey = new Dictionary<string, string> { [Lifestone.Client.Session.Grounds.GeneratedGrounds.LandGraphKey] = "7" };
        return new(key, text, proof ? Lifestone.Client.Session.Grounds.GeneratedGrounds.ProofJson(key, text, refusal is null ? [] : [refusal], true, true, cacheKey, []) : null, null);
    }

    /// <summary>
    /// The hop's ground (<see cref="DoraBuild.HopGround"/>): a hand profile's key with no folder; a generated ground of the folder whose proof stands, its land graph's version unread; and each way there is
    /// none, by name: no folder, no profile in the folder, no proof, a refusal standing, a profile with no arrival.
    /// </summary>
    [Theory]
    [InlineData("hand", "tusker-armory", null)]
    [InlineData("generated", "auto-test-armory-0001", null)]
    [InlineData("no-folder", "auto-test-armory-0001", "'auto-test-armory-0001' is not a hunting ground's key: no hand profile has it, and no grounds folder was given")]
    [InlineData("not-in-folder", "auto-test-armory-0001", "'auto-test-armory-0001' is not a hunting ground's key: no hand profile has it, and the grounds folder holds no auto-test-armory-0001/auto-test-armory-0001.json")]
    [InlineData("no-proof", "auto-test-armory-0001", "'auto-test-armory-0001' is a generated ground that may not be hopped to: TODO(auto-ground-body-run): no proof stands beside the profile")]
    [InlineData("refused", "auto-test-armory-0001", "'auto-test-armory-0001' is a generated ground that may not be hopped to: TODO(auto-ground-levers): a lever")]
    [InlineData("no-arrival", "auto-test-armory-0001", "'auto-test-armory-0001' is a generated ground that may not be hopped to: the catalog refuses the profile: ")]
    public void The_hop_reads_a_hand_profile_or_a_generated_ground_of_the_folder_and_names_what_is_missing(string given, string key, string? problem)
    {
        var files = given switch
        {
            "hand" or "no-folder" => null,
            "generated" => HopFiles(key),
            "not-in-folder" => new Lifestone.Client.Session.Grounds.GeneratedGroundFiles(key, null, null, null),
            "no-proof" => HopFiles(key, proof: false),
            "refused" => HopFiles(key, refusal: "TODO(auto-ground-levers): a lever"),
            _ => HopFiles(key, arrival: false),
        };

        var ground = DoraBuild.HopGround(key, files, out var why);

        if (problem is null)
        {
            Assert.Null(why);
            Assert.Equal(key, ground!.Key);
            Assert.Equal(Lifestone.Client.Session.Grounds.GroundCatalog.Get("tusker-armory").Arrival, ground.Arrival); // the profile's own arrival is where she is placed
        }
        else
        {
            Assert.Null(ground);
            Assert.StartsWith(problem, why, StringComparison.Ordinal);
            Assert.True(given != "no-arrival" || why!.Contains("arrival", StringComparison.Ordinal), why);
        }
    }

    /// <summary>
    /// The hop's check after the place (<see cref="DoraBuild.HopArrival"/>): where she stands counts only after the place's transit, or after the settle bound with none. The arrival is cell 0x545701C5
    /// (a landblock number chosen here); 0xA9B40021 is another landblock.
    /// </summary>
    [Theory]
    [InlineData(true, 0xA9B40021u, false, 1, DoraBuild.HopVerdict.Wait)] // confirmed, still at home: the transit has not begun
    [InlineData(true, 0x545701C5u, false, 1, DoraBuild.HopVerdict.Wait)] // in the landblock with no transit seen: not yet proof
    [InlineData(false, 0xA9B40021u, true, 2, DoraBuild.HopVerdict.Wait)] // in portal space
    [InlineData(false, 0u, true, 40, DoraBuild.HopVerdict.Wait)] // still in portal space past the bound: the scenario's named wait fails it
    [InlineData(true, 0x54570100u, true, 5, DoraBuild.HopVerdict.Arrived)] // another cell of the arrival's landblock
    [InlineData(true, 0xA9B40021u, true, 5, DoraBuild.HopVerdict.Elsewhere)]
    [InlineData(true, 0x545701C5u, false, 30, DoraBuild.HopVerdict.ArrivedUnseen)]
    [InlineData(true, 0xA9B40021u, false, 30, DoraBuild.HopVerdict.Elsewhere)] // the place moved her nowhere
    public void The_hop_counts_her_landblock_only_after_the_places_transit(bool present, uint cell, bool transitSeen, double waited, DoraBuild.HopVerdict verdict) =>
        Assert.Equal(verdict, DoraBuild.HopArrival(present, cell, 0x545701C5, transitSeen, waited, DoraBuildScenario.SettleSeconds));

    /// <summary>
    /// Her vitals at the hand-off (<see cref="DoraBuild.VitalsStep"/>): full goes on, short asks the mod once, a confirmed fill the read model does not show within the bound is asked once more as the one recovery,
    /// then fails; a vital missing from her description fails at the bound. The bound is the scenario's <see cref="DoraBuildScenario.SettleSeconds"/>.
    /// </summary>
    [Theory]
    [InlineData(DoraBuild.VitalsVerdict.Full, false, false, 0, DoraBuild.VitalsMove.Done)] // full at the hand-off: nothing is asked
    [InlineData(DoraBuild.VitalsVerdict.Full, true, true, 29, DoraBuild.VitalsMove.Done)]
    [InlineData(DoraBuild.VitalsVerdict.Short, false, false, 0, DoraBuild.VitalsMove.Send)]
    [InlineData(DoraBuild.VitalsVerdict.Short, true, false, 1, DoraBuild.VitalsMove.Wait)] // ACE's three updates follow the reply
    [InlineData(DoraBuild.VitalsVerdict.Short, true, false, 30, DoraBuild.VitalsMove.Recover)]
    [InlineData(DoraBuild.VitalsVerdict.Short, true, true, 1, DoraBuild.VitalsMove.Wait)]
    [InlineData(DoraBuild.VitalsVerdict.Short, true, true, 30, DoraBuild.VitalsMove.Fail)]
    [InlineData(DoraBuild.VitalsVerdict.Unknown, false, false, 1, DoraBuild.VitalsMove.Wait)]
    [InlineData(DoraBuild.VitalsVerdict.Unknown, false, false, 30, DoraBuild.VitalsMove.Fail)]
    public void Her_vitals_are_checked_filled_once_and_checked_again_with_one_recovery(DoraBuild.VitalsVerdict verdict, bool sent, bool recovered, double waited, DoraBuild.VitalsMove move) =>
        Assert.Equal(move, DoraBuild.VitalsStep(verdict, sent, recovered, waited, DoraBuildScenario.SettleSeconds));

    /// <summary>The read of her three vitals (<see cref="DoraBuild.ReadVitals"/>): the maximums are the read model's (start plus ranks here, with no attributes), and one vital under its maximum is short.</summary>
    [Fact]
    public void Her_vitals_are_read_against_the_read_models_maximums()
    {
        var q = new PlayerQualities();
        Assert.Equal(DoraBuild.VitalsVerdict.Unknown, DoraBuild.ReadVitals(q, out _, out _));
        q.Vitals[MageTemplate.MaxHealth] = new VitalDesc(MageTemplate.MaxHealth, 0, 100, 0, 100);
        q.Vitals[MageTemplate.MaxStamina] = new VitalDesc(MageTemplate.MaxStamina, 0, 60, 0, 60);
        q.Vitals[MageTemplate.MaxMana] = new VitalDesc(MageTemplate.MaxMana, 0, 90, 0, 21);
        q.IsKnown = true;
        Assert.Equal(DoraBuild.VitalsVerdict.Short, DoraBuild.ReadVitals(q, out var current, out var max));
        Assert.Equal("health 100 of 100, stamina 60 of 60, mana 21 of 90", DoraBuild.VitalsText(current, max));
        q.Vitals[MageTemplate.MaxMana] = new VitalDesc(MageTemplate.MaxMana, 0, 90, 0, 90);
        Assert.Equal(DoraBuild.VitalsVerdict.Full, DoraBuild.ReadVitals(q, out _, out _));
        q.Vitals.Remove(MageTemplate.MaxStamina);
        Assert.Equal(DoraBuild.VitalsVerdict.Unknown, DoraBuild.ReadVitals(q, out _, out _));
    }

    /// <summary>
    /// Her Lifestone Tie one step at a time (<see cref="DoraBuild.TieNext"/>): the bind alone leaves Lifestone Recall refused (live 2026-12-01 13:13:32 UTC, 0x049E), so the build casts the tie at the lifestone and reads
    /// ACE's line. The lifestone's guid, the mana and the tie's cost (50 here) are test arguments.
    /// </summary>
    [Theory]
    [InlineData(false, true, 0x7A9B404Fu, 300, null, false, 0, 0, 0, DoraTieKind.Skipped)] // no Lifestone Tie in her book
    [InlineData(true, false, 0x7A9B404Fu, 300, null, false, 0, 0, 0, DoraTieKind.Skipped)] // no Lifestone Recall: the tie serves nothing
    [InlineData(true, true, 0u, 300, null, false, 0, 0, 0, DoraTieKind.Unlinked)] // no lifestone near her
    [InlineData(true, true, 0x7A9B404Fu, 17, null, false, 0, 0, 0, DoraTieKind.Fill)] // her mana after the pass is under the tie's: the server fills it, no rest (live 17:34:24 UTC: mana 49 of a 50 tie)
    [InlineData(true, true, 0x7A9B404Fu, 17, null, false, 1, 29, 0, DoraTieKind.Wait)] // the fill's read is waited for
    [InlineData(true, true, 0x7A9B404Fu, 17, null, false, 1, 30, 0, DoraTieKind.Fill)] // its one recovery
    [InlineData(true, true, 0x7A9B404Fu, 17, null, false, 2, 30, 0, DoraTieKind.Unlinked)] // then a stop by name
    [InlineData(true, true, 0x7A9B404Fu, 50, null, false, 1, 2, 0, DoraTieKind.Cast)] // the fill landed
    [InlineData(true, true, 0x7A9B404Fu, null, null, false, 0, 0, 0, DoraTieKind.Cast)] // mana not read: the cast's own refusal names it
    [InlineData(true, true, 0x7A9B404Fu, 10, CastEnd.Running, false, 0, 0, 0, DoraTieKind.Wait)] // in flight: the mana it spent is no shortfall
    [InlineData(true, true, 0x7A9B404Fu, 10, CastEnd.Unproven, false, 0, 0, 4.9, DoraTieKind.Wait)] // sent: ACE's line is waited for
    [InlineData(true, true, 0x7A9B404Fu, 10, CastEnd.Unproven, true, 0, 0, 1, DoraTieKind.Tied)]
    [InlineData(true, true, 0x7A9B404Fu, 10, CastEnd.Running, true, 0, 0, 0, DoraTieKind.Tied)] // the line comes before the cast's own end
    [InlineData(true, true, 0x7A9B404Fu, 10, CastEnd.Unproven, false, 0, 0, 5, DoraTieKind.Unlinked)] // no line within its bound
    [InlineData(true, true, 0x7A9B404Fu, 300, CastEnd.Fizzled, false, 0, 0, 5, DoraTieKind.Unlinked)] // the fizzle cap
    public void The_tie_has_its_mana_filled_casts_at_the_lifestone_and_ends_on_ACEs_line(bool knowsTie, bool knowsRecall, uint lifestone, int? mana, CastEnd? cast, bool linked, int fills, double sinceFill, double ended, DoraTieKind kind)
    {
        var step = DoraBuild.TieNext(knowsTie, knowsRecall, lifestone, mana is { } m ? (uint)m : null, 50, cast, linked, fills, sinceFill, ended);

        Assert.Equal(kind, step.Kind);
        Assert.False(string.IsNullOrWhiteSpace(step.Why));
    }

    [Theory]
    [InlineData(DoraTieKind.Unlinked, "tusker-armory", true)] // a hop with no tie would leave her in the ground with no recall home
    [InlineData(DoraTieKind.Skipped, "tusker-armory", true)]
    [InlineData(DoraTieKind.Tied, "tusker-armory", false)]
    [InlineData(DoraTieKind.Unlinked, null, false)] // at home the autopilot's own bind ties her
    [InlineData(DoraTieKind.Skipped, null, false)]
    public void A_tie_that_did_not_link_fails_only_a_build_that_hops(DoraTieKind kind, string? hop, bool fails)
    {
        var fault = DoraBuild.TieFault(new DoraTie(kind, "why"), hop);

        Assert.Equal(fails, fault is not null);
        Assert.True(fault is null || (fault.StartsWith("tie: why", StringComparison.Ordinal) && fault.Contains("'" + hop + "'", StringComparison.Ordinal)), fault);
    }

    /// <summary>A hop stands only where the character has a way home from inside the ground. A swordsman casts no recall and walks, so a ground left by recall is refused; a mage from a file has no tie for hers.</summary>
    [Fact]
    public void A_hop_is_refused_by_name_where_the_character_has_no_way_home()
    {
        var rungs = Lifestone.Client.Session.Grounds.LadderLoader.For(CharacterRole.Fighter).Rungs.Where(r => r.GroundKey is not null).ToList();
        Assert.NotEmpty(rungs);
        Assert.All(rungs, r => Assert.Null(DoraBuild.HopFault(Lifestone.Client.Session.Grounds.GroundCatalog.Get(r.GroundKey!), CharacterRole.Fighter, r.Band.From, fromFile: true)));

        var temple = Lifestone.Client.Session.Grounds.GroundCatalog.Get("tusker-temple-fort-tethana");
        var his = DoraBuild.HopFault(temple, CharacterRole.Fighter, 60, fromFile: false);
        Assert.StartsWith("the hop to 'tusker-temple-fort-tethana' is refused: the swordsman casts no recall", his, StringComparison.Ordinal);
        Assert.Contains("tusker-temple-fort-tethana is left by recall", his, StringComparison.Ordinal);
        Assert.Null(DoraBuild.HopFault(temple, CharacterRole.WarMage, 60, fromFile: false)); // her own build ties her at the end of its buff pass
        Assert.StartsWith("TODO(dora-copy-tie): the hop to 'tusker-temple-fort-tethana' is refused", DoraBuild.HopFault(temple, CharacterRole.WarMage, 60, fromFile: true), StringComparison.Ordinal);
    }

    [Fact]
    public void A_creation_garment_of_a_cloned_weenie_comes_off_for_the_clone_and_a_worn_clone_stays()
    {
        const uint Breeches = 2604, Creation = 0x800032DA, Clone = 0x800032AA, Next = 0x800032AB, Legs = 0x44, Cover = 0x1;
        static PathwardenWear.WornPiece On(uint guid) => new(guid, Breeches, "Wide Breeches", Legs, Cover);

        var creation = new[] { On(Creation) };
        var first = PathwardenWear.Plan(Clone, creation, Cover, Legs, DoraBuild.StaysOn([], creation, [Clone]));
        Assert.Null(first.Blocker);
        Assert.Equal(Creation, Assert.Single(first.TakeOff).Guid);

        var cloned = new[] { On(Clone) };
        var second = PathwardenWear.Plan(Next, cloned, Cover, Legs, DoraBuild.StaysOn([], cloned, [Clone, Next]));
        Assert.Equal(Clone, second.Blocker?.Guid);
    }
}
