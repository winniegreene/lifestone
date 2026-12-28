using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>His way home by /lifestone, which binds the hands for 15 seconds, with something on him or running at him.</summary>
public sealed partial class SwingFightBackTests
{
    private const string TooShort = "/lifestone binds the hands for 15.1 s, which cost 40 health under 2.6/s, and 10 is left";
    private const string FightsFirst = "he lives through the fight with the 1 on him or running at him";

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

    /// <summary>His health lasts the motion, but one runs at him and he lives through that fight: he waits for it, fights it, and /lifestone goes out when it is dead.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_runs_at_him_is_fought_before_he_goes_home(bool rungChange)
    {
        const double Comes = 3;
        using var rig = GoesHome(rungChange, r =>
        {
            Slave(r, First, 14);
            r.Journey.Facts.FightsFirst = _ => r.Lives(First) ? FightsFirst : null;
        });
        var (began, there) = (rig.Now, false);
        var told = HearsHimOut(rig, () =>
        {
            if (!there && rig.Now - began >= Comes)
            {
                there = true;
                rig.MoveCreature(First, new(0, -12.5f, 0));
                rig.AttacksPlayer(First, every: 2);
            }
        });

        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Station.Failure + rig.Tail(60));
        Clean(rig);
        Assert.Equal(1, rig.Kills);
        Assert.True(told.SentAfter > Comes && rig.LastSend(GameActionTypes.TargetedMeleeAttack, First) < Commands(rig).Single(), rig.Tail(60));
        Assert.Single(rig.Log.Lines, l => l.Contains("he fights back first, then goes home (" + FightsFirst, StringComparison.Ordinal));
        Assert.Equal(AutopilotPlain.FightsBeforeHome("Tusker Slave", RemedyTimes.Lifestone, rig.Session.State.Policy.Role), told.Sentences[0]);
    }

    /// <summary>The fight before the way home turns, he would no longer live through it, and his health still lasts the command: he breaks it off and goes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void He_breaks_the_fight_off_for_the_way_home_when_it_turns(bool rungChange)
    {
        using var rig = GoesHome(rungChange, r =>
        {
            Slave(r, First, 1.5, health: 10_000);
            r.AttacksPlayer(First, every: 2);
            r.Journey.Facts.FightsFirst = _ => r.Swings < 3 ? FightsFirst : null;
        });
        _ = HearsHimOut(rig);

        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Station.Failure + rig.Tail(60));
        Clean(rig);
        Assert.Equal((0, 3), (rig.Kills, rig.Swings));
        Assert.Single(Commands(rig));
        Assert.False(rig.Logged("the fight-back killed nothing"), rig.Tail(60));
    }

    /// <summary>The fight stands on the edge: it looks won whenever he turns for home and lost after each swing. He breaks it off once; the second time without a kill the command goes out.</summary>
    [Fact]
    public void A_fight_on_the_edge_does_not_hold_him_there()
    {
        var (swung, asked) = (0, 9);
        using var rig = GoesHome(rungChange: false, r =>
        {
            Slave(r, First, 1.5, health: 10_000);
            r.AttacksPlayer(First, every: 2);
            r.Journey.Facts.FightsFirst = _ =>
            {
                (asked, swung) = (r.Swings > swung ? 1 : asked + 1, r.Swings);
                return asked <= 2 ? null : FightsFirst; // the ask that breaks the fight off, and the one after it
            };
        });
        _ = HearsHimOut(rig);

        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Station.Failure + rig.Tail(60));
        Clean(rig);
        Assert.Equal((0, 2), (rig.Kills, rig.Swings));
        Assert.Single(Commands(rig));
        Assert.True(rig.Logged("/lifestone is sent now, and his health lasts it: the fight-back killed nothing"), rig.Tail(60));
    }

    /// <summary>
    /// The way home is put off by no more than the command's own motion with nobody in reach, and by one fight-back that kills nothing. Then the command goes out whatever his health is, and the player is told so when it may not
    /// last.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, "no attacker stood in reach")]
    [InlineData(true, false, false, "the fight-back killed nothing")]
    [InlineData(true, true, false, "fight-back:recall-home:swing-stalled")]
    [InlineData(false, false, true, "no attacker stood in reach")]
    [InlineData(true, false, true, "the fight-back killed nothing")]
    public void A_way_home_is_not_put_off_for_good(bool attacker, bool deaf, bool lasts, string why)
    {
        using var rig = GoesHome(rungChange: false, r =>
        {
            if (attacker)
            {
                Slave(r, First, 1.5);
                r.AttacksPlayer(First, every: 2);
            }

            (r.HitRate, r.Deaf) = (0, deaf);
            if (lasts)
            {
                r.Journey.Facts.FightsFirst = _ => FightsFirst;
            }
            else
            {
                r.Journey.Facts.WayHomeShort = _ => TooShort;
            }
        });
        var told = HearsHimOut(rig);

        Assert.True(rig.Status == ScenarioStatus.Succeeded, rig.Station.Failure + rig.Tail(60));
        Clean(rig);
        Assert.Single(Commands(rig));
        Assert.Single(rig.Log.Lines, l => l.Contains((lasts ? "/lifestone is sent now, and his health lasts it: " : "/lifestone is sent whatever his health is: ") + why, StringComparison.Ordinal));
        var role = rig.Session.State.Policy.Role;
        string[] fights = attacker ? [AutopilotPlain.FightsBeforeHome("Tusker Slave", RemedyTimes.Lifestone, role)] : [];
        string[] goes = lasts ? [] : [AutopilotPlain.GoesHomeAnyway(attacker, role)];
        Assert.Equal([.. fights, .. goes], told.Sentences);
        Assert.InRange(told.LongestSilence, 0, RemedyTimes.Lifestone + 5); // the wait for an attacker and the command's own motion are the longest
        Assert.Equal(attacker && !deaf, told.SentAfter > AutopilotWatchdogs.BaseSeconds(AutopilotState.Travel)); // the fight-back's own bound is longer than the travel state's
        if (!attacker)
        {
            Assert.InRange(told.SentAfter, RemedyTimes.Lifestone, RemedyTimes.Lifestone + 1);
        }
    }

    /// <summary>A walk turns for home, and one is on him that he lives through: he fights it first, then /lifestone goes out. One he does not live through he leaves standing.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_walks_retreat_fights_first_what_he_lives_through(bool lives)
    {
        using var rig = On(Host.Trip, r =>
        {
            HasALifestone(r);
            Slave(r, First, 1.5);
            r.AttacksPlayer(First, every: 2);
            r.Journey.Facts.FightsFirst = _ => lives && r.Lives(First) ? FightsFirst : null;
            r.Journey.Facts.WalkLeave = static (_, _, _) => "his health does not last the way";
        });

        Assert.True(rig.RunUntil(() => Commands(rig).Length > 0, 100), rig.Tail(60));

        Clean(rig);
        Assert.True(rig.Logged("retreat on run: check before: "), rig.Tail(60));
        Assert.Equal(lives ? 1 : 0, rig.Kills);
        Assert.Equal(lives ? 1 : 0, rig.LineCount("he fights back first, then goes home (" + FightsFirst));
    }

    private HuntScriptRig GoesHome(bool rungChange, Action<HuntScriptRig> ready) => _rig = HuntScriptRig.OnTheRoad(
        (_, context) => (rungChange ? (IStation)new RungChangeStation(RungDirection.Home) : new RecallHomeStation()).Start(context),
        r =>
        {
            HasALifestone(r);
            ready(r);
        });

    private static void HasALifestone(HuntScriptRig r)
    {
        var home = r.Journey.Dungeon.Home;
        r.Sanctuary = new AcePosition(home.LifestoneCell, home.LifestonePoint.X, home.LifestonePoint.Y, home.LifestonePoint.Z);
    }

    /// <summary>Where in the order of the sends each /lifestone stands.</summary>
    private static int[] Commands(HuntScriptRig rig) => [.. rig.Sends.Select((s, i) => (s.Type, i)).Where(s => s.Type == GameActionTypes.TeleToLifestone).Select(s => s.i)];

    /// <summary>Runs the station to its end: the sentences it told the autopilot, the longest it went without a sign of work, and the seconds until the command went out.</summary>
    private static (List<string> Sentences, double LongestSilence, double SentAfter) HearsHimOut(HuntScriptRig rig, Action? each = null)
    {
        var (began, saidAt, silence, sent) = (rig.Now, double.NegativeInfinity, 0.0, double.NaN);
        List<string> sentences = [];
        rig.RunUntil(
            () =>
            {
                each?.Invoke();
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
