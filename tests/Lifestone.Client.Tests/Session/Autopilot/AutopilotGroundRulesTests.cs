using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Xunit;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The settings file decides where she hunts (<see cref="AutopilotGroundRules"/>, docs/session.md section 220): each ground's word or level range against the rung owner, an order and the rating's own pick; the bands the
/// ranges make over the committed ladder's rungs, with each rung's gate its own ground's; and the first file and Qwinnie's, which give exactly the committed ladder's choices.
/// </summary>
public sealed class AutopilotGroundRulesTests
{
    private const string File = "Autopilot-Test.ini";
    private const string Armory = "tusker-armory";
    private const string Holding = "tusker-holding";
    private const string Barracks = "tusker-barracks";
    private const string Quarters = "tusker-quarters";
    private const string Temple = "tusker-temple-fort-tethana";
    private const string Den = "black-spawn-den-aluvian";
    private const uint HomeCell = 0xA9B40022;

    private static Ladder L => LadderLoader.WarMage;

    private static readonly RungBuffRead AllUp = new(static _ => 8, static _ => 4);

    /// <summary>Her qualities: Item Enchantment trained, War Magic specialised high (as <c>LaunchHoldReportTests</c>).</summary>
    private static PlayerQualities Her()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 340, 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    private static AutopilotSettings FirstWith(string ground, AutopilotGroundUse use)
    {
        var settings = AutopilotSettingsFile.First();
        settings.SetWord(ground, use);
        return settings;
    }

    /// <summary>The rules of <paramref name="settings"/>, their ladder holds noted in a new set of the process's holds, as the play host does at the autopilot's start.</summary>
    private static (AutopilotGroundRules Rules, ApproachHolds Holds) Started(AutopilotSettings settings)
    {
        var rules = AutopilotGroundRules.Of(File, settings);
        var holds = new ApproachHolds();
        rules.NoteHolds(holds);
        return (rules, holds);
    }

    /// <summary>The dial's read as <c>AutopilotHostLogic.Asked</c> makes it, under report-only holds as Dora's runs are: no approach, the process's holds.</summary>
    private static RungChoice Dial(int level, AutopilotGroundRules? rules, ApproachHolds holds, OrderedHunt? ordered = null) =>
        RungOwner.Decide(L, new RungAsk(level, HomeCell, Her(), static (_, _) => true, null) { AheadHeld = holds.IsHeld, HoldsReportOnly = true, Grounds = rules, Ordered = ordered });

    /// <summary>The way out's read with every line up and each ground's approach survivable (but <paramref name="deadly"/>'s), a launch hold carried as the run's own read carries it.</summary>
    private static RungChoice WayOut(int level, string runGround, AutopilotGroundRules? rules, ApproachHolds holds, string? deadly = null) =>
        RungOwner.Decide(L, new RungAsk(level, HomeCell, Her(), static (_, _) => true, AllUp)
        {
            RunGround = runGround,
            Leaving = true,
            AheadHeld = holds.IsHeld,
            Grounds = rules,
            Approach = ground => GroundCatalog.TryGet(ground) is { Approach: not null } ? new ApproachVerdict(ground != deadly, ground, ground + "'s approach, scripted", null, []) { Abandoned = holds.AbandonedOf(ground) } : null,
        });

    /// <summary>The grounds the ladder may take at <paramref name="level"/>, in order: the rung's own and its live alternates, less those its rules refuse or the process holds.</summary>
    private static string Takable(AutopilotGroundRules rules, ApproachHolds holds, int level)
    {
        var rung = rules.Ladder.RungFor(level);
        var grounds = rung.Alternates.Where(a => !a.Pending).Select(a => a.GroundKey).Prepend(rung.GroundKey!);
        return rung.Key + ": " + string.Join(", ", grounds.Where(g => rules.Refusal(g, GroundTaker.Ladder) is null && holds.LaunchHeldOf(g) is null));
    }

