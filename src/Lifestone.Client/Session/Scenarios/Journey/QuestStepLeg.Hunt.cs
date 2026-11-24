using System.Globalization;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The quest's hunt (<see cref="QuestHunt"/>; docs/session.md section 80, "A hunt in the quest's dungeon"): while she stands in the hunt's dungeon, a creature she sees is fought as an attacker is. "Sees": a living creature that may
/// be attacked (<see cref="HostileReach.LivingCreature"/>), in the dungeon, within <see cref="QuestStepLeg.CastRange"/> of her where the session draws it, not run past, and with a clear line by the shot check. A creature
/// the check finds blocked is dropped from where it was measured (<see cref="ShotLedger.Drop(uint, string, double, string, ShotDropKind, ShotPlace?)"/>), so a wall hides it until she or it moves. Nothing is walked toward:
/// what she sees is handed to the skirmish from where she stands, so the hunt never chases.
/// </summary>
public abstract partial class QuestStepLeg
{
    private uint _seen;
    private double _seenRead = double.NaN;
    private bool _armedSeen;
    private bool _noBoltNamed;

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

    /// <summary>The walk's stop for a creature she sees (after the walk's own attacker rule), or null.</summary>
    private string? SeenStopsWalk() =>
        SeenTarget() is var guid and not 0
            ? string.Create(CultureInfo.InvariantCulture, $"'{NameOf(guid)}' 0x{guid:X8} is in sight {Distance(guid):0.0} m away with a clear line: she hunts what she sees in this dungeon (the quest's hunt)")
            : null;

    /// <summary>Hands the creature she sees to the skirmish (see the class): it stands within the cast range with a clear line, so no walk and no second check.</summary>
    private void ArmSeen(uint guid)
    {
        _armed = guid;
        _armedSeen = true;
        LastSightAt = S.Clock.Now;
        Log($"hunt: target {NameOf(guid)} (0x{guid:X8}, wcid {WcidOf(guid)}) in sight at {Distance(guid):0.0} m with a clear line, health {KnownHealthOf(guid)}: handed to the skirmish (the quest's hunt)");
    }
}
