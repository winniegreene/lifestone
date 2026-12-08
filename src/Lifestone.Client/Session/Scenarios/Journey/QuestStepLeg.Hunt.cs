using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The quest's hunt (<see cref="QuestHunt"/>; docs/session.md section 80, "A hunt in the quest's dungeon"): while she stands in the hunt's dungeon, a creature she sees is fought as an attacker is. "Sees": a living creature that may
/// be attacked (<see cref="HostileReach.LivingCreature"/>), in the dungeon, within <see cref="QuestStepLeg.CastRange"/> of her where the session draws it, not run past, and with a clear line by the shot check. A creature
/// the check finds blocked is dropped from where it was measured (<see cref="ShotLedger.Drop(uint, string, double, string, ShotDropKind, ShotPlace?)"/>), so a wall hides it until she or it moves. Nothing is walked toward:
/// what she sees is handed to the skirmish from where she stands, so the hunt never chases. The creature a walk stops for is the fight-back's on that read (<see cref="HeldForFight"/>).
/// </summary>
public abstract partial class QuestStepLeg
{
    private uint _seen;
    private double _seenRead = double.NaN;
    private bool _armedSeen;
    private bool _noBoltNamed;

    /// <summary>The creature the walk last stopped for and where she and it stood at that read (<see cref="SeenStopsWalk"/>), until the fight-back takes it (<see cref="ArmSeen"/>) or the next walk read; null when none.</summary>
    private (uint Guid, ShotPlace Place)? _walkSeen;

    /// <summary>True once <see cref="HeldForFight"/> has named the hold of <see cref="_walkSeen"/>.</summary>
    private bool _walkSeenSaid;

    /// <summary>The quest's hunt, or null (the quest run sets it from its file).</summary>
    protected QuestHunt? HuntIn { get; init; }

    /// <summary>The session time a creature was last in sight or fought, for the hold's bound; -infinity before any.</summary>
    protected double LastSightAt { get; private set; } = double.NegativeInfinity;

    /// <summary>True while she stands in the hunt's dungeon.</summary>
    protected bool Hunting => HuntIn is { } hunt && S.State.Self.Position is { } at && hunt.In(at.CellId);

    /// <summary>
    /// The creature she sees now (see the class), or 0. Read once a frame: the nearest candidate's shot is checked; a blocked one is dropped from that place and the next frame reads the next.
    /// </summary>
    protected uint SeenTarget()
    {
        var now = S.Clock.Now;
        if (_seenRead == now)
        {
            return _seen;
        }

        (_seenRead, _seen) = (now, 0);
        if (!Hunting || S.State.Self.Position is not { } here || Context.Facts.QuestOwnKillLoop)
        {
            return 0; // the old kill loop (QuestOwnKillLoop) fights attackers only: it has no hunt, so nothing is seen for it to stand on
        }

        if (HeldForFight(now, in here) is var held and not 0)
        {
            (_seen, LastSightAt) = (held, now);
            return held;
        }

        var hunt = HuntIn!;
        var origin = here.ToGlobal();
        var live = S.Live;
        uint best = 0;
        var bestMetres = double.MaxValue;
        foreach (var o in S.State.Objects.All)
        {
            if (!HostileReach.LivingCreature(S.State, o) || live.At(o) is not { } at || !hunt.In(at.CellId))
            {
                continue;
            }

            var d = at.ToGlobal().DistanceTo(origin);
            if (d <= CastRange && d < bestMetres && !PassedBy(o.Guid) && !_shots.IsDropped(o.Guid, now, in here, in at, FightScenario.ShotDropMovedMetres))
            {
                (best, bestMetres) = (o.Guid, d);
            }
        }

        if (best == 0)
        {
            return 0;
        }

        var name = NameOf(best);
        if (Skirmish.BoltFor(WcidOf(best), out var boltWhy, out _) is not { } bolt)
        {
            if (!_noBoltNamed)
            {
                _noBoltNamed = true;
                Log($"hunt: '{name}' 0x{best:X8} stands {bestMetres:0.0} m away, but no bolt is castable to check a line with ({boltWhy}): she hunts only what attacks her");
            }

            return 0;
        }

        var shot = _shots.Before(S.Actions.Shots, S, bolt.Id, best, name);
        if (shot.Answer == ShotAnswer.Blocked)
        {
            var place = S.State.Objects.TryGet(best, out var seen) && live.At(seen) is { } there ? new ShotPlace(here, there) : (ShotPlace?)null;
            _shots.Drop(best, name, now, "not in sight: the shot is blocked: " + shot.Why, ShotDropKind.Blocked, place);
            return 0;
        }

        _seen = best;
        LastSightAt = now;
        return best;
    }

    /// <summary>The walk's stop for a creature she sees (after the walk's own attacker rule), or null. A stop keeps the read for the fight-back (<see cref="HeldForFight"/>); each walk read starts afresh.</summary>
    private string? SeenStopsWalk()
    {
        _walkSeen = null;
        if (SeenTarget() is not (var guid and not 0))
        {
            return null;
        }

        if (S.State.Self.Position is { } here && S.State.Objects.TryGet(guid, out var o) && S.Live.At(o) is { } there)
        {
            (_walkSeen, _walkSeenSaid) = ((guid, new ShotPlace(here, there)), false);
        }

        return string.Create(CultureInfo.InvariantCulture, $"'{NameOf(guid)}' 0x{guid:X8} is in sight {Distance(guid):0.0} m away with a clear line: she hunts what she sees in this dungeon (the quest's hunt)");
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
        if (!S.State.Objects.TryGet(guid, out var o) || !HostileReach.LivingCreature(S.State, o) || S.Live.At(o) is not { } at || PassedBy(guid)
            || _shots.IsDropped(guid, now, in here, in at, FightScenario.ShotDropMovedMetres)
            || here.ToGlobal().DistanceTo(held.Place.Caster.ToGlobal()) > FightScenario.ShotDropMovedMetres || at.ToGlobal().DistanceTo(held.Place.Target.ToGlobal()) > FightScenario.ShotDropMovedMetres)
        {
            _walkSeen = null;
            return 0;
        }

        if (!_walkSeenSaid)
        {
            _walkSeenSaid = true;
            Log(string.Create(CultureInfo.InvariantCulture, $"hunt: '{NameOf(guid)}' 0x{guid:X8} is held as the walk's stop read it: a clear line {held.Place.Metres:0.0} m off, she and it within {FightScenario.ShotDropMovedMetres:0.#} m of where it was read; it is the fight-back's target, and its line is checked again before the bolt"));
        }

        return guid;
    }

    /// <summary>Hands the creature she sees to the skirmish (see the class): it stands within the cast range with a clear line, so no walk and no second check.</summary>
    private void ArmSeen(uint guid)
    {
        _walkSeen = null; // the hand-over is done
        _armed = guid;
        _armedSeen = true;
        LastSightAt = S.Clock.Now;
        Log($"hunt: target {NameOf(guid)} (0x{guid:X8}, wcid {WcidOf(guid)}) in sight at {Distance(guid):0.0} m with a clear line, health {KnownHealthOf(guid)}: handed to the skirmish (the quest's hunt)");
    }
}