    /// <summary>
    /// The sprint file holds the Holding by its command word. At every level 40 to 126 that gives what the Holding ranged and held by <c>--autopilot-hold-grounds</c> gives: the same launch hold, the same grounds in the same
    /// order, the same choice at the start and at the way out, with the rung's own approach survivable or not, and an ordered hunt of the Holding steered by the same gate.
    /// </summary>
    [Fact]
    public void The_sprint_files_command_word_holds_the_Holding_as_the_hold_option_does()
    {
        var options = AutopilotOptions.FromArguments(CommandLineArgument.ParseAll([$"{AutopilotOptions.HoldGroundsOption}={Holding}"]));
        var ranged = AutopilotSettingsFile.Sprint();
        ranged.SetRange(Holding, 50, AutopilotSettingsFile.SprintTopLevel);
        var optionRules = AutopilotGroundRules.Of(File, ranged, holdOverride: options.HoldGrounds);
        var optionHolds = options.ApproachHolds;
        var (wordRules, wordHolds) = Started(AutopilotSettingsFile.Sprint());
        Assert.Equal([Holding], wordRules.LadderHeld);
        Assert.Equal([Holding], L.Rungs.SelectMany(r => r.Alternates.Select(a => a.GroundKey).Prepend(r.GroundKey)).OfType<string>().Distinct().Where(g => wordHolds.LaunchHeldOf(g) is not null));
        Assert.Equal([Holding], L.Rungs.SelectMany(r => r.Alternates.Select(a => a.GroundKey).Prepend(r.GroundKey)).OfType<string>().Distinct().Where(g => optionHolds.LaunchHeldOf(g) is not null));
        Assert.Equal($"armory: {Armory}, {Quarters}, {Temple}, {Den}", Takable(wordRules, wordHolds, 89));

        static (int, string?, string?, string?, string?) Choice(int level, RungChoice c) => (level, c.Decision.Rung?.Key, c.Decision.Rung?.GroundKey, c.Ground?.Key, c.Alternate);
        for (var level = 40; level <= AutopilotSettingsFile.SprintTopLevel; level++)
        {
            Assert.Equal((level, Takable(optionRules, optionHolds, level)), (level, Takable(wordRules, wordHolds, level)));
            Assert.Equal(Choice(level, Dial(level, optionRules, optionHolds)), Choice(level, Dial(level, wordRules, wordHolds)));
            var own = L.RungFor(level).GroundKey!;
            Assert.Equal(Choice(level, WayOut(level, own, optionRules, optionHolds)), Choice(level, WayOut(level, own, wordRules, wordHolds)));
            Assert.Equal(Choice(level, WayOut(level, own, optionRules, optionHolds, own)), Choice(level, WayOut(level, own, wordRules, wordHolds, own)));

            var ordered = new OrderedHunt("o1", Holding, false);
            var (byOption, byWord) = (Dial(level, optionRules, optionHolds, ordered), Dial(level, wordRules, wordHolds, ordered));
            Assert.Equal((level, byOption.Ordered!.Steers, byOption.Ordered.Refused, byOption.Ground?.Key), (level, byWord.Ordered!.Steers, byWord.Ordered.Refused, byWord.Ground?.Key));
        }

        Assert.Equal(OrderGate.Of(optionRules.Ladder, Holding, out _)!.Rung, OrderGate.Of(wordRules.Ladder, Holding, out _)!.Rung);
    }

