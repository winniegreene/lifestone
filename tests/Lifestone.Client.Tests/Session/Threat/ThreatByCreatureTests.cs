using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Tests.Session.Threat;

/// <summary>
/// The threat board holds who attacks her by creature (docs/automation-engine.md E2, <c>TODO(engine-threat-flip)</c>). The server's swing order that names her is an attack by the creature that sent it, at once; the damage, evasion
/// and spell notices name a name alone and are resolved to one creature by <see cref="AttackerResolution"/>, the rule the fight's own list uses. The board used to keep a last-attack time per name and answer for every living
/// creature of the name, so two things happened in the live shadow: it counted the strike at its notice, one strike delay after the fight did (a swing is an attack at once), and it went on answering "attacked" for a den of the
/// same name after she killed the one that hit her. Scripted sequences only; no creature is spawned.
/// </summary>
public sealed class ThreatByCreatureTests
{
    private const string Guard = "Tusker Guard";

    /// <summary>The creatures that hit her, as the guard's and the retreat line's queries ask for them.</summary>
    private static ThreatAnswer Hitters(ThreatRig t, Func<uint, bool>? skip = null) =>
        t.Board.Ask(t.View, new ThreatQuery(ThreatRig.LegReach, HostileWatch.AttackQuietSeconds, ThreatHeard.Hits, ThreatStanding.Attackers) { Skip = skip }, t.Now);

    [Fact]
    public void A_kill_leaves_nobody_attacking_though_two_of_its_name_stand_round_and_no_further_hit_came()
    {
        var t = new ThreatRig();
        _ = t.Board;
        using var leg = t.LegWatch(); // the old read, by name, beside the board
        var hitter = t.Creature(Guard, t.Listed, 3);
        var second = t.Creature(Guard, t.Listed, 9);
        var third = t.Creature(Guard, t.Listed, 14);
        t.Swing(hitter);
        t.Wait(0.14);
        t.Hit(Guard, 11);
        var before = t.AskOnHer();
        Assert.Equal((ThreatAnswerKind.Standing, hitter, 1), (before.Kind, before.Guid, before.Count));
        Assert.Equal((hitter, 1), (Hitters(t).Guid, Hitters(t).Count));

        t.Wait(1.5);
        t.Kill(hitter); // she killed it, and no further hit came

        Assert.False(t.AskOnHer().Any);
        Assert.False(Hitters(t).Any);
        Assert.Equal(0, t.Board.CreatureCount);
        Assert.Equal([second, third], t.Present(leg).Select(p => p.Guid).Order()); // the read by name still says the two neighbours are on her: the answer the board no longer gives
    }

    [Fact]
    public void A_swing_order_that_names_her_is_an_attack_at_once_and_the_notice_that_follows_it_is_the_swingers_blow()
    {
        var t = new ThreatRig();
        _ = t.Board;
        var near = t.Creature(Guard, t.Listed, 3); // of the name, nearer, doing nothing
        var swinger = t.Creature(Guard, t.Listed, 9); // past a melee blow's reach by the client's record
        t.Wait(1);
        Assert.False(t.AskOnHer().Any);

        t.Swing(swinger);
        var atTheSwing = t.AskOnHer();
        Assert.Equal((ThreatAnswerKind.Standing, swinger, 1, t.Now), (atTheSwing.Kind, atTheSwing.Guid, atTheSwing.Count, atTheSwing.At));
        Assert.False(Hitters(t).Any); // nothing landed yet: the reads of hits wait for the notice
        Assert.Equal((t.Now, t.Now, Guard), (t.Board.LastAttackAt, t.Board.Lull(t.Now, 10, ThreatHeard.Attacks).LastAt, t.Board.LastAttackBy)); // and the last attack from anyone is the swing's

        t.Wait(0.14); // the strike follows the swing by one attack animation
        t.Hit(Guard, 11);
        var atTheNotice = Hitters(t);
        Assert.Equal((ThreatAnswerKind.Standing, swinger, 1, t.Now), (atTheNotice.Kind, atTheNotice.Guid, atTheNotice.Count, atTheNotice.At)); // the swinger's, not the nearest of its name
        Assert.Null(t.Board.FindCreature(near));
        Assert.Equal((1, 1), (t.Board.Find(Guard)!.Hits, t.Board.Find(Guard)!.Swings)); // the kind's roster counts the notice once and the swing once

        t.Wait(3.5); // the swing is past the three seconds a notice is matched to it: this one has no swing order
        t.Hit(Guard, 5);
        Assert.Equal(2, Hitters(t).Count); // the nearest of the name, within a melee blow's reach, took this one; the swinger's hit is still inside the window
        Assert.NotNull(t.Board.FindCreature(near));
    }

