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
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    private static readonly ScrivenerCatalog Catalog = ScrivenerCatalog.Default;
    private readonly QuestTimers _timers = new("Test");
    private readonly GameState _state = new();
    private readonly Dictionary<uint, SpellInfo> _spells = [];
    private readonly ITestOutputHelper _output;

    private static AutopilotOptions Options(string selection = "35-126") =>
        AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(["--daily-quests=on", "--autopilot-job=level-up"])) with
        {
            EverySpell = false,
            GroundRules = AutopilotGroundRules.Of("Autopilot-Test.ini",
                AutopilotSettingsFile.Parse($"[Settings]\nplays_as = climber\n[Quests]\n{Key} = {selection}\n").Settings),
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
        foreach (var school in new[] { MageTemplate.WarMagic, MageTemplate.LifeMagic })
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
        DailyHuntReadiness.Shopping(options, _timers, Now, _state, _spells, LadderLoader.WarMage.PlanCastChance);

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
        Assert.DoesNotContain(Plan(45), n => n.Line.Name == Bolt);
        _timers.Complete(QuestCatalog.Get(Key), Now, QuestTimers.HowReply);
        Assert.Empty(Shopping(options));
    }

    [Fact]
    public void Learning_the_required_rank_removes_it_from_future_shopping_lists()
    {
        foreach (var need in Plan(34).Where(n => n.Line.Name is Bolt or "Heal Self" && n.Target == 5))
        {
            _state.Self.Spellbook.Learn(need.Spell!.SpellId);
        }

        Assert.Empty(Shopping(Options()));
        Assert.DoesNotContain(Plan(35), n => n.Line.Name == Bolt);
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
