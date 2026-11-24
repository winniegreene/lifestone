using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.RetailUi.Selection;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;
using Lifestone.Data.World;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The world keys retail's <c>CPlayerSystem</c> (maps 0x10000007 and 0x10000008, <c>CPlayerSystem::OnAction</c> 11.6096 0x00562600) and <c>ClientUISystem</c> (map 0x10000009,
/// <c>ClientUISystem::OnAction</c> 0x00565930) answer: keyboard selection, the previous selection, place in inventory, give and drop, the option toggles, Escape's chain, use, examine, the
/// screenshot, help and the compass; and the selection's range watch (<c>CPlayerSystem::RecvNotice_SetSelectedItem</c> 0x00561490). Docs/retail-ui.md section 10.1.
/// </summary>
/// <remarks>The rules are <see cref="KeyboardSelectionRules"/> and <see cref="WorldEscapeRules"/>, and the placement keys' are the stack wiring's (<see cref="Placement"/>, <see cref="GamePlaceRules"/>); this class reads the state
/// for them, acts, and logs each decision.</remarks>
public sealed class GameWorldKeys : IInputActionSink, IDisposable
{
    /// <summary>The log category.</summary>
    public const string Category = "keys";

    /// <summary>How often the selection's range watch runs, in seconds (<c>CPlayerSystem::CalculateObjectRangeChecks</c> 0x005600D0).</summary>
    public const double RangeCheckSeconds = 1.0;

    private readonly UiLoginContext _context;
    private readonly GamePlayScreen _screen;
    private readonly IGameSessionView _session;
    private readonly ILogSink _log;
    private readonly HashSet<uint> _openedCorpses = [];
    private readonly HashSet<string> _logged = [];
    private readonly Dictionary<string, PlayerOptionDef> _options;
    private readonly List<IDisposable> _subscriptions = [];
    private SelectionCandidate[] _candidates = new SelectionCandidate[64];
    private int _candidateCount;
    private uint _watched;
    private double _watchRange;
    private double _nextRangeCheck = double.NaN;
    private bool _disposed;

    private GameWorldKeys(UiLoginContext context, GamePlayScreen screen)
    {
        _context = context;
        _screen = screen;
        _session = context.Session;
        _log = context.Manager.Services.Log;
        _options = PlayerOptionTable.All.ToDictionary(static o => o.Name, StringComparer.Ordinal);
        var input = context.Manager.Input;
        input.RegisterInputMap(WorldKeyMaps.PlayerSystem, this, WorldKeyMaps.Priority);
        input.RegisterInputMap(WorldKeyMaps.OptionToggles, this, WorldKeyMaps.Priority);
        input.RegisterInputMap(WorldKeyMaps.Gameplay, this, WorldKeyMaps.Priority);
        KeepShortcutsAfterGameplay(input);
        _subscriptions.Add(_session.Events.Subscribe<ContainerOpened>(OnContainerOpened));
        _subscriptions.Add(_session.Events.Subscribe<ObjectDeleted>(OnObjectDeleted));
        context.Flow.ModeChanged += OnModeChanged;
        if (screen.SelectionUi is { } selection)
        {
            selection.Stepped += OnSelectionStepped;
        }
    }

    /// <summary>Saves a screenshot and returns its file name for the line, or null when it failed (the host's; retail's <c>Device::SaveScreenshot</c> 0x0043A780).</summary>
    public Func<string?>? Screenshot { get; set; }

    /// <summary>Opens or closes Lifestone's help in place of retail's external KeyStone help (<c>KeyStone::OpenHelp</c> 0x00557C50); the host sets it.</summary>
    public Action? OpenHelp { get; set; }

    /// <summary>
    /// Closes a panel of the host's own that sits above the world (Lifestone's About panel, D41, which retail does not have) and says whether one was open. Escape asks it first, so the key
    /// that closed that panel before the world keys existed still does; the host sets it.
    /// </summary>
    public Func<bool>? CloseHostPanel { get; set; }

    /// <summary>The fellowship's members in the fellowship table's order, or null with no fellowship (the fellowship slice sets it).</summary>
    public Func<IReadOnlyList<uint>?>? FellowMembers { get; set; }

    /// <summary>
    /// The stack wiring the place, give and drop keys go through (<see cref="GameStackWiring.PlaceInBackpack"/>, <see cref="GameStackWiring.GiveTo"/>, <see cref="GameStackWiring.PlaceIn3D"/>: the split, the auto-merge, the
    /// pending cell, the busy gate and the trade test); GamePanels.S10.cs sets it. Null: those keys do nothing and log <c>TODO(s04-placement-unattached)</c>.
    /// </summary>
    public GameStackWiring? Placement { get; set; }

    /// <summary>The split key's <c>CM_UI::SendNotice_SplitStack</c>, heard by the toolbar's stack split (<see cref="Selection.GameStackSplit.BeginTyping"/>, which GamePanels.S10.cs sets); false when no stack is selected.</summary>
    public Func<bool>? BeginStackSplit { get; set; }

