using System.Numerics;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The world keys over the real shell and the user's key maps (<see cref="GameWorldKeys"/>; docs/retail-ui.md section 10.1): the maps it registers, the keyboard selection keys, the previous
/// selection, Escape's chain, use, examine, give and drop, an option toggle, the log-off key passed on, and the end with the shell. Made-up objects placed around the player (non-creatures except
/// where a test names its creature description; nothing is drawn).
/// </summary>
public sealed class GameWorldKeysTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint PlayerGuid = 0x50000001;
    private const uint Outdoor = 0xA9B40001;
    private static readonly InboundContext Context = new(0, MessageQueue.SmartBox, 0);

    private sealed class Rig(LoginRig login, GamePlayScreen screen, IInboundMessageHandler handler, ObjectSelection selection) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GamePlayScreen Screen { get; } = screen;

        public IInboundMessageHandler Handler { get; } = handler;

        public ObjectSelection Selection { get; } = selection;

        public GameWorldKeys Keys => Screen.PanelControllers!.WorldKeys!;

        public GameStackWiring Wiring => Assert.Single(Screen.PanelControllers!.ControllersOf(7).OfType<GameStackWiring>());

        public void Tap(int dik, bool shift = false)
        {
            var input = Login.Manager.Input;
            if (shift)
            {
                input.KeyDown(DikScanCodes.LShift);
            }

            input.KeyDown(dik);
            input.KeyUp(dik);
            if (shift)
            {
                input.KeyUp(DikScanCodes.LShift);
            }

            Login.Frame();
        }

        public void Place(uint guid, float dx, float dy, uint flags, uint itemType = 0x80, byte radar = 4, string? name = null) =>
            Handler.OnCreateObject(Context, Make(guid, Outdoor, new Vector3(100f + dx, 100f + dy, 50f), flags, itemType, radar, name), false);

        public ActionLogEntry[] Log(ActionKind kind) =>
            Enumerable.Range(0, Login.Session.ActionLog.Count).Select(i => Login.Session.ActionLog[i]).Where(e => e.Kind == kind).ToArray();

        public void Dispose()
        {
            Selection.Dispose();
            Login.Dispose();
        }
    }

    private static CreateObjectMsg Make(uint guid, uint cell, Vector3 origin, uint flags, uint itemType = 0x80, byte radar = 4, string? name = null)
    {
        var physics = new PhysicsDesc
        {
            Flags = PhysicsDescFlags.CSetup | PhysicsDescFlags.Position,
            State = PhysicsState.Gravity | PhysicsState.EdgeSlide,
            Position = new AcPosition(cell, origin, Quaternion.Identity),
            SetupId = StandInVisit.HumanSetup,
            Timestamps = new PhysicsTimestamps(1, 1, 1, 1, 1, 1, 1, 1, 1),
        };
        var weenie = new WeenieDesc
        {
            Header = radar != 0 ? WeenieHeaderFlags.RadarBehavior : WeenieHeaderFlags.None,
            Name = name ?? $"Object {guid:X}",
            WeenieClassId = 2,
            IconId = 0x06000001,
            ItemType = itemType,
            ObjectDescriptionFlags = flags,
            RadarBehavior = radar != 0 ? radar : null,
        };
        return new CreateObjectMsg(guid, Lifestone.Net.Types.ModelData.Empty, physics, weenie);
    }

    private Rig Enter()
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        login.Run(2.5);
        login.Flow.QueueUIMode(UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        handler!.OnPlayerCreate(Context, new PlayerCreateMsg(PlayerGuid));
        handler.OnCreateObject(Context, Lifestone.Client.Tests.Session.ReducerHarness.WithPlayerCapacity(Make(PlayerGuid, Outdoor, new Vector3(100f, 100f, 50f), RadarRules.PlayerBit, 0x10)), false);
        Assert.True(login.RunUntil(() => screen.PanelControllers?.WorldKeys is not null, 5), "the world keys were not built");
        var selection = new ObjectSelection();
        selection.Attach(login.Session.Events);
        var ui = screen.SelectionUi!;
        ui.SelectedProvider = () => selection.Selected;
        ui.SelectRequester = guid => selection.Select(guid);
        ui.PreviousProvider = () => selection.Previous;
        return new Rig(login, screen, handler, selection);
    }

    [RequiresLocalDatsFact]
    public void The_world_keys_register_the_player_system_option_and_gameplay_maps_at_1000()
    {
        using var g = Enter();
        var maps = g.Login.Manager.Input.InputMaps.Where(m => ReferenceEquals(m.Callback, g.Keys)).Select(m => (m.InputMapId, m.Priority)).ToHashSet();
        Assert.Equal(new HashSet<(uint, int)> { (0x10000007, 1000), (0x10000008, 1000), (0x10000009, 1000) }, maps);
    }

    [RequiresLocalDatsFact]
    public void Backspace_selects_the_closest_compass_item_equals_and_minus_walk_and_wrap_and_P_goes_back()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Place(0x80000E42, 0f, 12f, RadarRules.PortalBit);
        g.Place(0x80000E43, 0f, 30f, 0);
        g.Place(0x80000E44, 0f, 90f, RadarRules.PortalBit); // beyond 75 m

        g.Tap(DikScanCodes.Back);
        Assert.Equal(0x80000E41u, g.Selection.Selected);
        g.Tap(DikScanCodes.EqualsSign);
        Assert.Equal(0x80000E42u, g.Selection.Selected);
        g.Tap(DikScanCodes.EqualsSign);
        Assert.Equal(0x80000E43u, g.Selection.Selected);
        g.Tap(DikScanCodes.EqualsSign);
        Assert.Equal(0x80000E41u, g.Selection.Selected); // past the farthest: the nearest
        g.Tap(DikScanCodes.Minus);
        Assert.Equal(0x80000E43u, g.Selection.Selected); // before the nearest: the farthest
        g.Tap(DikScanCodes.P);
        Assert.Equal(0x80000E41u, g.Selection.Selected);
        Assert.Equal("Object 80000E41", g.Screen.SelectionUi!.NameText);
    }

    [RequiresLocalDatsFact]
    public void The_monster_keys_find_an_attackable_creature_and_leave_a_plain_object_alone()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Tap(DikScanCodes.Apostrophe);
        Assert.Equal(0u, g.Selection.Selected); // no monster: nothing changes
        g.Place(0x80000E45, 3f, 8f, RadarRules.AttackableBit, itemType: 0x10);
        g.Tap(DikScanCodes.Apostrophe);
        Assert.Equal(0x80000E45u, g.Selection.Selected);
    }

    [RequiresLocalDatsFact]
    public void Home_selects_the_current_attacker_in_radar_range_only()
    {
        using var g = Enter();
        g.Place(0x80000E45, 3f, 8f, RadarRules.AttackableBit, itemType: 0x10);
        g.Tap(DikScanCodes.Home);
        Assert.Equal(0u, g.Selection.Selected); // no attacker yet
        g.Handler.OnPrivatePropertyInstanceId(Context, new PrivatePropertyUpdate<uint>(1, WorldKeyMaps.CurrentAttackerProperty, 0x80000E45));
        g.Login.Frame();
        g.Tap(DikScanCodes.Home);
        Assert.Equal(0x80000E45u, g.Selection.Selected);
    }

    [RequiresLocalDatsFact]
    public void Escape_ends_a_target_mode_then_deselects_then_toggles_the_gameplay_options()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Tap(DikScanCodes.R); // nothing selected: target mode Use
        Assert.Equal(UiTargetModeKind.Use, g.Login.Manager.TargetMode.Mode);
        g.Selection.Select(0x80000E41);
        g.Tap(DikScanCodes.Escape);
        Assert.Equal((UiTargetModeKind.None, 0x80000E41u), (g.Login.Manager.TargetMode.Mode, g.Selection.Selected)); // the mode first, the selection kept
        Assert.Equal(WorldEscapeStep.EndTargetMode, g.Keys.LastEscapeStep);
        g.Tap(DikScanCodes.Escape);
        Assert.Equal(0u, g.Selection.Selected);
        Assert.Equal(WorldEscapeStep.ClearSelection, g.Keys.LastEscapeStep);

        // DoVisibilityToggleAction(0x1000001B) is the Options page's Gameplay tab (0x10000212): the page opens on that tab, and the next standing Escape closes it.
        var host = g.Screen.PanelHost!;
        var tab = host.ElementFor(GameOptionsPanel.PanelId)!.GetChildRecursive(WorldKeyMaps.GameplayOptionsTab)!;
        g.Tap(DikScanCodes.Escape);
        Assert.Equal(WorldEscapeStep.ToggleGameplayOptions, g.Keys.LastEscapeStep);
        Assert.Equal((true, GameOptionsPanel.PanelId, true), (host.IsOpen, host.CurrentPanel, tab.Visible));
        g.Tap(DikScanCodes.Escape);
        Assert.Equal(WorldEscapeStep.ToggleGameplayOptions, g.Keys.LastEscapeStep);
        Assert.False(host.IsOpen);
    }

    // A list row that had the focus and left its list (UiListBox.RemoveItem) has no window, so its own RelinquishFocus could not clear it: SetParent gives it up as it leaves, and the
    // next Escape goes past the focus step to the target mode.
    [RequiresLocalDatsFact]
    public void Escape_after_a_focused_list_row_left_its_list_ends_the_target_mode()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Tap(DikScanCodes.R); // nothing selected: target mode Use
        Assert.Equal(UiTargetModeKind.Use, g.Login.Manager.TargetMode.Mode);
        var list = Assert.IsAssignableFrom<UiListBox>(g.Screen.Root!.GetChildRecursive(Lifestone.Client.RetailUi.Chat.GameSpewBox.ListBoxId));
        Assert.True(g.Login.Manager.Services.Descs.TryResolveLayoutEnum(Lifestone.Client.RetailUi.Chat.GameSpewBox.RowLayoutEnum, out var rowLayout));
        var row = list.AddItem(rowLayout, Lifestone.Client.RetailUi.Chat.GameSpewBox.RowElementId);
        Assert.NotNull(row);
        Assert.True(row.GetWindowRoot()!.Activate());
        Assert.True(row.TakeFocus());
        Assert.Same(row, g.Login.Manager.FocusElement);

        list.RemoveItem(list.Items.Count - 1);
        g.Tap(DikScanCodes.Escape);

        Assert.Null(g.Login.Manager.FocusElement);
        Assert.Equal(WorldEscapeStep.EndTargetMode, g.Keys.LastEscapeStep);
        Assert.Equal(UiTargetModeKind.None, g.Login.Manager.TargetMode.Mode);
    }

    // A click on the effects indicator takes the focus (UIElement_Scrollable::MouseDown, 11.6096 0x004741C0, in an activatable window); a world click keeps it, because the world element
    // captures the press and UIElementManager::MouseDownEvent (0x0045DC40) gives the focus up only when nothing hears it; so Escape gives the focus up first, with the target mode still on,
    // and the next Escape ends the mode (ClientUISystem::OnAction 0x00565930).
    [RequiresLocalDatsFact]
    public void A_clicked_indicator_keeps_the_focus_through_a_world_click_so_escape_gives_it_up_before_the_target_mode()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);

        // A beneficial spell in the player's registry lights the indicator; a ghosted one takes no click (GameEffectsPageTests).
        g.Login.Session.UseSpellsFrom(fixture.Dats);
        Assert.True(g.Login.Session.SpellTableLoaded.Wait(TimeSpan.FromSeconds(60)), "the SpellTable did not load");
        var buff = Lifestone.Data.Magic.SpellTableData.Load(fixture.Dats).Spells.Values
            .Where(static s => s.Id < EffectRules.FirstNonSpellId && !string.IsNullOrEmpty(s.Name) && (s.Flags & Lifestone.Data.Magic.SpellFlags.Beneficial) != 0)
            .OrderBy(static s => s.Id).First();
        var enchantment = new EnchantmentDesc((ushort)buff.Id, 1, (ushort)buff.Category, 0, 100, 0, 600.5, PlayerGuid, 0f, 0f, 0.0, 0x2000000 | EnchantmentRules.Additive | 0x1000 | EnchantmentRules.AttributeKind, 1, 1f, 0, EnchantmentBucket.Additive);
        g.Handler.OnPlayerDescription(Context, new GameEventHeader(1, 1, 0x0013), new PlayerDescriptionMsg
        {
            Vitals = [new VitalDesc(1, 5, 0, 0, 52), new VitalDesc(3, 0, 0, 0, 120), new VitalDesc(5, 0, 0, 0, 75)],
            Enchantments = [enchantment],
            EnchantmentMask = (uint)EnchantmentBucket.Additive,
        });
        g.Login.Frame();
        var input = g.Login.Manager.Input;
        var indicator = g.Screen.IndicatorsUi!.Beneficial!;
        Assert.Equal(Lifestone.Client.RetailUi.Indicators.GameIndicators.BeneficialIndicatorId, indicator.ElementId);
        Assert.Equal(UiStateIds.Normal, indicator.State);
        var box = indicator.ScreenBox;
        input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        input.MouseButton(UiMouseButton.Left, down: true);
        input.MouseButton(UiMouseButton.Left, down: false);
        g.Login.Frame();
        Assert.Same(indicator, g.Login.Manager.FocusElement);
        Assert.Equal(4u, g.Screen.PanelHost!.CurrentPanel); // the click opened the beneficial effects page (panel 4); its toggle closes it, and the indicator keeps the focus
        Assert.True(g.Screen.PanelHost.Toggle(4));
        g.Login.Frame();
        Assert.Same(indicator, g.Login.Manager.FocusElement);

        var world = g.Screen.SmartBoxViewport!.ScreenBox;
        input.MouseMove((world.X0 + world.X1) / 2, (world.Y0 + world.Y1) / 2);
        Assert.True(input.IsMouseOverWorld);
        input.MouseButton(UiMouseButton.Left, down: true);
        input.MouseButton(UiMouseButton.Left, down: false);
        g.Login.Frame();
        Assert.Same(indicator, g.Login.Manager.FocusElement);

        g.Tap(DikScanCodes.R); // nothing selected: target mode Use
        Assert.Equal(UiTargetModeKind.Use, g.Login.Manager.TargetMode.Mode);
        g.Tap(DikScanCodes.Escape);
        Assert.Equal(WorldEscapeStep.RelinquishFocus, g.Keys.LastEscapeStep);
        Assert.Null(g.Login.Manager.FocusElement);
        Assert.Equal(UiTargetModeKind.Use, g.Login.Manager.TargetMode.Mode);
        g.Tap(DikScanCodes.Escape);
        Assert.Equal(WorldEscapeStep.EndTargetMode, g.Keys.LastEscapeStep);
        Assert.Equal(UiTargetModeKind.None, g.Login.Manager.TargetMode.Mode);
        Assert.Empty(g.Log(ActionKind.UseOnTarget));
    }

    [RequiresLocalDatsFact]
    public void Escape_s_deselect_tells_the_auto_target_first_and_the_compass_pick_selects_nothing()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Place(0x80000E42, 0f, 12f, RadarRules.PortalBit);
        var told = new List<uint>();
        g.Keys.SelectionWillinglyLost = () => told.Add(g.Selection.Selected);

        Assert.Equal(0x80000E41u, g.Keys.ClosestCompassItem()); // SelectNext(closer, extreme, compass item), as Backspace runs it
        Assert.Equal(0u, g.Selection.Selected); // the pick only: AutoTargetTriggers selects it
        Assert.Contains(g.Login.Log.Lines, static l => l.Contains("auto-target compass pick", StringComparison.Ordinal)); // the log names the auto-target, not a key press
        Assert.DoesNotContain(g.Login.Log.Lines, static l => l.Contains("keyboard selection", StringComparison.Ordinal));

        g.Selection.Select(0x80000E42);
        g.Tap(DikScanCodes.Escape);
        Assert.Equal(WorldEscapeStep.ClearSelection, g.Keys.LastEscapeStep);
        Assert.Equal([0x80000E42u], told); // told while the selection still stood: ClientUISystem::OnAction sets targetWillinglyLost before the clear
        Assert.Equal(0u, g.Selection.Selected);
        g.Tap(DikScanCodes.Escape); // nothing selected: the Options page, and no second word to the auto-target
        Assert.Single(told);
    }

    [RequiresLocalDatsFact]
    public void A_standing_Escape_on_another_options_tab_turns_to_the_gameplay_tab_and_keeps_the_page_open()
    {
        using var g = Enter();
        var host = g.Screen.PanelHost!;
        var page = host.ElementFor(GameOptionsPanel.PanelId)!;
        var gameplay = page.GetChildRecursive(WorldKeyMaps.GameplayOptionsTab)!;
        var panel = Assert.IsAssignableFrom<UiPanel>(gameplay.Parent);
        Assert.True(host.Toggle(GameOptionsPanel.PanelId));
        var other = panel.Pairs.First(p => p.Page != WorldKeyMaps.GameplayOptionsTab);
        panel.OpenTab(other.Tab);
        Assert.False(gameplay.Visible);

        g.Tap(DikScanCodes.Escape);
        Assert.Equal((true, GameOptionsPanel.PanelId, true, WorldKeyMaps.GameplayOptionsTab), (host.IsOpen, host.CurrentPanel, gameplay.Visible, panel.OpenPageId));
    }

    [RequiresLocalDatsFact]
    public void R_uses_the_selection_through_the_use_entry_and_E_examines_it()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        var used = new List<(uint, bool)>();
        g.Keys.UseItem = (guid, targetIsSelected) => used.Add((guid, targetIsSelected));
        g.Selection.Select(0x80000E41);
        g.Tap(DikScanCodes.R);
        Assert.Equal([(0x80000E41u, false)], used);

        g.Keys.UseItem = null; // the shell's item use: ItemHolder::UseObject's DetermineUseResult 2 picks the loose chest up
        var itemUse = Assert.IsType<GameItemUse>(g.Login.Manager.ItemUse);
        g.Tap(DikScanCodes.R);
        g.Login.Frame();
        Assert.Equal(2, itemUse.LastUseResult);
        Assert.Contains(g.Log(ActionKind.PickUp), e => e.Source == ActionSource.Ui);

        var examined = new List<uint>();
        g.Login.Manager.TargetMode.Examiner = examined.Add;
        g.Tap(DikScanCodes.E);
        Assert.Equal([0x80000E41u], examined);
    }

    // Select Self goes through the target mode's own entry (UiTargetMode.SelectSelf): the tool mode ends without selecting, the examine mode selects and examines the player.
    [RequiresLocalDatsFact]
    public void Select_self_ends_the_tool_mode_through_the_item_use_and_examines_the_player_in_the_examine_mode()
    {
        using var g = Enter();
        var bindings = g.Login.Manager.Input.Bindings!;
        g.Login.Manager.Input.Bindings = bindings.With([new RetailBinding(WorldKeyMaps.PlayerSystem, WorldKeyMaps.SelectSelf, RetailKeyBindings.Keyboard(DikScanCodes.NumPad8), 0, 3)]);
        var mode = g.Login.Manager.TargetMode;
        Assert.IsType<GameItemUse>(g.Login.Manager.ItemUse);

        mode.Set(UiTargetModeKind.UseTarget);
        g.Tap(DikScanCodes.NumPad8);
        Assert.Equal((false, 0u), (mode.Active, g.Selection.Selected));

        var examined = new List<uint>();
        mode.Examiner = examined.Add;
        mode.Set(UiTargetModeKind.Examine);
        g.Tap(DikScanCodes.NumPad8);
        Assert.Equal((false, PlayerGuid, PlayerGuid), (mode.Active, g.Selection.Selected, Assert.Single(examined)));
    }

    [RequiresLocalDatsFact]
    public void Drop_and_give_refuse_with_retail_s_lines()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Place(0x80000E42, 0f, 8f, RadarRules.PortalBit);
        var bindings = g.Login.Manager.Input.Bindings!;
        g.Login.Manager.Input.Bindings = bindings.With([
            new RetailBinding(WorldKeyMaps.PlayerSystem, WorldKeyMaps.DropSelected, RetailKeyBindings.Keyboard(DikScanCodes.Oem102), 0, 3),
            new RetailBinding(WorldKeyMaps.PlayerSystem, WorldKeyMaps.GiveSelectedToTarget, RetailKeyBindings.Keyboard(DikScanCodes.NumPad9), 0, 3),
        ]);
        var lines = g.Wiring.Drops.Lines; // the keys' lines are the drops' (notice 0x1A)
        Assert.Same(g.Wiring, g.Keys.Placement);
        g.Tap(DikScanCodes.Oem102); // nothing selected: case 0x10000041 returns without a word
        Assert.Empty(lines);
        g.Selection.Select(0x80000E41);
        g.Tap(DikScanCodes.Oem102);
        Assert.Contains("You must pick that up first", lines);
        g.Selection.Select(0x80000E42);
        g.Tap(DikScanCodes.NumPad9); // the previous object is not a creature
        Assert.Contains("You must select a creature or a character to give that to.", lines);
        Assert.Equal(0x80000E42u, g.Selection.Selected); // the creature gate returns before the selection moves

        // A creature target and an item the player does not hold: AttemptPlaceIn3D refuses, and the previous object (the creature) is selected all the same (case 0x10000040).
        g.Place(0x80000E45, 3f, 8f, RadarRules.AttackableBit, itemType: 0x10, name: "Drudge");
        g.Selection.Select(0x80000E45);
        g.Selection.Select(0x80000E41);
        g.Tap(DikScanCodes.NumPad9);
        Assert.Contains("You must first pick up the Object 80000E41", lines);
        Assert.Equal(0x80000E45u, g.Selection.Selected);
        Assert.Empty(g.Log(ActionKind.Give));
        Assert.Empty(g.Log(ActionKind.Drop));
    }

    [RequiresLocalDatsFact]
    public void The_place_key_puts_the_selection_into_the_pack_through_the_stack_wirings_placement()
    {
        using var g = Enter();
        g.Place(0x80000E51, 0f, 2f, 0, name: "Loot");
        var bindings = g.Login.Manager.Input.Bindings!;
        g.Login.Manager.Input.Bindings = bindings.With([new RetailBinding(WorldKeyMaps.PlayerSystem, WorldKeyMaps.PlaceInInventory, RetailKeyBindings.Keyboard(DikScanCodes.NumPad7), 0, 3)]);
        g.Tap(DikScanCodes.NumPad7); // nothing selected: CPlayerSystem::PlaceInBackpack(0) does nothing
        Assert.Null(g.Wiring.Drops.LastMove);
        Assert.Empty(g.Wiring.Drops.Lines);

        g.Selection.Select(0x80000E51);
        g.Tap(DikScanCodes.NumPad7);
        var pickUp = Assert.IsType<ActionHandle>(g.Wiring.Drops.LastMove); // AttemptToPlaceInContainer: the main pack (no open side pack); the move is the outstanding request
        Assert.Equal((ActionKind.PickUp, ActionSource.Ui), (pickUp.Kind, pickUp.Source));
        Assert.Equal($"PickUp item=0x80000E51 container=0x{PlayerGuid:X8} placement=0", pickUp.Summary, ignoreCase: true);
    }

    [RequiresLocalDatsFact]
    public void Escape_while_moving_in_a_target_mode_stops_the_player_and_leaves_the_mode_on()
    {
        using var g = Enter();
        g.Tap(DikScanCodes.R); // nothing selected: target mode Use
        Assert.Equal(UiTargetModeKind.Use, g.Login.Manager.TargetMode.Mode);
        var body = new MovingBody();
        g.Login.Session.Actions.Move.Bind(body, false);

        g.Tap(DikScanCodes.Escape);
        g.Login.Frame();

        Assert.Equal(WorldEscapeStep.StopCompletely, g.Keys.LastEscapeStep);
        Assert.Contains("stop", body.Calls);
        Assert.True(g.Login.Manager.TargetMode.Active); // ClientUISystem::OnAction ends the mode only in its standing branch; the router's fallback stays out (a map binds Escape)
    }

    [RequiresLocalDatsFact]
    public void After_a_moving_Escape_ends_autorun_the_next_autorun_press_starts_it_again()
    {
        using var g = Enter();
        var body = new MovingBody();
        g.Login.Session.Actions.Move.Bind(body, false);
        var input = g.Login.Manager.Input;
        var bindings = new MovementBindings(body, () => g.Login.Manager.Now, () => body.AutoRun);
        input.RegisterInputMap(UiInputRouter.MovementMap, bindings, 0);

        g.Tap(DikScanCodes.Q);
        Assert.True(body.AutoRun);
        g.Tap(DikScanCodes.Escape); // moving: StopCompletely, which turns autorun off
        g.Login.Frame();
        Assert.False(body.AutoRun);
        g.Tap(DikScanCodes.Q); // retail's ACCmdInterp::OnAction toggles on every press of 0x30: autorun is on again
        Assert.True(body.AutoRun);
        input.UnregisterInputMap(UiInputRouter.MovementMap, bindings);
    }

    [RequiresLocalDatsFact]
    public void An_option_toggle_key_asks_for_the_flipped_option()
    {
        using var g = Enter();
        var bindings = g.Login.Manager.Input.Bindings!;
        g.Login.Manager.Input.Bindings = bindings.With([new RetailBinding(WorldKeyMaps.OptionToggles, 0x1000007F, RetailKeyBindings.Keyboard(DikScanCodes.NumPad1), 0, 3)]);
        var before = g.Screen.Options!.VividTargetingIndicator;
        g.Tap(DikScanCodes.NumPad1);

        // No player description has arrived in this rig, so GameOptions refuses the change (its own rule); the key asked for the flip of the option it names.
        var line = Assert.Single(g.Login.Log.Entries, e => e.Category == GameWorldKeys.Category && e.Message == "option toggle");
        Assert.Contains(line.Fields, f => f.Key == "option" && Equals(f.Value, "VividTargetingIndicator"));
        Assert.Contains(line.Fields, f => f.Key == "value" && Equals(f.Value, !before));
    }

    public static TheoryData<uint, string?, bool> ToggleActions => new()
    {
        { PlayerOptionTable.VividTargetingIndicator.ToggleAction, "VividTargetingIndicator", true },
        { PlayerOptionTable.UseMouseTurning.ToggleAction, "UseMouseTurning", true }, // off the Character tab: the table's every row, not only the page's
        { PlayerOptionTable.UnhandledCloakToggleAction, null, false }, // OnAction (11.6096 0x00562600) sends it to its default case: not taken, so the handlers hear it
    };

    [RequiresLocalDatsTheory]
    [MemberData(nameof(ToggleActions))]
    public void An_option_toggle_key_goes_to_the_option_table_s_resolver(uint action, string? option, bool taken)
    {
        using var g = Enter();
        var bindings = g.Login.Manager.Input.Bindings!;
        g.Login.Manager.Input.Bindings = bindings.With([new RetailBinding(WorldKeyMaps.OptionToggles, action, RetailKeyBindings.Keyboard(DikScanCodes.NumPad2), 0, 3)]);
        var heard = new RecordingHandler();
        g.Login.Manager.Input.AddActionHandler(heard);
        var toggles = Assert.IsType<OptionToggleKeys>(g.Keys.OptionToggles); // the options' effects controller's, set by GamePanels.S23.cs
        g.Tap(DikScanCodes.NumPad2);

        var line = Assert.Single(g.Login.Log.Entries, e => e.Category == GameWorldKeys.Category && e.Message == "option toggle");
        Assert.Contains(line.Fields, f => f.Key == "option" && Equals(f.Value, option ?? "none"));
        Assert.Equal(taken ? 1 : 0, toggles.Toggles);
        Assert.Equal(!taken, heard.Heard.Contains((WorldKeyMaps.OptionToggles, action)));
        Assert.Equal(!taken, g.Login.Log.Entries.Any(e => e.Message.StartsWith("the cloak's toggle key (0x1000012F) does nothing, as in retail", StringComparison.Ordinal) && !e.Message.Contains("TODO", StringComparison.Ordinal)));
    }

    private sealed class MovingBody : Lifestone.Client.Movement.IPlayerMovementIntents
    {
        public List<string> Calls { get; } = [];

        public bool Moving { get; set; } = true;

        public Lifestone.Data.World.CellFrame Position => default;

        public bool OnGround => true;

        public bool IsStandingStill => !Moving;

        public bool AutoRun { get; private set; }

        public void HandleCommand(uint command, bool start, float speed = 1f) => Calls.Add("cmd");

        public void SetHoldRun(bool on)
        {
        }

        public void SetHoldSidestep(bool on)
        {
        }

        public void ToggleAutoRun()
        {
            AutoRun = !AutoRun;
            Moving |= AutoRun;
        }

        public void CommenceJump(double now)
        {
        }

        public void DoJump(double now)
        {
        }

        public void StopCompletely()
        {
            Calls.Add("stop");
            Moving = false;
            AutoRun = false; // CommandInterpreter::StopCompletely turns autorun off
        }
    }

    [RequiresLocalDatsFact]
    public void Escape_while_moving_stops_the_player_keeps_the_selection_says_action_interrupted_after_the_stop_and_is_not_taken()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        var body = new MovingBody();
        g.Login.Session.Actions.Move.Bind(body, false);
        var heard = new RecordingHandler();
        g.Login.Manager.Input.AddActionHandler(heard);
        g.Selection.Select(0x80000E41);

        g.Tap(DikScanCodes.Escape);
        g.Login.Frame();

        Assert.Equal(WorldEscapeStep.StopCompletely, g.Keys.LastEscapeStep);
        Assert.Contains("stop", body.Calls);
        Assert.Equal(0x80000E41u, g.Selection.Selected);
        Assert.Contains(g.Login.Log.Entries, e => e.Category == GameWorldKeys.Category && e.Message == "line" && e.Fields.Any(f => Equals(f.Value, WorldEscapeRules.InterruptedText)));
        Assert.Contains((WorldKeyMaps.Gameplay, WorldKeyMaps.Escape), heard.Heard); // not taken: the handlers hear it
    }

    private sealed class RecordingHandler : IInputActionSink
    {
        public List<(uint, uint)> Heard { get; } = [];

        public bool OnInputAction(uint inputMapId, uint actionId, RetailActivation activation)
        {
            Heard.Add((inputMapId, actionId));
            return false;
        }
    }

    [RequiresLocalDatsFact]
    public void Shift_Escape_goes_on_to_the_log_off_key_as_a_handler()
    {
        using var g = Enter();
        var endKey = new EndSessionKey(g.Login.Session, g.Login.Log);
        g.Login.Manager.Input.RegisterInputMap(EndSessionKey.InputMap, endKey, 0);
        g.Login.Manager.Input.AddActionHandler(endKey);
        g.Tap(DikScanCodes.Escape, shift: true);
        Assert.Equal(1, endKey.Requests);
    }

    [RequiresLocalDatsFact]
    public void The_keys_end_with_the_shell()
    {
        using var g = Enter();
        var keys = g.Keys;
        g.Login.Flow.QueueUIMode(UiModes.CharacterManagement);
        g.Login.Frame();
        g.Login.Frame();
        Assert.DoesNotContain(g.Login.Manager.Input.InputMaps, m => ReferenceEquals(m.Callback, keys));
    }

    private const uint Owner = 0x50000077;
    private const uint OwnerPack = 0x80000F01;
    private const uint InOwner = 0x80000F02;
    private const uint Wielded = 0x80000F03;
    private const uint InOwnerPack = 0x80000F04;
    private const uint Loose = 0x80000F05;

    // ACCWeenieObject::IsOwnedByObject (11.6096 0x0058DCE0): the owner itself, in it, wielded by it, or in a container it holds; nothing for owner 0.
    [Theory]
    [InlineData(Owner, Owner, true)]
    [InlineData(InOwner, Owner, true)]
    [InlineData(Wielded, Owner, true)]
    [InlineData(InOwnerPack, Owner, true)]
    [InlineData(OwnerPack, Owner, true)]
    [InlineData(Loose, Owner, false)]
    [InlineData(Owner, 0u, false)]
    [InlineData(0x80000FFFu, Owner, false)]
    public void IsOwnedByObject_follows_retail(uint guid, uint owner, bool owned)
    {
        var r = new Lifestone.Client.Tests.Session.WorldActionRig();
        void Create(uint id, uint? container = null, uint? wielder = null, bool ground = false)
        {
            var basis = Lifestone.Client.Tests.Session.ReducerHarness.Create(id, Lifestone.Client.Tests.Session.ReducerHarness.Stamps(), ground ? Lifestone.Client.Tests.Session.ReducerHarness.Position(0x860201AD, 12, 12) : null);
            r.H.R.Reducer.OnCreateObject(r.H.R.Context, basis with { Weenie = basis.Weenie with { ContainerId = container, WielderId = wielder } }, isUpdate: false);
        }

        Create(Owner, ground: true);
        Create(OwnerPack, container: Owner);
        Create(InOwner, container: Owner);
        Create(Wielded, wielder: Owner);
        Create(InOwnerPack, container: OwnerPack);
        Create(Loose, ground: true);
        Assert.Equal(owned, GameWorldKeys.IsOwnedByObject(r.H.State, guid, owner));
    }

    [RequiresLocalDatsFact]
    public void The_range_watch_passes_over_the_trade_partner_himself()
    {
        // CPlayerSystem::RecvNotice_SetSelectedItem (11.6096 0x00561490): while m_iidTradePartner is set, nothing IsOwnedByObject gives to the partner is watched, the partner himself included.
        using var g = Enter();
        g.Place(Owner, 0f, 3f, RadarRules.PlayerBit, itemType: 0x10, name: "Trader");
        g.Handler.OnRegisterTrade(Context, new GameEventHeader(PlayerGuid, 950, GameEventTypes.RegisterTrade), new RegisterTradeEvent(PlayerGuid, Owner, 0));
        g.Selection.Select(Owner);
        g.Login.Run(0.3);
        g.Handler.OnUpdatePosition(Context, Lifestone.Client.Tests.Session.ReducerHarness.Move(Owner, 1, 2, 1, 1, Outdoor, 10f)); // to (10, 20): 120 m away
        g.Login.Run(0.3);
        g.Login.Run(1.2);
        Assert.True(g.Login.Session.State.Trade.Partner == Owner, "the trade is still registered");
        Assert.Equal(Owner, g.Selection.Selected);
        Assert.Equal(0, g.Keys.RangeDrops);
    }

    [RequiresLocalDatsFact]
    public void The_range_watch_drops_a_selection_that_left_the_radar_range_after_a_second()
    {
        using var g = Enter();
        g.Place(0x80000E41, 0f, 6f, RadarRules.PortalBit);
        g.Selection.Select(0x80000E41);
        g.Login.Run(1.2);
        Assert.Equal(0x80000E41u, g.Selection.Selected); // in range: kept
        g.Handler.OnUpdatePosition(Context, Lifestone.Client.Tests.Session.ReducerHarness.Move(0x80000E41, 1, 2, 1, 1, Outdoor, 10f)); // to (10, 20): 120 m away
        g.Login.Run(0.3);
        g.Login.Run(1.2);
        Assert.Equal(0u, g.Selection.Selected);
        Assert.Equal(1, g.Keys.RangeDrops);
    }

    [RequiresLocalDatsFact]
    public void F1_opens_the_host_s_About_panel_and_the_plugin_manager_key_does_nothing_both_noted_not_flagged()
    {
        using var g = Enter();
        var opened = 0;
        g.Keys.OpenHelp = () => opened++;
        g.Tap(DikScanCodes.F1);
        var bindings = g.Login.Manager.Input.Bindings!;
        g.Login.Manager.Input.Bindings = bindings.With([new RetailBinding(WorldKeyMaps.Gameplay, WorldKeyMaps.PluginManager, RetailKeyBindings.Keyboard(DikScanCodes.NumPad2), 0, 3)]);
        var heard = new RecordingHandler();
        g.Login.Manager.Input.AddActionHandler(heard);
        g.Tap(DikScanCodes.NumPad2);
        Assert.DoesNotContain((WorldKeyMaps.Gameplay, WorldKeyMaps.PluginManager), heard.Heard); // taken by the world keys, so it goes no further
        g.Login.Frame();

        Assert.Equal(1, opened);
        Assert.Single(g.Login.Log.Entries, static e => e.Category == GameWorldKeys.Category && e.Message.StartsWith("Open Help opens Lifestone's About panel", StringComparison.Ordinal));
        Assert.Single(g.Login.Log.Entries, static e => e.Category == GameWorldKeys.Category && e.Message.StartsWith("Display Plugin Manager does nothing", StringComparison.Ordinal));
        Assert.DoesNotContain(g.Login.Log.Entries, static e => e.Message.Contains("TODO(s04-keystone-help)", StringComparison.Ordinal) || e.Message.Contains("TODO(s04-plugin-manager)", StringComparison.Ordinal));
    }

    // ACCWeenieObject::ObjectsInRange (11.6096 0x0058CFD0) with ignoreZDelta set takes Position::xy_distance: the flat distance between centres, no radii, no height.
    [RequiresLocalDatsTheory]
    [InlineData(75.3f, 0f, true)] // 0.3 m past 75 m between the centres: dropped, though two humans' cylinders would bring the edges inside it
    [InlineData(74.7f, 0f, false)]
    [InlineData(74.7f, 60f, false)] // 60 m above: the height is not counted
    public void The_range_watch_measures_the_flat_distance_between_centres(float dy, float dz, bool dropped)
    {
        const uint Far = 0x80000E42;
        using var g = Enter();
        g.Handler.OnCreateObject(Context, Make(Far, Outdoor, new Vector3(100f, 100f + dy, 50f + dz), RadarRules.PortalBit), false);
        g.Selection.Select(Far);
        g.Login.Run(0.3);
        g.Login.Run(1.2);
        Assert.Equal(dropped ? 0u : Far, g.Selection.Selected);
        Assert.Equal(dropped ? 1 : 0, g.Keys.RangeDrops);
        Assert.DoesNotContain(g.Login.Log.Entries, static e => e.Message.Contains("TODO(s04-range-radii)", StringComparison.Ordinal));
    }
}
