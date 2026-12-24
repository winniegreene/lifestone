using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The seconds an attacker has before he runs past it, and what takes up again one that he ran past.</summary>
public sealed partial class SwingFightBackTests
{
    /// <summary>How far off an attacker stands that he has to walk to, metres from centre to centre.</summary>
    private const float FarOff = 12;

    /// <summary>An attacker of another name, which a notice of an attack tells from the first.</summary>
    private static void Tusker(HuntScriptRig r, double north, double east = 0, uint health = 100) => r.PlaceCreature(Second, "Armored Tusker", north, health, 11540, eastMetres: east);

    /// <summary>Puts a creature <paramref name="north"/> metres from him.</summary>
    private static void StandsAt(HuntScriptRig r, uint guid, float north)
    {
        Assert.True(r.Session.State.Objects.TryGet(guid, out var o) && o.Position is not null);
        r.MoveCreature(guid, r.Here.Frame.Origin + new Vector3(0, north, 0) - o!.Position!.Value.Frame.Origin);
    }

    private static void Until(HuntScriptRig rig, Func<bool> reached, double seconds = 60) => Assert.True(rig.RunUntil(reached, seconds), rig.Tail(60));

    /// <summary>He is in a fight-back with one that stopped him, before his first swing at it.</summary>
    private HuntScriptRig StoppedBy(Host host, uint health = 100)
    {
        var rig = On(host, r =>
        {
            Slave(r, First, 1.5, health: health);
            r.AttacksPlayer(First);
            r.Follows(First, "the far end");
        });
        Until(rig, () => rig.Logged("fight-back 1 on the "));
        return rig;
    }

    /// <summary>One he does not get to at first, and another beside him that takes him longer than the window to kill: the first still has a window of its own.</summary>
    [Theory]
    [InlineData(Host.Trip, false, FarOff)]
    [InlineData(Host.Quest, false, FarOff)]
    [InlineData(Host.Trip, true, FarOff)] // he had swung at it before it went off
    [InlineData(Host.Quest, true, FarOff)]
    [InlineData(Host.Trip, false, 1.5f)] // it is beside him when the other is dead
    [InlineData(Host.Quest, false, 1.5f)]
    [InlineData(Host.Station, false, 1.5f)]
    public void A_long_fight_with_one_attacker_takes_nothing_of_the_window_of_another(Host host, bool swungAt, float stands)
    {
        using var rig = StoppedBy(host, health: 200);
        Until(rig, () => swungAt ? rig.Swings == 2 : rig.Logged("fight-back: target 'Tusker Slave'"));
        StandsAt(rig, First, FarOff);
        Tusker(rig, -1.5, health: 250);
        rig.AttacksPlayer(Second);
        Until(rig, () => rig.Attacks.Any(a => a.Target == Second));
        var began = rig.Now;
        Until(rig, () => rig.Kills == 1);
        Assert.True(rig.Now - began > Skirmish.FightBackDecisionSeconds, $"the other fell in {rig.Now - began:0.0} s");
        StandsAt(rig, First, stands);

        Plays(rig, host);

        Assert.Equal(2, rig.Kills);
        Assert.False(rig.Logged("runs past"), rig.Tail(60));
    }

