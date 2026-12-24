using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The owner's ruling of 2026-11-23 on the autopilot (<c>AutopilotScenario.BuffBot.cs</c>, <c>SelfBuffSync</c>): at home in Holtburg on the level up job, with every spell of the bot's in her own book at level VII and her
/// skills landing them, no stop at the bot is planned and the switch is said once; one line a level short and the stop is made as before. The stations are scripted, as in <c>AutopilotBuffBotTests</c>.
/// </summary>
public sealed class AutopilotSelfBuffTests(ITestOutputHelper output)
{
    private static AutopilotOptions LevelUp => new() { SelfBuffCutover = SelfBuffCutover.Off, Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false };

    /// <summary>A mage of level 10 at Holtburg's lifestone whose book holds level VII of each of her lines under the bot's (less <paramref name="without"/>), on a table with the bot's spells in their lines' categories.</summary>
    private (ApWorld World, Func<bool> BotOn) AtHome(string? without = null, IReadOnlySet<string>? atSix = null)
    {
        var w = new ApWorld("holtburg-outskirts", output, atHome: true);
        w.Level(10);
        w.OwnKit();
        var state = w.Trip.Vendor.State;
        var q = state.Self.Qualities;
        foreach (var id in new[] { MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.WarMagic })
        {
            q.Skills[id] = new SkillDesc(id, 300, 1, 3u, 0, 10u, 0, 0); // specialised, 300 ranks: over the 316 that power 300 asks at the 0.75 bar (GearCasts.Chance)
        }

        var table = new Dictionary<uint, SpellInfo>();
        state.Self.Spellbook.IsKnown = true;
        var category = 1000u;
        foreach (var bot in BuffBotWire.All.Lines)
        {
            var her = BuffProfiles.Climber.LineNamed(bot.Line)!;
            category++;
            foreach (var spell in her.Spells)
            {
                table[spell.Id] = WorldActionRig.Spell(spell.Id, SpellType.Enchantment, SpellFlags.Beneficial | SpellFlags.SelfTargeted) with { Name = spell.Name, School = her.School, Power = spell.Power, Category = category, Duration = spell.DurationSeconds };
            }

            table[bot.SpellId] = WorldActionRig.Spell(bot.SpellId, SpellType.Enchantment, SpellFlags.Beneficial) with { Name = bot.Spell, School = her.School, Power = 300, Category = category, Duration = 3600 };
            if (her.Name != without)
            {
                state.Self.Spellbook.Learn(her.Spells[atSix?.Contains(her.Name) == true ? 5 : 6].Id);
            }
        }

        w.Spells = table;
        w.Factory.Script = spec => spec.Kind is StationKinds.BuffBot or StationKinds.Buff or StationKinds.Logistics ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Succeeded, () => "scripted") : null;
        JourneyContext? context = null;
        w.Prime = c => context = c;
        return (w, () => context!.Facts.BuffBotOn!());
    }

    private static ScenarioStatus ToTheFight(ApWorld w, AutopilotScenario run) => w.Run(run, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => AnswerWieldsAndModes(w));

    [Fact]
    public void A_daily_order_at_home_keeps_its_place_while_the_mage_recasts_her_protections()
    {
        var (w, _) = AtHome();
        w.Level(90);
        var script = w.Factory.Script;
        w.Factory.Script = spec => spec.Kind == StationKinds.Quest
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Running, () => "done=no")
            : script?.Invoke(spec);
        var run = w.Autopilot(LevelUp with { Villa = false });
        var order = new ScenarioOrder("aidene", ScenarioOrderKind.Quest, "aidene-iron-spined-chittick-kill-task");
        Assert.Null(run.AskOrder(order));
        w.Run(run, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.Quest) || order.Ended, 4000);
        Assert.Equal([StationKinds.Buff, StationKinds.Quest],
            w.Factory.Made.Where(m => m.Kind is StationKinds.Buff or StationKinds.Quest).Select(m => m.Kind));
    }

    [Fact]
    public void Crossing_the_threshold_between_the_first_read_and_the_home_pass_skips_the_bot_round()
    {
        var six = BuffBotWire.All.Lines.Take(8).Select(l => l.Line).ToHashSet();
        var (w, botOn) = AtHome(atSix: six);
        var book = w.Trip.Vendor.State.Self.Spellbook;
        foreach (var spell in Lifestone.Client.Session.Grounds.ScrivenerCatalog.Default.Spells)
        {
            book.Learn(spell.SpellId);
        }

        var run = w.Autopilot(LevelUp with { SelfBuffCutover = SelfBuffCutover.On });
        Assert.Equal(ScenarioStatus.Running, w.Run(run, _ => w.Lines.Any(l => l.Contains("the gate recast's pass ended", StringComparison.Ordinal)), 400, _ => AnswerWieldsAndModes(w)));
        Assert.Contains(w.Lines, l => l.Contains("the gate recast's pass ended", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("20 of the bot's 28 lines", StringComparison.Ordinal));
        Assert.False(run.SelfBuffsOn);
        foreach (var name in six.Take(6))
        {
            w.Trip.Vendor.State.Self.Spellbook.Learn(BuffProfiles.Climber.LineNamed(name)!.Spells[6].Id);
        }

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));
        Assert.True(run.SelfBuffsOn);
        Assert.False(botOn());
        Assert.Equal(0, run.BuffBotStops);
        Assert.DoesNotContain(w.Lines, l => l.Contains("home: the buff bot first", StringComparison.Ordinal));
        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.Buff);
    }

    [Fact]
    public void With_every_spell_of_the_bots_hers_no_stop_is_planned_and_the_switch_is_said_once()
    {
        var (w, botOn) = AtHome();
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.BuffBot);
        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.Buff); // her own pass at home
        Assert.False(botOn()); // the trip's stop, the fee's reserve and the death's rearm read this
        Assert.True(run.SelfBuffsOn);
        Assert.Single(w.Lines, l => l == "buff: she casts every spell the bot does (28 of 28): the bot is no longer visited for buffs");
        Assert.Contains(w.Lines, l => l == "buff bot: she casts every spell the bot does: her own pass alone, wherever she is (the owner, 2026-11-23)");
        var cover = BuffBotCover.For(w.Trip.Vendor.State);
        Assert.True(cover.SelfBuffs);
        Assert.False(cover.On);

        var said = AutopilotPlain.SelfBuffsOn(28);
        Assert.Null(AutopilotPlain.Jargon(said));
        Assert.Contains(Enumerable.Range(0, run.Story.Count).Select(i => run.Story.Back(i).Text), t => t == said);
    }

    [Fact]
    public void One_line_a_level_short_keeps_the_stop_as_before_and_names_the_line()
    {
        var (w, botOn) = AtHome(without: "Mana Renewal Self");
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.BuffBot);
        Assert.True(botOn());
        Assert.False(run.SelfBuffsOn);
        var line = Assert.Single(w.Lines, l => l.StartsWith("buff: she does not cast every spell the bot does (27 of 28): ", StringComparison.Ordinal));
        Assert.Contains("missing: Mana Renewal Self (Battlemage's Boon): level-short: her book holds no spell of its family", line, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("buff: she casts every spell the bot does", StringComparison.Ordinal));
        Assert.False(BuffBotCover.For(w.Trip.Vendor.State).SelfBuffs);
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.SelfBuffsOff(27, 28)));
    }

    /// <summary>
    /// The cut-over option (the owner's rulings of 2026-11-27; <c>--autopilot-self-buff-cutover</c>, on by default): off is the play before it (the second row pins it: 27 of 28 at level VII keeps the stop at the bot); report
    /// logs the judge and changes nothing; on, 27 or 21 of 28 at level VII is past the cut-over (no stop at the bot, no trip for its lines, the taper line the self-buff ruling's), 20 is not (the stop, the taper line
    /// the bot's ruling's). Each row holds the first <c>atSix</c> lines of the bot's at level VI in her book.
    /// </summary>
    [Theory]
    [InlineData(SelfBuffCutover.Off, 0, false, true, TaperRule.Ground, false)]
    [InlineData(SelfBuffCutover.Off, 1, true, false, TaperRule.Ground, false)]
    [InlineData(SelfBuffCutover.Report, 1, true, false, TaperRule.Ground, true)]
    [InlineData(SelfBuffCutover.On, 1, false, true, TaperRule.SelfBuffs, true)]
    [InlineData(SelfBuffCutover.On, 7, false, true, TaperRule.SelfBuffs, true)]
    [InlineData(SelfBuffCutover.On, 8, true, false, TaperRule.WithBot, true)]
    public void The_cut_over_option_stops_the_bots_hard_line_only_when_on(SelfBuffCutover mode, int atSix, bool botStop, bool selfBuffs, TaperRule tapers, bool judged)
    {
        Assert.Equal(SelfBuffCutover.On, new AutopilotOptions().SelfBuffCutover);
        var six = BuffBotWire.All.Lines.Take(atSix).Select(l => l.Line).ToHashSet();
        var (w, botOn) = AtHome(atSix: six);
        var run = w.Autopilot(LevelUp with { SelfBuffCutover = mode });
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(botStop, w.Factory.Made.Any(m => m.Kind == StationKinds.BuffBot));
        Assert.Equal(!selfBuffs, botOn()); // the trip's stop, the fee's reserve and the death's rearm read this: past the cut-over the bot's lines call no trip
        Assert.Equal(selfBuffs, run.SelfBuffsOn);
        Assert.Equal(tapers, BuffBotCover.For(w.Trip.Vendor.State).Tapers);
        var judge = w.Lines.Where(l => l.StartsWith("buff: cut-over judge (", StringComparison.Ordinal)).ToList();
        Assert.Equal(judged, judge.Count > 0);
        if (judged)
        {
            Assert.StartsWith($"buff: cut-over judge ({(mode == SelfBuffCutover.On ? "on" : "report")}, the run's first read): she casts {28 - atSix} of the bot's 28 lines at level VII", judge[0], StringComparison.Ordinal);
            Assert.Contains(judge, l => l.Contains(", a buff cycle): ", StringComparison.Ordinal)); // her own pass at home is a buff cycle, read again
        }

        var story = Enumerable.Range(0, run.Story.Count).Select(i => run.Story.Back(i).Text).ToList();
        var cutOver = AutopilotPlain.CutOverOn(BuffBotWire.Name, 28 - atSix, 28);
        Assert.Equal(mode == SelfBuffCutover.On && selfBuffs, story.Contains(cutOver));
        Assert.Null(AutopilotPlain.Jargon(cutOver));
    }

    [Fact]
    public void The_cut_over_option_parses_off_report_and_on_and_its_sentences_are_plain()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(Lifestone.Client.Options.CommandLineArgument.ParseAll(args));
        Assert.Equal(SelfBuffCutover.On, Parse("--autopilot-job=level-up").SelfBuffCutover); // the owner, 2026-11-28: the taper line is the ruling's on every ground
        Assert.Equal(SelfBuffCutover.Off, Parse("--autopilot-self-buff-cutover=off").SelfBuffCutover);
        Assert.Equal(SelfBuffCutover.Report, Parse("--autopilot-self-buff-cutover=report").SelfBuffCutover);
        Assert.Equal(SelfBuffCutover.On, Parse("--autopilot-self-buff-cutover=on").SelfBuffCutover);
        Assert.Contains(Parse("--autopilot-self-buff-cutover=maybe").Errors, e => e.StartsWith(AutopilotOptions.SelfBuffCutoverOption + ": ", StringComparison.Ordinal));

        string[] said = [AutopilotPlain.CutOverOn(BuffBotWire.Name, 27, 28), AutopilotPlain.CutOverOff(BuffBotWire.Name, 20, 28, 21)];
        Assert.Equal("Buffing herself now: casts 27 of Koji the Enchanter's 28 buffs at level VII.", said[0]);
        Assert.All(said, s => Assert.Null(AutopilotPlain.Jargon(s)));
    }
}
