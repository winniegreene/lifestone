using System.Globalization;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// A pickup walk pauses for a living target on this floor with a clear shot.
/// Only the pre-exit hunt may seek a distant target or step for a better line.
/// The skirmish checks the shot again after taking the walk's target.
/// Attackers and creatures blocking the route have their own priority.
/// </summary>
public abstract partial class QuestStepLeg
{
    private uint _seen;
    private double _nextCollectionScan;
    private double _seenRead = double.NaN;
    private bool _armedSeen;
    private bool _noBoltNamed;

    /// <summary>Why the shot at <see cref="_seen"/> was blocked at its read, or null when the line was clear.</summary>
    private string? _seenBlocked;

    /// <summary>The creature the walk last stopped for and where she and it stood at that read (<see cref="SeenStopsWalk"/>), until the fight-back takes it (<see cref="ArmSeen"/>) or the next walk read; null when none.</summary>
    private (uint Guid, ShotPlace Place)? _walkSeen;

    /// <summary>True once <see cref="HeldForFight"/> has named the hold of <see cref="_walkSeen"/>.</summary>
    private bool _walkSeenSaid;

    private bool _enoughSaid;

    // No hold configured or no reliable read: the quest's normal hunt and loot rules apply.
    private protected virtual QuestHoldCashRule.Status? HuntNeed => null;

    private protected virtual bool Collecting => false;

    private protected bool HuntComplete => HuntNeed is { Enough: true };

    private int LootLoadPercent => HuntNeed?.LootLoadPercent ?? 100;

    /// <summary>The quest's hunt, or null (the quest run sets it from its file).</summary>
    protected QuestHunt? HuntIn { get; init; }

    /// <summary>While searching for the remaining XP or cash, track when each killed spawn is due again.</summary>
    private protected IGroundTour? HuntTour { get; set; }

    /// <summary>The session time a creature was last in sight or fought, for the hold's bound; -infinity before any.</summary>
    protected double LastSightAt { get; private set; } = double.NegativeInfinity;

    /// <summary>True while she stands in the hunt's dungeon.</summary>
    protected bool Hunting => HuntIn is { } hunt && S.State.Self.Position is { } at && hunt.In(at.CellId);

    private uint SeenTarget(bool walking = false)
    {
        // Protect the actual pickup (including opening the Hope Chest). A walk can
        // hand a clear shot to the fight, which finishes the pack before looting.
        if (_looting || (Collecting && !walking && _walkSeen is null && _killing == 0))
        {
            return 0;
        }

        var now = S.Clock.Now;
        if (HuntComplete)
        {
            _walkSeen = null;
            _seen = 0;
            if (!_enoughSaid)
            {
                _enoughSaid = true;
                Log("hunt: she has enough: the hand-in reaches its level and her coin with the loot pays the next rung's way in; she hunts nothing she passes now and fights only what attacks her (docs/autopilot-rules.md, \"A quest's dungeon is hunted\")");
            }

            return 0;
        }

        if (_seenRead == now)
        {
            return _seen;
        }

        (_seenRead, _seen) = (now, 0);
        if (!Hunting || S.State.Self.Position is not { } here)
        {
            return 0;
        }

        if (HeldForFight(now, in here) is var held and not 0)
        {
            (_seen, LastSightAt) = (held, now);
            return held;
        }

        if (Collecting && walking)
        {
            if (now < _nextCollectionScan)
            {
                return 0;
            }

            _nextCollectionScan = now + GroundTour.LookIntervalSeconds;
        }

        var (best, _, bestMetres) = HuntTarget(in here, now);

        if (best == 0)
        {
            return 0;
        }

        var name = NameOf(best);
        if (S.State.Policy.Role.Attack == RoleAttack.Swing)
        {
            _seenBlocked = HuntLine(best) == ShotAnswer.Blocked ? "something stands between them" : null;
            (_seen, LastSightAt) = (best, now);
            return best;
        }

        if (Skirmish.BoltFor(WcidOf(best), out var boltWhy, out _) is not { } bolt)
        {
            if (!_noBoltNamed)
            {
                _noBoltNamed = true;
                Log($"hunt: '{name}' 0x{best:X8} stands {bestMetres:0.0} m away, but no bolt is castable to check a line with ({boltWhy}): she hunts only what attacks her");
            }

            return 0;
        }

        // the read hands its creature to the walk's fight-back, so a blocked line is the fight-back's to answer, never a drop here (docs/autopilot-rules.md, "A quest's dungeon is hunted")
        var shot = _shots.Before(S.Actions.Shots, S, bolt.Id, best, name);
        _seenBlocked = Skirmish.Blocked(shot) ? shot.Why : null;
        _seen = best;
        LastSightAt = now;
        return best;
    }

