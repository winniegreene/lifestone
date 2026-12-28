using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The fights of a quest: what it hunts before the way out and on its walks, what a step kills, and what stands in the lane.</summary>
public sealed partial class SwingFightBackTests
{
    private HuntScriptRig On(Func<HuntScriptRig, Quest> quest, Action<HuntScriptRig> ready) =>
        _rig = HuntScriptRig.OnTheRoad((r, context) => new QuestRun(context, quest(r), JourneyPlans.FromHome, null), ready);

    /// <summary>The walk of a quest whose dungeon is the floor he stands on.</summary>
    private static Quest Hunts(HuntScriptRig r, int? holdBefore) => WalkQuest(r.Floors(30)) with
    {
        Hunt = new QuestHunt(HuntScriptRig.FloorCell >> 16, holdBefore, 60, "test"),
    };

    /// <summary>The same with a hand-in that falls 45 experience short of the next level: two kills of the rig's 30 each.</summary>
    private static Quest Holds(HuntScriptRig r)
    {
        var q = r.Session.State.Self.Qualities;
        var next = q.Level + 1;
        return Hunts(r, holdBefore: 0) with
        {
            Ladder = new QuestLadder(q.Level, next, Once: false),
            Experience = new QuestExperience((long)r.Table.CharacterLevelXpList[next] - q.TotalExperience - 45, QuestExperienceKind.Fixed, null, null, "test"),
        };
    }

