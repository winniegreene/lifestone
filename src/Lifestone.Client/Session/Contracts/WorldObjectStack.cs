namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The stack fields of a <see cref="WorldObject"/> for the retail UI's split and placement rules (retail-gap S10; additive: <see cref="WorldObjectIcon.ItemFields"/> is unchanged), read from its CreateObject as the reducer keeps it
/// (a 0197 rewrites the stack size in the object table).
/// </summary>
public static class WorldObjectStack
{
    /// <summary>The stack size (1 for none), the maximum stack size (1 for none: not stackable) and the weenie class of <paramref name="obj"/>.</summary>
    public static (int Stack, int MaxStack, uint WeenieClass) StackFields(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var weenie = obj.Weenie;
        return (weenie.StackSize ?? 1, weenie.MaxStackSize ?? 1, weenie.WeenieClassId);
    }

    /// <summary>The items and containers capacities of <paramref name="obj"/> as its CreateObject sent them (null: not sent).</summary>
    public static (int? Items, int? Containers) Capacities(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var weenie = obj.Weenie;
        return (weenie.ItemsCapacity, weenie.ContainersCapacity);
    }

    /// <summary>The hook fields of <paramref name="obj"/>'s CreateObject: its hook type, the item types it hooks and its house's owner (0 for any not sent; ACE sends the linked house's owner, <c>WorldObject_Networking.cs</c> 162-170).</summary>
    public static (uint HookType, uint HookItemTypes, uint HouseOwner) HookFields(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var weenie = obj.Weenie;
        return (weenie.HookType ?? 0, weenie.HookItemTypes ?? 0, weenie.HouseOwnerId ?? 0);
    }

    /// <summary>The location <paramref name="obj"/> is worn or wielded at as its description last gave it (CurrentlyWieldedLocation), 0 for none.</summary>
    public static uint WieldedLocationOf(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return obj.Weenie.CurrentlyWieldedLocation ?? 0;
    }

    /// <summary>The shared cooldown of <paramref name="obj"/>: its CooldownId (0 for none) and CooldownDuration in seconds (0 for none).</summary>
    public static (int Id, double Duration) SharedCooldownOf(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var weenie = obj.Weenie;
        return (weenie.CooldownId ?? 0, weenie.CooldownDuration ?? 0.0);
    }

    /// <summary>The material type of <paramref name="obj"/> (PropertyInt MaterialType, 0 for none).</summary>
    public static uint MaterialOf(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return obj.Weenie.MaterialType ?? 0;
    }
}
