using System.Numerics;
using DatReaderWriter.Enums;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Magic;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// M6 16 E3.1 (docs/automation-engine.md E3, <c>TODO(engine-guard-over-subfight)</c>): one healer in a quest's sub-fight, and the way home kept there too. Over the scripted ACE of <see cref="AutopilotRig"/> with the
/// climber's start quest in the Trip state (the rig of <c>ErrandLapseTests</c>), the quest station's run scripted around a REAL <see cref="FightScenario"/> on the scripted caster of the fight's own tests
/// (<see cref="FightManaTests.Rig"/>, built over the autopilot's world): the vitals guard does not hold a running sub-fight (it is stepped every frame at a health under the guard's line and heals by its own emergency);
/// the way out's reserve is armed in it and she leaves by Lifestone Recall at the line; a lost race and the retreat line end it by name; the health floor holds it for the keeper's heal only with no hostile in reach; the
/// guard still holds the station's walk, a fight whose emergency is off, and a fight that is not the mage's. A leave keeps the quest callable as a ground fight's retreat goes back out: a hunt left for mana is called again
/// from home with what she holds, and the second leave on the fight line in a cycle fails the quest by name and sets it aside for one buff cycle (the ground fight's bound).
/// </summary>
public sealed class SubFightWatchTests(ITestOutputHelper output)
{
    private const string Key = "subfight-test";
    private const string Slave = "Tusker Slave";
    private const string Named = "failed:quest:" + Key + ":retreat:";
    private static readonly string[] Drinks = ["Potion", "Draught", "Tonic", "Tincture", "Elixir", "Brew", "Stew"];

    private static Quest Kills() => new()
    {
        Key = Key,
        Name = "A kill step",
        Giver = null,
        Start = new QuestPlace(0xA9B40019, Vector3.Zero, "Holtburg"),
        Steps = [TrophyQuestTests.Step(0, QuestStepKind.HuntUntil, "the motes") with { Item = new QuestThing(6353, "Pyreal Mote"), Count = 16, Ground = "tusker-lodge" }],
        Done = new QuestDone(null, null, new QuestThing(6353, "Pyreal Mote")),
        TimerSeconds = null,
        Sources = ["the test's own record"],
        Ladder = new QuestLadder(10, 30, true),
    };

    /// <summary>The quest station's run, scripted: it walks (no fight shown) until <see cref="Walking"/> is false, then steps the real fight inside it and shows it (<see cref="IStationSubFight"/>).</summary>
    private sealed class QuestFight(string name, ApWorld w, FightManaTests.Rig rig) : IStationRun, IStationSubFight, IStationWorking, IDisposable
    {
        private ScenarioStatus _status = ScenarioStatus.Running;

        public bool Walking { get; set; }

        public FightScenario? Fight { get; private set; }

        public uint Tusker { get; private set; }

        public int FightSteps { get; private set; }

        public int WalkSteps { get; private set; }

        public string Name => name;

        public string Stage => Walking ? "walk" : "fight";

        public string? Failure => null;

        public double? WhereMaxMetres => null;

        public long Unmatched => 0;

        public bool Ok => _status == ScenarioStatus.Succeeded;

        public IStoppableFight? SubFight => _status == ScenarioStatus.Running && !Walking ? Fight : null;

        public double? WorkedAt => _status == ScenarioStatus.Running ? w.Now : null;

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (_status != ScenarioStatus.Running)
            {
                return _status;
            }

            if (Walking)
            {
                WalkSteps++;
                return ScenarioStatus.Running;
            }

            if (Fight is null)
            {
                w.Trip.Vendor.StandAt(FightManaTests.Den, new Vector3(FightManaTests.PlayerX, FightManaTests.PlayerY, 30)); // the fight rig's floor: the den, the tusker 20 m up the corridor
                Tusker = rig.AddTusker();
                Fight = rig.Scenario();
            }

            FightSteps++;
            var status = Fight.Step(session, now);
            return status == ScenarioStatus.Running ? status : _status = status;
        }

        public string VerdictFields() => $"key={Key} from=home steps=0/1 done=no xp=+0 reward_line=0 timer=none ok=no fail=none";

