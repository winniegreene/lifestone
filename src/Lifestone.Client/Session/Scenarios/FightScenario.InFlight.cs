using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M5 7 D124 (S1b, the owner: the error gone at its source): the mage's own projectiles in flight, and the picker's rule that no new cast starts at a creature they are predicted to kill. Soak round 12 cast 44 times at a creature
/// that died during the wind-up (ACE then answers 0x042C, TargetNotAcquired, Player_Magic.cs:137-140, 173-179, 197-203, 751-757 @95ef426d). Every one was killed by the mage's own earlier cast, confirmed 37-322 ms before the new one began:
/// in 24 a bolt, streak, volley or ring aimed at that same creature, in 20 a ring aimed at a neighbour whose projectiles reached it. The hit wait had gone back to the pick at once, on a damage line of an earlier projectile.
/// <para>A confirmed war cast is entered here with its mean hit (<see cref="WarSpellPicker.MeanHit"/>), the player's position (a ring's centre) and its time; it stays until its projectiles' flight over the target's distance (or the
/// ring's reach) at the spell's speed and <see cref="InFlightMarginSeconds"/> have passed. Each damage line of that spell on a creature takes one expected hit off it. A creature whose expected in-flight damage (the picker's hits
/// at its distance times the mean hit) reaches its remaining health in the live model (F20: the share times the ground profile's maximum) is doomed: the pick leaves it out (logged once and counted, <c>doomed_skips</c>), and with no
/// other target in reach the fight holds until the projectiles settle instead of walking. A creature with no maximum health in the profile (the avoided Virindi) cannot be predicted and is never left out.</para>
/// </summary>
public sealed partial class FightScenario : IDealtLines
{
    /// <summary>The seconds a projectile is still counted in flight after its modelled arrival (<see cref="ProjectilesInFlight.MarginSeconds"/>).</summary>
    public const double InFlightMarginSeconds = ProjectilesInFlight.MarginSeconds;

    private readonly ProjectilesInFlight _flight = new();
    private readonly HashSet<uint> _doomedNoted = [];
    private int _doomedThisPick;

    /// <summary>The creatures left out of a pick because a projectile in flight was predicted to kill them (each once per prediction; the verdict's <c>doomed_skips</c>).</summary>
    public int DoomedSkips { get; private set; }

    /// <summary>The war option of <paramref name="spellId"/>: the built one when the picks hold it, else one made from the spell table and the projectile rows; null for a spell with no projectile row (a drain, a debuff).</summary>
    private WarOption? InFlightOptionOf(uint spellId)
    {
        if (_warPicks is { } picks)
        {
            foreach (var option in picks.Options)
            {
                if (option.Row.Id == spellId)
                {
                    return option;
                }
            }
        }

        return _spells.TryGetValue(spellId, out var info) && WarSpellData.TryGet(spellId, out var row) ? WarOptionOf(info, info.Name, row) : null;
    }

    private WarSpellPicker InFlightPicker => _warPicks?.Picker ?? ProjectilesInFlight.DefaultModel;

