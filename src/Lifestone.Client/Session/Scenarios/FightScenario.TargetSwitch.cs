using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.World;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 14 tactics (live ladder56 2026-11-17 08:33:02.349 UTC): the self-defence switch weighs the target she is on against the creature that attacked her (<see cref="TargetSwitch"/>), by each one's health left over her damage
/// a second on its kind and each one's damage a second on her, the losing race's own per-kind read (<see cref="KindIncoming"/> over a <see cref="HostileWatch"/> of the fight's own, the derived rate from the world database's
/// attacks at ACE's attack timing, <see cref="AttackTimes"/>). M6 one target at a time (the owner, 2026-11-21; <c>FightScenario.OneTarget.cs</c>, docs/session.md section 124): the weighing no longer takes her off a target
/// she holds; it orders the attackers when she has none to hold (<see cref="TargetSwitch.KillOrder"/>, the fight simulator's own fold), and beside a keep it is logged report-only.
/// </summary>
public sealed partial class FightScenario
{
    private readonly CombatTargets _combatTargets = new();

    /// <summary>
    /// M6 14 tactics: the creatures' attack timings the target switch's derived rates read (<see cref="CreatureAttackTimes.For"/> of the session's dats, as the vitals guard's); <see cref="CreatureAttackTimes.None"/> (the default)
    /// gives each the named fallback.
    /// </summary>
    public CreatureAttackTimes AttackTimes { get; init; } = CreatureAttackTimes.None;

    /// <summary>The weighings logged beside a keep of the one-target rule, one a pair (report-only).</summary>
    public int SwitchesWeighed { get; private set; }

    /// <summary>The weighings that would have kept the current target too (report-only).</summary>
    public int SwitchesKept { get; private set; }

    private Func<uint, bool>? _isWarSpell;

    /// <summary>True for a War Magic spell of the fight's table: the spells the cast cycle meter pools for a bolt's seconds.</summary>
    private Func<uint, bool> IsWarSpell => _isWarSpell ??= id => _spells.TryGetValue(id, out var info) && info.School == DatReaderWriter.Enums.MagicSchool.WarMagic;

    /// <summary>
    /// One creature for the rule: its health left (the live model), her damage a second on it (her hardest bolt line on its kind, at the chance her War Magic lands against its Magic Defense, over a bolt's seconds:
    /// <see cref="CastCycleMeter.BoltSecondsOf"/>), its threat.
    /// </summary>
    private SwitchSide SideOf(IGameSessionView session, double clock, WorldObject o)
    {
        var state = session.State;
        var wcid = o.Weenie.WeenieClassId;
        var (max, defence) = TargetStatsOf(wcid);
        var health = LiveHealthOrFull(o) * (max > 0 ? max : 0);
        if (Swings(session))
        {
            return _combatTargets.Side(session, clock, o, health, _swingSide?.At(session, wcid, clock).Choice?.DamagePerSecond ?? 0, AttackTimes);
        }

        var hit = BestBoltOn(state, wcid)?.Expected ?? 0;
        return _combatTargets.Side(session, clock, o, health, defence, hit, IsWarSpell, AttackTimes);
    }
}

/// <summary>Order clear, reachable attackers by the health lost while killing them. Ties start nearest first.</summary>
internal sealed class CombatTargets
{
    private readonly List<SwitchSide> _sides = [];
    private LiveFightLine? _threatLine;

    // Threat ranking and the guard's kill-time estimate use identical book, hand and skill rules.
    internal static BoltPick? BestBolt(GameState state, uint wcid, Func<uint, SpellInfo?> spell,
        Func<uint, bool>? refused = null, double? chance = null, int cap = FightScenario.Levels, string? current = null) =>
        CastElement.BestOn(state, wcid, spell, chance ?? Journey.WarBoltPick.FightChance(state), cap, refused, current);

    internal uint First(IGameSessionView session, double clock, List<(uint Guid, double Distance)> candidates,
        Func<IGameSessionView, double, WorldObject, SwitchSide> side, out SwitchAnswer last)
    {
        last = default;
        if (candidates.Count == 0)
        {
            return 0;
        }

        candidates.Sort(static (a, b) => a.Distance != b.Distance ? a.Distance.CompareTo(b.Distance) : a.Guid.CompareTo(b.Guid));
        if (candidates.Count == 1)
        {
            return candidates[0].Guid;
        }

        _sides.Clear();
        foreach (var (guid, _) in candidates)
        {
            if (session.State.Objects.TryGet(guid, out var o))
            {
                _sides.Add(side(session, clock, o));
            }
        }

        var best = TargetSwitch.KillOrder(_sides, out last);
        return best < 0 ? candidates[0].Guid : _sides[best].Guid;
    }

