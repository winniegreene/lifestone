using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The fight's own attacker list and the threat board's attackers by creature (docs/automation-engine.md E2, <c>TODO(engine-threat-flip)</c>): the notices name a name alone, and the fight and the board resolve each one to a creature
/// by the one rule, <see cref="AttackerResolution"/>. The fight's list stays in place and decides; the board answers beside it. Over the scripted ACE and walk of the other fight tests, no creature spawned.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint Attackable = WorldObjectTable.AttackableFlag;

    /// <summary>The swing orders a test sent, as the rule reads them from a caller that holds its own.</summary>
    private readonly struct SentSwings(List<(uint Guid, string Name, double At)> sent) : ISwingSource
    {
        public int Count => sent.Count;

        public void Read(int index, out uint guid, out string name, out double at) => (guid, name, at) = sent[index];
    }

    /// <summary>The creatures a fight and the board hold as attackers, in guid order.</summary>
    private static (uint[] Fight, uint[] Board) Holding(Rig r, FightScenario scenario)
    {
        var board = ThreatBoard.For(r.View);
        var held = new List<uint>();
        for (var i = 0; i < board.CreatureCount; i++)
        {
            held.Add(board.CreatureAt(i).Guid);
        }

        return ([.. scenario.AttackerGuids.Order()], [.. held.Order()]);
    }

    [Fact]
    public void M6_16_E2_the_one_rule_and_the_fights_note_attacker_give_the_same_creature_for_the_same_notice_and_the_board_holds_it_too()
    {
        // The bestiary's own records, not hand-typed: a kind a ground profile records a thrown attack for, and one the world database's table says wields a launcher (none of the log's grounds shows either).
        var thrower = Bestiary.All.First(k => k.Offence.Ranged is { Spell: false, RangeMetres: > 10 } && k.Timing is not { Launcher: true });
        var range = thrower.Offence.Ranged!.RangeMetres;
        var archer = Bestiary.All.First(k => k.Offence.Ranged is null && k.Timing is { Launcher: true });

        // (why, the notice's name, true for a blow, the creatures, what is sent, the creature the notice names or 0, who is held after)
        var cases = new (string Why, string Name, bool Blow, Action<Rig> Place, Action<Rig, List<(uint, string, double)>> Send, uint Named, uint[] Held)[]
        {
            ("the swinger of that name within 3 s, and not the nearer one of its name", SlaveName, true,
                r => { r.Add(SlaveNear, TuskerSlave, Den, PlayerY + 3, SlaveName, 100, flags: Attackable); r.Add(SlaveFar, TuskerSlave, Den, PlayerY + 12, SlaveName, 100, flags: Attackable); },
                (r, swings) => { Swing(r, SlaveFar, 2); swings.Add((SlaveFar, SlaveName, r.Now)); MeleeHit(r, SlaveName); },
                SlaveFar, [SlaveFar]),
            ("a swing order past 3 s is no one's: the nearest of the name within a melee blow's reach", SlaveName, true,
                r => { r.Add(SlaveNear, TuskerSlave, Den, PlayerY + 3, SlaveName, 100, flags: Attackable); r.Add(SlaveFar, TuskerSlave, Den, PlayerY + 12, SlaveName, 100, flags: Attackable); },
                (r, swings) => { Swing(r, SlaveFar, 2); swings.Add((SlaveFar, SlaveName, r.Now)); r.R.Tick(FightScenario.SwingBlowSeconds + 0.5); MeleeHit(r, SlaveName); },
                SlaveNear, [SlaveNear, SlaveFar]),
            ("the nearest living creature of the name within a melee blow's reach", SlaveName, true,
                r => { r.Add(SlaveNear, TuskerSlave, Den, PlayerY + 3, SlaveName, 100, flags: Attackable); r.Add(SlaveFar, TuskerSlave, Den, PlayerY + 12, SlaveName, 100, flags: Attackable); },
                (r, _) => MeleeHit(r, SlaveName),
                SlaveNear, [SlaveNear]),
            ("an evaded blow is resolved as a hit is", SlaveName, true,
                r => { r.Add(SlaveNear, TuskerSlave, Den, PlayerY + 3, SlaveName, 100, flags: Attackable); r.Add(SlaveFar, TuskerSlave, Den, PlayerY + 12, SlaveName, 100, flags: Attackable); },
                (r, _) => Evade(r, SlaveName),
                SlaveNear, [SlaveNear]),
            ("the only living creature of the name, wherever its record stands", "Virindi", true,
                r => r.Add(VirindiGuid, Virindi, Den, PlayerY + 20, "Virindi", 100, flags: Attackable),
                (r, _) => MeleeHit(r),
                VirindiGuid, [VirindiGuid]),
            ("two of the name, both past a melee blow's reach: the hitter is not known", SlaveName, true,
                r => { r.Add(SlaveNear, TuskerSlave, Den, PlayerY + 12, SlaveName, 100, flags: Attackable); r.Add(SlaveFar, TuskerSlave, Den, PlayerY + 16, SlaveName, 100, flags: Attackable); },
                (r, _) => MeleeHit(r, SlaveName),
                0, []),
            ("a spell line has no reach: the nearest of the name cast it", SlaveName, false,
                r => { r.Add(SlaveNear, TuskerSlave, Den, PlayerY + 12, SlaveName, 100, flags: Attackable); r.Add(SlaveFar, TuskerSlave, Den, PlayerY + 16, SlaveName, 100, flags: Attackable); },
                (r, _) => SpellAttack(r, SlaveName),
                SlaveNear, [SlaveNear]),
            ("a thrower's blow comes from within its recorded range: the nearest of its name inside it", "Thrower", true,
                r => { r.Add(SlaveNear, thrower.Wcid, Den, PlayerY + (float)(range - 5), "Thrower", 100, flags: Attackable); r.Add(SlaveFar, thrower.Wcid, Den, PlayerY + (float)(range + 5), "Thrower", 100, flags: Attackable); },
                (r, _) => MeleeHit(r, "Thrower"),
                SlaveNear, [SlaveNear]),
            ("a launcher's arrow comes from within ACE's missile cap: the nearest of its name inside it", "Archer", true,
                r => { r.Add(VirindiGuid, archer.Wcid, Den, PlayerY + 50, "Archer", 100, flags: Attackable); r.Add(VirindiGuid + 1, archer.Wcid, Den, PlayerY + 60, "Archer", 100, flags: Attackable); },
                (r, _) => MeleeHit(r, "Archer"),
                VirindiGuid, [VirindiGuid]),
            ("two launchers, both past ACE's missile cap: the hitter is not known", "Archer", true,
                r => { r.Add(VirindiGuid, archer.Wcid, Den, PlayerY + 80, "Archer", 100, flags: Attackable); r.Add(VirindiGuid + 1, archer.Wcid, Den, PlayerY + 90, "Archer", 100, flags: Attackable); },
                (r, _) => MeleeHit(r, "Archer"),
                0, []),
            ("no living creature of the name is in the table", SlaveName, true,
                r => r.Add(VirindiGuid, Virindi, Den, PlayerY + 3, "Virindi", 100, flags: Attackable),
                (r, _) => MeleeHit(r, SlaveName),
                0, []),
        };

        foreach (var c in cases)
        {
            var r = new Rig(fight: Unending());
            c.Place(r);
            var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
            var swings = new List<(uint Guid, string Name, double At)>();

            c.Send(r, swings);

            var mage = r.View.State.Self.Position!.Value;
            var sent = new SentSwings(swings);
            var resolved = AttackerResolution.Resolve(r.View, in mage, c.Name, c.Blow, in sent); // the rule, asked on the state as the notice left it
            var (fight, board) = Holding(r, scenario);
            Assert.True(c.Named == (resolved.Found ? resolved.Guid : 0), $"{c.Why}: the rule names 0x{resolved.Guid:X8} ({resolved.How}), expected 0x{c.Named:X8}");
            Assert.True(c.Named == 0 || fight.Contains(c.Named), $"{c.Why}: the fight holds [{string.Join(", ", fight.Select(g => g.ToString("X8")))}] and does not hold the creature the notice names");
            Assert.True(c.Held.Order().SequenceEqual(fight), $"{c.Why}: the fight holds [{string.Join(", ", fight.Select(g => g.ToString("X8")))}]");
            Assert.True(c.Held.Order().SequenceEqual(board), $"{c.Why}: the board holds [{string.Join(", ", board.Select(g => g.ToString("X8")))}], the fight [{string.Join(", ", fight.Select(g => g.ToString("X8")))}]");
        }
    }

    /// <summary>
    /// The same scripted sequence through two readers: the fight's defence lane (the fight's own list against the board, report-only) and the reads already moved onto the board (the HUD's count of the attackers on her, and the
    /// retreat line's question of the creatures that hit her). A swing order that names her is an attack at once (class d of the shadow report); a kill of the one that hit her leaves none of its name attacking, though two stand round
    /// and no further hit came (class e).
    /// </summary>
    [Fact]
    public void M6_16_E2_a_swing_is_an_attack_at_once_and_a_kill_leaves_none_of_its_name_attacking_for_the_fights_lane_and_the_flipped_reads()
    {
        var r = new Rig(fight: new FightOptions { DefendForgetSeconds = 20 });
        r.Add(TuskerGuid, TuskerSlave, OtherFloorCell, 90, hitsToKill: 100); // a target of the profile, out of the bolts' range
        var hitter = r.Add(VirindiGuid, Virindi, Den, PlayerY + 2, "Virindi", hitsToKill: 3, flags: Attackable);
        var second = r.Add(VirindiGuid + 1, Virindi, Den, PlayerY + 9, "Virindi", hitsToKill: 100, flags: Attackable);
        var third = r.Add(VirindiGuid + 2, Virindi, Den, PlayerY + 14, "Virindi", hitsToKill: 100, flags: Attackable);
        var scenario = ToTheFight(r, r.Scenario(new FakeWalk()));
        var board = ThreatBoard.For(r.View);
        var lane = board.Lane(FightScenario.AttackersDetector);
        var start = lane.Mark();
        var retreat = new ThreatQuery(HuntScenario.DefendReachMetres, HostileWatch.AttackQuietSeconds, ThreatHeard.Hits, ThreatStanding.Attackers);
        var standers = new List<ThreatStander>();

        int Retreat()
        {
            board.Gather(r.View, in retreat, r.Now, standers);
            return standers.Count;
        }

        void Agrees(string state) => Assert.True(lane.Differ == start.Differ, $"{state}: the fight's lane differs from the board {lane.Differ - start.Differ} time(s): {string.Join(" | ", ShadowLines(r))}");

        Assert.Equal((0, 0), (SteerPicture.AttackersOnHer(r.View), Retreat()));

        // the swing order comes first: the fight takes it for an attack at once, and so does the board (before, the board waited for the notice)
        Swing(r, VirindiGuid, 2);
        r.Frame(scenario, 0.01);
        Agrees("at the swing");
        Assert.Equal((1, 0), (SteerPicture.AttackersOnHer(r.View), Retreat())); // an attack on her; nothing has landed

        r.R.Tick(0.13); // the strike follows the swing by one attack animation
        MeleeHit(r);
        r.Frame(scenario, 0.01);
        Agrees("at the notice");
        Assert.Equal((1, 1), (SteerPicture.AttackersOnHer(r.View), Retreat()));
        Assert.Equal(VirindiGuid, Assert.Single(standers).Guid); // the hitter, and neither of the two of its name that stand round
        var held = Holding(r, scenario);
        Assert.Equal([VirindiGuid], held.Fight);
        Assert.Equal([VirindiGuid], held.Board);

        for (var i = 0; i < 400 && !hitter.Dead; i++)
        {
            r.Frame(scenario);
        }

        Assert.True(hitter.Dead);
        Agrees("the kill");
        for (var i = 0; i < 12; i++)
        {
            r.Frame(scenario);
        }

        Agrees("after the kill, with no further hit");
        Assert.Equal((0, 0), (SteerPicture.AttackersOnHer(r.View), Retreat())); // two Virindi still stand round: none of them hit her
        Assert.False(second.Dead || third.Dead);
        held = Holding(r, scenario);
        Assert.All(held.Fight, guid => Assert.Equal(VirindiGuid, guid)); // the fight's list is pruned at its next pick: the dead hitter may still stand in it, and no reader counts it
        Assert.Empty(held.Board);
        Assert.True(lane.Agree > start.Agree, $"agree {lane.Agree}");
        Assert.DoesNotContain(ShadowLines(r), l => l.Contains(FightScenario.AttackersDetector, StringComparison.Ordinal));
    }
}
