using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Threat;

/// <summary>
/// The walk's retreat line reads only the creatures that turned on her (<see cref="HostileReach.TurnedOnHer"/>). Try 5 r2 (cache/m6/sprint/run-fresh-r2/step3-levelup.log, 14:12:30 UTC): one Tusker Worshipper attacked her and
/// four of that name stood in reach; the line priced all four, read 95%, and she left at 80% health.
/// </summary>
public sealed class TurnedOnHerTests
{
    private const uint Worshipper = 22516;

    [Fact]
    public void Only_the_ones_whose_motion_names_her_count_and_they_stay_counted_once_seen()
    {
        var t = new ThreatRig();
        var awake = t.Creature("Tusker Worshipper", Worshipper, 6);
        var asleep = t.Creature("Tusker Worshipper", Worshipper, 9);
        var caster = t.Creature("Tusker Worshipper", Worshipper, 12);
        var watch = t.LegWatch();
        t.Hit("Tusker Worshipper", 1);
        Motion(t, awake, new ServerMotionState { MovementType = MovementType.MoveToObject, MoveTo = new MoveToData(t.View.State.Self.Guid, 0, default, default, 1) });
        Motion(t, caster, new ServerMotionState { MovementType = MovementType.TurnToObject, TurnTo = new TurnToData(t.View.State.Self.Guid, null, default) });

        var seen = new HashSet<uint>();
        var into = new List<PresentAttacker>();
        HostileReach.TurnedOnHer(t.View, t.Present(watch), seen, into);
        Assert.Equal([awake, caster], into.Select(p => p.Guid).Order());

        Motion(t, caster, new ServerMotionState { MovementType = MovementType.Interpreted }); // casting in place: its target stands in ACE until it dies
        HostileReach.TurnedOnHer(t.View, t.Present(watch), seen, into);
        Assert.Equal([awake, caster], into.Select(p => p.Guid).Order());
        Assert.DoesNotContain(asleep, into.Select(p => p.Guid));
    }

    [Fact]
    public void A_kind_heard_attacking_with_none_seen_turned_keeps_its_nearest()
    {
        var t = new ThreatRig();
        var far = t.Creature("Tusker Worshipper", Worshipper, 12);
        var near = t.Creature("Tusker Worshipper", Worshipper, 4);
        var watch = t.LegWatch();
        t.Hit("Tusker Worshipper", 1);

        var into = new List<PresentAttacker>();
        HostileReach.TurnedOnHer(t.View, t.Present(watch), [], into);
        Assert.Equal([near], into.Select(p => p.Guid));
        Assert.NotEqual(far, into[0].Guid);
    }

    private static void Motion(ThreatRig t, uint guid, ServerMotionState state)
    {
        var h = t.Rig.R.H.R;
        h.Reducer.OnUpdateMotion(h.Context, new UpdateMotionMsg(guid, 1, (ushort)(2 + _sequence++), 1, false, state));
    }

    private static int _sequence;
}