    [Theory]
    [InlineData(AutopilotGroundUse.Never, GroundTaker.Ladder, "settings:never:")]
    [InlineData(AutopilotGroundUse.Never, GroundTaker.Rating, "settings:never:")]
    [InlineData(AutopilotGroundUse.Never, GroundTaker.Order, "settings:never:")]
    [InlineData(AutopilotGroundUse.Command, GroundTaker.Ladder, "settings:command:")]
    [InlineData(AutopilotGroundUse.Command, GroundTaker.Rating, "settings:command:")]
    [InlineData(AutopilotGroundUse.Command, GroundTaker.Order, null)]
    [InlineData(AutopilotGroundUse.Auto, GroundTaker.Ladder, null)]
    [InlineData(AutopilotGroundUse.Auto, GroundTaker.Rating, null)]
    [InlineData(AutopilotGroundUse.Auto, GroundTaker.Order, null)]
    public void Each_word_refuses_by_name_whom_it_names_and_no_one_else(AutopilotGroundUse use, GroundTaker taker, string? refused)
    {
        var rules = AutopilotGroundRules.Of(File, FirstWith(Armory, use));

        var why = rules.Refusal(Armory, taker);

        if (refused is null)
        {
            Assert.Null(why);
        }
        else
        {
            Assert.StartsWith(refused, why, StringComparison.Ordinal);
            Assert.Contains(File, why, StringComparison.Ordinal);
        }

        Assert.Null(rules.Refusal("no-such-ground", taker)); // a key with no profile is refused by its own rules, not the file's
    }

    /// <summary>A range is auto between its levels and command outside them for the rating's own switch; the ladder places it by the range, and an order is never refused by it.</summary>
    [Theory]
    [InlineData(GroundTaker.Rating, 50, null)]
    [InlineData(GroundTaker.Rating, 80, null)]
    [InlineData(GroundTaker.Rating, 49, "settings:command:")]
    [InlineData(GroundTaker.Rating, 81, "settings:command:")]
    [InlineData(GroundTaker.Ladder, 81, null)]
    [InlineData(GroundTaker.Order, 81, null)]
    public void A_range_is_auto_between_its_levels_and_command_outside_them_for_the_rating(GroundTaker taker, int level, string? refused)
    {
        var rules = AutopilotGroundRules.Of(File, AutopilotSettingsFile.FirstTo(80));

        var why = rules.Refusal(Armory, taker, level);

        if (refused is null)
        {
            Assert.Null(why);
        }
        else
        {
            Assert.StartsWith(refused, why, StringComparison.Ordinal);
            Assert.Contains($"{Armory} is 50-80 in {File}, so at level {level} it is command", why, StringComparison.Ordinal);
        }

        Assert.Null(rules.Refusal(Armory, GroundTaker.Rating)); // with no level a range is auto
    }

    /// <summary>
    /// At level 89 with no range past 49 (the Armory's rung, 50-126, is the committed one): auto, it hunts the Armory; command or never, the ladder holds it by name and she hunts its alternate the Holding, at the start and at
    /// the way out.
    /// </summary>
    [Theory]
    [InlineData(AutopilotGroundUse.Auto, Armory)]
    [InlineData(AutopilotGroundUse.Command, Holding)]
    [InlineData(AutopilotGroundUse.Never, Holding)]
    public void At_a_level_no_range_holds_the_committed_rungs_ground_is_taken_only_when_it_is_auto(AutopilotGroundUse use, string hunted)
    {
        var settings = AutopilotSettingsFile.FirstTo(49);
        settings.SetWord(Armory, use);
        var (rules, holds) = Started(settings);
        Assert.Equal(use == AutopilotGroundUse.Auto ? [] : [Armory], rules.LadderHeld);

        var start = Dial(89, rules, holds);
        Assert.Equal(("armory", hunted), (start.Decision.Rung?.Key, start.Ground?.Key));

        var wayOut = WayOut(89, Holding, rules, holds);
        Assert.Equal(hunted, wayOut.Decision.Rung?.GroundKey);
        if (use != AutopilotGroundUse.Auto)
        {
            Assert.StartsWith("approach-abandoned:armory", wayOut.Reason, StringComparison.Ordinal);
            Assert.Contains($"settings:{AutopilotSettingsFile.Word(use)}: {Armory} is {AutopilotSettingsFile.Word(use)} in {File}", wayOut.Why, StringComparison.Ordinal);
        }
    }

