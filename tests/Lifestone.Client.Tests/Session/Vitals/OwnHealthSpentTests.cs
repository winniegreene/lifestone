using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Fighter;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>What each kind of reader makes of the health that a character gave for stamina (<see cref="OwnHealthSpent"/>).</summary>
public sealed class OwnHealthSpentTests
{
    /// <summary>
    /// A line that breaks off what he does reads what he had until the move is over; what weighs a fight reads what he has, with what a cast on its way took; a count of how low others brought him reads what he had until it is healed,
    /// or until something hits him.
    /// </summary>
    [Fact]
    public void Each_reader_gets_the_health_it_asks_for()
    {
        var rig = new WindRig(hunt: true, []);
        var own = OwnHealthSpent.Of(rig.P.State);
        void Reads(uint levels, uint left, uint byOthers)
        {
            Assert.True(OwnHealthSpent.TryLevels(rig.P.View, out var one, out var max) & OwnHealthSpent.TryLeft(rig.P.View, out var two, out _) & OwnHealthSpent.TryByOthers(rig.P.View, out var three, out _));
            Assert.Equal((levels, left, byOthers, WindRig.Health), (one, two, three, max));
        }

        Reads(132, 132, 132);
        own.Begins(132, 50, rig.P.Now);
        Reads(132, 132, 132);
        rig.P.Caster.SetHealth(82); // the server sends the health before the cast's line
        Reads(132, 132, 132);
        own.Ends(50, 82);
        Reads(132, 82, 132);
        own.Over();
        Reads(82, 82, 132);
        rig.P.Caster.SetHealth(120);
        Reads(120, 120, 132);
        rig.P.Caster.SetHealth(80); // lower than the spell left him
        Reads(80, 80, 80);

        own.Begins(80, 40, rig.P.Now);
        rig.P.Caster.SetHealth(40);
        own.Ends(40, 40);
        Reads(80, 40, 80);
        _ = rig.Run(() => true);
        rig.Hit();
        Reads(40, 40, 40);
    }
}
