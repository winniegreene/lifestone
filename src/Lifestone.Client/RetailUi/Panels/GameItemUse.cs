using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;
using static Lifestone.Client.RetailUi.Core.ItemUseRules;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// Retail's <c>ItemHolder</c>, the UI's use of objects and of one object on another (docs/retail-ui.md, "Using one item on another"): <c>UseObject</c> (11.6096 0x005898B0),
/// <c>TargetAcquired</c> (0x00589D20), <c>IsTargetCompatibleWithTargetingObject</c> (0x00588EA0), the use confirmations (<c>ClientUISystem::UsageConfirmation_PKAltar</c> 0x005671C0, <c>_NPKAltar</c> 0x005673B0,
/// <c>_VolatileRare</c> 0x005675A0, <c>TargetedUsageConfirmation_ManaStone</c> 0x00566EE0, <c>_Salvage</c> 0x00567790), what <c>CPlayerSystem::UsingItem</c> (0x00563D10) does with a use's result, and the busy
/// count's use holds and failure lines (<c>Handle_Item__UseDone</c> 0x005656A0). The rules themselves are <see cref="ItemUseRules"/>'s.
/// </summary>
/// <remarks>
/// <para><b>Wiring.</b> Built by <c>GamePanels.S01.cs</c> and registered on the inventory page (retail's ItemHolder is the inventory's use logic) so the shell disposes it; it has no page of its own. It attaches
/// itself to <see cref="UiElementManager.ItemUse"/>, where the target mode, the item lists' double click, the toolbar, the hotbar, the paperdoll figure and the world click reach it, and sets the pointer's
/// session facts on <see cref="UiCursorState"/> (the combat mode, the target test, the UiHidden filter; <c>OnBeginCharacterSession</c>). Disposing it is <c>OnEndCharacterSession</c> (0x00565870).</para>
/// <para><b>Deviations</b> (documented): the busy count pairs each UI use with its own end (the handle's completion: its UseDone, a refusal or the timeout) instead of retail's one decrement per UseDone, since
/// the automation's uses (not ItemHolder's) bring UseDones too; <c>UsingItem</c>'s container rules (an owned pack opens, a not-owned useable container becomes the ground object) are what the server's ViewContents
/// already makes of the use, so no client send stands for them.</para>
/// <para><b>One guard, one readiness.</b> The 0.2 s repeat guard is retail's <c>ItemHolder::m_timeLastUsed</c>, kept here: every UI use reaches this class (the lists, the keys, the toolbar, the hotbar, the world
/// click), a salvage tool's too, whose result 6 opens the window after the guard. The readiness test is <see cref="GamePlaceRules.ReadyForUiMove"/> over the drops' <see cref="Drops"/>.</para>
/// <para>Game thread only.</para>
/// </remarks>
public sealed class GameItemUse : IGamePanel, IUiItemUse, IDisposable
{
    /// <summary>The seconds between two uses (<c>ItemHolder::m_timeLastUsed</c> + 0.2 in <c>UseObject</c>).</summary>
    public const double RepeatSeconds = 0.2;

    private static readonly PlayerOptionDef CraftDialogOption = PlayerOptionTable.All.First(static o => o.Name == "UseCraftSuccessDialog");
    private static readonly PlayerOptionDef VolatileRareOption = PlayerOptionTable.All.First(static o => o.Name == "ConfirmVolatileRareUse");

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiNoticeRouter? _notices;
    private readonly ILogSink _log;
    private readonly Lifestone.Data.Dat.ItemEnumMaps? _maps;
    private readonly Func<uint, string?> _materialName;
    private readonly List<ActionHandle> _holds = new(4);
    private readonly Action<ActionHandle> _release;
    private readonly IDisposable _useDone;
    private readonly IDisposable _combat;
    private double _lastUsed = double.NegativeInfinity;
    private bool _disposed;