    /// <summary>An order: never refuses it by name, at its taking and at every ask; command and auto let it steer. Her own switch (the rating's) is refused on command and never.</summary>
    [Theory]
    [InlineData(AutopilotGroundUse.Never, false, "settings:never:")]
    [InlineData(AutopilotGroundUse.Command, false, null)]
    [InlineData(AutopilotGroundUse.Auto, false, null)]
    [InlineData(AutopilotGroundUse.Never, true, "settings:never:")]
    [InlineData(AutopilotGroundUse.Command, true, "settings:command:")]
    [InlineData(AutopilotGroundUse.Auto, true, null)]
    public void An_order_is_refused_only_by_never_and_her_own_switch_only_takes_auto(AutopilotGroundUse use, bool self, string? refused)
    {
        var (rules, holds) = Started(FirstWith(Barracks, use));
        var choice = Dial(89, rules, holds, new OrderedHunt("o1", Barracks, self));

        Assert.NotNull(choice.Ordered);
        if (refused is null)
        {
            Assert.True(choice.Ordered.Steers);
            Assert.Equal(Barracks, choice.Ground?.Key);
        }
        else
        {
            Assert.False(choice.Ordered.Steers);
            Assert.StartsWith(refused, choice.Ordered.Refused, StringComparison.Ordinal);
        }

        if (!self)
        {
            var taken = RungOwner.OrderedHuntRefusal(L, Barracks, 89, new List<string>(), out _, null, rules); // where an order is taken (AutopilotScenario.Lease)
            Assert.Equal(refused is null, taken is null);
        }
    }

    /// <summary>The rating's own pick passes over a ground that is not auto, by the file's name.</summary>
    [Fact]
    public void The_ratings_pick_passes_over_command_and_never_grounds()
    {
        var settings = AutopilotSettingsFile.First();
        settings.Grounds[Barracks] = AutopilotGroundUse.Command;
        settings.Grounds[Holding] = AutopilotGroundUse.Never;
        var rules = AutopilotGroundRules.Of(File, settings);
        RatedGround[] rated = [new(Holding, Holding, 3e7, 0, true, false, "a test's"), new(Barracks, Barracks, 2e7, 0, true, false, "a test's"), new(Armory, Armory, 1.5e7, 0, true, false, "a test's")];

        var pick = GroundPickRule.Decide(RatingPlayMode.On, "black-spawn-den-aluvian", rated, settingOff: true, toldToSwitch: false, held: key => rules.Refusal(key, GroundTaker.Rating));
        Assert.Equal(Armory, pick.Best?.Key);
        Assert.Equal(2, pick.PassedOver.Count);
        Assert.StartsWith($"{Holding}: held: settings:never:", pick.PassedOver[0], StringComparison.Ordinal);
        Assert.StartsWith($"{Barracks}: held: settings:command:", pick.PassedOver[1], StringComparison.Ordinal);

        var atForty = GroundPickRule.Decide(RatingPlayMode.On, "black-spawn-den-aluvian", rated, settingOff: true, toldToSwitch: false, held: key => rules.Refusal(key, GroundTaker.Rating, 40));
        Assert.Null(atForty.Best); // the Armory's range starts at 50: at 40 it is command
        Assert.Contains(atForty.PassedOver, p => p.StartsWith($"{Armory}: held: settings:command: {Armory} is 50-126", StringComparison.Ordinal));
    }