    [Fact]
    public void A_notice_that_names_no_creature_is_on_the_roster_of_kinds_and_the_lull_and_credits_nobody()
    {
        var t = new ThreatRig();
        var board = t.Board;
        t.Creature(Guard, t.Listed, 12); // two of the name, both past a melee blow's reach: the hitter is not known
        t.Creature(Guard, t.Listed, 16);
        t.Hit(Guard, 9);
        t.Evade(Guard);

        Assert.Equal(0, board.CreatureCount);
        Assert.False(t.AskOnHer().Any);
        Assert.False(Hitters(t).Any);
        Assert.Equal((1, 2, 9.0), (board.Find(Guard)!.Hits, board.Find(Guard)!.Attacks, board.Find(Guard)!.Damage)); // the kind's own record keeps what it did to her
        Assert.Equal((t.Now, Guard), (board.LastHitAt, board.LastHitBy)); // and a lull is broken by it, whoever hit
        Assert.False(board.Lull(t.Now, 10).Quiet);
        Assert.Equal(new ThreatWindow(1, 9, 9), board.Window(Guard, t.Now, 10));

        t.Magic("Tusker Guard scorches you for 15 points with Flame Bolt III."); // a spell line has no reach: the nearest of the name cast it
        Assert.Equal(1, board.CreatureCount);
        Assert.Equal(12.0, Hitters(t).Metres);

        var stranger = t.Creature("Stranger", ThreatRig.Unlisted, 25); // the only living creature of its name: the name is its identity, wherever its record stands
        t.Hit("Stranger", 4);
        Assert.Equal(stranger, board.FindCreature(stranger)!.Guid);
        t.Hit("Nobody Here", 4); // no living creature of the name in the table at all
        Assert.Equal(2, board.CreatureCount);
    }

    /// <summary>
    /// The notice-only path for a creature that does not stand in melee: an immobile caster is no blow, but a thrower and an archer strike from range. No log of the sprint grounds shows either, so the bestiary's own records give the
    /// kinds (a recorded thrown range; a launcher by the world database's table) and the rule is read for them as it is for a Tusker.
    /// </summary>
    [Fact]
    public void A_thrower_and_an_archer_that_hit_from_range_are_credited_inside_their_kinds_reach_and_none_beyond_it()
    {
        var thrower = Bestiary.All.First(k => k.Offence.Ranged is { Spell: false, RangeMetres: > 10 } && k.Timing is not { Launcher: true });
        var archer = Bestiary.All.First(k => k.Offence.Ranged is null && k.Timing is { Launcher: true });
        var range = thrower.Offence.Ranged!.RangeMetres;
        var t = new ThreatRig();
        var board = t.Board;
        var inside = t.Creature("Thrower", thrower.Wcid, (float)(range - 5));
        t.Creature("Thrower", thrower.Wcid, (float)(range + 5));
        var shot = t.Creature("Archer", archer.Wcid, 50);
        t.Creature("Archer", archer.Wcid, 60);

        t.Hit("Thrower", 6);
        t.Evade("Archer");
        Assert.Equal(new[] { inside, shot }.Order(), Enumerable.Range(0, board.CreatureCount).Select(i => board.CreatureAt(i).Guid).Order()); // the nearest of each name inside its kind's reach, and no other

        var beyond = new ThreatRig();
        _ = beyond.Board;
        beyond.Creature("Archer", archer.Wcid, 80);
        beyond.Creature("Archer", archer.Wcid, 90); // both past ACE's 77.7 m missile cap: nothing can be pinned on either
        beyond.Hit("Archer", 6);
        Assert.Equal(0, beyond.Board.CreatureCount);
        Assert.Equal(1, beyond.Board.Find("Archer")!.Hits);
    }

