using System.Globalization;

namespace Lifestone.Client.RetailUi.Core;

/// <summary>
/// The facts about one object that retail's item-use rules read (<c>ACCWeenieObject</c>'s public description, <c>PublicWeenieDesc</c>), gathered from the session by <c>GameItemUse</c> so
/// <see cref="ItemUseRules"/> stays pure. <see cref="Usable"/> is 0 when the description carries no Usable field: <c>PublicWeenieDesc</c>'s reset sets <c>_useability</c> to 0, so such an object is useable
/// and untargeted in retail (ACE's <c>Usable.No</c> is 1, a different thing).
/// </summary>
/// <param name="Guid">The object's id.</param>
/// <param name="Name">The description's raw name (<c>_name</c>).</param>
/// <param name="PluralName">The description's plural name, or null.</param>
/// <param name="StackSize">The stack size (0 or 1: one).</param>
/// <param name="ItemType">The ItemType (<c>_type</c>).</param>
/// <param name="Description">The ObjectDescriptionFlags (<c>_bitfield</c>).</param>
/// <param name="Usable">The ItemUseable word (<c>_useability</c>).</param>
/// <param name="TargetType">The target ItemType mask (<c>_targetType</c>).</param>
/// <param name="UiEffects">The UiEffects word (<c>_effects</c>).</param>
/// <param name="ContainerId">The container (<c>_containerID</c>), 0 for none.</param>
/// <param name="WielderId">The wielder (<c>_wielderID</c>), 0 for none.</param>
/// <param name="Location">The worn or wielded location (<c>_location</c>), 0 when not worn.</param>
/// <param name="ValidLocations">The valid locations (<c>_valid_locations</c>).</param>
/// <param name="CombatUse">The combat use (<c>_combatUse</c>), 0 for none.</param>
/// <param name="ItemsCapacity">The items capacity (<c>_itemsCapacity</c>).</param>
/// <param name="ContainersCapacity">The containers capacity (<c>_containersCapacity</c>).</param>
/// <param name="PetOwner">The pet owner (<c>_petOwner</c>), 0 for none.</param>
/// <param name="MaterialType">The material (<c>_material_type</c>), 0 for none.</param>
/// <param name="OwnedByPlayer"><c>ACCWeenieObject::IsOwnedByPlayer</c> (11.6096 0x0058DF90): the object is the player, held in a pack or worn.</param>
/// <param name="IsComponentPack"><c>ACCWeenieObject::IsComponentPack</c> (11.6096 0x00589230): its weenie class is in the dat's component-pack map.</param>
public readonly record struct UseObjectFacts(
    uint Guid,
    string Name,
    string? PluralName,
    int StackSize,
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
    uint MaterialType,
    bool OwnedByPlayer,
    bool IsComponentPack);

/// <summary>
/// Retail's rules for using an object and one object on another, re-expressed from the 11.4186 bodies (addresses 11.6096; docs/retail-ui.md, "Using one item on another"): <c>ItemUses</c> (0x004FD860 to
/// 0x004FD8F0), <c>ItemHolder::DetermineUseResult</c> (0x00589290), <c>ItemHolder::TargetCompatibleWithObject</c> (0x00588350), <c>ClientCombatSystem::ObjectIsAttackable</c> (0x0056B340),
/// <c>ACCWeenieObject::IsContainer</c> (0x004A48A0) and the pointer choice of <c>ClientUISystem::UpdateCursorState</c> (0x005653D0).
/// Pure: no session, no UI.
/// </summary>
/// <remarks>The bit values are ACE's enums (ACE.Entity/Enum: Usable, ItemType, ObjectDescriptionFlag, EquipMask), which agree with the tests the bodies make.</remarks>
public static class ItemUseRules
{
    // ACE Usable (the ItemUseable word): the source's bits in the low word, the target's in the high word.
    /// <summary><c>Usable.No</c>: the object cannot be used.</summary>
    public const uint UsableNo = 0x1;

    /// <summary><c>Usable.Self</c>.</summary>
    public const uint UsableSelf = 0x2;

    /// <summary><c>Usable.Wielded</c>.</summary>
    public const uint UsableWielded = 0x4;

    /// <summary><c>Usable.Contained</c>.</summary>
    public const uint UsableContained = 0x8;

    // ACE ObjectDescriptionFlag.
    /// <summary>Stuck.</summary>
    public const uint DescStuck = 0x4;

