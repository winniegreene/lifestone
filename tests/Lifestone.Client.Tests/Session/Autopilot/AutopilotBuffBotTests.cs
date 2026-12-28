using System.Globalization;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 item 14 S2c: the autopilot's stop at the buff bot (<c>AutopilotScenario.BuffBot.cs</c>) over the scripted ACE of <see cref="AutopilotRig"/>, the stop's station and her own buff station scripted. On the level
/// up job at home in Holtburg with the option on, the buff-bot station runs before her own pass, and her own pass runs after it whether the stop landed or failed: a failed stop never stops the run (counted,
/// one WARN line with <c>m6-buffbot-fallback</c>). With the option off, on the den's job, or with a station catalog that makes no such station, no stop is started and one <c>buff bot:</c> line says why; with
/// every line of the bot's profile at 45 minutes or more the stop is not due. The option: on by default, <c>--autopilot-buff-bot on|off</c>, and <c>buffbot=</c> on every <c>[ladder]</c> line.
/// The profile is the option's (<c>--autopilot-buff-bot-word</c>): these runs name no word, so it is the default's, <c>all</c> (<see cref="P"/>; the owner, 2026-11-12); the last tests prove that the stop, the trip and the
/// cover follow the word, and that <c>tusker</c> still asks for the profile of before.
/// </summary>
public sealed class AutopilotBuffBotTests(ITestOutputHelper output)
{
    private const string Outskirts = "holtburg-outskirts";

    /// <summary>The stop's failure with two lines missing, as the station words it (the profile's count read, not written: the list is pinned in <c>BuffBotWireTests</c>).</summary>
    private static readonly string MissingTwo = $"buffs: buff-bot: lines-missing: {N - 2} of {N} lines landed after 2 tell(s): Armor Self, Mana Renewal Self";

    /// <summary>The scripted stop's verdict fields when every line landed, and when two did not.</summary>
    private static readonly string BotLanded = $"bot=50000F14 word={P.Key} lines={N} landed={N} told=1 recoveries=0 s=70 min_left_s=3536 ok=yes";

    private static readonly string BotMissedTwo = $"bot=50000F14 word={P.Key} lines={N} landed={N - 2} told=2 recoveries=1 s=150 min_left_s=0 ok=no";

    /// <summary>The profile a run that names no word asks the bot for: the default's, <c>all</c>.</summary>
    private static BuffBotProfile P => BuffBotWire.Default;

    /// <summary>The lines of the bot's profile.</summary>
    private static int N => P.Lines.Count;

    private static AutopilotOptions LevelUp => new() { SelfBuffCutover = SelfBuffCutover.Off, Job = AutopilotJob.LevelUp, Minutes = 30, LadderQuests = false }; // M6 sprint (m6-errand-first-check): no quest station in this rig, and the run's first check now asks the catalog's ladder errands (Worcer's at level 9)

    /// <summary>A character of level 10 at Holtburg's lifestone with the kit, two casters and the scrivener's spells in the book: nothing for the start-up audit to fix but the bind, so the known state's home arrow runs.</summary>
    private static ApWorld AtHome(ITestOutputHelper output, string ground = Outskirts)
    {
        var w = new ApWorld(ground, output, atHome: true);
        w.Level(10);
        w.OwnKit();
        for (var i = 0u; i < 2; i++)
        {
            w.Trip.Own("Wand " + i.ToString(CultureInfo.InvariantCulture), 90_000 + i, KeepAsideRule.CasterType, 100);
        }

        var state = w.Trip.Vendor.State;
        state.Self.Spellbook.IsKnown = true;
        foreach (var spell in ScrivenerCatalog.Default.Spells)
        {
            state.Self.Spellbook.Learn(spell.SpellId);
        }

        return w;
    }

