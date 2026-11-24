using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Input;

/// <summary>
/// The world keys' ids against the user's dats (<see cref="WorldKeyMaps"/>, <see cref="EmoteKeyTable"/>; docs/retail-ui.md section 10.1): every action is in its map of ActionMap
/// 0x26000000 with its name, gmDefault binds the keys the design names, the emote table's actions are emote actions and its commands motion commands, and no default key opens the books page.
/// </summary>
public sealed class WorldKeyMapsTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    public static TheoryData<uint, uint, string> Actions => new()
    {
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectSelf, "Select Self" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.PlaceInInventory, "Place Selected Object in Inventory" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.PlaceInMainPack, "Place Selected Object in Main Pack" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SplitStack, "Split Selected Stack" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousSelection, "Select Previous Selection" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestCompassItem, "Select Closest Compass Item" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousCompassItem, "Select Previous Compass Item" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextCompassItem, "Select Next Compass Item" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestItem, "Select Closest Item" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousItem, "Select Previous Item" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextItem, "Select Next Item" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestMonster, "Select Closest Monster" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousMonster, "Select Previous Monster" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextMonster, "Select Next Monster" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectLastAttacker, "Select Last Attacker" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestPlayer, "Select Closest Player" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousPlayer, "Select Previous Player" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextPlayer, "Select Next Player" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousFellow, "Select Previous Fellow" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextFellow, "Select Next Fellow" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestUnopenedCorpse, "Select Closest Unopened Corpse" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextUnopenedCorpse, "Select Next Unopened Corpse" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.UseClosestUnopenedCorpse, "Use Closest Unopened Corpse" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.UseNextUnopenedCorpse, "Use Next Unopened Corpse" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.GiveSelectedToTarget, "Give Selected Object to Target" },
        { WorldKeyMaps.PlayerSystem, WorldKeyMaps.DropSelected, "Drop Selected Object" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.TakeScreenshot, "Take Screenshot" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.OpenHelp, "Open Help" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.PluginManager, "Display Plugin Manager" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.UseSelected, "Use Selected Object" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.ExamineSelected, "Examine Selected Object" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.GameplayOptionsPage, "Show/Hide Gameplay Options Page" },
        { WorldKeyMaps.Gameplay, WorldKeyMaps.ToggleCompass, "Show/Hide Compass" },
    };

    public static TheoryData<int, uint, uint> DefaultKeys => new()
    {
        { DikScanCodes.F, WorldKeyMaps.PlayerSystem, WorldKeyMaps.PlaceInInventory },
        { DikScanCodes.T, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SplitStack },
        { DikScanCodes.P, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousSelection },
        { DikScanCodes.Back, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestCompassItem },
        { DikScanCodes.Minus, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousCompassItem },
        { DikScanCodes.EqualsSign, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextCompassItem },
        { DikScanCodes.Backslash, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestItem },
        { DikScanCodes.LBracket, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousItem },
        { DikScanCodes.RBracket, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextItem },
        { DikScanCodes.Apostrophe, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestMonster },
        { DikScanCodes.L, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousMonster },
        { DikScanCodes.Semicolon, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextMonster },
        { DikScanCodes.Home, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectLastAttacker },
        { DikScanCodes.Slash, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectClosestPlayer },
        { DikScanCodes.Comma, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousPlayer },
        { DikScanCodes.Period, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextPlayer },
        { DikScanCodes.N, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectPreviousFellow },
        { DikScanCodes.M, WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectNextFellow },
        { DikScanCodes.E, WorldKeyMaps.Gameplay, WorldKeyMaps.ExamineSelected },
        { DikScanCodes.R, WorldKeyMaps.Gameplay, WorldKeyMaps.UseSelected },
        { DikScanCodes.Multiply, WorldKeyMaps.Gameplay, WorldKeyMaps.TakeScreenshot },
        { DikScanCodes.F1, WorldKeyMaps.Gameplay, WorldKeyMaps.OpenHelp },
        { DikScanCodes.Escape, WorldKeyMaps.Gameplay, WorldKeyMaps.Escape },
        { DikScanCodes.U, WorldKeyMaps.Emotes, 0x100000A7 },
        { DikScanCodes.I, WorldKeyMaps.Emotes, 0x100000B2 },
        { DikScanCodes.O, WorldKeyMaps.Emotes, 0x100000A2 },
        { DikScanCodes.J, WorldKeyMaps.Emotes, 0x100000E5 },
        { DikScanCodes.K, WorldKeyMaps.Emotes, 0x100000BE },
    };

    [RequiresLocalDatsTheory]
    [MemberData(nameof(Actions))]
    public void Every_world_key_action_is_in_its_map_with_its_name(uint map, uint action, string name) => Assert.Equal(name, NameOf(map, action));

    [RequiresLocalDatsTheory]
    [MemberData(nameof(DefaultKeys))]
    public void gmDefault_binds_the_key_with_no_meta_key(int dik, uint map, uint action)
    {
        var bindings = RetailKeyBindings.Load(fixture.Dats);
        Assert.Contains(bindings.Bindings, b => b.InputMapId == map && b.ActionId == action && b.Control == RetailKeyBindings.Keyboard(dik) && b.MetaMode == 0);
    }

    [RequiresLocalDatsFact]
    public void Every_emote_action_is_an_emote_of_map_4_or_0x10000006_and_its_command_a_motion_command()
    {
        var actions = RetailActionMap.Load(fixture.Dats);
        Assert.Equal(91, EmoteKeyTable.All.Count);
        foreach (var (action, motion) in EmoteKeyTable.All)
        {
            var map = action is >= MovementBindings.FirstEmoteAction and <= MovementBindings.LastEmoteAction ? 4u : WorldKeyMaps.Emotes;
            Assert.True(actions.TryGetAction(map, action, out _), $"action 0x{action:X8} of map 0x{map:X}");
            Assert.True(MotionCommandTable.Contains(motion), $"motion 0x{motion:X8} of action 0x{action:X8}");
        }

        Assert.All(actions.Actions.Where(a => a.InputMapId == WorldKeyMaps.Emotes), a => Assert.True(EmoteKeyTable.TryGet(a.ActionId, out _), $"emote action 0x{a.ActionId:X8} has no command"));
        Assert.All(actions.Actions.Where(a => a.InputMapId == WorldKeyMaps.Emotes), a => Assert.Equal(RetailToggleType.Impulse, a.Toggle));
    }

    [RequiresLocalDatsFact]
    public void The_books_toggle_is_an_unnamed_class_0_action_of_map_0x10000009_that_no_default_key_map_binds()
    {
        // Retail has no key for the books page: the action cannot be bound (class 0, no name) and neither gmDefaultMap nor the engine map binds it.
        var actions = RetailActionMap.Load(fixture.Dats);
        Assert.True(actions.TryGetAction(WorldKeyMaps.Gameplay, Lifestone.Client.RetailUi.Panels.GameBookPage.ToggleAction, out var toggle));
        Assert.Equal((0u, 0u, false), (toggle.ActionClass, toggle.NameStringId, toggle.IsUserBindable));
        foreach (var keyMap in new[] { RetailKeyMap.DefaultKeyMapEnum, RetailKeyBindings.EngineKeyMapEnum })
        {
            Assert.DoesNotContain(RetailKeyMap.Load(fixture.Dats, keyMap).Bindings, b => b.ActionId == Lifestone.Client.RetailUi.Panels.GameBookPage.ToggleAction && b.InputMapId == WorldKeyMaps.Gameplay);
        }
    }

    private string NameOf(uint map, uint action)
    {
        var actions = RetailActionMap.Load(fixture.Dats);
        var tables = new UiStringTables(fixture.Dats);
        Assert.True(tables.TryGetTable(actions.StringTableId, out var table));
        Assert.True(actions.TryGetAction(map, action, out var a), $"map 0x{map:X} action 0x{action:X}");
        Assert.True(table!.TryGetEntry(a.NameStringId, out var entry));
        return string.Concat(entry.Parts).Trim();
    }
}