    /// <summary>Replaces the use of an item, which otherwise goes through the shell's <c>ItemHolder::UseObject(id, targetIsSelected)</c> (0x005898B0, <see cref="UiElementManager.ItemUse"/>).</summary>
    public Action<uint, bool>? UseItem { get; set; }

    /// <summary>
    /// Told just before Escape clears the selection, as <c>ClientUISystem::OnAction</c> (0x00565930) sets the combat system's <c>targetWillinglyLost</c> first, so the clear does not auto-target
    /// (<see cref="Play.AutoTargetTriggers.NoteWillinglyLost"/>; the play host sets it).
    /// </summary>
    public Action? SelectionWillinglyLost { get; set; }

    /// <summary>The option toggle keys' resolver, which map 0x10000008's actions go to (<see cref="OptionEffectsController.Toggles"/>; GamePanels.S23.cs sets it).</summary>
    public OptionToggleKeys? OptionToggles { get; set; }

    /// <summary>Key presses taken.</summary>
    public int Presses { get; private set; }

    /// <summary>The last action taken.</summary>
    public uint LastAction { get; private set; }

    /// <summary>The object the last selection key chose (0 when it changed nothing).</summary>
    public uint LastSelected { get; private set; }

    /// <summary>The step the last Escape took, or null before one.</summary>
    public WorldEscapeStep? LastEscapeStep { get; private set; }

    /// <summary>The corpses the player has opened (<c>ACCWeenieObject::HasCorpseBeenOpened</c> 0x0058E9A0).</summary>
    public IReadOnlyCollection<uint> OpenedCorpses => _openedCorpses;

    /// <summary>Selections the range watch has dropped.</summary>
    public int RangeDrops { get; private set; }