    [Fact]
    public void A_creature_the_asker_sets_aside_is_no_attacker_and_its_neighbour_does_not_take_its_place()
    {
        var t = new ThreatRig();
        _ = t.Board;
        var hitter = t.Creature(Guard, t.Listed, 3);
        t.Creature(Guard, t.Listed, 9);
        t.Hit(Guard, 7);
        Assert.Equal(hitter, Hitters(t).Guid);

        Assert.False(Hitters(t, guid => guid == hitter).Any);
        Assert.False(t.Board.Ask(t.View, ThreatQuery.OnHer(ThreatRig.LegReach, ThreatRig.LegSeconds) with { Skip = guid => guid == hitter }, t.Now).Any);
    }

    [Fact]
    public void A_query_that_wants_the_latest_names_the_creature_heard_last_wherever_it_stands_and_the_nearer_of_two_heard_together()
    {
        var t = new ThreatRig();
        _ = t.Board;
        var near = t.Creature(Guard, t.Listed, 3);
        var far = t.Creature(Guard, t.Listed, 30);
        var query = new ThreatQuery(double.PositiveInfinity, 20, ThreatHeard.Attacks, ThreatStanding.Attackers);
        var latest = query with { Latest = true };

        t.Swing(near);
        t.Wait(1);
        t.Swing(far); // heard after the nearer one, 27 m farther off
        var (nearest, last) = (t.Board.Ask(t.View, in query, t.Now), t.Board.Ask(t.View, in latest, t.Now));
        Assert.Equal((near, 2), (nearest.Guid, nearest.Count));
        Assert.Equal((far, 2, t.Now), (last.Guid, last.Count, last.At)); // the same two count; the answer names the creature heard last

        t.Wait(1);
        t.Swing(near);
        t.Swing(far); // both heard at this moment: the nearer
        Assert.Equal(near, t.Board.Ask(t.View, in latest, t.Now).Guid);
    }

    [Fact]
    public void A_creature_that_leaves_the_table_is_forgotten_by_its_removal_and_by_the_table_changing_with_no_event()
    {
        var t = new ThreatRig();
        var board = t.Board;
        var deleted = t.Creature(Guard, t.Listed, 3);
        var vanished = t.Creature(Guard, t.Listed, 6);
        t.Swing(deleted);
        t.Swing(vanished);
        Assert.Equal(2, board.CreatureCount);

        t.Gone(deleted); // the server's delete: an event
        Assert.Equal(1, board.CreatureCount);
        Assert.Null(board.FindCreature(deleted));

        Assert.True(t.View.State.Objects.Remove(vanished)); // out of the table with no event: the next question that reads the table sees it go
        Assert.False(t.AskOnHer().Any);
        Assert.Equal(0, board.CreatureCount);
    }

    [Fact]
    public void The_board_keeps_at_most_its_bound_of_creatures_and_forgets_the_one_heard_longest_ago()
    {
        var t = new ThreatRig();
        var board = t.Board;
        var first = 0u;
        for (var i = 0; i < ThreatBoard.MaxCreatures + 2; i++)
        {
            var guid = t.Creature(Guard, t.Listed, 3);
            first = first == 0 ? guid : first;
            t.Swing(guid);
            t.Wait(0.1);
        }

        Assert.Equal(ThreatBoard.MaxCreatures, board.CreatureCount);
        Assert.Null(board.FindCreature(first));
        Assert.Null(board.FindCreature(first + 1));
        Assert.NotNull(board.FindCreature(first + 2));
    }
}
