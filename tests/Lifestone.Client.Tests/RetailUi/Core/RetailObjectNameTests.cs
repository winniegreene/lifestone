using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Client.Tests.Session;

namespace Lifestone.Client.Tests.RetailUi.Core;

/// <summary>
/// Retail's object name (<see cref="RetailObjectName"/>; <c>ACCWeenieObject::GetObjectName</c> 11.6096 0x0058F510): the plural of a stack, "s" or "es" after a lower-case s (and x, the fix; <c>--retail-object-plural</c> restores retail's s only), an empty name's plural
/// returned at once, the material moved to the front, a hidden admin's "+" dropped, and "Backpack" for the player. One table for every window that names an object. The names are made up; the
/// material names stand in for the dat's (ACE's <c>MaterialType.Gold</c> is 0x3C, MaterialType.cs:65).
/// </summary>
public sealed class RetailObjectNameTests
{
    private const uint Admin = RetailObjectName.HiddenAdminFlag;

    private static string? Material(uint type) => type switch
    {
        3 => "Iron",
        7 => "Copper",
        9 => "Pine Wood",
        0x3C => "Gold",
        0x80000000 => "Signed",
        _ => null,
    };

    [Theory]
    [InlineData("Ring", null, 1, 0u, 0u, RetailNameType.Appropriate, "Ring")]
    [InlineData("Drudge", null, 1, 0u, 0u, RetailNameType.Appropriate, "Drudge")]
    [InlineData("Arrow", "Arrows", 1, 0u, 0u, RetailNameType.Appropriate, "Arrow")] // one of a stack keeps the name
    [InlineData("Arrow", null, 0, 0u, 0u, RetailNameType.Appropriate, "Arrow")] // a stack size of 0 is one object
    [InlineData("Arrow", "Arrows", 3, 0u, 0u, RetailNameType.Appropriate, "Arrows")]
    [InlineData("Pyreal", "Pyreals", 25, 0u, 0u, RetailNameType.Appropriate, "Pyreals")]
    [InlineData("Tome of Lore", "Tomes of Lore", 2, 0u, 0u, RetailNameType.Appropriate, "Tomes of Lore")]
    [InlineData("Arrow", null, 3, 0u, 0u, RetailNameType.Appropriate, "Arrows")]
    [InlineData("Arrowhead", null, 3, 0u, 0u, RetailNameType.Appropriate, "Arrowheads")]
    [InlineData("Scroll", null, 3, 0u, 0u, RetailNameType.Appropriate, "Scrolls")]
    [InlineData("Pyreal", "", 25, 0u, 0u, RetailNameType.Appropriate, "Pyreals")] // an empty plural name is none
    [InlineData("Health Potion", "", 2, 0u, 0u, RetailNameType.Appropriate, "Health Potions")]
    [InlineData("Glass", "", 2, 0u, 0u, RetailNameType.Appropriate, "Glasses")] // "es" after a final s
    [InlineData("Bass", null, 3, 0u, 0u, RetailNameType.Appropriate, "Basses")]
    [InlineData("Lens", null, 4, 0u, 0u, RetailNameType.Appropriate, "Lenses")]
    [InlineData("BOSS", null, 3, 0u, 0u, RetailNameType.Appropriate, "BOSSs")] // only the lower-case s is tested
    [InlineData("Box", null, 2, 0u, 0u, RetailNameType.Appropriate, "Boxes")] // "es" after a final x too: the fix (retail's "Boxs" is the next test)
    [InlineData("Wax", "", 2, 0u, 0u, RetailNameType.Appropriate, "Waxes")]
    [InlineData("BOX", null, 2, 0u, 0u, RetailNameType.Appropriate, "BOXs")] // only the lower-case x
    [InlineData("Arrow", null, 1, 0u, 0u, RetailNameType.Plural, "Arrows")] // the plural asked for, whatever the stack
    [InlineData("Arrow", "Quivers", 1, 0u, 0u, RetailNameType.Plural, "Quivers")]
    [InlineData("Arrow", null, 9, 0u, 0u, RetailNameType.Single, "Arrow")] // the name asked for, whatever the stack
    [InlineData("", null, 5, 0u, Admin, RetailNameType.Appropriate, "")] // an empty name's plural is empty at once
    [InlineData("", null, 3, 7u, 0u, RetailNameType.Appropriate, "")] // ... before the material step
    [InlineData("", null, 1, 7u, 0u, RetailNameType.Single, "Copper ")] // a single empty name still takes the material and its space
    [InlineData("Ring", null, 1, 7u, 0u, RetailNameType.Appropriate, "Copper Ring")]
    [InlineData("Ring", null, 1, 0x3Cu, 0u, RetailNameType.Appropriate, "Gold Ring")]
    [InlineData("Copper Ring", null, 1, 7u, 0u, RetailNameType.Appropriate, "Copper Ring")] // the material's word taken out, the rest trimmed
    [InlineData("Gold Ring", null, 1, 0x3Cu, 0u, RetailNameType.Appropriate, "Gold Ring")]
    [InlineData("Sword Iron ", null, 1, 3u, 0u, RetailNameType.Appropriate, "Iron Sword")]
    [InlineData("Sword ", null, 1, 3u, 0u, RetailNameType.Appropriate, "Iron Sword ")] // nothing taken out: no trim
    [InlineData("Bow of Pine Wood", null, 1, 9u, 0u, RetailNameType.Appropriate, "Pine Wood Bow of")]
    [InlineData("Pyreal", null, 1, 0x3Cu, 0u, RetailNameType.Plural, "Gold Pyreals")] // the material goes before the plural
    [InlineData("Ring", null, 1, 40u, 0u, RetailNameType.Appropriate, "Ring")] // a material the lookup does not name is left out (the lookup logs it)
    [InlineData("Ring", null, 1, 0x80000000u, 0u, RetailNameType.Appropriate, "Ring")] // a material above 0 as a signed number only
    [InlineData("+Ring", null, 1, 0u, Admin, RetailNameType.Appropriate, "Ring")] // a hidden admin's "+"
    [InlineData("+Sentinel", null, 1, 0u, Admin, RetailNameType.Appropriate, "Sentinel")]
    [InlineData("+Ring", null, 1, 0u, 0u, RetailNameType.Appropriate, "+Ring")] // kept on anyone else
    [InlineData("Sentinel+", null, 1, 0u, Admin, RetailNameType.Appropriate, "Sentinel+")] // only a leading "+"
    [InlineData("+Sword", null, 1, 3u, Admin, RetailNameType.Appropriate, "Iron +Sword")] // the material came first, so the name no longer starts with "+"
    public void The_name_follows_GetObjectName(string name, string? plural, int stack, uint material, uint flags, RetailNameType type, string expected) =>
        Assert.Equal(expected, RetailObjectName.Build(name, plural, stack, material, flags, type, Material));