        public void Dispose() => Fight?.Dispose();
    }

    private sealed class World
    {
        public required ApWorld W { get; init; }

        public required AutopilotScenario Autopilot { get; init; }

        public required FightManaTests.Rig Rig { get; init; }

        public QuestFight? Run { get; set; }

        public List<uint> Casts { get; } = [];

        public bool Walk { get; set; }

        /// <summary>True: an appraisal asked is answered (the armour ledger's reads of her worn pieces: unanswered, each holds a lane for its 5 s).</summary>
        public bool AnswersIdentify { get; set; }

        public int Seen { get; set; }
    }

    /// <summary>The climber at the Lodge's level with the start quest due, the fight rig's caster over the same world, Lifestone Recall in her book and the table (50 mana, as the way out's own tests).</summary>
    private World Climber(FightOptions? fight = null, bool walk = false, bool keeper = false, RecallDanceMode? dance = null, int potions = 1, AutopilotSettingsLive? live = null, uint lifeMagicRanks = 0)
    {
        FightManaTests.Rig? rig = null;
        World? world = null;
        var quest = Kills();
        var timers = new QuestTimers("Winnie");
        var options = new AutopilotOptions { Job = AutopilotJob.LevelUp, StartQuest = Key, GroundRules = dance is { } d ? AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse("[Settings]\nrecall_dance = " + d.ToString().ToLowerInvariant() + "\n").Settings) : null };
        if (live is not null)
        {
            options = options.WithSettings(live);
        }

        var (w, _) = TrophyQuestTests.MakeClimber(
            output,
            tusk: false,
            spec => world!.Run = new QuestFight(spec.Name, world.W, rig!) { Walking = world.Walk },
            timers,
            prepare: made =>
            {
                // the caster's description replaces the player's: the pack the logistics world gave her is put back, without its drinks (the scripted caster answers only its own potion stacks, and these fights are about her spells)
                var state = made.Trip.View.State;
                var held = state.Self.Inventory.Pack.Select(e => e.Guid).Where(g => !state.Objects.TryGet(g, out var o) || !Drinks.Any(d => (o.Name ?? string.Empty).Contains(d, StringComparison.Ordinal))).ToList();
                rig = new FightManaTests.Rig(mana: 400, stamina: 200, knowsDrain: true, fight: fight, world: made.Trip.Vendor.R, manaPotions: (uint)potions, lifeMagicRanks: lifeMagicRanks) { HitsToKill = 400, TuskerFlags = WorldObjectTable.AttackableFlag }; // the way out's kept Mana Potion (the owner's ruling of 2026-11-24): held, so no start trip or start buy is called for it
                foreach (var guid in held)
                {
                    made.Trip.Vendor.Put(guid);
                }

                made.Trip.Vendor.R.Tick();
            },
            options: options);
        rig!.Caster.HealthPerCast = 18;
        rig.Caster.AnswerWields = true;
        w.Spells = new Dictionary<uint, SpellInfo>(rig.Caster.Table)
        {
            [RecallHome.LifestoneRecallSpell] = WorldActionRig.Spell(RecallHome.LifestoneRecallSpell, SpellType.Boost, SpellFlags.SelfTargeted) with { Name = "Lifestone Recall", BaseMana = 50 },
        };
        if (keeper)
        {
            w.KeeperMaker = c => new VitalsKeeper(w.Trip.View, c.Spells, new VitalsOptions(), c.Log);

            // with a keeper a ladder errand starts ready: an enchantment stands on her (AutopilotScenario.ErrandWaitsForBuffs)
            var buff = BuffProfiles.Climber.LineNamed("Focus Self")!.Spells[5];
            w.Trip.Vendor.R.Server((p, s) => AceM3Writers.MagicUpdateEnchantment(p, s, new AceEnchantment((ushort)buff.Id, 2, 2000, 0, buff.Power, 0.0, 3600, w.Trip.Vendor.State.Self.Guid, 0f, 0f, 0.0, 0x9001, 1, 0f, 0)));
            w.Trip.Vendor.R.Tick();
        }

        w.Trip.Vendor.State.Self.Spellbook.Learn(RecallHome.LifestoneRecallSpell);
        var autopilot = w.Autopilot(options);
        autopilot.BuffsForTest = new RungBuffRead(static _ => 8, static _ => 4);
        autopilot.TrophyQuests = [quest];
        world = new World { W = w, Autopilot = autopilot, Rig = rig, Walk = walk };
        rig.Caster.TargetedCastHook = (spell, _) =>
        {
            world.Casts.Add(spell);
            return false;
        };
        rig.Caster.CastHook = spell =>
        {
            world.Casts.Add(spell);
            return false;
        };
        return world;
    }

    /// <summary>One frame's script: the caster answers what was sent.</summary>
    private static void Pump(World x)
    {
        var sends = x.W.Trip.Vendor.H.Net.Sends;
        while (x.Seen < sends.Count)
        {
            var send = sends[x.Seen++];
            if (x.AnswersIdentify && send.Kind == FakeSendKind.Identify)
            {
                x.W.Trip.Vendor.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, send.Guid, new AceAppraisal { Success = true }));
            }
        }

        x.Rig.Caster.Pump();
        x.W.Trip.Vendor.R.Tick();
    }

    private static void Hit(World x, uint damage) => x.W.Trip.Vendor.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, Slave, 4, 0.1, damage, 4, false, 0));

    private static void TuskerHealth(World x, float fraction)
    {
        var h = x.W.Trip.Vendor.H;
        h.R.Reducer.OnUpdateHealth(h.R.Context, h.Header, new UpdateHealthEvent(x.Run!.Tusker, fraction));
    }

    /// <summary>
    /// Her health in a fight that is really lost (the owner's ruling of 2026-11-22: retreat on real danger only): 84, under the 50% line of 170, falling by one every second beat, never under 20. A health held level while hits land
    /// reads as heals keeping pace, which the race read holds, so the line's incoming-beats-heal arm no longer leaves on it.
    /// </summary>
    private static uint Falling(ref int beat) => (uint)Math.Max(20, 84 - (beat++ / 2));

    /// <summary>Runs to the quest station's fight with its first bolt answered.</summary>
    private void ToTheFight(World x)
    {
        x.W.Run(x.Autopilot, a => a.State == AutopilotState.Trip && x.Run is { Fight: not null } && x.Rig.BoltAnswers.Any(), 20000, _ => Pump(x));
        Assert.True(x.Autopilot.State == AutopilotState.Trip && x.Run is { Fight: not null }, $"state {x.Autopilot.State}, stop {x.Autopilot.StopName}: {string.Join(" | ", x.W.Lines.TakeLast(12))}");
    }

    /// <summary>The fight on a copy of its ground whose retreat line is <paramref name="percent"/> (the den's own is 0, never: D91).</summary>
    private static FightOptions OnALine(int percent) => new() { GroundForTest = GroundCatalog.Get(FightOptions.DefaultGround) with { FightRetreatHealthPercent = percent } };

    private static string Tail(World x, int from) => string.Join(" | ", x.W.Lines.Skip(from).Where(l => l.StartsWith("survival", StringComparison.Ordinal) || l.StartsWith("guard:", StringComparison.Ordinal) || l.StartsWith("retreat", StringComparison.Ordinal) || l.StartsWith("way out", StringComparison.Ordinal) || l.StartsWith("emergency", StringComparison.Ordinal)).TakeLast(14));

    private static bool GuardLine(string l) => l.StartsWith("guard: trip:", StringComparison.Ordinal);

    [Fact]
    public void A_lowered_stop_level_asks_for_a_safe_return_during_a_long_quest()
    {
        const string start = "[Settings]\nstop_at_level = none\n";
        var live = AutopilotReloadTests.Open(start, () => "[Settings]\nstop_at_level = 1\n");
        var x = Climber(new FightOptions { Kills = 500 }, live: live);
        x.Rig.HitsToKill = 2;
        ToTheFight(x);
        var fight = x.Run!.Fight!;
        Assert.Contains("queued", live.Reload(false)[0], StringComparison.Ordinal);
        x.W.Run(x.Autopilot, _ => x.W.Lines.Any(l => l.Contains("request:settings-level", StringComparison.Ordinal)), 300, _ => Pump(x));
        Assert.Equal(1, live.ReadRevision);
        Assert.Equal(1, fight.Tally.Kills);
        Assert.Contains(x.W.Lines, l => l.Contains("request:settings-level", StringComparison.Ordinal));
    }

    [Fact]
    public void Reload_waits_for_the_cast_and_first_kill_but_not_the_other_499_or_an_empty_radar()
    {
        const string start = "[Settings]\nloot = off\nopener_tries = 4\n";
        var live = AutopilotReloadTests.Open(start, () => "[Settings]\nloot = on\nopener_tries = 2\n");
        var x = Climber(new FightOptions { Kills = 500, Loot = false }, live: live);
        x.Rig.HitsToKill = 2;
        x.Rig.Respawn = true;
        x.Rig.Caster.CastSeconds = 1;
        x.W.Run(x.Autopilot, _ => x.Run?.Fight is not null && x.Casts.Count > 0, 20000, _ => Pump(x));
        var fight = Assert.IsType<FightScenario>(x.Run?.Fight);
        Assert.StartsWith("loot=off", fight.LootFields(), StringComparison.Ordinal);
        Assert.Contains("queued", live.Reload(preview: false)[0], StringComparison.Ordinal);
        x.W.Run(x.Autopilot, _ => x.Rig.BoltAnswers.Any(), 300, _ => Pump(x));
        Assert.True(x.Rig.BoltAnswers.Any());
        Assert.Equal(0, live.ReadRevision);
        Assert.Equal(0, fight.Tally.Kills);
        x.W.Run(x.Autopilot, _ => live.ReadRevision == 1, 300, _ => Pump(x));
        Assert.Equal(1, live.ReadRevision);
        Assert.Equal(1, fight.Tally.Kills);
        Assert.Same(fight, x.Run!.SubFight);
        Assert.Null(fight.StopReason);
        Assert.StartsWith("loot=on", fight.LootFields(), StringComparison.Ordinal);
        x.W.Run(x.Autopilot, _ => fight.Tally.Kills > 1, 300, _ => Pump(x));
        Assert.Equal(2, fight.Tally.Kills);
        Assert.Same(fight, x.Run.SubFight);
    }

    [Fact]
    public void The_vitals_guard_does_not_hold_a_running_sub_fight_which_is_stepped_every_frame_and_heals_by_its_own_emergency()
    {
        var x = Climber(lifeMagicRanks: 400);
        ToTheFight(x);
        var from = x.W.Lines.Count();
        Hit(x, 3);
        TuskerHealth(x, 1f);
        x.Rig.Caster.SetHealth(80); // 47% of her 170: under the guard's line (the next test's state) and under the fight's own emergency line (60%)
        var steps = x.Run!.FightSteps;
        var casts = x.Casts.Count;

        x.W.Run(x.Autopilot, null, 40, _ =>
        {
            Hit(x, 3);
            Pump(x);
        });

        Assert.Equal(40, x.Run.FightSteps - steps); // stepped every frame: nothing froze it
        Assert.Equal(AutopilotState.Trip, x.Autopilot.State);
        Assert.Equal((1, 0, 0, 0), (x.Autopilot.SubFightsKept, x.Autopilot.GuardOverSubFights, x.Autopilot.SurvivalHolds, x.Autopilot.SubFightLeaves));
        Assert.DoesNotContain(x.W.Lines, GuardLine); // no heal pick, no cast and no hold of the guard's in the trip
        Assert.DoesNotContain(x.W.Lines, l => l.Contains("guard-over-subfight", StringComparison.Ordinal));
        Assert.DoesNotContain(x.W.Lines, l => l.StartsWith("survival: trip: wait:", StringComparison.Ordinal));
        var stood = Assert.Single(x.W.Lines, l => l.StartsWith("survival: trip: stand-down: the quest station steps a fight on " + FightOptions.DefaultGround + " that keeps her bars (its emergency line is ", StringComparison.Ordinal));
        Assert.Contains("the vitals guard and the layer's wait stand down over it as over a ground fight", stood, StringComparison.Ordinal);
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("emergency: Drain Health Other ", StringComparison.Ordinal) && l.Contains(" at health 80/170 ", StringComparison.Ordinal)); // the fight's own emergency chose the heal
        Assert.Contains(x.Casts.Skip(casts), c => DrainPicker.Ids.Contains(c));
        Assert.True(x.Rig.Caster.Health > 80, $"health {x.Rig.Caster.Health}: {Tail(x, from)}");
    }

    [Fact]
    public void A_sub_fight_that_heals_her_by_neither_its_emergency_nor_its_drain_rule_is_still_the_guards_and_the_evidence_line_says_so_once()
    {
        // The state that remains where the guard acts above a fight: no heal decider of the fight's own would answer (--fight-emergency-floor 0 --fight-drain-under 0), so the stand-down does not apply and E3.0's line is its evidence.
        var x = Climber(new FightOptions { EmergencyFloorPercent = 0, DrainUnderPercent = 0 });
        ToTheFight(x);
        var from = x.W.Lines.Count();
        Assert.False(x.Run!.Fight!.EmergencyOn);
        Assert.False(x.Run.Fight.KeepsHerBars);
        Hit(x, 3);
        TuskerHealth(x, 1f);
        x.Rig.Caster.SetHealth(80);

        x.W.Run(x.Autopilot, a => a.GuardOverSubFights > 0, 40, _ => Pump(x));
        var steps = x.Run.FightSteps;
        x.W.Run(x.Autopilot, null, 8, _ =>
        {
            x.Rig.Caster.SetHealth(80); // held under the line: the guard goes on holding
            Pump(x);
        });

        Assert.True(x.Autopilot.GuardOverSubFights == 1, Tail(x, from));
        Assert.Equal(0, x.Autopilot.SubFightsKept);
        Assert.True(x.Autopilot.SurvivalHolds >= 1);
        Assert.Contains(x.W.Lines.Skip(from), GuardLine); // 80 of 170 is under the guard's line: it picks and casts
        Assert.Single(x.W.Lines, l => l.Contains("survival-shadow: guard-over-subfight: ", StringComparison.Ordinal));
        Assert.Equal(steps, x.Run.FightSteps); // not stepped while the guard holds
        Assert.DoesNotContain(x.W.Lines, l => l.StartsWith("survival: trip: stand-down: the quest station steps a fight", StringComparison.Ordinal));
    }

    [Fact]
    public void A_sub_fight_whose_emergency_is_off_still_heals_by_its_drain_rule_and_the_guard_stands_down_over_it()
    {
        // --fight-emergency-floor 0 leaves the fight's drain rule on (under 50% until 75%): it heals her by its own drain or Heal Self, so the guard over it would be a second decider of one heal.
        var x = Climber(new FightOptions { EmergencyFloorPercent = 0 });
        ToTheFight(x);
        var from = x.W.Lines.Count();
        Assert.False(x.Run!.Fight!.EmergencyOn);
        Assert.True(x.Run.Fight.KeepsHerBars);
        Hit(x, 3);
        TuskerHealth(x, 1f);
        x.Rig.Caster.SetHealth(80); // 47% of her 170: under the guard's line and under the drain rule's 50%
        var steps = x.Run.FightSteps;
        var casts = x.Casts.Count;

        x.W.Run(x.Autopilot, null, 40, _ =>
        {
            Hit(x, 3);
            Pump(x);
        });

        Assert.Equal(40, x.Run.FightSteps - steps); // stepped every frame: the guard held nothing
        Assert.Equal((1, 0), (x.Autopilot.SubFightsKept, x.Autopilot.GuardOverSubFights));
        Assert.DoesNotContain(x.W.Lines, GuardLine);
        Assert.Single(x.W.Lines, l => l.StartsWith("survival: trip: stand-down: the quest station steps a fight on " + FightOptions.DefaultGround + " that keeps her bars (", StringComparison.Ordinal));
        Assert.Contains(x.Casts.Skip(casts), c => ScriptedCaster.DrainLine.Spells.Any(s => s.Id == c) || VitalsMeans.HealSelf.Contains(c)); // the drain rule's heal
        Assert.True(x.Rig.Caster.Health > 80, $"health {x.Rig.Caster.Health}: {Tail(x, from)}");
    }

    [Fact]
    public void The_guard_still_holds_the_stations_walk()
    {
        var x = Climber(walk: true);
        x.W.Run(x.Autopilot, a => a.State == AutopilotState.Trip && x.Run is { WalkSteps: > 2 }, 20000, _ => Pump(x));
        Assert.True(x.Autopilot.State == AutopilotState.Trip && x.Run is { WalkSteps: > 2 }, $"state {x.Autopilot.State}");
        var from = x.W.Lines.Count();
        Assert.Null(x.Run!.SubFight); // the station walks: no fight is shown
        x.Rig.Caster.SetHealth(80);
        x.W.Run(x.Autopilot, a => a.SurvivalHolds > 0, 40, _ => Pump(x));
        var walked = x.Run.WalkSteps;

        x.W.Run(x.Autopilot, null, 4, _ =>
        {
            x.Rig.Caster.SetHealth(80);
            Pump(x);
        });

        Assert.True(x.Autopilot.SurvivalHolds == 1, Tail(x, from));
        Assert.Equal(walked, x.Run.WalkSteps); // the walk is held while the guard heals
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("survival: trip: wait: heal: the vitals guard's heal pick is under way; the quest station is held", StringComparison.Ordinal));
        Assert.Contains(x.W.Lines.Skip(from), GuardLine);
        Assert.Equal((0, 0), (x.Autopilot.SubFightsKept, x.Autopilot.GuardOverSubFights));
    }

    /// <summary>
    /// The owner's ruling of 2026-11-24 (docs/autopilot-rules.md, "The way out"): no mana reserve in a sub-fight either. At mana 100 (the old line was 96: Lifestone Recall 86, the station's 20% of her 426, and Drain Health Other I 10)
    /// with her health at 55% and a tusker on her, no heal is refused for the recall and nothing leaves for mana.
    /// </summary>
    [Fact]
    public void A_sub_fight_keeps_no_mana_reserve_and_leaves_for_no_mana_line()
    {
        var x = Climber();
        ToTheFight(x);
        var from = x.W.Lines.Count();
        Assert.Contains(x.W.Lines, l => l.StartsWith("way out: no mana reserve (", StringComparison.Ordinal) && l.Contains("Lifestone Recall needs 86", StringComparison.Ordinal));
        Hit(x, 3);
        TuskerHealth(x, 1f);
        x.Rig.Caster.ManaRegenPerSecond = 0;
        x.Rig.Caster.StaminaRegenPerSecond = 0;
        x.Rig.Caster.SetVitals(100, 0);
        x.Rig.Caster.SetHealth(93); // 55% of 170: under the fight's emergency line

        x.W.Run(x.Autopilot, null, 120, _ =>
        {
            Hit(x, 3);
            Pump(x);
        });

        Assert.DoesNotContain(x.W.Lines.Skip(from), l => l.StartsWith("way out: the heal is refused", StringComparison.Ordinal));
        Assert.DoesNotContain(x.W.Lines.Skip(from), l => l.StartsWith("retreat: mana:", StringComparison.Ordinal));
        Assert.DoesNotContain(x.W.Lines.Skip(from), l => l.Contains("leave: mana-line", StringComparison.Ordinal));
    }

    /// <summary>
    /// The sub-fight's retreat asks the ground fight's question under the same recall_dance mode (AutopilotScenario.SubFightLeavesNow, asked after DrinkForRecall as in the ground fight). Mana paid: leaves in every mode. Unpaid with
    /// a potion held: the fight drinks first, before any mode. Unpaid with none: off and report leave as before (report names the press it does not make), on leaves too: the way home presses Lifestone Recall again, as the ground fight does.
    /// </summary>
    [Theory]
    [InlineData(RecallDanceMode.Off, 1, 400u, false, true, false)]
    [InlineData(RecallDanceMode.Report, 1, 400u, false, true, false)]
    [InlineData(RecallDanceMode.On, 1, 400u, false, true, false)]
    [InlineData(RecallDanceMode.Off, 0, 400u, false, true, false)]
    [InlineData(RecallDanceMode.Report, 0, 400u, false, true, false)]
    [InlineData(RecallDanceMode.On, 0, 400u, false, true, false)]
    [InlineData(RecallDanceMode.Off, 1, 10u, true, null, false)]
    [InlineData(RecallDanceMode.Report, 1, 10u, true, null, false)]
    [InlineData(RecallDanceMode.On, 1, 10u, true, null, false)]
    [InlineData(RecallDanceMode.Off, 0, 10u, false, true, false)]
    [InlineData(RecallDanceMode.Report, 0, 10u, false, true, true)]
    [InlineData(RecallDanceMode.On, 0, 10u, false, true, false)]
    public void A_sub_fights_leave_asks_the_recall_question_under_the_recall_dance_mode(RecallDanceMode mode, int potions, uint mana, bool drinks, bool? leaves, bool reportLine)
    {
        var x = Climber(OnALine(30), dance: mode, potions: potions);
        ToTheFight(x);
        x.Rig.Caster.ManaRegenPerSecond = 0;
        x.Rig.Caster.StaminaRegenPerSecond = 0;
        x.Rig.Caster.SetVitals(mana, 0);
        x.W.Trip.View.State.Self.Qualities.Ints[Lifestone.Client.Session.Contracts.PlayerQualities.LevelProperty] = 10; // at or under the potion rule's max level: the Mana Potion is drunk
        x.W.Run(x.Autopilot, null, 3, _ => Pump(x)); // the station's frames arm the way out's need on the fight and read her vitals
        var view = x.W.Trip.View;
        var fight = x.Run!.Fight!;

        Assert.Equal(drinks, fight.DrinkForRecall(view));
        if (leaves is { } expected)
        {
            Assert.Equal(expected, x.Autopilot.SubFightLeavesNow(view, fight));
        }

        Assert.Equal(reportLine, x.W.Lines.Any(l => l.StartsWith("survival: sub-fight leave: the recall is not paid for", StringComparison.Ordinal)));
        Assert.Equal(mode == RecallDanceMode.Report && mana == 10 && potions == 0, x.W.Lines.Any(l => l.StartsWith("retreat: the way out cannot be made now", StringComparison.Ordinal))); // off never asks the ground fight's question; on leaves to press
        Assert.Equal(mode == RecallDanceMode.On && mana == 10 && potions == 0, x.W.Lines.Any(l => l.StartsWith("retreat: Lifestone Recall is not paid for", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_lost_race_ends_a_sub_fight_by_name_by_lifestone_recall()
    {
        var x = Climber(OnALine(30)); // a ground whose line is on (the retreat rule is off where it is 0), and her health stays over it: only the race leaves
        var arrows = new List<AutopilotTransition>();
        x.Autopilot.StateChanged = arrows.Add;
        ToTheFight(x);
        var from = x.W.Lines.Count();
        TuskerHealth(x, 1f);

        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip, 120, _ =>
        {
            Hit(x, 10); // 40 a second: more than any heal she can sustain
            x.Rig.Caster.SetHealth(70); // 41% of 170, over the 30% line
            Pump(x);
        });

        Assert.True(x.Autopilot.State == AutopilotState.Travel, $"state {x.Autopilot.State}: {Tail(x, from)}");
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("retreat: decide health=41.2% ", StringComparison.Ordinal) && l.Contains(" losing-race -> retreat (sub-fight; why losing-race; ", StringComparison.Ordinal));
        var leave = Assert.Single(x.W.Lines, l => l.StartsWith("survival: trip: leave: losing-race: losing-race at health 70/170 (sub-fight): ", StringComparison.Ordinal));
        Assert.EndsWith($"the quest station ends by name {Named}losing-race; she goes home", leave, StringComparison.Ordinal);
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("survival: trip: leave: losing-race: Lifestone Recall, check before: ", StringComparison.Ordinal));
        var arrow = arrows.Last();
        Assert.Equal((AutopilotState.Trip, AutopilotState.Travel), (arrow.From, arrow.To));
        Assert.StartsWith($"retreat: {Named}losing-race: ", arrow.Why, StringComparison.Ordinal);
        Assert.Equal(RecallHomeStation.StationName, Kinds(x.W).Last());
        Assert.Equal((1, 1, 1), (x.Autopilot.SubFightLeaves, x.Autopilot.SurvivalLeaves, x.Autopilot.Retreats));
        Assert.DoesNotContain(x.W.Lines, l => GuardLine(l) && !l.Contains("holds off", StringComparison.Ordinal));
    }

    [Fact]
    public void The_retreat_line_of_the_sub_fights_own_ground_ends_it_by_name()
    {
        var x = Climber(OnALine(50));
        var arrows = new List<AutopilotTransition>();
        x.Autopilot.StateChanged = arrows.Add;
        ToTheFight(x);
        var from = x.W.Lines.Count();
        TuskerHealth(x, 1f);
        x.Rig.Caster.ManaRegenPerSecond = 0;
        x.Rig.Caster.StaminaRegenPerSecond = 0;
        x.Rig.Caster.SetVitals(60, 0); // under Lifestone Recall's 86: the race has no road and the way out is gone, so the line's own arm decides
        var beat = 0;

        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip, 200, _ =>
        {
            Hit(x, 10);
            x.Rig.Caster.SetHealth(Falling(ref beat)); // under the 50% line of the fight's own ground, and falling: real danger (the owner's ruling of 2026-11-22: a health held level reads as heals keeping pace)
            // M6 stamina dance (b): the mana is held at 60 each tick, as the health is, so the heal stays payable whatever the bolts' Mana Conversion rolls take. Before, the mana ran down from 60 with the bolts, and
            // whether the heal was still payable at the end hung on the scripted caster's one seeded roll stream (ScriptedCaster.cs:116-117): the old refill's Revitalize Self VI before this block (at 213 of 275 stamina,
            // 62 missing, under VI's top roll of 160; rule b drops it) took one roll, and without it the bolts' rolls shifted, the mana fell under the heal's cost and the retreat came as nothing-payable.
            x.Rig.Caster.SetVitals(60, 0);
            Pump(x);
        });

        Assert.True(x.Autopilot.State == AutopilotState.Travel, $"state {x.Autopilot.State}: {Tail(x, from)}");
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("retreat: decide health=", StringComparison.Ordinal) && l.Contains(" line=50% -> retreat (sub-fight; why incoming-beats-heal; line: " + FightOptions.DefaultGround + "'s fight.retreat_health_percent", StringComparison.Ordinal)); // the fight's own ground, not the rung's
        var leave = Assert.Single(x.W.Lines, l => l.StartsWith("survival: trip: leave: incoming-beats-heal: incoming-beats-heal at health ", StringComparison.Ordinal) && l.Contains("/170 under the 50% line (sub-fight)", StringComparison.Ordinal));
        Assert.EndsWith($"the quest station ends by name {Named}incoming-beats-heal; she goes home", leave, StringComparison.Ordinal);
        var arrow = arrows.Last();
        Assert.Equal((AutopilotState.Trip, AutopilotState.Travel), (arrow.From, arrow.To));
        Assert.StartsWith($"retreat: {Named}incoming-beats-heal: ", arrow.Why, StringComparison.Ordinal);
        Assert.Equal((1, 1, 1), (x.Autopilot.SubFightLeaves, x.Autopilot.SurvivalLeaves, x.Autopilot.Retreats));
        Assert.DoesNotContain(x.W.Lines, l => l.StartsWith("retreat: taken from ", StringComparison.Ordinal) || l.StartsWith("ladder: calibration miss:", StringComparison.Ordinal)); // no ground is set aside: she was not on the rung's ground
    }

    /// <summary>Health given for stamina holds no sub-fight for the keeper while the move that gives it back runs. Once that is over, what is left does.</summary>
    [Fact]
    public void Health_that_a_move_gives_back_holds_no_sub_fight()
    {
        var x = Climber(OnALine(50), keeper: true);
        x.AnswersIdentify = true;
        ToTheFight(x);
        var from = x.W.Lines.Count();
        TuskerHealth(x, 1f);
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip, 60, _ => Pump(x)); // nothing hits her

        var own = OwnHealthSpent.Of(x.W.Trip.View.State);
        own.Begins(170, 110, x.W.Now);
        x.Rig.Caster.SetHealth(60);
        own.Ends(110, 60);
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip || a.SubFightFloorHolds > 0, 100, _ => Pump(x));
        Assert.True(x.Autopilot.State == AutopilotState.Trip && x.Autopilot.SubFightFloorHolds == 0, $"state {x.Autopilot.State}: {Tail(x, from)}");

        // Her own heals have given her some back. She gives that away too, so that no fall is read that a creature could have made, and the move is over.
        Assert.True(x.W.Trip.View.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _));
        own.Begins(health, health - 60, x.W.Now);
        x.Rig.Caster.SetHealth(60);
        own.Ends(health - 60, 60);
        own.Over();
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip || a.SubFightFloorHolds > 0, 200, _ =>
        {
            x.Rig.Caster.SetHealth(60);
            Pump(x);
        });
        Assert.True(x.Autopilot.SubFightFloorHolds == 1, $"state {x.Autopilot.State}: {Tail(x, from)}");
    }

    [Fact]
    public void The_health_floor_holds_a_sub_fight_for_the_keepers_heal_only_with_no_hostile_in_reach()
    {
        static bool UnderAttack(string l) => l.StartsWith("survival: trip: sub-fight: health ", StringComparison.Ordinal) && l.Contains(" of 170 is under the 50% floor, and a hostile is in reach (", StringComparison.Ordinal);

        var x = Climber(OnALine(50), keeper: true);
        x.AnswersIdentify = true;
        ToTheFight(x);
        var from = x.W.Lines.Count();
        TuskerHealth(x, 1f);

        // A hostile on her, her health under the floor (the ground's 50%): the fight is not held; said once. Her health comes down half a point a frame: a cut of 110 at once is a measured fall the race reads (LosingRace.Loss)
        var health = (double)x.Rig.Caster.Health;
        var (mana, stamina) = (x.Rig.Caster.Mana, x.Rig.Caster.Stamina);
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip || x.W.Lines.Skip(from).Any(l => UnderAttack(l)), 400, _ =>
        {
            Hit(x, 1); // 4 a second: under the heal she can pay, so the retreat rule holds
            health = Math.Max(60, health - 0.5); // to 35% of 170, and 46% after one heal of the fight's own: under the floor either way
            x.Rig.Caster.SetHealth((uint)health);
            TuskerHealth(x, 1f); // her bolts do not end the fight, nor drain her bars, while her health comes down
            x.Rig.Caster.SetVitals(mana, stamina);
            Pump(x);
        });
        Assert.True(x.Autopilot.State == AutopilotState.Trip && x.Autopilot.SubFightFloorHolds == 0, $"state {x.Autopilot.State}: {Tail(x, from)}");
        Assert.Single(x.W.Lines, l => UnderAttack(l));

        // No hit for the watch's quiet seconds: the hold, the keeper's pass to the share a fight starts at, and the fight goes on where it stopped.
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip || a.SubFightFloorHolds > 0, 200, _ =>
        {
            x.Rig.Caster.SetHealth(60); // 35% of 170, and 46% after one heal of the fight's own: under the floor either way
            Pump(x);
        });
        Assert.True(x.Autopilot.State == AutopilotState.Trip && x.Autopilot.SubFightFloorHolds == 1, $"state {x.Autopilot.State}: {Tail(x, from)}");
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("survival: trip: wait: heal: health ", StringComparison.Ordinal) && l.Contains(" of 170 is under the 50% floor of the station's fight with no hostile in reach: the keeper's heal in place to 80%", StringComparison.Ordinal) && l.Contains("the quest station is held", StringComparison.Ordinal));
        var steps = x.Run!.FightSteps;
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip || x.W.Lines.Skip(from).Any(l => l.StartsWith("survival: trip: go: ", StringComparison.Ordinal)), 400, _ =>
        {
            x.Rig.Caster.SetHealth(Math.Min(170, x.Rig.Caster.Health + 4)); // the keeper rests her in peace: the server's regeneration, scripted
            Pump(x);
        });
        var held = x.Run.FightSteps - steps;
        x.W.Run(x.Autopilot, null, 8, _ => Pump(x));

        Assert.True(held <= 1, $"the fight was stepped {held} times while the keeper healed: {Tail(x, from)}");
        Assert.True(x.Run.FightSteps - steps >= 8, Tail(x, from)); // the same fight goes on
        Assert.Contains(x.W.Lines.Skip(from), l => l.StartsWith("survival: trip: go: ", StringComparison.Ordinal) && l.Contains("held ", StringComparison.Ordinal));
        Assert.True(x.Rig.Caster.Health >= 136, $"health {x.Rig.Caster.Health} of 170: {Tail(x, from)}"); // 80%
        Assert.Equal((AutopilotState.Trip, 1, 0), (x.Autopilot.State, x.Autopilot.SurvivalHolds, x.Autopilot.GuardOverSubFights));
        Assert.DoesNotContain(x.W.Lines, GuardLine); // the keeper healed; the guard did not act above the fight
    }

    /// <summary>At home after a leave the server's bars are back (the retreat's keeper's pass has no keeper in this world); in the trip nothing is touched.</summary>
    private static void HomeBars(World x)
    {
        if (x.Autopilot.State != AutopilotState.Trip)
        {
            x.Rig.Caster.SetVitals(400, 200);
            x.Rig.Caster.SetHealth(170);
        }
    }

    private static int Held(World x, uint wcid) => x.W.Trip.View.State.Self.Inventory.Pack.Count(e => x.W.Trip.View.State.Objects.TryGet(e.Guid, out var o) && o.Weenie.WeenieClassId == wcid);

    /// <summary>
    /// The counters over a quest's hunt (<c>AutopilotScenario.SubFightTripDue</c>): a stock line under its trip line (the taper's) leaves the fight by name, uncounted; the trip runs from home first and the hunt is called again
    /// after it from what she holds. The scripted trip restocks the line, as the vendor would.
    /// </summary>
    [Fact]
    public void A_stock_line_under_its_trip_line_in_a_hunt_takes_her_home_for_the_trip_and_the_hunt_again_after_it()
    {
        var x = Climber();
        var arrows = new List<AutopilotTransition>();
        x.Autopilot.StateChanged = arrows.Add;
        ToTheFight(x);
        var first = x.Run!;
        for (var i = 0; i < 5; i++)
        {
            x.W.Trip.Own("Pyreal Mote", 6353, VendorRig.MiscType, 1); // what the hunt has gained so far
        }

        var ground = x.Autopilot.Ground;
        var low = ground.Supplies.Stock.First(l => l.Wcid == GearKit.PrismaticTaperWcid && Held(x, l.Wcid) > 0); // the taper under its line: out of it, so nothing holds the trip
        x.W.SetHeld(low.Wcid, low.TripUnder - 1);
        TuskerHealth(x, 1f);
        x.W.Run(x.Autopilot, a => a.State != AutopilotState.Trip, 120, _ => Pump(x));
        Assert.True(x.Autopilot.State == AutopilotState.Travel && x.Autopilot.SubFightLeaves == 1, $"state {x.Autopilot.State}: {string.Join(" | ", x.W.Lines.TakeLast(10))}");
        Assert.Contains(x.W.Lines, l => l.StartsWith($"autopilot quest: key={Key}: the counters say a trip is due in its fight: {low.Name}", StringComparison.Ordinal));
        Assert.Contains(x.W.Lines, l => l.StartsWith($"autopilot quest: key={Key}: the leave of its fight (supplies) does not fail it", StringComparison.Ordinal) && l.Contains("a leave for a trip fails nothing", StringComparison.Ordinal));
        var left = arrows.Count;
        var made = x.W.Factory.Made.Count;

        var restocked = false;
        x.W.Run(x.Autopilot, a => a.StopName is not null || (a.State == AutopilotState.Trip && !ReferenceEquals(x.Run, first) && x.Run is { Fight: not null }), 4000, _ =>
        {
            if (!restocked && Kinds(x.W, made).Contains("logistics"))
            {
                restocked = true;
                x.W.SetHeld(low.Wcid, LogisticsCounters.ClearOf(low));
            }

            HomeBars(x);
            Pump(x);
        });

        var after = Kinds(x.W, made);
        Assert.True(x.Autopilot.State == AutopilotState.Trip && !ReferenceEquals(x.Run, first), $"state {x.Autopilot.State}, stop {x.Autopilot.StopName}: {string.Join(" | ", arrows.Skip(left - 1).Select(a => $"{a.From}->{a.To}: {a.Why}"))}");
        Assert.True(Array.IndexOf(after, "logistics") >= 0 && Array.IndexOf(after, "logistics") < Array.LastIndexOf(after, "quest"), string.Join(",", after)); // the trip, then the quest again
        Assert.Equal(2, Kinds(x.W).Count(k => k == "quest"));
        Assert.Null(x.Autopilot.SubQuestOwed); // the cycle's check began it, so the way out does not begin it a third time
        Assert.Equal(5, Held(x, 6353)); // what the hunt gained is still hers
        Assert.Null(x.Autopilot.StopName);
        Assert.DoesNotContain(x.W.Lines, l => l.Contains("is set aside for one buff cycle, as a ground that fails her is", StringComparison.Ordinal));
    }

    [Fact]
    public void The_first_leave_on_the_fight_line_sets_the_quest_aside_by_name_as_a_ground_is_given_up()
    {
        var x = Climber(OnALine(50));
        ToTheFight(x);
        TuskerHealth(x, 1f);
        x.Rig.Caster.ManaRegenPerSecond = 0;
        x.Rig.Caster.StaminaRegenPerSecond = 0;

        // Under the 50% line of the fight's ground with the incoming over the heal she can pay and her health falling, the recall unpaid: the line's own arm leaves.
        var beat = 0;
        void Beat()
        {
            if (x.Autopilot.State == AutopilotState.Trip && x.Run is { Fight: not null, FightSteps: > 4 })
            {
                x.Rig.Caster.SetVitals(60, 0);
                x.Rig.Caster.SetHealth(Falling(ref beat));
                Hit(x, 10);
            }
            else
            {
                beat = 0;
                HomeBars(x);
            }

            Pump(x);
        }

        x.W.Run(x.Autopilot, a => a.StopName is not null || a.SubFightLeaves == 1, 6000, _ => Beat());
        Assert.True(x.Autopilot.SubFightLeaves == 1, $"state {x.Autopilot.State}, stop {x.Autopilot.StopName}: {Tail(x, 0)}");
        Assert.Contains(x.W.Lines, l => l.StartsWith($"autopilot quest: key={Key}: the leave of its fight on the fight line in cycle ", StringComparison.Ordinal) && l.Contains("(incoming-beats-heal): the quest fails by name and is set aside for one buff cycle, as a ground that fails her is", StringComparison.Ordinal));
        Assert.Single(x.W.Lines, l => l.StartsWith("survival: trip: leave: incoming-beats-heal: ", StringComparison.Ordinal) && l.EndsWith($"the quest station ends by name {Named}incoming-beats-heal; she goes home", StringComparison.Ordinal));

        // Set aside: home, and the ladder goes on without the quest (its fight on the rung's ground), with no second call and no stop of the run.
        x.W.Run(x.Autopilot, a => a.StopName is not null || a.State == AutopilotState.Fight, 6000, _ => Beat());
        Assert.True(x.Autopilot.State == AutopilotState.Fight && x.Autopilot.StopName is null, $"state {x.Autopilot.State}, stop {x.Autopilot.StopName}");
        Assert.Equal(1, Kinds(x.W).Count(k => k == "quest"));
        Assert.Equal((1, 1), (x.Autopilot.SubFightLeaves, x.Autopilot.Retreats));
        Assert.DoesNotContain(x.W.Lines, l => l.StartsWith("retreat: taken from ", StringComparison.Ordinal)); // the rung's own ground is not set aside: she was not on it
        Assert.True(x.Autopilot.HandOver.SetAside?.Any(a => a.Key == Key && a.SecondsLeft > 0) == true); // a call that gained nothing: a failure, set aside for one buff cycle
    }

    [Fact]
    public void A_hunt_that_gained_in_its_call_is_set_aside_at_the_first_leave_like_any_failure_and_keeps_what_it_gathered()
    {
        // Live, sprint 15 (2026-11-22 08:59:25): the Atlan wand's leave came at 15 of 16 Pyreal Motes, gained from 5 in that call, and the quest was given up for the run.
        var x = Climber(OnALine(50));
        ToTheFight(x);
        TuskerHealth(x, 1f);
        x.Rig.Caster.ManaRegenPerSecond = 0;
        x.Rig.Caster.StaminaRegenPerSecond = 0;
        var gave = false;
        var beat = 0;

        void Beat()
        {
            if (x.Autopilot.State == AutopilotState.Trip && x.Run is { Fight: not null, FightSteps: > 4 })
            {
                if (!gave)
                {
                    x.W.Trip.Own("Pyreal Mote", 6353, 0x80, 10); // the call's hunt gains one mote before the leave
                    gave = true;
                }

                x.Rig.Caster.SetVitals(60, 0);
                x.Rig.Caster.SetHealth(Falling(ref beat));
                Hit(x, 10);
            }
            else
            {
                beat = 0;
                HomeBars(x);
            }

            Pump(x);
        }

        x.W.Run(x.Autopilot, a => a.StopName is not null || a.SubFightLeaves == 1, 6000, _ => Beat());
        Assert.True(gave && x.Autopilot.SubFightLeaves == 1, $"gave {gave}, state {x.Autopilot.State}, stop {x.Autopilot.StopName}: {Tail(x, 0)}");
        Assert.Contains(x.W.Lines, l => l.StartsWith($"autopilot quest: key={Key}: the leave of its fight on the fight line in cycle ", StringComparison.Ordinal)
            && l.Contains("the quest fails by name and is set aside for one buff cycle, as a ground that fails her is; what its hunt gathered (1 of its hunted items held) stays in her packs", StringComparison.Ordinal));
        Assert.Single(x.W.Lines, l => l.StartsWith("survival: trip: leave: incoming-beats-heal: ", StringComparison.Ordinal) && l.EndsWith($"the quest station ends by name {Named}incoming-beats-heal; she goes home", StringComparison.Ordinal));
        Assert.DoesNotContain(x.W.Lines, l => l.Contains("held:incoming-beats-heal", StringComparison.Ordinal) || l.Contains("it is not set aside", StringComparison.Ordinal));

        // Set aside, as any failure is: home, and the ladder goes on without it for the buff cycle; no second call, no stop, and what the hunt gathered is still hers.
        x.W.Run(x.Autopilot, a => a.StopName is not null || a.State == AutopilotState.Fight, 6000, _ => Beat());
        Assert.True(x.Autopilot.State == AutopilotState.Fight && x.Autopilot.StopName is null, $"state {x.Autopilot.State}, stop {x.Autopilot.StopName}");
        Assert.Equal(1, Kinds(x.W).Count(k => k == "quest"));
        Assert.Equal(1, Held(x, 6353));
        Assert.True(x.Autopilot.HandOver.SetAside?.Any(a => a.Key == Key && a.SecondsLeft > 0) == true, string.Join(", ", x.Autopilot.HandOver.SetAside?.Select(a => a.Key) ?? []));
    }
}
