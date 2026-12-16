using DatReaderWriter.Enums;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Data.Magic;
using Xunit;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>The kit builder of a generated ground (<see cref="AutoKit"/>, docs/session.md section 217.1) on made-up spells and kinds: no dats, no run.</summary>
public sealed class AutoKitTests
{
    private const uint FlameVii = 2128, FrostVii = 2136, PlatinumScarab = 112, PrismaticTaper = 20631, PlatinumScarabWcid = 8897; // the bolt lines' ids are WarSpellData.BoltLineIds'
    private const uint MissileOfLightning = 120; // ACE's SpellCategory ElectricMissile

    /// <summary>A made-up war spell: one scarab, so its foci formula is that scarab and four Prismatic Tapers.</summary>
    private static SpellInfo Spell(uint id, string name, uint category = 0) => new()
    {
        Id = id, Name = name, Description = string.Empty, School = MagicSchool.WarMagic, IconId = 0, Category = category, Flags = 0, BaseMana = 0, BaseRangeConstant = 0, BaseRangeMod = 0, Power = 300, SpellEconomyMod = 0,
        FormulaVersion = 0, ComponentLoss = 0.4f, MetaSpellType = default, MetaSpellId = 0, EncryptedFormula = [], Formula = [PlatinumScarab, 0, 0, 0, 0, 0, 0, 0], CasterEffect = default, TargetEffect = default,
        FizzleEffect = default, RecoveryInterval = 0, RecoveryAmount = 0, DisplayOrder = 0, NonComponentTargetType = 0, ManaMod = 0,
    };

    private static AutoKitHer Her(params uint[] book)
    {
        var spells = new[] { Spell(FlameVii, "Made Flame"), Spell(FrostVii, "Made Frost"), Spell(9001, "Made Arc", MissileOfLightning) }.ToDictionary(s => s.Id);
        return new AutoKitHer(400, book.ToHashSet(), spells, s => s.Id == 9001 ? null : 3.0, "a made-up sheet");
    }

