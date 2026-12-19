using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

public sealed partial class FightScenario
{
    private sealed record Impact(ProjectilesInFlight.Cast Cast, uint Projectile, CellFrame Origin, double Speed, double Since, double Wait)
    {
        public double StopAt = double.NaN;
    }

    private readonly List<Impact> _impacts = [];
    private ProjectilesInFlight.Cast? _confirmedFlight;
    private bool _delayedMiss;
    private uint _refreshAfterImpact;

    // Keep the impact deadline and wall check independent of the next cast. Always leave a slot for
    // the next confirmation. A stopped, untracked, lethal or multi-projectile shot keeps its normal wait.
    private void ContinueDuringFlight(IGameSessionView session, double clock)
    {
        if (!session.State.OwnerFigures.OptimizeCombat || _options.ArenaHere || _options.SpellId != 0 || _finishInFlight
            || _confirmedFlight is not { Active: true, Option.Row.Kind: WarKind.Bolt, MeanHit: > 0 } cast
            || cast.Seen(_target) != 0 || _impacts.Count >= _flight.Casts.Length - 1
            || _impacts.Count + 1 >= ShotLedger.WastedBeforeDrop || _missesInARow > 0
            || _boltGuid == 0 || !double.IsNaN(_boltStopAt) || clock - _awaitSince >= _hitWait - HitWaitMarginSeconds
            || !session.State.Objects.TryGet(_boltGuid, out var projectile) || projectile.Velocity.Length() < MinProjectileSpeed
            || !session.State.Objects.TryGet(_target, out var target) || TargetStatsOf(target.Weenie.WeenieClassId).MaxHealth <= 0
            || !ReadHealth(session.State.Objects, _target, clock, out _, out _, out _, Threat.HealthReader.FightPicker)
            || InFlightFinishes(session, _target, clock, out _)
            || (session.Actions is ActionApi api && (api.HandsAwaitReady() || api.HandsBusySeconds() > 0)))
        {
            return;
        }

        cast.Watching = true;
        _impacts.Add(new Impact(cast, _boltGuid, _boltOrigin, _boltSpeed, _awaitSince, _hitWait));
        _log.Info(LogCategory, $"in flight: continuing while projectile 0x{_boltGuid:X8} travels to 0x{_target:X8}, keeping its impact check");
        _phase = Phase.Choose;
    }

    private void CheckImpacts(IGameSessionView session, double clock)
    {
        // Query on the next fight step, outside the damage chat callback.
        if (_refreshAfterImpact != 0)
        {
            if (_refreshAfterImpact == _target && !TargetGone(session.State.Objects, _target))
            {
                _health = session.Actions.QueryHealth(_target, ActionSource.Host);
            }

            _refreshAfterImpact = 0;
        }

        for (var i = _impacts.Count - 1; i >= 0; i--)
        {
            var shot = _impacts[i];
            var cast = shot.Cast;
            var guid = cast.Target;
            if (cast.Watching && !TargetGone(session.State.Objects, guid) && !_killed.Contains(guid))
            {
                var wall = StoppedShort(session, clock, shot.Projectile, guid, shot.Origin, shot.Speed, shot.Since, ref shot.StopAt);
                if (!wall && clock - shot.Since <= shot.Wait)
                {
                    continue;
                }

                var why = wall ? "the bolt hit the world short of it"
                    : string.Create(CultureInfo.InvariantCulture, $"the projectile was confirmed but no damage line or kill came within {shot.Wait:0.##} s");
                NoteDelayedMiss(guid, why);
                if (wall)
                {
                    _tally.NoteWallHit();
                }

                RecordWastedShot(session, guid, clock, why);
            }

            cast.Watching = false;
            cast.Active = false;
            _impacts.RemoveAt(i);
        }
    }

    private void NoteDelayedMiss(uint guid, string why)
    {
        _tally.NoteMiss();
        _missesInARow++;
        _delayedMiss = true;
        _log.Info(LogCategory, $"miss: {why} (earlier bolt at 0x{guid:X8}, misses in a row {_missesInARow})");
    }
}
