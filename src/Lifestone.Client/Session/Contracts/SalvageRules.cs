namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The salvage window's client rules (docs/retail-ui.md section 23.20), re-expressed from retail's <c>gmSalvageUI</c>,
/// <c>TinkeringSystem</c>, <c>PlayerModule</c> and <c>ItemHolder</c> (addresses 11.6096). Engine-agnostic and allocation-free.
/// </summary>
public static class SalvageRules
{
    /// <summary>The ItemType bit of a salvage tool (ACE <c>ItemType.TinkeringTool</c>): <c>ItemHolder::DetermineUseResult</c> (0x00589290) answers 6 for it.</summary>
    public const uint TinkeringToolType = 0x20000000;

    /// <summary>The ItemType bit of a salvage bag (ACE <c>ItemType.TinkeringMaterial</c>).</summary>
    public const uint TinkeringMaterialType = 0x40000000;

    /// <summary>The description bit an item that may not be salvaged carries (ACE <c>ObjectDescriptionFlag.Retained</c>; <c>gmSalvageUI::IsItemSuitable</c> 0x004CBC30 tests it).</summary>
    public const uint RetainedFlag = 0x01000000;

    /// <summary>The description bit of an item a use wields (ACE <c>ObjectDescriptionFlag.WieldOnUse</c>; read by <c>DetermineUseResult</c>).</summary>
    public const uint WieldOnUseFlag = 0x20000000;

    /// <summary>The description bit (ACE <c>ObjectDescriptionFlag.WieldLeft</c>) that makes <c>DetermineUseResult</c> answer 8 instead of 3 for a wield; 8 is outside the 2 to 7 that skip <c>UseObject</c>'s trade test.</summary>
    public const uint WieldLeftFlag = 0x40000000;

    /// <summary>The ItemType bit of a caster (ACE <c>ItemType.Caster</c>), which a use wields.</summary>
    public const uint CasterType = 0x8000;

    /// <summary>The SalvageMultiple bit of the second character option word (<c>PlayerModule::SalvageMultiple</c>, 0x005D4A50).</summary>
    public const uint SalvageMultipleBit = 0x80;

    /// <summary>The Structure an item must stay below to be salvaged (the literal 0x64 in <c>gmSalvageUI::IsItemSuitable</c>; a salvage bag's Structure is its units, and the bags' MaxStructure is 100).</summary>
    public const int StructureLimit = 100;

    /// <summary>The use result <c>DetermineUseResult</c> gives a salvage tool: <c>CPlayerSystem::UsingItem</c> (0x00563D10) opens the salvage window for it.</summary>
    public const int SalvageToolUseResult = 6;

    /// <summary>
    /// <c>TinkeringSystem::IsValidMaterialType</c> (0x005CA650): 1, 2, 4 to 8, 0x0A to 0x37, 0x39 to 0x40, 0x42 to 0x47 and 0x49 to 0x4D. Left out are 0, the
    /// five category values ACE names Cloth (3), Gem (9), Metal (0x38), Stone (0x41) and Wood (0x48), and everything from 0x4E.
    /// </summary>
    public static bool IsValidMaterialType(uint material) => material switch
    {
        1 or 2 => true,
        >= 4 and <= 8 => true,
        >= 0x0A and <= 0x37 => true,
        >= 0x39 and <= 0x40 => true,
        >= 0x42 and <= 0x47 => true,
        >= 0x49 and <= 0x4D => true,
        _ => false,
    };

    /// <summary>The MaterialType of <paramref name="item"/>'s description, 0 for none (what the window keeps as its material).</summary>
    public static uint MaterialOf(WorldObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Weenie.MaterialType ?? 0;
    }