    /// <summary>A war cast at <paramref name="target"/> was confirmed (its projectile exists): it is entered as in flight.</summary>
    internal ProjectilesInFlight.Cast? NoteInFlight(IGameSessionView session, double clock, uint spellId, uint target, double sentAt)
    {
        if (InFlightOptionOf(spellId) is not { } option || session.State.Self.Position is not { } here)
        {
            return null;
        }

        GearCasts.TryCurrentSkill(session.State.Self.Qualities, MageTemplate.WarMagic, out var war, out _);
        var from = here.ToGlobal();
        var reach = option.Row.Kind == WarKind.Ring ? option.ReachMetres : session.State.Objects.TryGet(target, out var t) && StandsAt(session, t) is { } at ? at.ToGlobal().DistanceTo(from) : option.ReachMetres;
        var factor = CasterWar.DamageRatingOf(session.State);
        if (option.Row.Kind == WarKind.Bolt && session.State.Objects.TryGet(target, out var victim))
        {
            var element = BoltElement.OfBolt(spellId);
            var caster = CasterWar.Held(session.State);
            factor = Journey.WarBoltPick.BoltFactor(caster, victim.Weenie.WeenieClassId, element)
                * Picker.BoltMultiplier(target, element, clock + reach / option.Row.SpeedMetresPerSecond, caster.Cleaving(element));
        }

        var slot = _flight.Enter(target, null, option, InFlightPicker.MeanHit(option, war, factor), from, reach, clock, sentAt);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"in flight: {option.Name} at 0x{target:X8}, mean hit {slot.MeanHit:0}, counted until {slot.Until - clock:0.0#} s from now ({option.Row.Kind.ToString().ToLowerInvariant()}, {reach:0.#} m at {option.Row.SpeedMetresPerSecond:0.#} m/s)"));
        return slot;
    }

    /// <summary>A damage line of a spell in flight landed on <paramref name="guid"/>: one expected hit fewer on it, taken from the oldest cast of that spell that still expects a hit there (the first sent lands first).</summary>
    internal void NoteInFlightHit(uint guid, string text)
    {
        if (_flight.ClaimHit(guid, null, text, _view?.Clock.Now ?? _lastClock, InFlightPicker) is { Watching: true } cast)
        {
            // This line is in the tally but cannot answer a newer cast or prove a missing projectile.
            if (_phase is Phase.Cast or Phase.Hit)
            {
                _damageMark++;
            }

            cast.Watching = false;
            _refreshAfterImpact = guid;
            _wallHitsOn.Remove(guid);
            Shots.NoteDamage(guid);
            NoteHitByHer(guid);
            _missesInARow = 0;
        }
    }

    /// <summary>
    /// The creature her damage line <paramref name="text"/> names, or 0. ACE's line names its victim by name alone (<paramref name="victim"/>), and the tuskers on her share one, so the cast's own target is the one meant, as a resist
    /// line and a Harm Other's line are read. First the oldest cast in flight of the line's spell whose target bears the name and still expects a projectile there. Else the creature she casts at: at point-blank a bolt's line comes
    /// before its confirmation enters it (section 150). A ring of the line's spell in flight strikes beside its target too, so its line past its target's hit names the nearest living creature of that name, as before.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="victim">The name the line gives.</param>
    /// <param name="text">The line.</param>
    internal uint DealtGuid(IGameSessionView session, string victim, string text) =>
        CastDealtGuid(session, victim, text, picture: false) is var cast and not 0 ? cast
        : session.State.Self.Position is { } at && session.State.Objects.NearestLivingCreatureNamed(victim, at, session.State.Self.Guid, out var guid, session.Live) ? guid : 0;

    /// <summary>
    /// The session's health picture asks whose line it is: the same answer the fight's own model takes (<see cref="CastDealtGuid"/>), whichever of the two hears the line first. A fight ended, or not stepped for
    /// <see cref="HealthPicture.AimHoldSeconds"/> (the picture's bound for a caster that stopped), answers nothing.
    /// </summary>
    uint IDealtLines.DealtGuid(string victim, string text) =>
        !_disposed && _view is { } session && session.Clock.Now - _lastClock <= HealthPicture.AimHoldSeconds ? CastDealtGuid(session, victim, text, picture: true) : 0;

    /// <summary>
    /// The creature of <paramref name="text"/> by her casts alone (the ledger's oldest cast, else her target), or 0. The fight's model and the health picture each hear the line once, in either order, and the fight's model
    /// takes a hit off the ledger as it hears it, so the first to ask works it out and the other takes that answer (<c>_dealtMemo</c>).
    /// </summary>
    private uint CastDealtGuid(IGameSessionView session, string victim, string text, bool picture)
    {
        var now = session.Clock.Now;
        var memo = _dealtMemo;
        if (ReferenceEquals(memo.Text, text) && memo.At == now && (picture ? !memo.Picture : !memo.Fight))
        {
            _dealtMemo = memo with { Fight = memo.Fight || !picture, Picture = memo.Picture || picture };
            return memo.Guid;
        }

        var guid = LedgerDealtGuid(session, victim, text);
        _dealtMemo = (text, now, guid, !picture, picture);
        return guid;
    }

    private (string? Text, double At, uint Guid, bool Fight, bool Picture) _dealtMemo;

    private uint LedgerDealtGuid(IGameSessionView session, string victim, string text)
    {
        var objects = session.State.Objects;
        ProjectilesInFlight.Cast? oldest = null;
        var ringInFlight = false;
        foreach (var cast in _flight.Casts)
        {
            if (!cast.Active || _lastClock > cast.Until || !text.EndsWith(cast.LineEnd, StringComparison.Ordinal))
            {
                continue;
            }

            ringInFlight |= cast.Option.Row.Kind == WarKind.Ring;
            if ((oldest is null || cast.Until < oldest.Until) && cast.Seen(cast.Target) < ProjectilesAt(cast) && objects.TryGet(cast.Target, out var aimed) && string.Equals(aimed.Name, victim, StringComparison.Ordinal))
            {
                oldest = cast;
            }
        }

        if (oldest is not null)
        {
            return oldest.Target;
        }

        return !ringInFlight && _target != 0 && !_killed.Contains(_target) && objects.TryGet(_target, out var target) && string.Equals(target.Name, victim, StringComparison.Ordinal) ? _target : 0;
    }

    /// <summary>
    /// M6 7 AA: "<paramref name="victim"/> resists your spell": the oldest cast still expecting a hit on a creature of that name loses one (a resisted projectile is in flight no more: left in, the pick would hold for a kill that cannot come, and the finishing bolt would count it).
    /// The line names no guid: the cast's own target is the one meant, as two tuskers share a name. When the current target has every projectile of its cast answered, the hit wait has its answer (<c>ResistEndsWait</c>).
    /// </summary>
    private void NoteInFlightResist(IGameSessionView session, string victim)
    {
        var objects = session.State.Objects;
        var oldest = _flight.OldestUnanswered(g => objects.TryGet(g, out var t) && t.Name == victim, InFlightPicker, session.Clock.Now);
        if (oldest is null)
        {
            if (objects.TryGet(_target, out var target) && target.Name == victim)
            {
                _boltResists++; // its projectile and its resist came before the fight entered it
                NoteEarlyResist(_target, _view?.Clock.Now ?? _lastClock); // M6 sprint (m6-bolt-struck): a bolt that struck as it entered the world answers before its create; its confirmation takes it (FightScenario.BoltStruck.cs)
            }

            return;
        }

        oldest.NoteHit(oldest.Target);
        if (oldest.Watching)
        {
            oldest.Watching = false;
            if (_phase is Phase.Cast or Phase.Hit)
            {
                _resistMark++;
            }

            NoteDelayedMiss(oldest.Target, "the bolt was resisted");
            return;
        }

        if (oldest.Target == _target && oldest.Seen(_target) >= ProjectilesAt(oldest))
        {
            _boltResists++;
        }
    }

    /// <summary>The projectiles of <paramref name="cast"/> aimed at its target, at least one.</summary>
    private double ProjectilesAt(ProjectilesInFlight.Cast cast) => ProjectilesInFlight.ProjectilesAt(cast, InFlightPicker);

    /// <summary>
    /// M6 7 AA: true when the projectiles in flight are expected to kill <paramref name="guid"/> (the sum <see cref="ExcludeDoomed"/> reads: its live health; a target with no maximum health never); <paramref name="seconds"/> is what is left of the last one's flight on it.
    /// </summary>
    private bool InFlightFinishes(IGameSessionView session, uint guid, double clock, out double seconds)
    {
        seconds = 0;
        if (!session.State.Objects.TryGet(guid, out var o) || StandsAt(session, o) is not { } at)
        {
            return false;
        }

        var max = TargetStatsOf(o.Weenie.WeenieClassId).MaxHealth;
        var expected = max > 0 ? InFlightDamageOn(guid, at.ToGlobal(), clock) : 0;
        if (expected <= 0 || expected < LiveHealthOrFull(o) * max)
        {
            return false;
        }

        seconds = _flight.FlightLeft(guid, clock);
        return true;
    }

    /// <summary>The damage the projectiles in flight are expected to deal <paramref name="guid"/> standing at <paramref name="at"/> (the model's hits at its distance from each cast's origin, less the hits seen, times the mean hit).</summary>
    internal double InFlightDamageOn(uint guid, GlobalPosition at, double clock) => _flight.DamageOn(guid, at, clock, InFlightPicker);

    /// <summary>
    /// Before a pick: every creature that the projectiles in flight are predicted to kill goes into the pick's exclusions (logged once a prediction and counted). True when any was left out. Allocation-free while nothing is in flight.
    /// </summary>
    private bool ExcludeDoomed(IGameSessionView session, double clock)
    {
        _doomedThisPick = 0;
        if (!_flight.Any(clock))
        {
            _doomedNoted.Clear();
            return false;
        }

        foreach (var o in session.State.Objects.All)
        {
            if ((o.ItemType & WarCreatureItemType) == 0 || StandsAt(session, o) is not { } p || o.Health is <= 0f || _killed.Contains(o.Guid))
            {
                continue;
            }

            var max = TargetStatsOf(o.Weenie.WeenieClassId).MaxHealth;
            if (max <= 0)
            {
                continue; // no maximum health in the ground profile: the damage cannot be set against it
            }

            var expected = InFlightDamageOn(o.Guid, p.ToGlobal(), clock);
            if (expected <= 0)
            {
                continue;
            }

            var remaining = LiveHealthOrFull(o) * max;
            if (expected < remaining)
            {
                continue;
            }

            _doomedThisPick++;
            _pickExcluded.Add(o.Guid);
            if (_doomedNoted.Add(o.Guid))
            {
                DoomedSkips++;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"pick: 0x{o.Guid:X8} ({o.Name}) is left out: the projectiles in flight are expected to deal {expected:0} against its {remaining:0} health left (live model); a new cast would find it dead at the release (0x042C) (doomed_skips {DoomedSkips})"));
            }
        }

        return _doomedThisPick > 0;
    }
}