    private GameItemUse(UiLoginContext context)
    {
        _manager = context.Manager;
        _session = context.Session;
        _notices = context.Notices;
        _log = _manager.Services.Log;
        _maps = _manager.Services.ItemMaps;
        _materialName = _manager.Services.MaterialName;
        _release = Release;
        RetailGlitch = (_manager.Services.RetailGlitches & UiRetailGlitches.TargetUse) != 0;
        _manager.ItemUse = this;
        var cursor = _manager.CursorState;
        cursor.CombatMode = CombatModeNow;
        cursor.TargetCompatible = IsTargetCompatible;
        cursor.Findable = Findable;
        cursor.RetailThroughWindows = RetailGlitch;
        cursor.Enabled = true;
        _useDone = _session.Events.Subscribe<UseDone>(OnUseDone);
        _combat = _session.Events.Subscribe<CombatModeChanged>(OnCombatModeChanged);
        cursor.Update(); // OnBeginCharacterSession
    }

    /// <summary>Makes the item use (the factory <c>GamePanels.S01.cs</c> queues).</summary>
    public static GameItemUse Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        return new GameItemUse(panels.Context);
    }

    /// <summary>A use in a rig with no shell (tests).</summary>
    public static GameItemUse ForContext(UiLoginContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new GameItemUse(context);
    }

    /// <inheritdoc/>
    public uint PanelId => GameInventoryPage.Panel;

    /// <summary><c>--retail-target-use</c>: the empty stone on the player asks its question, and the pointer searches the world behind windows.</summary>
    public bool RetailGlitch { get; }

    /// <inheritdoc/>
    public uint TargetingObject { get; private set; }

    /// <summary>Whether an item is in the secure trade window (<c>GamePanels.S14.cs</c> sets it); null reads no.</summary>
    public Func<uint, bool>? InTrade { get; set; }

    /// <summary><c>UsingItem</c>'s result 5, another player: open trade negotiations (<c>GamePanels.S14.cs</c> sets it). Null: a named TODO.</summary>
    public Func<uint, bool>? OpenTrade { get; set; }

    /// <summary><c>UsingItem</c>'s result 6, an owned Ust: <c>CM_Inventory::SendNotice_OpenSalvagePanel</c> (<c>GamePanels.S13.cs</c> sets it). Null: a named TODO.</summary>
    public Func<uint, bool>? OpenSalvagePanel { get; set; }

    /// <summary><c>UsingItem</c>'s result 7, a game board: <c>CM_Game::SendNotice_BeginGame</c> (<c>GamePanels.S24.cs</c> sets it). Null: a named TODO.</summary>
    public Func<uint, bool>? BeginGame { get; set; }

    /// <summary>
    /// What the drop targets share (<c>GamePanels.S10.cs</c> sets it): its <see cref="GameDropState.LastMove"/> is retail's one outstanding inventory request, which <see cref="UseObject"/> asks before a use and a wield
    /// from a use records. Null: no UI move is ever outstanding.
    /// </summary>
    public GameDropState? Drops { get; set; }

    /// <summary>
    /// <c>UsingItem</c>'s result 2, an item on the ground or in a container the player does not own: <c>CPlayerSystem::PlaceInBackpack</c> (11.6096 0x0055E5E0), whose send is recorded as the outstanding request
    /// (<c>GamePanels.S10.cs</c> sets it to the drops' <see cref="GameDrops.PlaceInBackpack"/>). Null: a plain pick-up and a named TODO.
    /// </summary>
    public Func<uint, ActionHandle?>? PlaceInBackpack { get; set; }

    /// <summary>Uses sent (0x0036 and 0x0035 together).</summary>
    public int Uses { get; private set; }

    /// <summary>Tool sends (0x0035).</summary>
    public int ToolSends { get; private set; }

    /// <summary>Times the use-target mode was entered.</summary>
    public int TargetModesEntered { get; private set; }

    /// <summary>Client refusals (a line shown, nothing sent).</summary>
    public int Refusals { get; private set; }

    /// <summary>Confirmation dialogs opened.</summary>
    public int Confirmations { get; private set; }

    /// <summary>The last line this use showed.</summary>
    public string? LastMessage { get; private set; }

    /// <summary>The last use sent, or null.</summary>
    public ActionHandle? LastHandle { get; private set; }

    /// <summary>The last <c>DetermineUseResult</c> computed, or -1.</summary>
    public int LastUseResult { get; private set; } = -1;

    /// <summary>The dialog id of the open confirmation, or 0.</summary>
    public uint OpenDialog { get; private set; }

    /// <summary>When the 0.2 s repeat guard lets the next use through, on the manager's clock (<see cref="UiElementManager.Now"/>).</summary>
    public double ReadyAt => _lastUsed + RepeatSeconds;

    /// <summary>The UI uses holding the busy count now.</summary>
    public int BusyHolds => _holds.Count;

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <inheritdoc/>
    public ItemUseResult UseObject(uint item, bool targetIsSelected = false, uint selected = 0, Func<int, ActionHandle?>? usingItem = null, bool forceUse = false)
    {
        if (_disposed || !TryFacts(item, out var o))
        {
            return new ItemUseResult(ItemUseVerdict.Ignored);
        }

        var now = _manager.Now;
        if (now < _lastUsed + RepeatSeconds)
        {
            return new ItemUseResult(ItemUseVerdict.TooSoon);
        }

        _lastUsed = now; // stamped before the readiness and vendor tests, as retail
        if (NotReady() is { } notReady)
        {
            return Refuse(notReady);
        }

        if (_session.State.Vendor is { } vendor && vendor.Vendor != 0 && o.ContainerId == vendor.Vendor)
        {
            return new ItemUseResult(ItemUseVerdict.Ignored); // an item in the open vendor is never used
        }

        var player = Player;
        if (!forceUse)
        {
            var result = DetermineUseResult(o, player, _session.State.Containers.ViewedGuid);
            LastUseResult = (int)result;
            if (result is >= UseResult.PlaceInPack and <= UseResult.BeginGame)
            {
                return new ItemUseResult(ItemUseVerdict.UsingItem, Dispatch(item, o, result, usingItem, afterSend: false), (int)result);
            }
        }

        if (InTrade?.Invoke(item) == true)
        {
            return Refuse(Format("You cannot use the {0} because you are trading it", Name(o)));
        }

        if (o.WielderId == 0 && LeastLimitedSourceUse(o.Usable) == UsableWielded)
        {
            return Refuse(Format("You must wield the {0} to use it", Name(o)));
        }

        if (IsTargeted(o.Usable))
        {
            if (!targetIsSelected)
            {
                TargetingObject = item;
                _manager.TargetMode.Set(UiTargetModeKind.UseTarget);
                TargetModesEntered++;
                Show(ChooseTargetLine(Name(o)));
                return new ItemUseResult(ItemUseVerdict.TargetModeEntered, Message: LastMessage);
            }

            if (selected == 0)
            {
                return Refuse(Format("Select your target before using the {0}", Name(o)));
            }

            if (!TryFacts(selected, out var target) || !CompatibleShown(o, target))
            {
                return new ItemUseResult(ItemUseVerdict.Refused, Message: LastMessage);
            }

            var tool = SendTool(item, selected);
            AfterSend(item, usingItem, forceUse);
            return new ItemUseResult(ItemUseVerdict.Sent, tool, Message: LastMessage);
        }

        if (IsUseable(o.Usable))
        {
            if ((o.Description & DescPkSwitch) != 0)
            {
                return Confirm(PkAltarConfirmation, () => SendPlain(item, o, usingItem, forceUse));
            }

            if ((o.Description & DescNpkSwitch) != 0)
            {
                return Confirm(NpkAltarConfirmation, () => SendPlain(item, o, usingItem, forceUse));
            }

            if ((o.Description & DescVolatileRare) != 0 && OptionOn(VolatileRareOption))
            {
                return Confirm(VolatileRareConfirmation, () => SendPlain(item, o, usingItem, forceUse));
            }

            var handle = SendPlain(item, o, usingItem, forceUse);
            return new ItemUseResult(ItemUseVerdict.Sent, handle, Message: LastMessage);
        }

        // Not useable: UsingItem runs (a WieldLeft item wields on the left), then the line.
        AfterSend(item, usingItem, forceUse);
        if (item == player)
        {
            return new ItemUseResult(ItemUseVerdict.Ignored);
        }

        if ((o.Description & DescDoor) != 0)
        {
            return Refuse(Format("You can't open or close this {0} that way", Name(o)));
        }

        var attackable = TryFacts(player, out var me) ? IsAttackable(o, me) : IsAttackable(o, o with { Guid = player });
        var peace = CombatModeNow() == CombatNonCombat;
        if (attackable && peace)
        {
            return Refuse(Format("To attack {0}, click on the dove icon first", Name(o)));
        }

        return !attackable || peace ? Refuse(Format("The {0} cannot be used", Name(o))) : new ItemUseResult(ItemUseVerdict.Ignored);
    }

    /// <inheritdoc/>
    public ItemUseResult TargetAcquired(uint target)
    {
        var toolId = TargetingObject;
        TargetingObject = 0;
        if (_disposed || !TryFacts(toolId, out var tool) || !TryFacts(target, out var on))
        {
            return new ItemUseResult(ItemUseVerdict.Ignored);
        }

        if (!CompatibleShown(tool, on))
        {
            return new ItemUseResult(ItemUseVerdict.Refused, Message: LastMessage);
        }

        if ((tool.ItemType & TypeManaStone) != 0 && (tool.UiEffects & UiEffectsMagical) == 0)
        {
            // TargetAcquired tests bit 1 of the stone's weenie word at offset 228, which is _effects (UiEffects): 216 is _useability, 220 _targetType and 224 the float _useRadius, read as a range by
            // three 11.4186 call sites. ACE agrees: the charged stones 4612 and 4613 carry UiEffects 1 and the empty 2434, 2435 and 27331 none (weenie_properties_int type 18).
            if ((on.Description & DescRetained) != 0)
            {
                Refusals++;
                LastMessage = RetainedLine;
                Display(0, RetainedLine); // a chat line (type 0), not the spew box
                return new ItemUseResult(ItemUseVerdict.Refused, Message: RetainedLine);
            }

            if (target != Player || RetailGlitch)
            {
                var text = ManaStoneConfirmation(on.Name);
                return Confirm(text, () => SendTool(toolId, target));
            }
        }
        else if (!OptionOn(CraftDialogOption) && (tool.ItemType & TypeTinkeringMaterial) != 0)
        {
            var text = SalvageConfirmation(tool.Name, on.Name);
            return Confirm(text, () => SendTool(toolId, target));
        }

        var handle = SendTool(toolId, target);
        AfterSend(toolId, null, forceUse: false);
        return new ItemUseResult(ItemUseVerdict.Sent, handle, Message: LastMessage);
    }

    /// <inheritdoc/>
    public bool IsTargetCompatible(uint target) =>
        TargetingObject != 0 && TryFacts(TargetingObject, out var tool) && TryFacts(target, out var on) && Compatible(tool, on, Player, InTrade?.Invoke(target) == true, false, _materialName, out _, out _);

    /// <inheritdoc/>
    /// <remarks>The automation's <c>ActionApi.UseShortcut</c> routing is unchanged; this is the person's click and key only.</remarks>
    public bool TakeShortcut(uint item, bool use, out ActionHandle? handle)
    {
        handle = null;
        if (_manager.TargetMode.RunOnShortcut(item))
        {
            return true;
        }

        if (!use || item == 0 || !TryFacts(item, out _))
        {
            return false;
        }

        handle = UseObject(item).Handle;
        return true;
    }

    /// <inheritdoc/>
    public bool IsWieldedByPlayer(uint item) => Player != 0 && TryFacts(item, out var o) && o.WielderId == Player;

    /// <summary>OnEndCharacterSession: the mode and the tool go, this use's busy holds are released, the pointer is reset and the item use detached.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _useDone.Dispose();
        _combat.Dispose();
        _manager.TargetMode.Set(UiTargetModeKind.None);
        TargetingObject = 0;
        foreach (var handle in _holds)
        {
            handle.Completed -= _release;
            _manager.Busy.Decrement();
        }

        _holds.Clear();
        var cursor = _manager.CursorState;
        cursor.Enabled = false;
        cursor.CombatMode = null;
        cursor.TargetCompatible = null;
        cursor.Findable = null;
        if (ReferenceEquals(_manager.ItemUse, this))
        {
            _manager.ItemUse = null;
        }

        cursor.Reset();
    }

    private uint Player => _session.State.Self.Guid;

    private static string Format(string format, string name) => ItemUseRules.Format(format, name);

    private string Name(in UseObjectFacts o) => ObjectName(o, _materialName);

    private int CombatModeNow() => _session.State.Self.Qualities.CombatMode is var mode and not 0 ? mode : CombatNonCombat;

    private bool OptionOn(PlayerOptionDef option)
    {
        var q = _session.State.Self.Qualities;
        var word = option.Word == 1 ? q.CharacterOptions1 : q.CharacterOptions2;
        return (word & option.Mask) != 0;
    }

    private bool Findable(uint guid) => _session.State.Objects.TryGet(guid, out var o) && (o.DescriptionFlags & DescUiHidden) == 0;

    private bool IsComponentPack(uint weenieClassId)
    {
        if (_maps is { ComponentPacksResolved: true } maps)
        {
            return maps.IsComponentPack(weenieClassId);
        }

        _manager.LogOnce("target-use:packs", LogSeverity.Warning, "TODO(target-use-component-packs): ACCWeenieObject::IsComponentPack (11.6096 0x00589230) reads the dat map of group 0x10000001 enum 5, which is not attached here; no object counts as a component pack");
        return false;
    }

    /// <summary><c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest(0)</c> (0x0058DE80), which <c>UseObject</c> asks after the repeat guard: retail's line, or null when ready.</summary>
    private string? NotReady() => GamePlaceRules.ReadyForUiMove(_session, Drops?.LastMove, out var line) ? null : line;

    private bool TryFacts(uint guid, out UseObjectFacts facts)
    {
        facts = default;
        var state = _session.State;
        if (guid == 0 || !state.Objects.TryGet(guid, out var obj))
        {
            return false;
        }

        var w = obj.UseFields();
        var self = state.Self;
        var place = self.Inventory.Find(guid);
        var container = place.Kind switch
        {
            InventoryPlaceKind.MainPack or InventoryPlaceKind.SidePack => self.Guid,
            InventoryPlaceKind.InSidePack => place.Container,
            InventoryPlaceKind.Equipped => 0u,
            _ => w.ContainerId,
        };
        if (!place.Held && container == 0 && state.Containers.Viewed is { } viewed)
        {
            var entries = viewed.Entries;
            for (var i = 0; i < entries.Count; i++)
            {
                if (entries[i].Guid == guid)
                {
                    container = viewed.Guid;
                    break;
                }
            }
        }

        var equipped = place.Kind == InventoryPlaceKind.Equipped;
        var wielder = equipped ? self.Guid : place.Held ? 0u : w.WielderId;
        var location = equipped ? place.Location : place.Held ? 0u : w.Location;
        var owned = guid == self.Guid || place.Held;
        facts = new UseObjectFacts(
            guid, w.Name, w.PluralName, w.StackSize, w.ItemType, w.Description, w.Usable, w.TargetType, w.UiEffects, container, wielder, location, w.ValidLocations,
            w.CombatUse, w.ItemsCapacity, w.ContainersCapacity, w.PetOwner, w.MaterialType, owned, IsComponentPack(w.WeenieClassId));
        return true;
    }

    /// <summary><c>TargetCompatibleWithObject(target, tool, quiet: false, showUse: true)</c>: the refusal or the "Using the ..." line goes to the spew box.</summary>
    private bool CompatibleShown(in UseObjectFacts tool, in UseObjectFacts target)
    {
        if (!Compatible(tool, target, Player, InTrade?.Invoke(target.Guid) == true, true, _materialName, out var refusal, out var useLine))
        {
            if (refusal is not null)
            {
                Refusals++;
                Show(refusal);
            }

            return false;
        }

        Show(useLine!);
        return true;
    }

    private ActionHandle? SendPlain(uint item, UseObjectFacts o, Func<int, ActionHandle?>? usingItem, bool forceUse)
    {
        var handle = _session.Actions.Use(item, ActionSource.Ui); // CM_Inventory::Event_UseEvent
        Sent(handle);
        AfterSend(item, usingItem, forceUse);
        Show(IsCreature(o) ? "Approaching " + Name(o) : "Using the " + Name(o));
        return handle;
    }

    private ActionHandle SendTool(uint tool, uint target)
    {
        var handle = _session.Actions.UseOnTarget(tool, target, ActionSource.Ui); // CM_Inventory::Event_UseWithTargetEvent
        ToolSends++;
        Sent(handle);
        return handle;
    }

    /// <summary>A use went out: the busy count rises until that use ends (the deviation in the remarks).</summary>
    private void Sent(ActionHandle handle)
    {
        Uses++;
        LastHandle = handle;
        if (handle.IsCompleted)
        {
            return;
        }

        _holds.Add(handle);
        handle.Completed += _release;
        _manager.Busy.Increment();
    }

    private void Release(ActionHandle handle)
    {
        handle.Completed -= _release;
        if (_holds.Remove(handle))
        {
            _manager.Busy.Decrement();
        }
    }

    /// <summary><c>UsingItem</c> after a send or a not-useable use: <c>DetermineUseResult</c> again (unless forced); a WieldLeft item still not wielded wields on the left.</summary>
    private void AfterSend(uint item, Func<int, ActionHandle?>? usingItem, bool forceUse)
    {
        if (forceUse || !TryFacts(item, out var o))
        {
            return;
        }

        var result = DetermineUseResult(o, Player, _session.State.Containers.ViewedGuid);
        if (result is UseResult.Wield or UseResult.AutoSort or UseResult.WieldLeft)
        {
            Dispatch(item, o, result, usingItem, afterSend: true);
        }
    }

    /// <summary><c>CPlayerSystem::UsingItem</c>'s actions on a use result.</summary>
    private ActionHandle? Dispatch(uint item, in UseObjectFacts o, UseResult result, Func<int, ActionHandle?>? usingItem, bool afterSend)
    {
        switch (result)
        {
            case UseResult.PlaceInPack:
                return usingItem?.Invoke((int)result) ?? PlaceInPack(item);
            case UseResult.Wield or UseResult.AutoSort or UseResult.WieldLeft:
                if (usingItem?.Invoke((int)result) is { } own)
                {
                    return own;
                }

                // AutoWield (0x005617D0; right side for 3, left for 8) and AutoSort (0x00561710, which calls AutoWield quietly on the right): the first free valid location, unless
                // AutoWieldIsLegal (0x0055FAD0) refuses to hold it outside peace (its line in the spew box, type 0x1A; none for AutoSort's quiet call).
                if (o.ValidLocations != 0)
                {
                    if (GameInventoryPage.HoldRefused(_session.State.Self.Qualities.CombatMode, o.ValidLocations, o.ItemType))
                    {
                        if (result != UseResult.AutoSort)
                        {
                            Refuse("Cannot hold " + o.Name + " while in combat");
                        }

                        return null;
                    }

                    var slot = WieldSlotChoice.Choose(_session.State.Self.Inventory, o.ValidLocations, preferLeft: result == UseResult.WieldLeft);
                    var wield = _session.Actions.Wield(item, (EquipMask)slot, ActionSource.Ui);
                    Drops?.SentWield(wield, splitting: false); // ACCWeenieObject::UIAttemptWield (0x0058E3C0) records the whole item's GetAndWieldItem as the outstanding request
                    return wield;
                }

                return afterSend ? null : _session.Actions.Use(item, ActionSource.Ui);
            case UseResult.OpenTrade:
                return Hook(OpenTrade, item, "target-use-open-trade", "GamePanels.S14.cs", "trade negotiations with another player");
            case UseResult.OpenSalvage:
                return Hook(OpenSalvagePanel, item, "target-use-salvage-panel", "GamePanels.S13.cs", "the salvage panel for an owned Ust");
            case UseResult.BeginGame:
                return Hook(BeginGame, item, "target-use-begin-game", "GamePanels.S24.cs", "a game on the board");
            default:
                return null;
        }
    }

    private ActionHandle? PlaceInPack(uint item)
    {
        if (PlaceInBackpack is { } place)
        {
            return place(item);
        }

        _manager.LogOnce("target-use:place-in-backpack", LogSeverity.Warning, "TODO(target-use-place-in-backpack): CPlayerSystem::UsingItem's result 2 is PlaceInBackpack, which the hook GamePanels.S10.cs sets; it is missing, so a plain pick-up goes and no outstanding request is recorded");
        return _session.Actions.PickUp(item, 0, 0, ActionSource.Ui);
    }

    private ActionHandle? Hook(Func<uint, bool>? hook, uint item, string todo, string seam, string what)
    {
        if (hook is null || !hook(item))
        {
            _manager.LogOnce("target-use:" + todo, LogSeverity.Warning, $"TODO({todo}): CPlayerSystem::UsingItem opens {what} here; the hook {seam} sets is missing or declined, so nothing opens");
        }

        return null;
    }

    private ItemUseResult Confirm(string text, Func<ActionHandle?> onYes)
    {
        Confirmations++;
        LastMessage = text;
        var data = UiDialogData.Of(UiDialogType.Confirmation, UiStringRef.FromLiteral(text));
        OpenDialog = _manager.Dialogs.MakeCallbackDialog(data, answer =>
        {
            OpenDialog = 0;
            if (!_disposed && answer.ConfirmationResponse == true)
            {
                onYes(); // UsageCallback (0x005668C0) / TargetedUsageCallback (0x00566700): the send and the busy count
            }
        });
        return new ItemUseResult(ItemUseVerdict.Confirming, Message: text);
    }

    private ItemUseResult Refuse(string line)
    {
        Refusals++;
        Show(line);
        return new ItemUseResult(ItemUseVerdict.Refused, Message: line);
    }

    private void Show(string line)
    {
        LastMessage = line;
        Display(UiNoticeRouter.SpewBoxTextType, line); // ECM_UI::SendNotice_DisplayStringInfo(0x1A, ...)
    }

    private void Display(int textType, string text)
    {
        if (_notices is null)
        {
            _manager.LogOnce("target-use:notices", LogSeverity.Warning, "ItemHolder: the shell has no notice router; the use lines are only logged");
            _log.Info(UiElementManager.Category, "item use: " + text);
            return;
        }

        _notices.DisplayStringInfo(textType, UiStringRef.FromLiteral(text));
    }

    /// <summary><c>Handle_Item__UseDone</c>: a UseDone with a code shows the code's line (<c>ClientCommunicationSystem::HandleFailureEvent</c> 0x00572760); display only.</summary>
    private void OnUseDone(in UseDone e)
    {
        if (e.WeenieError != 0 && WeenieErrorText.RetailShows(e.WeenieError) && WeenieErrorText.TryFormat(e.WeenieError, null, out var type, out var text))
        {
            Display(type, text);
        }
    }

    /// <summary><c>ClientCombatSystem::SetCombatMode</c> (0x0056CB80) calls <c>UpdateCursorState</c> after the mode changes.</summary>
    private void OnCombatModeChanged(in CombatModeChanged e) => _manager.CursorState.Update();
}
