using Lifestone.Client.RetailUi.Core;
using static Lifestone.Client.RetailUi.Core.ItemUseRules;

namespace Lifestone.Client.Tests.RetailUi.Core;

/// <summary>
/// Retail's item-use rules (<see cref="ItemUseRules"/>): <c>ItemUses</c>, <c>DetermineUseResult</c> 0x00589290, <c>TargetCompatibleWithObject</c> 0x00588350, <c>ObjectIsAttackable</c> 0x0056B340, <c>GetObjectName</c>
/// 0x0058F510 and <c>UpdateCursorState</c> 0x005653D0's table. The Usable and TargetType values are ACE's world weenies' (read-only SELECTs of 2026-11-22, the slice's notes): the Handy Healing Kit 628
/// 0x220008/0x10, the Key 291 and the lockpicks 513-515 0x200008/0x280, the mana stones 0xA0008/0x891F, the dye 7977 0x80008/0x400000, the salvage 20991 0x80008/0x6, the potion 377 0x8, satin 20992 0x1.
/// </summary>
public sealed class ItemUseRulesTests
{
    private const uint Player = 0x50000001, Pack = 0x40000010, Ground = 0x40000020, Chest = 0x80000A01;
    private const uint Kit = 0x220008, KitTarget = 0x10, Key = 0x200008, KeyTarget = 0x280, Stone = 0xA0008, StoneTarget = 0x891F, Salvage = 0x80008, Potion = 0x8, Satin = 0x1;

    private static UseObjectFacts Item(string name, uint usable = 0, uint target = 0, uint itemType = 0x80, bool owned = true, uint guid = 0x80000101, uint container = Player, uint description = 0) =>
        new(guid, name, null, 1, itemType, description, usable, target, 0, container, 0, 0, 0, 0, 0, 0, 0, 0, owned, false);

    private static UseObjectFacts Me => new(Player, "Winnie", null, 1, TypeCreature, DescPlayer | DescStuck | DescAttackable, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, true, false);

    [Fact]
    public void ItemUses_reads_ACEs_words_as_retail_does()
    {
        Assert.True(IsUseable(Kit));
        Assert.True(IsTargeted(Kit));
        Assert.True(SelfTargetAllowed(Kit));
        Assert.Equal(UsableContained, LeastLimitedSourceUse(Kit));
        Assert.Equal(0x20u, LeastLimitedTargetUse(Kit)); // remote or self: remote is the least limited

        Assert.True(IsTargeted(Key));
        Assert.False(SelfTargetAllowed(Key));
        Assert.Equal(0x20u, LeastLimitedTargetUse(Key));
        Assert.True(SelfTargetAllowed(Stone));
        Assert.Equal(UsableContained, LeastLimitedTargetUse(Stone));
        Assert.Equal(UsableContained, LeastLimitedTargetUse(Salvage));
        Assert.False(IsTargeted(Potion));
        Assert.True(IsUseable(Potion));
        Assert.False(IsUseable(Satin));
        Assert.True(IsUseable(0)); // no Usable field: useable and untargeted (PublicWeenieDesc's reset)
        Assert.False(IsTargeted(0));
    }

    [Fact]
    public void A_kit_on_yourself_and_a_key_on_a_chest_are_compatible_with_retails_use_lines()
    {
        var kit = Item("Handy Healing Kit", Kit, KitTarget);
        Assert.True(Compatible(kit, Me, Player, false, true, null, out var refusal, out var line));
        Assert.Null(refusal);
        Assert.Equal("Using the Handy Healing Kit on Winnie", line);

        var key = Item("Key", Key, KeyTarget, itemType: 0x4000);
        var chest = Item("Chest", itemType: TypeContainer, owned: false, guid: Chest, container: 0, description: DescStuck);
        Assert.True(Compatible(key, chest, Player, false, true, null, out _, out line));
        Assert.Equal("Using the Key with the Chest", line);
        Assert.True(Compatible(key, chest, Player, false, false, null, out _, out line));
        Assert.Null(line); // quiet about the use without showUse
    }

    [Fact]
    public void The_client_refuses_with_retails_lines()
    {
        var key = Item("Key", Key, KeyTarget, itemType: 0x4000);
        Assert.False(Compatible(key, Me, Player, false, true, null, out var refusal, out _));
        Assert.Equal("Cannot use the Key on yourself", refusal);

        Assert.False(Compatible(key, key with { Guid = 0x80000102 }, Player, false, true, null, out refusal, out _));
        Assert.Equal("Cannot use the Key with the Key", refusal);

        var groundKey = key with { OwnedByPlayer = false, ContainerId = 0 };
        Assert.False(Compatible(groundKey, Me, Player, false, true, null, out refusal, out _));
        Assert.Equal("You must own the Key to use it", refusal);

        var stone = Item("Mana Stone", Stone, StoneTarget, itemType: TypeManaStone);
        var wand = Item("Wand", itemType: TypeCaster, owned: false, guid: 0x80000300, container: 0x50000009);
        Assert.False(Compatible(stone, wand, Player, false, true, null, out refusal, out _));
        Assert.Equal("You can't use the Mana Stone on what you don't own", refusal);

        Assert.False(Compatible(stone, wand with { OwnedByPlayer = true }, Player, true, true, null, out refusal, out _));
        Assert.Equal("You can't use the Mana Stone on an item you are trading", refusal);

        var kit = Item("Handy Healing Kit", Kit, KitTarget);
        var wielded = kit with { Usable = 0x40004 };
        Assert.False(Compatible(wielded with { OwnedByPlayer = false }, Me, Player, false, true, null, out refusal, out _));
        Assert.Equal("You must wield the Handy Healing Kit to use it", refusal);
        Assert.False(Compatible(kit with { Usable = 0x40008 }, wand, Player, false, true, null, out refusal, out _));
        Assert.Equal("You can't use the Handy Healing Kit on what you aren't wielding", refusal);

        Assert.False(Compatible(kit, Me with { Guid = 0 }, Player, false, true, null, out refusal, out _));
        Assert.Null(refusal); // no object: no line
    }

