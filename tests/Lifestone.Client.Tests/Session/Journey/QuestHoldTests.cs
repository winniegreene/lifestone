using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The quest's hold over the quest's stand-in ACE (<see cref="QuestRig"/>; docs/session.md section 80, "A hunt in the quest's dungeon"), with the dats' own xp table: a quest whose hunt is the rig's landblock (Holtburg's) and
/// whose hold stands before its third step. No creature stands anywhere and nothing is drawn: what these prove is the hold's arithmetic on the live state, its tour of the quest's own places, its ends by name and that the quest goes
/// on after each. Whom she fights in the hold is the steps' fight-back, proved by its own tests.
/// </summary>
public sealed class QuestHoldTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const long HandIn = 36_000; // the test quest's award (Worcer's file's amount, as test data)
    private const double Idle = 20;

    private static readonly QuestPlace Far = new(QuestRig.HomeCell, new Vector3(90, 12, 94), "the far corner");
    private static readonly QuestPlace Near = new(QuestRig.HomeCell, new Vector3(86, 9, 94), "the near corner");
    private static readonly QuestPlace Out = new(QuestRig.HomeCell, new Vector3(84, 7.7f, 94), "the way out");

    private static Quest HoldQuest() =>
        QuestRig.Quest(
            "test-hold",
            new QuestDone(null, "never said", null),
            null,
            QuestRig.Step(0, QuestStepKind.Go, "to the far corner", place: Far),
            QuestRig.Step(1, QuestStepKind.Go, "to the near corner", place: Near),
            QuestRig.Step(2, QuestStepKind.Go, "to the way out", place: Out),
            QuestRig.Step(3, QuestStepKind.Talk, "never reached", target: new QuestThing(1, "nobody")))
        with
        {
            Ladder = new QuestLadder(5, 10, true),
            Experience = new QuestExperience(HandIn, QuestExperienceKind.Fixed, null, null, "test"),
            Hunt = new QuestHunt(QuestRig.HomeCell >> 16, 2, Idle, "test"),
        };

    private (QuestRig Rig, QuestRun Run, ScenarioStatus Status, long Total) Run(long shortOf, Action<QuestRig, long>? during = null, bool loot = false)
    {
        var table = XpTableData.Load(fixture.Dats);
        var total = (long)table.CharacterLevelXpList[10];
        var rig = new QuestRig(level: 9) { XpTable = table };
        rig.SetExperience(total - HandIn - shortOf);
        during?.Invoke(rig, total);
        var context = rig.Context();
        if (loot)
        {
            context.Facts.KillLoot = Lifestone.Client.Session.Fighter.LootRules.Default;
        }

        var run = new QuestRun(context, HoldQuest(), JourneyPlans.FromHome, null, "0-2");
        var (_, status) = rig.Run(run);
        return (rig, run, status, total);
    }

    [RequiresDatsFact]
    public void With_no_living_targets_she_does_not_revisit_completed_steps_and_the_idle_bound_still_applies()
    {
        var (rig, run, status, _) = Run(shortOf: 5_000);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: check before: level 9; experience "));
        Assert.Single(rig.Lines("short 5,000 (test; the hand-in: test); she hunts the dungeon before the way out until the hand-in reaches level 10"));
        Assert.Single(rig.Lines("hold: seeking living targets in the dungeon; the bound: 20 s with no creature in sight and no experience gained"));
        var warn = Assert.Single(rig.Lines("(hold:idle); the quest goes on"));
        Assert.Contains("with 5,000 experience short", warn, StringComparison.Ordinal);
        Assert.Single(rig.Lines("hold: check after: idle: "));
        Assert.Equal(new[] { Far.Name, Near.Name, Out.Name }, rig.Travel.Requests.Select(r => r.Destination.Name));
        Assert.Single(rig.Lines("quest_step: n=2 kind=go what=to_the_way_out ok=yes")); // the way out runs after the hold
        Assert.Null(run.HoldNow);
        Assert.Equal("Left the dungeon to hand in test-hold: nothing more to hunt there, 5,000 experience short of level 10.", ((IStationSays)run).Said!.Value.Text);
    }

    [RequiresDatsFact]
    public void The_hunt_changes_course_when_the_nearest_living_target_disappears()
    {
        var (rig, _, status, _) = Run(5000, (r, total) =>
        {
            r.Creature(0x80006877, "Drudge Sneaker", 40f);
            r.Creature(0x80006878, "Drudge Slinker", 26f);
            r.Creature(0x80006879, "Drudge Skulker", 8f, up: -12f);
            r.Travel.RunningSteps = request =>
            {
                if (request.Destination.Name == "Drudge Slinker")
                {
                    r.After(0.5, () => r.Kill(0x80006878));
                    return int.MaxValue;
                }

                if (request.Destination.Name == "Drudge Sneaker")
                {
                    r.After(0.5, () => r.SetExperience(total - HandIn));
                    return int.MaxValue;
                }

                return 0;
            };
        });

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Equal(0x80006878u, rig.Travel.Requests[2].ObjectGuid);
        Assert.Equal(0x80006877u, rig.Travel.Requests[3].ObjectGuid);
        Assert.Equal(new[] { Far.Name, Near.Name, "Drudge Slinker", "Drudge Sneaker", Out.Name }, rig.Travel.Requests.Select(r => r.Destination.Name));
    }

    [RequiresDatsFact]
    public void Experience_gained_in_the_hold_is_one_line_and_reaching_the_total_ends_it()
    {
        var (rig, run, status, _) = Run(shortOf: 5_000, (r, total) => r.After(5, () => r.SetExperience(total - HandIn)));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: +5,000 experience (0 kill(s) in the hold, "));
        Assert.Single(rig.Lines("hold: check after: reached: "));
        Assert.Empty(rig.Lines("(hold:idle)"));
        Assert.Single(rig.Lines("quest_step: n=2 kind=go what=to_the_way_out ok=yes"));
        Assert.Equal("Left the dungeon to hand in test-hold: it will bring her to level 10.", ((IStationSays)run).Said!.Value.Text);
    }

    [RequiresDatsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_long_pursuit_ends_at_the_goal_or_idle_bound_and_the_actual_exit_still_runs(bool gain)
    {
        var (rig, _, status, _) = Run(5_000, (r, total) =>
        {
            r.Creature(0x80006877, "Drudge Sneaker", 45f);
            r.Travel.RunningSteps = _ =>
            {
                if (r.Travel.Requests.Count != 3)
                {
                    return 0;
                }

                if (gain)
                {
                    r.After(1, () => r.SetExperience(total - HandIn));
                }

                return int.MaxValue;
            };
        });

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Single(rig.Lines("detour ended en route"));
        Assert.Single(rig.Lines(gain ? "hold: check after: reached:" : "hold: check after: idle:"));
        Assert.Equal(4, rig.Travel.Requests.Count);
        Assert.Equal("Drudge Sneaker", rig.Travel.Requests[2].Destination.Name);
        Assert.Equal(Out.Name, rig.Travel.Requests[^1].Destination.Name);
        Assert.True(rig.Now < (gain ? Idle : Idle + 10));
    }

    [RequiresDatsFact]
    public void The_last_kill_ends_the_pursuit_without_restarting_it_or_skipping_the_required_walk()
    {
        var (rig, _, status, _) = Run(5_000, (r, total) =>
        {
            r.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.CastAt = (_, target) =>
            {
                r.Kill(target);
                r.SetExperience(total - HandIn);
            };
            r.Creature(0x80006877, "Drudge Sneaker", 45f);
            r.Travel.RunningSteps = _ =>
            {
                if (r.Travel.Requests.Count != 3)
                {
                    return 0;
                }

                r.Attacker(0x80006871, "Drudge Skulker", 8f);
                return int.MaxValue;
            };
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: check after: reached:"));
        Assert.Single(rig.Lines("detour ended before departure"));
        Assert.Equal(4, rig.Travel.Requests.Count);
        Assert.Equal("Drudge Sneaker", rig.Travel.Requests[2].Destination.Name);
        Assert.Equal(Out.Name, rig.Travel.Requests[^1].Destination.Name);
    }

    [RequiresDatsFact]
    public void At_the_goal_an_attacker_still_interrupts_a_required_walk_but_a_bystander_does_not()
    {
        var (rig, _, status, _) = Run(0, (r, _) =>
        {
            r.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.CastAt = (_, target) => r.Kill(target);
            r.Travel.RunningSteps = _ =>
            {
                if (r.Travel.Requests.Count != 1)
                {
                    return 0;
                }

                r.Creature(0x80006870, "Drudge Slinker", 13f); // outside melee reach even at Far
                r.Attacker(0x80006871, "Drudge Skulker", 8f);
                return int.MaxValue;
            };
        });

        Assert.Equal(ScenarioStatus.Succeeded, status);
        var cast = Assert.Single(rig.Events, e => e.StartsWith("cast:", StringComparison.Ordinal));
        Assert.EndsWith("@80006871", cast, StringComparison.Ordinal);
        Assert.Equal(Out.Name, rig.Travel.Requests[^1].Destination.Name);
    }

    [RequiresDatsFact]
    public void When_xp_is_enough_a_cash_shortfall_keeps_the_hunt_until_the_purse_pays()
    {
        var (rig, _, status, _) = Run(0, (r, _) =>
        {
            r.R.H.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse("[QuestCash]\ntest-hold = 5000").Settings);
            var vendor = new VendorRig(r.R, 0);
            r.Creature(0x80006877, "Drudge Sneaker", 45f);
            r.Travel.RunningSteps = _ =>
            {
                if (r.Travel.Requests.Count != 3)
                {
                    return 0;
                }

                r.After(1, () => vendor.Coins(5000));
                return int.MaxValue;
            };
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: cash before:"));
        Assert.Single(rig.Lines("hold: check after: reached:"));
        Assert.Single(rig.Lines("detour ended en route"));
        Assert.Equal(Out.Name, rig.Travel.Requests[^1].Destination.Name);
    }

    [RequiresDatsFact]
    public void A_better_sale_quote_extends_the_cash_hunt_but_xp_alone_cannot()
    {
        var (rig, _, status, _) = Run(0, (r, total) =>
        {
            r.R.H.State.OwnerFigures = OwnerFigures.Of(AutopilotSettingsFile.Parse("[QuestCash]\ntest-hold = 5000").Settings);
            var vendor = new VendorRig(r.R, 0);
            r.Creature(0x80006877, "Drudge Sneaker", 45f);
            r.Travel.RunningSteps = request =>
            {
                if (request.ObjectGuid != 0x80006877)
                {
                    return 0;
                }

                r.After(10, () => vendor.Coins(1000));
                r.After(18, () => r.SetExperience(total - HandIn + 1000));
                r.After(26, () => r.SetExperience(total - HandIn + 2000));
                return int.MaxValue;
            };
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: check after: cash-idle:"));
        Assert.Single(rig.Lines("cash target still short by 4,000"));
        Assert.InRange(rig.Now, Idle + 10, Idle + 18);
        Assert.Equal(Out.Name, rig.Travel.Requests[^1].Destination.Name);
    }

    [RequiresDatsFact]
    public void Delayed_xp_ends_a_corpse_approach_but_preserves_all_required_steps()
    {
        const uint corpse = 0x80001960;
        var (rig, _, status, _) = Run(5_000, (r, total) =>
        {
            r.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.Creature(0x80006871, "Drudge Skulker", 10f);
            r.CastAt = (_, target) =>
            {
                r.Kill(target);
                r.Corpse(corpse, "Drudge Skulker", 10f);
            };
            r.Travel.RunningSteps = request =>
            {
                if (request.ObjectGuid != corpse)
                {
                    return 0;
                }

                r.After(0.25, () => r.SetExperience(total - HandIn));
                return int.MaxValue;
            };
        }, loot: true);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.Single(rig.Lines("detour ended en route"));
        Assert.DoesNotContain($"use:{corpse:X8}", rig.Events);
        Assert.Equal(new[] { Far.Name, Near.Name, Out.Name }, rig.Travel.Requests.Where(r => r.ObjectGuid == 0).Select(r => r.Destination.Name));
    }

    [RequiresDatsFact]
    public void At_the_total_already_there_is_no_hold_and_no_tour()
    {
        var (rig, run, status, _) = Run(shortOf: 0);

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("short 0 (test; the hand-in: test); no hold: handing in reaches level 10"));
        Assert.Empty(rig.Lines("hold: seeking living targets"));
        Assert.Empty(rig.Lines("hold: check after"));
        Assert.Equal(3, rig.Travel.Requests.Count); // the three go steps' own walks, no more
        Assert.Null(((IStationSays)run).Said);
    }
    /// <summary>
    /// The hold's read, made as she walks the quest's steps (<c>QuestRun.ReadNeed</c>): while the hand-in falls short of its level she stops for what she passes; once it reaches it she hunts nothing she passes and leaves the
    /// corpses (docs/autopilot-rules.md, "A quest's dungeon is hunted"). Sprint m6r12 (2026-12-11 UTC): 36 kills and 133 s of walks for a line in the Redoubt, with the hold already met at its read before the way out.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5_000L, true)]
    [InlineData(0L, false)]
    public void Without_a_verified_shot_optional_hunts_wait_until_collection_is_done_and_only_run_if_short(long shortOf, bool hunted)
    {
        const uint Passed = 0x80006871;
        var (rig, _, status, _) = Run(shortOf, (r, _) =>
        {
            r.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.CastAt = (_, target) =>
            {
                Assert.True(r.Travel.Requests.Count >= 2);
                Assert.Equal(new[] { Far.Name, Near.Name }, r.Travel.Requests.Take(2).Select(x => x.Destination.Name));
                r.Kill(target);
            };
            r.Creature(Passed, "Drudge Skulker", 10f);
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(hunted, rig.Events.Exists(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{Passed:X8}", StringComparison.Ordinal)));
        Assert.Equal(!hunted, rig.Lines("hunt: she has enough: the hand-in reaches its level").Count == 1);
    }

    private sealed class Lines(uint blocked) : IShotCheck
    {
        public ShotVerdict Check(IGameSessionView session, uint spellId, uint target) =>
            target == blocked ? new(ShotAnswer.Blocked, "wall") : new(ShotAnswer.Clear, "open");
    }

    [RequiresDatsTheory]
    [InlineData(5000)]
    [InlineData(0)]
    public void A_clear_shot_on_the_pickup_walk_beats_a_closer_blocked_creature_only_while_short(int shortOf)
    {
        const uint Blocked = 0x80006870, Clear = 0x80006871;
        var (rig, _, status, _) = Run(shortOf, (r, total) =>
        {
            r.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.R.Api.UseShots(new Lines(Blocked));
            r.Travel.RunningSteps = _ => r.Travel.Requests.Count == 1 ? 20 : 0;
            r.Creature(Blocked, "Drudge Slinker", 5);
            r.Creature(Clear, "Drudge Skulker", 10);
            r.CastAt = (_, target) =>
            {
                Assert.Equal(Clear, target);
                Assert.Equal(Far.Name, Assert.Single(r.Travel.Requests).Destination.Name);
                r.Kill(target);
                r.SetExperience(total - HandIn);
            };
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Equal(shortOf > 0, rig.Events.Any(e => e.StartsWith("cast:", StringComparison.Ordinal)));
        Assert.Equal(new[] { Far.Name, Near.Name, Out.Name }, rig.Travel.Requests.Select(t => t.Destination.Name).Distinct());
    }

    [RequiresDatsFact]
    public void A_wall_does_not_interrupt_the_approach_or_hide_an_open_target_during_the_hold()
    {
        const uint blocked = 0x80006870, clear = 0x80006871;
        var (rig, _, status, _) = Run(5000, (r, total) =>
        {
            r.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
            r.R.Api.UseShots(new Lines(blocked));
            r.Travel.RunningSteps = request =>
            {
                if (request.Destination.Name == Near.Name)
                {
                    r.Creature(blocked, "Drudge Slinker", 13);
                }
                else if (request.Destination.Name == "Drudge Slinker")
                {
                    r.After(0.5, () => r.Creature(clear, "Drudge Skulker", 14));
                    return int.MaxValue;
                }

                return 0;
            };
            r.CastAt = (_, target) =>
            {
                Assert.Equal(clear, target);
                r.Kill(target);
                r.SetExperience(total - HandIn);
            };
        });

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Travel.Requests, r => r.Destination.Name == "Drudge Slinker");
        Assert.Single(rig.Events, e => e.StartsWith("cast:", StringComparison.Ordinal));
    }

    private sealed class RedoubtHost(DatSetFixture data) : IJourneyRunnerHost, IJourneyWalks
    {
        public ITravelLeg Run(IGameSessionView session, TravelRequest request, double now) => throw new NotSupportedException();

        public IFightWalk FightWalk(JourneyContext context, HuntingGround ground) =>
            new GameFightWalk(new RoutePlayHost(() => null, () => 0), GroundRooms.Load(data.Dats, ground), ground, context.Log);

        public IHuntFollow? HuntFollow(JourneyContext context) => null;
    }

    [RequiresDatsTheory]
    [InlineData(0x01630106u)] // room where she waited 110 seconds after looting
    [InlineData(0x0163011Fu)] // last pickup
    public void An_empty_redoubt_room_sends_her_to_a_spawn_until_the_shortfall_closes(uint cell)
    {
        var ground = GroundCatalog.Get("holtburg-redoubt");
        var quest = QuestCatalog.Get("worcer-heirlooms");
        var table = XpTableData.Load(fixture.Dats);
        var enough = (long)table.CharacterLevelXpList[10] - HandIn;
        var rig = new QuestRig(level: 9) { XpTable = table };
        rig.SetExperience(enough - 1000);
        rig.Put(cell, GroundRooms.Load(fixture.Dats, ground).RoomFrame(cell)!.Value.Origin);
        var context = new JourneyContext
        {
            Character = "Winnie", Account = "test-tools", Log = rig.R.H.Log, Travel = rig.Travel,
            Spells = rig.Caster.Table, Grounds = [ground], Runners = new RedoubtHost(fixture),
        };
        rig.Travel.RunningSteps = r =>
        {
            if (rig.Travel.Requests.Count != 1)
            {
                return 0;
            }

            Assert.True(rig.Now < 5);
            var goal = r.Destination.Location.Position.CellId;
            Assert.NotEqual(cell, goal);
            Assert.Contains(ground.Respawn.Slots, s => s.Cell == goal);
            rig.After(1, () => rig.SetExperience(enough));
            return int.MaxValue;
        };
        var run = new QuestRun(context, quest, JourneyPlans.FromGround, null, "18-18");
        var (_, status) = rig.Run(run, maxSeconds: 10);
        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(rig.Lines("hold: no live target in view, searching"));
        Assert.Single(rig.Lines("detour ended en route"));
        Assert.Single(rig.Lines("hold: check after: reached:"));
        Assert.Equal(2, rig.Travel.Requests.Count);
    }
}