    /// <summary>Player (<c>ACCWeenieObject::IsPlayer</c> 0x0058D6C0 tests it).</summary>
    public const uint DescPlayer = 0x8;

    /// <summary>Attackable.</summary>
    public const uint DescAttackable = 0x10;

    /// <summary>PlayerKiller.</summary>
    public const uint DescPlayerKiller = 0x20;

    /// <summary>HiddenAdmin: an admin's "+" name prefix is not shown.</summary>
    public const uint DescHiddenAdmin = 0x40;

    /// <summary>UiHidden: never the found object (<c>RecvNotice_SmartBoxObjectFound</c>).</summary>
    public const uint DescUiHidden = 0x80;

    /// <summary>PkSwitch (the player-killer altar).</summary>
    public const uint DescPkSwitch = 0x400;

    /// <summary>NpkSwitch (the non-player-killer altar).</summary>
    public const uint DescNpkSwitch = 0x800;

    /// <summary>Door.</summary>
    public const uint DescDoor = 0x1000;

    /// <summary>FreePkStatus.</summary>
    public const uint DescFreePk = 0x200000;

    /// <summary>RequiresPackSlot (a container; <c>IsContainer</c>'s bit).</summary>
    public const uint DescRequiresPackSlot = 0x00800000;

    /// <summary>Retained.</summary>
    public const uint DescRetained = 0x01000000;

    /// <summary>PkLiteStatus.</summary>
    public const uint DescPkLite = 0x02000000;

    /// <summary>VolatileRare.</summary>
    public const uint DescVolatileRare = 0x10000000;

    /// <summary>WieldOnUse.</summary>
    public const uint DescWieldOnUse = 0x20000000;

    /// <summary>WieldLeft.</summary>
    public const uint DescWieldLeft = 0x40000000;

    // ACE ItemType.
    /// <summary>Creature (<c>ACCWeenieObject::IsCreature</c> 0x0058D220).</summary>
    public const uint TypeCreature = 0x10;

    /// <summary>Container.</summary>
    public const uint TypeContainer = 0x200;

    /// <summary>Caster.</summary>
    public const uint TypeCaster = 0x8000;

    /// <summary>ManaStone.</summary>
    public const uint TypeManaStone = 0x80000;

    /// <summary>TinkeringTool (an Ust).</summary>
    public const uint TypeTinkeringTool = 0x20000000;

    /// <summary>TinkeringMaterial (a salvage bag).</summary>
    public const uint TypeTinkeringMaterial = 0x40000000;

    /// <summary>Gameboard.</summary>
    public const uint TypeGameboard = 0x80000000;

    /// <summary>UiEffects Magical: ACE marks a charged mana stone with it (<c>ManaStone.SetUiEffect</c>, WorldObjects/ManaStone.cs 53-57).</summary>
    public const uint UiEffectsMagical = 0x1;

    // DetermineUseResult's valid-location groups (EquipMask): the six armour slots, the nine clothing slots and the cloak, the jewellery, trinket, cloak and sigil slots.
    /// <summary>The armour slots (EquipMask 0x00007E00).</summary>
    public const uint ArmourLocations = 0x00007E00;

    /// <summary>The clothing slots and the cloak (0x080001FF).</summary>
    public const uint ClothingLocations = 0x080001FF;

    /// <summary>Neck, wrists, fingers, trinket, cloak and the three sigil (Aetheria) slots (0x7C0F8000).</summary>
    public const uint JewelleryLocations = 0x7C0F8000;

    /// <summary>Combat mode: non-combat (ACE CombatMode.NonCombat).</summary>
    public const int CombatNonCombat = 1;

    // UpdateCursorState's UICURSOR enums (group 6).
    /// <summary>The default pointer.</summary>
    public const uint CursorDefault = 1;

    /// <summary>The default pointer over an object.</summary>
    public const uint CursorDefaultOver = 2;

    /// <summary>The busy pointer.</summary>
    public const uint CursorBusy = 14;

    /// <summary>The busy pointer over an object.</summary>
    public const uint CursorBusyOver = 15;

    /// <summary>The use-target pointer over no object.</summary>
    public const uint CursorUseTarget = 39;

    /// <summary>The use-target pointer over a compatible object.</summary>
    public const uint CursorUseTargetCompatible = 40;

    /// <summary>The use-target pointer over an incompatible object.</summary>
    public const uint CursorUseTargetIncompatible = 41;