    // The walk and its stop use the same live targets. Only the hold may seek
    // beyond casting range, preferring the current floor to another stair trip.
    private protected (uint Guid, CellFrame Place, double Metres) HuntTarget(in CellFrame here, double now, HashSet<uint>? refusedTargets = null)
    {
        var origin = here.ToGlobal();
        var live = S.Live;
        (uint Guid, CellFrame Place, double Metres) best = (0, default, double.MaxValue);
        var bestOtherFloor = true;
        foreach (var o in S.State.Objects.All)
        {
            if (!HostileReach.LivingCreature(S.State, o) || live.At(o) is not { } at || !HuntIn!.In(at.CellId))
            {
                continue;
            }

            var metres = at.ToGlobal().DistanceTo(origin);
            var otherFloor = OffHerLevel(in here, in at);
            var inReach = metres <= CastRange && !otherFloor;
            if ((refusedTargets is null && !inReach) || refusedTargets?.Contains(o.Guid) == true)
            {
                continue;
            }

            if ((otherFloor && !bestOtherFloor) || (otherFloor == bestOtherFloor && metres >= best.Metres) ||
                PassedBy(o.Guid) || _shots.IsDropped(o.Guid, now, in here, in at, FightScenario.ShotDropMovedMetres))
            {
                continue;
            }

            // During the hold, approach a screened target on foot. Do not
            // interrupt that walk and switch to combat at the first wall.
            // Once beside it, let the skirmish handle a still-blocked shot.
            if (inReach)
            {
                var shot = HuntIn!.HoldBeforeStep is null ? ShotAnswer.NotChecked : HuntLine(o.Guid);
                var approach = shot == ShotAnswer.Blocked && metres > PortalKeepOff.StoreyMetres;
                if (Collecting ? shot != ShotAnswer.Clear : approach != (refusedTargets is not null))
                {
                    continue;
                }
            }

            best = (o.Guid, at, metres);
            bestOtherFloor = otherFloor;
        }

        return best;
    }

    private ShotAnswer HuntLine(uint guid)
    {
        if (S.Actions.Shots is not { } shots)
        {
            return ShotAnswer.NotChecked;
        }

        if (S.State.Policy.Role.Attack != RoleAttack.Swing)
        {
            return Skirmish.BoltFor(WcidOf(guid), out _, out _) is { } bolt ? shots.Check(S, bolt.Id, guid).Answer : ShotAnswer.NotChecked;
        }

        // no bolt to aim with: whether he sees it, by the sweep the step for a line makes (Skirmish.SpotRound)
        return shots.ReachWorld(S) is { } world && S.State.Self.Position is { } here && S.State.Objects.TryGet(guid, out var o) && o.Position is { } at
            ? world.Clear(in here, in at, o.Weenie.WeenieClassId) ? ShotAnswer.Clear : ShotAnswer.Blocked
            : ShotAnswer.NotChecked;
    }

    // A nearby body behind a wall is not a melee attack. Actual attacks are
    // handled before the proximity fallback, even when the attacker is hidden.
    private bool SkipNearby(uint guid) => SetAside(guid) || (Hunting && HuntIn!.HoldBeforeStep is not null && HuntLine(guid) == ShotAnswer.Blocked);

    /// <summary>
    /// True when <paramref name="at"/> is more than a storey over or under <paramref name="here"/> (the portals' own test, <see cref="PortalUseReach.OffHerLevel"/>): what stands there is not passed but walked to by the stairs. In the
    /// Holtburg Redoubt, whose levels are 6 m apart, a drudge 14 m off in a straight line took a walk down a level, and its corpse was an 87 m walk.
    /// </summary>
    private static bool OffHerLevel(in CellFrame here, in CellFrame at) => PortalUseReach.OffHerLevel(here.Frame.Origin.Z, at.Frame.Origin.Z);

    /// <summary>The line to the creature in reach in words: clear, or blocked and what the fight-back does about it.</summary>
    private string SeenLine() => _seenBlocked is { } why ? $"with no line from here ({why}): the fight-back answers the blocked line" : "with a clear line";

