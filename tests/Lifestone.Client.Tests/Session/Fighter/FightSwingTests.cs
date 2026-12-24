using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The level up job's fight played by a character of the swinging role (<see cref="FightScenario"/>, <c>FightScenario.Swing.cs</c>).</summary>
public sealed class FightSwingTests
{
    private const uint First = 0x80001001, Second = 0x80001002;

    private static FightOptions Hunt(int kills = 1) => new() { Kills = kills, Seconds = 600 };

    [Fact]
    public void From_an_idle_start_he_walks_to_a_creature_swings_until_it_falls_and_loots_its_corpse()
    {
        using var rig = HuntScriptRig.InAFight(Hunt() with { Loot = true }, ready: r =>
        {
            r.CorpseLoot = [("Pyreal", 273, 0x40, 50)];
            r.PlaceCreature(First, "Tusker Slave", 20, health: 100, wcid: HuntScriptRig.TuskerSlave);
        });

        Assert.Equal(ScenarioStatus.Succeeded, rig.Run(120));
        Assert.True(rig.Kills == 1, rig.Tail(80));
    }
}