    /// <summary>Builds the keys for the shell <paramref name="panels"/> wires (GamePanels.S04.cs).</summary>
    public static GameWorldKeys Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        return new GameWorldKeys(panels.Context, panels.Screen);
    }

    /// <inheritdoc/>
    public bool OnInputAction(uint inputMapId, uint actionId, RetailActivation activation)
    {
        if (_disposed || inputMapId is not (WorldKeyMaps.PlayerSystem or WorldKeyMaps.OptionToggles or WorldKeyMaps.Gameplay))
        {
            return false;
        }

        if (!ReferenceEquals(_context.Flow.CurrentScreen, _screen))
        {
            return false;
        }

        if (!_session.State.IsInWorld)
        {
            // No character in the world (the shell shown before the world entry, or after it): Escape still ends a target mode, nothing else is the keys'.
            return inputMapId == WorldKeyMaps.Gameplay && actionId == WorldKeyMaps.Escape && activation.Start && _context.Manager.TargetMode.Escape();
        }

        if (inputMapId == WorldKeyMaps.Gameplay && actionId is EndSessionKeyAction || !Owns(inputMapId, actionId))
        {
            return false; // the log-off key and the panel toggles go on to the handlers
        }

        if (!activation.Start)
        {
            // An owned key's release; Escape's chain decided on the press, and the cloak's toggle is taken by no case of CPlayerSystem::OnAction.
            return actionId != WorldKeyMaps.Escape && !(inputMapId == WorldKeyMaps.OptionToggles && actionId == PlayerOptionTable.UnhandledCloakToggleAction);
        }

        Presses++;
        LastAction = actionId;
        return inputMapId switch
        {
            WorldKeyMaps.PlayerSystem => OnPlayerSystem(actionId),
            WorldKeyMaps.OptionToggles => OnOptionToggle(actionId),
            _ => OnGameplay(actionId),
        };
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _context.Manager.Input.UnregisterCallback(this);
        _context.Flow.ModeChanged -= OnModeChanged;
        if (_screen.SelectionUi is { } selection)
        {
            selection.Stepped -= OnSelectionStepped;
        }

        foreach (var s in _subscriptions)
        {
            s.Dispose();
        }

        _subscriptions.Clear();
    }

    private const uint EndSessionKeyAction = Play.EndSessionKey.Action;

    /// <summary>The shortcut keys' map (the hotbar's).</summary>
    private const uint ShortcutMap = 0x1000000C;

    // ClientUISystem::OnBeginCharacterSession (11.6096 0x00565380) registers 0x10000009 and then the shortcuts' 0x1000000C, both at 1000, so the shortcuts' map is searched first and a key both bind
    // (Alt+1 to Alt+4: Toggle Floating Chat Window and Quickslot 10 to 13) is the shortcut's. The hotbar registered its map before these keys were built, so it is registered again here, after them.
    private static void KeepShortcutsAfterGameplay(UiInputRouter input)
    {
        var shortcuts = new List<(IInputActionSink Callback, int Priority)>();
        foreach (var entry in input.InputMaps)
        {
            if (entry.InputMapId == ShortcutMap)
            {
                shortcuts.Add((entry.Callback, entry.Priority));
            }
        }

        foreach (var (callback, priority) in shortcuts)
        {
            input.UnregisterInputMap(ShortcutMap, callback);
            input.RegisterInputMap(ShortcutMap, callback, priority);
        }
    }

    private static bool Owns(uint map, uint action) => map switch
    {
        WorldKeyMaps.PlayerSystem => action is (>= WorldKeyMaps.SelectSelf and <= WorldKeyMaps.DropSelected) or WorldKeyMaps.PlaceInMainPack
            or WorldKeyMaps.SelectClosestUnopenedCorpse or WorldKeyMaps.SelectNextUnopenedCorpse,
        WorldKeyMaps.OptionToggles => PlayerOptionTable.ByToggleAction(action) is not null || action == PlayerOptionTable.UnhandledCloakToggleAction,
        _ => action is WorldKeyMaps.Escape or WorldKeyMaps.UseSelected or WorldKeyMaps.ExamineSelected or WorldKeyMaps.TakeScreenshot or WorldKeyMaps.OpenHelp
            or WorldKeyMaps.PluginManager or WorldKeyMaps.ToggleCompass,
    };

    // ------------------------------------------------------------------ map 0x10000007

    private bool OnPlayerSystem(uint action)
    {
        var self = PlayerGuid;
        switch (action)
        {
            case WorldKeyMaps.SelectSelf:
                SelectSelf(self);
                return true;
            case WorldKeyMaps.PlaceInInventory:
            case WorldKeyMaps.PlaceInMainPack:
                PlaceInBackpack(Selected, mainPack: action == WorldKeyMaps.PlaceInMainPack);
                return true;
            case WorldKeyMaps.SplitStack:
                if (BeginStackSplit is { } split)
                {
                    _log.Info(Category, "split stack", new LogField("typing", split()));
                }
                else
                {
                    Todo("TODO(s04-split-await-s10): no stack split is attached to the world keys; the split key does nothing");
                }

                return true;
            case WorldKeyMaps.SelectPreviousSelection:
                if (Previous != 0)
                {
                    Select(Previous, "previous selection");
                }

                return true;
            case WorldKeyMaps.GiveSelectedToTarget:
                Give();
                return true;
            case WorldKeyMaps.DropSelected:
                Drop();
                return true;
            case WorldKeyMaps.SelectLastAttacker:
                SelectLastAttacker();
                return true;
            case WorldKeyMaps.SelectPreviousFellow:
            case WorldKeyMaps.SelectNextFellow:
                SelectFellow(next: action == WorldKeyMaps.SelectNextFellow);
                return true;
            default:
                return Search(action);
        }
    }

    private bool Search(uint action)
    {
        var (type, closer, extreme, cycle, use) = action switch
        {
            WorldKeyMaps.SelectClosestCompassItem => (UiSelectionType.CompassItem, true, true, false, false),
            WorldKeyMaps.SelectPreviousCompassItem => (UiSelectionType.CompassItem, true, false, true, false),
            WorldKeyMaps.SelectNextCompassItem => (UiSelectionType.CompassItem, false, false, true, false),
            WorldKeyMaps.SelectClosestItem => (UiSelectionType.Item, true, true, false, false),
            WorldKeyMaps.SelectPreviousItem => (UiSelectionType.Item, true, false, true, false),
            WorldKeyMaps.SelectNextItem => (UiSelectionType.Item, false, false, true, false),
            WorldKeyMaps.SelectClosestMonster => (UiSelectionType.Monster, true, true, false, false),
            WorldKeyMaps.SelectPreviousMonster => (UiSelectionType.Monster, true, false, true, false),
            WorldKeyMaps.SelectNextMonster => (UiSelectionType.Monster, false, false, true, false),
            WorldKeyMaps.SelectClosestPlayer => (UiSelectionType.Player, true, true, false, false),
            WorldKeyMaps.SelectPreviousPlayer => (UiSelectionType.Player, true, false, true, false),
            WorldKeyMaps.SelectNextPlayer => (UiSelectionType.Player, false, false, true, false),
            WorldKeyMaps.SelectClosestUnopenedCorpse => (UiSelectionType.UnopenedCorpse, true, true, false, false),
            WorldKeyMaps.SelectNextUnopenedCorpse => (UiSelectionType.UnopenedCorpse, false, false, true, false),
            WorldKeyMaps.UseClosestUnopenedCorpse => (UiSelectionType.UnopenedCorpse, true, true, false, true),
            WorldKeyMaps.UseNextUnopenedCorpse => (UiSelectionType.UnopenedCorpse, false, false, true, true),
            _ => (UiSelectionType.Item, false, false, false, false),
        };
        if (type == UiSelectionType.Item && !closer && !extreme && !cycle)
        {
            return false;
        }

        if (Find(action, type, closer, extreme, cycle, ignoreWielded: action == WorldKeyMaps.SelectClosestItem, autoTarget: false) is not { } chosen)
        {
            return true;
        }

        LastSelected = chosen;
        if (chosen != 0)
        {
            Select(chosen, "keyboard search");
        }

        if (use && Selected is var corpse and not 0 && _session.State.Objects.TryGet(corpse, out var obj) && (obj.DescriptionFlags & KeyboardSelectionRules.CorpseBit) != 0)
        {
            UseObject(corpse, targetIsSelected: true);
        }

        return true;
    }

    // The tool mode uses the tool on the player (ItemHolder::TargetAcquired), the examine mode selects and examines the player, otherwise the player is selected.
    private void SelectSelf(uint self) => _context.Manager.TargetMode.SelectSelf(self, guid => Select(guid, "self"));

    // CPlayerSystem::OnAction (11.6096 0x00562600): 0x1000002C and 0x1000011C call CPlayerSystem::PlaceInBackpack (0x0055E5E0) for the selection, 0x10000040 ItemHolder::AttemptPlaceIn3D(selection, previous, 0) and
    // then selects the previous object, 0x10000041 AttemptPlaceIn3D(selection, 0, 1) for an item the player holds. The placement rules, the split amount, the busy gate and the lines are the stack wiring's (GamePlaceRules).
    private void PlaceInBackpack(uint item, bool mainPack)
    {
        if (item == 0 || PlacementOrTodo() is not { } placement)
        {
            return;
        }

        var handle = placement.PlaceInBackpack(item, mainPack);
        _log.Info(Category, "place in inventory", new LogField("item", Hex(item)), new LogField("main_pack", mainPack), new LogField("handle", handle?.Summary ?? "nothing sent"));
    }

    private void Give()
    {
        var item = Selected;
        var target = Previous;
        if (item == 0 || target == 0 || target == item || PlacementOrTodo() is not { } placement)
        {
            return;
        }

        var handle = placement.GiveTo(item, target);
        _log.Info(Category, "give", new LogField("item", Hex(item)), new LogField("target", Hex(target)), new LogField("handle", handle?.Summary ?? "nothing sent"));
    }

    private void Drop()
    {
        var item = Selected;
        if (item == 0 || PlacementOrTodo() is not { } placement)
        {
            return; // case 0x10000041: nothing selected, nothing said
        }

        var handle = placement.PlaceIn3D(item);
        _log.Info(Category, "drop", new LogField("item", Hex(item)), new LogField("handle", handle?.Summary ?? "nothing sent"));
    }

    private GameStackWiring? PlacementOrTodo()
    {
        if (Placement is null)
        {
            Todo("TODO(s04-placement-unattached): the world keys have no stack wiring (GameWorldKeys.Placement, which GamePanels.S10.cs sets); the place, give and drop keys do nothing");
        }

        return Placement;
    }

    private void SelectLastAttacker()
    {
        if (!_session.State.Self.Qualities.TryGetInstanceId(WorldKeyMaps.CurrentAttackerProperty, out var attacker) || attacker == 0)
        {
            return;
        }

        if (!_session.State.Objects.TryGet(attacker, out var obj) || PlayerFrame() is not { } player || Where(obj) is not { } at)
        {
            return;
        }

        if (KeyboardSelectionRules.WithinRadarRange(RadarRules.ToPlayerSpace(player, at), player.IsOutdoor))
        {
            Select(attacker, "last attacker");
        }
    }

    /// <summary>
    /// The closest compass item, not selected (<c>CPlayerSystem::SelectNext(closer, extreme, compass item, not ignoring wielded)</c> 0x00560710, the search Backspace runs): the AutoTarget option's pick when no
    /// attacker hit in the last 15 s (<c>ClientCombatSystem::AutoTarget</c> 0x0056C9D0; <see cref="Play.AutoTargetTriggers.ClosestCompassItem"/>). 0 for none.
    /// </summary>
    public uint ClosestCompassItem() => Find(WorldKeyMaps.SelectClosestCompassItem, UiSelectionType.CompassItem, closer: true, extreme: true, cycle: false, ignoreWielded: false, autoTarget: true) ?? 0;

    // SelectNext's search over what the radar holds: the object a key (or, with autoTarget, the auto-target, which presses no key) chooses, 0 for none, or null without a player position.
    private uint? Find(uint action, UiSelectionType type, bool closer, bool extreme, bool cycle, bool ignoreWielded, bool autoTarget)
    {
        if (PlayerFrame() is not { } player)
        {
            Todo(autoTarget
                ? "TODO(s04-no-player-frame): the auto-target's compass pick has no player position yet (neither the live body nor the server's); it picks nothing"
                : "TODO(s04-no-player-frame): the keyboard selection has no player position yet (neither the live body nor the server's); the key does nothing");
            return null;
        }

        var outdoor = player.IsOutdoor;
        Collect(player, type == UiSelectionType.CompassItem || type == UiSelectionType.Monster);
        var selected = Selected;
        var reference = selected != 0 ? selected : Previous;
        var referenceAt = ReferenceOf(reference);
        var span = new ReadOnlySpan<SelectionCandidate>(_candidates, 0, _candidateCount);
        var combat = _session.State.Self.Qualities.CombatMode;
        var chosen = cycle
            ? KeyboardSelectionRules.Cycle(span, selected, reference, referenceAt, closer, type, PlayerGuid, combat, outdoor)
            : KeyboardSelectionRules.SelectNext(span, reference, referenceAt, closer, extreme, type, ignoreWielded, PlayerGuid, combat, outdoor);
        _log.Info(Category, autoTarget ? "auto-target compass pick" : "keyboard selection", new LogField("action", Hex(action)), new LogField("type", type), new LogField("closer", closer), new LogField("extreme", extreme), new LogField("candidates", _candidateCount), new LogField("reference", Hex(reference)),
            new LogField("reference_m", referenceAt is { } at ? KeyboardSelectionRules.Distance(at) : double.NaN), new LogField("chosen", Hex(chosen)));
        return chosen;
    }

    private void SelectFellow(bool next)
    {
        if (FellowMembers is not { } members)
        {
            Todo("TODO(s04-no-fellow-members): the fellow keys have no fellowship members (GamePanels.S08.cs sets FellowMembers to the fellowship's system order); nothing is selected");
            return;
        }

        if (members() is not { } list)
        {
            return; // no fellowship: retail does nothing
        }

        var chosen = next ? KeyboardSelectionRules.NextFellow(list, Selected) : KeyboardSelectionRules.PreviousFellow(list, Selected);
        if (next && chosen == 0)
        {
            return;
        }

        Select(chosen, next ? "next fellow" : "previous fellow");
    }

    // ------------------------------------------------------------------ map 0x10000008

    // CPlayerSystem::OnAction (0x00562600): each case calls its option's setter with the negation of its getter; the action's option is the option table's (PlayerOptionTable.ByToggleAction).
    private bool OnOptionToggle(uint action)
    {
        if (OptionToggles is not { } toggles)
        {
            Todo("the option toggle keys have no resolver: the shell has no options page, whose effects controller GamePanels.S23.cs hands to GameWorldKeys.OptionToggles; the key does nothing");
            return true;
        }

        var option = PlayerOptionTable.ByToggleAction(action);
        var value = option is not null && _screen.Options is { } options && !options.Get(option);
        var flipped = toggles.TryToggle(action);
        _log.Info(Category, "option toggle", new LogField("action", Hex(action)), new LogField("option", option?.Name ?? "none"), new LogField("value", value), new LogField("flipped", flipped));
        return flipped; // the cloak's action: OnAction's default case answers false, so the key goes on to the handlers
    }

    // ------------------------------------------------------------------ map 0x10000009

    private bool OnGameplay(uint action)
    {
        switch (action)
        {
            case WorldKeyMaps.Escape:
                return Escape();
            case WorldKeyMaps.UseSelected:
                if (Selected is var selected and not 0)
                {
                    UseObject(selected, targetIsSelected: false);
                }
                else
                {
                    _context.Manager.TargetMode.Set(UiTargetModeKind.Use);
                }

                return true;
            case WorldKeyMaps.ExamineSelected:
                if (GameExaminePanel.Of(_context) is { IsOpen: true } examine)
                {
                    examine.Close();
                }
                else
                {
                    _context.Manager.TargetMode.ExamineObject(Selected);
                }

                return true;
            case WorldKeyMaps.TakeScreenshot:
                if (Screenshot is not { } shoot)
                {
                    Todo("TODO(s04-screenshot-host): no host saves screenshots (the Godot host sets GameWorldKeys.Screenshot)");
                }
                else if (shoot() is { } name)
                {
                    Say($"Screenshot saved to file '{name}'");
                }

                return true;
            case WorldKeyMaps.OpenHelp:
                // Retail's Open Help opens the external KeyStone help plug-in (KeyStone::OpenHelp 0x00557C50); Lifestone opens its About panel, the legal notices, instead (M2 D41).
                Note("Open Help opens Lifestone's About panel (the legal notices, M2 D41) in place of retail's KeyStone help plug-in");
                OpenHelp?.Invoke();
                return true;
            case WorldKeyMaps.PluginManager:
                // Display Plugin Manager opens KeyStone's external plug-in manager; without the KeyStone plug-in retail's key does nothing, and so does this one.
                Note("Display Plugin Manager does nothing: it opens KeyStone's plug-in manager, and there is no KeyStone plug-in");
                return true;
            case WorldKeyMaps.ToggleCompass:
                if (_screen.Radar is { } radar)
                {
                    radar.SetVisible(!radar.Visible); // CM_UI::SendNotice_UpdateRadarVisibility
                }

                return true;
            default:
                return false;
        }
    }

    private bool Escape()
    {
        if (CloseHostPanel?.Invoke() == true)
        {
            _log.Info(Category, "escape: closed the host's own panel (Lifestone's About panel, D41) before the world's chain");
            return true;
        }

        var manager = _context.Manager;
        var move = _session.Actions.Move;
        var combat = _screen.Root?.GetChildRecursive(GameCombatPanel.WindowId) as GameCombatPanel;
        var driver = combat?.Attacks;
        var repeat = driver?.RepeatInProgress(OptionOn("AutoRepeatAttack")) == true;
        var state = new WorldEscapeState(move.JumpCharging, manager.FocusElement is not null, move.IsStandingStill, repeat, manager.TargetMode.Active, Selected != 0);
        var verdict = WorldEscapeRules.Decide(state);
        LastEscapeStep = verdict.Step;
        var holder = manager.FocusElement;
        _log.Info(Category, "escape", new LogField("step", verdict.Step), new LogField("interrupted", verdict.Interrupted), new LogField("abort", verdict.AbortAttack), new LogField("taken", verdict.Taken), new LogField("state", state.ToString()),
            new LogField("focus", holder is null ? "none" : $"{Hex(holder.ElementId)} {holder.GetType().Name} window={(holder.GetWindowRoot() is { } root ? Hex(root.ElementId) : "none")} shown={holder.IsShown}"));
        switch (verdict.Step)
        {
            case WorldEscapeStep.FinishJump:
                move.AbortJumpCharge(ActionSource.Ui);
                break;
            case WorldEscapeStep.RelinquishFocus:
                manager.FocusElement?.RelinquishFocus();
                break;
            case WorldEscapeStep.EndTargetMode:
                manager.TargetMode.Escape();
                break;
            case WorldEscapeStep.ClearSelection:
                SelectionWillinglyLost?.Invoke(); // ClientUISystem::OnAction sets the combat system's targetWillinglyLost before it clears the selection
                Select(0, "escape");
                break;
            case WorldEscapeStep.ToggleGameplayOptions:
                ToggleGameplayOptions();
                break;
            default:
                if (move.KeyLock.Locked)
                {
                    _log.Info(Category, "escape: the autopilot has the controls (D145); the stop is its");
                    move.KeyLock.Swallow(WorldKeyMaps.Escape, "Escape", true, manager.Now);
                    break;
                }

                // CommandInterpreter::StopCompletely prints "AutoRun OFF" (SetAutoRun) before ClientUISystem::OnAction prints "Action interrupted": the line waits for the stop the Action API applies.
                var stop = move.StopCompletely(ActionSource.Ui);
                manager.Input.ForgetRunLock(); // StopCompletely turns autorun off, so the router's autorun toggle ends with it: the next autorun press starts it again, as in retail
                if (verdict.Interrupted)
                {
                    if (stop.IsCompleted)
                    {
                        Say(WorldEscapeRules.InterruptedText);
                    }
                    else
                    {
                        stop.Completed += _ => Say(WorldEscapeRules.InterruptedText);
                    }
                }

                if (verdict.AbortAttack)
                {
                    driver?.AbortAutomaticAttack();
                }

                break;
        }

        return verdict.Taken;
    }

    // DoVisibilityToggleAction(0x1000001B): the element registered for it is the Options page's Gameplay tab (gmGameplayOptionsUI 0x10000212; layout 0x2100002B, property 0x57 = 0x1000001B and
    // 0x58 = 1, toggle). In retail the tab flips its own visibility, its tabbed page (UIElement_Panel::ListenToElementMessage 0x0046C370) opens that tab and shows or hides itself with it, and the
    // floaty host (gmPanelUI::ListenToElementMessage 0x004BD300) shows or hides its window. Lifestone's host answers the pages' toggles itself (GamePanelHost), so the key goes through it: the
    // Options page opens on its Gameplay tab, and closes when that tab is the one shown.
    private void ToggleGameplayOptions()
    {
        var host = _screen.PanelHost;
        var tab = host?.ElementFor(GameOptionsPanel.PanelId)?.GetChildRecursive(WorldKeyMaps.GameplayOptionsTab);
        if (host is null || tab?.Parent is not UiPanel page || !page.TryGetTabOfPage(tab.ElementId, out var tabButton))
        {
            Todo("TODO(s04-gameplay-options-toggle): the shell has no Options page with its Gameplay tab (0x10000212 in a tabbed page of panel 10); a standing Escape with nothing selected does nothing");
            return;
        }

        var shown = host.CurrentPanel == GameOptionsPanel.PanelId && host.IsOpen;
        if (shown && page.OpenPageId == tab.ElementId)
        {
            host.Toggle(GameOptionsPanel.PanelId);
            _log.Info(Category, "escape: the Options page closed from its Gameplay tab");
            return;
        }

        if (!shown && !host.Toggle(GameOptionsPanel.PanelId))
        {
            Todo("TODO(s04-gameplay-options-toggle): the panel host did not answer the Options page's toggle; a standing Escape with nothing selected does nothing");
            return;
        }

        page.OpenTab(tabButton);
        _log.Info(Category, "escape: the Options page shows its Gameplay tab", new LogField("open", host.CurrentPanel == GameOptionsPanel.PanelId && host.IsOpen));
    }

    private void UseObject(uint guid, bool targetIsSelected)
    {
        if (UseItem is { } use)
        {
            use(guid, targetIsSelected);
            return;
        }

        if (_context.Manager.ItemUse is { } itemUse)
        {
            itemUse.UseObject(guid, targetIsSelected, Selected);
            return;
        }

        Todo("TODO(s04-no-item-use): the shell has no item use attached (UiElementManager.ItemUse, GameItemUse); the key sends a plain Use");
        _session.Actions.Use(guid, ActionSource.Ui);
    }

    // ------------------------------------------------------------------ the range watch

    private void OnSelectionStepped()
    {
        if (_disposed)
        {
            return;
        }

        var selected = Selected;
        if (selected != _watched)
        {
            // RecvNotice_SetSelectedItem: the old watch goes; a new selection not owned by the player, not in the ground object, the vendor or the trade is watched, with the range of the
            // moment (75 m outdoors, 25 m indoors: SmartBox::is_player_outside when the watch is registered)
            _watched = Watchable(selected) ? selected : 0;
            _watchRange = WatchRange();
            _nextRangeCheck = _context.Manager.Now + RangeCheckSeconds;
            return;
        }

        if (_watched == 0 || _context.Manager.Now < _nextRangeCheck)
        {
            return;
        }

        _nextRangeCheck = _context.Manager.Now + RangeCheckSeconds;
        if (!_session.State.Objects.TryGet(_watched, out var obj) || PlayerFrame() is not { } player || Where(obj) is not { } at)
        {
            return;
        }

        // The watch is registered with useRadii 1 and ignoreZDelta 1 (RecvNotice_SetSelectedItem), but ACCWeenieObject::ObjectsInRange (11.6096 0x0058CFD0) takes the ignoreZDelta branch first,
        // Position::xy_distance (0x005AA5A0), and only the other branch reads the radii: the watch measures the flat distance between centres.
        var local = RadarRules.ToPlayerSpace(player, at);
        var range = _watchRange;
        var flat = Math.Sqrt((local.X * (double)local.X) + (local.Y * (double)local.Y));
        if (flat <= range)
        {
            return;
        }

        if (InView(_watched))
        {
            _watchRange = player.IsOutdoor ? RadarRules.OutdoorRange : RadarRules.IndoorRange; // CPlayerSystem::OnObjectRangeExit (0x00560870): in view, the watch is registered again with the range of the moment
            return;
        }

        RangeDrops++;
        _log.Info(Category, "the selection left the radar range and the view: deselected (CPlayerSystem::OnObjectRangeExit)", new LogField("guid", Hex(_watched)), new LogField("distance_m", flat), new LogField("range_m", range));
        _watched = 0;
        Select(0, "out of range");
    }

    private bool Watchable(uint guid)
    {
        if (guid == 0 || guid == PlayerGuid || _session.State.Self.Inventory.Find(guid).Held || !_session.State.Objects.TryGet(guid, out var obj))
        {
            return false;
        }

        // CPlayerSystem::RecvNotice_SetSelectedItem (0x00561490): nothing the open ground container, the open vendor or the trade partner owns (ClientTradeSystem::m_iidTradePartner, 0 while no trade is open), each the
        // object itself included; an item on the partner's side of the trade counts as his.
        var state = _session.State;
        var partner = state.Trade.Partner;
        if (IsOwnedByObject(state, guid, state.Containers.ViewedGuid) || IsOwnedByObject(state, guid, state.Vendor?.Vendor ?? 0)
            || IsOwnedByObject(state, guid, partner) || (partner != 0 && state.Trade.IsTheirs(guid)))
        {
            return false;
        }

        return obj.Parent is null;
    }

    /// <summary>
    /// <c>ACCWeenieObject::IsOwnedByObject</c> (11.6096 0x0058DCE0): <paramref name="guid"/> is <paramref name="owner"/> itself, in it or wielded by it, or in a container <paramref name="owner"/> holds (as the model
    /// has it: a pack whose container is the owner). False for owner 0 or an unknown object.
    /// </summary>
    internal static bool IsOwnedByObject(GameState state, uint guid, uint owner)
    {
        if (owner == 0)
        {
            return false;
        }

        if (guid == owner)
        {
            return true;
        }

        if (!state.Objects.TryGet(guid, out var obj))
        {
            return false;
        }

        var container = obj.ContainerId ?? 0;
        return container == owner || obj.WielderId == owner || (container != 0 && state.Objects.TryGet(container, out var pack) && pack.ContainerId == owner);
    }

    private double WatchRange() => PlayerFrame() is { } player && !player.IsOutdoor ? RadarRules.IndoorRange : RadarRules.OutdoorRange;

    private bool InView(uint guid)
    {
        if (_screen.SelectionUi?.ProjectorProvider?.Invoke() is not { } projector)
        {
            Todo("TODO(s04-in-view): no selection projector answers whether the selected object is in view (SmartBox::is_selected_object_in_view); the range watch counts it as out of view");
            return false;
        }

        return projector.TryProject(guid, out _, out var onScreen) && onScreen;
    }

    // ------------------------------------------------------------------ state

    private uint PlayerGuid => GameDrops.PlayerGuid(_session);

    private uint Selected => _screen.SelectionUi?.SelectedProvider?.Invoke() ?? 0;

    private uint Previous => _screen.SelectionUi?.PreviousProvider?.Invoke() ?? 0;

    private bool OptionOn(string name) => _screen.Options is { } options && _options.TryGetValue(name, out var option) && options.Get(option);

    private CellFrame? PlayerFrame() => _screen.RadarUi?.PlayerProvider() ?? _session.State.Self.Position;

    private CellFrame? Where(WorldObject obj) => obj.Parent is not null ? null : _session.Live.At(obj) ?? obj.Position;

    private Vector3? ReferenceOf(uint guid)
    {
        if (guid == 0 || !_session.State.Objects.TryGet(guid, out var obj) || PlayerFrame() is not { } player || Where(obj) is not { } at)
        {
            return null;
        }

        return RadarRules.ToPlayerSpace(player, at);
    }

    private void Collect(in CellFrame player, bool needAttackable)
    {
        _candidateCount = 0;
        var state = _session.State;
        var selfGuid = PlayerGuid;
        state.Objects.TryGet(selfGuid, out var self);
        var selfFlags = self?.DescriptionFlags ?? 0;
        var relations = _screen.SelectionUi?.Relations ?? IRadarRelations.None;
        foreach (var obj in state.Objects.All)
        {
            if (obj.IsSelf || obj.Guid == selfGuid || Where(obj) is not { } at)
            {
                continue;
            }

            if (_candidateCount == _candidates.Length)
            {
                Array.Resize(ref _candidates, _candidates.Length * 2);
            }

            var attackable = needAttackable && KeyboardSelectionRules.IsAttackable(obj.Guid, obj.DescriptionFlags, obj.ItemType, obj.PetOwnerId ?? 0, selfGuid, selfFlags);
            _candidates[_candidateCount++] = new SelectionCandidate(obj.Guid, RadarRules.ToPlayerSpace(player, at), obj.DescriptionFlags, obj.ItemType, obj.WielderId ?? 0,
                obj.RadarBehavior ?? 0, (uint)obj.State, true, at.CellId != 0, false, attackable, relations.IsFellow(obj.Guid), _openedCorpses.Contains(obj.Guid));
        }
    }

    private void Select(uint guid, string why)
    {
        if (_screen.SelectionUi?.SelectRequester is not { } select)
        {
            Todo("TODO(s04-no-select-requester): the shell's selection has no requester (the host sets GameSelection.SelectRequester); the key selects nothing");
            return;
        }

        select(guid);
        _log.Info(Category, "selected", new LogField("guid", Hex(guid)), new LogField("why", why));
    }

    private void Say(string text)
    {
        _context.Notices?.DisplayStringInfo(UiNoticeRouter.SpewBoxTextType, UiStringRef.FromLiteral(text));
        _log.Info(Category, "line", new LogField("text", text));
    }

    private void Todo(string message)
    {
        if (_logged.Add(message))
        {
            _log.Warn(Category, message);
        }
    }

    private void Note(string message)
    {
        if (_logged.Add(message))
        {
            _log.Info(Category, message);
        }
    }

    private void OnContainerOpened(in ContainerOpened e)
    {
        if (_session.State.Objects.TryGet(e.Container, out var obj) && (obj.DescriptionFlags & KeyboardSelectionRules.CorpseBit) != 0)
        {
            _openedCorpses.Add(e.Container); // ClientUISystem::SetGroundObject (0x005652B0) remembers the opened corpse
        }
    }

    private void OnObjectDeleted(in ObjectDeleted e) => _openedCorpses.Remove(e.Guid);

    private void OnModeChanged(UiModeChanged change)
    {
        // The shell is over (another mode, or a new shell built for the same mode: UiFlow sets the new screen before it raises the change). GamePanels disposes only page controllers.
        if (change.Mode != UiModes.GamePlay || !ReferenceEquals(_context.Flow.CurrentScreen, _screen))
        {
            Dispose();
        }
    }

    private static string Hex(uint value) => "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
}
