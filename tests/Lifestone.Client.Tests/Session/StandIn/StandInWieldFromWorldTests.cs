using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// Retail-gap S10's stand-in answers (offline play checks): a GetAndWieldItem of an open chest's item is picked up and wielded as ACE's world branch does (Player_Inventory.cs 1568-1645 @95ef426d), refused outside peace with
/// "Cannot pick that up and wield it while not at peace!", and a StackableSplitToContainer of the chest's stack splits a part into the pack after the pick-up's chain (2243-2438).
/// </summary>
public sealed class StandInWieldFromWorldTests
{
    private const uint Chest = 0x80000B31;

    private static StandInAttackRig Opened()
    {
        var rig = new StandInAttackRig();
        Assert.NotNull(rig.Server.PlaceChest(Chest, new Vector3(0f, 2f, 0f), ("Smock", StandInWorld.SmockWcid, 1), ("Pyreal", StandInItemKind.PyrealWcid, 5)));
        rig.Run(0.5);
        var open = rig.Cast.Session.Actions.OpenContainer(Chest, ActionSource.Host);
        rig.Run(2.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, open.Outcome!.Value.Kind);
        return rig;
    }

    [Fact]
    public void A_chest_item_is_picked_up_and_wielded_and_leaves_the_chest()
    {
        using var rig = Opened();
        var session = rig.Cast.Session;
        var smock = rig.World.ContentsOf(Chest)[0];
        Assert.Equal((uint)EquipMask.ChestWear, session.State.Objects.TryGet(smock, out var o) ? o.ItemFields().ValidLocations : 0); // the stand-in's placeholder wear location
        var wield = session.Actions.Wield(smock, EquipMask.ChestWear, ActionSource.Ui);
        rig.Run(4.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, wield.Outcome!.Value.Kind);
        Assert.True(session.State.Self.Inventory.TryGetEquipped(smock, out _));
        Assert.DoesNotContain(smock, rig.World.ContentsOf(Chest));
        Assert.DoesNotContain(session.State.Containers.Viewed!.Entries, e => e.Guid == smock);
    }

    [Fact]
    public void Outside_peace_the_wield_from_the_chest_is_refused_with_aces_line()
    {
        using var rig = Opened();
        var session = rig.Cast.Session;
        var mode = session.Actions.SetCombatMode(CombatMode.Melee, ActionSource.Host);
        rig.Run(2.0);
        Assert.True(mode.IsCompleted);
        var smock = rig.World.ContentsOf(Chest)[0];
        var wield = session.Actions.Wield(smock, EquipMask.ChestWear, ActionSource.Ui);
        rig.Run(3.0);
        Assert.Equal(ActionOutcomeKind.ServerError, wield.Outcome!.Value.Kind);
        Assert.Contains("not at peace", wield.Outcome.Value.Detail ?? string.Empty, StringComparison.Ordinal);
        Assert.Contains(smock, rig.World.ContentsOf(Chest));
    }

    [Fact]
    public void A_part_of_the_chests_stack_splits_into_the_pack()
    {
        using var rig = Opened();
        var session = rig.Cast.Session;
        var pyreals = rig.World.ContentsOf(Chest)[1];
        var split = session.Actions.SplitToContainer(pyreals, 0, 0, 2, ActionSource.Ui);
        rig.Run(4.0);
        Assert.Equal(ActionOutcomeKind.Confirmed, split.Outcome!.Value.Kind);
        Assert.Equal(3, session.State.Objects.TryGet(pyreals, out var left) ? left.StackFields().Stack : 0);
        Assert.Contains(pyreals, rig.World.ContentsOf(Chest));
    }
}