    /// <summary>One that keeps away from him, while others come to him: each of those is fought at once, and none of them gives the first another ten seconds.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void One_that_keeps_away_has_ten_seconds_in_all(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 0, east: Off(host));
            r.AttacksPlayer(First);
            r.Follows(First);
        });
        Until(rig, () => rig.Logged("fight-back: target 'Tusker Slave'"));
        var began = rig.Now;
        rig.Run(0.7 * Skirmish.FightBackDecisionSeconds);
        Tusker(rig, -1.5, health: 1);
        rig.AttacksPlayer(Second);

        Until(rig, () => rig.Logged("no swing at it in 10 s of this fight-back"));

        Assert.Equal(1, rig.Kills);
        Assert.InRange(rig.Now - began, Skirmish.FightBackDecisionSeconds, 1.5 * Skirmish.FightBackDecisionSeconds);
        Plays(rig, host);
    }

    /// <summary>It goes off, slower than he runs: each metre nearer is worth another try, however long the way.</summary>
    [Theory]
    [InlineData(Host.Trip, false)]
    [InlineData(Host.Quest, false)]
    [InlineData(Host.Trip, true)] // he had walked up to it once and swung at it: the way after it begins anew
    [InlineData(Host.Quest, true)]
    public void One_he_comes_nearer_to_is_not_run_past(Host host, bool again)
    {
        const float MetresAFrame = 0.165f; // 3.3 m a second, and he runs 4
        using var rig = !again ? StoppedBy(host) : On(host, r =>
        {
            Slave(r, First, 0, east: Off(host), health: 200);
            r.AttacksPlayer(First);
            r.Follows(First, "the far end");
        });
        Until(rig, () => rig.Swings == (again ? 1 : 0));
        Assert.Equal(again, rig.Logged("step for a line: to swing at 'Tusker Slave'"));
        StandsAt(rig, First, FarOff);
        var (began, asked) = (rig.Now, rig.Attacks.Count);
        Until(rig, () =>
        {
            rig.MoveCreature(First, new Vector3(0, MetresAFrame, 0));
            return rig.Attacks.Count > asked || rig.Logged("runs past");
        });

        Assert.False(rig.Logged("runs past"), rig.Tail(60));
        Assert.True(rig.Now - began > Skirmish.FightBackDecisionSeconds, $"he was there after {rig.Now - began:0.0} s");
        Plays(rig, host);
        Assert.Equal(1, rig.Kills);
    }

    /// <summary>Something in the way to one that stands holds him: he runs past it when the window is over, and not only at the bound of a step for a line.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void One_on_the_way_to_which_he_is_stuck_has_ten_seconds_too(Host host)
    {
        using var rig = StoppedBy(host);
        StandsAt(rig, First, FarOff);
        rig.Road.Stuck = true;
        var began = rig.Now;

        Until(rig, () => rig.Logged("runs past"));

        Assert.InRange(rig.Now - began, Skirmish.FightBackDecisionSeconds, Skirmish.LineStepSeconds);
        rig.Road.Stuck = false;
        Plays(rig, host);
    }

    /// <summary>It keeps away from him and comes beside him as its window ends, tried at each frame of the last second: one in his reach is swung at.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void One_that_comes_into_his_reach_as_the_window_ends_is_not_run_past(Host host)
    {
        const double Frame = 0.05; // the script's step, in seconds
        var frames = 0;
        while (true)
        {
            using var rig = On(host, r =>
            {
                Slave(r, First, 0, east: Off(host));
                r.AttacksPlayer(First);
                r.Follows(First);
            });
            Until(rig, () => rig.Logged("fight-back: target 'Tusker Slave'"));
            rig.Run(Skirmish.FightBackDecisionSeconds - 1 + (frames * Frame));
            if (rig.Logged("runs past"))
            {
                break; // its window is over
            }

            StandsAt(rig, First, 1.5f);
            Until(rig, () => rig.Attacks.Count > 0 || rig.Logged("runs past"));
            Assert.False(rig.Logged("runs past"), $"it came at frame {frames}: {rig.Tail(60)}");
            frames++;
        }

        Assert.True(frames * Frame >= 1, $"the window was over after {frames} frame(s) of the last second");
    }

    /// <summary>The survival layer holds the station for heals that take longer than the window, and longer than a step for a line may, and tells it so.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void The_seconds_a_heal_holds_him_are_no_part_of_the_window(Host host)
    {
        const double Held = 2 * Skirmish.FightBackDecisionSeconds;
        using var rig = StoppedBy(host);
        StandsAt(rig, First, FarOff);
        Until(rig, () => rig.Logged("step for a line: to swing at 'Tusker Slave'"));
        rig.RunIsHeld = static () => true;
        rig.Run(Held);
        rig.RunIsHeld = null;
        ((IStationHeld)rig.Station).NoteHeld(Held);

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.False(rig.Logged("runs past"), rig.Tail(60));
    }

    /// <summary>The server never answers his use of a thing, so he is busy for longer than the window (<c>ActionPolicy.UseSeconds</c>). One in his reach is not run past for that.</summary>
    [Theory]
    [MemberData(nameof(Hosts))]
    public void The_seconds_he_is_busy_with_one_in_his_reach_are_no_part_of_the_window(Host host)
    {
        using var rig = StoppedBy(host);
        rig.Server.UseHook = static _ => true;
        _ = rig.Session.Actions.Use(rig.Fighter.Items.First(i => i.Kind.Wcid == FighterKit.PotionWcid).Guid, ActionSource.Host);
        rig.Run(1.5 * Skirmish.FightBackDecisionSeconds);
        Assert.NotNull(rig.Session.Actions.BusyReason);
        Assert.Empty(rig.Attacks);

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.False(rig.Logged("runs past"), rig.Tail(60));
    }

    /// <summary>A quest's step that takes a thing from a creature.</summary>
    private static Quest TakesABowl(HuntScriptRig _) => QuestRig.Quest(
        "test-take",
        new QuestDone(null, "never said", null),
        null,
        QuestRig.Step(0, QuestStepKind.PickUp, "the bowl", target: new QuestThing(HuntScriptRig.TuskerSlave, "Tusker Slave"), item: new QuestThing(HuntScriptRig.BowlWcid, "Bowl")));

    private static void TakesIt(HuntScriptRig rig)
    {
        Until(rig, () => rig.Logged("quest_step: n=0 kind=pick-up what=the_bowl ok=yes"), 200);
        Clean(rig);
    }

    [Fact]
    public void A_steps_own_creature_is_still_killed_after_a_long_fight_on_the_way_to_it()
    {
        using var rig = On(TakesABowl, r => Slave(r, First, FarOff));
        Until(rig, () => rig.Logged("fight-back: target 'Tusker Slave'"));
        Tusker(rig, 0, east: 1.5, health: 250);
        rig.AttacksPlayer(Second);

        TakesIt(rig);

        Assert.Equal(2, rig.Kills);
    }

    /// <summary>One that kept away from him is left. It comes to him on the walk and hits him: he turns to it again.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void One_he_ran_past_that_comes_and_hits_him_on_the_walk_is_fought(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 0, east: Off(host));
            r.AttacksPlayer(First);
            r.Follows(First);
        });
        Until(rig, () => rig.Logged("runs past"));
        Assert.Empty(rig.Attacks);
        rig.Run(1);
        StandsAt(rig, First, 1.5f);

        Until(rig, () => rig.Kills == 1);
        Clean(rig);
        Assert.True(rig.Logged("it is no longer left"), rig.Tail(60));
    }

    /// <summary>The same while he is still in the fight-back, on his way to another: the window it had is over, and it has a new one.</summary>
    [Theory]
    [InlineData(Host.Trip)]
    [InlineData(Host.Quest)]
    public void One_he_ran_past_that_comes_and_hits_him_in_the_same_fight_is_fought(Host host)
    {
        using var rig = On(host, r =>
        {
            Slave(r, First, 0, east: Off(host));
            r.AttacksPlayer(First);
            r.Follows(First);
        });
        Until(rig, () => rig.Logged("fight-back: target 'Tusker Slave'"));
        Tusker(rig, 0, east: -Off(host));
        rig.AttacksPlayer(Second);
        rig.Follows(Second);
        Until(rig, () => rig.Logged("fight-back: target 'Armored Tusker'"));
        Assert.True(rig.Logged("runs past"), rig.Tail(60));
        StandsAt(rig, First, 1.5f);

        Plays(rig, host);

        Assert.Equal(1, rig.Kills);
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
        Assert.Equal(1, rig.LineCount(": the walk is stopped; health "));
    }

    /// <summary>The step's own creature kept away from him and was left. While he waits for another it comes to him and hits him.</summary>
    [Fact]
    public void A_steps_own_creature_he_ran_past_is_killed_when_it_comes_and_hits_him()
    {
        using var rig = On(TakesABowl, r =>
        {
            Slave(r, First, FarOff);
            r.Follows(First);
        });
        Until(rig, () => rig.Logged("no living Tusker Slave"));
        StandsAt(rig, First, 1.5f);
        rig.AttacksPlayer(First);

        TakesIt(rig);

        Assert.Equal(1, rig.Kills);
    }

    /// <summary>The way out falls due while the blow that kills is under way: the kill is counted before he goes.</summary>
    [Fact]
    public void A_kill_by_the_last_swing_before_the_way_out_is_counted()
    {
        using var rig = On(Host.Trip, r =>
        {
            Slave(r, First, 1.5, health: 1);
            r.AttacksPlayer(First);
        });
        Until(rig, () => rig.Swings == 1);
        Assert.Equal(0, rig.Kills);
        rig.Journey.Facts.WalkLeave = static (_, _, _) => "his health does not last the way";

        rig.Run(5);

        Clean(rig);
        Assert.Equal((1, 1), (rig.Swings, rig.Kills));
        Assert.Equal(1, rig.LineCount("'Tusker Slave' 0x80001001 is dead (1 run(s) of swings in this fight-back)"));
    }
}
