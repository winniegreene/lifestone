using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>His way home by /lifestone, which binds the hands for 15 seconds, with something on him.</summary>
public sealed partial class SwingFightBackTests
{
    private const string TooShort = "/lifestone binds the hands for 15.1 s, which cost 40 health under 2.6/s, and 10 is left";

    /// <summary>
    /// A way home begun with an attacker on him, under whose blows his health does not last the command's motion: he fights back where he stands, and /lifestone goes out when it is dead. The recall station is the one every way
    /// home of the level up job runs, a failed station's and the end of a run's among them. The rung change's own recall is the other caller.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_way_home_his_health_does_not_last_begins_with_a_fight_back(bool rungChange)
    {
        using var rig = GoesHome(rungChange, r =>
        {
            Slave(r, First, 1.5);
            r.AttacksPlayer(First, every: 2);
            r.Journey.Facts.WayHomeShort = _ => r.Lives(First) ? TooShort : null;
        });
        var told = HearsHimOut(rig);

        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Station.Failure + rig.Tail(60));
        Clean(rig);
        Assert.Equal(1, rig.Kills);
        Assert.True(rig.LastSend(GameActionTypes.TargetedMeleeAttack, First) < Commands(rig).Single(), rig.Tail(60));
        Assert.Single(rig.Log.Lines, l => l.Contains("Tusker Slave stands 1.5 m off: he fights back first, then goes home (" + TooShort, StringComparison.Ordinal));
        Assert.False(rig.Logged("/lifestone is sent whatever his health is"), rig.Tail(60));
        Assert.Equal(rig.Journey.Dungeon.Home.LifestoneCell, rig.Here.CellId);
        string[] fights = rungChange ? [AutopilotPlain.StopsToFight("Tusker Slave", walksUp: false)] : []; // the recall station says only its own
        Assert.Equal([AutopilotPlain.FightsBeforeHome("Tusker Slave", RemedyTimes.Lifestone, rig.Session.State.Policy.Role), .. fights], told.Sentences);
    }

    /// <summary>The way home is put off by no more than the command's own motion with nobody in reach, and by one fight-back that kills nothing. Then the command goes out whatever his health is, and the player is told so.</summary>
    [Theory]
    [InlineData(false, false, "no attacker stood in reach")]
    [InlineData(true, false, "the fight-back killed nothing")]
    [InlineData(true, true, "fight-back:recall-home:swing-stalled")]
    public void A_way_home_is_not_put_off_for_good(bool attacker, bool deaf, string why)
    {
        using var rig = GoesHome(rungChange: false, r =>
        {
            if (attacker)
            {
                Slave(r, First, 1.5);
                r.AttacksPlayer(First, every: 2);
            }

            (r.HitRate, r.Deaf) = (0, deaf);
            r.Journey.Facts.WayHomeShort = _ => TooShort;
        });
        var told = HearsHimOut(rig);

        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Station.Failure + rig.Tail(60));
        Clean(rig);
        Assert.Single(Commands(rig));
        Assert.Single(rig.Log.Lines, l => l.Contains("/lifestone is sent whatever his health is: " + why, StringComparison.Ordinal));
        var role = rig.Session.State.Policy.Role;
        string[] said = [.. attacker ? [AutopilotPlain.FightsBeforeHome("Tusker Slave", RemedyTimes.Lifestone, role)] : Array.Empty<string>(), AutopilotPlain.GoesHomeAnyway(attacker, role)];
        Assert.Equal(said, told.Sentences);
        Assert.InRange(told.LongestSilence, 0, RemedyTimes.Lifestone + 5); // the wait for an attacker and the command's own motion are the longest
        Assert.Equal(attacker && !deaf, told.SentAfter > AutopilotWatchdogs.BaseSeconds(AutopilotState.Travel)); // the fight-back's own bound is longer than the travel state's
        if (!attacker)
        {
            Assert.InRange(told.SentAfter, RemedyTimes.Lifestone, RemedyTimes.Lifestone + 1);
        }
    }

    private HuntScriptRig GoesHome(bool rungChange, Action<HuntScriptRig> ready) => _rig = HuntScriptRig.OnTheRoad(
        (_, context) => (rungChange ? (IStation)new RungChangeStation(RungDirection.Home) : new RecallHomeStation()).Start(context),
        r =>
        {
            var home = r.Journey.Dungeon.Home;
            r.Sanctuary = new AcePosition(home.LifestoneCell, home.LifestonePoint.X, home.LifestonePoint.Y, home.LifestonePoint.Z);
            ready(r);
        });

    /// <summary>Where in the order of the sends each /lifestone stands.</summary>
    private static int[] Commands(HuntScriptRig rig) => [.. rig.Sends.Select((s, i) => (s.Type, i)).Where(s => s.Type == GameActionTypes.TeleToLifestone).Select(s => s.i)];

    /// <summary>Runs the station to its end: the sentences it told the autopilot, the longest it went without a sign of work, and the seconds until the command went out.</summary>
    private static (List<string> Sentences, double LongestSilence, double SentAfter) HearsHimOut(HuntScriptRig rig)
    {
        var (began, saidAt, silence, sent) = (rig.Now, double.NegativeInfinity, 0.0, double.NaN);
        List<string> sentences = [];
        rig.RunUntil(
            () =>
            {
                silence = Math.Max(silence, rig.Now - ((rig.Station as IStationWorking)?.WorkedAt ?? began));
                if ((rig.Station as IStationSays)?.Said is { } said && said.At > saidAt)
                {
                    saidAt = said.At;
                    sentences.Add(said.Text);
                }

                sent = double.IsNaN(sent) && Commands(rig).Length > 0 ? rig.Now - began : sent;
                return false;
            },
            400);
        return (sentences, silence, sent);
    }
}
