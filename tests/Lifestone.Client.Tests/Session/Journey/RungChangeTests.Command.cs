using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>A travel leg's retreat for a role whose way home is /lifestone, which binds the hands for 15 seconds.</summary>
public sealed partial class RungChangeTests
{
    /// <summary>
    /// The leave is due on the run leg with an attacker on him. His health lasting the command, it is sent; not lasting it, he walks back to where the leg began, with none sent and the reason in the line. The leg asks once it is
    /// due, so it holds for every reason a leg retreats for.
    /// </summary>
    [Theory]
    [InlineData(null, 1, "recall", "retreat-failed:run:recall:no-teleport")] // this server answers no /lifestone
    [InlineData("/lifestone binds the hands for 15.1 s, which cost 40 health under 2.6/s, and 10 is left", 0, "walk-back", "retreat:run:walked-back")]
    public void His_leg_sends_the_command_only_while_his_health_lasts_it(string? tooShort, int sent, string way, string fail)
    {
        const uint Attacker = 0x80001944;
        var (t, ground) = RetreatRig(recall: false, line: 0);
        t.R.H.State.Policy = Policies.Swordsman();
        FirstRunAttacked(t, () =>
        {
            t.Attacker(Attacker, "Tusker Slave", 3f, wcid: 999_999);
            t.Caster.SetHealth(10);
        });
        var context = t.Context(ground);
        context.Facts.WalkLeave = (_, _, _) => "next-hit-kills at health 10/200 under the 50% line (walk)";
        context.Facts.WayHomeShort = _ =>
        {
            t.Kill(Attacker); // the way back is then clear
            return tooShort;
        };
        var (run, status) = t.RunStation(new RungChangeStation(), context);

        Assert.Equal((ScenarioStatus.Failed, sent), (status, t.R.H.Net.Of(FakeSendKind.TeleToLifestone).Count));
        Assert.Contains($" fail={fail} ", run.VerdictFields(), StringComparison.Ordinal);
        var line = Assert.Single(t.Lines("retreat on run: check before: "), l => l.Contains("-> way=" + way, StringComparison.Ordinal));
        Assert.True(tooShort is null || line.Contains(tooShort, StringComparison.Ordinal), line);
        Assert.Empty(t.Lines("retreat on run: the pound rule"));
    }

    /// <summary>
    /// A way home begun with an attacker on him, under whose blows his health does not last the command's motion: he fights back where he stands, and /lifestone goes once the creature is dead. The recall-home station is what every way
    /// home of the level up job runs, a failed station's and the end of a run's among them. The rung change's own recall is the other caller.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_way_home_his_health_does_not_last_begins_with_a_fight_back(bool rungChange)
    {
        var (t, context) = AwayFromHome();
        t.Attacker(OnHim, "Tusker Slave", 3f, wcid: 999_999);
        t.CastAt = (_, target) => t.Kill(target);
        context.Facts.WayHomeShort = _ => t.R.H.State.Objects.TryGet(OnHim, out var _) ? TooShort : null;
        var told = new Told(t);
        var hits = ItKeepsHitting(t);
        var (run, status) = t.RunStation(rungChange ? new RungChangeStation(RungDirection.Home) : new RecallHomeStation(), context, each: () =>
        {
            hits();
            told.Read();
        });

        var trace = run.VerdictFields() + " | " + string.Join(" ", t.Events) + " | " + string.Join(" | ", t.R.H.Log.Lines.TakeLast(12));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        var attack = t.Events.FindIndex(e => e.EndsWith("@80001944", StringComparison.Ordinal));
        Assert.True(attack >= 0 && attack < t.Events.IndexOf("lifestone"), trace);
        Assert.Single(t.Events, "lifestone");
        Assert.Single(t.Lines("Tusker Slave stands 3 m off: he fights back first, then goes home (" + TooShort));
        Assert.Empty(t.Lines("/lifestone is sent whatever his health is"));
        Assert.Equal(context.Dungeon.Home.LifestoneCell >> 16, t.Landblock);
        Assert.Equal([AutopilotPlain.FightsBeforeHome("Tusker Slave", RemedyTimes.Lifestone, t.R.H.State.Policy.Role)], told.Sentences);
    }