    // Retail's ending travels with the shell's lookup: UiServices.MaterialName of a shell with --retail-object-plural writes "Boxs", the default shell's "Boxes"; a test's own lookup or none the fix.
    [Theory]
    [InlineData("Box", null, 2, true, "Boxs")]
    [InlineData("Box", null, 2, false, "Boxes")]
    [InlineData("Glass", null, 2, true, "Glasses")]
    [InlineData("Box", "Boxen", 2, true, "Boxen")] // a plural name is used as it is
    [InlineData("Box", null, 1, true, "Box")]
    [InlineData("", null, 3, true, "")]
    public void The_plural_ending_is_the_shells(string name, string? plural, int stack, bool retail, string expected)
    {
        var services = new UiServices { Descs = new FakeDescSource([]), RetailGlitches = retail ? UiRetailGlitches.ObjectPlural : UiRetailGlitches.None };
        Assert.Equal(retail, RetailObjectName.RetailPlural(services.MaterialName));
        Assert.Equal(expected, RetailObjectName.Build(name, plural, stack, 0, 0, RetailNameType.Appropriate, services.MaterialName));
        Assert.Equal(expected, RetailObjectName.Build(name, plural, stack, 0, 0, RetailNameType.Appropriate, null, retail));
        Assert.False(RetailObjectName.RetailPlural(Material));
    }