    internal SwitchSide Side(IGameSessionView session, double clock, WorldObject o, double health, int defence,
        double hit, Func<uint, bool> isWarSpell, CreatureAttackTimes times)
    {
        var state = session.State;
        var war = GearCasts.TryCurrentSkill(state.Self.Qualities, MageTemplate.WarMagic, out var skill, out _) ? skill : 0u;
        var seconds = CastCycleMeter.BoltSecondsOf(state, isWarSpell, out _);
        var dps = health > 0 && seconds > 0 ? hit * KillRate.LandChance(war, (uint)Math.Max(0, defence)) / seconds : 0;
        return Side(session, clock, o, health, dps, times);
    }

    /// <summary>The same, with the damage a second on it already worked out.</summary>
    internal SwitchSide Side(IGameSessionView session, double clock, WorldObject o, double health, double damagePerSecond, CreatureAttackTimes times)
    {
        var threat = ThreatOf(session, clock, o, times, out var why);
        return new SwitchSide(o.Guid, o.Name ?? "creature", health, damagePerSecond, threat, why);
    }

    /// <summary>
    /// The creature's damage a second on her: its kind's rate (<see cref="KindIncoming.Rate"/>: its measured hits on her and the derived rate of the ones of it on her) shared among the ones of it on her; a kind not heard yet
    /// (a creature she is bolting fights back) is one creature's derived rate; 0 with neither read.
    /// </summary>
    private double ThreatOf(IGameSessionView session, double clock, WorldObject o, CreatureAttackTimes times, out string why)
    {
        var state = session.State;
        var name = o.Name ?? string.Empty;
        var onHer = Math.Max(1, OnHerNamed(session, name));
        var one = DerivedOne(state, clock, o, times, out var derivedRead);
        double since, damage;
        int hits, attacks;
        if (ThreatBoard.For(session).Find(name) is { } attacker)
        {
            var window = ThreatBoard.For(session).Window(name, clock, HostileReach.HeardSeconds);
            (hits, damage, since) = (window.Hits, window.Damage, Math.Clamp(clock - attacker.FirstAt, 0, HostileReach.HeardSeconds));
            attacks = clock - attacker.FirstAt <= HostileReach.HeardSeconds ? attacker.Attacks : hits;
        }
        else
        {
            hits = attacks = 0;
            since = damage = 0;
        }

        if (hits > 0)
        {
            var whole = KindIncoming.Whole(since, attacks, out _);
            var kind = KindIncoming.Rate(damage, since, attacks, whole ? 0 : onHer * one, derivedRead && !whole, out _);
            why = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"its kind {kind:0.#}/s ({hits} hit(s) for {damage:0}, {attacks} attack(s) over {since:0.#} s{(derivedRead && !whole ? $", derived {one:0.#}/s each" : string.Empty)}) over the {onHer} of it within {HostileReach.DefaultMetres:0.#} m");
            return kind / onHer;
        }

        why = derivedRead ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"not heard yet: its derived {one:0.#}/s") : "not heard and no derived rate read";
        return derivedRead ? one : 0;
    }

    /// <summary>One creature's derived damage a second on her: the vitals guard's derivation (<see cref="LiveFightLine.DerivedOn"/>), over the outcomes of its arms when it holds any.</summary>
    private double DerivedOne(GameState state, double clock, WorldObject o, CreatureAttackTimes times, out bool read)
    {
        read = false;
        if (CreatureFacts.All.Find(o.Weenie.WeenieClassId) is not { } fact)
        {
            return 0;
        }

        var line = _threatLine ??= new LiveFightLine { Times = times };
        read = true;
        return line.DerivedOn(state, o.Weenie.WeenieClassId, o.Name ?? string.Empty, fact, clock).PerSecond;
    }

    /// <summary>The living creatures named <paramref name="name"/> within <see cref="HostileReach.DefaultMetres"/> of her where the session draws them (the vitals guard's "on her").</summary>
    private static int OnHerNamed(IGameSessionView session, string name)
    {
        var state = session.State;
        if (state.Self.Position is not { } at)
        {
            return 0;
        }

        var self = at.ToGlobal();
        var count = 0;
        foreach (var o in state.Objects.All)
        {
            if ((o.ItemType & HostileReach.CreatureItemType) != 0 && string.Equals(o.Name, name, StringComparison.Ordinal) && o.Health is not <= 0f && o.Motion is not { Forward: WorldObjectTable.DeadMotionLowWord }
                && session.Live.At(o) is { } p && p.ToGlobal().DistanceTo(self) <= HostileReach.DefaultMetres)
            {
                count++;
            }
        }

        return count;
    }
}