    [Fact]
    public void A_stone_on_yourself_is_allowed_by_its_self_target_bit()
    {
        var stone = Item("Mana Stone", Stone, StoneTarget, itemType: TypeManaStone);
        Assert.True(Compatible(stone, Me, Player, false, true, null, out var refusal, out var line));
        Assert.Null(refusal);
        Assert.Equal("Using the Mana Stone on Winnie", line);
    }

    [Fact]
    public void DetermineUseResult_follows_retails_order()
    {
        var loose = Item("Pyreal", container: 0, owned: false, guid: 0x80000500);
        Assert.Equal(UseResult.PlaceInPack, DetermineUseResult(loose, Player, 0));
        Assert.Equal(UseResult.PlaceInPack, DetermineUseResult(loose with { ContainerId = Ground }, Player, Ground)); // in the open ground container

        var wieldedByAnother = loose with { WielderId = 0x50000002, Usable = Satin };
        Assert.Equal(UseResult.None, DetermineUseResult(wieldedByAnother, Player, 0));

        var wand = Item("Wand", itemType: TypeCaster);
        Assert.Equal(UseResult.Wield, DetermineUseResult(wand, Player, 0));
        Assert.Equal(UseResult.WieldLeft, DetermineUseResult(wand with { Description = DescWieldLeft }, Player, 0));
        Assert.Equal(UseResult.Useable, DetermineUseResult(wand with { WielderId = Player }, Player, 0));

        var robe = Item("Robe", itemType: 0x4, usable: Satin) with { ValidLocations = 0x00000200 };
        Assert.Equal(UseResult.AutoSort, DetermineUseResult(robe, Player, 0));
        Assert.Equal(UseResult.None, DetermineUseResult(robe with { Location = 0x200 }, Player, 0));
        var shield = Item("Shield", itemType: 0x2, usable: Satin) with { ValidLocations = 0x00200000 };
        Assert.Equal(UseResult.None, DetermineUseResult(shield, Player, 0)); // the shield slot is in no group
        Assert.Equal(UseResult.Wield, DetermineUseResult(shield with { CombatUse = 4 }, Player, 0)); // a weapon reaches 3 by its combat use

        var ust = Item("Ust", itemType: TypeTinkeringTool);
        Assert.Equal(UseResult.OpenSalvage, DetermineUseResult(ust, Player, 0));

        var board = Item("Chess Board", itemType: TypeGameboard, owned: false, container: 0, description: DescStuck);
        Assert.Equal(UseResult.BeginGame, DetermineUseResult(board, Player, 0));

        var other = Me with { Guid = 0x50000002, Usable = Satin, OwnedByPlayer = false };
        Assert.Equal(UseResult.OpenTrade, DetermineUseResult(other, Player, 0));
        Assert.Equal(UseResult.Useable, DetermineUseResult(Item("Potion", Potion), Player, 0));
        Assert.Equal(UseResult.None, DetermineUseResult(Item("Satin", Satin, itemType: TypeTinkeringMaterial), Player, 0));
    }

    [Fact]
    public void Containers_and_component_packs()
    {
        var bare = Item("Thing", container: 0, owned: false);
        Assert.False(IsContainer(bare));
        Assert.True(IsContainer(bare with { Description = DescRequiresPackSlot }));
        Assert.True(IsContainer(bare with { ItemsCapacity = 24 }));
        Assert.True(IsContainer(bare with { ContainersCapacity = 1 }));

        // A side pack in the pack is analysed as a container (useable: a plain use opens it); a component pack is not a container, so a loose one would be picked up.
        var sidePack = Item("Pack", itemType: TypeContainer) with { ItemsCapacity = 24, Description = DescRequiresPackSlot };
        Assert.Equal(UseResult.Useable, DetermineUseResult(sidePack, Player, 0));
        var looseSide = sidePack with { ContainerId = 0, OwnedByPlayer = false };
        Assert.Equal(UseResult.Useable, DetermineUseResult(looseSide, Player, 0));
        Assert.Equal(UseResult.PlaceInPack, DetermineUseResult(looseSide with { IsComponentPack = true }, Player, 0));
        Assert.Equal(UseResult.Useable, DetermineUseResult(sidePack with { IsComponentPack = true }, Player, 0));
    }

