using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>What keeps his buffs up in a hunt of hours: the ground's of the ladder and an errand's are the same to him.</summary>
public sealed partial class AutopilotSwordsmanTests
{
    /// <summary>The bot's round runs out in the field. He goes home for a new one and then back to what he hunted.</summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void His_round_runs_out_in_the_hunt_and_he_goes_home_for_a_new_one_and_back(bool errand)
    {
        using var dats = DatSet.Open();
        var (w, hands) = AfterHisFirstJourney();
        FightsForReal(w, dats, w.Context, () => { });
        var hunts = errand ? HuntsForAnErrand(w) : null;
        var script = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.Logistics ? script(spec) : new ScriptedRun(spec.Name, _ => { LandHisRound(w); return ScenarioStatus.Succeeded; }, () => "sold=0 bought=0");
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = errand, Villa = false });
        autopilot.TrophyQuests = hunts is null ? [] : [hunts];
        int Fights() => w.Factory.Made.Count(m => m.Kind == StationKinds.DenFight);
        w.Run(autopilot, _ => Fights() == 1, 9000, _ => hands.Pump());
        var until = w.Now + 60;
        w.Run(autopilot, _ => w.Now >= until, 9000, _ => hands.Pump());
        Assert.Equal(1, Fights());
        var before = w.Factory.Made.Count;

        LandHisRound(w, seconds: 100);
        w.Run(autopilot, _ => Fights() == 2, 20000, _ => hands.Pump());

        Assert.Null(autopilot.StopName);
        output.WriteLine(string.Join(" ", w.Factory.Made.Select(m => m.Kind)));
        string[] after = [.. w.Factory.Made.Skip(before).Select(m => m.Kind)];
        Assert.Contains(StationKinds.Logistics, after);
        Assert.Equal(errand ? 1 : 0, after.Count(k => k == StationKinds.Quest));
        Assert.Equal(1, autopilot.BuffBotTrips);
    }

    /// <summary>His own lines are due in an errand's hunt: it stands still for his pass once nothing can reach him, and goes on where he stands.</summary>
    [Fact]
    public void An_errands_hunt_stands_still_for_his_own_pass()
    {
        var (w, hands) = AfterHisFirstJourney(mana: 400);
        HasLinesToCast(w, hands);
        var hunts = HuntsForAnErrand(w);
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [hunts];
        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 9000, _ => hands.Pump());
        HostileStands(w, 22);
        var before = w.Factory.Made.Count;
        var until = w.Now + 60;
        w.Run(autopilot, _ => w.Now >= until, 9000, _ => hands.Pump());
        Assert.Equal(before, w.Factory.Made.Count);

        CreatureGone(w);
        w.Run(autopilot, _ => w.Factory.Made.Count(m => m.Kind == StationKinds.DenFight) == 2, 9000, _ => hands.Pump());

        Assert.Equal(["buff", "den-fight"], w.Factory.Made.Skip(before).Select(m => m.Kind));
        Assert.Equal(AutopilotState.Trip, autopilot.State);
    }

    /// <summary>With no round to be had he hunts for no errand: he would meet its creatures on his own lines alone. So it is with the hunt of a quest's hold, which no step names.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void An_errands_hunt_waits_while_the_bot_gives_no_round(bool answers, bool hold)
    {
        var (w, hands) = AfterHisFirstJourney();
        var hunts = HuntsForAnErrand(w);
        if (hold)
        {
            hunts = hunts with { Steps = LadderErrandTests.Errand().Steps, Hunt = new QuestHunt(0x0163, HoldBeforeStep: 0, IdleSeconds: 300, "the test's own record") };
        }

        var script = w.Factory.Script!;
        w.Factory.Script = spec => spec.Kind != StationKinds.BuffBot || answers ? script(spec) : new ScriptedRun(spec.Name, _ => ScenarioStatus.Failed, () => "fail=absent") { Failure = "buff-bot: absent" };
        LandHisRound(w, seconds: 600); // some of the last one still stands
        var autopilot = w.Autopilot(Climb with { Level = 30, LadderQuests = true, Villa = false });
        autopilot.TrophyQuests = [hunts];
        var told = new List<string>();
        autopilot.Story.Changed += () => told.Add(autopilot.Story.Back(0).Text);

        w.Run(autopilot, _ => w.Factory.Made.Any(m => m.Kind == StationKinds.DenFight), 20000, _ => hands.Pump());

        Assert.Equal(answers ? 1 : 0, w.Factory.Made.Count(m => m.Kind == StationKinds.Quest));
        Assert.Equal(answers ? 0 : 1, told.Count(t => t == AutopilotPlain.WaitsForRound("the quest A test errand")));
    }

    /// <summary>An errand of his band that hunts on the ground of the test. Its station is the real one, and its fights and passes are the factory's.</summary>
    private static Quest HuntsForAnErrand(ApWorld w)
    {
        var errand = LadderErrandTests.Errand(from: 5, before: 30) with
        {
            Steps = [TrophyQuestTests.Step(0, QuestStepKind.HuntUntil, "the motes") with { Item = new QuestThing(6353, "Pyreal Mote"), Count = 16, Ground = Redoubt }],
        };
        w.Quests = new QuestTimers("Hazzard");
        var script = w.Factory.Script!;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Quest)
            {
                return script(spec);
            }

            var arrival = w.Ground.ArrivalDestination().Location.Position;
            w.Trip.Vendor.StandAt(arrival.CellId, arrival.Local);
            return new QuestRun(w.Context(), errand, JourneyPlans.FromHome, (s, c) => w.Factory.Create(s).Start(c));
        };
        return errand;
    }
}