    /// <summary><c>PlayerModule::SalvageMultiple</c> (0x005D4A50): bit 0x80 of the second character option word.</summary>
    public static bool SalvageMultiple(PlayerQualities qualities)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        return (qualities.CharacterOptions2 & SalvageMultipleBit) != 0;
    }

    /// <summary>
    /// <c>gmSalvageUI::IsItemSuitable</c> (0x004CBC30): the material is valid, the Structure is below 100, SalvageMultiple is on or the window has no
    /// material yet or the item's material is the window's, and the item is not retained.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <param name="windowMaterial">The window's material (0: none yet).</param>
    /// <param name="salvageMultiple">The SalvageMultiple option.</param>
    public static bool IsSuitable(WorldObject item, uint windowMaterial, bool salvageMultiple)
    {
        ArgumentNullException.ThrowIfNull(item);
        var material = item.Weenie.MaterialType ?? 0;
        return IsValidMaterialType(material)
            && (item.Weenie.Structure ?? 0) < StructureLimit
            && (salvageMultiple || windowMaterial == 0 || material == windowMaterial)
            && (item.DescriptionFlags & RetainedFlag) == 0;
    }

    /// <summary>
    /// True when a use of <paramref name="guid"/> is <c>ItemHolder::DetermineUseResult</c>'s 6 (a salvage tool): <see cref="HeldUseResult"/> is
    /// <see cref="SalvageToolUseResult"/>.
    /// </summary>
    public static bool IsSalvageToolUse(GameState state, uint guid) => HeldUseResult(state, guid) == SalvageToolUseResult;

    /// <summary>
    /// The share of <c>ItemHolder::DetermineUseResult</c> (0x00589290) for an object the player holds, in retail's order: 3 when a use wields it
    /// (CombatUse, a caster or WieldOnUse, and not wielded yet; 8 instead for a WieldLeft item), 4 when a use wears it (wearable at a slot it is not at),
    /// 6 for a salvage tool, else 1 (retail's 0, 1 or 5, which <c>ItemHolder::UseObject</c> 0x005898B0 treats alike for the trade lock). 0 when the player
    /// does not hold it.
    /// </summary>
    public static int HeldUseResult(GameState state, uint guid)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (guid == 0 || !state.Objects.TryGet(guid, out var item))
        {
            return 0;
        }

        var place = state.Self.Inventory.Find(guid);
        if (!place.Held)
        {
            return 0;
        }

        var wielded = place.Kind == InventoryPlaceKind.Equipped;
        if (!wielded && (item.CombatUse is { } use && use != 0 || (item.ItemType & CasterType) != 0 || (item.DescriptionFlags & WieldOnUseFlag) != 0))
        {
            return (item.DescriptionFlags & WieldLeftFlag) != 0 ? 8 : 3;
        }

        var valid = item.Weenie.ValidLocations ?? 0;
        var at = wielded ? place.Location : 0;
        if (WearableElsewhere(valid, at, 0x7E00) || WearableElsewhere(valid, at, 0x080001FF) || WearableElsewhere(valid, at, 0x7C0F8000))
        {
            return 4;
        }

        return (item.ItemType & TinkeringToolType) != 0 ? SalvageToolUseResult : 1;
    }

    /// <summary>
    /// True when <c>ItemHolder::UseObject</c> (0x005898B0) skips its trade-state test for a use of <paramref name="guid"/>: <c>DetermineUseResult</c>
    /// answers 2 to 7 (a wield, a wear, the salvage tool), so a listed weapon is still wielded.
    /// </summary>
    public static bool UseSkipsTradeTest(GameState state, uint guid) => HeldUseResult(state, guid) is >= 2 and <= 7;

    /// <summary>The ids of the items in <paramref name="container"/>, in the container's order (retail's <c>ACCWeenieObject::GetContainedItemsList</c>, 0x0058CD20, for a container the player holds).</summary>
    public static IReadOnlyList<InventoryEntry> ContainedItems(GameState state, uint container)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Self.Inventory.ItemsIn(container);
    }

    private static bool WearableElsewhere(uint valid, uint at, uint mask) => (valid & mask) != 0 && (at & mask) == 0;
}