    [Fact]
    public void ObjectIsAttackable_follows_the_player_killer_rules()
    {
        var me = Me;
        var drudge = Item("Drudge", itemType: TypeCreature, owned: false, container: 0, description: DescAttackable | DescStuck);
        Assert.True(IsAttackable(drudge, me));
        Assert.False(IsAttackable(drudge with { PetOwner = 0x50000003 }, me));
        Assert.False(IsAttackable(drudge with { Description = DescStuck }, me));
        Assert.False(IsAttackable(Item("Chest", itemType: TypeContainer, owned: false), me));
        Assert.True(IsAttackable(me, me));

        var other = me with { Guid = 0x50000002 };
        Assert.False(IsAttackable(other, me));
        Assert.True(IsAttackable(other with { Description = other.Description | DescPlayerKiller }, me with { Description = me.Description | DescPlayerKiller }));
        Assert.False(IsAttackable(other with { Description = other.Description | DescPlayerKiller }, me));
        Assert.True(IsAttackable(other with { Description = other.Description | DescPkLite }, me with { Description = me.Description | DescPkLite }));
        Assert.True(IsAttackable(other with { Description = other.Description | DescFreePk }, me));
    }

    [Fact]
    public void ObjectName_takes_the_plural_the_material_and_the_admin_prefix_as_retail()
    {
        var one = Item("Arrow");
        Assert.Equal("Arrow", ObjectName(one, null));
        Assert.Equal("Arrows", ObjectName(one with { StackSize = 3 }, null));
        Assert.Equal("Quivers of Arrows", ObjectName(one with { StackSize = 3, PluralName = "Quivers of Arrows" }, null));
        Assert.Equal("Glasses", ObjectName(Item("Glass") with { StackSize = 2 }, null));

        static string? Materials(uint m) => m switch { 64 => "Steel", 39 => "Sapphire", _ => null };
        Assert.Equal("Steel Sword", ObjectName(Item("Steel Sword") with { MaterialType = 64 }, Materials));
        Assert.Equal("Steel Sword", ObjectName(Item("Sword") with { MaterialType = 64 }, Materials));
        Assert.Equal("Sapphire Salvage", ObjectName(Item("Salvage") with { MaterialType = 39 }, Materials));
        Assert.Equal("Sword", ObjectName(Item("Sword") with { MaterialType = 99 }, Materials)); // a miss: the material is left out (the caller's TODO)

        Assert.Equal("Admin", ObjectName(Item("+Admin") with { Description = DescHiddenAdmin }, null));
        Assert.Equal("+Admin", ObjectName(Item("+Admin"), null));
    }

    [Theory]
    [InlineData(true, UiTargetModeKind.UseTarget, 8, false, false, 14u, 0)]
    [InlineData(true, UiTargetModeKind.None, 1, true, false, 15u, 0)]
    [InlineData(false, UiTargetModeKind.Use, 1, false, false, 12u, 14)]
    [InlineData(false, UiTargetModeKind.Use, 1, true, false, 13u, 14)]
    [InlineData(false, UiTargetModeKind.Examine, 1, false, false, 10u, 0)]
    [InlineData(false, UiTargetModeKind.Examine, 1, true, false, 11u, 0)]
    [InlineData(false, UiTargetModeKind.UseTarget, 1, false, true, 39u, 14)]
    [InlineData(false, UiTargetModeKind.UseTarget, 1, true, true, 40u, 14)]
    [InlineData(false, UiTargetModeKind.UseTarget, 1, true, false, 41u, 14)]
    [InlineData(false, UiTargetModeKind.None, 2, false, false, 3u, 0)]
    [InlineData(false, UiTargetModeKind.None, 4, true, false, 4u, 0)]
    [InlineData(false, UiTargetModeKind.None, 8, false, false, 5u, 0)]
    [InlineData(false, UiTargetModeKind.None, 8, true, false, 6u, 0)]
    [InlineData(false, UiTargetModeKind.None, 1, false, false, 1u, 0)]
    [InlineData(false, UiTargetModeKind.None, 0, true, false, 2u, 0)]
    public void ChooseCursor_is_UpdateCursorStates_table(bool busy, UiTargetModeKind mode, int combat, bool over, bool compatible, uint expected, int hot)
    {
        var (cursor, hotX, hotY) = ChooseCursor(busy, mode, combat, over, compatible);
        Assert.Equal(expected, cursor);
        Assert.Equal(hot, hotX);
        Assert.Equal(hot, hotY);
    }

    [Fact]
    public void The_confirmations_name_the_raw_names()
    {
        Assert.Equal("\nAre you sure you want to attempt to destroy your Wand and drain its mana into this stone?", ManaStoneConfirmation("Wand"));
        Assert.Equal("\nAre you sure you want to apply the Salvaged Sapphire to the Wand? The Wand may be destroyed.", SalvageConfirmation("Salvaged Sapphire (100)", "Wand"));
        Assert.Equal("Choose a target for the Key", ChooseTargetLine("Key"));
    }
}
