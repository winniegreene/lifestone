using System.Collections.Immutable;
using Lifestone.Client.RetailUi;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Toolbar;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;
using static Lifestone.Client.RetailUi.Core.ItemUseRules;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// Retail's <c>ItemHolder</c> (<see cref="GameItemUse"/>) in the gameplay shell over the real layout, driven through the real router, target mode and pointer. The tools carry ACE's world weenies'
/// use words (read-only SELECTs of 2026-11-22, the slice's notes): the Handy Healing Kit 628 0x220008/0x10, the Key 291 0x200008/0x280, the mana stones 0xA0008/0x891F, Salvaged Reedshark Hide 20991
/// 0x80008/0x6, the Potion of Healing 377 0x8.
/// </summary>
public sealed class GameItemUseTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Player = 0x50000001;
    private const uint Kit = 0x80000D01, Key = 0x80000D02, EmptyStone = 0x80000D03, ChargedStone = 0x80000D04, Salvage = 0x80000D05, Wand = 0x80000D06, RetainedWand = 0x80000D07;
    private const uint Potion = 0x80000D08, Robe = 0x80000D09, Rare = 0x80000D0A, Shield = 0x80000D0B, Torch = 0x80000D0C, Ring = 0x80000D0D, WornWand = 0x80000D0E;
    private const uint Chest = 0x80000E01, PkAltar = 0x80000E02, NpkAltar = 0x80000E03, Door = 0x80000E04, Drudge = 0x80000E05, Loose = 0x80000E06, Hidden = 0x80000E07, Pack = 0x80000D10;

    private sealed class Game(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler) : IDisposable
    {
        private uint _event = 100;

        public LoginRig Rig => rig;

        public GamePlayScreen Screen => screen;

        public InboundContext Context => new(0, MessageQueue.SmartBox, 0);

        public UiElementManager Manager => rig.Manager;

        public GameItemUse Use => Assert.Single(screen.PanelControllers!.ControllersOf(GameInventoryPage.Panel).OfType<GameItemUse>());

        public GameInventoryPage Page => Assert.Single(screen.PanelControllers!.ControllersOf(GameInventoryPage.Panel).OfType<GameInventoryPage>());

        public UiCursors Cursors { get; } = new(rig.Fixture.Dats);

        public GameSpewBox Spew => Assert.IsType<GameSpewBox>(screen.Chat!.Spew);

        public IGameSessionView Session => rig.Session;

        public void Create(CreateObjectMsg message) => handler.OnCreateObject(Context, message, isUpdate: false);

        public void UseDone(uint code = 0) => handler.OnUseDone(Context, new GameEventHeader(Player, ++_event, 0x01C7), new UseDoneEvent(code));

        /// <summary>GameEvent 0x01B8 CombatCommenceAttack: retail's attackInProgress set (<see cref="AttackSequence.Commenced"/>).</summary>
        public void CommenceAttack() => handler.OnCommenceAttack(Context, new GameEventHeader(Player, ++_event, 0x01B8), default);

        /// <summary>GameEvent 0x01A7 AttackDone with <paramref name="code"/>: retail's attackInProgress cleared, whatever the code.</summary>
        public void AttackDone(uint code) => handler.OnAttackDone(Context, new GameEventHeader(Player, ++_event, 0x01A7), new AttackDoneEvent(code));

        /// <summary>GameEvent 0x0022 InventoryPutObjInContainer: the server put <paramref name="item"/> in <paramref name="container"/>.</summary>
        public void Put(uint item, uint container) => handler.OnInventoryPutObjInContainer(Context, new GameEventHeader(Player, ++_event, 0x0022), new InventoryPutObjInContainerEvent(item, container, 0, 0));

        /// <summary>The player's own swing F74C: an interpreted motion whose forward command is SlashMed (0x5C), stuck to <paramref name="target"/>; ACE sends it with no 0x01B8 for a sequence's first swing.</summary>
        public void OwnSwing(uint target) => handler.OnUpdateMotion(Context, new UpdateMotionMsg(Player, 1, ++_movement, 1, false, new ServerMotionState
        {
            MovementType = MovementType.Interpreted,
            Stance = 0x3C,
            Forward = 0x5C,
            MotionFlags = MotionFlags.StickToObject,
            StickyGuid = target,
        }));

        private ushort _movement = 1;

        /// <summary>What the drop targets share, made by the inventory page's stack wiring (<c>GamePanels.S10.cs</c>).</summary>
        public GameDropState Drops => Assert.Single(screen.PanelControllers!.ControllersOf(GameInventoryPage.Panel).OfType<GameStackWiring>()).Drops;

        private byte _private;

        public void CombatMode(int mode) => Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceWireWriters.PrivateUpdatePropertyInt(++_private, (uint)CombatModes.Property, mode), handler).Outcome);

        public void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                rig.Frame();
            }
        }

        /// <summary>Past the 0.2 s repeat guard.</summary>
        public void Wait() => Frames(15);

        public uint CursorImage(uint cursorEnum) => Cursors.Get(cursorEnum).ImageId;

        public UiDialog OpenDialog()
        {
            Frames(2);
            return Assert.IsAssignableFrom<UiDialog>(Manager.Dialogs.Find(Use.OpenDialog));
        }

        public void Answer(bool yes)
        {
            var dialog = OpenDialog();
            Assert.IsAssignableFrom<UiElement>(dialog.GetChildRecursive(yes ? UiConfirmationDialog.YesButton : UiConfirmationDialog.NoButton)).BroadcastElementMessage(UiMessageIds.ButtonClick);
            Frames(2);
        }

        public int Sent(ActionKind kind) => Enumerable.Range(0, rig.Session.ActionLog.Count).Count(i => rig.Session.ActionLog[i].Kind == kind) + PendingOf(kind);

        private int PendingOf(ActionKind kind) => Use.LastHandle is { IsCompleted: false } h && h.Kind == kind ? 1 : 0;

        public void Dispose() => rig.Dispose();
    }

    private static CreateObjectMsg Item(uint guid, uint wcid, string name, uint itemType, uint? container = Player, uint? usable = null, uint? target = null, uint effects = 0, uint description = 0, uint? valid = null, uint? material = null, ushort? stack = null)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        return basis with
        {
            Weenie = basis.Weenie with
            {
                WeenieClassId = wcid,
                IconId = 0x060011D0,
                ItemType = itemType,
                ContainerId = container,
                Usable = usable,
                TargetType = target,
                UiEffects = effects,
                ObjectDescriptionFlags = description,
                ValidLocations = valid,
                MaterialType = material,
                StackSize = stack,
            },
        };
    }

    private Game Enter(UiRetailGlitches glitches = UiRetailGlitches.None, bool inWorld = true, double answerSeconds = 0.1)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Run(2.5);
        if (inWorld)
        {
            StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(answerSeconds));
        }

        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var g = new Game(rig, screen, handler!);
        if (inWorld)
        {
            ((IAcSessionSink)handler!).OnSessionEvent(SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        }

        handler!.OnPlayerCreate(g.Context, new PlayerCreateMsg(Player));
        var me = ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester");
        g.Create(ReducerHarness.WithPlayerCapacity(me with { Weenie = me.Weenie with { ItemType = TypeCreature, ObjectDescriptionFlags = DescPlayer | DescStuck | DescAttackable } }));
        g.Create(Item(Kit, 628, "Handy Healing Kit", 0x80, usable: 0x220008, target: 0x10));
        g.Create(Item(Key, 291, "Key", 0x4000, usable: 0x200008, target: 0x280));
        g.Create(Item(EmptyStone, 2434, "Mana Stone", TypeManaStone, usable: 0xA0008, target: 0x891F));
        g.Create(Item(ChargedStone, 2435, "Mana Stone", TypeManaStone, usable: 0xA0008, target: 0x891F, effects: UiEffectsMagical));
        g.Create(Item(Salvage, 20991, "Salvaged Reedshark Hide (100)", TypeTinkeringMaterial, usable: 0x80008, target: 0x6, material: 55));
        g.Create(Item(Wand, 2472, "Wand", TypeCaster, usable: 1, valid: 0x01000000));
        g.Create(Item(RetainedWand, 2472, "Wand", TypeCaster, usable: 1, valid: 0x01000000, description: DescRetained));
        g.Create(Item(Potion, 377, "Potion of Healing", 0x80, usable: 0x8));
        g.Create(Item(Robe, 5004, "Robe", 0x4, usable: 1));
        g.Create(Item(Rare, 5005, "Rare Gem", 0x800, usable: 0x8, description: DescVolatileRare));
        g.Create(Item(Shield, 5006, "Buckler", 0x2, usable: 1, valid: 0x00200000, description: DescWieldLeft | DescWieldOnUse));
        g.Create(Item(Torch, 5008, "Torch", 0x80, usable: 1, valid: (uint)EquipMask.Held, description: DescWieldOnUse));
        g.Create(Item(Ring, 5009, "Ring", 0x8, usable: 1, valid: (uint)(EquipMask.FingerWearLeft | EquipMask.FingerWearRight), description: DescWieldOnUse | DescWieldLeft));
        var wornWand = Item(WornWand, 2472, "Wand", TypeCaster, container: null, usable: 1, valid: (uint)EquipMask.Held);
        g.Create(wornWand with { Weenie = wornWand.Weenie with { WielderId = Player } });
        g.Create(Item(Pack, 5007, "Pack", TypeContainer) with { Weenie = Item(Pack, 5007, "Pack", TypeContainer).Weenie with { ItemsCapacity = 24 } });
        g.Create(Item(Chest, 5010, "Chest", TypeContainer, container: null, description: DescStuck));
        g.Create(Item(PkAltar, 5011, "Altar of Bael'Zharon", 0x80, container: null, description: DescStuck | DescPkSwitch));
        g.Create(Item(NpkAltar, 5012, "Altar of Asheron", 0x80, container: null, description: DescStuck | DescNpkSwitch));
        g.Create(Item(Door, 5013, "Door", 0x80, container: null, usable: 1, description: DescStuck | DescDoor));
        g.Create(Item(Drudge, 5014, "Drudge Skulker", TypeCreature, container: null, usable: 1, description: DescStuck | DescAttackable));
        g.Create(Item(Loose, 5015, "Pyreal", 0x40, container: null));
        g.Create(Item(Hidden, 5016, "Marker", 0x80, container: null, description: DescStuck | DescUiHidden));
        handler.OnPlayerDescription(
            g.Context,
            new GameEventHeader(Player, 1, 0x0013),
            new PlayerDescriptionMsg
            {
                IntProperties = ImmutableDictionary<uint, int>.Empty.Add(PlayerInventory.EncumbranceProperty, 720),
                Attributes = [new AttributeDesc(1, 0, 100, 0)],
                Inventory = [new ContentDesc(Kit, 0), new ContentDesc(Key, 0), new ContentDesc(EmptyStone, 0), new ContentDesc(ChargedStone, 0), new ContentDesc(Salvage, 0), new ContentDesc(Wand, 0),
                    new ContentDesc(RetainedWand, 0), new ContentDesc(Potion, 0), new ContentDesc(Robe, 0), new ContentDesc(Rare, 0), new ContentDesc(Shield, 0), new ContentDesc(Torch, 0), new ContentDesc(Ring, 0)],
            });
        Assert.True(rig.RunUntil(() => screen.PanelControllers?.ControllersOf(GameInventoryPage.Panel).OfType<GameItemUse>().Any() == true, 5), "the item use was not built");
        g.Manager.CursorState.Cursors = e => g.Cursors.TryGet(e, out var cursor) ? cursor : null;
        g.Manager.CursorState.Update();
        g.Wait();
        return g;
    }

    [RequiresLocalDatsFact]
    public void A_kit_used_from_the_pack_asks_for_a_target_and_the_click_on_yourself_sends_it_holding_the_busy_pointer_to_its_end()
    {
        using var g = Enter();
        Assert.Same(g.Use, g.Manager.ItemUse);
        var before = g.Session.ActionLog.Total;
        var result = g.Use.UseObject(Kit);
        Assert.Equal(ItemUseVerdict.TargetModeEntered, result.Verdict);
        Assert.Equal(UiTargetModeKind.UseTarget, g.Manager.TargetMode.Mode);
        Assert.Equal(Kit, g.Use.TargetingObject);
        Assert.Equal("Choose a target for the Handy Healing Kit", g.Use.LastMessage);
        g.Frames(1);
        Assert.Contains("Choose a target for the Handy Healing Kit", g.Spew.Lines);
        Assert.Equal(g.CursorImage(CursorUseTarget), g.Manager.Cursor.DefaultCursorDid);
        Assert.Equal((14, 14), g.Manager.Cursor.DefaultHotspot);
        Assert.Equal(before, g.Session.ActionLog.Total); // nothing sent yet

        // The figure and the select-self key run the mode on the player (gmPaperDollUI, CPlayerSystem::OnAction 0x1000002A).
        g.Manager.TargetMode.MousePressed();
        Assert.True(g.Manager.TargetMode.Execute(Player));
        var handle = Assert.IsType<ActionHandle>(g.Use.LastHandle);
        Assert.Equal((ActionKind.UseOnTarget, ActionSource.Ui), (handle.Kind, handle.Source));
        Assert.Contains($"item=0x{Kit:X8} target=0x{Player:X8}", handle.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Using the Handy Healing Kit on Tester", g.Use.LastMessage);
        Assert.Equal(1, g.Manager.Busy.Count);
        Assert.Equal(CursorBusy, g.Manager.CursorState.CursorEnum);
        Assert.Equal(0u, g.Use.TargetingObject);

        Assert.True(g.Rig.RunUntil(() => handle.IsCompleted, 5), handle.Summary); // the stand-in's bare UseDone (the kit is not in its pack)
        g.Frames(1);
        Assert.Equal(0, g.Manager.Busy.Count);
        Assert.False(g.Manager.TargetMode.Active);
        Assert.Equal(CursorDefault, g.Manager.CursorState.CursorEnum);
        Assert.Equal(0, g.Use.BusyHolds);
    }

    [RequiresLocalDatsFact]
    public void A_key_on_a_chest_is_sent_and_a_key_on_yourself_or_on_a_wand_is_refused_by_the_client()
    {
        using var g = Enter();
        g.Use.UseObject(Key);
        var result = g.Use.TargetAcquired(Chest);
        Assert.Equal(ItemUseVerdict.Sent, result.Verdict);
        Assert.Equal("Using the Key with the Chest", g.Use.LastMessage);
        Assert.Contains($"target=0x{Chest:X8}", result.Handle!.Summary, StringComparison.OrdinalIgnoreCase);

        g.Wait();
        g.Use.UseObject(Key);
        var sends = g.Use.ToolSends;
        Assert.Equal(Key, g.Use.TargetingObject);
        Assert.Equal(ItemUseVerdict.Refused, g.Use.TargetAcquired(Player).Verdict);
        Assert.Equal("Cannot use the Key on yourself", g.Use.LastMessage);
        Assert.Equal(0u, g.Use.TargetingObject);

        g.Wait();
        g.Use.UseObject(Key);
        Assert.Equal(ItemUseVerdict.Refused, g.Use.TargetAcquired(Wand).Verdict); // TargetType 0x280 (Container, Misc) and a Caster share no bit (the kit, Misc 0x80, would be a target)
        Assert.Equal("Cannot use the Key with the Wand", g.Use.LastMessage);
        Assert.Equal(sends, g.Use.ToolSends);
    }

    [RequiresLocalDatsFact]
    public void An_empty_stone_asks_before_it_drains_a_retained_item_is_refused_and_a_charged_stone_goes_at_once()
    {
        using var g = Enter();
        g.Use.UseObject(EmptyStone);
        var asked = g.Use.TargetAcquired(Wand);
        Assert.Equal(ItemUseVerdict.Confirming, asked.Verdict);
        Assert.Equal("\nAre you sure you want to attempt to destroy your Wand and drain its mana into this stone?", asked.Message);
        var sends = g.Use.ToolSends;
        g.Answer(yes: false);
        Assert.Equal(sends, g.Use.ToolSends);

        g.Wait();
        g.Use.UseObject(EmptyStone);
        g.Use.TargetAcquired(Wand);
        g.Answer(yes: true);
        Assert.Equal(sends + 1, g.Use.ToolSends);

        g.Wait();
        g.Use.UseObject(EmptyStone);
        var retained = g.Use.TargetAcquired(RetainedWand);
        Assert.Equal(ItemUseVerdict.Refused, retained.Verdict);
        Assert.Equal(RetainedLine, retained.Message);

        g.Wait();
        g.Use.UseObject(ChargedStone);
        Assert.Equal(ItemUseVerdict.Sent, g.Use.TargetAcquired(Wand).Verdict);

        g.Wait();
        g.Use.UseObject(EmptyStone);
        Assert.Equal(ItemUseVerdict.Sent, g.Use.TargetAcquired(Player).Verdict); // the fixed glitch: no prompt to destroy "your Tester"
    }

    [RequiresLocalDatsFact]
    public void With_the_retail_flag_the_empty_stone_on_yourself_asks_retails_question()
    {
        using var g = Enter(UiRetailGlitches.TargetUse);
        Assert.True(g.Use.RetailGlitch);
        g.Use.UseObject(EmptyStone);
        var asked = g.Use.TargetAcquired(Player);
        Assert.Equal(ItemUseVerdict.Confirming, asked.Verdict);
        Assert.Contains("destroy your Tester", asked.Message, StringComparison.Ordinal);
        Assert.True(g.Manager.CursorState.RetailThroughWindows);
    }

    [RequiresLocalDatsFact]
    public void Salvage_asks_with_the_hundred_stripped_unless_the_craft_dialog_option_is_on()
    {
        using var g = Enter();
        g.Use.UseObject(Salvage);
        Assert.Equal("Choose a target for the Reed Shark Hide Salvaged Reedshark Hide (100)", g.Use.LastMessage); // GetObjectName: the material's name (the dat's) before a name that does not hold it
        var asked = g.Use.TargetAcquired(Robe);
        Assert.Equal(ItemUseVerdict.Confirming, asked.Verdict);
        Assert.Equal("\nAre you sure you want to apply the Salvaged Reedshark Hide to the Robe? The Robe may be destroyed.", asked.Message);
        g.Answer(yes: true);
        Assert.Equal(1, g.Use.ToolSends);

        g.Wait();
        g.Session.Actions.SetSessionOption(1, 0x80000000, true); // UseCraftSuccessDialog on: the server's question instead
        g.Use.UseObject(Salvage);
        Assert.Equal(ItemUseVerdict.Sent, g.Use.TargetAcquired(Robe).Verdict);
    }

    [RequiresLocalDatsFact]
    public void Plain_uses_send_with_retails_line_and_the_altars_and_the_rare_ask_first()
    {
        using var g = Enter();
        var potion = g.Use.UseObject(Potion);
        Assert.Equal(ItemUseVerdict.Sent, potion.Verdict);
        Assert.Equal((ActionKind.Use, ActionSource.Ui), (potion.Handle!.Kind, potion.Handle.Source));
        Assert.Equal("Using the Potion of Healing", g.Use.LastMessage);
        Assert.Equal(1, g.Use.BusyHolds);

        g.Wait();
        Assert.Equal(ItemUseVerdict.Confirming, g.Use.UseObject(PkAltar).Verdict);
        Assert.Equal(PkAltarConfirmation, g.Use.LastMessage);
        g.Answer(yes: true);
        Assert.Equal("Using the Altar of Bael'Zharon", g.Use.LastMessage);

        g.Wait();
        Assert.Equal(ItemUseVerdict.Confirming, g.Use.UseObject(NpkAltar).Verdict);
        Assert.Equal(NpkAltarConfirmation, g.Use.LastMessage);
        g.Answer(yes: false);

        g.Wait();
        Assert.Equal(ItemUseVerdict.Sent, g.Use.UseObject(Rare).Verdict); // ConfirmVolatileRareUse is off by default
        g.Wait();
        g.Session.Actions.SetSessionOption(2, 0x40000, true);
        Assert.Equal(ItemUseVerdict.Confirming, g.Use.UseObject(Rare).Verdict);
        Assert.Equal(VolatileRareConfirmation, g.Use.LastMessage);
    }

    [RequiresLocalDatsFact]
    public void What_cannot_be_used_gets_retails_line_and_sends_nothing()
    {
        using var g = Enter();
        var uses = g.Use.Uses;
        Assert.Equal("You can't open or close this Door that way", g.Use.UseObject(Door).Message);
        g.Wait();
        Assert.Equal("To attack Drudge Skulker, click on the dove icon first", g.Use.UseObject(Drudge).Message);
        g.Wait();
        g.CombatMode(CombatModes.Magic);
        g.Frames(1);
        Assert.Equal(ItemUseVerdict.Ignored, g.Use.UseObject(Drudge).Verdict); // attackable in a combat mode: nothing
        g.Wait();
        Assert.Equal("The Robe cannot be used", g.Use.UseObject(Robe).Message);
        Assert.Equal(uses, g.Use.Uses);
    }

    [RequiresLocalDatsFact]
    public void The_repeat_guard_a_loose_item_a_left_wield_and_forceUse()
    {
        using var g = Enter();
        Assert.Equal(ItemUseVerdict.Sent, g.Use.UseObject(Potion).Verdict);
        Assert.Equal(ItemUseVerdict.TooSoon, g.Use.UseObject(Potion).Verdict);

        g.Wait();
        var heard = new List<int>();
        var left = g.Use.UseObject(Shield, usingItem: r => { heard.Add(r); return null; });
        Assert.Equal(ItemUseVerdict.Refused, left.Verdict); // result 8 is not short-circuited: the not-useable rules run and UsingItem wields it on the left
        Assert.Equal([(int)UseResult.WieldLeft], heard);

        g.Wait();
        heard.Clear();
        var forced = g.Use.UseObject(Shield, usingItem: r => { heard.Add(r); return null; }, forceUse: true);
        Assert.Empty(heard);
        Assert.Equal("The Buckler cannot be used", forced.Message);

        g.Wait();
        var loose = g.Use.UseObject(Loose);
        Assert.Equal(ItemUseVerdict.UsingItem, loose.Verdict);
        Assert.Equal((int)UseResult.PlaceInPack, loose.UseResult);
        Assert.Equal(ActionKind.PickUp, loose.Handle!.Kind); // PlaceInBackpack
    }

    [RequiresLocalDatsFact]
    public void A_use_that_picks_a_ground_item_up_is_the_outstanding_move_until_the_server_puts_it_in_the_pack()
    {
        // CPlayerSystem::UsingItem's result 2 is PlaceInBackpack (11.6096 0x0055E5E0): ItemHolder::AttemptToPlaceInContainer (0x00588F70) sends through UIAttemptPutInContainer, which records prevRequest.
        using var g = Enter(answerSeconds: 1.0); // the stand-in world refuses a pick-up of an object it did not place, a second later on the rig's clock: the 0x0022 below comes first
        var drops = g.Drops;
        var pick = g.Use.UseObject(Loose);
        Assert.Equal(ItemUseVerdict.UsingItem, pick.Verdict);
        var handle = Assert.IsType<ActionHandle>(pick.Handle);
        Assert.Equal((ActionKind.PickUp, ActionSource.Ui), (handle.Kind, handle.Source));
        Assert.Same(handle, drops.LastMove);
        Assert.False(handle.IsCompleted);

        g.Wait();
        Assert.False(handle.IsCompleted, $"outcome={handle.Outcome}");
        var uses = g.Use.Uses;
        var refused = g.Use.UseObject(Potion);
        Assert.Equal(ItemUseVerdict.Refused, refused.Verdict);
        Assert.Equal(TradeLockText.OneAtATime, refused.Message);
        Assert.Equal(uses, g.Use.Uses);

        g.Put(Loose, Player);
        g.Frames(1);
        Assert.True(handle.IsCompleted, "the pick-up was not confirmed by the 0x0022");
        g.Wait();
        Assert.Equal(ItemUseVerdict.Sent, g.Use.UseObject(Potion).Verdict);
    }

    [RequiresLocalDatsFact]
    public void A_use_waits_for_the_drops_one_outstanding_move_and_a_whole_wield_from_a_use_becomes_that_move()
    {
        // ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest (11.6096 0x0058DE80) reads prevRequest, which the UIAttempt* sends set (UIAttemptWield 0x0058E3C0 for a whole item); UseObject asks it after stamping m_timeLastUsed.
        using var g = Enter();
        var drops = g.Drops;
        Assert.Same(drops, g.Use.Drops); // the S10 seam gives the item use the drop targets' state
        var waiting = new ActionHandle(999_101, ActionKind.MoveToPack, ActionSource.Ui, "MoveToPack (a test's waiting move)", 0);
        drops.SentWield(waiting, splitting: false);
        var uses = g.Use.Uses;

        var refused = g.Use.UseObject(Potion);
        Assert.Equal(ItemUseVerdict.Refused, refused.Verdict);
        Assert.Equal(TradeLockText.OneAtATime, refused.Message);
        Assert.Equal(uses, g.Use.Uses); // nothing sent
        Assert.Equal(ItemUseVerdict.TooSoon, g.Use.UseObject(Potion).Verdict); // the guard was stamped before the test

        Assert.True(waiting.TryComplete(new ActionOutcome(ActionOutcomeKind.Confirmed, 0, "moved"), 1.0, static (_, _) => { }));
        g.Wait();
        Assert.Equal(ItemUseVerdict.Sent, g.Use.UseObject(Potion).Verdict);

        g.Wait();
        var held = g.Use.UseObject(Torch);
        Assert.Equal(ActionKind.Wield, held.Handle?.Kind);
        Assert.Same(held.Handle, drops.LastMove); // AutoWield's UIAttemptWield: the outstanding request now
    }

    [RequiresLocalDatsFact]
    public void A_use_is_refused_while_a_swing_is_under_way_and_allowed_once_its_AttackDone_came()
    {
        // attackInProgress: ClientCombatSystem::HandleCommenceAttackEvent (11.6096 0x0056BA60) sets it, HandleAttackDoneEvent (0x0056D250) clears it on any code, a repeat's {0} too.
        using var g = Enter();
        g.CommenceAttack();
        Assert.True(g.Session.Attack.Commenced);
        var refused = g.Use.UseObject(Potion);
        Assert.Equal(ItemUseVerdict.Refused, refused.Verdict);
        Assert.Equal(TradeLockText.WhileAttacking, refused.Message);

        g.AttackDone(0);
        Assert.Equal(AttackSequenceState.SwingOver, g.Session.Attack.State); // ACE repeats by itself, but the flag is clear
        g.Wait();
        Assert.Equal(ItemUseVerdict.Sent, g.Use.UseObject(Potion).Verdict);
    }

    [RequiresLocalDatsFact]
    public void A_sequences_first_swing_leaves_the_use_ready_since_only_0x01B8_sets_retails_flag()
    {
        // ACE sends 0x01B8 only before a repeat (W/Player_Melee.cs 285-290); ACCWeenieObject::attackInProgress is set only by HandleCommenceAttackEvent (11.6096 0x0056BA60).
        using var g = Enter();
        g.OwnSwing(Drudge);
        Assert.Equal(AttackSequenceState.Started, g.Session.Attack.State);
        Assert.False(g.Session.Attack.Commenced);
        Assert.Equal(ItemUseVerdict.Sent, g.Use.UseObject(Potion).Verdict);

        g.AttackDone(0);
        g.CommenceAttack();
        g.OwnSwing(Drudge);
        Assert.True(g.Session.Attack.Commenced);
        g.Wait();
        Assert.Equal(TradeLockText.WhileAttacking, g.Use.UseObject(Potion).Message);

        g.AttackDone(0x0036);
        Assert.False(g.Session.Attack.Commenced);
    }

    [RequiresLocalDatsFact]
    public void The_toolbar_Use_with_nothing_selected_enters_the_use_mode_and_its_click_uses_the_object()
    {
        using var g = Enter();
        var toolbar = Assert.IsType<GameToolbar>(g.Screen.ToolbarUi);
        g.Screen.SelectionUi!.SelectedProvider = () => 0;
        Assert.IsAssignableFrom<UiButton>(g.Screen.Root!.GetChildRecursive(GameToolbar.UseButtonId)).BroadcastElementMessage(UiMessageIds.ButtonClick);
        g.Frames(1);
        Assert.Equal(UiTargetModeKind.Use, g.Manager.TargetMode.Mode);
        Assert.Equal(12u, g.Manager.CursorState.CursorEnum);
        Assert.Equal((14, 14), g.Manager.Cursor.DefaultHotspot);
        g.Manager.TargetMode.Execute(Potion);
        Assert.Equal("Using the Potion of Healing", g.Use.LastMessage);

        g.Manager.TargetMode.Escape();
        g.Wait();
        g.Screen.SelectionUi!.SelectedProvider = () => Kit;
        g.Frames(1);
        Assert.IsAssignableFrom<UiButton>(g.Screen.Root!.GetChildRecursive(GameToolbar.UseButtonId)).BroadcastElementMessage(UiMessageIds.ButtonClick);
        Assert.Equal(UiTargetModeKind.UseTarget, g.Manager.TargetMode.Mode);
        Assert.Equal(1, toolbar.UseClicks - 1);
    }

    [RequiresLocalDatsFact]
    public void A_shortcut_sends_every_item_through_the_use_and_ends_a_mode_in_progress()
    {
        // gmToolbarUI::UseShortcut (11.6096 0x004BDFE0): with a mode on, the slot's object takes the mode and the mode ends (a slot with no object only ends it); otherwise ItemHolder::UseObject.
        using var g = Enter();
        var uses = g.Sent(ActionKind.Use);
        Assert.True(g.Use.TakeShortcut(Potion, use: true, out var drink));
        Assert.Equal(ActionKind.Use, drink?.Kind);
        Assert.Equal(uses + 1, g.Sent(ActionKind.Use));
        Assert.Equal("Using the Potion of Healing", g.Use.LastMessage);
        Assert.Equal(1, g.Use.BusyHolds);

        g.Wait();
        Assert.True(g.Use.TakeShortcut(Kit, use: true, out var ask));
        Assert.Null(ask);
        Assert.Equal(UiTargetModeKind.UseTarget, g.Manager.TargetMode.Mode);
        Assert.True(g.Use.TakeShortcut(Potion, use: true, out _)); // the mode runs on the slot's item (the kit on a potion is refused) and ends
        Assert.False(g.Manager.TargetMode.Active);
        Assert.Equal("Cannot use the Handy Healing Kit with the Potion of Healing", g.Use.LastMessage);

        g.Wait();
        Assert.True(g.Use.TakeShortcut(Kit, use: true, out _));
        Assert.True(g.Use.TakeShortcut(0, use: true, out var none)); // a spell slot: the mode ends, nothing runs
        Assert.Null(none);
        Assert.False(g.Manager.TargetMode.Active);

        Assert.False(g.Use.TakeShortcut(Kit, use: false, out _)); // the select-only key stays the hotbar's
        Assert.False(g.Use.TakeShortcut(0, use: true, out _)); // no mode and no object: the hotbar's own use (the spell bar's)
        Assert.False(g.Use.TakeShortcut(0x80000FFF, use: true, out _)); // an object the client has no description of: the hotbar's refusal
    }

    [RequiresLocalDatsFact]
    public void A_world_double_click_skips_an_item_the_player_wields()
    {
        using var g = Enter();
        Assert.True(g.Use.IsWieldedByPlayer(WornWand));
        Assert.False(g.Use.IsWieldedByPlayer(Potion));
        Assert.False(g.Use.IsWieldedByPlayer(0));
        Assert.False(g.Use.IsWieldedByPlayer(Player));
    }

    [RequiresLocalDatsFact]
    public void A_use_that_wields_refuses_to_hold_outside_peace_and_a_wield_left_item_takes_the_left_side()
    {
        // CPlayerSystem::UsingItem (11.6096 0x00563D10): AutoWield right for result 3, left for 8; AutoWieldIsLegal (0x0055FAD0) refuses a held non-caster outside peace with its spew line.
        using var g = Enter();
        g.CombatMode(CombatModes.Melee);
        var refused = g.Use.UseObject(Torch);
        Assert.Equal((int)UseResult.Wield, refused.UseResult);
        Assert.Null(refused.Handle);
        Assert.Equal("Cannot hold Torch while in combat", g.Use.LastMessage);

        g.CombatMode(CombatModes.NonCombat);
        g.Wait();
        var held = g.Use.UseObject(Torch);
        Assert.Equal(ActionKind.Wield, held.Handle?.Kind);
        Assert.Contains($"location=0x{(uint)EquipMask.Held:X8}", held.Handle!.Summary, StringComparison.OrdinalIgnoreCase);

        g.Wait();
        var ringUse = g.Use.UseObject(Ring);
        Assert.Equal((int)UseResult.WieldLeft, g.Use.LastUseResult);
        Assert.Equal("The Ring cannot be used", ringUse.Message); // result 8 is not short-circuited: UsingItem wields it, then the not-useable line
        var log = g.Session.ActionLog;
        string? ringWield = null;
        Assert.True(g.Rig.RunUntil(() => (ringWield = Enumerable.Range(0, log.Count).Select(i => log[i]).Where(static e => e.Kind == ActionKind.Wield).Select(static e => e.Summary).LastOrDefault(s => s.Contains($"0x{Ring:X8}", StringComparison.OrdinalIgnoreCase))) is not null, 5), "the ring's wield never reached the log");
        Assert.Contains($"location=0x{(uint)EquipMask.FingerWearLeft:X8}", ringWield, StringComparison.OrdinalIgnoreCase);
    }

    [RequiresLocalDatsFact]
    public void A_use_of_another_player_asks_for_a_trade_from_the_call_the_toolbar_and_the_use_mode_and_never_picks_the_player_up()
    {
        // ItemHolder::DetermineUseResult (11.6096 0x00589290): a player is a container (ItemsCapacity 102, ContainersCapacity 7, as ACE sends every character) that IsComponentPack (0x00589230) does not
        // name, so it is analysed: not owned, not useable (Usable 1), BF_PLAYER and not the player itself: result 5, CPlayerSystem::UsingItem's trade request. Weenie class 1 is ACE's "human".
        using var g = Enter();
        const uint Other = 0x50000088;
        var other = ReducerHarness.Create(Other, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD, 12, 20), name: "Trader");
        g.Create(other with { Weenie = other.Weenie with { WeenieClassId = 1, ItemType = TypeCreature, ObjectDescriptionFlags = DescPlayer, Usable = 1, ItemsCapacity = 102, ContainersCapacity = 7 } });
        Assert.False(g.Manager.Services.ItemMaps!.IsComponentPack(1));
        var asked = new List<uint>();
        g.Use.OpenTrade = id => { asked.Add(id); return true; };
        var pickUps = g.Sent(ActionKind.PickUp);

        var used = g.Use.UseObject(Other);
        Assert.Equal((ItemUseVerdict.UsingItem, (int)UseResult.OpenTrade), (used.Verdict, used.UseResult));
        Assert.Equal([Other], asked);

        g.Wait();
        g.Screen.SelectionUi!.SelectedProvider = () => Other;
        g.Frames(1);
        Assert.IsAssignableFrom<UiButton>(g.Screen.Root!.GetChildRecursive(GameToolbar.UseButtonId)).BroadcastElementMessage(UiMessageIds.ButtonClick); // gmToolbarUI's Use: ClientUISystem::UseObject on the selection
        Assert.Equal([Other, Other], asked);
        Assert.Equal((int)UseResult.OpenTrade, g.Use.LastUseResult);

        g.Wait();
        g.Manager.TargetMode.Set(UiTargetModeKind.Use);
        g.Manager.TargetMode.Execute(Other); // the use mode's click on the player
        Assert.Equal([Other, Other, Other], asked);
        Assert.Equal(pickUps, g.Sent(ActionKind.PickUp));
    }

    [RequiresLocalDatsFact]
    public void A_focus_is_a_component_pack_so_a_loose_one_is_picked_up_even_shaped_as_a_container_and_one_in_the_pack_is_used()
    {
        // The Foci of Strife as ACE's world has it (weenie 15271: ItemType 0x80, Usable 0x38; read-only SELECTs of ace_world.weenie_properties_int); the dats' enum 5 of group 0x10000001 names it a pack.
        using var g = Enter();
        const uint Held = 0x80000D30, Loose = 0x80000E30, Shaped = 0x80000E31, Chest = 0x80000E32;
        Assert.True(g.Manager.Services.ItemMaps!.IsComponentPack(15271));
        g.Create(Item(Held, 15271, "Foci of Strife", 0x80, usable: 0x38));
        g.Create(Item(Loose, 15271, "Foci of Strife", 0x80, container: null, usable: 0x38));
        var shaped = Item(Shaped, 15271, "Foci of Strife", 0x80, container: null, usable: 0x38);
        g.Create(shaped with { Weenie = shaped.Weenie with { ItemsCapacity = 24 } }); // with a capacity, IsComponentPack keeps it out of DetermineUseResult's container test
        var chest = Item(Chest, 5007, "Pack", TypeContainer, container: null);
        g.Create(chest with { Weenie = chest.Weenie with { ItemsCapacity = 24 } }); // the same shape with another weenie class is a container
        g.Frames(1);

        Assert.Equal((int)UseResult.PlaceInPack, g.Use.UseObject(Loose).UseResult);
        g.Wait();
        Assert.Equal((int)UseResult.PlaceInPack, g.Use.UseObject(Shaped).UseResult);
        g.Wait();
        g.Use.UseObject(Chest);
        Assert.Equal((int)UseResult.Useable, g.Use.LastUseResult);
        g.Wait();
        var held = g.Use.UseObject(Held);
        Assert.Equal((ItemUseVerdict.Sent, (int)UseResult.Useable), (held.Verdict, g.Use.LastUseResult));
        Assert.Equal("Using the Foci of Strife", g.Use.LastMessage);
    }

    [RequiresLocalDatsFact]
    public void The_trade_salvage_and_game_results_go_to_their_seams_hooks_and_a_missing_hook_is_a_named_todo()
    {
        using var g = Enter();
        var ust = Item(0x80000D20, 20646, "Ust", TypeTinkeringTool);
        g.Create(ust);
        var board = Item(0x80000E20, 20647, "Chess Board", TypeGameboard, container: null, description: DescStuck);
        g.Create(board);
        Assert.NotNull(g.Use.BeginGame); // the mini-game page's seam attaches it (GamePanels.S24.cs); withdrawn here, the result is the named TODO
        g.Use.BeginGame = null;
        g.Use.UseObject(0x80000E20);
        Assert.Contains(g.Rig.Log.Lines, static l => l.Contains("TODO(target-use-begin-game)", StringComparison.Ordinal));
        var asked = new List<uint>();
        g.Use.BeginGame = id => { asked.Add(id); return true; };
        g.Wait();
        Assert.Equal(ItemUseVerdict.UsingItem, g.Use.UseObject(0x80000E20).Verdict);
        Assert.Equal([0x80000E20u], asked);
    }

    [RequiresLocalDatsFact]
    public void A_use_refused_offline_releases_the_busy_count_and_dispose_resets_everything()
    {
        using var g = Enter(inWorld: false);
        var use = g.Use;
        var result = use.UseObject(Potion);
        Assert.True(g.Rig.RunUntil(() => result.Handle!.IsCompleted, 5));
        Assert.Equal(0, g.Manager.Busy.Count); // refused (not in the world): the hold went with it

        var automation = g.Session.Actions.Use(Potion, ActionSource.Automation);
        Assert.Equal(0, g.Manager.Busy.Count); // the automation's uses do not raise it

        g.Wait();
        use.UseObject(Kit);
        Assert.True(g.Manager.TargetMode.Active);
        use.Dispose();
        Assert.False(g.Manager.TargetMode.Active);
        Assert.Null(g.Manager.ItemUse);
        Assert.False(g.Manager.CursorState.Enabled);
        Assert.Equal(CursorDefault, g.Manager.CursorState.CursorEnum);
        _ = automation;
    }

    [RequiresLocalDatsFact]
    public void A_UseDone_with_a_code_shows_retails_line_and_leaves_the_session_chat_alone()
    {
        using var g = Enter();
        var chat = g.Session.State.Chat.Count;
        g.UseDone(0x001D); // YoureTooBusy
        g.Frames(1);
        Assert.True(WeenieErrorText.TryFormat(0x001D, null, out _, out var text));
        Assert.Equal(chat, g.Session.State.Chat.Count);
        var shown = g.Spew.Lines.Contains(text) || g.Screen.Chat!.Windows.Any(w => w.LogText.Contains(text, StringComparison.Ordinal));
        Assert.True(shown == WeenieErrorText.RetailShows(0x001D), text);
    }

    [RequiresLocalDatsFact]
    public void The_pointer_reads_the_cell_or_the_world_under_it()
    {
        using var g = Enter();
        var state = g.Manager.CursorState;
        state.WorldHover = (_, _) => Drudge;
        g.Use.UseObject(Kit);

        // Over the world (no window under the mouse): the drudge is a creature, so the kit may be used on it.
        var (x, y) = FreeSpot(g);
        g.Manager.Input.MouseMove(x, y);
        g.Frames(1);
        Assert.Equal(Drudge, state.FoundObject);
        Assert.Equal(CursorUseTargetCompatible, state.CursorEnum);

        state.WorldHover = (_, _) => Hidden; // UiHidden: no object
        g.Frames(1);
        Assert.Equal(0u, state.FoundObject);
        Assert.Equal(CursorUseTarget, state.CursorEnum);

        state.WorldHover = (_, _) => Chest; // a container: not the kit's target type
        g.Frames(1);
        Assert.Equal(CursorUseTargetIncompatible, state.CursorEnum);

        // Over a window that is not an item cell: no object by default.
        var toolbar = g.Screen.Root!.GetChildRecursive(GameToolbar.UseButtonId)!;
        g.Manager.Input.MouseMove((toolbar.ScreenBox.X0 + toolbar.ScreenBox.X1) / 2, (toolbar.ScreenBox.Y0 + toolbar.ScreenBox.Y1) / 2);
        g.Frames(1);
        Assert.Equal(0u, state.FoundObject);

        g.Manager.TargetMode.Escape();
        g.CombatMode(CombatModes.Magic);
        g.Frames(1);
        Assert.Equal(5u, state.CursorEnum); // the magic pointer, at once (SetCombatMode calls UpdateCursorState)
    }

    [RequiresLocalDatsFact]
    public void A_pack_double_click_on_the_kit_enters_the_mode_and_on_the_potion_uses_it_through_the_page()
    {
        using var g = Enter();
        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Screen.Root!.GetChildRecursive(0x100001B1))));
        g.Frames(14);
        var list = g.Page.PackList;
        var kit = list.FindItem(Kit) ?? throw new InvalidOperationException("no kit cell");
        g.Manager.Input.MouseMove(kit.ScreenBox.X0 + 5, kit.ScreenBox.Y0 + 5);
        g.Manager.Input.MouseButton(UiMouseButton.Left, down: true, doubleClick: true);
        g.Manager.Input.MouseButton(UiMouseButton.Left, down: false);
        g.Frames(1);
        Assert.Equal(UiTargetModeKind.UseTarget, g.Manager.TargetMode.Mode); // the double click's press does not end the mode it entered
        Assert.Equal(Kit, g.Use.TargetingObject);
        Assert.Equal(Kit, g.Manager.CursorState.FoundObject); // over the kit's own cell
        Assert.Equal(CursorUseTargetIncompatible, g.Manager.CursorState.CursorEnum); // a kit on a kit: TargetType 0x10 and ItemType 0x80 share no bit

        g.Manager.TargetMode.Escape();
        g.Wait();
        var potion = list.FindItem(Potion) ?? throw new InvalidOperationException("no potion cell");
        g.Manager.Input.MouseMove(potion.ScreenBox.X0 + 5, potion.ScreenBox.Y0 + 5);
        g.Manager.Input.MouseButton(UiMouseButton.Left, down: true, doubleClick: true);
        g.Manager.Input.MouseButton(UiMouseButton.Left, down: false);
        g.Frames(1);
        Assert.Equal(ActionKind.Use, g.Page.LastUse!.Kind);
        Assert.Equal("Using the Potion of Healing", g.Use.LastMessage);
    }

    private static (int X, int Y) FreeSpot(Game g)
    {
        var (w, h) = g.Manager.DisplaySize;
        for (var y = 40; y < h - 40; y += 20)
        {
            for (var x = 40; x < w - 40; x += 20)
            {
                g.Manager.Input.MouseMove(x, y);
                if (g.Manager.Input.IsMouseOverWorld)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("no spot over the 3D view");
    }
}
