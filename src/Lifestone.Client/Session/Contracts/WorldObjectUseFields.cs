namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// What retail's item-use rules read of an object's public description (docs/retail-ui.md section 23.16), in the contract layer so the retail UI never names the wire types: each field is the
/// CreateObject's value, 0 (or null for the plural name) when the description carries none. <see cref="Usable"/> 0 is "no Usable field", which retail reads as useable and untargeted.
/// </summary>
/// <param name="Name">The raw name.</param>
/// <param name="PluralName">The plural name, or null.</param>
/// <param name="StackSize">The stack size (1 when the description has none).</param>
/// <param name="WeenieClassId">The weenie class id.</param>
/// <param name="ItemType">The ItemType.</param>
/// <param name="Description">The ObjectDescriptionFlags.</param>
/// <param name="Usable">The ItemUseable word (header bit 0x10).</param>
/// <param name="TargetType">The target ItemType mask (header bit 0x80000).</param>
/// <param name="UiEffects">The UiEffects word (kept current by the reducer's 0x02CE mirror).</param>
/// <param name="ContainerId">The container the description names.</param>
/// <param name="WielderId">The wielder the description names.</param>
/// <param name="Location">The worn or wielded location the description names.</param>
/// <param name="ValidLocations">The valid locations.</param>
/// <param name="CombatUse">The combat use.</param>
/// <param name="ItemsCapacity">The items capacity.</param>
/// <param name="ContainersCapacity">The containers capacity.</param>
/// <param name="PetOwner">The pet owner.</param>
/// <param name="MaterialType">The material.</param>
public readonly record struct WorldObjectUseFields(
    string Name,
    string? PluralName,
    int StackSize,
    uint WeenieClassId,
    uint ItemType,
    uint Description,
    uint Usable,
    uint TargetType,
    uint UiEffects,
    uint ContainerId,
    uint WielderId,
    uint Location,
    uint ValidLocations,
    int CombatUse,
    int ItemsCapacity,
    int ContainersCapacity,
    uint PetOwner,
    uint MaterialType);

/// <summary>Reads <see cref="WorldObjectUseFields"/> from a <see cref="WorldObject"/>.</summary>
public static class WorldObjectUse
{
    /// <summary>The use fields of <paramref name="obj"/>'s description.</summary>
    public static WorldObjectUseFields UseFields(this WorldObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        var w = obj.Weenie;
        return new WorldObjectUseFields(
            w.Name, w.PluralName, w.StackSize ?? 1, w.WeenieClassId, w.ItemType, w.ObjectDescriptionFlags, w.Usable ?? 0, w.TargetType ?? 0, w.UiEffects ?? 0, w.ContainerId ?? 0, w.WielderId ?? 0,
            w.CurrentlyWieldedLocation ?? 0, w.ValidLocations ?? 0, w.CombatUse ?? 0, w.ItemsCapacity ?? 0, w.ContainersCapacity ?? 0, w.PetOwnerId ?? 0, w.MaterialType ?? 0);
    }
}
