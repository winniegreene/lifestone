using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 14 run past (D137): the attackers of one travel leg as the run-past rule reads them (<see cref="RunPast.Judge"/>), shared by the travel legs' walks (<c>TravelLegRunPast.cs</c>) and the corpse leg of a death on a travel leg
/// (<c>DeathHandler</c>, route=leg). Each attacker is tracked from the frame the reader first sees it: the attacks its name lands after that (an <see cref="AttackWatch"/>'s tally), its pace (<see cref="CreaturePaces.Live"/>), and
/// where its body stands as the client draws it (<see cref="Contracts.LivePositions"/>). What a line can tell is read by kind, so every creature of a kind is judged on the same facts: the farthest its kind attacked her from (the nearest
/// of the name when the attack was heard; a thrower or a caster attacks from beyond <see cref="RunPast.MeleeReachMetres"/>), its name's damage a second, and the run rate a MoveTo of any of its weenie gave. Each verdict is logged once
/// a change (<see cref="Note"/>). docs/session.md section 196.5.
/// </summary>
public sealed class RunPastReader
{
    private readonly Dictionary<uint, Track> _tracks = [];
    private readonly Dictionary<string, Track> _names = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, double> _kindReach = [];
    private readonly Dictionary<uint, double> _kindRunRate = [];

    /// <summary>The attackers left behind or passed (report-only).</summary>
    public int RanPast { get; private set; }

    /// <summary>One attacker for the rule.</summary>
    /// <param name="session">The session (its objects, its live positions, its clock).</param>
    /// <param name="watch">The attacks heard, by name.</param>
    /// <param name="p">The attacker present.</param>
    /// <param name="her">Her planar global position.</param>
    /// <param name="goal">The walk's goal (her heading for the ranged rule), or null.</param>
    /// <param name="herSpeed">Her run speed.</param>
    /// <param name="paces">The creatures' paces.</param>
    /// <param name="times">M6 14 attack timing: the creatures' attack timings (its first attack's seconds pad the measure); null: the named fallback.</param>
    public RunPastAttacker Read(IGameSessionView session, AttackWatch watch, PresentAttacker p, Vector2 her, Vector2? goal, double herSpeed, CreaturePaces paces, CreatureAttackTimes? times = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(watch);
        ArgumentNullException.ThrowIfNull(paces);
        var now = session.Clock.Now;
        var (attacks, damage) = watch.AttacksOf(p.Name);
        if (!_tracks.TryGetValue(p.Guid, out var track))
        {
            track = new Track { FirstSeen = now, AttacksAtFirst = attacks, DamageAtFirst = damage, AttacksSeen = attacks };
            _tracks[p.Guid] = track;
        }

        if (!_names.TryGetValue(p.Name, out var named))
        {
            named = new Track { FirstSeen = now, AttacksAtFirst = attacks, DamageAtFirst = damage, AttacksSeen = attacks };
            _names[p.Name] = named;
        }

        var metres = p.Metres;
        var where = her;
        Pace? pace = null;
        var paceWhy = "it is not in the object table";
        if (session.State.Objects.TryGet(p.Guid, out var o))
        {
            if (session.Live.At(o) is { } body)
            {
                var g = body.ToGlobal();
                where = new Vector2((float)g.X, (float)g.Y);
                metres = Vector2.Distance(where, her);
            }

            if (o.Motion?.MoveTo is { RunRate: > 0 } moveTo)
            {
                _kindRunRate[p.Wcid] = moveTo.RunRate; // the server's run rate for one of its kind: every creature of the weenie runs on the same Run skill
            }

            pace = paces.Live(o, CreatureFacts.All, out paceWhy, _kindRunRate.TryGetValue(p.Wcid, out var kindRate) ? kindRate : null);
        }

        // A line names the attacker, never which of its name: the attack is the nearest of its name's (as the threat board and the health picture read it), so only that one's distance says from how far its kind hits
        if (attacks > track.AttacksSeen || !track.Placed)
        {
            if (attacks > 0 && NearestOfName(session, p, her, metres))
            {
                _kindReach[p.Wcid] = Math.Max(_kindReach.GetValueOrDefault(p.Wcid), metres);
            }

            track.AttacksSeen = attacks;
            track.Placed = true;
        }

        var reach = _kindReach.GetValueOrDefault(p.Wcid);
        var thrown = CreatureFacts.All.Find(p.Wcid)?.Ranged?.RangeMetres ?? 0;
        var ranged = reach > RunPast.MeleeReachMetres || thrown > RunPast.MeleeReachMetres;
        var range = ranged ? Math.Max(reach, thrown) : reach;
        var seconds = ranged ? RunPast.SecondsInRange(her, goal is { } g2 ? g2 - her : Vector2.Zero, herSpeed, where, range) : 0;

        // its damage a second: what its name dealt since the reader first saw the name, and the attack that made it an attacker (its name's mean before), over the seconds since, one attack before (M6 14 attack timing: its own mean
        // seconds between attacks, ACE's attack loop over the dats; the named 2.75 s without them). By name, as the lines are: every creature of the name is judged on the same figure
        var first = named.AttacksAtFirst > 0 ? named.DamageAtFirst / named.AttacksAtFirst : 0;
        var perSecond = (damage - named.DamageAtFirst + first) / (now - named.FirstSeen + (times ?? CreatureAttackTimes.None).Of(p.Wcid, p.Name).Seconds);
        return new RunPastAttacker(p.Guid, p.Name, metres, pace, paceWhy, ranged, range, attacks - track.AttacksAtFirst, perSecond, seconds);
    }

