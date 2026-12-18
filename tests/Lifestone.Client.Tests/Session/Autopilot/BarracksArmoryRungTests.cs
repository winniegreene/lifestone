using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 barracks and armory (the owner's decision, 2026-11-21, for the next sprint: the Tusker Barracks as soon as she is level 40, the Tusker Armory as soon as she is level 50, the owner accepting the risk; docs/session.md section 125).
/// Proved: a level-40 climber's rung is the Barracks and a level-50 climber's the Armory, with the gates met (the buff bot's lines, or her own bought VI), and held back by name with them shut; the gate lines she had live in run 6 at 40
/// (09:21:17 UTC 2026-11-20) and at 50 (13:41:36 UTC) open both; and the trophy jobs still find their grounds through the rung grounds and alternates: the Quarters' Slave Tusk, the Barracks' Guard Tusk and kill task, the Armory's tusk.
/// </summary>
public sealed class BarracksArmoryRungTests
{
    private static Ladder L => LadderLoader.WarMage;

    private static readonly string[] Own = ["Impenetrability", "Bludgeon Bane"]; // the armour lines a player cannot cast on another (D127): hers

    private static PlayerQualities Climber()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Skills[MageTemplate.ItemEnchantment] = new SkillDesc(MageTemplate.ItemEnchantment, 21, 1, 2u, 0, 0u, 0, 0);
        q.Attributes[MageTemplate.Focus] = new AttributeDesc(MageTemplate.Focus, 0, 100, 0);
        q.Attributes[MageTemplate.Self] = new AttributeDesc(MageTemplate.Self, 0, 100, 0);
        q.Skills[MageTemplate.WarMagic] = new SkillDesc(MageTemplate.WarMagic, 0, 1, 3u, 0, 10u, 0, 0);
        return q;
    }

    private static string? BotStands(string line, int level) => BuffBotWire.LineNamed(line) is not null && level <= 7 ? "stands by the buff bot's spell (level VII)" : null;

    /// <summary>The ask at a way out from home: no plan read (the band decides), the buffs as given.</summary>
    private static RungAsk Ask(int level, Func<string, int, bool> knows, RungBuffRead buffs, bool bot) =>
        new(level, null, Climber(), knows, buffs) { StandsByAnother = bot ? BotStands : null, Leaving = true, RunGround = "tusker-abode" };

    /// <summary>A fresh climber's book with the bot: her own two armour lines at III; every other gate line stands by the bot's spell.</summary>
    private static bool FreshBook(string line, int level) => Own.Contains(line) && level <= 3;

    private static RungBuffRead BotUp { get; } = new(line => BuffBotWire.LineNamed(line) is not null ? 7 : Own.Contains(line) ? 3 : 0, _ => 4);

    private static RungBuffRead BotDown { get; } = new(line => Own.Contains(line) ? 3 : 0, _ => 4);

    [Theory]
    [InlineData(40, "barracks", "tusker-barracks")]
    [InlineData(45, "barracks", "tusker-barracks")]
    [InlineData(49, "barracks", "tusker-barracks")]
    [InlineData(50, "armory", "tusker-armory")]
    [InlineData(60, "armory", "tusker-armory")]
    [InlineData(80, "armory", "tusker-armory")]
    public void With_the_gates_met_a_level_40_climbers_rung_is_the_Barracks_and_a_level_50s_the_Armory(int level, string rung, string ground)
    {
        var choice = RungOwner.Decide(L, Ask(level, FreshBook, BotUp, bot: true));

        Assert.Equal((LadderStepKind.Moved, rung, ground, level), (choice.Decision.Kind, choice.Decision.Rung?.Key, choice.Decision.Rung?.GroundKey, choice.HeldLevel));
        Assert.Equal("gate-open:" + rung, choice.Reason);
        Assert.DoesNotContain(choice.Gates, g => !g.Open);

        // the entry portal admits her from the band's first level, and a route of the travel file does (the hub's Barracks portal, from 40)
        var entry = GroundCatalog.Get(ground).Entry!;
        Assert.Equal(L.Rungs.Single(r => r.Key == rung).Band.From, entry.MinLevel);
        Assert.Equal(TravelOutcome.Admitted, TravelRoutes.Default.FirstAdmitted(ground, level, entry.MinLevel, entry.MaxLevel).Outcome);
    }

    [Theory]
    [InlineData(40, "barracks")]
    [InlineData(50, "armory")]
    public void With_the_gates_shut_she_is_held_back_by_name(int level, string band)
    {
        var choice = RungOwner.Decide(L, Ask(level, FreshBook, BotDown, bot: true));

        Assert.Equal(("outskirts", 9, "gate-held:" + band), (choice.Decision.Rung?.Key, choice.HeldLevel, choice.Reason)); // the bot's lines lapsed and nothing of her own up: through every gate
        Assert.Contains(choice.Gates, g => g.Gate.Rung == band && g.Conditions.Any(c => c is { Name: "Armor Self up", Met: false }));
    }

    [Theory]
    [InlineData(40, 5, "barracks", 40, "gate-open:barracks")] // her own V: the Abode's lines, the Barracks' gate
    [InlineData(50, 5, "barracks", 49, "gate-held:armory")] // her own V holds her on the Barracks: the Armory asks VI
    [InlineData(50, 6, "armory", 50, "gate-open:armory")] // her own VI, a level the scriveners sell: the Armory with no bot
    public void Without_the_bot_her_own_lines_decide_the_Barracks_at_V_and_the_Armory_at_VI(int level, int own, string rung, int held, string reason)
    {
        var choice = RungOwner.Decide(L, Ask(level, (_, l) => l <= own, new RungBuffRead(_ => own, _ => own), bot: false));

        Assert.Equal((rung, held, reason), (choice.Decision.Rung?.Key, choice.HeldLevel, choice.Reason));
    }

    /// <summary>
    /// What she had live in run 6 (cache/m6/sprint/run6/one-window.log): at level 40 (09:21:17 UTC 2026-11-20, 'ladder: gate quarters: level 40', the gate that guarded the Barracks for the kill task) and at 50 (13:41:36 UTC):
    /// every gate line in her book (Armor Self and Bludgeoning Protection Self VI read at level 33, 04:00:27 and 04:00:30 UTC), the buff bot's lines up at VII, her reach VI on the armour lines, Impenetrability up at V (40) and VI (50),
    /// Bludgeon Bane at V. The gates of the Barracks and the Armory read open on it: neither holds her back from the owner's level.
    /// </summary>
    [Theory]
    [InlineData(40, 5, "barracks")]
    [InlineData(50, 6, "armory")]
    public void The_lines_she_had_live_in_run_6_at_40_and_50_open_the_Barracks_and_the_Armory(int level, int impenetrability, string rung)
    {
        var live = new RungBuffRead(
            line => line switch { "Impenetrability" => impenetrability, "Bludgeon Bane" => 5, _ => 7 },
            line => line is "Armor Self" or "Bludgeon Protection Self" ? 6 : 5);
        var choice = RungOwner.Decide(L, Ask(level, static (_, l) => l <= 6, live, bot: false));

        Assert.Equal((rung, level, "gate-open:" + rung), (choice.Decision.Rung?.Key, choice.HeldLevel, choice.Reason));
        Assert.All(choice.Gates, g => Assert.True(g.Open, g.Gate.Rung));

        // and with her own armour lines at V up and her live skill reaching V only (the bot's lines lapsed): the Armory's gate holds her on the Barracks, by name; the Barracks' asks the highest she reaches, V, and opens
        var lapsed = new RungBuffRead(line => line is "Armor Self" or "Bludgeon Protection Self" ? 5 : 7, static _ => 5);
        var held = RungOwner.Decide(L, Ask(50, static (_, l) => l <= 6, lapsed, bot: false));
        Assert.Equal(("barracks", 49, "gate-held:armory"), (held.Decision.Rung?.Key, held.HeldLevel, held.Reason));
        Assert.Contains(held.Gates, g => g.Gate.Rung == "armory" && g.Conditions.Any(c => c is { Name: "Armor Self up", Met: false, Read: "level 5 of 6" }));
    }

    [Fact]
    public void The_trophy_jobs_find_the_Quarters_Slave_Tusk_the_Barracks_Guard_Tusk_and_the_Armorys_through_the_rung_grounds_and_alternates()
    {
        var grounds = L.Rungs.Select(r => r.GroundKey).Concat(L.Rungs.SelectMany(r => r.Alternates.Where(a => !a.Pending).Select(a => (string?)a.GroundKey))).OfType<string>().ToHashSet(StringComparer.Ordinal);

        // the Quarters is an alternate of the Barracks' rung and of the Armory's: the ground of tusk-slave's hunt-until step
        Assert.Contains("tusker-quarters", L.Rungs.Single(r => r.Key == "barracks").Alternates.Select(a => a.GroundKey));
        Assert.Contains("tusker-quarters", L.Rungs.Single(r => r.Key == "armory").Alternates.Select(a => a.GroundKey));
        Assert.Contains("tusker-quarters", grounds);
        Assert.Equal(("tusk-slave", 22432u), (Assert.Single(AutopilotQuestRule.Trophies("tusker-quarters", QuestCatalog.All)).Quest.Key, Assert.Single(AutopilotQuestRule.Trophies("tusker-quarters", QuestCatalog.All)).Hunt.Item!.Wcid!.Value));
        Assert.Equal("tusk-guard", Assert.Single(AutopilotQuestRule.Trophies("tusker-barracks", QuestCatalog.All)).Quest.Key); // the Barracks' own rung
        Assert.Equal("tusk-armored", Assert.Single(AutopilotQuestRule.Trophies("tusker-armory", QuestCatalog.All)).Quest.Key); // the Armory's own rung
        Assert.Equal("tusk-rampager", Assert.Single(AutopilotQuestRule.Trophies("tusker-holding", QuestCatalog.All)).Quest.Key); // the Armory's alternate

        // every profiled tusk turn-in's ground is a rung's ground or a live alternate (the unprofiled tusks name none: TODO(m6-tusk-unprofiled-grounds))
        foreach (var quest in QuestCatalog.All.Where(q => q.Key.StartsWith(LadderQuestSelection.TuskPrefix, StringComparison.Ordinal)))
        {
            foreach (var step in quest.Steps.Where(s => s.Kind == QuestStepKind.HuntUntil && s.Ground is not null && GroundCatalog.TryGet(s.Ground) is not null))
            {
                Assert.True(grounds.Contains(step.Ground!), $"{quest.Key}: its ground {step.Ground} is no rung's ground and no live alternate");
            }
        }

        // on the Quarters (a trial at 45) the fight wants the Slave Tusk while it is due, and its carrier 22605
        var input = new TrophyQuestInput("tusker-quarters", QuestCatalog.All, new QuestTimers("Qwinnie"), DateTimeOffset.UnixEpoch, _ => 0, 45, true, GroundCatalog.Get("tusker-quarters").Arrival.Cell, GroundCatalog.All, TravelRoutes.Default);
        Assert.Equal([22432u], AutopilotQuestRule.Want(input));
        Assert.Equal([22605u], AutopilotQuestRule.Carriers("tusker-quarters", QuestCatalog.All, [22432u]).Select(c => c.Creature));
        Assert.Null(RungOwner.TrialRefusal(L, "tusker-quarters", 45, out var trialRung)); // a trial reaches it from the Barracks' band: the Armory's alternate
        Assert.Equal("armory", trialRung!.Key);
    }

    [Fact]
    public void The_Tusker_Guard_kill_task_hunts_the_Barracks_on_its_own_rungs_gate_from_40_and_from_the_Armorys_band()
    {
        var task = QuestCatalog.Get("tusker-guard-kill-task");
        var ground = task.Steps.Single(s => s.Kind == QuestStepKind.Kill).Ground;
        Assert.Equal("tusker-barracks", ground);
        Assert.Same(L.GateOf("barracks"), RungOwner.KillTaskGate(L, ground!));
        Assert.StartsWith("portal: ", RungOwner.KillTaskRefusal(L, ground!, 39, out _), StringComparison.Ordinal);
        Assert.Null(RungOwner.KillTaskRefusal(L, ground!, 40, out _));
        Assert.Null(RungOwner.KillTaskRefusal(L, ground!, 80, out _));
    }
}
