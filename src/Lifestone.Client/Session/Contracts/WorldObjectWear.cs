namespace Lifestone.Client.Session.Contracts;

/// <summary>What retail's item name is made from (retail-gap slice S16, <c>ACCWeenieObject::GetObjectName</c> 11.6096 0x0058F510): the description's name, plural, material, flags and stack size, as plain values the retail UI may take.</summary>
/// <param name="Name">The description's name.</param>
/// <param name="PluralName">The description's plural name, or null when it sent none.</param>
/// <param name="MaterialType">The description's material type (ACE <c>MaterialType</c>), or 0 when it sent none.</param>
/// <param name="DescriptionFlags">The description's object flags (ACE <c>ObjectDescriptionFlag</c>).</param>
/// <param name="StackSize">The stack size, or 1 for an object that does not stack (the plural test of NAME_APPROPRIATE).</param>
public readonly record struct ItemNameFields(string Name, string? PluralName, uint MaterialType, uint DescriptionFlags, int StackSize = 1);

/// <summary>What retail's wear legality reads of an item (retail-gap slice S16, <c>CPlayerSystem::AutoWearIsLegal</c> 0x0055FCB0): its valid locations and clothing priority.</summary>
/// <param name="ValidLocations">The description's valid locations, or 0.</param>
/// <param name="Priority">The description's clothing priority, or 0 when it sent none.</param>
public readonly record struct ItemWearFields(uint ValidLocations, uint Priority);

/// <summary>The name and wear fields of a <see cref="WorldObject"/> (additive; <see cref="WorldObject"/> itself is unchanged).</summary>
public static class WorldObjectWear
{
    /// <summary>The name fields of <paramref name="obj"/>'s description.</summary>
    public static ItemNameFields NameFields(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var weenie = obj.Weenie;
        return new ItemNameFields(weenie.Name, weenie.PluralName, weenie.MaterialType ?? 0, weenie.ObjectDescriptionFlags, weenie.StackSize ?? 1);
    }

    /// <summary>The wear fields of <paramref name="obj"/>'s description.</summary>
    public static ItemWearFields WearFields(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        return new ItemWearFields(obj.Weenie.ValidLocations ?? 0, obj.Weenie.Priority ?? 0);
    }
}
