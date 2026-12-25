using DatReaderWriter.Enums;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed class DailyShoppingTests
{
    private const string Key = "massein-mosswart-kill-task";
    private const string Bolt = "Lightning Bolt";
    private static readonly JobBoltNeed ZahirBolt = new("zahir-elemental-kill-task", "auto-malignant-tabernacle-536c", "pierce", "Force Bolt", "pierce");
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly ScrivenerCatalog Catalog = ScrivenerCatalog.Default;
    private readonly QuestTimers _timers = new("Test");
    private readonly GameState _state = new();
    private readonly Dictionary<uint, SpellInfo> _spells = [];
    private readonly ITestOutputHelper _output;

    private static AutopilotOptions Options(string selection = "35-126", string key = Key) =>
        AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(["--daily-quests=on", "--autopilot-job=level-up"])) with
        {
            EverySpell = false,
            GroundRules = AutopilotGroundRules.Of("Autopilot-Test.ini",
                AutopilotSettingsFile.Parse($"[Settings]\nplays_as = climber\n[Quests]\n{key} = {selection}\n").Settings),
        };

    public DailyShoppingTests(ITestOutputHelper output)
    {
        _output = output;
        PrepareMage(_state);
    }

    private void PrepareMage(GameState state)
    {
        state.Policy = Policies.Climber();
        var q = state.Self.Qualities;
        q.IsKnown = true;
        q.Ints[PlayerQualities.LevelProperty] = 34;
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        foreach (var school in new[] { MageTemplate.WarMagic, MageTemplate.LifeMagic, MageTemplate.ItemEnchantment })
        {
            q.Skills[school] = new SkillDesc(school, 200, 1, 2u, 0, 0u, 0, 0);
        }

        state.Self.Spellbook.IsKnown = true;
        foreach (var spell in Catalog.LineSpells(Bolt).Concat(Catalog.LineSpells("Heal Self")))
        {
            _spells[spell.SpellId] = WorldActionRig.Spell(spell.SpellId, SpellType.Enchantment) with { Power = spell.Power };
            if (spell.Level <= 4) state.Self.Spellbook.Learn(spell.SpellId);
        }
    }

    private IReadOnlyList<DailySpell> Shopping(AutopilotOptions options) =>
        DailyHuntReadiness.Shopping(options, _timers, Now, _state, _spells, GroundCatalog.Get("tusker-quarters"), LadderLoader.WarMage);

    private IReadOnlyList<LearnNeed> Plan(int level, string selection = "35-126")
    {
        _state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = level;
        var ground = GroundCatalog.Get("tusker-quarters");
        var rung = ScrivenerLearnPlan.RungOf(LadderLoader.WarMage, ground.Key, _state)!;
        return EverySpellKeep.PlanNeeds(_state, ground, rung, [], Shopping(Options(selection)));
    }

    [Theory]
    [InlineData(34)]
    [InlineData(35)]
    [InlineData(44)]
    public void The_ordinary_trip_covers_the_early_daily_before_the_home_pass(int level)
    {
        var needs = Plan(level);
        var bolt = Assert.Single(needs, n => n.Line.Name == Bolt);
        Assert.Equal((5, LearnNeedKind.OffHome), (bolt.Target, bolt.Kind));
        Assert.Equal(bolt, needs.First(n => n.Kind == LearnNeedKind.OffHome));
        Assert.Contains(Key, bolt.Why, StringComparison.Ordinal);
        Assert.Single(needs, n => n.Line.Name == "Heal Self" && n.Target == 5);
        Assert.False(DailyQuests.Judge(QuestCatalog.Get(Key), level, _timers, Now).Takes);
    }

    [Fact]
    public void Zahirs_preferred_bolt_uses_the_same_cover_for_departure_as_for_shopping()
    {
        var ground = GroundCatalog.Get("tusker-armory");
        // Candidate 2's level 55 save. The book has Focus V and VI but cannot bootstrap
        // War Magic Mastery VI alone. The shop reads Koji's cover for the trip.
        var q = _state.Self.Qualities;
        q.Ints[PlayerQualities.LevelProperty] = 55;
        foreach (var id in new[] { MageTemplate.Focus, MageTemplate.Self })
        {
            q.Attributes[id] = new AttributeDesc(id, 112, 100, 0);
        }
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 163, 1, 3u, 0, 10u, 0, 0);
        q.Skills[MageTemplate.CreatureEnchantment] = new SkillDesc(MageTemplate.CreatureEnchantment, 122, 1, 2u, 0, 0u, 0, 0);
        foreach (var (line, level) in new[] { ("Focus Self", 5), ("Focus Self", 6), ("War Magic Mastery Self", 6), ("Force Bolt", 1) })
        {
            _state.Self.Spellbook.Learn(Catalog.LineSpells(line).Single(s => s.Level == level).SpellId);
        }
        IReadOnlyList<LearnNeed> Missing() => JobBolt.Missing(_state, ground, LadderLoader.WarMage, [ZahirBolt]);

        Assert.Equal(5, Assert.Single(Missing()).Target);
        BuffBotCover.For(_state).Set(true, "Koji");
        Assert.Equal(6, Assert.Single(Missing()).Target);
        _state.Self.Spellbook.Learn(Catalog.LineSpells(ZahirBolt.Line).Single(s => s.Level == 6).SpellId);
        Assert.Empty(Missing());
        BuffBotCover.For(_state).Set(false, "solo");
        Assert.Equal(5, Assert.Single(Missing()).Target);
    }

    [Theory]
    [InlineData(7, 300)]
    [InlineData(8, 400)]
    public void Looted_bolts_above_the_shop_ranks_count_only_when_reliable(int rank, int power)
    {
        var ground = GroundCatalog.Get("tusker-quarters");
        _state.Self.Spellbook.Learn(WarSpellData.BoltLineIds[ZahirBolt.Element][rank - 1]);
        IReadOnlyList<LearnNeed> Missing() => JobBolt.Missing(_state, ground, LadderLoader.WarMage, [ZahirBolt]);
        Assert.Equal(5, Assert.Single(Missing()).Target);

        _state.Self.Qualities.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, (ushort)power, 1, 2u, 0, 0u, 0, 0);
        Assert.Empty(Missing());
    }

    [Fact]
    public void A_missing_bolt_matters_before_a_kill_task_but_never_to_collect_its_reward()
    {
        var ground = GroundCatalog.Get("tusker-quarters");
        _state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 44;
        var tasks = QuestCatalog.All.Where(q => q.Steps.Any(s => s.Kind == QuestStepKind.Kill)).ToList();
        Assert.Contains(tasks, q => q.Key == ZahirBolt.Quest);
        foreach (var quest in tasks)
        {
            // A built-in ground keeps this check independent of generated routes. She lacks Lightning Bolt V.
            var task = new LadderKillTask(quest with
            {
                Steps = [.. quest.Steps.Select(s => s.Kind == QuestStepKind.Kill ? s with { Ground = "crater-caves", HuntDepth = null } : s)],
            });
            IReadOnlyList<LearnNeed> Missing(QuestReason reason, string? steps) =>
                JobBolt.Missing(_state, ground, LadderLoader.WarMage, AutopilotScenario.ErrandBolts(task.Quest, reason, steps, _ => 0));

            Assert.Equal(Bolt, Assert.Single(Missing(QuestPurpose.KillTask, task.ArmSteps)).Line.Name);
            Assert.Empty(Missing(new QuestReason(QuestPurpose.KillTask, HandIn: true), task.TurnInSteps));
            Assert.Empty(Missing(QuestPurpose.Order, task.TurnInSteps));
            Assert.Empty(Missing(QuestPurpose.Resume, task.TurnInSteps));
            Assert.Single(Missing(QuestPurpose.Resume, null));
        }
    }

    [Fact]
    public void A_hunt_for_items_checks_its_bolt_only_until_the_required_count_is_held()
    {
        var quest = QuestCatalog.Get("atlan-wand");
        var hunt = Assert.Single(quest.Steps, s => s.Kind == QuestStepKind.HuntUntil);
        var count = hunt.Count!.Value;
        IReadOnlyList<JobBoltNeed> Bolts(int have) => AutopilotScenario.ErrandBolts(quest, QuestPurpose.Ladder, null,
            wcid => wcid == hunt.Item!.Wcid ? have : 0);

        Assert.Single(Bolts(count - 1));
        Assert.Empty(Bolts(count));
        Assert.Empty(AutopilotScenario.ErrandBolts(quest, QuestPurpose.Trophy, null, _ => 0));
    }

    [Fact]
    public void Aidene_uses_the_outdoor_creature_list_before_90_and_accepts_a_castable_higher_bolt()
    {
        var quest = QuestCatalog.Get("aidene-iron-spined-chittick-kill-task");
        var options = Options("90-126", quest.Key) with { KillTasks = [new LadderKillTask(quest)] };
        var bolt = Assert.Single(JobBolt.Needs([quest]));
        Assert.Contains(bolt.Element, new[] { "pierce", "acid" });
        Assert.Equal("electric", JobBolt.ElementFor(GroundCatalog.Get("kryst-mosswart-holding"), out _));
        var q = _state.Self.Qualities;
        q.Ints[PlayerQualities.LevelProperty] = 88;
        Assert.Empty(Shopping(options));
        q.Ints[PlayerQualities.LevelProperty] = 89;
        var need = Assert.Single(Shopping(options));
        Assert.Equal(new DailySpell(quest.Key, bolt.Line, 5, 90), need);
        _state.Self.Spellbook.Learn(WarSpellData.BoltLineIds[bolt.Element][6]);
        Assert.Single(Shopping(options));
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 300, 1, 2u, 0, 0u, 0, 0);
        Assert.Empty(Shopping(options));
    }

    [Fact]
    public void A_daily_without_an_early_gate_shops_for_the_hunts_preferred_bolt_on_a_normal_visit()
    {
        var quest = QuestCatalog.Get("zahir-elemental-kill-task");
        // Use a built-in hunt with a known preferred element instead of the generated Tabernacle.
        var task = new LadderKillTask(quest with
        {
            Steps = [.. quest.Steps.Select(s => s.Kind == QuestStepKind.Kill ? s with { Ground = "crater-caves", HuntDepth = null } : s)],
        });
        var options = Options("45-126", quest.Key) with { KillTasks = [task] };
        _state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 43;
        Assert.Empty(Shopping(options));
        _state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 44;
        var shopping = Shopping(options);
        Assert.Equal(new DailySpell(quest.Key, Bolt, 5, 45), Assert.Single(shopping));
        var ground = GroundCatalog.Get("tusker-quarters");
        var rung = ScrivenerLearnPlan.RungOf(LadderLoader.WarMage, ground.Key, _state)!;
        var plan = EverySpellKeep.PlanNeeds(_state, ground, rung, [], shopping);
        var bolt = Assert.Single(plan, n => n.Line.Name == Bolt);
        Assert.Equal((5, LearnNeedKind.OffHome), (bolt.Target, bolt.Kind));
        _timers.Complete(quest, Now, QuestTimers.HowReply);
        Assert.Empty(Shopping(options));
    }

    [Fact]
    public void Another_daily_can_require_its_own_element_and_rank_without_changing_the_planner()
    {
        // Give a second daily a different early requirement in this fixture only.
        var quest = QuestCatalog.Get("zahir-elemental-kill-task");
        var hunt = QuestCatalog.Get(Key).Level!.EarlyHunt! with { BeforeLevel = 55, BoltElement = "fire", SpellLevel = 6 };
        var task = new LadderKillTask(quest with
        {
            Level = quest.Level! with { EarlyHunt = hunt },
            // The test catalog has no generated Tabernacle route. Use a built-in hunting ground.
            Steps = [.. quest.Steps.Select(s => s.Kind == QuestStepKind.Kill ? s with { Ground = "kryst-mosswart-holding", HuntDepth = null } : s)],
        });
        var options = Options("45-126", quest.Key) with { KillTasks = [task] };
        _state.Self.Qualities.Ints[PlayerQualities.LevelProperty] = 44;
        _state.Self.Qualities.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 300, 1, 2u, 0, 0u, 0, 0);
        var shopping = Shopping(options);
        Assert.Contains(shopping, d => d.Line == "Flame Bolt");
        Assert.DoesNotContain(shopping, d => d.Line == Bolt);
        Assert.All(shopping, d => Assert.Equal((quest.Key, 6, 45), (d.Quest, d.Level, d.Opens)));

        var ground = GroundCatalog.Get("tusker-quarters");
        var rung = ScrivenerLearnPlan.RungOf(LadderLoader.WarMage, ground.Key, _state)!;
        var plan = EverySpellKeep.PlanNeeds(_state, ground, rung, [], shopping);
        var bane = Assert.Single(plan, n => n.Line.Name == "Piercing Bane");
        Assert.Equal((6, LearnNeedKind.OffHome), (bane.Target, bane.Kind));
    }

    [Fact]
    public void The_daily_uses_the_catalog_names_of_every_protection_checked_at_home()
    {
        var shopping = Shopping(Options());
        string[] required = [Bolt, "Heal Self", "Armor Self", "Bludgeoning Protection Self", "Impenetrability",
            "Bludgeon Bane", "Piercing Bane", "Blade Bane", "Lightning Bane", "Flame Bane", "Frost Bane", "Acid Bane"];
        Assert.Equal(required, shopping.Select(s => s.Line));
        var plan = Plan(34);
        foreach (var daily in shopping)
        {
            var need = Assert.Single(plan, n => n.Line.Name == daily.Line && n.Target >= daily.Level);
            Assert.Equal(LearnNeedKind.OffHome, need.Kind);
            Assert.Contains(Key, need.Why, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(34)]
    [InlineData(35)]
    public void A_missing_bane_goes_straight_to_the_master_scrivener_even_without_the_local_rank(int level)
    {
        foreach (var line in new[] { "Impenetrability", "Bludgeon Bane", "Frost Bane" })
        {
            _state.Self.Spellbook.Learn(Catalog.LineSpells(line).Single(s => s.Level == 5).SpellId);
        }

        var ordinary = Plan(level, "off");
        var plan = Plan(level);
        foreach (var line in new[] { "Piercing Bane", "Blade Bane", "Lightning Bane", "Flame Bane", "Acid Bane" })
        {
            var home = Assert.Single(ordinary, n => n.Line.Name == line);
            Assert.Equal((4, LearnNeedKind.Due), (home.Target, home.Kind));
            var daily = Assert.Single(plan, n => n.Line.Name == line);
            Assert.Equal((5, LearnNeedKind.OffHome), (daily.Target, daily.Kind));
            var candidates = TownScrollChoice.Candidates(Catalog, daily.Spell!.Sellers.Select(s => s.VendorWcid));
            Assert.Contains(candidates, c => c.Town == "Dryreach" && c.Name == "Master Scrivener of Item Magic");
            Assert.DoesNotContain(candidates, c => c.Town == "Holtburg");
        }
    }

    [Fact]
    public void A_bane_already_planned_off_home_joins_the_daily_before_optional_upgrades()
    {
        _state.Self.Spellbook.Learn(Catalog.LineSpells("Piercing Bane").Single(s => s.Level == 4).SpellId);
        var remote = Plan(35).Where(n => n.Kind == LearnNeedKind.OffHome).ToList();
        var bane = Assert.Single(remote, n => n.Line.Name == "Piercing Bane");
        Assert.Equal(5, bane.Target);
        Assert.All(remote.TakeWhile(n => n != bane), n => Assert.Contains(Key, n.Why, StringComparison.Ordinal));
    }

    [Fact]
    public void An_early_bane_waits_for_a_funded_visit_and_does_not_buy_the_home_substitute()
    {
        var need = Assert.Single(Plan(32), n => n.Line.Name == "Piercing Bane");
        Assert.Equal((5, LearnNeedKind.Later), (need.Target, need.Kind));
        var seller = need.Spell!.Sellers.First().VendorWcid;
        Assert.Equal(need.Spell, Assert.Single(ResupplyRun.VisitUpgrades(Catalog, [need], seller, new HashSet<int> { 5 }, _ => false)));
        Assert.Empty(ResupplyRun.VisitUpgrades(Catalog, [need], seller, new HashSet<int> { 4 }, _ => false));
    }

    [Fact]
    public void Protections_supplied_by_the_buff_bot_do_not_generate_an_extra_purchase()
    {
        BuffBotCover.For(_state).Set(true, "test");
        var plan = Plan(35);
        foreach (var line in new[] { "Armor Self", "Bludgeoning Protection Self" })
        {
            Assert.Equal(LearnNeedKind.BotCovers, Assert.Single(plan, n => n.Line.Name == line).Kind);
        }
    }

    [Fact]
    public void Autopilot_adds_the_daily_to_the_trip_only_and_rechecks_its_timer()
    {
        var world = new AutopilotRig.ApWorld("tusker-quarters", _output) { Spells = _spells };
        var state = world.Trip.Vendor.State;
        PrepareMage(state);
        var context = world.Context();
        var scenario = new AutopilotScenario(Options(), world.Factory, context);
        scenario.Step(world.Trip.View, world.Now);

        var ground = world.Trip.Ground;
        Assert.True(state.Policy.WarLadder);
        var rung = ScrivenerLearnPlan.RungOf(LadderLoader.WarMage, ground.Key, state);
        Assert.NotNull(rung);
        Assert.False(context.Facts.EverySpell);
        Assert.DoesNotContain(EverySpellKeep.PlanNeeds(state, ground, rung, scenario.Counters.OrderLines), n => n.Line.Name == Bolt);
        Assert.Contains(EverySpellKeep.TripNeeds(state, ground, rung, context.Facts), n => n.Line.Name == Bolt && n.Target == 5);
        context.QuestTimersInUse.Complete(QuestCatalog.Get(Key), world.Trip.View.Clock.Time.GetUtcNow(), QuestTimers.HowReply);
        Assert.DoesNotContain(EverySpellKeep.TripNeeds(state, ground, rung, context.Facts), n => n.Line.Name == Bolt);
    }

    [Fact]
    public void Earlier_visits_can_pair_the_scroll_with_an_existing_purchase_at_its_own_counter()
    {
        var need = Assert.Single(Plan(32), n => n.Line.Name == Bolt);
        Assert.Equal(LearnNeedKind.Later, need.Kind);
        var seller = need.Spell!.Sellers.First().VendorWcid;
        Assert.Equal(need.Spell, Assert.Single(ResupplyRun.VisitUpgrades(Catalog, [need], seller, new HashSet<int> { 5 }, _ => false)));
        Assert.Empty(ResupplyRun.VisitUpgrades(Catalog, [need], seller, new HashSet<int> { 4 }, _ => false));
        Assert.Empty(ResupplyRun.VisitUpgrades(Catalog, [need], 0, new HashSet<int> { 5 }, _ => false));
        Assert.Equal(LearnNeedKind.Later, Assert.Single(Plan(35, "40-126"), n => n.Line.Name == Bolt).Kind);
        Assert.Equal(LearnNeedKind.OffHome, Assert.Single(Plan(39, "40-126"), n => n.Line.Name == Bolt).Kind);
    }

    [Fact]
    public void An_unavailable_daily_does_not_add_a_spell()
    {
        var options = Options();
        Assert.NotEmpty(Shopping(options));
        Assert.Empty(Shopping(options with { DailyQuests = DailyQuestMode.Report }));
        Assert.Empty(Shopping(options with { DailyQuests = DailyQuestMode.Off }));
        Assert.Empty(Shopping(Options("off")));
        Assert.Empty(Shopping(Options("command")));
        Assert.Empty(Shopping(Options("45-126")));
        Assert.DoesNotContain(Plan(45), n => n.Line.Name == "Piercing Bane" && n.Why.Contains(Key, StringComparison.Ordinal));
        _timers.Complete(QuestCatalog.Get(Key), Now, QuestTimers.HowReply);
        Assert.Empty(Shopping(options));
    }

    [Fact]
    public void Learning_the_required_rank_removes_it_from_future_shopping_lists()
    {
        foreach (var daily in Shopping(Options()))
        {
            _state.Self.Spellbook.Learn(Catalog.LineSpells(daily.Line).Single(s => s.Level == daily.Level).SpellId);
        }

        Assert.Empty(Shopping(Options()));
        Assert.DoesNotContain(Plan(35), n => n.Line.Name == Bolt);
    }

    /// <summary>The rating judges one who swings by what his own pass and the buff bot put on him: no scroll makes the hunt his.</summary>
    [Fact]
    public void An_early_daily_sends_one_who_swings_to_no_shop()
    {
        Assert.NotEmpty(Shopping(Options()));
        _state.Policy = Policies.Swordsman();
        Assert.Empty(Shopping(Options()));
    }

    [Fact]
    public void A_known_reliable_upgrade_covers_the_daily_but_an_unusable_one_does_not()
    {
        var higher = Catalog.LineSpells(Bolt).Single(s => s.Level == 6);
        _state.Self.Spellbook.Learn(higher.SpellId);
        var early = Assert.Single(Plan(32), n => n.Line.Name == Bolt);
        var seller = early.Spell!.Sellers.First().VendorWcid;
        Assert.Equal(early.Spell, Assert.Single(ResupplyRun.VisitUpgrades(Catalog, [early], seller, new HashSet<int> { 5 }, id => _state.Self.Spellbook.Knows(id))));
        Assert.Equal(5, Assert.Single(Plan(35), n => n.Line.Name == Bolt).Target);
        _state.Self.Qualities.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 300, 1, 2u, 0, 0u, 0, 0);
        Assert.DoesNotContain(Plan(35), n => n.Line.Name == Bolt);
    }

    [Fact]
    public void The_daily_does_not_buy_a_lower_rank_or_a_spell_she_cannot_cast()
    {
        _state.Self.Qualities.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 100, 1, 2u, 0, 0u, 0, 0);
        Assert.DoesNotContain(Plan(35), n => n.Line.Name == Bolt);
        _state.Self.Qualities.Skills.Remove(MageTemplate.WarMagic);
        Assert.DoesNotContain(Plan(35), n => n.Line.Name == Bolt);
    }
}
