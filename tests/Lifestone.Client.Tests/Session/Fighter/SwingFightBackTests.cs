using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.World;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>
/// The fight-back of a character of the swinging role on the road (<see cref="Skirmish"/>, <c>Skirmish.Swing.cs</c>), through each of its hosts, against the scripted melee of <see cref="HuntScriptRig"/>.
/// </summary>
public sealed class SwingFightBackTests(ITestOutputHelper output)
{
    private const uint First = 0x80001001, Second = 0x80001002;

    private static void Slave(HuntScriptRig r, uint guid, double north, double east = 0, uint health = 100, uint? cell = null, string name = "Tusker Slave") =>
        r.PlaceCreature(guid, name, north, health, HuntScriptRig.TuskerSlave, eastMetres: east, inCell: cell);

    /// <summary>What holds in every fight of his: the server never swallowed an attack, and he never walked while it held a target.</summary>
    private void Clean(HuntScriptRig rig)
    {
        output.WriteLine(rig.Tail(400));
        Assert.True(rig.SwallowedAttacks == 0, "an attack was sent while the server held a target" + rig.Tail(60));
        Assert.True(rig.Road.UnderHold == 0, "he walked while the server held a target" + rig.Tail(60));
    }

    /// <summary>A trip's walk to a place on the floor.</summary>
    private sealed class Walk(JourneyContext context, CellFrame goal) : TravelLeg("trip", context)
    {
        protected override IEnumerable<ActionHandle?> Body()
        {
            Stage = "walk";
            foreach (var h in WalkGuarded("run", "trip", "the far end", goal.CellId, goal.Origin, TravelPurpose.Cell, "to the far end"))
            {
                yield return h;
            }
        }
    }

    [Fact]
    public void A_walk_stops_for_an_attacker_he_swings_until_it_falls_and_the_walk_goes_on()
    {
        using var rig = HuntScriptRig.OnTheRoad((r, context) => new Walk(context, r.Floors(30)), r =>
        {
            Slave(r, First, 6);
            r.AttacksPlayer(First);
        });

        var status = rig.Run(120);

        Clean(rig);
        Assert.True(status == ScenarioStatus.Succeeded, rig.Tail(60));
        Assert.Equal(1, rig.Kills);
        Assert.All(rig.Attacks, a => Assert.Equal(First, a.Target));
    }
}
