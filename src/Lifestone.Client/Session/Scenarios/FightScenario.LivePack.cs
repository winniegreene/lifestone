using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 live packs (the owner's decision of 2026-11-22: the two rules worked out live as she plays; report-only, a new judge's first gate): the dungeon maps' two rules for the packs as they really reach her, worked out on the live world each second of a fight,
/// beside what really attacked her. Today's checks keep their own packs; this only counts and logs.
/// <list type="bullet">
/// <item><b>Reach</b> (<see cref="PackReach.Reaches"/>, the maps' own rule on the client's physics world, <see cref="Casting.IShotCheck.ReachWorld"/>): of the living creatures within ACE's chase range
/// (<see cref="PackReach.ChaseRangeMetres"/>), where the client draws them, the ones whose straight chase meets nothing on the way to her, or whose kind attacks from range and whose line to her is clear.</item>
/// <item><b>The tick</b> (<see cref="PackTick.Most(double, double, int)"/>, the maps' own rule): while she holds, at most her kills that fit in the ground's generator tick, plus one, come back at once, from her seconds a kill measured
/// this fight.</item>
/// <item><b>On her</b>: the creatures whose swing order named her within <see cref="LivePackOnHerSeconds"/> (the server's own <c>DoSwingMotion</c>, the m6-swing-order list): what really attacked her at once.</item>
/// </list>
/// Why (cache/m7/maps/pack-check/finding.md, runs 9 to 12): the maps' packs, judged from where creatures spawn, counted 1 to 4 where 5 or 6 attacked her: her fight walks met, all at once, groups that had built up out of her sight (docs/session.md section 155).
/// Worked out from where they stand, the reach count should hold every attacker; a sample where more attacked her than reach her is an undercount, logged once a fight and counted.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>How recent a swing order counts for "on her" (the window of cache/m7/maps/live-vs-sim.md's 5 s column).</summary>
    public const double LivePackOnHerSeconds = 5;

    private int _liveSamples;
    private int _liveNoWorld;
    private int _liveUndercounts;
    private int _liveOnHerPeak;
    private int _liveReachThen;
    private int _liveNearThen;
    private int _liveAwakeThen;
    private int _liveReachPeak;
    private double _liveOnHerAt = double.NaN;
    private bool _liveUndercountLogged;

    /// <summary>The live read, once a second with the pack peak's sample (<see cref="PackPeakSample"/>). Allocates nothing but the reach world's first ask.</summary>
    private void LivePackSample(IGameSessionView session, double clock)
    {
        if (session.State.Self.Position is not { } here)
        {
            return;
        }

        if (session.Actions.Shots?.ReachWorld(session) is not { } world)
        {
            _liveNoWorld++;
            return;
        }

        _liveSamples++;
        var origin = here.ToGlobal();
        var live = session.Live;
        var (awake, reach, near) = (0, 0, 0);
        foreach (var o in session.State.Objects.All)
        {
            if (!HostileReach.LivingCreature(session.State, o) || live.At(o) is not { } at)
            {
                continue;
            }

            var metres = at.ToGlobal().DistanceTo(origin);
            if (metres > PackReach.ChaseRangeMetres)
            {
                continue;
            }

            awake++;
            var wcid = o.Weenie.WeenieClassId;
            if (PackReach.Reaches(world, in at, in here, wcid, PackReach.IsRanged(wcid)))
            {
                reach++;
                near += metres <= PackPeakReachMetres ? 1 : 0;
            }
        }

        var onHer = 0;
        foreach (var a in _attackers)
        {
            if (!double.IsNaN(a.SwingAt) && clock - a.SwingAt <= LivePackOnHerSeconds && !_killed.Contains(a.Guid) && session.State.Objects.TryGet(a.Guid, out var o) && HostileReach.LivingCreature(session.State, o))
            {
                onHer++;
            }
        }

        _liveReachPeak = Math.Max(_liveReachPeak, reach);
        if (onHer > _liveOnHerPeak)
        {
            (_liveOnHerPeak, _liveReachThen, _liveNearThen, _liveAwakeThen, _liveOnHerAt) = (onHer, reach, near, awake, clock - _fightStart);
        }

        if (onHer > reach)
        {
            _liveUndercounts++;
            if (!_liveUndercountLogged)
            {
                _liveUndercountLogged = true;
                _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pack: live read undercounts (report-only): {onHer} swung at her within {LivePackOnHerSeconds:0} s, but the reach rule counts {reach} of {awake} living within {PackReach.ChaseRangeMetres:0} m (the maps' chase or a clear line, on the live world) at 0x{here.CellId:X8}; once a fight, the count goes on in the pack line (m6-live-packs)"));
            }
        }
    }

    /// <summary>The live read's line at the fight's end, beside the pack peak's (report-only).</summary>
    private void LogLivePack()
    {
        var spk = _tally.Kills > 0 && FightSeconds is var s && s > 0 ? s / _tally.Kills : double.NaN;
        var tick = double.PositiveInfinity;
        foreach (var g in _ground.Respawn.Generators)
        {
            if (g.TickSeconds > 0)
            {
                tick = Math.Min(tick, g.TickSeconds);
            }
        }

        var held = double.IsNaN(spk) || double.IsInfinity(tick) ? "n/a" : PackTick.Most(spk, tick, Math.Max(_liveReachPeak, _liveOnHerPeak)).ToString(CultureInfo.InvariantCulture);
        var at = double.IsNaN(_liveOnHerAt) ? "n/a" : _liveOnHerAt.ToString("0", CultureInfo.InvariantCulture);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture,
            $"pack: live read: on_her_peak={_liveOnHerPeak} (swing orders within {LivePackOnHerSeconds:0} s) at_s={at} reach_then={_liveReachThen} near_then={_liveNearThen} (of them within {PackPeakReachMetres:0} m) living_then={_liveAwakeThen} (within {PackReach.ChaseRangeMetres:0} m) reach_peak={_liveReachPeak} undercount_samples={_liveUndercounts} of {_liveSamples} held_cap={held} (her {(double.IsNaN(spk) ? "n/a" : spk.ToString("0.0", CultureInfo.InvariantCulture))} s a kill measured, the generator's tick {(double.IsInfinity(tick) ? "n/a" : tick.ToString("0", CultureInfo.InvariantCulture))} s) no_world_samples={_liveNoWorld} (report-only: the checks keep today's packs; m6-live-packs)"));
    }
}
