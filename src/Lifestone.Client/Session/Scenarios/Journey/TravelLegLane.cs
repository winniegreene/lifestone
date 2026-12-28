using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The guarded walk's answer to a hostile creature in the lane, as a quest's walk has it (docs/session.md section 80, "A hostile in the lane"): the creature the refusal names (<see cref="LaneRead.HostileInLane"/>) is fought as any
/// stop of the walk (<see cref="FightBackOnWalk"/>), each once a walk, then the same walk goes on. One the fight left standing is off this walk's plans.
/// </summary>
internal abstract partial class TravelLeg
{
    private readonly HashSet<uint> _laneFought = [];
    private uint _laneTarget;

    /// <summary>A new walk: no creature fought in its lane, and none of an earlier walk left off its plans.</summary>
    private void BeginLane()
    {
        _laneFought.Clear();
        S.State.Objects.WalkAwareness.ClearRunPast();
    }

    private IEnumerable<ActionHandle?> FightInLane(uint guid, string failure, string leg, string label, LifeMark life, bool retreating, uint? takenInto)
    {
        _laneFought.Add(guid);
        var name = S.State.Objects.TryGet(guid, out var o) && o.Name is { } known ? known : "creature";
        Log($"lane: check before: the walk to {label} is blocked by '{name}' 0x{guid:X8}, a hostile creature ({failure}): she fights it, then walks on");
        SayMove(AutopilotPlain.FightsInTheWay(name));
        _laneTarget = guid;
        try
        {
            foreach (var h in FightBackOnWalk(leg, label, $"'{name}' 0x{guid:X8} stands in the only way", life, retreating, takenInto))
            {
                yield return h;
            }
        }
        finally
        {
            _laneTarget = 0;
        }

        var stands = S.State.Objects.TryGet(guid, out var after) && HostileReach.LivingCreature(S.State, after);
        if (stands)
        {
            S.State.Objects.WalkAwareness.RunPast(guid);
        }

        Log($"lane: '{name}' 0x{guid:X8} {(stands ? "still stands (the fight left it): its body is off this walk's plans" : "is dead")}");
    }

    /// <summary>The creature in the lane, for a fight-back with nothing else on her: false when it is dead, gone, not drawn or set aside by <paramref name="skip"/>.</summary>
    private bool LaneTarget(Func<uint, bool> skip, out uint guid, out string name, out double metres)
    {
        (guid, name, metres) = (0u, string.Empty, double.NaN);
        if (_laneTarget == 0 || skip(_laneTarget) || HerPlanar() is not { } her || !S.State.Objects.TryGet(_laneTarget, out var o) || !HostileReach.LivingCreature(S.State, o)
            || (S.Live.At(o) ?? o.Position) is not { } body)
        {
            return false;
        }

        var g = body.ToGlobal();
        (guid, name, metres) = (_laneTarget, o.Name ?? "creature", Vector2.Distance(new Vector2((float)g.X, (float)g.Y), her));
        return true;
    }
}