    /// <summary><c>--autopilot-hold-grounds</c> given: it overrides the file's words for the ladder this run, and the file notes no hold of its own.</summary>
    [Fact]
    public void The_hold_option_overrides_the_files_words_for_the_ladder()
    {
        var settings = FirstWith(Armory, AutopilotGroundUse.Command);
        var rules = AutopilotGroundRules.Of(File, settings, holdOverride: [Holding]);

        Assert.Contains(rules.Notes, n => n.StartsWith(AutopilotOptions.HoldGroundsOption + "=" + Holding + " overrides the settings file", StringComparison.Ordinal));
        Assert.Null(rules.Refusal(Armory, GroundTaker.Ladder));
        Assert.Contains("overrides the settings file", rules.Refusal(Holding, GroundTaker.Ladder), StringComparison.Ordinal);
        Assert.Empty(rules.NoteHolds(new ApproachHolds())); // the option's own grounds were noted by AutopilotOptions.FromArguments
        Assert.StartsWith("settings:command:", rules.Refusal(Armory, GroundTaker.Rating), StringComparison.Ordinal); // the rating and an order still read the file
    }

    /// <summary>
    /// The Barracks given 40 to 126 ahead of the Armory in the file: at 50 to 126 the ranges of the Barracks, the Armory, the Holding, the Quarters, the Temple and the Den hold, so the Armory's rung hunts the Barracks with the
    /// rest as its alternates in file order; its key, band, move-on and bolt plan stay, and its gate is the Barracks' own. Under <c>gates = ignore</c> the gate is read and holds nothing.
    /// </summary>
    [Fact]
    public void Ranges_make_a_rungs_ground_and_alternates_in_file_order_and_the_rung_takes_its_grounds_gate()
    {
        var settings = AutopilotSettingsFile.First();
        settings.SetRange(Barracks, 40, 126);
        var (rules, holds) = Started(settings);

        Assert.Empty(rules.Notes);
        var committed = L.Rungs.Single(r => r.Key == "armory");
        var ranged = rules.Ladder.Rungs.Single(r => r.Key == "armory");
        Assert.Equal(Barracks, ranged.GroundKey);
        Assert.Equal([Armory, Holding, Quarters, Temple, Den], ranged.Alternates.Select(a => a.GroundKey));
        Assert.Equal((committed.Band, committed.MoveOn, committed.SpellLevel, committed.TargetMargin), (ranged.Band, ranged.MoveOn, ranged.SpellLevel, ranged.TargetMargin));
        Assert.Equal(L.GateOfGround(Barracks)!.Lines, rules.Ladder.GateOf("armory")!.Lines);
        Assert.NotEqual(L.GateOf("armory")!.Lines, rules.Ladder.GateOf("armory")!.Lines);
        Assert.Same(L.Rungs.Single(r => r.Key == "barracks"), rules.Ladder.Rungs.Single(r => r.Key == "barracks")); // 40-49 is the Barracks' rung as committed
        Assert.Same(rules.Ladder, rules.Over(L));
        Assert.Empty(rules.LadderHeld);

        var start = Dial(89, rules, holds);
        Assert.Equal(("armory", Barracks), (start.Decision.Rung?.Key, start.Ground?.Key));
        Assert.Equal(Barracks, WayOut(89, Barracks, rules, holds).Decision.Rung?.GroundKey);

        var none = new PlayerQualities { IsKnown = true }; // nothing trained: every gate reads shut
        none.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 340, 1, 3u, 0, 10u, 0, 0);
        foreach (var gates in new[] { AutopilotGates.Check, AutopilotGates.Ignore })
        {
            settings.Gates = gates;
            var choice = RungOwner.Decide(L, new RungAsk(89, null, none, static (_, _) => false, null) { Grounds = AutopilotGroundRules.Of(File, settings) });
            Assert.Contains(choice.Gates, g => g.Gate.Rung == "armory" && g.Gate.Lines.SequenceEqual(L.GateOfGround(Barracks)!.Lines) && !g.Open);
            Assert.Equal(gates == AutopilotGates.Check, choice.HeldLevel < 89);
        }
    }

    /// <summary>A ground whose word is not auto has no range: at the levels of the ranges it drops out, and she hunts the next ground listed there.</summary>
    [Fact]
    public void A_ground_that_is_not_auto_drops_out_of_the_ranges()
    {
        var (rules, holds) = Started(FirstWith(Armory, AutopilotGroundUse.Command));

        var ranged = rules.Ladder.Rungs.Single(r => r.Key == "armory");
        Assert.Equal((Holding, string.Join(",", Quarters, Temple, Den)), (ranged.GroundKey, string.Join(",", ranged.Alternates.Select(a => a.GroundKey))));
        Assert.Equal(L.GateOf("armory")!.Lines, rules.Ladder.GateOf("armory")!.Lines); // the Holding carries the Armory's gate
        Assert.Equal([Armory], rules.LadderHeld);
        Assert.Equal(("armory", Holding), (Dial(89, rules, holds).Decision.Rung?.Key, Dial(89, rules, holds).Ground?.Key));
    }

    /// <summary>Every committed rung's gate is its own ground's, and each of its alternates carries the same gate; the Quarters and the Temple, alternates of the Barracks and the Armory, carry the Armory's, the later.</summary>
    [Fact]
    public void Every_committed_rungs_gate_is_on_its_grounds()
    {
        Assert.Equal(["burrow", "lodge", "cave", "abode", "barracks", "armory"], L.Gates.Select(g => g.Rung));
        foreach (var rung in L.Rungs.Where(r => L.GateOf(r.Key) is not null))
        {
            Assert.Equal(L.GateOf(rung.Key)!.Lines, L.GateOfGround(rung.GroundKey!)!.Lines);
            foreach (var alternate in rung.Alternates.Where(a => !a.Pending && a.GroundKey is not (Quarters or Temple)))
            {
                Assert.Equal(L.GateOf(rung.Key)!.Lines, L.GateOfGround(alternate.GroundKey)!.Lines);
            }
        }

        Assert.Equal(L.GateOf("armory")!.Lines, L.GateOfGround(Quarters)!.Lines);
        Assert.Equal(L.GateOf("armory")!.Lines, L.GateOfGround(Temple)!.Lines);
        Assert.Null(L.GateOfGround("holtburg-redoubt"));
    }

    /// <summary>A level no range holds keeps the committed ladder's rung; ranges naming a ground the catalog does not hold, or cutting a rung, are refused by name and the committed rung stands.</summary>
    [Fact]
    public void A_level_with_no_range_and_a_refused_range_keep_the_committed_rung()
    {
        var noRange = AutopilotGroundRules.Of(File, AutopilotSettingsFile.FirstTo(49));
        Assert.Same(L, noRange.Ladder);
        Assert.Equal(Armory, Dial(89, noRange, new ApproachHolds()).Ground?.Key);

        var unknown = AutopilotSettingsFile.First();
        unknown.SetRange("no-such-ground", 50, 126);
        var unknownRules = AutopilotGroundRules.Of(File, unknown);
        Assert.Same(L, unknownRules.Ladder);
        Assert.Equal($"the ground ranges at levels 50-126 ({Armory}, {Holding}, {Quarters}, {Temple}, {Den}, no-such-ground) refused: no hunting ground 'no-such-ground', so the committed ladder's rungs stand for its levels", Assert.Single(unknownRules.Notes));
        Assert.Equal(Armory, Dial(89, unknownRules, new ApproachHolds()).Ground?.Key);

        var cut = AutopilotSettingsFile.First();
        cut.SetRange(Holding, 60, 126);
        var cutRules = AutopilotGroundRules.Of(File, cut);
        Assert.Same(L, cutRules.Ladder);
        Assert.Equal(2, cutRules.Notes.Count);
        Assert.StartsWith("the ground ranges at levels 50-59 (", cutRules.Notes[0], StringComparison.Ordinal);
        Assert.StartsWith("the ground ranges at levels 60-126 (", cutRules.Notes[1], StringComparison.Ordinal);
        Assert.All(cutRules.Notes, n => Assert.Contains("refused: it cuts the rung armory (levels 50-126)", n, StringComparison.Ordinal));
    }

    /// <summary>
    /// The first file (every ground command, the ladder's grounds given the levels of their rungs) gives exactly the committed ladder's choices at every level from 1 to 126: the same ladder, no hold, no note, and the same choice
    /// and reasons at the dial's start and at the way out from the level's own ground. Read back from its own text it is the same.
    /// </summary>
    [Fact]
    public void The_first_file_gives_todays_choice_at_every_level()
    {
        var first = AutopilotSettingsFile.First();
        var read = AutopilotSettingsFile.Parse(AutopilotSettingsFile.Write(null, first), GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal));
        Assert.Empty(read.Problems);
        var (rules, holds) = Started(read.Settings);
        Assert.Same(L, rules.Ladder);
        Assert.Empty(rules.Notes);
        Assert.Empty(rules.LadderHeld);

        for (var level = 1; level <= L.TopLevel; level++)
        {
            var own = L.RungFor(level).GroundKey ?? "academy-and-chest";
            foreach (var (today, file) in new[] { (Dial(level, null, new ApproachHolds()), Dial(level, rules, holds)), (WayOut(level, own, null, new ApproachHolds()), WayOut(level, own, rules, holds)) })
            {
                Assert.Equal(
                    (level, today.Decision.Kind, today.Decision.Rung?.Key, today.Decision.Rung?.GroundKey, today.Ground?.Key, today.Alternate, today.Reason, today.Why),
                    (level, file.Decision.Kind, file.Decision.Rung?.Key, file.Decision.Rung?.GroundKey, file.Ground?.Key, file.Alternate, file.Reason, file.Why));
            }
        }
    }

    /// <summary>
    /// A fresh climber's file (tools/templates/Autopilot-Qwinnie.ini, the climb launcher's copy) is exactly <see cref="AutopilotSettingsFile.SprintText"/>; it reads with no problem; its ladder is the first file's to 126
    /// (M6 D149: the sprint's goal is 126 again, so no range is cut at 80) less the Holding, which with every other ground is command; its items are the drop list; and it gives the committed ladder's choice and reasons
    /// at every level 1 to 126. On a mismatch the expected text is written under cache/ to copy over the template.
    /// </summary>
    [Fact]
    public void The_sprint_template_is_the_first_file_to_126_and_gives_todays_choice_at_every_level()
    {
        var path = RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini");
        var expected = AutopilotSettingsFile.SprintText().Replace("\r\n", "\n", StringComparison.Ordinal);
        var text = System.IO.File.ReadAllText(path).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (text != expected)
        {
            var fresh = RepositoryFiles.PathOf("cache", "autopilot-settings", "Autopilot-Qwinnie.ini");
            Directory.CreateDirectory(Path.GetDirectoryName(fresh)!);
            System.IO.File.WriteAllText(fresh, expected);
            Assert.Fail($"tools/templates/Autopilot-Qwinnie.ini is not AutopilotSettingsFile.SprintText(); the expected text is in {fresh}: copy it over the template");
        }

        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var read = AutopilotSettingsFile.Parse(text, catalog);
        Assert.Empty(read.Problems);
        var s = read.Settings;
        Assert.Equal((AutopilotGates.Check, AutopilotRestock.Trip), (s.Gates, s.Restock));
        Assert.Equal(AutopilotComponentDrops.Names.Order(StringComparer.Ordinal), s.Items.Where(i => i.Value == AutopilotItemKeep.Drop).Select(i => i.Key).Order(StringComparer.Ordinal));
        Assert.Equal(s.Items.Count, AutopilotComponentDrops.Names.Count);
        var first = AutopilotSettingsFile.First();
        var windows = first.Ladder.Take(first.Ladder.Count - 1).Select(b => (b.From, b.To, string.Join(",", b.Grounds) + (b.From switch
        {
            10 => ",tusker-lodge",
            15 => ",tusker-cave",
            20 => ",tusker-abode",
            _ => string.Empty,
        })));
        Assert.Equal(windows, s.Ladder.Take(s.Ladder.Count - 1).Select(b => (b.From, b.To, string.Join(",", b.Grounds))));
        Assert.Equal((50, AutopilotSettingsFile.SprintTopLevel, string.Join(",", first.Ladder[^1].Grounds.Where(g => g != Holding))), (s.Ladder[^1].From, s.Ladder[^1].To, string.Join(",", s.Ladder[^1].Grounds)));
        var ladderGrounds = s.Ladder.SelectMany(b => b.Grounds).ToHashSet(StringComparer.Ordinal);
        Assert.All(s.Grounds, g => Assert.Equal(ladderGrounds.Contains(g.Key) ? AutopilotGroundUse.Auto : AutopilotGroundUse.Command, g.Value));
        Assert.Subset(s.Grounds.Keys.ToHashSet(StringComparer.Ordinal), ladderGrounds);
        Assert.All(ladderGrounds, g => Assert.True(s.RangeOf(g)!.To <= AutopilotSettingsFile.SprintTopLevel, g));

        var (rules, holds) = Started(s);
        Assert.Equal(["armory"], rules.Ladder.Rungs.Zip(L.Rungs).Where(p => !ReferenceEquals(p.First, p.Second)).Select(p => p.First.Key)); // only the Armory's alternates differ: the Holding is not ranged
        Assert.Empty(rules.Notes);
        Assert.Equal([Holding], rules.LadderHeld);
        for (var level = 1; level <= AutopilotSettingsFile.SprintTopLevel; level++)
        {
            var own = L.RungFor(level).GroundKey ?? "academy-and-chest";
            foreach (var (today, file) in new[] { (Dial(level, null, new ApproachHolds()), Dial(level, rules, holds)), (WayOut(level, own, null, new ApproachHolds()), WayOut(level, own, rules, holds)) })
            {
                Assert.Equal(
                    (level, today.Decision.Kind, today.Decision.Rung?.Key, today.Decision.Rung?.GroundKey, today.Ground?.Key, today.Alternate, today.Reason, today.Why),
                    (level, file.Decision.Kind, file.Decision.Rung?.Key, file.Decision.Rung?.GroundKey, file.Ground?.Key, file.Alternate, file.Reason, file.Why));
            }
        }

        Assert.Equal(Armory, Dial(81, rules, holds).Ground?.Key); // past 80 no range holds the level: the committed rung stands
    }

    /// <summary>
    /// Ranges ending inside a rung stand only as the highest levels any range holds, naming the rung's own grounds in its order: in another order, or with a range past them, they cut the rung and are refused by name.
    /// </summary>
    [Fact]
    public void Ranges_ending_inside_a_rung_stand_only_as_the_top_with_the_rungs_own_grounds()
    {
        var other = AutopilotSettingsFile.FirstTo(80);
        other.Grounds.Remove(Armory);
        other.SetRange(Armory, 50, 80); // listed last now: the Holding comes first at 50-80
        var otherRules = AutopilotGroundRules.Of(File, other);
        Assert.Same(L, otherRules.Ladder);
        Assert.StartsWith($"the ground ranges at levels 50-80 ({Holding}, {Quarters}, {Temple}, {Den}, {Armory}) refused: it cuts the rung armory (levels 50-126)", Assert.Single(otherRules.Notes), StringComparison.Ordinal);

        var after = AutopilotSettingsFile.FirstTo(80);
        after.SetRange(GroundCatalog.All.First(g => after.RangeOf(g.Key) is null).Key, 81, 126);
        var afterRules = AutopilotGroundRules.Of(File, after);
        Assert.Equal(2, afterRules.Notes.Count(n => n.Contains("cuts the rung armory", StringComparison.Ordinal)));
        Assert.Same(L, afterRules.Ladder);
    }
}