    // An item cell's tooltip (UIElement_UIItem::UpdateTooltip 0x004E2940): the plural name for a stack above one, with the count in front, else the appropriate name; the material and the shell's ending as everywhere.
    [Theory]
    [InlineData("Apple", null, 5, 0u, false, "5 Apples")]
    [InlineData("Box", null, 5, 0u, false, "5 Boxes")]
    [InlineData("Box", null, 5, 0u, true, "5 Boxs")]
    [InlineData("Arrow", "Arrows", 20, 0x3Cu, true, "20 Gold Arrows")]
    [InlineData("Ring", null, 1, 0x3Cu, false, "Gold Ring")]
    [InlineData("Box", null, 0, 0u, false, "Box")]
    public void An_item_cells_tooltip_names_its_stack_through_the_rule(string name, string? plural, int stack, uint material, bool retail, string expected)
    {
        var services = new UiServices { Descs = new FakeDescSource([]), RetailGlitches = retail ? UiRetailGlitches.ObjectPlural : UiRetailGlitches.None };
        var icon = new Lifestone.Client.RetailUi.Widgets.UiItemIcon(0x06001000, 0, 0, 0, 0, stack, name, plural, MaterialType: material);
        Assert.Equal(expected, Lifestone.Client.RetailUi.Widgets.UiItem.TooltipOf(icon, material == 0 ? services.MaterialName : Material)); // the material rows name it through the test's own lookup
    }

    [Theory]
    [InlineData("Ring", 0x3Cu, "Ring")]
    [InlineData("Gold Ring", 0x3Cu, "Gold Ring")]
    [InlineData("+Ring", 0u, "+Ring")]
    public void Without_a_lookup_no_material_is_named(string name, uint material, string expected) =>
        Assert.Equal(expected, RetailObjectName.Build(name, null, 1, material, 0, RetailNameType.Appropriate, null));

    [Fact]
    public void An_object_is_named_from_its_description_and_the_player_is_Backpack_when_asked()
    {
        var created = ReducerHarness.Create(0x80000501, ReducerHarness.Stamps(), null, name: "Arrow");
        var arrows = new WorldObject(created with { Weenie = created.Weenie with { StackSize = 12, MaterialType = 0x3C } }, isSelf: false, createdAt: 0);
        var player = new WorldObject(ReducerHarness.Create(ReducerHarness.PlayerGuid, ReducerHarness.Stamps(), null, name: "Tester"), isSelf: true, createdAt: 0);
        Assert.Equal("Gold Arrows", RetailObjectName.Appropriate(arrows, Material));
        Assert.Equal("Gold Arrow", RetailObjectName.Appropriate(arrows, 1, Material)); // shown as a stack of one
        Assert.Equal("Arrows", RetailObjectName.Appropriate(arrows, null));
        Assert.Equal("Gold Arrow", RetailObjectName.Of(arrows, RetailNameType.Single, Material));
        Assert.Equal("Gold Arrows", RetailObjectName.Of(arrows, RetailNameType.Appropriate, Material, playerIsBackpack: true)); // not the player: its own name
        Assert.Equal("Backpack", RetailObjectName.Of(player, RetailNameType.Appropriate, Material, playerIsBackpack: true)); // ItemHolder::AttemptToPlaceInContainer's "Backpack is completely full!"
        Assert.Equal("Tester", RetailObjectName.Appropriate(player, Material));
    }
}
