using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>When weapon and shield may leave his hands for a cast (<see cref="SwapQuiet"/>).</summary>
public sealed class SwapQuietTests
{
    /// <summary>Nothing is near, and nothing has struck at him. The server still holds the target of his last attack, and a change of the combat mode would cancel that.</summary>
    [Fact]
    public void His_hands_stay_as_they_are_while_the_server_holds_the_target_of_his_last_attack()
    {
        const uint Creature = 0x80000007;
        var t = new J1JourneyRig();
        t.R.H.State.Policy = Policies.Swordsman();
        t.CreateAt(Creature, J1JourneyRig.HoltburgCell, 86);
        t.R.CombatModeIs(CombatModes.Melee);
        t.Frame();
        Assert.Null(SwapQuiet.Blocks(t.View, t.Now));

        SwingHold.Of(t.View).Ask(t.View.Actions.Attack(Creature, AttackHeight.Medium, 0.5f, ActionSource.Automation), Creature, 0.5f);
        t.Frame();

        Assert.Equal("the server still holds the target of the last attack", SwapQuiet.Blocks(t.View, t.Now));
    }
}