    /// <summary>The walk's stop for a creature in reach (after the walk's own attacker rule), or null. A stop keeps the read for the fight-back (<see cref="HeldForFight"/>); each walk read starts afresh.</summary>
    private string? SeenStopsWalk()
    {
        _walkSeen = null;
        if (SeenTarget(walking: true) is not (var guid and not 0))
        {
            return null;
        }

        if (S.State.Self.Position is { } here && S.State.Objects.TryGet(guid, out var o) && S.Live.At(o) is { } there)
        {
            (_walkSeen, _walkSeenSaid) = ((guid, new ShotPlace(here, there)), false);
        }

        return string.Create(CultureInfo.InvariantCulture, $"'{NameOf(guid)}' 0x{guid:X8} is in reach {Distance(guid):0.0} m away {SeenLine()}: she hunts what she passes in this dungeon (the quest's hunt)");
    }

    /// <summary>
    /// The creature the walk stopped for, while the fight-back has not yet taken it: alive, not run past, not dropped by the shot ledger, and she and it each within <see cref="FightScenario.ShotDropMovedMetres"/> of where the walk read
    /// it (the ledger's own rule for how long a check belongs to its place); else 0, and the hold ends. The read of what she sees takes the nearest candidate's shot each frame, so without it the fight-back's own read could
    /// land on another creature or the 15 m edge and end with no cast (sprint m6r5 2026-12-06T04:56:03.271 and 05:01:25.331 UTC). The skirmish still checks the line before each bolt.
    /// </summary>
    private uint HeldForFight(double now, in CellFrame here)
    {
        if (_walkSeen is not { } held)
        {
            return 0;
        }

        var guid = held.Guid;
        var cause = HoldEndedBecause(guid, now, in here, held.Place);
        if (cause is not null)
        {
            _walkSeen = null;
            Log(string.Create(CultureInfo.InvariantCulture, $"hunt: 0x{guid:X8} is no longer held as the walk's stop read it: {cause}; the read of what she sees takes the next one"));
            return 0;
        }

        if (!_walkSeenSaid)
        {
            _walkSeenSaid = true;
            Log(string.Create(CultureInfo.InvariantCulture, $"hunt: '{NameOf(guid)}' 0x{guid:X8} is held as the walk's stop read it: {held.Place.Metres:0.0} m off, she and it within {FightScenario.ShotDropMovedMetres:0.#} m of where it was read; it is the fight-back's target, and its line is checked again before the bolt"));
        }

        return guid;
    }

    /// <summary>Why the hold of the walk's stop ends, in words, or null while it stands (the tests of <see cref="HeldForFight"/>, in one place so each drop names its cause).</summary>
    private string? HoldEndedBecause(uint guid, double now, in CellFrame here, ShotPlace place)
    {
        if (!S.State.Objects.TryGet(guid, out var o) || !HostileReach.LivingCreature(S.State, o) || S.Live.At(o) is not { } at)
        {
            return "it is gone or no longer a living creature";
        }

        if (PassedBy(guid))
        {
            return "she ran past it";
        }

        if (_shots.IsDropped(guid, now, in here, in at, FightScenario.ShotDropMovedMetres))
        {
            return "the shot ledger dropped it";
        }

        var herMoved = here.ToGlobal().DistanceTo(place.Caster.ToGlobal());
        var itMoved = at.ToGlobal().DistanceTo(place.Target.ToGlobal());
        return herMoved > FightScenario.ShotDropMovedMetres || itMoved > FightScenario.ShotDropMovedMetres
            ? string.Create(CultureInfo.InvariantCulture, $"she moved {herMoved:0.0} m and it moved {itMoved:0.0} m since it was read (the limit is {FightScenario.ShotDropMovedMetres:0.#} m each)")
            : null;
    }

    /// <summary>Hands the creature in reach to the skirmish (see the class): it stands within the cast range, so no walk here; the skirmish reads its line before each bolt and answers a blocked one.</summary>
    private void ArmSeen(uint guid)
    {
        _walkSeen = null; // the hand-over is done
        _armed = guid;
        _armedSeen = true;
        LastSightAt = S.Clock.Now;
        Log($"hunt: target {NameOf(guid)} (0x{guid:X8}, wcid {WcidOf(guid)}) in reach at {Distance(guid):0.0} m {SeenLine()}, health {KnownHealthOf(guid)}: handed to the skirmish (the quest's hunt)");
    }
}
