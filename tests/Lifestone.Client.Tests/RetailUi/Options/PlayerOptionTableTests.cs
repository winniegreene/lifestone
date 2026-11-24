using Lifestone.Client.RetailUi.Options;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Options;

/// <summary>
/// The option table (docs/retail-ui.md section 21.8): the 49 page rows and three off-page ones carry retail's ids (<c>PlayerModule::GetOption</c> 0x005D4AF0), the 21 auto-save ids
/// (<c>CPlayerModule::IsAutoSaveOption</c> 0x0059B600), the toggle actions of map 0x10000008 (<c>CPlayerSystem::OnAction</c> 0x00562600) and an owner each.
/// </summary>
public sealed class PlayerOptionTableTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    [Fact]
    public void The_52_options_hold_ids_0x00_to_0x33_once_each_with_the_21_auto_save_ids()
    {
        var every = PlayerOptionTable.Every.ToList();
        Assert.Equal(49, PlayerOptionTable.All.Count());
        Assert.Equal(PlayerOptionTable.Sections.SelectMany(static s => s.Options), PlayerOptionTable.All);
        Assert.Equal(["AppearOffline", "UseMouseTurning", "LockUI"], PlayerOptionTable.OffPage.Select(static o => o.Name));
        Assert.All(PlayerOptionTable.OffPage, static o => Assert.False(o.OnPage));
        Assert.All(PlayerOptionTable.All, static o => Assert.True(o.OnPage));
        Assert.Equal(Enumerable.Range(0, 0x34).Select(static i => (uint)i), every.Select(static o => o.Id).Order());
        Assert.Equal(every.Count, every.Select(static o => (o.Word, o.Mask)).Distinct().Count());
        Assert.Equal(
            new uint[] { 0x00, 0x01, 0x02, 0x0F, 0x10, 0x11, 0x12, 0x19, 0x1B, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2A, 0x2B, 0x2E, 0x2F, 0x31, 0x32, 0x33 },
            every.Where(static o => o.AutoSave).Select(static o => o.Id).Order());
        Assert.Equal(18, PlayerOptionTable.All.Count(static o => o.AutoSave));
        Assert.All(every, static o => Assert.Same(o, PlayerOptionTable.ById(o.Id)));
        Assert.All(every, static o => Assert.Same(o, PlayerOptionTable.ByName(o.Name)));
        Assert.Null(PlayerOptionTable.ById(0x34)); // HearPKDeath is ACE's, not a PlayerOption of GetOption
    }

    [Fact]
    public void Every_option_but_three_has_its_own_toggle_action_and_an_owner()
    {
        var every = PlayerOptionTable.Every.ToList();
        Assert.Equal(["ShowCloak", "AppearOffline", "LockUI"], every.Where(static o => o.ToggleAction == 0).Select(static o => o.Name));
        var actions = every.Where(static o => o.ToggleAction != 0).Select(static o => o.ToggleAction).ToList();
        Assert.Equal(actions.Count, actions.Distinct().Count());
        Assert.All(every.Where(static o => o.ToggleAction != 0), static o => Assert.Same(o, PlayerOptionTable.ByToggleAction(o.ToggleAction)));
        Assert.Null(PlayerOptionTable.ByToggleAction(PlayerOptionTable.UnhandledCloakToggleAction));
        Assert.All(every, static o => Assert.False(string.IsNullOrEmpty(o.Owner)));
        Assert.All(every, static o => Assert.Equal(o.Owner is "built" or "S23" or "server", o.Honoured));
        Assert.Equal("none", PlayerOptionTable.ByName("DisableHouseRestrictionEffects")!.Owner);
        Assert.True(PlayerOptionTable.SpellDuration.Honoured);
    }

    [Fact]
    public void The_defaults_are_retails_sixteen_ids_and_differ_from_aces_new_character_word_in_three_options()
    {
        var on = PlayerOptionTable.Every.Where(static o => o.Default).Select(static o => o.Id).Order();
        Assert.Equal(new uint[] { 0x00, 0x02, 0x06, 0x08, 0x0A, 0x0D, 0x0E, 0x0F, 0x14, 0x15, 0x19, 0x1B, 0x23, 0x24, 0x25, 0x2A }, on); // GetDefaultOptionValue 0x005D3A30
        uint Word(int word) => PlayerOptionTable.Every.Where(o => o.Word == word && o.Default).Aggregate(0u, static (w, o) => w | o.Mask);
        Assert.Equal(PlayerOptionTable.DefaultWord1, Word(1));
        Assert.Equal(0x8700u, Word(2));
        Assert.Equal(
            PlayerOptionTable.ShowHelm.Mask | PlayerOptionTable.ShowCloak.Mask | PlayerOptionTable.ByName("ConfirmVolatileRareUse")!.Mask,
            PlayerOptionTable.DefaultWord2 ^ Word(2)); // ACE's new-character word turns these three on
        Assert.Equal("server", PlayerOptionTable.ByName("IgnoreTradeRequests")!.Owner); // retail's client only toggles it
    }

    [RequiresLocalDatsFact]
    public void The_dats_map_0x10000008_holds_exactly_the_page_options_actions_and_the_cloaks()
    {
        var map = RetailActionMap.Load(fixture.Dats);
        var inMap = map.Actions.Where(static a => a.InputMapId == PlayerOptionTable.ToggleInputMap).Select(static a => a.ActionId).Order().ToList();
        var ours = PlayerOptionTable.All.Where(static o => o.ToggleAction != 0).Select(static o => o.ToggleAction)
            .Append(PlayerOptionTable.UnhandledCloakToggleAction).Order().ToList();
        Assert.Equal(49, inMap.Count);
        Assert.Equal(ours, inMap);
        Assert.DoesNotContain(PlayerOptionTable.UseMouseTurning.ToggleAction, inMap); // in OnAction's switch, not in the map
    }
}