    /// <summary>The bot's spell on her as ACE's 0x02C2 carries it (the Other spell of the line at level VII, an hour unless said).</summary>
    private static void Enchant(ApWorld w, BuffBotLine line, double duration = 3600)
    {
        var category = (ushort)(1000 + BuffBotWire.ForRecipient(BuffBotWire.All, "Qwinnie").Lines.ToList().IndexOf(line)); // a category a line: every profile begins with the tuskers' lines
        w.Trip.Vendor.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)line.SpellId, 1, category, 0, 300, 0.0, duration, BotTestId.Guid, 0f, 0f, 0.0, 0x9001, 1, 0f, 0)));
    }

    /// <summary>
    /// The scripted stations of the home arrow: the stop at the bot (it lands every line, or fails with <see cref="BotFailure"/>; not made at all with <c>knowsTheBot</c> false: the rig's factory then refuses the
    /// kind, as a catalog without the station does) and her own pass (its first <see cref="PassFailures"/> runs fail). <see cref="Order"/> is the runs that were stepped, in order.
    /// </summary>
    private sealed class Home
    {
        public Home(ApWorld w, string? botFailure = null, bool knowsTheBot = true)
        {
            BotFailure = botFailure;
            w.Factory.Script = spec => spec.Kind switch
            {
                StationKinds.BuffBot when knowsTheBot => new ScriptedRun(
                    spec.Name,
                    step =>
                    {
                        if (step == 0)
                        {
                            Order.Add(spec.Name);
                        }

                        if (BotFailure is not null)
                        {
                            return ScenarioStatus.Failed;
                        }

                        foreach (var line in Casts.Lines)
                        {
                            Enchant(w, line, SecondsOf?.Invoke(line) ?? BotSeconds);
                        }

                        return ScenarioStatus.Succeeded;
                    },
                    () => BotFailure is null ? BotLanded : BotMissedTwo)
                { Failure = BotFailure },
                StationKinds.Buff => new ScriptedRun(
                    spec.Name,
                    step =>
                    {
                        if (step == 0)
                        {
                            Order.Add(spec.Name);
                        }

                        return ScenarioStatus.Succeeded;
                    },
                    () => "buffs=24/24"),
                StationKinds.Logistics => new ScriptedRun(
                    spec.Name,
                    step =>
                    {
                        if (step == 0)
                        {
                            Order.Add(spec.Name);
                        }

                        return ScenarioStatus.Succeeded;
                    },
                    () => "sold=0 bought=0"),
                _ => null,
            };
        }

        public string? BotFailure { get; set; }

        /// <summary>The seconds the scripted bot's lines last (an hour, as the real ones).</summary>
        public double BotSeconds { get; set; } = 3600;

        /// <summary>The profile the scripted bot casts (the default's, as a bot told the default word).</summary>
        public BuffBotProfile Casts { get; set; } = P;

        /// <summary>The seconds one line lasts, when a test says so; null: <see cref="BotSeconds"/>.</summary>
        public Func<BuffBotLine, double>? SecondsOf { get; set; }

        public List<string> Order { get; } = [];
    }

    private static string[] BotLines(ApWorld w) => [.. w.Lines.Where(l => l.Contains("buff bot: ", StringComparison.Ordinal))];

    private static int BotSpecsAsked(ApWorld w) => w.Factory.Made.Count(m => m.Kind == StationKinds.BuffBot);

    /// <summary>Runs the autopilot from its start to its first fight: the home arrow is behind it.</summary>
    private static ScenarioStatus ToTheFight(ApWorld w, AutopilotScenario run) => w.Run(run, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ => AnswerWieldsAndModes(w));

    // ------------------------------------------------------------------------------------------------ the stop, then her own pass

    [Fact]
    public void On_the_level_up_job_at_home_the_stop_at_the_bot_runs_before_her_own_pass()
    {
        var w = AtHome(output);
        var home = new Home(w);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.Equal((1, 0), (run.BuffBotStops, run.BuffBotFailures));
        Assert.Null(run.StopName);
        var kinds = w.Factory.Made.Select(m => m.Kind).ToList();
        Assert.True(kinds.LastIndexOf(StationKinds.BuffBot) < kinds.IndexOf(StationKinds.Buff) && kinds.IndexOf(StationKinds.Buff) < kinds.IndexOf(StationKinds.DenFight), string.Join(",", kinds));
        Assert.Same(AutopilotScenario.BuffBotSpec, w.Factory.Made.Last(m => m.Kind == StationKinds.BuffBot));

        // Check before (why it is due), the stop in the buff state, check after, then her own pass: each by name.
        var lines = w.Lines.ToList();
        var due = lines.FindIndex(l => l.Contains($"-> buff (cycle 1): home: the buff bot first: 0 of {N} lines of '{P.Key}' are up, the least 0 s left (under 2700)", StringComparison.Ordinal));
        var starts = lines.FindIndex(l => l.Contains("autopilot buff: station buff-bot starts", StringComparison.Ordinal));
        var after = lines.FindIndex(l => l.Contains("buff bot: check after: every line landed (" + BotLanded + "): her own pass for what the bot does not cover", StringComparison.Ordinal));
        var own = lines.FindIndex(l => l.Contains("-> buff (cycle 1): home: after the buff bot, her own pass for what it does not cover", StringComparison.Ordinal));
        var pass = lines.FindIndex(l => l.Contains("autopilot buff: station buff starts", StringComparison.Ordinal));
        Assert.True(due >= 0 && due < starts && starts < after && after < own && own < pass, $"{due} {starts} {after} {own} {pass}");
        Assert.Contains(lines, l => l.Contains("the buff bot first, then her own pass and the way to ", StringComparison.Ordinal)); // the chat's summary of the start names it
        Assert.DoesNotContain(w.Trip.Vendor.H.Log.Entries, e => e.Severity >= LogSeverity.Warning && e.Message.Contains("buff bot", StringComparison.Ordinal));
    }

    private sealed class Said(List<string> lines) : ILogSink
    {
        public bool IsEnabled(LogSeverity severity) => true;

        public void Write(LogSeverity severity, string category, string message, ReadOnlySpan<LogField> fields) => lines.Add(message);
    }

    [Theory]
    [InlineData(ScenarioStatus.Failed)]
    [InlineData(ScenarioStatus.Succeeded)] // a walk reporting success while still at home
    public void A_failed_outdoor_walk_requests_a_new_pick_before_any_fight(ScenarioStatus result)
    {
        var w = AtHome(output);
        var home = new Home(w);
        var original = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind == StationKinds.DenTravel
            ? new ScriptedRun(spec.Name, _ => result, () => "walk") { Failure = result == ScenarioStatus.Failed ? "walk:blocked" : null }
            : original(spec);
        var asked = false;
        var retry = false;
        var options = LevelUp;
        options.FirstPick.Arm(new Said([]), () => asked = true, () => retry = true);
        var run = w.Autopilot(options);
        Assert.Equal(ScenarioStatus.Running, w.Run(run, _ => asked, 6000, _ => AnswerWieldsAndModes(w)));
        Assert.True(asked);
        var row = new RatedGround(Outskirts, w.Ground.Name, 100, 1, true, false, "safe");
        options.FirstPick.Picked(GroundPickRule.Decide(RatingPlayMode.On, Outskirts, [row], true, false) with
        {
            HuntKinds = new Dictionary<string, IReadOnlySet<uint>> { [Outskirts] = new HashSet<uint> { w.Ground.Outdoor!.Creatures[0].Wcid } },
        });

        Assert.Equal(ScenarioStatus.Running, w.Run(run, _ => retry, 6000, _ => AnswerWieldsAndModes(w)));
        Assert.True(retry);
        Assert.Equal(GroundFailure.TripOutFailed, options.ApproachHolds.KindOf(Outskirts));
        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.DenFight);
    }

    /// <summary>
    /// The rating's start pick (docs/rating.md, "In play"): after her pass at home the run's first departure waits in the known state, past that state's own 90 s watchdog, until the pick is made or the wait's
    /// bound is reached, and then goes on to the ground.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Her_first_departure_requires_a_rated_plan_and_stops_safely_at_the_bound(bool picked)
    {
        var w = AtHome(output);
        var home = new Home(w);
        var (asked, said, gate) = (0, new List<string>(), new FirstPickGate());
        gate.Arm(new Said(said), () => asked++);
        var run = w.Autopilot(LevelUp with { FirstPick = gate });

        Assert.Equal(ScenarioStatus.Running, w.Run(run, _ => asked > 0, 6000, _ => AnswerWieldsAndModes(w)));
        var since = w.Now;
        Assert.Equal(["buff-bot", "buff"], home.Order); // her pass is cast: the departure is what waits
        Assert.Contains(w.Lines, l => l.Contains("-> known-state", StringComparison.Ordinal) && l.Contains("her first departure waits for the rating's start pick (149.2 s at most)", StringComparison.Ordinal));

        var waited = AutopilotWatchdogs.BaseSeconds(AutopilotState.KnownState) + 10;
        Assert.Equal(ScenarioStatus.Running, w.Run(run, _ => w.Now - since >= waited, 6000, _ => AnswerWieldsAndModes(w)));
        Assert.True(w.Now - since >= waited);
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.DenFight);
        Assert.DoesNotContain(w.Lines, l => l.StartsWith("watchdog", StringComparison.Ordinal));
        Assert.Equal(["buff-bot", "buff"], home.Order); // and no second pass while she waits

        if (picked)
        {
            var row = new RatedGround(w.Ground.Key, w.Ground.Name, 100, 1, true, false, "safe");
            gate.Picked(GroundPickRule.Decide(RatingPlayMode.On, w.Ground.Key, [row], settingOff: true, toldToSwitch: false) with
            {
                HuntKinds = new Dictionary<string, IReadOnlySet<uint>> { [w.Ground.Key] = new HashSet<uint> { w.Ground.Outdoor!.Creatures[0].Wcid } },
            });
        }

        Assert.Equal(picked ? ScenarioStatus.Running : ScenarioStatus.Failed, ToTheFight(w, run));
        Assert.Equal(picked, w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight));
        if (!picked)
        {
            Assert.Contains(w.Lines, line => line.Contains("failed:no-eligible-hunt", StringComparison.Ordinal));
        }
        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.Equal(1, asked);
        Assert.Equal(picked, w.Now - since < FirstPickGate.BoundSeconds);
        Assert.Equal(picked ? 0 : 1, said.Count(l => l.StartsWith("rating-pick: first-departure: bound: no start pick within 149.2 s", StringComparison.Ordinal) && l.Contains("no verified hunt on " + w.Ground.Key, StringComparison.Ordinal)));
        Assert.Equal(picked ? 1 : 0, said.Count(l => l.StartsWith("rating-pick: first-departure: picked:", StringComparison.Ordinal)));
        Assert.Single(said, l => l.StartsWith("rating-pick: first-departure: waits:", StringComparison.Ordinal));
    }

    /// <summary>A hunt ordered while her first departure waits for the start pick needs no pick: she sets off for its ground at once.</summary>
    [Fact]
    public void A_hunt_ordered_while_her_first_departure_waits_goes_at_once()
    {
        var w = AtHome(output);
        _ = new Home(w);
        var (asked, gate) = (0, new FirstPickGate());
        gate.Arm(new Said([]), () => asked++);
        var options = LevelUp with { FirstPick = gate };
        var run = w.Autopilot(options);
        w.Run(run, _ => asked > 0, 6000, _ => AnswerWieldsAndModes(w));
        Assert.DoesNotContain(w.Factory.Made, m => m.Kind == StationKinds.DenFight);

        options.Leases.Arm(new HuntLease("h1", w.Ground.Key, new HuntUntil(HuntUntilKind.Kills, 10), DateTimeOffset.UnixEpoch));
        var since = w.Now;
        Assert.Equal(ScenarioStatus.Running, w.Run(run, _ => run.State != AutopilotState.KnownState, 6000, _ => AnswerWieldsAndModes(w)));

        Assert.InRange(w.Now - since, 0, 1);
        Assert.True(gate.Holding);
    }

    /// <summary>The home stop's tries are her settings file's <c>tries_before_moving_on</c>, read from the state at each failed stop: 2 asks twice and 5 five times before her own pass runs.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void A_stop_that_fails_is_asked_again_as_many_times_as_her_settings_files_tries_before_moving_on(int tries)
    {
        var w = AtHome(output);
        w.Trip.Vendor.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse($"[Settings]\ntries_before_moving_on = {tries}\n").Settings);
        var home = new Home(w, botFailure: MissingTwo);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal([.. Enumerable.Repeat("buff-bot", tries), "buff"], home.Order);
        Assert.Equal((0, tries), (run.BuffBotStops, run.BuffBotFailures));
        Assert.Equal(tries - 1, w.Trip.Vendor.H.Log.Entries.Count(e => e.Severity == LogSeverity.Warning && e.Message.Contains("m6-audit-bot-retry", StringComparison.Ordinal)));
        Assert.Contains(w.Trip.Vendor.H.Log.Entries, e => e.Message.Contains($"try {tries} of {tries} now (m6-audit-bot-retry)", StringComparison.Ordinal)); // the last asked try names the figure
    }

    [Fact]
    public void A_confirmed_absence_skips_repeat_visits_and_runs_her_own_pass()
    {
        var w = AtHome(output);
        var home = new Home(w, botFailure: "find: buff-bot: absent: no bot in view");
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));
        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.Equal((0, 1), (run.BuffBotStops, run.BuffBotFailures));
    }

    [Fact]
    public void A_stop_that_fails_never_stops_the_run_her_own_pass_runs_and_the_failure_is_counted_and_named()
    {
        var w = AtHome(output);
        var home = new Home(w, botFailure: MissingTwo);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run)); // the run goes on: her pass, the way out, the fight

        Assert.Equal(["buff-bot", "buff-bot", "buff-bot", "buff"], home.Order); // M6 audit (fix 1, the owner's decision of 2026-11-19): the stop is asked again, three tries, before her own pass
        Assert.Equal((0, AutopilotSettings.DefaultTriesBeforeMovingOn), (run.BuffBotStops, run.BuffBotFailures));
        Assert.Equal(AutopilotSettings.DefaultTriesBeforeMovingOn - 1, w.Trip.Vendor.H.Log.Entries.Count(e => e.Severity == LogSeverity.Warning && e.Message.Contains("m6-audit-bot-retry", StringComparison.Ordinal)));
        Assert.Null(run.StopName);
        Assert.Equal(AutopilotState.Fight, run.State);
        var warn = Assert.Single(w.Trip.Vendor.H.Log.Entries, e => e.Message.Contains("m6-buffbot-fallback", StringComparison.Ordinal));
        Assert.Equal(LogSeverity.Warning, warn.Severity);
        Assert.StartsWith("buff bot: the stop failed (" + JourneyVerdict.Token(MissingTwo) + "; " + BotMissedTwo + "): the run goes on, her own whole pass runs now and its end reads the bot's lines she knows, and the stop is tried again at her next time home", warn.Message, StringComparison.Ordinal);
        Assert.Contains(w.Lines, l => l.Contains("-> buff (cycle 1): home: the buff bot's stop failed: her own pass", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("check after: every line landed", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("autopilot recovery", StringComparison.Ordinal) || l.Contains("autopilot done", StringComparison.Ordinal)); // not a station failure of the run: no recovery, no stop
    }

    [Fact]
    public void A_stop_that_fails_with_no_scarab_is_not_asked_again_at_once_and_her_own_pass_runs()
    {
        // The stop's own fee stop ran before this failure (or could not run): a try again at once cannot change the pack.
        var w = AtHome(output);
        var home = new Home(w, botFailure: "give: buff-bot: no-scarab: level 74 pays a credit a round from 60, the bot holds none of hers and the pack holds no Platinum Scarab (8897); the stop for them bought none");
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.Equal((0, 1), (run.BuffBotStops, run.BuffBotFailures));
        Assert.DoesNotContain(w.Trip.Vendor.H.Log.Entries, e => e.Message.Contains("m6-audit-bot-retry", StringComparison.Ordinal));
        Assert.Single(w.Trip.Vendor.H.Log.Entries, e => e.Severity == LogSeverity.Warning && e.Message.Contains("with no scarab after the stop for them: no try again now, it cannot change the pack;", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("buff bot: her own pass after the failed stop: check before: ", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.StartsWith("buff bot: her own pass after the failed stop: check after: ", StringComparison.Ordinal));
    }

    /// <summary>Her four magic schools trained to 300 ranks, and the spell table holding Focus Self's levels (the scripted world's is empty), so her pass reads a level of that line to cast.</summary>
    private static void Schools(ApWorld w)
    {
        w.Spells = BuffProfiles.Climber.LineNamed("Focus Self")!.Spells.ToDictionary(s => s.Id, s => WorldActionRig.Spell(s.Id, SpellType.Enchantment) with { Name = s.Name, School = MagicSchool.CreatureEnchantment });
        var r = w.Trip.Vendor.H.R;
        byte sequence = 30;
        foreach (var school in new[] { MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.LifeMagic, MageTemplate.WarMagic })
        {
            r.Reducer.OnPrivateUpdate(r.Context, new Lifestone.Net.Messages.PrivateUpdateMsg(Lifestone.Net.Messages.PrivateUpdateKind.Skill, sequence++, school, 0, default, default, new Lifestone.Net.Messages.SkillDesc(school, 300, 1, 2u, 0, 0u, 0, 0)));
        }

        w.Trip.Vendor.R.Tick();
    }

    [Fact]
    public void A_pass_after_a_failed_stop_that_leaves_a_line_she_knows_down_gets_one_recovery_then_she_goes_on_without_it_by_name()
    {
        // Creature Enchantment trained high enough that her pass would cast Focus Self and its school's lines, the armour memory seeded so the read is no doubt, and her scripted pass casting nothing: down after it.
        // docs/autopilot-rules.md, "A run never ends for doing badly": after the one recovery she goes on without the lines, warned by name, and the bot's stop is asked again at her next time home.
        var w = AtHome(output);
        Schools(w);
        var home = new Home(w, botFailure: MissingTwo);
        var run = w.Autopilot(LevelUp);
        var story = new List<string>();
        run.Story.Changed += () => story.Add(run.Story.Back(0).Text);

        w.Run(run, a => a.StopName is not null || w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ =>
        {
            ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded(); // only a pass seeds it, and these passes are scripted
            AnswerWieldsAndModes(w);
        });

        Assert.True(run.StopName is null, run.StopName + " | " + string.Join(" | ", w.Lines.Where(l => l.Contains("buff bot:", StringComparison.Ordinal) || l.Contains("pass after", StringComparison.Ordinal)).Take(20)));
        Assert.Equal(["buff-bot", "buff-bot", "buff-bot", "buff", "buff"], home.Order.Take(5)); // the stop's three tries, her pass, its one recovery
        var recovery = Assert.Single(w.Lines, l => l.StartsWith("buff bot: her own pass after the failed stop: recovery=pass-again: still down: ", StringComparison.Ordinal));
        Assert.Contains("Focus Self", recovery, StringComparison.Ordinal);
        Assert.Equal(2, w.Lines.Count(l => l.StartsWith("buff bot: her own pass after the failed stop: check after: ", StringComparison.Ordinal)));
        var short_ = Assert.Single(w.Trip.Vendor.H.Log.Entries, e => e.Message.Contains("buff bot: her own pass after the failed stop: " + AutopilotScenario.BotFallbackShort + ": ", StringComparison.Ordinal));
        Assert.Equal(LogSeverity.Warning, short_.Severity);
        Assert.Contains("Focus Self", short_.Message, StringComparison.Ordinal);
        Assert.Contains("no stop, she goes on without them; the bot's stop is tried again at her next time home", short_.Message, StringComparison.Ordinal);
        var said = Assert.Single(story, s => s.StartsWith("Could not get ", StringComparison.Ordinal));
        Assert.Contains("Focus Self", said, StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(said));
        Assert.Contains(w.Factory.Made, m => m.Kind == StationKinds.DenFight); // she goes on to her ground without them
    }

    [Theory]
    [InlineData(1, "home: the buff bot's stop failed: her own pass")]
    [InlineData(2, "home: recovery=pass-again: a line of the bot's she knows is still down after her own pass")]
    public void The_fallback_pass_is_one_start(int pass, string reason)
    {
        // Pass 1 follows a failed stop, pass 2 is its one recovery with a line still down. Each begins the buff run once, under its reason, and the check after follows it (D15: neither asks RunPassStands).
        var w = AtHome(output);
        Schools(w);
        var home = new Home(w, botFailure: MissingTwo);
        var run = w.Autopilot(LevelUp);

        w.Run(run, a => a.StopName is not null || w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 6000, _ =>
        {
            ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded();
            AnswerWieldsAndModes(w);
        });

        Assert.Single(w.Lines, l => l.Contains("-> buff (cycle ", StringComparison.Ordinal) && l.Contains("): " + reason, StringComparison.Ordinal));
        Assert.Equal(["buff-bot", "buff-bot", "buff-bot", "buff", "buff"], home.Order.Take(5));
        Assert.True(w.Lines.Count(l => l.StartsWith("buff bot: her own pass after the failed stop: check after: ", StringComparison.Ordinal)) >= pass);
    }

    [Fact]
    public void A_pass_after_a_failed_stop_that_ended_failed_owes_no_check_to_a_later_pass()
    {
        // The flag is taken at every end of a buff station: her pass after the failed stop fails, the run recovers, and the next pass that ends well reads no bot line by the old flag.
        var w = AtHome(output);
        Schools(w);
        _ = new Home(w, botFailure: MissingTwo);
        var passes = 0;
        var script = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind == StationKinds.Buff && passes++ == 0
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => "buffs=0/24") { Failure = "buff: scripted failure" }
            : script(spec);
        var run = w.Autopilot(LevelUp);

        void Frame()
        {
            ArmourBuffLedger.For(w.Trip.Vendor.State).MarkSeeded();
            AnswerWieldsAndModes(w);
        }

        w.Run(run, a => a.StopName is not null || passes >= 2, 6000, _ => Frame());
        w.Run(run, a => a.StopName is not null || a.State != AutopilotState.Buff, 2000, _ => Frame());

        Assert.DoesNotContain(w.Lines, l => l.StartsWith("buff bot: her own pass after the failed stop: check after: ", StringComparison.Ordinal));
        Assert.NotEqual("failed:buff:bot-fallback-short", run.StopName);
    }

    [Fact]
    public void The_stop_applies_from_the_runs_first_frame_before_the_ladder_has_decided_a_rung()
    {
        // Live 2026-11-12 00:12 UTC: the start-up trip and the level-up spend ran before the ladder's first decision; the rule waited for a rung, the bot "did not apply", and the Strength floor bought ranks the bot's line already gave.
        static Func<bool> RuleOf(ApWorld w, AutopilotOptions options)
        {
            JourneyContext? made = null;
            w.Prime = c => made = c;
            _ = w.Autopilot(options); // made, never stepped: no rung is decided, no frame has run
            return made!.Facts.BuffBotOn ?? throw new InvalidOperationException("the autopilot set no BuffBotOn fact");
        }

        Assert.True(RuleOf(AtHome(output), LevelUp)()); // the level up job, Holtburg as home, the option on: what the trip's stop and the Strength floor read
        Assert.False(RuleOf(AtHome(output), LevelUp with { BuffBot = false })());
        Assert.False(RuleOf(AtHome(output, Den), new AutopilotOptions { Minutes = 30 })()); // the den's job
    }

    // ------------------------------------------------------------------------------------------------ M6 item 14 S3: what the bot covers of her own plan

    private static string[] CoverLines(ApWorld w) => [.. w.Lines.Where(l => l.Contains("bot cover: ", StringComparison.Ordinal))];

    [Fact]
    public void While_the_stop_applies_the_sessions_cover_is_on_and_one_line_says_so()
    {
        var w = AtHome(output);
        _ = new Home(w);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        var cover = BuffBotCover.For(w.Trip.Vendor.State);
        Assert.True(cover.On);
        var line = Assert.Single(CoverLines(w));
        Assert.Contains("bot cover: on: the stop at " + BuffBotWire.Name + " applies to this run (home Holtburg): she buys, keeps and reads no Self scroll of the " + N.ToString(CultureInfo.InvariantCulture) + " lines of '" + P.Key + "'", line, StringComparison.Ordinal);
        Assert.Equal((1, 0), (run.BuffBotStops, run.BuffBotFailures));
    }

    [Fact]
    public void A_bot_that_never_answered_covers_nothing_and_the_option_off_covers_nothing()
    {
        var w = AtHome(output);
        _ = new Home(w, botFailure: MissingTwo);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.False(BuffBotCover.For(w.Trip.Vendor.State).On); // the stop failed and no stop has landed this run: her own scrolls are bought
        var lines = CoverLines(w);
        Assert.Equal(2, lines.Length);
        Assert.Contains("bot cover: on: ", lines[0], StringComparison.Ordinal);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"bot cover: off: the bot has not answered this run ({AutopilotSettings.DefaultTriesBeforeMovingOn} stop(s) failed, none landed): her own scrolls are bought and her own whole pass is planned"), lines[1], StringComparison.Ordinal);
        Assert.Equal((0, AutopilotSettings.DefaultTriesBeforeMovingOn), (run.BuffBotStops, run.BuffBotFailures)); // M6 audit (fix 1): three tries before her own pass

        var off = AtHome(output);
        _ = new Home(off);
        var alone = off.Autopilot(LevelUp with { BuffBot = false });
        Assert.Equal(ScenarioStatus.Running, ToTheFight(off, alone));
        Assert.False(BuffBotCover.For(off.Trip.Vendor.State).On);
        Assert.Contains("bot cover: off: --autopilot-buff-bot=off: ", Assert.Single(CoverLines(off)), StringComparison.Ordinal);

        var den = AtHome(output, Den);
        _ = new Home(den);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(den, den.Autopilot(new AutopilotOptions { SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30 })));
        Assert.Empty(CoverLines(den)); // the den's job: nothing is set, nothing is said
        Assert.False(BuffBotCover.For(den.Trip.Vendor.State).IsSet);
    }

    // ------------------------------------------------------------------------------------------------ no stop, and the one line that says why

    [Fact]
    public void With_the_option_off_no_stop_is_started_and_one_line_says_so()
    {
        var w = AtHome(output);
        var home = new Home(w);
        var run = w.Autopilot(LevelUp with { BuffBot = false });

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff"], home.Order);
        Assert.Equal(0, BotSpecsAsked(w)); // the catalog is not even asked
        Assert.Equal("buff bot: off (--autopilot-buff-bot=off): her own pass alone", Assert.Single(BotLines(w)));
        Assert.Contains(w.Lines, l => l.EndsWith("-> buff (cycle 1): home", StringComparison.Ordinal));
        Assert.Equal((0, 0), (run.BuffBotStops, run.BuffBotFailures));
    }

    [Fact]
    public void On_the_dens_job_no_stop_is_started_and_one_line_says_so()
    {
        var w = AtHome(output, Den);
        var home = new Home(w);
        var run = w.Autopilot(new AutopilotOptions { SelfBuffCutover = SelfBuffCutover.Off, Minutes = 30 });
        Assert.True(new AutopilotOptions().BuffBot); // the option is on: the job is the reason

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff"], home.Order);
        Assert.Equal(0, BotSpecsAsked(w));
        var line = Assert.Single(BotLines(w));
        Assert.StartsWith("buff bot: the job is not the level up job: ", line, StringComparison.Ordinal);
        Assert.Contains("TODO(m6-buffbot-den-job)", line, StringComparison.Ordinal);
        Assert.EndsWith(": his own pass alone", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_station_catalog_that_makes_no_buff_bot_station_is_asked_once_and_her_own_pass_runs_alone()
    {
        var w = AtHome(output);
        var home = new Home(w, knowsTheBot: false);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff"], home.Order);
        Assert.Equal(1, BotSpecsAsked(w)); // asked once, refused: never started
        Assert.DoesNotContain(w.Lines, l => l.Contains("station buff-bot starts", StringComparison.Ordinal));
        Assert.Equal("buff bot: the host's station catalog makes no buff-bot station (the autopilot asked for kind buff-bot): her own pass alone", Assert.Single(BotLines(w)));
        Assert.Equal((0, 0), (run.BuffBotStops, run.BuffBotFailures)); // not a failed stop
        Assert.Null(run.StopName);
    }

    [Fact]
    public void With_every_line_at_45_minutes_or_more_the_stop_is_not_due()
    {
        var w = AtHome(output);
        foreach (var line in P.Lines)
        {
            Enchant(w, line);
        }

        var home = new Home(w);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff"], home.Order);
        Assert.DoesNotContain(w.Lines, l => l.Contains("station buff-bot starts", StringComparison.Ordinal));
        var said = Assert.Single(BotLines(w));
        Assert.Matches(@"^buff bot: not due: every line of 'all' has at least 2700 s left \(the least 3[45]\d\d\)$", said);
        Assert.Equal((0, 0), (run.BuffBotStops, run.BuffBotFailures));
    }

    [Fact]
    public void In_the_field_a_line_of_the_bot_about_to_lapse_asks_one_forced_trip_home_and_no_second_one()
    {
        // Live 2026-11-11 18:42 UTC, the Cave: no supply trip came for an hour, the bot's lines lapsed in the field, and she died on her own level IV ten minutes later.
        var w = AtHome(output);
        w.Level(9);
        w.Quests = new QuestTimers("Bot"); // M6 audit (the owner's decision of 2026-11-19): the heirloom errand's band is the Redoubt rung's 5 to 9 now; recorded done, so the trip asked is the bot's alone
        w.Quests.Complete(QuestCatalog.Get("worcer-heirlooms"), DateTimeOffset.UnixEpoch, QuestTimers.HowReply);
        var home = new Home(w) { BotSeconds = 600 };
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));
        w.Run(run, _ => false, 1200, _ => AnswerWieldsAndModes(w)); // Five minutes into a ten-minute buff, past the old seven-minute cutoff.
        Assert.Equal(0, run.BuffBotTrips);
        Assert.DoesNotContain(home.Order, o => o == "logistics");

        w.Run(run, _ => w.Factory.Made.Count(m => m.Kind == StationKinds.DenFight) >= 2, 6000, _ => AnswerWieldsAndModes(w));

        Assert.Equal(1, run.BuffBotTrips);
        Assert.Equal(["buff-bot", "buff", "logistics"], home.Order);
        var trip = Assert.Single(w.Factory.Made, m => m.Kind == StationKinds.Logistics);
        Assert.Equal(JourneyPlans.TripForced, trip.Arguments[JourneyPlans.TripArgument]); // the station's own counters know nothing of the bot
        Assert.Contains(w.Lines, l => l.Contains("buff bot: a trip home is due: a line of 'all' has ", StringComparison.Ordinal) && l.Contains(" s left (under 120)", StringComparison.Ordinal) && l.Contains("(m6-buffbot-trip)", StringComparison.Ordinal));
        Assert.Contains(w.Lines, l => l.Contains("the buff bot's trip: its lines are about to lapse (m6-buffbot-trip)", StringComparison.Ordinal));
        Assert.Null(run.StopName);

        // The scripted trip renewed nothing (as a bot that is not there): the rule is not armed again, so the second fight asks no second trip.
        w.Run(run, _ => false, 400, _ => AnswerWieldsAndModes(w));
        Assert.Equal(1, run.BuffBotTrips);
        Assert.Single(w.Factory.Made, m => m.Kind == StationKinds.Logistics);
    }

    private static void Hit(ApWorld w) =>
        w.Trip.Vendor.H.R.Bus.Publish(new CombatEvent(CombatEventKind.DefenseHit, "Male Tusker", 4, 5, 0.1, false, 4, false, 0, "Male Tusker grazes your lower arm for 5 points of bludgeoning damage!"));

    [Theory]
    [InlineData("none", false)]
    [InlineData("45", false)]
    [InlineData("10", false)]
    [InlineData("45", true)]
    public void With_no_lull_the_bots_trip_waits_and_with_under_one_minute_left_she_leaves_by_the_urgent_recall(string tripWait, bool queuedSale)
    {
        // Live 2026-11-12 11:01 to 11:09 UTC, the Cave: the bot's trip was due and waited for the lull for seven and a half minutes (258 kills an hour, never a pause); the bot's lines lapsed in the field and she died 24 s later.
        var w = AtHome(output);
        w.Spells = new Dictionary<uint, SpellInfo> { [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 0 } };
        w.Trip.Vendor.State.Self.Spellbook.Learn(RecallHome.LifestoneRecallSpell);
        w.Level(9); // under the ladder's first quest errand (level 10): the trip asked is the bot's alone
        var home = new Home(w) { BotSeconds = 600 };
        var settings = AutopilotSettingsFile.Parse($"[Settings]{Environment.NewLine}trip_wait_seconds = {tripWait}\n[Grounds]\nholtburg-outskirts = auto\n").Settings;
        w.Prime += c => c.Facts.LifestoneTied = true;
        var run = w.Autopilot(LevelUp with { GroundRules = AutopilotGroundRules.Of("Autopilot-Test.ini", settings) });
        var arrows = new List<AutopilotTransition>();
        run.StateChanged = arrows.Add;
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));
        if (queuedSale)
        {
            // Leave two free slots so the sale waits for the bot, as a scroll would.
            var free = Lifestone.Client.Session.Quartermaster.PackView.MainPackFree(w.Trip.Vendor.State);
            for (var i = 0; i < free - 2; i++)
            {
                w.Trip.Own("Loot " + i, 9000 + (uint)i, VendorRig.MiscType, 10);
            }
        }

        var next = 0.0;
        var waitedAt = double.NaN;
        var saleWaiting = false;
        w.Run(
            run,
            _ => arrows.Any(t => t.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal)),
            12000,
            _ =>
            {
                AnswerWieldsAndModes(w);
                if (run.State == AutopilotState.Fight && w.Now >= next)
                {
                    next = w.Now + 3;
                    Hit(w); // an attacker on her every 3 s: no lull ever comes
                }

                saleWaiting |= run.TripNow is { Hold: TripHold.Lull, Verdict.Cause: LogisticsCause.Slots };
                if (double.IsNaN(waitedAt) && w.Lines.Any(l => l.StartsWith("autopilot fight: the trip waits for the lull: the buff bot's trip", StringComparison.Ordinal)))
                {
                    waitedAt = w.Now;
                }
            });

        // The trip waited once for a lull before the urgent recall.
        var wait = Assert.Single(w.Lines, l => l.StartsWith("autopilot fight: the trip waits for the lull: the buff bot's trip", StringComparison.Ordinal));
        Assert.DoesNotContain("trip_wait_seconds", wait, StringComparison.Ordinal);
        Assert.Equal(queuedSale, saleWaiting);
        var urgent = Assert.Single(w.Lines, l => l.StartsWith("autopilot fight: urgent-trip: the buff bot's lines lapse in ", StringComparison.Ordinal));
        Assert.Contains(" s (under 60) and no lull came (m6-buffbot-trip-urgent)", urgent, StringComparison.Ordinal);
        Assert.Contains("Lifestone Recall is payable", urgent, StringComparison.Ordinal);
        Assert.InRange(w.Now - waitedAt, 59, 61); // One minute between the two deadlines, within a frame of each check.
        Assert.Contains(arrows, a => a.From == AutopilotState.Fight && a.To == AutopilotState.Travel && a.Why.StartsWith("urgent-trip: ", StringComparison.Ordinal));
        Assert.Equal(1, run.BuffBotTrips);
        Assert.DoesNotContain(w.Lines, l => l.Contains("buff refresh: leave asked", StringComparison.Ordinal)); // no leave refresh: the bot's stop at home renews the hour

        // From home the trip runs, forced, and stops at the bot there.
        w.Run(run, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.Logistics), 6000, _ => AnswerWieldsAndModes(w));
        Assert.Equal(JourneyPlans.TripForced, w.Factory.Made.Last(m => m.Kind == StationKinds.Logistics).Arguments[JourneyPlans.TripArgument]);
        Assert.Null(run.StopName);
    }

    [Fact]
    public void A_run_the_bot_never_buffed_asks_no_trip_for_it()
    {
        // The stop failed at home (a bot that is not there): her own pass runs, and no fight ever reads the bot's lines fresh, so the rule is never armed.
        var w = AtHome(output);
        w.Level(9);
        var home = new Home(w, botFailure: MissingTwo);
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        w.Run(run, _ => false, 400, _ => AnswerWieldsAndModes(w));

        Assert.Equal(0, run.BuffBotTrips);
        Assert.DoesNotContain(home.Order, o => o == "logistics");
    }

    [Fact]
    public void With_the_bots_lines_fresh_the_fight_asks_no_trip_for_the_bot()
    {
        var w = AtHome(output);
        var home = new Home(w);
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        w.Run(run, _ => false, 400, _ => AnswerWieldsAndModes(w)); // 100 s of the fight

        Assert.Equal(0, run.BuffBotTrips);
        Assert.DoesNotContain(home.Order, o => o == "logistics");
        Assert.DoesNotContain(w.Lines, l => l.Contains("buff bot: a trip home is due", StringComparison.Ordinal));
    }

    [Fact]
    public void With_one_line_under_45_minutes_the_stop_is_due_though_every_line_is_up()
    {
        var w = AtHome(output);
        foreach (var line in P.Lines)
        {
            Enchant(w, line, line.Line == "Mana Renewal Self" ? 2600 : 3600);
        }

        var home = new Home(w);
        var run = w.Autopilot(LevelUp);

        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.Contains(w.Lines, l => System.Text.RegularExpressions.Regex.IsMatch(l, $@"-> buff \(cycle 1\): home: the buff bot first: {N} of {N} lines of 'all' are up, the least 2[45]\d\d s left \(under 2700\)$"));
        Assert.Equal((1, 0), (run.BuffBotStops, run.BuffBotFailures));
    }

    // ------------------------------------------------------------------------------------------------ the word: 'all' unless the option names another (the owner, 2026-11-12)

    private static AutopilotOptions LevelUpTusker => LevelUp with { BuffBotProfile = BuffBotWire.Tusker };

    private static string[] WordLines(ApWorld w) => [.. w.Lines.Where(l => l.Contains("bot word: ", StringComparison.Ordinal))];

    [Fact]
    public void The_word_is_all_by_default_the_option_names_another_and_a_word_the_bot_does_not_know_is_an_error()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));

        Assert.Same(BuffBotWire.All, new AutopilotOptions().BuffBotProfile);
        Assert.Equal("all", Parse().BuffBotProfile.Key);
        Assert.Same(BuffBotWire.All, Parse("--autopilot-buff-bot-word=all").BuffBotProfile);
        Assert.Same(BuffBotWire.Sword, Parse("--autopilot-buff-bot-word=sword").BuffBotProfile);
        Assert.Same(BuffBotWire.Sword, Parse("--autopilot-buff-bot-word=melee").BuffBotProfile);
        Assert.Same(BuffBotWire.Tusker, Parse("--autopilot-buff-bot-word=tusker").BuffBotProfile); // the profile of before, still accepted
        Assert.Same(BuffBotWire.Tusker, Parse("--autopilot-buff-bot-word=Tuskers").BuffBotProfile); // any word the bot knows, as the bot hears it
        Assert.Empty(Parse("--autopilot-buff-bot-word=tusker").Errors);
        Assert.Same(BuffBotWire.All, Parse("--autopilot-buff-bot-word=tusker", "--autopilot-buff-bot-word=all").BuffBotProfile); // the last one wins
        Assert.True(Parse("--autopilot-buff-bot-word=tusker").BuffBot); // the word and the switch are apart

        var bad = Parse("--autopilot-buff-bot-word=olthoi");
        Assert.Equal("--autopilot-buff-bot-word: 'olthoi' is not a word the buff bot knows (tusker, tuskers, all, wasp, wasps, phyntos, sword, melee)", Assert.Single(bad.Errors));
        Assert.Same(BuffBotWire.All, bad.BuffBotProfile); // the default stands
        Assert.Single(Parse("--autopilot-buff-bot-word").Errors); // no word is no word
        Assert.Same(BuffBotWire.Tusker, Parse("--autopilot-buff-bot-word=tusker", "--autopilot-buff-bot-word=olthoi").BuffBotProfile); // a bad value changes nothing

        // The logged options: nothing for the default (every earlier line is unchanged), the word when it is another.
        Assert.DoesNotContain("buff_bot_word", new AutopilotOptions().ToString(), StringComparison.Ordinal);
        Assert.EndsWith(" job=level-up buff_bot_word=tusker", (LevelUpTusker with { LadderQuests = true }).ToString(), StringComparison.Ordinal); // the rig's own switch (no quest station) left out of the logged line

        // The catalog: registered with the autopilot's options, and in the help.
        var option = Assert.Single(OptionCatalog.Autopilot().Options, o => o.Name == "--autopilot-buff-bot-word");
        Assert.Contains("default all", option.Help, StringComparison.Ordinal);
        Assert.Contains("tusker", option.Help, StringComparison.Ordinal);
        Assert.Contains("sword", option.Help, StringComparison.Ordinal);
        Assert.Contains("--autopilot-buff-bot-word", OptionCatalog.HelpText(), StringComparison.Ordinal);
        Assert.True(OptionCatalog.Registry.IsKnown("--autopilot-buff-bot-word"));
    }

    private static JourneyFacts FactsOf(ApWorld w, AutopilotOptions options)
    {
        JourneyContext? made = null;
        w.Prime = c => made = c;
        _ = w.Autopilot(options);
        return made!.Facts;
    }

    [Fact]
    public void The_runs_facts_and_its_cover_are_the_round_of_the_characters_file_and_the_swordsmans_is_the_sword_round()
    {
        Assert.Same(BuffBotWire.All, FactsOf(AtHome(output), LevelUp with { CharacterPolicy = Policies.Climber() }).BuffBotProfile);
        Assert.Same(BuffBotWire.Sword, FactsOf(AtHome(output), LevelUp with { CharacterPolicy = Policies.Swordsman() }).BuffBotProfile);
        Assert.Same(BuffBotWire.Tusker, FactsOf(AtHome(output), LevelUpTusker with { CharacterPolicy = Policies.Swordsman() }).BuffBotProfile); // the command line's word over his

        foreach (var (policy, round) in new[] { (Policies.Of("plays_as = climber", "buff_bot_word = tusker"), BuffBotWire.Tusker), (Policies.Swordsman(), BuffBotWire.Sword) })
        {
            var w = AtHome(output);
            _ = new Home(w) { Casts = round };
            var cover = BuffBotCover.For(w.Trip.Vendor.State);
            w.Run(w.Autopilot(LevelUp with { CharacterPolicy = policy }), _ => cover.IsSet, 6000, _ => AnswerWieldsAndModes(w));
            Assert.Equal((true, round), (cover.On, cover.Covering));
        }
    }

    [Fact]
    public void The_runs_facts_carry_the_options_profile_and_one_line_says_the_word()
    {
        Assert.Same(BuffBotWire.All, FactsOf(AtHome(output), LevelUp).BuffBotProfile); // what the trip's stop, the death's and the station with no word of its own read
        Assert.Same(BuffBotWire.Tusker, FactsOf(AtHome(output), LevelUpTusker).BuffBotProfile);

        // The headless journey before the level up job (the Pathwarden chest's stop at the bot) reads the same option from its command line.
        Assert.Same(BuffBotWire.All, HeadlessJourneyScenario.BotProfileOf([]));
        Assert.Same(BuffBotWire.Tusker, HeadlessJourneyScenario.BotProfileOf(["--autopilot-buff-bot-word=tusker"]));
        Assert.Same(BuffBotWire.All, HeadlessJourneyScenario.BotProfileOf(["--autopilot-buff-bot-word=olthoi"])); // the option's own error is the host's to report; the default stands

        var w = AtHome(output);
        _ = new Home(w);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, w.Autopilot(LevelUp)));
        Assert.EndsWith("bot word: 'all' (28 lines, for every ground; --autopilot-buff-bot-word, the default): the stop is due and done by these lines, the trip home is called by the least of them, and the cover is these lines", Assert.Single(WordLines(w)), StringComparison.Ordinal);

        var t = AtHome(output);
        _ = new Home(t) { Casts = BuffBotWire.Tusker };
        Assert.Equal(ScenarioStatus.Running, ToTheFight(t, t.Autopilot(LevelUpTusker)));
        Assert.Contains("bot word: 'tusker' (19 lines, for the tuskers; --autopilot-buff-bot-word): ", Assert.Single(WordLines(t)), StringComparison.Ordinal);

        var off = AtHome(output);
        _ = new Home(off);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(off, off.Autopilot(LevelUp with { BuffBot = false })));
        Assert.Empty(WordLines(off)); // the option off: no word is told, none is said
    }

    [Theory]
    [InlineData("Qwinnie", false, true)]
    [InlineData("Qwinnie", true, true)]
    [InlineData("Dora", false, false)]
    public void Qwinnie_needs_the_extra_lines_even_when_only_Lockpick_is_missing(string name, bool previousRound, bool needStop)
    {
        var w = AtHome(output);
        w.Trip.Vendor.State.Self.Name = name;
        var round = BuffBotWire.ForRecipient(BuffBotWire.All, name);
        var held = previousRound ? round.Lines.Where(line => line.SpellId != 2270).ToArray() : BuffBotWire.All.Lines;
        foreach (var line in held)
        {
            Enchant(w, line);
        }

        var home = new Home(w) { Casts = round };
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));
        Assert.Equal(needStop ? 1 : 0, run.BuffBotStops);
        Assert.Equal(0, run.BuffBotFailures);
        Assert.Equal(needStop, home.Order.Contains("buff-bot"));
        if (needStop)
        {
            Assert.Contains(w.Lines, l => l.Contains($"{held.Count} of {round.Lines.Count} lines of 'all' are up", StringComparison.Ordinal));
            Assert.Contains(w.Trip.Vendor.State.Self.Qualities.ActiveEnchantments, e => e.SpellId == 2270);
            Assert.Contains(w.Trip.Vendor.State.Self.Qualities.ActiveEnchantments, e => e.SpellId == 3512);
            Assert.Contains(w.Trip.Vendor.State.Self.Qualities.ActiveEnchantments, e => e.SpellId == 2232);
        }
    }

    [Fact]
    public void With_the_tuskers_lines_alone_on_her_the_stop_is_due_by_all_and_not_due_by_tusker()
    {
        // The stop is "done" only when every line of the chosen profile is up: the nineteen of the tuskers' profile, fresh, are 19 of 28 by the default word.
        var w = AtHome(output);
        foreach (var line in BuffBotWire.Tusker.Lines)
        {
            Enchant(w, line);
        }

        var home = new Home(w);
        var run = w.Autopilot(LevelUp);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));
        Assert.Equal(["buff-bot", "buff"], home.Order);
        Assert.Contains(w.Lines, l => l.Contains("-> buff (cycle 1): home: the buff bot first: 19 of 28 lines of 'all' are up, the least 0 s left (under 2700)", StringComparison.Ordinal));
        Assert.Equal((1, 0), (run.BuffBotStops, run.BuffBotFailures));

        // The same lines under the option's tusker: every line of that profile has its hour, and no stop is made.
        var t = AtHome(output);
        foreach (var line in BuffBotWire.Tusker.Lines)
        {
            Enchant(t, line);
        }

        var before = new Home(t) { Casts = BuffBotWire.Tusker };
        var alone = t.Autopilot(LevelUpTusker);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(t, alone));
        Assert.Equal(["buff"], before.Order);
        Assert.Matches(@"^buff bot: not due: every line of 'tusker' has at least 2700 s left \(the least 3[45]\d\d\)$", Assert.Single(BotLines(t)));
        Assert.Equal((0, 0), (alone.BuffBotStops, alone.BuffBotFailures));
    }

    [Fact]
    public void The_cover_is_the_lines_of_the_word_all_by_default_and_the_tuskers_by_the_option()
    {
        var w = AtHome(output);
        _ = new Home(w);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, w.Autopilot(LevelUp)));
        var cover = BuffBotCover.For(w.Trip.Vendor.State);
        Assert.Same(BuffBotWire.All, cover.Covering);
        Assert.True(BuffBotCover.Covers(cover.Covering!, "Piercing Protection Self"));
        Assert.Contains("she buys, keeps and reads no Self scroll of the 28 lines of 'all'", Assert.Single(CoverLines(w)), StringComparison.Ordinal);

        var t = AtHome(output);
        _ = new Home(t) { Casts = BuffBotWire.Tusker };
        Assert.Equal(ScenarioStatus.Running, ToTheFight(t, t.Autopilot(LevelUpTusker)));
        var tusker = BuffBotCover.For(t.Trip.Vendor.State);
        Assert.Same(BuffBotWire.Tusker, tusker.Covering);
        Assert.False(BuffBotCover.Covers(tusker.Covering!, "Piercing Protection Self")); // not a line of the tuskers' profile: hers to keep, if she ever holds one
        Assert.True(BuffBotCover.Covers(tusker.Covering!, "Bludgeon Protection Self"));
        Assert.Contains("she buys, keeps and reads no Self scroll of the 19 lines of 'tusker'", Assert.Single(CoverLines(t)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, 1)] // 'all': a line of it alone is about to lapse: the trip is asked
    [InlineData(false, 0)] // 'tusker': that line is no line of the profile: its own nineteen have their hour, and no trip is asked
    public void In_the_field_the_trip_home_keys_on_the_least_line_of_the_chosen_profile(bool all, int trips)
    {
        // The bot casts every line of 'all'; the tuskers' nineteen last their hour, the nine extra lines last only ten minutes.
        var w = AtHome(output);
        w.Level(9); // under the ladder's first quest errand (level 10): a trip asked is the bot's alone
        var home = new Home(w) { Casts = BuffBotWire.All, SecondsOf = l => BuffBotWire.Tusker.Lines.Contains(l) ? 3600 : 600 };
        var run = w.Autopilot(all ? LevelUp : LevelUpTusker);
        Assert.Equal(ScenarioStatus.Running, ToTheFight(w, run));

        w.Run(run, _ => run.BuffBotTrips > 0, 2160, _ => AnswerWieldsAndModes(w)); // nine minutes of the fight

        Assert.Equal(trips, run.BuffBotTrips);
        Assert.Equal(trips, w.Lines.Count(l => l.Contains("buff bot: a trip home is due: a line of 'all' has ", StringComparison.Ordinal) && l.Contains(" s left (under 120)", StringComparison.Ordinal)));
        Assert.DoesNotContain(w.Lines, l => l.Contains("buff bot: a trip home is due: a line of 'tusker'", StringComparison.Ordinal));
    }

    // ------------------------------------------------------------------------------------------------ the option and the [ladder] line

    [Fact]
    public void The_option_is_on_by_default_parses_on_and_off_and_names_a_bad_value()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));

        Assert.True(new AutopilotOptions().BuffBot);
        Assert.True(Parse().BuffBot);
        Assert.True(Parse("--autopilot-buff-bot").BuffBot);
        Assert.True(Parse("--autopilot-buff-bot=on").BuffBot);
        Assert.False(Parse("--autopilot-buff-bot=off").BuffBot);
        Assert.Empty(Parse("--autopilot-buff-bot=off").Errors);
        Assert.True(Parse("--autopilot-buff-bot=off", "--autopilot-buff-bot=on").BuffBot); // the last one wins, as every switch

        var bad = Parse("--autopilot-buff-bot=maybe");
        Assert.Equal("--autopilot-buff-bot: 'maybe' is not on or off", Assert.Single(bad.Errors));
        Assert.True(bad.BuffBot); // the default stands
        Assert.False(Parse("--autopilot-buff-bot=off", "--autopilot-buff-bot=maybe").BuffBot); // a bad value changes nothing

        // The logged options: nothing when on (every earlier run's line is unchanged), buff_bot=off when off, after the job.
        Assert.DoesNotContain("buff_bot", new AutopilotOptions().ToString(), StringComparison.Ordinal);
        Assert.EndsWith(" test_death=off buff_bot=off", new AutopilotOptions { BuffBot = false }.ToString(), StringComparison.Ordinal);
        Assert.EndsWith(" job=level-up buff_bot=off", new AutopilotOptions { Job = AutopilotJob.LevelUp, BuffBot = false }.ToString(), StringComparison.Ordinal);
        Assert.EndsWith(" job=level-up", new AutopilotOptions { Job = AutopilotJob.LevelUp }.ToString(), StringComparison.Ordinal);

        // The catalog: registered with the autopilot's options, a switch, and in the help.
        var option = Assert.Single(OptionCatalog.Autopilot().Options, o => o.Name == "--autopilot-buff-bot");
        Assert.Contains("default on", option.Help, StringComparison.Ordinal);
        Assert.Contains("D124-D127", option.Help, StringComparison.Ordinal);
        Assert.Contains("--autopilot-buff-bot", OptionCatalog.HelpText(), StringComparison.Ordinal);
        Assert.True(OptionCatalog.Registry.IsKnown("--autopilot-buff-bot"));
    }

    [Theory]
    [InlineData(true, "on")]
    [InlineData(false, "off")]
    public void Over_the_scripted_ACE_every_ladder_line_of_a_run_ends_with_the_options_buffbot_field(bool on, string field)
    {
        // A level-3 climber on the den is at a quest rung: the run stops at its first cycle's start, with its cycle and done lines written (LadderLineTests).
        var w = new ApWorld(Den, output, atHome: false);
        w.Level(3);
        var run = w.Autopilot(new AutopilotOptions { SelfBuffCutover = SelfBuffCutover.Off, Job = AutopilotJob.LevelUp, BuffBot = on, LadderQuests = false }); // This rig has no quest station.
        Assert.Equal(ScenarioStatus.Failed, w.Run(run));

        var ladder = run.Lines.Where(l => l.StartsWith(LadderLine.Prefix, StringComparison.Ordinal)).ToArray();
        Assert.Equal(["cycle", "done"], ladder.Select(l => Field(l, "at")));
        Assert.All(ladder, l => Assert.Equal(field, Field(l, "buffbot")));
        Assert.All(ladder, l => Assert.EndsWith(" buffbot=" + field, l, StringComparison.Ordinal)); // the last field: this stop has no reason=
        Assert.Equal("buffbot", LadderLine.FieldNames[^1]);
        Assert.Empty(BotLines(w)); // away from home the stop is never asked: no line either way
    }
}
