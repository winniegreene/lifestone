using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The salvage window's client rules: <c>TinkeringSystem::IsValidMaterialType</c> (11.6096 0x005CA650), <c>gmSalvageUI::IsItemSuitable</c>
/// (0x004CBC30), <c>PlayerModule::SalvageMultiple</c> (0x005D4A50) and <c>ItemHolder::DetermineUseResult</c>'s salvage-tool case (0x00589290).
/// </summary>
public sealed class SalvageRulesTests
{
    /// <summary>The valid set, written out from the decompile's ranges: 1, 2, 4-8, 0x0A-0x37, 0x39-0x40, 0x42-0x47, 0x49-0x4D.</summary>
    private static readonly HashSet<uint> Valid =
    [
        1, 2, 4, 5, 6, 7, 8,
        .. Enumerable.Range(0x0A, 0x37 - 0x0A + 1).Select(static i => (uint)i),
        .. Enumerable.Range(0x39, 0x40 - 0x39 + 1).Select(static i => (uint)i),
        .. Enumerable.Range(0x42, 0x47 - 0x42 + 1).Select(static i => (uint)i),
        .. Enumerable.Range(0x49, 0x4D - 0x49 + 1).Select(static i => (uint)i),
    ];

    [Fact]
    public void Every_material_from_0_to_0x60_matches_retail_s_set()
    {
        for (uint m = 0; m <= 0x60; m++)
        {
            Assert.True(Valid.Contains(m) == SalvageRules.IsValidMaterialType(m), "material 0x" + m.ToString("X2", System.Globalization.CultureInfo.InvariantCulture));
        }

        Assert.All(new uint[] { 0, 3, 9, 0x38, 0x41, 0x48, 0x4E }, static m => Assert.False(SalvageRules.IsValidMaterialType(m)));
    }

    [Fact]
    public void The_four_suitability_tests_one_at_a_time()
    {
        var r = SalvageRig.Holding(
            new SalvageRig.Held(0x80000401, 1, 75, Structure: 99),
            new SalvageRig.Held(0x80000402, 1, 75, Structure: 100),
            new SalvageRig.Held(0x80000403, 1, 75, Flags: SalvageRules.RetainedFlag),
            new SalvageRig.Held(0x80000404, 1, 53),
            new SalvageRig.Held(0x80000405, 1, 3));
        var o = r.H.State.Objects;
        WorldObject Get(uint g) => o.TryGet(g, out var w) ? w : throw new InvalidOperationException();

        Assert.True(SalvageRules.IsSuitable(Get(0x80000401), 0, false));
        Assert.False(SalvageRules.IsSuitable(Get(0x80000402), 0, false));
        Assert.False(SalvageRules.IsSuitable(Get(0x80000403), 0, false));
        Assert.True(SalvageRules.IsSuitable(Get(0x80000404), 0, false));
        Assert.False(SalvageRules.IsSuitable(Get(0x80000404), 75, false));
        Assert.True(SalvageRules.IsSuitable(Get(0x80000404), 75, true));
        Assert.True(SalvageRules.IsSuitable(Get(0x80000404), 53, false));
        Assert.False(SalvageRules.IsSuitable(Get(0x80000405), 0, true));
    }

    [Fact]
    public void A_held_Ust_is_a_salvage_tool_use_and_a_wieldable_or_foreign_one_is_not()
    {
        var r = SalvageRig.Holding(
            new SalvageRig.Held(SalvageRig.Ust, SalvageRules.TinkeringToolType),
            new SalvageRig.Held(0x80000411, SalvageRules.TinkeringToolType, CombatUse: 1),
            new SalvageRig.Held(0x80000412, SalvageRules.TinkeringToolType | SalvageRules.CasterType),
            new SalvageRig.Held(0x80000413, SalvageRules.TinkeringToolType, Flags: SalvageRules.WieldOnUseFlag),
            new SalvageRig.Held(0x80000414, SalvageRules.TinkeringToolType, ValidLocations: 0x00000200),
            new SalvageRig.Held(0x80000415, 1, 75));
        SalvageRig.Create(r, new SalvageRig.Held(0x80000416, SalvageRules.TinkeringToolType), container: 0x80000999); // in a corpse

        Assert.True(SalvageRules.IsSalvageToolUse(r.H.State, SalvageRig.Ust));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0x80000411));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0x80000412));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0x80000413));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0x80000414));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0x80000415));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0x80000416));
        Assert.False(SalvageRules.IsSalvageToolUse(r.H.State, 0));
    }

    [Fact]
    public void SalvageMultiple_is_bit_0x80_of_the_second_word_and_the_default_word_has_it_off()
    {
        var r = new WorldActionRig();
        r.H.R.Reducer.OnPlayerDescription(r.H.R.Context, new GameEventHeader(WorldActionRig.Player, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = 0, Options2 = 0x00948700 });
        Assert.False(SalvageRules.SalvageMultiple(r.H.State.Self.Qualities));

        r.H.R.Reducer.OnPlayerDescription(r.H.R.Context, new GameEventHeader(WorldActionRig.Player, 2, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = 0, Options2 = 0x00948780 });
        Assert.True(SalvageRules.SalvageMultiple(r.H.State.Self.Qualities));
    }
}
