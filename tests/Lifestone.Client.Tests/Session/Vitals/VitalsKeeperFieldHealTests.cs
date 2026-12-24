using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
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

    /// <summary>The settings file's least chance (<c>heal_kit_chance_percent</c>) holds for him as for a mage: under it the drink goes.</summary>
    [Theory]
    [InlineData(0.7, "Handy Healing Kit")]
    [InlineData(1.0, "Potion of Healing")]
    public void A_kit_goes_from_the_least_chance_on(double least, string used)
    {
        var rig = new FieldHealRig(40, 60, mode: CombatModes.NonCombat) { Heals = 20 }
            .Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 9).Holds(FieldHealRig.Drink, "Potion of Healing", false, 20, 9).Enter();
        var pack = new FieldHeal(rig.R.H.Log, VitalsKeeper.LogCategory);
        rig.Run(40, () => pack.Learn(rig.Session, rig.Now)); // both are described before he needs one
        var keeper = new VitalsKeeper(rig.Session, NoSpells, new VitalsOptions { Recovery = RecoveryOptions.Default with { Chance = least } }, rig.R.H.Log);
        Assert.False(keeper.NeedsFor(new VitalsNeeds()));
        rig.Run(20, () => keeper.Step(rig.Now));
        Assert.Equal([used], rig.Used);
    }

    /// <summary>A kit the server never takes ends the pass by name at its cap of actions: two refusals, ten seconds aside, and so on.</summary>
    [Fact]
    public void A_use_refused_over_and_over_ends_the_pass_by_name()
    {
        var rig = new FieldHealRig(15, 60, mode: CombatModes.NonCombat) { Refusal = 0x1D }.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 9).Enter();
        var keeper = Keeper(rig);
        Assert.False(keeper.NeedsFor(new VitalsNeeds()));
        rig.Run(400, () => keeper.Step(rig.Now), 0.25);
        Assert.Equal((VitalsKeeperState.Blocked, VitalsKeeper.MaxActionsPerPass), (keeper.State, rig.R.H.Net.Of(FakeSendKind.UseWithTarget).Count));
        Assert.StartsWith("actions-cap", keeper.Why, StringComparison.Ordinal);
    }

    /// <summary>While the refused pack is set aside he lies down, and does not stand waiting for it.</summary>
    [Fact]
    public void He_rests_while_a_refused_kit_is_set_aside()
    {
        var rig = new FieldHealRig(15, 60, mode: CombatModes.NonCombat) { Refusal = 0x1D }.Holds(FieldHealRig.Kit, "Handy Healing Kit", true, 50, 9).Enter();
        var keeper = Keeper(rig);
        Assert.False(keeper.NeedsFor(new VitalsNeeds()));
        var (aside, resting) = (0, 0);
        rig.Run(30, () =>
        {
            keeper.Step(rig.Now);
            aside += rig.R.H.Net.Of(FakeSendKind.UseWithTarget).Count == FieldHeal.MaxRefusals ? 1 : 0;
            resting += keeper.State == VitalsKeeperState.Resting ? 1 : 0;
        });
        Assert.True(aside > 0 && resting > 0, $"{aside} steps set aside, {resting} at rest");
        Assert.Contains(rig.Lines(VitalsKeeper.LogCategory), x => x.Contains("rest for health", StringComparison.Ordinal) && x.Contains("posture lie", StringComparison.Ordinal));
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

    /// <summary>With nothing on him a rest spends no coin, and it goes before the drinks he holds.</summary>
    [Fact]
    public void Where_he_may_lie_down_he_keeps_his_drinks()
    {
        var rig = new FieldHealRig(60, 60, 29, mode: CombatModes.NonCombat).Holds(FieldHealRig.Tonic, "Stamina Tonic", false, 26, 2, vital: Remedies.Stamina);
        var keeper = Keeper(rig.Enter());
        Assert.False(keeper.NeedsFor(new VitalsNeeds()));
        rig.Run(20, () => keeper.Step(rig.Now));
        Assert.Equal((0, VitalsKeeperState.Resting), (rig.Used.Count, keeper.State));
    }

    /// <summary>His stamina begins to be restored under 30 percent and is up at 80, the keeper's own line for a character with no bar of mana to fill. Without the rule of the spell he drinks first.</summary>
    [Theory]
    [InlineData(29u, 2, 2)]
    [InlineData(29u, 0, 0)]
    [InlineData(30u, 2, 0)]
    public void Under_its_line_his_stamina_is_drunk_for_or_he_lies_down(uint stamina, int held, int drunk)
    {
        var rig = new FieldHealRig(60, 60, stamina, mode: CombatModes.NonCombat);
        rig.R.H.State.Policy = Policies.Of("plays_as = fighter", "stamina_from_health = off");
        if (held > 0)
        {
            rig.Holds(FieldHealRig.Tonic, "Stamina Tonic", false, 26, held, vital: Remedies.Stamina);
        }

        var keeper = Keeper(rig.Enter());
        Assert.Equal(stamina >= 30, keeper.NeedsFor(new VitalsNeeds()));
        rig.Run(20, () => keeper.Step(rig.Now));
        Assert.Equal((drunk, stamina < 30 && held == 0 ? VitalsKeeperState.Resting : VitalsKeeperState.Ready), (rig.Used.Count, keeper.State));
        Assert.Equal(stamina < 30 && held == 0, rig.Lines(VitalsKeeper.LogCategory).Any(x => x.Contains("rest for stamina", StringComparison.Ordinal) && x.Contains("posture lie", StringComparison.Ordinal)));
    }

    /// <summary>No mana is asked of him, whatever the state after it asks.</summary>
    [Fact]
    public void A_need_of_mana_alone_is_met_at_once()
    {
        var keeper = Keeper(new FieldHealRig(60, 60, mode: CombatModes.NonCombat).Enter());
        Assert.True(keeper.NeedsFor(new VitalsNeeds(MinManaPercent: 90, NextCastMana: 400)));
    }
}