    [Theory]
    [InlineData(6, 5.0, 2, 9.0, "Flame Bolt", "fire")] // 30 s of fire against 18 s of frost
    [InlineData(6, 5.0, 4, 9.0, "Flame Bolt", "cold")] // 30 against 36
    [InlineData(2, 9.0, 2, 9.0, "Frost Bolt", "cold")] // a tie goes to the copied plan's element
    [InlineData(2, 9.0, 2, 9.0, "Flame Bolt", "fire")]
    public void The_element_is_the_one_her_fastest_kills_cast_for_most_of_her_casting_time(int fireSlots, double fireSeconds, int frostSlots, double frostSeconds, string copied, string element)
    {
        var kinds = new[] { new AutoKitKind(1, "Burner", fireSlots, "Made Flame", fireSeconds), new AutoKitKind(2, "Freezer", frostSlots, "Made Frost", frostSeconds) };
        var choice = AutoKit.Element(kinds, Her(FlameVii, FrostVii), copied, 7);
        Assert.Equal(element, choice.Element);
        Assert.Contains("Burner", choice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_element_whose_bolt_line_her_book_lacks_is_passed_over_and_a_kind_with_no_numbers_is_left_out_by_name()
    {
        var kinds = new[]
        {
            new AutoKitKind(1, "Burner", 1, "Made Flame", 5), new AutoKitKind(2, "Freezer", 9, "Made Frost", 9), new AutoKitKind(3, "Spark", 1, "Made Arc", 4), new AutoKitKind(4, "Ghost", 5, null, null),
        };
        var choice = AutoKit.Element(kinds, Her(FlameVii), "Flame Bolt", 7); // her book holds no frost and no lightning bolt
        Assert.Equal("fire", choice.Element);
        Assert.Contains("cold passed over", choice.Text, StringComparison.Ordinal);
        Assert.Contains("electric", choice.Text, StringComparison.Ordinal); // an arc's element is its category's
        Assert.Contains("left out, no element or no seconds a kill: Ghost", choice.Text, StringComparison.Ordinal);

        Assert.Null(AutoKit.Element(kinds, Her(), "Flame Bolt", 7).Element); // no line at all: the copied family stays
        Assert.Null(AutoKit.Element([kinds[3]], Her(FlameVii), "Flame Bolt", 7).Element);
        Assert.False(AutoKit.Castable("fire", Her(FlameVii), 6)); // the book's level VII is over a cap of VI
    }

    /// <summary>
    /// <see cref="AutoKit.Castable"/> and the generator's raised top test the line at one chance, <see cref="AutoKitHer.CastChance"/>: her settings file's <c>plan_cast_chance</c>, 0.95 by default. A level that casts at 0.9
    /// and not 0.95 is not castable at the default and is at 0.9. Chances are <c>GearCasts.Chance</c> (skill 400).
    /// </summary>
    [Theory]
    [InlineData(365u, 0.95, false, 0)] // chance 0.92: under the default bar
    [InlineData(365u, 0.90, true, 7)] // and over a bar of 0.9 the file may name
    [InlineData(300u, 0.95, true, 7)] // chance 0.999: both
    [InlineData(480u, 0.95, false, 0)] // chance 0.0: neither
    public void Castable_and_the_raised_top_take_her_one_cast_chance(uint power, double chance, bool castable, int top)
    {
        var spells = new[] { Spell(FlameVii, "Made Flame") with { Power = power } }.ToDictionary(s => s.Id);
        var her = new AutoKitHer(400, new HashSet<uint> { FlameVii }, spells, _ => 3.0, "a made-up sheet");
        Assert.Equal(Lifestone.Client.Session.Autopilot.AutopilotSettings.DefaultPlanCastChance, her.CastChance);
        her = her with { CastChance = chance };
        Assert.Equal(castable, AutoKit.Castable("fire", her, 7));

        var ids = Lifestone.Client.Session.Mage.WarSpellData.BoltLineIds["fire"];
        var raised = Lifestone.Client.Session.Scenarios.Journey.WarBoltPick.TopLevel(ids, Lifestone.Client.Session.Scenarios.FightScenario.Levels, id => her.Book.Contains(id) ? her.Spells.GetValueOrDefault(id) : null, her.WarMagic, her.CastChance) + 1;
        Assert.Equal(top, raised);
    }

    [Fact]
    public void The_burn_is_the_kills_an_hour_by_slots_times_the_casts_a_kill_times_the_foci_formula()
    {
        var kinds = new[] { new AutoKitKind(1, "Burner", 3, "Made Flame", 6), new AutoKitKind(2, "Freezer", 1, "Made Frost", 9) };
        var burn = AutoKit.Burn(kinds, Her(FlameVii, FrostVii), new AutoKitRate(120, new Dictionary<uint, int> { [1] = 3, [2] = 1 }, "made up"), out var why);

        // 90 kills of 2 casts and 30 kills of 3 casts; a cast holds 4 tapers and 1 scarab; ACE's mean a slot is ComponentLoss 0.4 x CDM (1 and 0.03) x power 300 over skill 400.
        Assert.NotNull(burn);
        Assert.Equal(string.Empty, why);
        Assert.Equal(270, burn.CastsPerHour, 6);
        var taper = burn.Uses[PrismaticTaper];
        Assert.Equal((4, 1000), (taper.SlotsACast, taper.MaxStack));
        Assert.Equal(1080, taper.SlotsPerHour, 6);
        Assert.Equal(270 * 4 * 0.4 * 0.75, taper.MeanPerHour, 3);
        Assert.Equal(270 * 0.4 * 0.03 * 0.75, burn.Uses[PlatinumScarabWcid].MeanPerHour, 3);

        // With one other cast a kill, each kill has one cast more of its bolt's formula: 120 casts more an hour.
        var withOthers = AutoKit.Burn(kinds, Her(FlameVii, FrostVii), new AutoKitRate(120, new Dictionary<uint, int> { [1] = 3, [2] = 1 }, "made up"), out _, otherCastsPerKill: 1);
        Assert.Equal(390, withOthers!.CastsPerHour, 6);
        Assert.Equal(390 * 4, withOthers.Uses[PrismaticTaper].SlotsPerHour, 6);

        Assert.Null(AutoKit.Burn([new AutoKitKind(3, "Spark", 1, "Made Arc", 4)], Her(), new AutoKitRate(10, new Dictionary<uint, int> { [3] = 1 }, "made up"), out why)); // no cast time: no burn, never a smaller one
        Assert.Contains("Spark", why, StringComparison.Ordinal);
    }

    [Fact]
    public void The_taper_line_is_the_owner_s_with_the_bot_and_after_the_cut_over()
    {
        Assert.Equal((750, 25, 5), AutoKit.TaperLine(4, TaperFigures.Defaults));
        Assert.Equal((1500, 25, 5), AutoKit.TaperLine(4, TaperFigures.Defaults, selfBuffed: true));
        Assert.Equal((750, 25, 2), AutoKit.TaperLine(1, TaperFigures.Defaults)); // the stop line is one over a cast's slots
        Assert.Equal((750, 25, 25), AutoKit.TaperLine(40, TaperFigures.Defaults)); // keep >= trip_under >= stop_under, the loader's rule
    }

    [Fact]
    public void The_bot_s_lines_are_hers_when_her_book_and_her_skill_cast_their_level_VII_and_three_of_four_is_the_cut_over()
    {
        SpellInfo Buff(uint id, double seconds) => Spell(id, "Made " + id) with { Duration = seconds };
        var spells = new[] { Buff(100, 3600), Buff(101, 3600), Buff(200, 1800), Buff(201, 1800), Buff(300, 3600), Buff(301, 3600), Buff(400, 3600), Buff(401, 3600) }.ToDictionary(x => x.Id);
        var lines = new[] { new Lifestone.ServerTools.BuffBotLine(100, "A", "A Self"), new(200, "B", "B Self"), new(300, "C", "C Self"), new(400, "D", "D Self") };
        AutoKitHer Sheet(uint skill, params uint[] book) => new(400, book.ToHashSet(), spells, _ => 3.0, "made up") { Skills = new Dictionary<MagicSchool, uint> { [MagicSchool.WarMagic] = skill } };

        var three = AutoKit.Bot(Sheet(400, 101, 201, 301), lines, 0.75)!;
        Assert.Equal((4, 3, 1800.0), (three.Lines, three.Hers, three.Seconds)); // the bot's buffs last as long as its shortest
        Assert.Equal(["D Self"], three.Missing);
        Assert.True(three.CutOver);

        Assert.False(AutoKit.Bot(Sheet(400, 101, 201), lines, 0.75)!.CutOver);
        Assert.Equal(0, AutoKit.Bot(Sheet(300, 101, 201, 301, 401), lines, 0.75)!.Hers); // a skill at the spell's power casts it half the time
        Assert.Null(AutoKit.Bot(Sheet(400), [new Lifestone.ServerTools.BuffBotLine(999, "E", "E Self")], 0.75)); // a spell the table does not hold: not read
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(false, 5)]
    [InlineData(false, 24)]
    [InlineData(false, 25)]
    [InlineData(false, 30)]
    [InlineData(true, 1)]
    [InlineData(true, 25)]
    [InlineData(true, 30)]
    public void Taper_figures_are_the_rulings(bool selfBuffed, int slots)
    {
        var (keep, trip, stop) = AutoKit.TaperLine(slots, TaperFigures.Defaults, selfBuffed);
        var rule = selfBuffed ? Lifestone.Client.Session.Mage.TaperRule.SelfBuffs : Lifestone.Client.Session.Mage.TaperRule.WithBot;
        var ruled = Lifestone.Client.Session.Mage.TaperRuling.Line(new StockLine(PrismaticTaper, "Prismatic Taper", 100, 100, slots + 1), rule, TaperFigures.Defaults);
        Assert.Equal(Lifestone.Client.Session.Mage.TaperRuling.KeepOf(rule, TaperFigures.Defaults), keep);
        Assert.Equal(TaperFigures.Defaults.TripUnder, trip);
        Assert.Equal(Math.Min(TaperFigures.Defaults.TripUnder, slots + 1), stop);
        Assert.Equal((ruled.Keep, ruled.TripUnder, ruled.StopUnder), (keep, trip, stop)); // equal while the stop is under the trip line and no plan raises the keep (the two differ beyond: the owner's rows)
    }
}
