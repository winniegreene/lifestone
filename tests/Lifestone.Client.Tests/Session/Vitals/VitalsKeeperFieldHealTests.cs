using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The vitals keeper of a role that casts nothing in the field: before each state he uses what his pack holds, and lies down with nothing to use.</summary>
public sealed class VitalsKeeperFieldHealTests
{
    private static readonly Dictionary<uint, SpellInfo> NoSpells = [];

    private static VitalsKeeper Keeper(FieldHealRig rig) => new(rig.Session, NoSpells, new VitalsOptions(), rig.R.H.Log);

    [Theory]
    [InlineData(true, "Handy Healing Kit")]
    [InlineData(false, "Potion of Healing")]
    public void A_kit_or_a_drink_is_used_to_the_line_a_recovery_ends_at(bool kit, string used)
    {
        var rig = new FieldHealRig(15, 60, mode: CombatModes.NonCombat) { Heals = 15 }.Holds(kit ? FieldHealRig.Kit : FieldHealRig.Drink, used, kit, kit ? 50 : 15, 9).Enter();
        var keeper = Keeper(rig);
        Assert.False(keeper.NeedsFor(new VitalsNeeds(MinManaPercent: 90, NextCastMana: 400)));
        rig.Run(40, () => keeper.Step(rig.Now));
        Assert.Equal((VitalsKeeperState.Ready, 3), (keeper.State, rig.Used.Count)); // 15 to 30, 45, 60: a recovery that began goes on over the line it starts at
        Assert.DoesNotContain(rig.R.H.Net.Sends, s => s.Kind is FakeSendKind.ChangeCombatMode or FakeSendKind.CastTargetedSpell or FakeSendKind.CastUntargetedSpell);
    }

    [Fact]
    public void With_nothing_to_use_he_lies_down_until_the_line_a_recovery_starts_at()
    {
        var rig = new FieldHealRig(15, 60, mode: CombatModes.NonCombat).Enter();
        var keeper = Keeper(rig);
        Assert.False(keeper.NeedsFor(new VitalsNeeds()));
        rig.Run(20, () => keeper.Step(rig.Now));
        Assert.Equal(VitalsKeeperState.Resting, keeper.State);
        Assert.Contains(rig.Lines(VitalsKeeper.LogCategory), x => x.Contains("rest for health", StringComparison.Ordinal) && x.Contains("posture lie", StringComparison.Ordinal));

        rig.SetHealth(45); // 75 % of 60, the line a recovery starts at
        rig.Run(10, () => keeper.Step(rig.Now));
        Assert.True(keeper.State == VitalsKeeperState.Ready, string.Join("\n##", rig.Lines(VitalsKeeper.LogCategory)));
    }

    /// <summary>No mana is asked of him, whatever the state after it asks.</summary>
    [Fact]
    public void A_need_of_mana_alone_is_met_at_once()
    {
        var keeper = Keeper(new FieldHealRig(60, 60, mode: CombatModes.NonCombat).Enter());
        Assert.True(keeper.NeedsFor(new VitalsNeeds(MinManaPercent: 90, NextCastMana: 400)));
    }
}