    /// <summary>What <c>DetermineUseResult</c> answers (<c>UsingItem</c> acts on it).</summary>
    public enum UseResult
    {
        /// <summary>Nothing to do.</summary>
        None = 0,

        /// <summary>Useable.</summary>
        Useable = 1,

        /// <summary>Put it in the pack (<c>CPlayerSystem::PlaceInBackpack</c> 0x0055E5E0).</summary>
        PlaceInPack = 2,

        /// <summary>Wield it in the right hand (<c>AutoWield</c> 0x005617D0).</summary>
        Wield = 3,

        /// <summary>Wear or wield it where it goes (<c>AutoSort</c> 0x00561710).</summary>
        AutoSort = 4,

        /// <summary>Another player: open trade negotiations.</summary>
        OpenTrade = 5,

        /// <summary>An owned Ust: open the salvage panel (<c>CM_Inventory::SendNotice_OpenSalvagePanel</c>).</summary>
        OpenSalvage = 6,

        /// <summary>A game board not owned: begin a game (<c>CM_Game::SendNotice_BeginGame</c>).</summary>
        BeginGame = 7,

        /// <summary>Wield it in the left hand; <c>UseObject</c> does not short-circuit it.</summary>
        WieldLeft = 8,
    }

    /// <summary><c>ItemUses::IsUseable</c>: the No bit is clear.</summary>
    public static bool IsUseable(uint usable) => (usable & UsableNo) == 0;

    /// <summary><c>ItemUses::GetLeastLimitedSourceUse</c>: the first of Remote 0x20, Viewed 0x10, Contained 0x08, Wielded 0x04 set in the low word, else the Self bit.</summary>
    public static uint LeastLimitedSourceUse(uint usable) => LeastLimited(usable & 0xFFFF);

    /// <summary><c>ItemUses::IsUseable_Targeted</c> (0x004FD8B0): any bit of the high word.</summary>
    public static bool IsTargeted(uint usable) => (usable & 0xFFFF0000) != 0;

    /// <summary><c>ItemUses::IsUseable_SelfTarget</c>: the high word's Self bit (0x20000).</summary>
    public static bool SelfTargetAllowed(uint usable) => (usable & (UsableSelf << 16)) != 0;

    /// <summary><c>ItemUses::GetLeastLimitedTargetUse</c>: the source rule on the high word.</summary>
    public static uint LeastLimitedTargetUse(uint usable) => LeastLimited(usable >> 16);

    /// <summary><c>ACCWeenieObject::IsContainer</c> (0x004A48A0): RequiresPackSlot, or an items or a containers capacity.</summary>
    public static bool IsContainer(in UseObjectFacts o) => (o.Description & DescRequiresPackSlot) != 0 || o.ItemsCapacity != 0 || o.ContainersCapacity != 0;

    /// <summary><c>ACCWeenieObject::IsPlayer</c> (0x0058D6C0): the description's Player bit.</summary>
    public static bool IsPlayer(in UseObjectFacts o) => (o.Description & DescPlayer) != 0;

    /// <summary><c>ACCWeenieObject::IsCreature</c> (0x0058D220): ItemType Creature.</summary>
    public static bool IsCreature(in UseObjectFacts o) => (o.ItemType & TypeCreature) != 0;

    /// <summary>
    /// <c>ItemHolder::DetermineUseResult</c> (0x00589290): what using <paramref name="o"/> means before any use rule. <paramref name="player"/> is the player's id, <paramref name="groundObject"/> the open ground
    /// container (0 for none).
    /// </summary>
    public static UseResult DetermineUseResult(in UseObjectFacts o, uint player, uint groundObject)
    {
        // Clause 1: a loose object (no container, not stuck, not wielded by another, not a container) goes in the pack.
        var inSomething = (o.ContainerId != 0 || (o.Description & DescStuck) != 0) && (groundObject == 0 || o.ContainerId != groundObject);
        var wieldedByAnother = o.WielderId != 0 && o.WielderId != player;
        var container = IsContainer(o) && !o.IsComponentPack;
        if (!inSomething && !wieldedByAnother && !container)
        {
            return UseResult.PlaceInPack;
        }

        if (o.OwnedByPlayer)
        {
            if ((o.CombatUse != 0 || (o.ItemType & TypeCaster) != 0 || (o.Description & DescWieldOnUse) != 0) && o.WielderId != player)
            {
                return (o.Description & DescWieldLeft) != 0 ? UseResult.WieldLeft : UseResult.Wield;
            }

            if (MissingFrom(o.ValidLocations, o.Location, ArmourLocations) || MissingFrom(o.ValidLocations, o.Location, ClothingLocations) || MissingFrom(o.ValidLocations, o.Location, JewelleryLocations))
            {
                return UseResult.AutoSort;
            }

            if ((o.ItemType & TypeTinkeringTool) != 0)
            {
                return UseResult.OpenSalvage;
            }
        }
        else if ((o.ItemType & TypeGameboard) != 0)
        {
            return UseResult.BeginGame;
        }

        if (IsUseable(o.Usable))
        {
            return UseResult.Useable;
        }

        return IsPlayer(o) && o.Guid != player ? UseResult.OpenTrade : UseResult.None;
    }

