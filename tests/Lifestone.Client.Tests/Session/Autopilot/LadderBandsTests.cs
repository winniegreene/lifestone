using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 14 (D135, the owner, 2026-11-13: the optimal climb's bands for a fresh climber, the island from level 10, reversing the hold until 16 of 2026-11-06): the rung the ladder gives a fresh climber at the study's band edges
/// (10, 15, 25, 42, 59, 60), with the buff bot's lines up and with them down, and the move-on ahead of the band (<see cref="RungOwner.Ahead"/>). Proved: with the bot's lines up she is on the Burrow at 10, the Lodge at 15, the
/// Abode at 25, the Quarters at 42 and 59 and the Holding at 60 (M6 holding at 60, the owner's decision of 2026-11-20: from the level its entry portal admits; 65 by D135 before); with them down and nothing of her own up she is held back through every gate
/// to the outskirts, by name; her own lines at what she casts without the bot open the gates to the Quarters but never the Holding's, which asks the bot's level VII. The move-on: the rung after the band's is taken before its band
/// only when its portals admit her, its gate reads open and she is at least the plan's climber of its first level; one rung, never two; a run on it stays while that holds and leaves it when its gate shuts at the way out; the
/// fight's read, the host's named rung and a corpse run follow it; and with no plan read, or a shut gate, or a portal that refuses, the band decides. M6 barracks and armory (the owner's decision, 2026-11-21): the Abode 25-39, the
/// Barracks from 40 and the Armory from 50, each from the level its entry portal admits, so neither is taken ahead of its band; the Armory's gate asks Armor Self and the protection at VI, which her own bought VI meets without the bot
/// and her own V does not.
/// </summary>
public sealed class LadderBandsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static Ladder L => LadderLoader.WarMage;

    private static readonly string[] Own = ["Impenetrability", "Bludgeon Bane"]; // the armour lines a player cannot cast on another (D127): hers

    private static bool Bot(string line) => BuffBotWire.LineNamed(line) is not null;

    /// <summary>A climber with Item Enchantment trained and War Magic specialised at <paramref name="war"/> base (Focus and Self at the creation's 100: (100 + 100) / 4 = 50, InitLevel 10, the rest ranks).</summary>
    private static PlayerQualities Climber(uint war = 60)
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, (ushort)(war - 60), 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    /// <summary>A fresh climber's book: her own two armour lines at III; every other line of the gates stands by the bot's spell or not at all.</summary>
    private static bool FreshBook(string line, int level) => Own.Contains(line) && level <= 3;

    private static string? BotStands(string line, int level) => Bot(line) && level <= 7 ? "stands by the buff bot's spell (level VII)" : null;

    /// <summary>The bot's lines up (level VII) and her own armour lines up at III.</summary>
    private static RungBuffRead BotUp { get; } = new(line => Bot(line) ? 7 : Own.Contains(line) ? 3 : 0, _ => 4);

    /// <summary>The bot's lines lapsed and nothing of her own cast but the armour lines.</summary>
    private static RungBuffRead BotDown { get; } = new(line => Own.Contains(line) ? 3 : 0, _ => 4);

    private static RungAsk Ask(int level, RungBuffRead buffs, uint war = 60, string? run = null, bool leaving = false, Func<int, uint?>? plan = null, bool bot = true) =>
        new(level, null, Climber(war), bot ? FreshBook : static (_, l) => l <= 6, buffs) { StandsByAnother = bot ? BotStands : null, RunGround = run, Leaving = leaving, PlanWar = plan };

    [Theory]
    [InlineData("never")]
    [InlineData("command")]
    [InlineData("15-19")]
    public void An_early_move_respects_the_characters_enabled_grounds(string word)
    {
        var settings = AutopilotSettingsFile.Sprint();
        if (word == "15-19")
        {
            settings.SetRange("tusker-lodge", 15, 19);
        }
        else
        {
            settings.SetWord("tusker-lodge", word == "never" ? AutopilotGroundUse.Never : AutopilotGroundUse.Command);
        }

        var ask = Ask(10, BotUp, 200, plan: Plan(139)) with { Grounds = AutopilotGroundRules.Of("test.ini", settings) };
        Assert.Equal("tusker-retreat", RungOwner.Decide(L, ask).Ground?.Key);
    }

    [Theory]
    [InlineData(150, "tusker-cave")]
    [InlineData(200, "tusker-abode")]
    public void Solo_departure_evaluates_actual_magic_defence_and_the_open_approach(uint skill, string expected)
    {
        var ask = Ask(25, BotUp, skill, run: "tusker-abode", leaving: true, bot: false) with
        {
            Solo = true,
            Grounds = AutopilotGroundRules.Of("test.ini", AutopilotSettingsFile.Sprint()),
            Approach = ground => new(true, ground, "clear", null, []),
        };
        var choice = RungOwner.Decide(L, ask);
        Assert.Equal(expected, choice.Decision.Rung?.GroundKey);
    }

    [Theory]
    [InlineData(8, 110, 139, 0, "outskirts")] // neither island route is open
    [InlineData(10, 110, 139, 0, "lodge")]
    [InlineData(10, 110, 139, 1380, "lodge")] // Seven minutes left for travel.
    [InlineData(10, 110, 139, 1381, "burrow")] // Keep hunting here until the two-minute recall window.
    [InlineData(10, 110, 139, 1600, "burrow")] // too little time to travel
    [InlineData(10, 90, 139, 0, "burrow")] // even the buffed skill is short
    [InlineData(15, 140, 164, 0, "cave")]
    [InlineData(17, 148, 164, 0, "cave")] // one-window.log, 2026-12-19 13:48 UTC, moving on after a failed bot visit
    [InlineData(20, 164, 187, 0, "cave")] // 204 against 171 is under 80%
    [InlineData(20, 180, 187, 0, "abode")]
    public void Active_bot_spells_allow_an_early_move_only_with_a_route_and_reliable_hits(int level, uint war, uint planned, double now, string expected)
    {
        var settings = AutopilotSettingsFile.Sprint();
        var ask = Ask(level, BotUp, war, plan: Plan(planned)) with { Now = now, Grounds = AutopilotGroundRules.Of("test.ini", settings) };
        var q = ask.Qualities;
        const uint additive = EnchantmentRules.BeneficialKind | EnchantmentRules.Additive | 0x1000 | SkillRules.SkillKind;
        var mastery = new EnchantmentDesc(2322, 1, 50, 0, 300, 0, 1800, 1, 0, 0, 0, additive, MageTemplate.WarMagic, 40f, 0, EnchantmentBucket.Additive);
        q.Enchantments = [mastery];
        Assert.Equal(L.RungFor(level).Key, RungOwner.Decide(L, ask).Decision.Rung?.Key);
        q.Enchantments = [mastery, new EnchantmentDesc(2052, 1, 51, 0, 300, 0, 1800, 1, 0, 0, 0, 0, 0, 0, 0, EnchantmentBucket.Additive),
            new EnchantmentDesc(2152, 1, 52, 0, 300, 0, 1800, 1, 0, 0, 0, 0, 0, 0, 0, EnchantmentBucket.Additive)];
        var choice = RungOwner.Decide(L, ask);
        Assert.Equal(expected, choice.Decision.Rung?.Key);
        // The Female Tusk can still be due after Burrow's 10–14 hunting window.
        if (level >= 15)
        {
            Assert.Equal(expected, RungOwner.Decide(L, ask with { TrophyDue = key => key == "tusk-female" }).Decision.Rung?.Key);
        }

        if (expected != L.RungFor(level).Key)
        {
            Assert.Equal(L.RungFor(level).Key, RungOwner.Decide(L, ask with { Solo = true }).Decision.Rung?.Key);
            var handover = ask with { Buffs = null, NamedRung = expected };
            Assert.Equal(choice.Ground?.Key, RungOwner.Decide(L, handover).Ground?.Key);
            // A failed visit cancels the early move. A stale request for the
            // higher ground cannot admit her. The real stop names her own band.
            Assert.NotEqual(expected, RungOwner.Decide(L, handover with { Solo = true }).Decision.Rung?.Key);
            var fallback = L.RungFor(level).Key;
            Assert.Equal(fallback, RungOwner.Decide(L, handover with { Solo = true, NamedRung = fallback }).Decision.Rung?.Key);
            Assert.Equal(L.RungFor(level).Key, RungOwner.Decide(L, ask with { Buffs = BotDown, RunGround = L.RungFor(level).GroundKey, MidRun = true }).Decision.Rung?.Key);
        }
    }

    [Theory]
    [InlineData(10, "burrow")] // by the Refuge's walk: the Town Network admits her from 10
    [InlineData(15, "lodge")] // the Facility Hub's tusker portals from 15
    [InlineData(25, "abode")] // on Flame Bolt V under the bot's lines
    [InlineData(39, "abode")]
    [InlineData(40, "barracks")] // M6 barracks and armory (the owner's decision, 2026-11-21): the Barracks' entry admits her from 40
    [InlineData(49, "barracks")] // the Armory's entry admits her from 50
    [InlineData(50, "armory")] // its gate asks Armor Self and the protection at VI: the bot's VII stands in
    [InlineData(126, "armory")]
    public void With_the_bots_lines_up_a_fresh_climber_is_on_the_studys_rung(int level, string rung)
    {
        var choice = RungOwner.Decide(L, Ask(level, BotUp, plan: static l => 5000u)); // a plan she is never ahead of: the band decides

        Assert.Equal(rung, choice.Decision.Rung?.Key);
        Assert.Equal(LadderStepKind.Hunt, choice.Decision.Kind);
        Assert.Equal(level, choice.HeldLevel);
        Assert.Equal(L.Rungs.Single(r => r.Key == rung).GroundKey, choice.Ground?.Key);
        Assert.DoesNotContain(choice.Gates, g => !g.Open && !g.Ahead);
    }

    [Theory]
    [InlineData(10, "burrow")]
    [InlineData(15, "lodge")]
    [InlineData(25, "abode")]
    [InlineData(40, "barracks")]
    [InlineData(49, "barracks")]
    [InlineData(50, "armory")]
    public void With_the_bots_lines_down_and_nothing_of_her_own_up_she_is_held_back_through_every_gate(int level, string band)
    {
        var choice = RungOwner.Decide(L, Ask(level, BotDown));

        Assert.Equal("outskirts", choice.Decision.Rung?.Key);
        Assert.Equal(9, choice.HeldLevel);
        Assert.Equal("gate-held:" + band, choice.Reason); // the first gate that shut is her band's
        Assert.Contains(choice.Gates, g => g.Gate.Rung == band && g.Conditions.Any(c => c is { Name: "Armor Self up", Met: false }));
    }

    [Theory]
    [InlineData(10, 3, "outskirts", 9, "gate-held:burrow")] // her own Armor Self III: the Burrow asks IV (the hold of 2026-11-06, without the bot)
    [InlineData(40, 5, "barracks", 40, "band")] // M6 barracks and armory: her own V meets the Abode's lines on the Barracks
    [InlineData(50, 5, "barracks", 49, "gate-held:armory")] // her own V holds her on the Barracks: the Armory asks VI
    [InlineData(50, 6, "armory", 50, "band")] // her own VI (a level the scriveners sell) opens the Armory with no bot
    public void Without_the_bot_her_own_lines_at_what_she_casts_open_the_gates_the_Armorys_at_VI(int level, int own, string rung, int held, string reason)
    {
        var buffs = new RungBuffRead(_ => own, _ => own);
        var choice = RungOwner.Decide(L, Ask(level, buffs, bot: false) with { Knows = (_, l) => l <= own });

        Assert.Equal((rung, held), (choice.Decision.Rung?.Key, choice.HeldLevel));
        Assert.Equal(reason, choice.Reason.StartsWith("gate-open:", StringComparison.Ordinal) ? "band" : choice.Reason);
    }

    // ------------------------------------------------------------------------------------------------ the move-on ahead of the band

    private static Func<int, uint?> Plan(uint at) => _ => at;

    [Fact]
    public void A_climber_ahead_of_the_plan_moves_on_before_the_band_when_the_portal_admits_her_and_the_gate_reads_open()
    {
        var ahead = RungOwner.Ahead(L, 24, Climber(war: 200), Plan(200), out var why);
        Assert.Equal("abode", ahead?.Key);
        Assert.Contains("route by-facility-hub and entry 22654 admit her", why, StringComparison.Ordinal);

        var choice = RungOwner.Decide(L, Ask(24, BotUp, war: 200, run: "tusker-cave", plan: Plan(200)));
        Assert.Equal((LadderStepKind.Moved, "rung-moved:abode", "ahead:abode", 24), (choice.Decision.Kind, choice.Decision.Stop, choice.Reason, choice.HeldLevel));
        Assert.Equal(AutopilotScenario.AheadReason, choice.Decision.Reason);
        Assert.True(choice.Opened); // a run's first check that reads this is a move-on through a gate read open, never a mismatch
        Assert.Contains(choice.Gates, g => g is { Ahead: true, Open: true } && g.Gate.Rung == "abode");

        // the fight's read takes it before the Cave's move-on level, in a lull, as a band's move-on
        var cave = L.Rungs.Single(r => r.Key == "cave");
        Assert.Equal("rung-moved:abode", RungOwner.MoveOnDue(L, cave, choice, "tusker-cave", null)?.Stop);
        Assert.Null(RungOwner.MoveOnDue(L, cave, RungOwner.Decide(L, Ask(24, BotUp, war: 199, run: "tusker-cave", plan: Plan(200))), "tusker-cave", null));
    }

    [Theory]
    [InlineData(24, 199u, "strength: her base War Magic 199 is under the plan's 200 at abode's first level 25")] // the plan's own climber: the band moves her
    [InlineData(39, 400u, "portal: no entry portal and route of tusker-barracks admit level 39")] // M6 barracks and armory: the Barracks' entry is MinLevel 40
    [InlineData(49, 400u, "portal: no entry portal and route of tusker-armory admit level 49")] // the Armory's entry is MinLevel 50
    [InlineData(9, 400u, "portal: no entry portal and route of tusker-retreat admit level 9")] // the Town Network's island portals are MinLevel 10 (M6 retreat: the burrow rung's ground is the Tusker Retreat)
    [InlineData(70, 400u, "band: armory is the last rung")]
    [InlineData(3, 400u, "band: academy-and-chest is a quest rung")]
    public void The_move_on_ahead_names_the_rule_that_stops_it(int level, uint war, string why)
    {
        Assert.Null(RungOwner.Ahead(L, level, Climber(war), Plan(200), out var read));
        Assert.Equal(why, read);
        if (L.RungFor(level).Kind == LadderRungKind.Ground)
        {
            Assert.Equal(L.RungFor(level).Key, RungOwner.Decide(L, Ask(level, BotUp, war, plan: Plan(200))).Decision.Rung?.Key); // the band decides
        }
    }

    [Fact]
    public void With_no_plan_read_no_rung_is_taken_ahead_and_the_portal_admitting_her_is_not_enough()
    {
        // M6 barracks and armory (2026-11-21): the Barracks' and the Armory's bands start at their portals' 40 and 50, so the case is the Abode's (its portal admits 20, its band starts at 25)
        Assert.Null(RungOwner.Ahead(L, 24, Climber(400), null, out var why));
        Assert.StartsWith("plan: ", why, StringComparison.Ordinal);
        Assert.Equal("cave", RungOwner.Decide(L, Ask(24, BotUp, war: 400)).Decision.Rung?.Key); // the Abode's portal admits 24, its gate is open: the band still holds her

        Assert.Equal("abode", RungOwner.Decide(L, Ask(24, BotUp, war: 400, plan: Plan(185))).Decision.Rung?.Key); // a climber over the plan of level 25 takes it at 24
        Assert.Equal("ahead:abode", RungOwner.Decide(L, Ask(24, BotUp, war: 400, plan: Plan(185))).Reason);
    }

    [Fact]
    public void A_rung_held_by_its_approach_this_session_is_not_taken_ahead_of_its_band_and_its_own_band_still_takes_it_to_the_way_out()
    {
        // Live 2026-11-14 (the move-on loop): the caster spend raised her base War Magic to the plan's 290 at 63, the cycle's check took the Holding ahead of its band (then from 65), the way out held it by its approach
        // (approach-costly), and the host's restart took it ahead again. Once held, no check takes it ahead; her band's rung stays hers. The Barracks' and the Armory's bands start at their portals' 40 and 50 (M6 barracks and
        // armory), so the rule is shown on the Abode taken ahead from the Cave's band.
        var holds = new ApproachHolds();
        Assert.Equal("abode", RungOwner.Decide(L, Ask(24, BotUp, war: 400, plan: Plan(185)) with { AheadHeld = holds.IsHeld }).Decision.Rung?.Key); // nothing held yet: ahead
        Assert.True(holds.Note("abode", "approach-costly:abode"));
        Assert.False(holds.Note("abode", "approach-costly:abode")); // noted once
        var held = RungOwner.Decide(L, Ask(24, BotUp, war: 400, plan: Plan(185)) with { AheadHeld = holds.IsHeld });
        Assert.Equal("cave", held.Decision.Rung?.Key);
        Assert.NotEqual("ahead:abode", held.Reason);

        Assert.Equal("armory", ApproachHolds.HeldRungOf("approach-costly:armory"));
        Assert.Equal("armory", ApproachHolds.HeldRungOf("approach-abandoned:armory"));
        Assert.Equal("armory", ApproachHolds.HeldRungOf("approach-held:armory"));
        Assert.Null(ApproachHolds.HeldRungOf("gate-held:armory"));
    }

    [Fact]
    public void One_rung_ahead_never_two_and_the_band_stays_the_latest_she_moves()
    {
        // at 14 the Lodge (by the Refuge, its entry MinLevel 5) and the Cave (entry 12) both admit her: only the next rung is taken
        Assert.Equal("lodge", RungOwner.Decide(L, Ask(14, BotUp, war: 400, plan: Plan(100))).Decision.Rung?.Key);
        Assert.Equal("lodge", RungOwner.Ahead(L, 14, Climber(400), Plan(100), out _)?.Key);

        // the band moves her whatever her strength: at 25 the Abode, a climber far under the plan included
        var band = RungOwner.Decide(L, Ask(25, BotUp, war: 60, plan: Plan(5000)));
        Assert.Equal(("abode", "gate-open:abode"), (band.Decision.Rung?.Key, band.Reason));
    }

    [Fact]
    public void A_shut_gate_ahead_holds_her_on_her_band_and_is_no_hold()
    {
        // at 49, her own V up and the bot's lines lapsed: the Barracks' gate is open, the Armory's (VI) shut and its portal (MinLevel 50) refuses her: she stays on the Barracks, never under it (M6 barracks and armory)
        var buffs = new RungBuffRead(_ => 5, _ => 5);
        var choice = RungOwner.Decide(L, Ask(49, buffs, war: 400, run: "tusker-barracks", plan: Plan(200), bot: false));

        Assert.Equal((LadderStepKind.Hunt, "barracks", 49), (choice.Decision.Kind, choice.Decision.Rung?.Key, choice.HeldLevel));
        Assert.Null(RungOwner.Ahead(L, 49, Climber(400), Plan(200), out var why));
        Assert.StartsWith("portal: ", why, StringComparison.Ordinal);
        Assert.False(choice.Reason.StartsWith("gate-held:", StringComparison.Ordinal), choice.Reason);
    }

    [Fact]
    public void A_run_on_the_rung_ahead_stays_and_its_way_out_reads_the_gate_again()
    {
        // the cycle's check on the Abode at 24, ahead of its band (M6 barracks and armory: the Barracks and the Armory are never ahead of their bands): her own gate was read when she left for it
        var on = RungOwner.Decide(L, Ask(24, BotUp, war: 400, run: "tusker-abode", plan: Plan(185)));
        Assert.Equal((LadderStepKind.Hunt, "abode", "ahead:abode"), (on.Decision.Kind, on.Decision.Rung?.Key, on.Reason));

        // the way out with the bot's lines up: she goes
        Assert.Equal(LadderStepKind.Hunt, RungOwner.Decide(L, Ask(24, BotUp, war: 400, run: "tusker-abode", leaving: true, plan: Plan(185))).Decision.Kind);

        // the way out with them lapsed to her own IV: the Abode's gate (V) is shut, so the run ahead is left by name
        var lapsed = RungOwner.Decide(L, Ask(24, new RungBuffRead(_ => 4, _ => 4), war: 400, run: "tusker-abode", leaving: true, plan: Plan(185), bot: false));
        Assert.Equal(LadderStepKind.Moved, lapsed.Decision.Kind);
        Assert.NotEqual("abode", lapsed.Decision.Rung?.Key);
    }

    [Fact]
    public void The_hosts_restart_takes_the_named_rung_ahead_and_a_corpse_on_it_is_reachable()
    {
        // the dial after rung-moved:abode at 24: no run, the hand-over's standing lines, the plan read
        var host = new RungAsk(24, null, Climber(200), FreshBook, null, "abode") { StandsByAnother = BotStands, PlanWar = Plan(200) };
        var named = RungOwner.Decide(L, host);
        Assert.Equal(("tusker-abode", "stop-named:abode"), (named.Ground?.Key, named.Reason));
        Assert.NotEqual("tusker-abode", RungOwner.Decide(L, host with { PlanWar = null }).Ground?.Key); // no plan read: the named rung above her band is ignored, and a host's unknown buffs open no gate

        // a corpse on the Abode at 24: its gate read open again, she may walk back to it
        var corpse = RungOwner.CorpseRun(L, Ask(24, BotUp, war: 200, plan: Plan(200)), "tusker-abode");
        Assert.Equal((true, "abode"), (corpse.Open, corpse.Rung));
        Assert.False(RungOwner.CorpseRun(L, Ask(24, BotUp, war: 199, plan: Plan(200)), "tusker-abode").Open); // the plan's climber: not hers before 25
    }

    [Fact]
    public void With_the_rung_holds_report_only_her_level_alone_decides_and_the_gates_are_still_read()
    {
        // M6 holding at 60 (the owner, 2026-11-20: the only thing that should stop her is her level): the bot's lines down shut every gate, yet at 50 she is on the Armory and at 49 on the Barracks (M6 barracks and armory); each
        // gate is still read
        var at50 = RungOwner.Decide(L, Ask(50, BotDown) with { HoldsReportOnly = true });
        Assert.Equal(("armory", 50), (at50.Decision.Rung?.Key, at50.HeldLevel));
        Assert.Contains(at50.Gates, g => g.Gate.Rung == "armory" && !g.Open);
        Assert.Equal("barracks", RungOwner.Decide(L, Ask(49, BotDown) with { HoldsReportOnly = true }).Decision.Rung?.Key);
        Assert.Equal("outskirts", RungOwner.Decide(L, Ask(50, BotDown)).Decision.Rung?.Key); // the default holds, as before
    }

    [Fact]
    public void The_rung_holds_are_report_only_under_the_files_gates_ignore_and_the_old_option_is_gone()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.False(Parse("--autopilot-job=level-up").RungHoldsReportOnly);
        Assert.False(Parse("--autopilot-job=level-up", "--autopilot-rung-holds=report").RungHoldsReportOnly); // removed: an unknown option reads nothing
        Assert.False(Lifestone.Client.Options.OptionCatalog.Registry.IsKnown("--autopilot-rung-holds"));
        static AutopilotSettingsLive Live(AutopilotGates gates)
        {
            var settings = new AutopilotSettings { Gates = gates };
            var rules = AutopilotGroundRules.Of("Autopilot-Test.ini", settings, null, Policies.Climber(), null);
            return new AutopilotSettingsLive("Autopilot-Test.ini", () => null, _ => { }, new HashSet<string>(), s => rules, rules);
        }

        Assert.True(Parse("--autopilot-job=level-up").WithSettings(Live(AutopilotGates.Ignore)).RungHoldsReportOnly);
        Assert.False(Parse("--autopilot-job=level-up").WithSettings(Live(AutopilotGates.Check)).RungHoldsReportOnly);
        Assert.False(Parse("--autopilot-job=level-up").WithSettings(null).RungHoldsReportOnly);
    }

    [RequiresDatsFact]
    public void The_runs_plan_read_is_the_projection_the_spell_levels_are_computed_on()
    {
        var table = XpTableData.Load(fixture.Dats);
        var plan = SpellPlan.PlanWarOf(table)!;

        Assert.Null(SpellPlan.PlanWarOf(null));
        foreach (var level in new[] { 10, 15, 21, 25, 42, 65 })
        {
            Assert.Equal(SpellPlan.ProjectedWarBase(table, level), plan(level));
        }

        Assert.Equal(185u, plan(25)); // the Abode's first level: 185 plus about 60 from the bot is over Flame Bolt V's 243
        Assert.Null(plan(L.TopLevel + 1));
    }

    // ------------------------------------------------------------------------------------------------ --autopilot-gate-first: the band's lower level holds no one

    [Fact]
    public void Under_gate_first_a_shut_gate_ahead_of_the_band_is_named_so_its_scrolls_are_bought_below_the_bands_lower_level()
    {
        var shut = Ask(24, BotDown, war: 400, run: "tusker-cave", plan: Plan(185)) with { MidRun = true }; // mid-run on the Cave: its own gates are not read again; level 24 is under the Abode's band (25): the portal admits her, the strength passes, the bot's lines are down
        var on = RungOwner.Decide(L, shut with { GateFirst = true });
        Assert.Equal("abode", on.AheadShut);
        Assert.Equal("cave", on.Decision.Rung?.Key); // it holds nothing: she stays on her band's rung
        Assert.DoesNotContain("gate-held", on.Reason, StringComparison.Ordinal);
        Assert.Null(RungOwner.Decide(L, shut).AheadShut); // the option off: unchanged

        var open = RungOwner.Decide(L, Ask(24, BotUp, war: 400, plan: Plan(185)) with { GateFirst = true }); // her gate passes: she moves on before the band, as with the option off
        Assert.Equal(("abode", null), (open.Decision.Rung?.Key, open.AheadShut));
    }

    [Fact]
    public void Under_gate_first_a_failed_strength_check_still_holds_her_on_the_band_and_names_no_gate()
    {
        var weak = RungOwner.Decide(L, Ask(24, BotDown, war: 199, run: "tusker-cave", plan: Plan(200)) with { MidRun = true, GateFirst = true });
        Assert.Null(weak.AheadShut);
        Assert.Equal("cave", weak.Decision.Rung?.Key);
    }
}