    /// <summary>The way home is put off by no more than the command's own motion with nobody in reach, and by one fight-back that kills nothing. Then the command goes whatever his health is, and the log and the panel say why. None of it is a stuck state to the autopilot's watchdog.</summary>
    [Theory]
    [InlineData(false, false, "no attacker stood in reach")]
    [InlineData(true, false, "the fight-back killed nothing")]
    [InlineData(true, true, "the fight-back killed nothing")]
    public void A_way_home_is_not_put_off_for_good(bool attacker, bool resists, string why)
    {
        var (t, context) = AwayFromHome();
        if (attacker)
        {
            t.Attacker(OnHim, "Tusker Slave", 3f, wcid: 999_999);
            t.CastAt = resists ? (_, target) => t.Resisted(target) : null; // a cast with no answer at all is given up after two
        }

        context.Facts.WayHomeShort = _ => TooShort;
        var started = t.Now;
        double? sent = null;
        var told = new Told(t);
        var hits = ItKeepsHitting(t);
        var (run, status) = t.RunStation(new RecallHomeStation(), context, each: () =>
        {
            hits();
            told.Read();
            sent ??= t.Events.Contains("lifestone") ? t.Now - started : null;
        });

        Assert.True(status == ScenarioStatus.Succeeded, run.VerdictFields() + " | " + string.Join(" | ", t.R.H.Log.Lines.TakeLast(12)));
        Assert.Single(t.Events, "lifestone");
        Assert.Single(t.Lines("/lifestone is sent whatever his health is: " + why));
        var role = t.R.H.State.Policy.Role;
        string[] said = [.. attacker ? [AutopilotPlain.FightsBeforeHome("Tusker Slave", RemedyTimes.Lifestone, role)] : Array.Empty<string>(), AutopilotPlain.GoesHomeAnyway(attacker, role)];
        Assert.Equal(said, told.Sentences);
        Assert.InRange(told.LongestSilence, 0, RemedyTimes.Lifestone + 5); // the wait for an attacker and the command's own motion are the longest
        Assert.Equal(resists, sent > AutopilotWatchdogs.BaseSeconds(AutopilotState.Travel)); // the fight-back's own bound is longer than the travel state's
        if (!attacker)
        {
            Assert.InRange(sent!.Value, RemedyTimes.Lifestone, RemedyTimes.Lifestone + 1);
        }
    }

    /// <summary>What the running station tells the autopilot: its sentences, and the longest it went without a sign of work.</summary>
    private sealed class Told(RungRig t)
    {
        private readonly double _began = t.Now;
        private double _saidAt = double.NegativeInfinity;

        public List<string> Sentences { get; } = [];

        public double LongestSilence { get; private set; }

        public void Read()
        {
            LongestSilence = Math.Max(LongestSilence, t.Now - ((t.Running as IStationWorking)?.WorkedAt ?? _began));
            if ((t.Running as IStationSays)?.Said is { } said && said.At > _saidAt)
            {
                _saidAt = said.At;
                Sentences.Add(said.Text);
            }
        }
    }

    /// <summary>The creature on him, while it lives, hits him every two seconds.</summary>
    private static Action ItKeepsHitting(RungRig t)
    {
        var next = 0.0;
        return () =>
        {
            if (t.Now >= next && t.R.H.State.Objects.TryGet(OnHim, out _))
            {
                next = t.Now + 2;
                t.Hit("Tusker Slave", 2);
            }
        };
    }

    private const uint OnHim = 0x80001944;

    private const string TooShort = "/lifestone binds the hands for 15.1 s, which cost 40 health under 2.6/s, and 10 is left";

    /// <summary>The swordsman at the gem's drop on the island, on a server that answers /lifestone.</summary>
    private static (RungRig Rig, JourneyContext Context) AwayFromHome()
    {
        var (t, ground) = RetreatRig(recall: false, line: 0);
        t.R.H.State.Policy = Policies.Swordsman();
        t.CommandTo = (ground.Home.LifestoneCell, ground.Home.LifestonePoint);
        t.Put(0xF6820033, new Vector3(145.7f, 49.9f, 58f));
        return (t, t.Context(ground));
    }
}