    [Fact]
    public void A_hold_before_the_way_out_lasts_until_his_kills_pay_for_the_level()
    {
        using var rig = On(Holds, r =>
        {
            r.Session.UseStatTables(r.Table, null);
            Slave(r, First, 1.5);
            r.AttacksPlayer(First);
            Slave(r, Second, 0, east: 22); // it does not come to him: the hold goes to it
        });

        Plays(rig, Host.Quest);

        Assert.Equal(2, rig.Kills);
        Assert.Equal(1, rig.LineCount("hold: check after: reached"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1)] // a step that collects: he turns only to what he sees
    public void A_walk_in_the_quests_dungeon_stops_for_a_creature_that_never_attacked_him(int? holdBefore)
    {
        using var rig = On(r => Hunts(r, holdBefore), r => Slave(r, First, 15, east: 10));

        Plays(rig, Host.Quest);

        Assert.Equal(1, rig.Kills);
        Assert.True(rig.Logged("hunt: target Tusker Slave (0x80001001"), rig.Tail(60));
    }

    [Fact]
    public void A_step_that_takes_a_thing_from_a_creature_kills_it_and_loots_it()
    {
        using var rig = On(
            _ => QuestRig.Quest(
                "test-take",
                new QuestDone(null, "never said", null),
                null,
                QuestRig.Step(0, QuestStepKind.PickUp, "the bowl", target: new QuestThing(HuntScriptRig.TuskerSlave, "Tusker Slave"), item: new QuestThing(HuntScriptRig.BowlWcid, "Bowl"))),
            r => Slave(r, First, 12));

        Assert.True(rig.RunUntil(() => rig.Logged("quest_step: n=0 kind=pick-up what=the_bowl ok=yes"), 200), rig.Tail(60));
        Clean(rig);

        Assert.Equal(1, rig.Kills);
        Assert.True(rig.Logged("the skirmish swings"), rig.Tail(60));
        Assert.True(rig.Held(HuntScriptRig.BowlWcid, out _), rig.Tail(60));
    }

    /// <summary>A quest of one step, which hunts the ground he stands on for a bowl.</summary>
    private static QuestRun HuntsForABowl(HuntScriptRig r, JourneyContext context, Action<FightScenario>? made = null) => new(
        context,
        QuestRig.Quest(
            "test-hunt",
            new QuestDone(null, "never said", null),
            null,
            QuestRig.Step(0, QuestStepKind.HuntUntil, "a bowl", item: new QuestThing(HuntScriptRig.BowlWcid, "Bowl")) with { Count = 1, Ground = "black-spawn-den-aluvian" }),
        JourneyPlans.FromHome,
        (spec, c) => new ScenarioStation(
            spec.Name,
            StationNeeds.None,
            _ =>
            {
                var fight = new FightScenario(GearKit.Of([]), c.Spells, new BuffOptions(), JourneyStations.DenFightOptions(spec, new FightOptions(), []), new HuntScriptRig.ScriptWalk { Rig = r }, c.Log, endSession: false, stages: FightStages.Mode);
                made?.Invoke(fight);
                return fight;
            },
            s => ((FightScenario)s).VerdictFields(),
            static (_, status) => status == ScenarioStatus.Succeeded).Start(c));

    /// <summary>A kill task's step and a hunt's step hand the ground to the hunt (<see cref="FightScenario"/>), which swings for him by itself.</summary>
    [Fact]
    public void A_step_that_hunts_a_ground_is_the_hunts_own_fight()
    {
        FightScenario? fight = null;
        using var rig = _rig = HuntScriptRig.OnTheRoad((r, context) => HuntsForABowl(r, context, made => fight = made), r => Slave(r, First, 12));

        Assert.True(rig.RunUntil(() => rig.Logged("quest_step: n=0 kind=hunt-until what=a_bowl ok=yes"), 200), rig.Tail(60));
        Clean(rig);

        Assert.Equal((1, 1), (rig.Kills, fight!.Tally.Kills));
        Assert.NotEmpty(rig.Attacks);
        Assert.DoesNotContain(rig.Sends, s => s.Type is GameActionTypes.CastTargetedSpell or GameActionTypes.CastUntargetedSpell);
    }

    /// <summary>
    /// The creature has not attacked. It stands where the walk cannot go round it, or its awareness covers the start of a jump (live 2026-12-28 19:03:04 UTC, the shaft of the Carved Cave on the way to a portal). The refusal names it.
    /// </summary>
    [Theory]
    [InlineData(Host.Trip, false)]
    [InlineData(Host.Trip, true)]
    [InlineData(Host.Quest, false)]
    [InlineData(Host.Quest, true)]
    public void A_creature_in_the_lane_is_fought_and_the_same_walk_goes_on(Host host, bool jump)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 6);
            r.Road.Refuses = walk => walk.Destination.Location.Name != "the far end" || !r.Lives(First) ? null
                : jump ? $"leg-in-a-fight: the RunningJump sill-jump 0x018F0227>0x018F0235: creature 0x{First:X8} stands 6.0 m from her, inside its awareness (25.2 m): no jump is taken in a fight"
                : $"npc-in-lane:0x{First:X8}";
        });

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.True(rig.Logged("check before: the walk to the far end is blocked by 'Tusker Slave'"), rig.Tail(60));
    }

    /// <summary>It stands past a drop (the Halls of the Lost Light, 0x01CE0164 from 0x01CE019E), and no walk leads up to it: its body is off the plans of the same walk, and he meets it on the way.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void A_creature_in_the_lane_past_a_drop_is_no_body_on_the_same_walk(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 20);
            var board = r.Session.State.Objects.WalkAwareness;
            board.KeepClearOf([First]);
            r.Road.Refuses = walk => walk.Destination.Location.Name != "the far end" ? "walk-only: reaching the firing position requires a jump or drop"
                : board.IsKeptClear(First) ? $"npc-in-lane:0x{First:X8}" : null;
        });

        Plays(rig, host);

        Assert.True(rig.Logged("'Tusker Slave' 0x80001001 still stands (the fight left it): its body is off this walk's plans"), rig.Tail(60));
    }

    /// <summary>
    /// The corridor leads 80 m away from its end before it turns, and something stops him on it more often than the long window counts (<see cref="WalkStops.LongWindow"/>).
    /// He stands farther from its end at every stop in the straight line, and the way left grows shorter all the time.
    /// </summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void Held_up_again_and_again_on_a_winding_way_he_goes_on_while_the_way_left_grows_shorter(Host host)
    {
        const int Stops = 8;
        var met = 0u;
        using var rig = On(host, r =>
        {
            r.Road.Winds["the far end"] = [r.Floors(-80).Origin, r.Floors(-80, 10).Origin, r.Floors(30, 10).Origin];
            r.Road.OnWalk = (walk, gone) =>
            {
                if (walk.Destination.Location.Name == "the far end" && gone > 6 && met < Stops && !r.Lives(First + met))
                {
                    Slave(r, First + ++met, 2);
                    r.Follows(First + met, "the far end");
                    r.AttacksPlayer(First + met);
                }
            };
        });

        Assert.True(rig.RunUntil(() => rig.Logged(host == Host.Trip ? $"after fight-back {Stops}: arrived by Run" : GoesOn(host)), 400), rig.Tail(60));

        Clean(rig);
        Assert.Equal(Stops, rig.Kills);
        Assert.True(rig.Logged($"stop {Stops}: gaining: "), rig.Tail(60));
    }

    [Fact]
    public void A_trip_tells_that_a_creature_stands_in_the_way()
    {
        using var rig = On(Host.Trip, r =>
        {
            Slave(r, First, 6);
            r.Road.Refuses = walk => walk.Destination.Location.Name == "the far end" && r.Lives(First) ? $"npc-in-lane:0x{First:X8}" : null;
        });

        Until(rig, () => rig.Swings > 0);

        Assert.StartsWith("A Tusker Slave stands in the way: ", Told(rig), StringComparison.Ordinal);
    }

    /// <summary>The player reads why he stops for a creature that never attacked him.</summary>
    [Theory]
    [InlineData(FightCause.TheQuest, "The quest asks for a Tusker Slave: ")]
    [InlineData(FightCause.InTheWay, "A Tusker Slave stands in the way: ")]
    [InlineData(FightCause.InSight, "Hunting on the quest's way, and a Tusker Slave is in sight: ")]
    public void What_a_quest_stops_him_for_is_told_with_its_reason(FightCause reason, string why)
    {
        using var rig = On(
            r => reason switch { FightCause.TheQuest => TakesABowl(r), FightCause.InTheWay => WalkQuest(r.Floors(30)), _ => Hunts(r, holdBefore: null) },
            r =>
            {
                Slave(r, First, 6);
                r.Road.Refuses = walk => reason == FightCause.InTheWay && walk.Destination.Location.Name == "the far end" && r.Lives(First) ? $"npc-in-lane:0x{First:X8}" : null;
            });

        Until(rig, () => rig.Swings > 0);

        Assert.StartsWith(why, Told(rig), StringComparison.Ordinal);
        Assert.Null(AutopilotPlain.Jargon(Told(rig)!));
    }
}