    /// <summary>
    /// <c>ClientCombatSystem::ObjectIsAttackable</c> (0x0056B340): the player (or no object) yes; not a creature no; FreePkStatus on either yes; another player only when both are PK or both PK-lite; else
    /// a creature with no pet owner and the Attackable bit.
    /// </summary>
    public static bool IsAttackable(in UseObjectFacts o, in UseObjectFacts player)
    {
        if (o.Guid == 0 || o.Guid == player.Guid)
        {
            return true;
        }

        if (!IsCreature(o))
        {
            return false;
        }

        if ((o.Description & DescFreePk) != 0 || (player.Description & DescFreePk) != 0)
        {
            return true;
        }

        if (IsPlayer(o))
        {
            return ((o.Description & DescPlayerKiller) != 0 && (player.Description & DescPlayerKiller) != 0)
                || ((o.Description & DescPkLite) != 0 && (player.Description & DescPkLite) != 0);
        }

        return o.PetOwner == 0 && (o.Description & DescAttackable) != 0;
    }

    /// <summary>
    /// <c>ItemHolder::TargetCompatibleWithObject</c> (0x00588350): whether <paramref name="tool"/> may be used on <paramref name="target"/>. A refusal sets <paramref name="refusal"/> to retail's spew-box
    /// line (text type 0x1A); with <paramref name="showUse"/> and a yes, <paramref name="useLine"/> is the "Using the ..." line. <paramref name="targetInTrade"/> is the trade window's state (S14).
    /// </summary>
    public static bool Compatible(in UseObjectFacts tool, in UseObjectFacts target, uint player, bool targetInTrade, bool showUse, Func<uint, string?>? materialName, out string? refusal, out string? useLine)
    {
        refusal = null;
        useLine = null;
        if (tool.Guid == 0 || target.Guid == 0)
        {
            return false;
        }

        if (!tool.OwnedByPlayer)
        {
            var source = LeastLimitedSourceUse(tool.Usable);
            if ((source & UsableContained) != 0)
            {
                refusal = Format("You must own the {0} to use it", ObjectName(tool, materialName));
                return false;
            }

            if ((source & UsableWielded) != 0)
            {
                refusal = Format("You must wield the {0} to use it", ObjectName(tool, materialName));
                return false;
            }
        }

        if (targetInTrade)
        {
            refusal = Format("You can't use the {0} on an item you are trading", ObjectName(tool, materialName));
            return false;
        }

        if (!target.OwnedByPlayer)
        {
            var use = LeastLimitedTargetUse(tool.Usable);
            if ((use & UsableContained) != 0)
            {
                if (target.Guid != player || !SelfTargetAllowed(tool.Usable))
                {
                    refusal = Format("You can't use the {0} on what you don't own", ObjectName(tool, materialName));
                    return false;
                }
            }
            else if ((use & UsableWielded) != 0)
            {
                refusal = Format("You can't use the {0} on what you aren't wielding", ObjectName(tool, materialName));
                return false;
            }
        }

        if (target.Guid == player && !SelfTargetAllowed(tool.Usable))
        {
            refusal = Format("Cannot use the {0} on yourself", ObjectName(tool, materialName));
            return false;
        }

        if ((tool.TargetType & target.ItemType) == 0)
        {
            refusal = Format("Cannot use the {0} with the {1}", ObjectName(tool, materialName), ObjectName(target, materialName));
            return false;
        }

        if (showUse)
        {
            useLine = "Using the " + ObjectName(tool, materialName) + (IsPlayer(target) ? " on " : " with the ") + ObjectName(target, materialName);
        }

        return true;
    }

