using System.Text.Json.Nodes;
using Lifestone.Client.Options;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The daily kill tasks (<c>--daily-quests</c>, <see cref="DailyQuests"/>): the files and the way to Kryst, the rule's calls, the giver's time left, the option, and the home pass over the scripted ACE and the dial
/// (<see cref="AutopilotMoveOnLoopTests.Climb"/>, as <c>KillTaskLadderTests</c>): off says nothing, report says and does nothing, on arms a due daily, and his wait sets it aside until his time.
/// </summary>
public sealed class DailyQuestsTests(ITestOutputHelper output)
{
    private const string Zahir = "zahir-elemental-kill-task";
    private const string Massein = "massein-mosswart-kill-task";
    private const string Rothe = "rothe-tumerok-kill-task";
    private const string Barracks = "tusker-barracks";
    private const string Armory = "tusker-armory";
    private const string Tabernacle = "auto-malignant-tabernacle-536c";
    private const string Holding = "kryst-mosswart-holding";
    private const string Siege = "dryreach-tumerok-siege";
    private const string RotheStart = "Track down and slay 25 of the Tumerok Gladiators for me, and I will reward you for your aid in the defense of Dryreach.";
    private const string RotheWait = "The Queen thanks you for your assistance in the defense of Dryreach.";
    private const string RotheTimeLeft = "You may complete this quest again in 19h 59m 3s.";
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("aidene-iron-spined-chittick-kill-task", 31645u, "Aidene", 50, 22506u, "Iron Spined Chittick", "island", 59_000_000L, "tusker-island-chitticks", 53)]
    [InlineData(Zahir, 33967u, "Zahir", 25, 5712u, "Inferno|Caustic|Hyem|Synnast", "stonehold", 30_000_000L, Tabernacle, 45)]
    [InlineData(Massein, 35606u, "Corporal Massein", 40, 35389u, "Mosswart Townsfolk", "kryst", 15_000_000L, Holding, 35)]
    [InlineData(Rothe, 32650u, "Lieutenant Rothe", 25, 227u, "Tumerok Gladiator", "dryreach", null, Siege, 40)]
    [InlineData("oorjit-crystalline-wisp-kill-task", 40103u, "Oorjit", 100, 40127u, "Shivering Crystalline Wisp|Corroding Crystalline Wisp|Voltaic Crystalline Wisp|Crystalline Wisp|Incalescent Crystalline Wisp", "crystalline-crag", null, "crystalline-portal-70", 80)]
    public void Each_daily_file_loads_and_its_steps_resolve(string key, uint giver, string giverName, int count, uint target, string counted, string? place, long? fixedXp, string ground, int floor)
    {
        var q = QuestCatalog.Get(key);
        Assert.True(DailyQuests.Is(key));
        Assert.Equal((giver, giverName), (q.Giver!.Wcid!.Value, q.Giver.Name));
        Assert.Equal([QuestStepKind.Go, QuestStepKind.Talk, QuestStepKind.Kill, QuestStepKind.Go, QuestStepKind.Talk], q.Steps.Select(s => s.Kind));
        Assert.Equal(72000, q.TimerSeconds);
        Assert.Equal(new QuestLevel(floor, null) { EarlyHunt = key switch
        {
            Massein => new EarlyHunt(45, 170, "electric", 5, 1320),
            "aidene-iron-spined-chittick-kill-task" => new EarlyHunt(90, 220, "pierce", 6, 1320) { CompanionWcid = 22747 },
            _ => null,
        } }, q.Level);
        Assert.Equal(fixedXp, q.Experience!.Amount);

        var arm = q.Steps[1];
        Assert.NotNull(arm.Expect.Reply);
        Assert.NotNull(arm.ArmedReply);
        Assert.NotNull(arm.WaitReply);
        Assert.Equal(q.Done.Reply, q.Steps[4].Expect.Reply);

        var kill = q.Steps[2];
        Assert.Equal((count, target, QuestReads.TaskComplete), (kill.Count!.Value, kill.Target!.Wcid!.Value, kill.Expect.Reply));
        Assert.Equal(counted.Split('|'), kill.CountedNames);
        Assert.Equal(ground, kill.Ground);
        Assert.Null(kill.Todo);
        Assert.Equal(ground == Tabernacle ? 18 : (int?)null, kill.HuntDepth);
        Assert.Equal(ground == Tabernacle ? GeneratedGrounds.AutoGroundFrom : null, kill.GroundFrom); // the Tabernacle is auto-ground's: a run reads it with --autopilot-grounds-dir
        Assert.DoesNotContain(q.Todos, t => t.StartsWith("TODO(m6-daily-band-floor)", StringComparison.Ordinal));
        Assert.Equal(ground, new LadderKillTask(q).Ground);

        foreach (var go in new[] { q.Steps[0], q.Steps[3] })
        {
            Assert.Equal(giver, q.Steps[go.Index + 1].Target!.Wcid!.Value);
            if (key == Zahir)
            {
                Assert.Null(go.Target);
                Assert.Equal(0x64D50139u, go.Place!.Cell);
                Assert.NotNull(go.Place.Point);
            }
            else
            {
                Assert.Equal(giver, go.Target!.Wcid!.Value);
            }
            var landblock = (ushort)(go.Place!.Cell >> 16);
            var at = TravelRoutes.Default.PlacesAt(landblock).SingleOrDefault()?.Key;
            Assert.True(place == at, $"{key}: the giver's landblock 0x{landblock:X4} is in {at ?? "no travel place"}");
        }
    }

    [Fact]
    public void Kryst_is_a_travel_place_with_the_Town_Networks_way_there_and_home()
    {
        var routes = TravelRoutes.Default;
        Assert.Contains(routes.Places, p => p.Key == "kryst" && p.Landblocks.SequenceEqual([(ushort)0xE822, (ushort)0xE922])); // the arrival and the return portal; Corporal Massein
        Assert.Contains(routes.Edges, e => e.Key == "network-to-kryst" && e.From == "town-network" && e.To == "kryst" && e.Wcid == 42850);
        Assert.Contains(routes.Edges, e => e.Key == "kryst-to-network" && e.From == "kryst" && e.To == "town-network" && e.Wcid == 43067);
        var home = routes.WayHomeFrom("kryst", 80);
        output.WriteLine(home.ToString());
        Assert.NotNull(home.WayHome);
        Assert.Equal(["kryst-to-network", "network-to-holtburg"], home.WayHome!.Steps.Select(s => s.Edge.Key));
    }

    /// <summary>A daily as the scenario tests carry it: Lieutenant Rothe's file with its hunt on a ground the catalog has (the Barracks, its Tusker Guards counted) and no band floor.</summary>
    private static Quest Built(int min = 1)
    {
        var q = QuestCatalog.Get(Rothe);
        return q with
        {
            Level = new QuestLevel(min, null),
            Steps = [.. q.Steps.Select(s => s.Kind == QuestStepKind.Kill ? s with { Ground = Barracks, Todo = null, Target = new QuestThing(1629, "Tusker Guard"), Counts = [] } : s)],
        };
    }

    public static TheoryData<string, int, bool, DailyCall> Calls => new()
    {
        { "never done, in its band", 80, false, DailyCall.Take },
        { "under the band", 60, false, DailyCall.OutOfBand },
        { "on its timer", 80, true, DailyCall.NotDue },
    };

    [Theory]
    [MemberData(nameof(Calls))]
    public void The_rule_reads_the_timer_the_band_then_the_ground(string why, int level, bool done, DailyCall expected)
    {
        var q = Built(min: 77);
        var timers = new QuestTimers("Test");
        if (done)
        {
            timers.Complete(q, Now.AddHours(-1), QuestTimers.HowReply);
        }

        var read = DailyQuests.Judge(q, level, timers, Now);
        output.WriteLine($"{why}: {read.Line(DailyQuestMode.Report, level)}");
        Assert.Equal(expected, read.Call);
        Assert.Equal(expected == DailyCall.NotDue ? Now.AddHours(19) : null, read.DueAt);
        Assert.Contains($"call={read.Word} would={(read.Takes ? "arm" : "skip")}: ", read.Line(DailyQuestMode.Report, level), StringComparison.Ordinal);

        var plain = AutopilotPlain.Daily(read, level, Now);
        output.WriteLine(plain);
        Assert.Null(AutopilotPlain.Jargon(plain));
    }

    [Fact]
    public void A_real_daily_whose_ground_the_run_lacks_is_set_aside_by_name_and_the_others_are_taken()
    {
        var timers = new QuestTimers("Test");
        foreach (var q in DailyQuests.All)
        {
            var read = DailyQuests.Judge(q, 90, timers, Now);
            output.WriteLine($"{q.Key}: {read.Call}: {read.Why}");
            if (q.Key == Zahir)
            {
                Assert.Equal(DailyCall.NoGround, read.Call); // no --autopilot-grounds-dir in a test: the catalog holds no generated ground
                Assert.Contains($"unknown: {Tabernacle} has no ground profile", read.Why, StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(DailyCall.Take, read.Call);
            }

            var plain = AutopilotPlain.Daily(read, 90, Now);
            output.WriteLine(plain);
            Assert.Null(AutopilotPlain.Jargon(plain));
        }
    }

    [Theory]
    [InlineData(Massein, Holding, "network-to-kryst", 0xEB1Du, 3)] // round the sea: TownNetworkWalkDatTests.The_walk_to_the_Mosswart_holding_goes_round_the_sea_by_its_via_points
    [InlineData(Rothe, Siege, "network-to-dryreach", 0xDA74u, 0)]
    public void Each_outdoor_daily_resolves_to_its_ground_and_its_route_of_portals_then_on_foot(string key, string groundKey, string lastHop, uint landblock, int vias)
    {
        var ground = GroundCatalog.Get(QuestCatalog.Get(key).Steps.Single(s => s.Kind == QuestStepKind.Kill).Ground!);
        Assert.Equal((groundKey, GroundKind.Outdoor), (ground.Key, ground.Kind));
        Assert.Contains((ushort)landblock, ground.Landblocks);
        Assert.Null(ground.Entry);

        var input = new RungRouteInput(ground, RungDirection.Out, RungWhere.Home, "holtburg", 80, true, true, true, PortalTie.Unknown, false);
        var way = AutopilotTravelRule.Out(input, true, TravelRoutes.Default);
        output.WriteLine($"{way.WayName}: {way.Reason}");
        Assert.Equal(TravelWay.RungChange, way.Way);
        var plan = RungRoute.Decide(input, TravelRoutes.Default);
        output.WriteLine(plan.Why);
        Assert.Null(plan.Stop);
        Assert.Equal(["hop:holtburg-to-network", $"hop:{lastHop}", .. Enumerable.Range(1, vias).Select(i => $"run:via-{i}"), "run:arrival"], plan.Legs.Select(l => l.KindName + ":" + l.Label));
        Assert.Equal(ground.Arrival.Cell, plan.Legs[^1].Cell);
        Assert.True(ground.InLandblocks(plan.Legs[^1].Cell)); // the rung change's check after it: present in the ground's landblocks
    }

    [Fact]
    public void The_early_hunt_survives_compilation_and_bad_thresholds_are_refused()
    {
        var quest = QuestCatalog.Get(Massein);
        var file = Massein + ".json";
        var json = ErrandCompiler.Json(quest);
        Assert.Equal(quest.Level, QuestCatalog.Parse(file, json).Level);
        void Refuse(string field, JsonNode value)
        {
            var bad = JsonNode.Parse(json)!;
            bad["level"]!["early_hunt"]![field] = value;
            Assert.Contains("early_hunt." + field, Assert.Throws<QuestFileException>(() => QuestCatalog.Parse(file, bad.ToJsonString())).Message, StringComparison.Ordinal);
        }

        Refuse("before_level", 35);
        Refuse("bolt_element", "unknown");
        Refuse("spell_level", 99);
        Refuse("health", 0);
        Refuse("protection_seconds", 0);
        Refuse("companion_wcid", 0);
        var mixed = QuestCatalog.Get("aidene-iron-spined-chittick-kill-task");
        Assert.Equal(mixed.Level, QuestCatalog.Parse(mixed.Key + ".json", ErrandCompiler.Json(mixed)).Level);
    }

    [Fact]
    public void Early_hunting_checks_the_mage_and_every_piece_after_the_home_pass()
    {
        var hunt = QuestCatalog.Get(Massein).Level!.EarlyHunt!;
        var r = new WorldActionRig();
        var bolt = WarSpellData.BoltLineIds["electric"][4];
        var heal = ScriptedCaster.HealLine.Spells[4].Id;
        string[] names = ["Armor Self", "Bludgeon Protection Self", "Impenetrability", "Bludgeon Bane", .. ArmourBanes.Names];
        uint[] known = [bolt, heal, .. names.Select(n => BuffProfiles.Climber.LineNamed(n)!.Spells[4].Id)];
        var caster = new ScriptedCaster(r, 400, 200, lines: [.. ArenaProfile.Lines, .. ArmourBanes.Lines, ScriptedCaster.HealLine], known: known, lifeMagicRanks: 200) { ManaRegenPerSecond = 40 };
        caster.Table[bolt] = caster.Table[heal] with { Id = bolt, Name = "Lightning Bolt V" };
        var ledger = new ArmourBuffLedger();
        ledger.MarkSeeded();
        var cycle = new BuffCycle(r.Api, r.H.State, caster.Table, new BuffOptions(), r.H.Log, ledger, null, BuffProfiles.Climber);
        double Now() => r.H.R.Clock.Now;
        string? Refusal() => DailyHuntReadiness.Refusal(hunt, r.H.State, cycle, Now(), caster.Table, 0.90);

        Assert.Contains("armour", Refusal(), StringComparison.Ordinal);
        foreach (var piece in caster.PieceGuids)
        {
            r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, piece, new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [28] = 100 } }));
        }

        r.Tick();
        Assert.Contains("Armor Self", Refusal(), StringComparison.Ordinal);
        Assert.True(DailyHuntReadiness.NeedsUpgrade(hunt, cycle, Now()));
        Assert.True(cycle.Start(Now()));
        var status = BuffStatus.Running;
        while (status == BuffStatus.Running && Now() < 600)
        {
            r.Tick(0.25);
            caster.Pump();
            r.Tick();
            status = cycle.Step(Now());
        }

        Assert.Equal(BuffStatus.Done, status);
        Assert.Null(Refusal());
        Assert.False(DailyHuntReadiness.NeedsUpgrade(hunt, cycle, Now()));
        caster.SetHealth(169);
        r.Tick();
        Assert.Contains("health", Refusal(), StringComparison.Ordinal);
        caster.SetHealth(170);
        r.Tick();
        foreach (var spell in new[] { bolt, heal })
        {
            var info = caster.Table[spell];
            caster.Table[spell] = info with { Power = 1000 };
            Assert.Contains(spell == bolt ? "Lightning Bolt" : "Heal Self", Refusal(), StringComparison.Ordinal);
            caster.Table[spell] = info;
        }

        const string bane = "Flame Bane";
        var spells = BuffProfiles.Climber.LineNamed(bane)!.Spells;
        var boot = caster.PieceGuids[^1];
        ledger.Forget(boot, bane);
        Assert.Contains(bane, Refusal(), StringComparison.Ordinal);
        ledger.RecordRemaining(boot, bane, spells[3].Id, 1500, Now());
        Assert.Contains(bane, Refusal(), StringComparison.Ordinal);
        ledger.RecordRemaining(boot, bane, spells[4].Id, 1319, Now());
        Assert.Contains(bane, Refusal(), StringComparison.Ordinal);
        ledger.RecordRemaining(boot, bane, spells[4].Id, 1320, Now());
        Assert.Null(Refusal());
    }

    /// <summary>One who swings is asked for no spell by name, only for what the rating says of his swing (<c>SwordsmanRatingDatTests</c>).</summary>
    [Fact]
    public void Early_hunting_asks_one_who_swings_for_no_spell_by_name()
    {
        var hunt = QuestCatalog.Get(Massein).Level!.EarlyHunt!;
        var r = new WorldActionRig();
        var caster = new ScriptedCaster(r, 400, 200, lines: [.. ArenaProfile.Lines, .. ArmourBanes.Lines, ScriptedCaster.HealLine], known: [], lifeMagicRanks: 200);
        var ledger = new ArmourBuffLedger();
        ledger.MarkSeeded();
        var cycle = new BuffCycle(r.Api, r.H.State, caster.Table, new BuffOptions(), r.H.Log, ledger, null, BuffProfiles.Climber);
        string? Refusal() => DailyHuntReadiness.Refusal(hunt, r.H.State, cycle, r.H.R.Clock.Now, caster.Table, 0.90);
        foreach (var piece in caster.PieceGuids)
        {
            r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, piece, new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [28] = 100 } }));
        }

        r.Tick();
        Assert.Equal("she needs a reliable Lightning Bolt V or higher", Refusal());
        r.H.State.Policy = Policies.Swordsman();
        Assert.Equal("she needs a fight estimate for the hunt", Refusal());
        caster.SetHealth(169);
        r.Tick();
        Assert.Equal("she has 169 health and needs 170", Refusal());
    }

    [Theory]
    [InlineData(0.60, 0.596, true)]
    [InlineData(0.59, 0.80, false)]
    [InlineData(0.80, 0.515, false)]
    public void The_mixed_hunt_needs_repeatable_bolts_and_a_likely_opener(double bolt, double life, bool ready) =>
        Assert.Equal(ready, DailyHuntReadiness.CanLand(bolt, life));

    [Fact]
    public void Mixed_hunting_checks_both_capacity_and_current_health_after_a_buff_raises_the_maximum()
    {
        var hunt = QuestCatalog.Get("aidene-iron-spined-chittick-kill-task").Level!.EarlyHunt!;
        Assert.Null(DailyHuntReadiness.HealthRefusal(hunt, 217, 224));
        Assert.NotNull(DailyHuntReadiness.HealthRefusal(hunt, 218, 218));
        Assert.NotNull(DailyHuntReadiness.HealthRefusal(hunt, 199, 224));
    }

    [Fact]
    public void Aidene_checks_level_then_waits_twenty_hours_after_payment()
    {
        var quest = QuestCatalog.Get("aidene-iron-spined-chittick-kill-task");
        var timers = new QuestTimers("Test");
        Assert.Equal(DailyCall.OutOfBand, DailyQuests.Judge(quest, 52, timers, Now).Call);
        Assert.Equal(DailyCall.NotReady, DailyQuests.Judge(quest, 53, timers, Now).Call);
        Assert.Equal(DailyCall.NotReady, DailyQuests.Judge(quest, 89, timers, Now, _ => "missing blade protection").Call);
        Assert.Equal(DailyCall.Take, DailyQuests.Judge(quest, 55, timers, Now, _ => null).Call);
        Assert.Equal(DailyCall.Take, DailyQuests.Judge(quest, 90, timers, Now).Call);
        timers.Complete(quest, Now, QuestTimers.HowReply);
        Assert.Equal(DailyCall.NotDue, DailyQuests.Judge(quest, 91, timers, Now.AddHours(20).AddSeconds(-1)).Call);
        Assert.Equal(DailyCall.Take, DailyQuests.Judge(quest, 91, timers, Now.AddHours(20)).Call);
    }

    [Fact]
    public void Massein_rechecks_readiness_from_35_before_the_usual_window_and_Zahir_still_waits_for_45()
    {
        var timers = new QuestTimers("Test");
        var massein = QuestCatalog.Get(Massein);
        var zahir = QuestCatalog.Get(Zahir);
        Assert.Equal(DailyCall.OutOfBand, DailyQuests.Judge(massein, 34, timers, Now, _ => throw new InvalidOperationException()).Call);
        Assert.Null(RungOwner.KillTaskRefusal(LadderLoader.WarMage, Holding, 35, out _, dailyArmed: true));
        Assert.Equal(DailyCall.NotReady, DailyQuests.Judge(massein, 35, timers, Now).Call);
        foreach (var level in new[] { 35, 39, 44 })
        {
            var hold = DailyQuests.Judge(massein, level, timers, Now, _ => "she needs Flame Bane V in effect");
            Assert.Equal(DailyCall.NotReady, hold.Call);
            Assert.Contains("call=not-ready would=skip", hold.Line(DailyQuestMode.Report, level), StringComparison.Ordinal);
            Assert.Contains("Flame Bane", AutopilotPlain.Daily(hold, level, Now), StringComparison.Ordinal);
            Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.Daily(hold, level, Now)));
            Assert.True(DailyQuests.Judge(massein, level, timers, Now, _ => null).Takes);
        }

        timers.Complete(massein, Now.AddHours(-1), QuestTimers.HowReply);
        Assert.Equal(DailyCall.NotDue, DailyQuests.Judge(massein, 35, timers, Now, _ => throw new InvalidOperationException()).Call);
        timers = new QuestTimers("Test");
        Assert.Equal(DailyCall.OutOfBand, DailyQuests.Judge(zahir, 44, timers, Now).Call);
        Assert.Equal(DailyCall.Take, DailyQuests.Judge(massein, 45, timers, Now).Call);
        Assert.Null(RungOwner.KillTaskRefusal(LadderLoader.WarMage, Holding, 45, out _, dailyArmed: true));
        Assert.Equal(DailyCall.NoGround, DailyQuests.Judge(zahir, 45, timers, Now).Call);
    }

    [Fact]
    public void Zahirs_ground_is_auto_grounds_Tabernacle_and_a_run_without_it_refuses_the_hunt_by_name()
    {
        Assert.True(GeneratedGrounds.IsDungeonKey(Tabernacle));
        Assert.False(GeneratedGrounds.IsDungeonKey(Holding)); // a hand profile's key has no landblock: the loader takes it from the catalog only
        Assert.Null(GroundCatalog.TryGet(Tabernacle));
        var refused = RungOwner.KillTaskRefusal(LadderLoader.WarMage, Tabernacle, 80, out _, false, dailyArmed: true);
        Assert.Equal($"unknown: {Tabernacle} has no ground profile", refused);
    }

    [Theory]
    [InlineData(Holding)]
    [InlineData(Siege)]
    public void A_dailys_outdoor_ground_is_refused_unless_the_daily_is_armed_under_on(string groundKey)
    {
        var ladder = LadderLoader.WarMage;
        var unarmed = RungOwner.KillTaskRefusal(ladder, groundKey, 80, out var noGate);
        output.WriteLine(unarmed);
        Assert.StartsWith($"portal: {groundKey}'s profile has no entry portal", unarmed, StringComparison.Ordinal); // as before: an outdoor ground has no entry
        Assert.Null(noGate);

        Assert.Null(RungOwner.KillTaskRefusal(ladder, groundKey, 80, out var gate, false, dailyArmed: true));
        Assert.NotNull(gate);
        Assert.Equal(RungOwner.TrialGate(ladder, ladder.Rungs.First(r => r.Band.Holds(80))), gate); // her own band's gate
    }

    [Fact]
    public void With_the_option_off_nothing_changes()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        foreach (var off in new[] { Parse("--autopilot-job=level-up"), Parse("--daily-quests=off", "--autopilot-job=level-up"), Parse("--daily-quests=report", "--autopilot-job=level-up") })
        {
            Assert.DoesNotContain(off.KillTasks, t => DailyQuests.Is(t.Key) || t.DailyOn); // no daily is carried, and no kill task is admitted by the daily rule
        }

        Assert.All(DailyQuests.All, q => Assert.False(new LadderKillTask(q).DailyOn)); // a kill task is the daily rule's only when the option builds it

        // An outdoor ground whose routes take no portal walks from home, as before.
        var outskirts = GroundCatalog.Get("holtburg-outskirts");
        var way = AutopilotTravelRule.Out(new RungRouteInput(outskirts, RungDirection.Out, RungWhere.Home, "holtburg", 6, true, true, true, PortalTie.Unknown, false), true, TravelRoutes.Default);
        Assert.Equal(TravelWay.DenTravel, way.Way);

        var on = Parse("--daily-quests=on", "--autopilot-job=level-up");
        Assert.All(on.KillTasks.Where(t => DailyQuests.Is(t.Key)), t => Assert.True(t.DailyOn));
        Assert.Equal(DailyQuests.Keys.Order(), on.KillTasks.Where(t => DailyQuests.Is(t.Key)).Select(t => t.Key).Order());
    }

    [Theory]
    [InlineData("You may complete this quest again in 19h 59m 3s.", 0, 19, 59, 3)]
    [InlineData("You may complete this quest again in 1d 2h.", 1, 2, 0, 0)]
    [InlineData("You may complete this quest again in 45s.", 0, 0, 0, 45)]
    [InlineData("You may complete this quest again in 7m 1s.", 0, 0, 7, 1)]
    public void The_givers_time_left_is_read_as_ACE_writes_it(string line, int d, int h, int m, int s) =>
        Assert.Equal(new TimeSpan(d, h, m, s), DailyQuests.TimeLeft(line));

    [Theory]
    [InlineData("You may complete this quest again in .")]
    [InlineData("The Queen thanks you for your assistance in the defense of Dryreach.")]
    public void A_line_with_no_time_left_reads_none(string line) => Assert.Null(DailyQuests.TimeLeft(line));

    [Fact]
    public void The_givers_time_left_sets_the_next_due_time_and_a_second_read_of_it_is_not_a_second_round()
    {
        var q = QuestCatalog.Get(Rothe);
        var timers = new QuestTimers("Test");
        var left = new TimeSpan(19, 59, 3);
        var first = timers.DueIn(q, Now, left);
        Assert.Equal((Now + left + TimeSpan.FromSeconds(1), 1, QuestTimers.HowServerStamp), (first.NextDue!.Value, first.Completions, first.How));
        Assert.Equal(first.NextDue!.Value.AddSeconds(-72000), first.LastCompleted);
        Assert.False(timers.IsDue(q, Now.AddHours(19)));
        Assert.True(timers.IsDue(q, first.NextDue!.Value));

        var again = timers.DueIn(q, Now.AddSeconds(30), left - TimeSpan.FromSeconds(30));
        Assert.Equal((first.NextDue, 1), (again.NextDue, again.Completions)); // the same round's line read again
    }

    [Fact]
    public void The_option_is_off_by_default_and_reads_report_and_on_and_each_daily_has_its_own_line_in_the_settings_file()
    {
        static AutopilotOptions Parse(params string[] args) => AutopilotOptions.FromArguments(CommandLineArgument.ParseAll(args));
        Assert.Equal(DailyQuestMode.Off, new AutopilotOptions().DailyQuests);
        Assert.Equal(DailyQuestMode.Off, Parse("--daily-quests=off").DailyQuests);
        Assert.Equal(DailyQuestMode.Report, Parse("--daily-quests=report").DailyQuests);
        var on = Parse("--daily-quests=on", "--autopilot-job=level-up");
        Assert.Equal(DailyQuestMode.On, on.DailyQuests);
        Assert.Empty(on.Errors);
        Assert.Equal(DailyQuests.Keys.Count, on.KillTasks.Count(t => DailyQuests.Is(t.Key))); // every daily names its ground: each is carried
        Assert.Contains("--daily-quests: 'soon' is not off, report or on", Parse("--daily-quests=soon").Errors);
        Assert.Contains(DailyQuests.Option, OptionCatalog.Registry.Names);
        Assert.Equal(DailyQuests.Option, AutopilotOptions.DailyQuestsOption);

        Assert.All(DailyQuests.All, q => Assert.False(AutopilotSettingsFile.IsKillTask(q), q.Key));
        var defaults = AutopilotSettingsFile.QuestDefaults().ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        Assert.All(DailyQuests.Keys, k => Assert.Equal(
            AutopilotQuestUse.Auto, defaults[k]));
    }

    private AutopilotGroundRules? _file; // a test's settings file: her quest picks then go by its [Quests] words

    private (AutopilotMoveOnLoopTests.Climb Climb, List<StationSpec> Talks) Climb(DailyQuestMode mode, LadderKillTask? task, params string[] giverLines)
    {
        var c = new AutopilotMoveOnLoopTests.Climb(output, tripFirst: false, level: 55, withOptions: o => o with { DailyQuests = mode, KillTasks = task is null ? [] : [task], LadderQuests = o.LadderQuests || _file is not null, GroundRules = _file ?? o.GroundRules });
        c.World.Quests = new QuestTimers("Test");
        foreach (var key in new[] { Barracks, Armory })
        {
            foreach (var line in GroundCatalog.Get(key).Supplies.Stock)
            {
                c.World.Trip.Own(line.Name, line.Wcid, VendorRig.MiscType, 1, (ushort)line.Keep);
            }
        }

        var talks = new List<StationSpec>();
        var prior = c.World.Factory.Script;
        c.World.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Quest)
            {
                return prior?.Invoke(spec);
            }

            talks.Add(spec);
            return new ScriptedRun(spec.Name, step =>
            {
                if (step == 0)
                {
                    foreach (var line in giverLines)
                    {
                        c.World.Trip.Vendor.R.Raw(AceWireWriters.ServerMessage(line, 0));
                    }

                    var home = c.Ground.Home;
                    c.World.Trip.Vendor.StandAt(home.LifestoneCell, home.LifestonePoint);
                }

                return step >= 3 ? ScenarioStatus.Succeeded : null;
            }, () => $"key={Rothe} from=home steps=2/5 done=partial xp=+0 reward_line=0 timer=none ok=yes fail=none steps=0-1");
        };
        return (c, talks);
    }

    private IReadOnlyList<string> DailyLines(AutopilotMoveOnLoopTests.Climb c)
    {
        IReadOnlyList<string> lines = [.. c.Lines.Where(l => l.StartsWith(DailyQuests.LinePrefix, StringComparison.Ordinal))];
        output.WriteLine(string.Join(Environment.NewLine, lines));
        return lines;
    }

    /// <summary>The way out's rung read at her level: the home pass is behind her (it comes before it, in the travel out).</summary>
    private static bool WayOutRead(AutopilotMoveOnLoopTests.Climb c) => c.Lines.Any(l => l.StartsWith("ladder: rung: asked by the way out: level=55 ", StringComparison.Ordinal));

    [Fact]
    public void Off_the_home_pass_reads_no_daily_and_arms_nothing()
    {
        var (c, talks) = Climb(DailyQuestMode.Off, null);
        c.Press();
        c.Run(WayOutRead, frames: 6000);
        c.Print();

        Assert.True(WayOutRead(c), "she reached the way out");
        Assert.Empty(DailyLines(c));
        Assert.Empty(talks);
    }

    [Fact]
    public void Report_the_home_pass_logs_each_daily_and_does_nothing()
    {
        var task = new LadderKillTask(Built());
        var (c, talks) = Climb(DailyQuestMode.Report, task, RotheStart);
        c.Press();
        c.Run(WayOutRead, frames: 6000);
        c.Print();

        Assert.True(WayOutRead(c), "she reached the way out");
        Assert.Empty(talks); // no talk: report arms nothing, even the one the rule would take
        Assert.Equal(KillTaskPhase.Unread, task.Phase);
        var lines = DailyLines(c);
        Assert.Contains(lines, l => l.Contains($"mode=report key={Rothe} level=55 call=take would=arm: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains($"mode=report key={Zahir} level=55 call=no-ground would=skip: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains($"mode=report key={Massein} level=55 call=take would=arm: ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains(" does=", StringComparison.Ordinal));
    }

    [Fact]
    public void On_a_due_daily_is_armed_from_home_and_its_hunt_takes_her_to_its_ground()
    {
        var task = new LadderKillTask(Built());
        var (c, talks) = Climb(DailyQuestMode.On, task, RotheStart);
        c.Press();
        c.Run(x => x.FightsOn(Barracks), frames: 6000);
        c.Print();

        var arm = Assert.Single(talks);
        Assert.Equal((Rothe, JourneyPlans.FromHome, "0-1"), (arm.Arguments[JourneyPlans.QuestArgument], arm.Arguments[JourneyPlans.FromArgument], arm.Arguments[JourneyPlans.StepsArgument]));
        Assert.Equal((KillTaskPhase.Armed, 0), (task.Phase, task.Counter));
        Assert.True(c.FightsOn(Barracks), "she hunts the daily's ground after the arm");
        var lines = DailyLines(c);
        Assert.Contains(lines, l => l.Contains($"mode=on key={Rothe} level=55 call=take does=arm: ", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains($"mode=on key={Rothe} level=55 call=in-round: ", StringComparison.Ordinal)); // the next home pass leaves the armed round to the kill task's rule
        Assert.Empty(c.Stopped);
    }

    /// <summary>
    /// Her settings file's levels for a daily, under <c>daily_quests = on</c>: a due daily is armed at a level its line holds (<c>auto</c>, or a range with the level in it) and left alone, as call <c>settings</c>, at a level it does not
    /// (<c>command</c>, <c>off</c>, a range she is outside of). The home pass names the call and arms nothing.
    /// </summary>
    [Theory]
    [InlineData("auto", true)]
    [InlineData("50-60", true)]
    [InlineData("77-80", false)]
    [InlineData("command", false)]
    [InlineData("off", false)]
    public void With_her_settings_file_the_dailys_levels_decide_whether_a_due_daily_is_armed(string word, bool arms)
    {
        _file = AutopilotGroundRules.Of("Autopilot-Test.ini", AutopilotSettingsFile.Parse($"[Grounds]\n{Armory} = auto\n[Quests]\n{Rothe} = {word}\n").Settings);
        var task = new LadderKillTask(Built());
        var (c, talks) = Climb(DailyQuestMode.On, task, RotheStart);
        c.Press();
        c.Run(x => arms ? x.FightsOn(Barracks) : DailyLines(x).Any(l => l.Contains($"key={Rothe} level=55 call=settings does=skip: ", StringComparison.Ordinal)), frames: 6000);
        c.Print();

        Assert.Empty(c.Stopped);
        var lines = DailyLines(c);
        if (arms)
        {
            Assert.Equal("0-1", Assert.Single(talks).Arguments[JourneyPlans.StepsArgument]);
            Assert.Contains(lines, l => l.Contains($"key={Rothe} level=55 call=take does=arm: ", StringComparison.Ordinal));
        }
        else
        {
            Assert.Empty(talks);
            Assert.Equal(KillTaskPhase.Unread, task.Phase);
            Assert.Contains(lines, l => l.Contains($"key={Rothe} level=55 call=settings does=skip: settings:", StringComparison.Ordinal));
        }
    }

    /// <summary>A fight refused because the weapon lies in a pack is the hands' fault: the recovery table takes it, and the ground is not given up.</summary>
    [Fact]
    public void A_hunt_refused_for_an_empty_hand_does_not_set_a_kill_tasks_ground_aside()
    {
        var (c, _) = Climb(DailyQuestMode.On, new LadderKillTask(Built()), RotheStart);
        var prior = c.World.Factory.Script;
        c.World.Factory.Script = spec => spec.Kind == StationKinds.DenFight && c.Ground.Key == Barracks
            ? new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => string.Empty) { Failure = RoleHands.NoWeaponHeld + ": scripted" }
            : prior?.Invoke(spec);
        c.Press();
        c.Run(x => x.Options.ApproachHolds.GivenUpOf(Barracks) is not null || x.Lines.Any(l => l.StartsWith("autopilot recovery: ", StringComparison.Ordinal)), frames: 9000);

        Assert.Contains(c.Lines, l => l.StartsWith("autopilot recovery: reason=NoWeaponHeld fix=wield-weapon after fight:", StringComparison.Ordinal));
        Assert.Null(c.Options.ApproachHolds.GivenUpOf(Barracks));
    }

    [Theory]
    [InlineData(true, false)] // a daily, the way there
    [InlineData(false, false)] // the same task as any other kill task: one rule for every kill task
    [InlineData(true, true)] // the hunt there
    public void A_failed_way_to_or_hunt_on_a_kill_tasks_ground_sets_the_ground_aside_once_and_the_climb_goes_on(bool daily, bool hunt)
    {
        // the live run of 2026-12-10 01:50:08 UTC: the walk to the Mosswart holding failed (run:arrival), the station's two recoveries were spent and the climb stopped
        var task = new LadderKillTask(Built()) { DailyOn = daily };
        var (c, talks) = Climb(DailyQuestMode.On, task, RotheStart);
        var failed = 0;
        var prior = c.World.Factory.Script;
        c.World.Factory.Script = spec =>
        {
            if (!hunt && spec.Kind == StationKinds.RungChange && spec.Arguments.GetValueOrDefault(RungChangeStation.DirectionArgument) == "out" && c.Ground.Key == Barracks && failed == 0)
            {
                failed++;
                return new ScriptedRun(spec.Name, step => step >= 2 ? ScenarioStatus.Failed : null, () => $"ground={Barracks} route=by-facility-hub ok=no fail=run:arrival direction=out") { Failure = "run: travel to the front: no path" };
            }

            if (hunt && spec.Kind == StationKinds.DenFight && c.Ground.Key == Barracks && failed == 0)
            {
                failed++;
                return new ScriptedRun(spec.Name, step => step >= 2 ? ScenarioStatus.Failed : null, () => "kills=0 fail=fight:scripted") { Failure = "fight: scripted" };
            }

            return prior?.Invoke(spec);
        };
        c.Press();
        c.Run(x => x.Logic.Scenario is { State: AutopilotState.Fight } && x.Ground.Key != Barracks, frames: 9000);
        c.Print();

        var holds = c.Options.ApproachHolds;
        var kind = hunt ? GroundFailure.HuntFailed : GroundFailure.TripOutFailed;
        Assert.Single(talks);
        Assert.Equal(1, failed);
        Assert.NotNull(holds.GivenUpOf(Barracks)); // the ground is given up once, for one buff cycle, in the one store
        Assert.Equal(kind, holds.KindOf(Barracks));
        Assert.InRange(holds.MinutesLeft(Barracks) ?? 0, 1, (int)(SetAsides.CycleSeconds / 60)); // the run went on after the give-up: the minutes left are what the cycle has not spent
        Assert.Equal((KillTaskPhase.Armed, 0), (task.Phase, task.Counter)); // the counter kept
        Assert.Contains(c.Lines, l => l.Contains($"{LadderKillTask.LinePrefix}key={Rothe} set-aside: the task's {(hunt ? "hunt on" : "way to")} {Barracks} failed", StringComparison.Ordinal));
        Assert.Single(c.Lines, l => l.StartsWith($"ladder: calibration miss: ground={Barracks} ", StringComparison.Ordinal) && l.Contains($" kind={kind.Token()}: ", StringComparison.Ordinal));
        Assert.DoesNotContain(c.Lines, l => l.Contains("autopilot recovery after travel:rung-change", StringComparison.Ordinal) || l.Contains("autopilot recovery after fight", StringComparison.Ordinal)); // no recovery spent
        Assert.Empty(c.Stopped);
        Assert.NotEqual(Barracks, c.Ground.Key); // back to her own ground, and the kill task's steer leaves the ground alone while its give-up stands

        // the dial's move-on reads the same store: with the give-up the task does not take the Barracks, and without it the armed task does
        var view = c.World.Trip.View;
        Assert.NotEqual(Barracks, AutopilotHostLogic.MoveOnGround(view, null, out _, killTasks: [task], holds: holds)?.Key);
        Assert.Equal(Barracks, AutopilotHostLogic.MoveOnGround(view, null, out _, killTasks: [task], holds: new ApproachHolds())?.Key);
    }

    [Fact]
    public void The_fallback_hunt_returns_to_an_interrupted_daily_at_the_same_level_without_a_second_talk()
    {
        // Rothe uses an outdoor ground that is not one of the ordinary ladder rungs.
        var task = new LadderKillTask(QuestCatalog.Get(Rothe)) { DailyOn = true };
        var (c, talks) = Climb(DailyQuestMode.On, task);
        c.World.Level(44);
        var holds = c.Options.ApproachHolds;
        task.Read(new(0, ChatKind.System, 0, null, 0, "You have killed 10 Tumerok Gladiators! You must kill 25 to complete your task."), c.World.Trip.Context().Log);
        Assert.Equal(10, task.Counter);
        holds.GiveUp(Siege, "retreat", kind: GroundFailure.FightRetreat);
        c.Press();
        c.Run(x => x.FightsOn(x.Ground.Key), frames: 1500);
        Assert.True(c.FightsOn(c.Ground.Key), string.Join(Environment.NewLine, c.Lines.TakeLast(12)));
        Assert.NotEqual(Siege, c.Ground.Key);
        Assert.NotNull(holds.GivenUpOf(Siege));
        var resume = holds.Clock() + SetAsides.CycleSeconds;
        holds.Clock = () => resume;
        c.Run(x => x.Ground.Key == Siege, frames: 800);
        Assert.Equal(Siege, c.Ground.Key);
        Assert.Equal((KillTaskPhase.Armed, 10), (task.Phase, task.Counter));
        Assert.Empty(talks);
        Assert.Empty(c.Stopped);
    }

    [Fact]
    public void On_the_givers_wait_and_time_left_set_the_daily_aside_until_his_time()
    {
        var task = new LadderKillTask(Built());
        var (c, talks) = Climb(DailyQuestMode.On, task, RotheWait, "Return to me later and I may have need of your skills again.", "The wind carries a strong odor of tumeroks.", RotheTimeLeft);
        c.Press();
        c.Run(x => WayOutRead(x) && talks.Count > 0, frames: 6000);
        c.Print();

        Assert.Single(talks); // one talk: on its timer, no second arm at the next home pass
        Assert.Equal(KillTaskPhase.OnTimer, task.Phase);
        var entry = c.World.Quests!.Get(Rothe)!;
        Assert.Equal((1, QuestTimers.HowServerStamp), (entry.Completions, entry.How));
        Assert.Equal(TimeSpan.FromSeconds(72000), entry.NextDue!.Value - entry.LastCompleted);
        var lines = DailyLines(c);
        Assert.Contains(lines, l => l.Contains($"key={Rothe}: the giver's time left \"{RotheTimeLeft}\"", StringComparison.Ordinal));
        Assert.Contains(lines, l => l.Contains($"mode=on key={Rothe} level=55 call=not-due does=skip: ", StringComparison.Ordinal)); // the next home pass sets it aside
    }
}
