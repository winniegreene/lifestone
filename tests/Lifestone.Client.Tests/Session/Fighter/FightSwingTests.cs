using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Tests.Shared;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The level up job's fight played by a character of the swinging role (<see cref="FightScenario"/>, <c>FightScenario.Swing.cs</c>), against the scripted melee of <see cref="HuntScriptRig"/>.</summary>
public sealed class FightSwingTests(DatSetFixture dats, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint First = 0x80001001, Second = 0x80001002;

    private static FightOptions Hunt(int kills = 1) => new() { Kills = kills, Seconds = 600 };

    private static void Slave(HuntScriptRig r, uint guid, double north, double east = 0, uint health = 100, uint? cell = null, string name = "Tusker Slave") =>
        r.PlaceCreature(guid, name, north, health, HuntScriptRig.TuskerSlave, eastMetres: east, inCell: cell);

    /// <summary>What holds in every fight of his: the server never swallowed an attack, and he never walked while it held a target.</summary>
    private void Clean(HuntScriptRig rig)
    {
        output.WriteLine(rig.Tail(400));
        Assert.True(rig.SwallowedAttacks == 0, "an attack was sent while the server held a target" + rig.Tail(60));
        Assert.True(rig.Walk.UnderHold == 0, "he walked while the server held a target" + rig.Tail(60));
    }

    [Fact]
    public void From_an_idle_start_he_walks_to_a_creature_swings_until_it_falls_and_loots_its_corpse()
    {
        using var rig = HuntScriptRig.InAFight(Hunt() with { Loot = true }, ready: r =>
        {
            r.CorpseLoot = [("Pyreal", 273, 0x40, 50)];
            Slave(r, First, 20);
        });

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal(1, rig.Kills);
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
        Assert.True(rig.Logged("stage mode-melee"), rig.Tail(60));
        Assert.True(rig.LineCount("role: the bolt and its pick, ") == 1, "what only a caster does is named once" + rig.Tail(60));
        Assert.True(rig.Held(273, out _), "the coins of the corpse are in his pack" + rig.Tail(60));
    }

    /// <summary>With his weapon in his pack the fight ends by name before a swing, in place of one with bare fists.</summary>
    [Fact]
    public void A_fight_does_not_begin_while_his_weapon_lies_in_his_pack()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            r.WeaponGoesToThePack();
            Slave(r, First, 3);
        });

        var status = rig.Run(60);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.StartsWith(RoleHands.NoWeaponHeld + ": the hands hold ", rig.Fight.Failure, StringComparison.Ordinal);
        Assert.Equal(ActionReason.NoWeaponHeld, RecoveryTable.ReasonOf(null, 0, rig.Fight.Failure));
        Assert.Empty(rig.Attacks);
    }

    /// <summary>The one he swings at runs round him faster than the screen draws it. The server would send him after it, so he turns to the one beside him.</summary>
    [Fact]
    public void One_that_ran_off_on_the_server_is_not_swung_at_where_its_body_is_still_drawn()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 1.5, health: 300);
            Slave(r, Second, 1.5, east: 1.5);
            r.AttacksPlayer(First);
            r.AttacksPlayer(Second);
        });
        Assert.True(rig.RunUntil(() => rig.Swings == 1, 30), rig.Tail(60));
        var (runner, other) = rig.Attacks[^1].Target == First ? (First, Second) : (Second, First);
        rig.RunsRound(runner, 9);

        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal((1, true), (rig.Attacks.Count(a => a.Target == runner), rig.Attacks.Any(a => a.Target == other)));
    }

    /// <summary>It struck him before the fight began and never again, and the hunt has no plan yet.</summary>
    [Fact]
    public void One_that_struck_him_before_the_fight_began_is_swung_at_though_the_hunt_has_no_plan()
    {
        using var rig = HuntScriptRig.InAFight(Hunt() with { HuntKinds = new HashSet<uint>(), HuntPlanPending = () => true }, ready: r =>
        {
            Slave(r, First, 1.5);
            Slave(r, Second, 1.5, east: 1.5, name: "Tusker Guard");
            ThreatBoard.For(r.Session);
            r.HitsHim("Tusker Slave", 5);
        });

        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
        Assert.True(rig.Lives(Second), rig.Tail(60));
    }

    [Fact]
    public void Two_attackers_fall_one_after_the_other_and_he_keeps_the_one_he_swings_at_while_the_other_hits_him()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(kills: 2), ready: r =>
        {
            Slave(r, First, 3);
            Slave(r, Second, 2.5, east: 2.5);
            r.AttacksPlayer(First);
            r.AttacksPlayer(Second);
        });

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal(2, rig.Kills);
        var turns = rig.Attacks.Select(a => a.Target).ToList();
        Assert.Equal(1, turns.Zip(turns.Skip(1)).Count(pair => pair.First != pair.Second)); // the first until it fell, then the other
        Assert.True(rig.LineAt("nothing has started", rig.LineAt("asks for swings")) < 0, "his swings are something started" + rig.Tail(60));
        Assert.True(rig.Logged(FormattableString.Invariant($" swings={rig.Swings} swing_hits=")), rig.Tail(60));
        Assert.True(rig.Logged(" swing_kills=2 swing_runs=2 swing_asides=0 swing_walks=0"), rig.Tail(60));
    }

    [Fact]
    public void A_target_that_runs_is_followed_and_the_way_to_it_is_planned_again_as_it_moves()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 12));
        var runs = 0;

        // it runs 15 m at half his speed, and then stands
        Assert.True(rig.RunUntil(() =>
        {
            if (rig.Walk.Legs.Count > 0 && runs++ < 150)
            {
                rig.MoveCreature(First, new Vector3(0.05f, 0.1f, 0));
            }

            return rig.Status != ScenarioStatus.Running;
        }, 120), rig.Tail(60));

        Clean(rig);
        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.InRange(rig.Walk.Legs.Count, 4, 12);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(13)]
    [InlineData(14)]
    public void One_that_comes_to_him_is_swung_at_when_it_is_there(int metres)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, metres));

        // it runs at him 3 m a second until it stands beside him
        Assert.True(rig.RunUntil(() =>
        {
            if (rig.Walk.Legs.Count > 0 && rig.Swings == 0 && rig.MetresTo(First) > 1)
            {
                rig.MoveCreature(First, new Vector3(0, -0.15f, 0));
            }

            return rig.Status != ScenarioStatus.Running;
        }, 60), rig.Tail(60));

        Clean(rig);
        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.True(rig.Logged(" swing_asides=0 "), rig.Tail(60));
    }

    [Fact]
    public void Far_off_the_way_to_a_target_that_moves_is_not_planned_again_at_every_metre()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 40));

        // it walks 1 m a second to the side, and he runs 4
        _ = rig.RunUntil(() =>
        {
            if (rig.Walk.Legs.Count > 0 && rig.MetresTo(First) > 20)
            {
                rig.MoveCreature(First, new Vector3(0.05f, 0, 0));
            }

            return rig.MetresTo(First) <= 20;
        }, 60);

        Assert.InRange(rig.Walk.Legs.Count, 1, 2);
        Assert.True(rig.Run(60) == ScenarioStatus.Succeeded, rig.Tail(60));
        Clean(rig);
    }

    [Fact]
    public void What_he_sees_but_is_far_round_on_foot_is_left_to_the_tour_until_he_is_near_it()
    {
        const uint Below = HuntScriptRig.FloorCell + 1;
        var near = false;
        var tour = new Listener();
        using var rig = HuntScriptRig.InAFight(Hunt(kills: 2), ready: r =>
        {
            Slave(r, First, 7, cell: Below); // the nearest, and one floor down
            Slave(r, Second, 9, east: 14);
            r.Walk.Round = (_, to) => to == Below && !near;
            r.Walk.Tour = tour;
        });

        Assert.True(rig.RunUntil(() => rig.Kills == 1 && rig.Walk.Legs.Count > 6, 120), rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(Second, a.Target));
        Assert.Equal([First], tour.Left);
        Assert.True(rig.LineCount("0x80001001 in 0x01050376 is 7 m off but far round on foot from 0x01050375: left to the tour") == 1, rig.Tail(60));

        near = true;
        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Contains(rig.Attacks, a => a.Target == First);
        Assert.Empty(tour.Left);
        Assert.True(rig.Logged(" swing_asides=0 "), rig.Tail(60));
    }

    /// <summary>A tour that offers nothing and hears what the fight leaves to it.</summary>
    private sealed class Listener : IGroundTour
    {
        public IReadOnlySet<uint> Left { get; private set; } = new HashSet<uint>();

        public int Waypoints => 0;

        public uint? Next(uint from, double now) => null;

        public void LeaveFar(IReadOnlySet<uint> creatures, Func<uint, uint, bool> farRound) => Left = creatures;
    }

    [Fact]
    public void One_that_keeps_away_is_set_aside_by_name_and_not_run_after_again_while_it_runs()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 10));
        rig.RunUntil(() =>
        {
            if (rig.Walk.Legs.Count > 0 && rig.MetresTo(First) < 50)
            {
                rig.MoveCreature(First, new Vector3(0, 0.25f, 0)); // 5 m a second, and he runs 4
            }

            return rig.Now > 60;
        }, 60);

        Clean(rig);
        Assert.Equal(0, rig.Swings);
        Assert.Equal(1, rig.LineCount("is set aside: it keeps away from him"));
    }

    [Fact]
    public void One_that_steps_behind_a_wall_is_gone_round_to_and_he_swings_only_with_a_clear_line()
    {
        const float WallNorth = 26;
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 10, east: 6); // seen past the wall's end
            r.Passes = Wall(WallNorth, 90, 103);
        });
        Assert.True(rig.RunUntil(() => rig.Walk.Legs.Count > 0, 30), rig.Tail(60));
        rig.MoveCreature(First, new Vector3(-6, -1.5f, 0)); // 2.5 m behind the wall

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.True(rig.Walk.Legs[^1].Frame.Origin.Y > WallNorth, "he stands on its side of the wall" + rig.Tail(60));
        Assert.Single(rig.Attacks);
    }

    [Theory]
    [InlineData(true, "no floor beside it has a clear line to it")]
    [InlineData(false, "no way to it: no way leads there")]
    public void One_he_sees_and_can_not_come_to_is_set_aside_by_name_and_the_next_one_is_fought(bool chasm, string why)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 10);
            Slave(r, Second, 18, east: 14);
            if (chasm)
            {
                r.CellAt = at => Metres(at) is > 1 and < 6 ? 0 : HuntScriptRig.FloorCell;
            }
            else
            {
                r.Walk.Leads = goal => Metres(goal.Frame.Origin) > 6;
            }
        });

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(Second, a.Target));
        Assert.True(rig.LineCount("0x80001001 is set aside: " + why) == 1, rig.Tail(60));
        Assert.True(rig.Logged(" swing_asides=1 "), rig.Tail(60));

        static float Metres(Vector3 at) => Vector2.Distance(new Vector2(at.X, at.Y), new Vector2(100, 30));
    }

    [Theory]
    [InlineData(3.5, 23)] // it stands beside him: he swings from where he is
    [InlineData(8.0, 27)] // 1 m past the border: he steps up to it
    public void An_attacker_in_a_forbidden_cell_is_swung_at_from_a_floor_he_may_stand_on(double north, float border)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => InForbiddenCell(r, north, border));

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.All(rig.Walk.Legs, leg => Assert.Equal(HuntScriptRig.FloorCell, leg.CellId));
        Assert.Equal(north > 4, rig.Logged("a step to a spot with a line to Tusker Guard 0x80001001"));
    }

    [Theory]
    [InlineData(16, 26)] // out of reach from every allowed floor
    [InlineData(3.5, 22)] // near enough, but a swing would carry him over the border
    public void An_attacker_in_a_forbidden_cell_he_can_not_swing_at_is_dropped_by_name_and_the_hunt_goes_on(double north, float border)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => InForbiddenCell(r, north, border));
        Assert.True(rig.RunUntil(() => rig.Logged("self-defence: Tusker Guard 0x80001001 could not be swung at for "), 120), rig.Tail(60));
        Slave(rig, Second, -12);

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(Second, a.Target));
        Assert.All(rig.Walk.Legs, leg => Assert.Equal(HuntScriptRig.FloorCell, leg.CellId));
    }

    [Fact]
    public void A_target_that_steps_over_the_border_of_a_forbidden_cell_is_let_go_before_a_swing_carries_him_in()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            r.CellAt = at => at.Y > 23 ? HuntScriptRig.ForbiddenCell : HuntScriptRig.FloorCell;
            Slave(r, First, 3);
            Slave(r, Second, -8);
        });
        Assert.True(rig.RunUntil(() => rig.Swings == 1, 30), rig.Tail(60));
        rig.MoveCreature(First, new Vector3(0, 2.5f, 0));

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.True(rig.Logged("over, Stopped: the next swing would carry him into the cell 0x01050120, where the walk may not go; 1 swing(s)"), rig.Tail(60));
        Assert.Equal(Second, rig.Attacks[^1].Target);
    }

    private static void InForbiddenCell(HuntScriptRig r, double north, float border)
    {
        r.CellAt = at => at.Y > border ? HuntScriptRig.ForbiddenCell : HuntScriptRig.FloorCell;
        Slave(r, First, north, cell: HuntScriptRig.ForbiddenCell, name: "Tusker Guard"); // named apart: its blows are its own
        r.AttacksPlayer(First);
    }

    /// <summary>It keeps ahead of him, and the server cuts his charge off at 15 m each time.</summary>
    [Fact]
    public void One_that_two_attacks_in_a_row_bring_no_swing_at_is_set_aside_and_the_next_one_is_fought()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 3.5);
            Slave(r, Second, 0, east: 12);
            r.KeepOff[First] = 5.5; // the server swings with no charge at one within 4 m of touching
        });

        rig.Run(120);

        Clean(rig);
        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal([First, First, Second], rig.Attacks.Select(a => a.Target));
        Assert.True(rig.LineCount("swing: Tusker Slave 0x80001001 is set aside: ") == 1, rig.Tail(60));
    }

    [Fact]
    public void One_the_server_refuses_twice_is_set_aside_by_name_and_the_next_one_is_fought()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            r.PlaceCreature(First, "Tusker Guard", 2, 100, HuntScriptRig.TuskerSlave, refuses: true);
            Slave(r, Second, 3.5);
        });

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal([First, First, Second], rig.Attacks.Select(a => a.Target));
        Assert.True(rig.LineCount("swing: Tusker Guard 0x80001001 is set aside: ") == 1, rig.Tail(60));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_server_that_does_not_answer_gets_peace_and_the_stance_again_once_and_then_the_fight_ends_by_name(bool thatHelps)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            r.Deaf = true;
            Slave(r, First, 3);
        });
        Assert.True(rig.RunUntil(() => rig.Logged("recovery: peace, then the stance again"), 60), rig.Tail(60));
        Assert.True(rig.RunUntil(() => rig.Session.State.Self.Qualities.CombatMode == CombatModes.NonCombat, 5), rig.Tail(60));
        rig.Deaf = !thatHelps;

        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == (thatHelps ? ScenarioStatus.Succeeded : ScenarioStatus.Failed), rig.Tail(60));
        Assert.Equal(thatHelps, rig.Fight.Failure is null);
        Assert.Equal(!thatHelps, rig.Fight.Failure?.StartsWith(FightScenario.SwingStalled, StringComparison.Ordinal) ?? false);
        Assert.Equal(1, rig.LineCount("recovery: peace"));
    }

    [Fact]
    public void He_walks_to_no_creature_farther_off_than_his_settings_say()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), Policies.Of("plays_as = fighter", "swing_search_metres = 12"), r => Slave(r, First, 30));

        _ = rig.RunUntil(() => rig.Walk.Legs.Count >= 5, 60);
        Assert.False(rig.Logged("target 0x80001001"), "it stands at 26 m at the nearest" + rig.Tail(60));
        Slave(rig, Second, 9);
        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(Second, a.Target));
    }

    [RequiresDatsTheory]
    [InlineData(null, 0.32f)] // a light thrust: a full slash takes 3% more a second for five times the stamina
    [InlineData(0, 1f)] // his settings spare no stamina
    public void The_weapon_is_appraised_before_the_first_swing_and_the_swing_is_the_choice_s_with_the_margin_of_his_settings(int? cheaper, float power)
    {
        const uint SwarmWorker = 24306;
        var policy = cheaper is { } percent ? Policies.Of("plays_as = fighter", FormattableString.Invariant($"cheaper_swing_percent = {percent}")) : Policies.Swordsman();
        using var rig = HuntScriptRig.InAFight(Hunt(), policy, r =>
        {
            r.Session.UseSpellsFrom(dats.Dats);
            r.Session.UseStatTables(null, SkillTableData.Load(dats.Dats));
            r.WeaponShows = SwingRig.Profile(22, 30, 1.05); // the Sword of Lost Light's (weenie_properties_int 44 and 49, _float 62)
            r.WeaponWeighs(1600); // past every row of ACE's StaminaTable: a full bar costs more than a part of one
            r.PlaceCreature(First, "Olthoi Swarm Worker", 3, 100, SwarmWorker);
            r.AttacksPlayer(First);
        });
        Assert.True(rig.RunUntil(() => rig.Attacks.Count > 0, 30), rig.Tail(60));
        var choice = new SwingChoice(dats.Dats, new RecordingLogSink(), policy.Swings.Margin).At(rig.Session.State, rig.Session.SkillTable, SwarmWorker).Choice!;

        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal(power, (float)choice.Power, 2);
        Assert.All(rig.Attacks, a => Assert.Equal((First, (uint)choice.Height, (float)choice.Power), a));
        Assert.Single(rig.Identified, rig.InHisHand);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // with no kit in the pack a drink goes
    public void A_heal_in_the_middle_comes_first_and_he_swings_again_when_it_is_over(bool kits)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 3, health: 300);
            if (!kits)
            {
                r.LosesHisKits();
            }
        });
        Assert.True(rig.RunUntil(() => rig.Swings > 1, 30), rig.Tail(60));
        rig.HitsHim("Tusker Slave", 120);
        var before = rig.Attacks.Count;

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal(kits, rig.KitsUsed > 0);
        Assert.Equal(!kits, rig.Drinks > 0);
        Assert.True(rig.Attacks.Count > before, "he asked for swings again" + rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
        Assert.True(rig.LineAt("over, Interrupted") > 0, rig.Tail(60));
        Assert.False(rig.Logged(": not used: "), "the server refused none of them" + rig.Tail(60));
        Assert.False(rig.Logged("nothing has started"), "a heal is something started" + rig.Tail(60));
    }

    /// <summary>
    /// Two stand together, and the group rule says that they are more than he holds until his health is back at three quarters: he keeps off, rests for them though he is over the lines a rest begins at, on his feet for they are in sight, and
    /// goes to them then. What he cannot beat at all he does not rest for. With the rule off he goes at once.
    /// </summary>
    [Theory]
    [InlineData(true, PullCall.TooMany, 1)]
    [InlineData(true, PullCall.Losing, 1)]
    [InlineData(true, PullCall.Deadly, 0)]
    [InlineData(false, PullCall.TooMany, 0)]
    public void What_the_group_rule_says_he_does_not_hold_he_leaves_alone_and_rests_for(bool rule, PullCall call, int rests)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), Policies.Of("plays_as = fighter", $"fight_group_rule = {(rule ? "on" : "off")}"));
        rig.Run(15); // the arrival is over
        rig.LosesHisKits();
        rig.LosesHisHealthDrinks();
        var (_, most) = rig.HealthNow();
        rig.SetPlayerHealthLater(0, most * 6 / 10);
        var asked = new List<int>();
        rig.Fight.GroupRule = (_, _, pull) =>
        {
            asked.Add(pull.Count);
            return new PullAnswer(rig.HealthNow().Current >= most * 3 / 4.0 ? PullCall.Pull : call, 0, pull.Count, "as the test says", null);
        };
        rig.Run(1);
        Slave(rig, First, 12);
        Slave(rig, Second, 13, east: 1);
        rig.Run(20);

        Assert.Equal(!rule, rig.Attacks.Count > 0);
        Assert.Equal(rule, asked.Count > 0);
        Assert.All(asked, a => Assert.Equal(2, a)); // the other hears its call
        Assert.Equal(rests, rig.Fight.PullRests);
        Assert.False(rig.Logged("rest: lying down"), rig.Tail(60));
        var why = call == PullCall.Deadly ? "has one she could not beat with full health and stamina either" : "is more than her health and stamina hold right now";
        Assert.Equal(rule ? $"A group of 2 with a Tusker Slave in it {why}: leaving it alone." : null, ((IStationSays)rig.Fight).Said?.Text);

        rig.SetPlayerHealthLater(0, (uint)Math.Ceiling(most * 0.75));
        Assert.True(rig.RunUntil(() => rig.Kills > 0, 30), rig.Tail(60));
        Clean(rig);
    }

    /// <summary>He sets out for one that stands alone. Two more come to it on his way, and with them it is more than he takes on, or more than his ground was rated with: he drops the walk before they see him.</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(false, null)] // the rule takes on three as well: he goes on
    [InlineData(false, 3)]
    [InlineData(false, 2)] // it does, and his ground was rated with two at most
    public void A_walk_to_a_group_that_has_grown_too_big_for_him_is_dropped(bool tooMany, int? rated)
    {
        using var rig = HuntScriptRig.InAFight(Hunt() with { MostTogether = rated });
        rig.Run(15); // the arrival is over
        rig.Fight.GroupRule = (_, _, pull) => new PullAnswer(tooMany && pull.Count > 2 ? PullCall.TooMany : PullCall.Pull, 0, pull.Count, $"as the test says of {pull.Count}", null);
        Slave(rig, First, 24);
        Assert.True(rig.RunUntil(() => rig.Logged("walking: purpose=swing"), 10), rig.Tail(60));
        Assert.True(rig.Logged("1 together: he takes them on: as the test says of 1"), "why he goes to it" + rig.Tail(60));

        Slave(rig, Second, 25, east: 1);
        Slave(rig, 0x80001003, 25, east: -1);
        rig.Run(3);

        var dropped = tooMany || rated == 2;
        Assert.Equal(dropped, rig.Logged("is dropped: with what stands there now it is more than he takes on"));
        Assert.Equal(rated == 2, ((IStationSays)rig.Fight).Said?.Text == "A group of 3 with a Tusker Slave in it is more than the 2 at once she came here for: leaving it alone.");
        Assert.True(!dropped == rig.RunUntil(() => rig.Attacks.Count > 0, 15), rig.Tail(60));
        Clean(rig);
    }

    /// <summary>A mage who lost to a group draws it to a corner on her next approach. A bolt begins that and bolts end it, so he remembers no such room.</summary>
    [Fact]
    public void A_room_he_lost_in_is_not_remembered_for_the_pull_to_a_corner()
    {
        using var rig = HuntScriptRig.InAFight(Hunt());
        rig.Run(15); // the arrival is over
        Slave(rig, First, 12);
        Slave(rig, Second, 12, east: 1);
        rig.Run(1);

        Assert.Null(rig.Fight.RecordLostRoom(rig.Session));
        Assert.True(rig.Logged("role: the pull of a group to a corner, "), "all else would have let him remember it" + rig.Tail(30));
    }

    /// <summary>What attacks him is fought back, whatever the rule says of it.</summary>
    [Fact]
    public void An_attacker_is_fought_back_though_the_group_rule_would_leave_it_alone()
    {
        using var rig = HuntScriptRig.InAFight(Hunt());
        rig.Run(15); // the arrival is over
        rig.Fight.GroupRule = (_, _, pull) => new PullAnswer(PullCall.TooMany, 0, pull.Count, "as the test says", null);
        Slave(rig, First, 12);
        rig.Run(5);
        Assert.Empty(rig.Attacks);

        rig.AttacksPlayer(First, 1.5);
        Assert.True(rig.RunUntil(() => rig.Kills > 0, 30), rig.Tail(60));
        Clean(rig);
    }

    /// <summary>One hit of it can take all his health, so his line is all of it. While its hits only scratch him the next swing still goes before a kit.</summary>
    [Fact]
    public void A_line_as_high_as_his_health_does_not_hold_his_weapon_for_a_scratch()
    {
        using var rig = HuntScriptRig.InAFight(Hunt());
        rig.Run(15); // the arrival is over
        Slave(rig, First, 3);
        var scratched = rig.Now;

        Assert.True(rig.RunUntil(() =>
        {
            if (rig.Now >= scratched)
            {
                rig.HitsHim("Tusker Slave", 1);
                scratched++;
            }

            return rig.Attacks.Count > 0;
        }, 10), rig.Tail(60));

        Clean(rig);
        Assert.True(rig.Logged("the line is 187 of 187"), "the scene is not the one it says" + rig.Tail(60));
        Assert.Equal(0, rig.KitsUsed);
    }

    /// <summary>His feet leave the ground for a moment as one comes into reach: the swing waits for them, and the creature is not set aside for it.</summary>
    [Fact]
    public void Off_the_ground_he_waits_for_his_feet_and_sets_nothing_aside()
    {
        var up = false;
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => r.HasABody(() => !up));
        rig.Run(15); // the arrival is over
        up = true;
        Slave(rig, First, 3);
        rig.AttacksPlayer(First, 1.5);
        rig.Run(1);
        Assert.Empty(rig.Attacks);

        up = false;
        Assert.True(rig.RunUntil(() => rig.Attacks.Count > 0, 0.5), rig.Tail(60));
        Assert.False(rig.Logged("is set aside"), rig.Tail(60));
        Clean(rig);
    }

    /// <summary>Health under the line on a leg of the tour, with nothing in sight: the leg is dropped for what the pack holds, and the tour goes on after it. With an empty pack he walks the leg out.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void An_emergency_on_a_leg_of_the_tour_drops_it_for_a_kit_or_a_drink(bool kits, bool drinks)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            if (!kits)
            {
                r.LosesHisKits();
            }

            if (!drinks)
            {
                r.LosesHisHealthDrinks();
            }
        });
        rig.Walk.TourMetres = 30;
        Assert.True(rig.RunUntil(() => rig.Walk.Walking, 30), rig.Tail(60));
        rig.Run(1);
        var legs = rig.Walk.Legs.Count;
        rig.HitsHim("Tusker Slave", 120);

        Assert.Equal(kits || drinks, rig.RunUntil(() => !rig.Walk.Walking, 2));
        Assert.Equal((kits || drinks, legs), (rig.Logged("emergency: the walk is dropped for the "), rig.Walk.Legs.Count));
        if (kits || drinks)
        {
            Assert.True(rig.RunUntil(() => rig.Walk.Legs.Count > legs, 120), rig.Tail(60));
            Assert.Equal((kits, !kits), (rig.KitsUsed > 0, rig.Drinks > 0));
            Assert.False(rig.Logged(": not used: "), rig.Tail(60));
        }

        Clean(rig);
    }

    /// <summary>His health calls for a kit when 3 points of his stamina are left: a drink of stamina goes, then the kit, and his drinks of health stay in the pack.</summary>
    [Fact]
    public void A_drink_of_stamina_goes_before_the_kit_that_would_take_the_last_of_it()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 3, health: 400));
        Assert.True(rig.RunUntil(() => rig.Swings > 1, 30), rig.Tail(60));
        rig.HasStamina(3);
        rig.HitsHim("Tusker Slave", 70);

        Assert.True(rig.RunUntil(() => rig.KitsUsed > 0, 20), rig.Tail(60));
        Assert.True((1, 0) == (rig.StaminaDrinks, rig.Drinks), $"{rig.StaminaDrinks} of stamina, {rig.Drinks} of health" + rig.Tail(60));
        Assert.True(rig.LineAt("so a drink of stamina goes before it") > 0, rig.Tail(60));

        var status = rig.Run(120);
        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
    }

    /// <summary>A swing of the script takes 2 points, and nothing gives one back.</summary>
    [Fact]
    public void A_drink_in_the_middle_restores_his_stamina_when_the_next_swing_would_leave_none_and_not_before()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 3, health: 400); // 14 blows at the mean
            r.HasStamina(12);
        });
        var left = 0u;
        Assert.True(rig.RunUntil(() => rig.StaminaDrinksAsked > 0 || !Read(rig, out left), 120), rig.Tail(60));
        Assert.True(rig.ServerHolds, "in the middle of a run" + rig.Tail(60));
        Assert.InRange(left, 0u, 2u);

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.True(rig.StaminaDrinks > 0, rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
        Assert.All(rig.Attacks, a => Assert.True(a.Power > 0, "his bar was never empty" + rig.Tail(60)));

        static bool Read(HuntScriptRig r, out uint stamina) => r.Session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out stamina, out _);
    }

    [Fact]
    public void A_fight_is_won_by_a_kill_of_one_blow_though_the_server_sends_no_damage_for_it()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 3, health: 5));

        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.True(rig.Logged("the fight is won"), rig.Tail(60));
        Assert.True(rig.Logged("damage_dealt=0"), rig.Tail(60));
    }

    [Fact]
    public void After_a_rest_lying_down_he_swings_at_once()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r =>
        {
            Slave(r, First, 1.5);
            r.AttacksPlayer(First);
            r.HasRestedLyingDown();
        });

        var status = rig.Run(30);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.False(rig.Logged("a walk is under way"), rig.Tail(60));
    }

    [Fact]
    public void Without_stamina_he_swings_on_with_an_empty_bar()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(kills: 2), ready: r =>
        {
            Slave(r, First, 3, health: 60);
            Slave(r, Second, 3, east: 3, health: 60);
            r.LosesHisStaminaDrinks();
            r.HasStamina(3);
        });

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.True(rig.Attacks[0].Power > 0, rig.Tail(60));
        Assert.Equal(0, rig.Attacks[^1].Power);
    }

    [Fact]
    public void A_retreat_ends_the_run_of_swings_first()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 3, health: 5000));
        Assert.True(rig.RunUntil(() => rig.Swings > 1, 30), rig.Tail(60));

        rig.Fight.RequestStop(FightStopReason.ForcedTrip);
        var held = false;
        rig.RunUntil(() =>
        {
            held |= rig.ServerHolds && rig.Logged("the fight ended");
            return rig.Status != ScenarioStatus.Running;
        }, 30);

        Clean(rig);
        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.False(rig.ServerHolds);
        Assert.False(held, "the fight ended while the server held its target" + rig.Tail(60));
        Assert.True(rig.LineAt("over, Stopped") > 0, rig.Tail(60));
    }

    /// <summary>A stop waits until the last corpse is emptied. Taken back before that, the hunt goes on. A stop asked for something else stays, and one that has ended the fight can not be taken back.</summary>
    [Theory]
    [InlineData(true, 2)]
    [InlineData(false, 1)]
    public void A_stop_taken_back_before_the_last_corpse_is_emptied_leaves_the_hunt_going(bool takenBack, int kills)
    {
        using var rig = HuntScriptRig.InAFight(Hunt(kills: 2) with { Loot = true }, ready: r =>
        {
            r.CorpseLoot = [("Pyreal", 273, 0x40, 50)];
            Slave(r, First, 3);
            Slave(r, Second, 6);
        });
        Assert.True(rig.RunUntil(() => rig.Kills == 1, 60), rig.Tail(60));
        rig.Fight.RequestStop(AutopilotScenario.BuffMargin);
        rig.Run(0.2);
        Assert.False(rig.Fight.WithdrawStop(FightStopReason.ForcedTrip));
        Assert.Equal(AutopilotScenario.BuffMargin, rig.Fight.StopReason);
        Assert.True(!takenBack || rig.Fight.WithdrawStop(AutopilotScenario.BuffMargin), rig.Tail(60));

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal(kills, rig.Kills);
        Assert.False(rig.Fight.WithdrawStop(AutopilotScenario.BuffMargin));
    }

    [Fact]
    public void A_death_ends_the_fight_and_nothing_is_sent_after_it()
    {
        using var rig = HuntScriptRig.InAFight(Hunt(), ready: r => Slave(r, First, 3, health: 5000));
        Assert.True(rig.RunUntil(() => rig.Swings > 1, 30), rig.Tail(60));
        var before = rig.Attacks.Count;

        rig.HeDies("Tusker Slave");
        var status = rig.Run(60);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Failed, rig.Tail(60));
        Assert.Equal(before, rig.Attacks.Count);
        Assert.Contains("died", rig.Fight.Failure, StringComparison.Ordinal);
    }

    /// <summary>A wall along a line of the floor at <paramref name="north"/>, from one place east to another.</summary>
    private static Func<Vector3, Vector3, bool> Wall(float north, float west, float east) => (from, to) =>
    {
        if ((from.Y - north) * (to.Y - north) >= 0)
        {
            return true;
        }

        var at = from.X + ((to.X - from.X) * ((north - from.Y) / (to.Y - from.Y)));
        return at < west || at > east;
    };
}