    /// <summary>The appropriate name of <paramref name="o"/> (<see cref="RetailObjectName"/>, <c>ACCWeenieObject::GetObjectName</c> 0x0058F510); <paramref name="materialName"/> null leaves the material out.</summary>
    public static string ObjectName(in UseObjectFacts o, Func<uint, string?>? materialName) =>
        RetailObjectName.Build(o.Name, o.PluralName, o.StackSize, o.MaterialType, o.Description, RetailNameType.Appropriate, materialName);

    /// <summary>
    /// <c>ClientUISystem::UpdateCursorState</c> (0x005653D0)'s choice: the UICURSOR enum and hot spot for the busy count, the target mode, the combat mode and whether the pointer is over an object
    /// (<paramref name="compatible"/>: <c>IsTargetCompatibleWithTargetingObject</c> on that object, for the use-target mode).
    /// </summary>
    public static (uint Enum, int HotX, int HotY) ChooseCursor(bool busy, UiTargetModeKind mode, int combatMode, bool over, bool compatible)
    {
        if (busy)
        {
            return (over ? CursorBusyOver : CursorBusy, 0, 0);
        }

        return mode switch
        {
            UiTargetModeKind.Use => (over ? 13u : 12u, 14, 14),
            UiTargetModeKind.Examine => (over ? 11u : 10u, 0, 0),
            UiTargetModeKind.UseTarget => (!over ? CursorUseTarget : compatible ? CursorUseTargetCompatible : CursorUseTargetIncompatible, 14, 14),
            _ => combatMode switch
            {
                2 or 4 => (over ? 4u : 3u, 0, 0), // melee, missile
                8 => (over ? 6u : 5u, 0, 0), // magic
                _ => (over ? CursorDefaultOver : CursorDefault, 0, 0),
            },
        };
    }

    /// <summary>"Choose a target for the %s" (<c>ItemHolder::UseObject</c>).</summary>
    public static string ChooseTargetLine(string toolName) => "Choose a target for the " + toolName;

    /// <summary>The empty mana stone's confirmation (<c>ClientUISystem::TargetedUsageConfirmation_ManaStone</c> 0x00566EE0): the target's raw name.</summary>
    public static string ManaStoneConfirmation(string targetRawName) =>
        "\nAre you sure you want to attempt to destroy your " + targetRawName + " and drain its mana into this stone?";

    /// <summary>The salvage confirmation (<c>ClientUISystem::TargetedUsageConfirmation_Salvage</c> 0x00567790): the tool's raw name without " (100)", the target's raw name twice.</summary>
    public static string SalvageConfirmation(string toolRawName, string targetRawName) =>
        "\nAre you sure you want to apply the " + toolRawName.Replace(" (100)", string.Empty, StringComparison.Ordinal) + " to the " + targetRawName + "? The " + targetRawName + " may be destroyed.";

    /// <summary>The PK altar's confirmation (<c>ClientUISystem::UsageConfirmation_PKAltar</c> 0x005671C0).</summary>
    public const string PkAltarConfirmation = "Using this altar will make you a player killer, able to attack or be attacked by other player killers. Are you sure you want to do this?";

    /// <summary>The NPK altar's confirmation (<c>ClientUISystem::UsageConfirmation_NPKAltar</c> 0x005673B0).</summary>
    public const string NpkAltarConfirmation = "Using this altar will make you a non-player killer, unable to attack or be attacked by other player killers. Are you sure you want to do this?";

    /// <summary>The volatile rare's confirmation (<c>ClientUISystem::UsageConfirmation_VolatileRare</c> 0x005675A0).</summary>
    public const string VolatileRareConfirmation = "Are you sure you want to use this rare item?";

    /// <summary>The Retained stone line (<c>ItemHolder::TargetAcquired</c>, a chat line of type 0).</summary>
    public const string RetainedLine = "You cannot drain the mana of this item because it is \"Retained\".\n";

    internal static string Format(string format, params object[] args) => string.Format(CultureInfo.InvariantCulture, format, args);

    private static bool MissingFrom(uint valid, uint location, uint group) => (valid & group) != 0 && (location & group) == 0;

    private static uint LeastLimited(uint word)
    {
        if ((word & 0x20) != 0)
        {
            return 0x20;
        }

        if ((word & 0x10) != 0)
        {
            return 0x10;
        }

        if ((word & 0x08) != 0)
        {
            return 0x08;
        }

        return (word & 0x04) != 0 ? 0x04 : word & UsableSelf;
    }
}