    /// <summary>True when no other living creature of <paramref name="p"/>'s name stands nearer her than <paramref name="metres"/>, where the client draws it.</summary>
    private static bool NearestOfName(IGameSessionView session, PresentAttacker p, Vector2 her, double metres)
    {
        foreach (var other in session.State.Objects.All)
        {
            if (other.Guid == p.Guid || !string.Equals(other.Name, p.Name, StringComparison.Ordinal) || other.Health is <= 0f || (session.Live.At(other) ?? other.Position) is not { } at)
            {
                continue;
            }

            var g = at.ToGlobal();
            if (Vector2.Distance(new Vector2((float)g.X, (float)g.Y), her) < metres)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The rule's verdict for one attacker (<see cref="RunPast.Judge"/>), logged through <paramref name="log"/> when it changed for the attacker (<see cref="Note"/>).</summary>
    /// <param name="guid">The attacker.</param>
    /// <param name="her">Her side.</param>
    /// <param name="a">The attacker as read.</param>
    /// <param name="log">The caller's log.</param>
    public RunPastVerdict Judge(uint guid, in RunPastHer her, in RunPastAttacker a, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(log);
        var v = RunPast.Judge(in her, in a);
        if (Note(guid, in v) is { } line)
        {
            log(line);
        }

        return v;
    }

    /// <summary>The verdict's line when it changed for the attacker (<c>run past: &lt;reason&gt;: &lt;why&gt;</c>), else null; counts the attackers left behind or passed.</summary>
    /// <param name="guid">The attacker.</param>
    /// <param name="v">Its verdict.</param>
    public string? Note(uint guid, in RunPastVerdict v)
    {
        if (!_tracks.TryGetValue(guid, out var track) || string.Equals(track.Logged, v.Reason, StringComparison.Ordinal))
        {
            return null;
        }

        if (v.Reason is "outrun" or "passing" && track.Logged is null or "measuring")
        {
            RanPast++;
        }

        track.Logged = v.Reason;
        return $"run past: {v.Reason}: {v.Why} (M6 14 run past, D137)";
    }

    private sealed class Track
    {
        public double FirstSeen { get; init; }

        public int AttacksAtFirst { get; init; }

        public double DamageAtFirst { get; init; }

        public int AttacksSeen { get; set; }

        public double MaxHitMetres { get; set; }

        public bool Placed { get; set; }

        public string? Logged { get; set; }
    }
}
