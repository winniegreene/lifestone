using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options.Keyboard;

/// <summary>One input map of a keyboard window tab: its header row and the rows of its user-bindable actions, in dat order.</summary>
/// <param name="InputMapId">The input map.</param>
/// <param name="Actions">Its user-bindable actions.</param>
public sealed record KeyboardPlanMap(uint InputMapId, IReadOnlyList<RetailAction> Actions);

/// <summary>One action class (a tab of the keyboard window) and its input maps.</summary>
/// <param name="ActionClass">The class (<c>m_eActionClass</c>: 1 Movement, 2 Camera, 3 UI, 4 Combat, 5 Emote, 7 Character Settings).</param>
/// <param name="Maps">Its input maps, in first-seen order.</param>
public sealed record KeyboardPlanClass(uint ActionClass, IReadOnlyList<KeyboardPlanMap> Maps)
{
    /// <summary>The rows in all (headers excluded).</summary>
    public int ActionCount => Maps.Sum(static m => m.Actions.Count);
}

/// <summary>What a key event does while a row waits for its key (<c>UIOption_ActionKeyMap::KeyHitHandler</c>, 11.6096 0x004898A0, steps 1 to 9).</summary>
public enum KeyHitKind
{
    /// <summary>Step 1: a press or an axis: eaten, the binding happens on the release.</summary>
    Ignore,

    /// <summary>Step 2: mouse movement or a plain left click: eaten, still waiting.</summary>
    Wait,

    /// <summary>Step 3: Escape: the wait ends with nothing bound.</summary>
    Cancel,

    /// <summary>Step 5: the control is one of the row's keys already: nothing.</summary>
    NoChange,

    /// <summary>Step 7: no conflict (or no confirmation asked): bind.</summary>
    Bind,

    /// <summary>Step 8: a conflict is not user-bindable: the can't-overwrite message, nothing bound.</summary>
    CantOverwrite,

    /// <summary>Step 9: user-bindable conflicts: the overwrite question.</summary>
    Overwrite,
}

/// <summary>A key-hit verdict.</summary>
/// <param name="Kind">What happens.</param>
/// <param name="Control">The control to bind (activation Click).</param>
/// <param name="Conflicts">The conflicting bindings (step 6), placeholders dropped.</param>
public sealed record KeyHitVerdict(KeyHitKind Kind, RetailQualifiedControl Control, IReadOnlyList<(uint InputMapId, RetailQualifiedControl Control, uint ActionId)> Conflicts)
{
    /// <summary>True when the wait ends (steps 3 and later).</summary>
    public bool EndsWait => Kind is not (KeyHitKind.Ignore or KeyHitKind.Wait);

    /// <summary>Retail's answer to the input manager: false only for the can't-overwrite case, whose release goes on to the input maps.</summary>
    public bool EatenByRetail => Kind != KeyHitKind.CantOverwrite;
}

/// <summary>
/// The keyboard configuration window's rules over the live key map (docs/retail-ui.md section 21.8.2), unit-testable without the UI: the plan of the tabs
/// (<c>gmKeyboardUI::InitOptions</c>, 11.6096 0x004DE540), the key-hit steps (<c>UIOption_ActionKeyMap::KeyHitHandler</c> 0x004898A0), binding (<c>SetBinding</c> 0x00487E50), erasing
/// (<c>EraseBinding</c> 0x00487B40), the saved and default values (<c>RestoreSavedValue</c> 0x004885B0, <c>RestoreDefaultValue</c> 0x00488820, <c>Changed</c> 0x00487AA0) and the mouse
/// turning defaults (<c>SetMouseTurningDefaults</c> 0x00488A20).
/// </summary>
public static class KeyboardConfigRules
{
    /// <summary>The placeholder action an erased or replaced key stays bound to, so a later merge of the defaults cannot bring the old default back.</summary>
    public const uint PlaceholderAction = 1;

    /// <summary>The number of key buttons a row has in the end-of-retail layout is read from its array property 0x1000002B; this is the class's maximum when it has none (three buttons).</summary>
    public const int DefaultButtonCount = 3;

    /// <summary>The camera map whose zoom rows the mouse-turning button binds to the wheel (<c>SetMouseTurningDefaults</c>; the action map names it "Camera").</summary>
    public const uint MouseTurningInputMap = 5;

    /// <summary>"Zoom Camera In" (map 5): the wheel's positive axis.</summary>
    public const uint ZoomInAction = 0x33;

    /// <summary>"Zoom Camera Out" (map 5): the wheel's negative axis.</summary>
    public const uint ZoomOutAction = 0x34;

    /// <summary>The mouse wheel's semantic (<c>DIMOFS_Z</c>).</summary>
    public const int WheelSemantic = 8;

    private const int EscapeSemantic = 1;
    private const int MouseXSemantic = 0;
    private const int MouseYSemantic = 4;
    private const int LeftButtonSemantic = 12;

    /// <summary>
    /// The tabs' rows: the user-bindable actions (<c>ActionMap::IsUserBindable</c> 0x00686530) walked input map by input map and action by action in dat order, grouped class, then input map,
    /// then actions, each group in first-seen order.
    /// </summary>
    public static IReadOnlyList<KeyboardPlanClass> Plan(RetailActionMap actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var classes = new List<(uint Class, List<(uint Map, List<RetailAction> Actions)> Maps)>();
        foreach (var action in actions.Actions)
        {
            if (!action.IsUserBindable)
            {
                continue;
            }

            var group = classes.FindIndex(c => c.Class == action.ActionClass);
            if (group < 0)
            {
                classes.Add((action.ActionClass, []));
                group = classes.Count - 1;
            }

            var maps = classes[group].Maps;
            var map = maps.FindIndex(m => m.Map == action.InputMapId);
            if (map < 0)
            {
                maps.Add((action.InputMapId, []));
                map = maps.Count - 1;
            }

            maps[map].Actions.Add(action);
        }

        return [.. classes.Select(static c => new KeyboardPlanClass(c.Class, [.. c.Maps.Select(static m => new KeyboardPlanMap(m.Map, m.Actions))]))];
    }

    /// <summary>
    /// <c>UIOption_ActionKeyMap::KeyHitHandler</c> (0x004898A0) for a row of input map <paramref name="inputMapId"/> holding <paramref name="current"/>: what the event
    /// does. <paramref name="skipConfirmation"/> is the mouse-turning path. <paramref name="lifestoneKey"/> says whether Lifestone's own map binds a control (Lifestone's addition: such a key is a
    /// non-user-bindable conflict).
    /// </summary>
    public static KeyHitVerdict KeyHit(RetailMasterInputMap live, RetailActionMap actions, uint inputMapId, IReadOnlyList<RetailQualifiedControl> current, RetailControl control, uint metaMode,
        uint activation, bool skipConfirmation, Func<RetailQualifiedControl, bool>? lifestoneKey = null)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(current);
        var qc = new RetailQualifiedControl(control, metaMode, RetailQualifiedControl.Click);
        if ((activation & 0x81u) != 0)
        {
            return new KeyHitVerdict(KeyHitKind.Ignore, qc, []);
        }

        var type = live.DeviceTypeOf(control);
        if (type == RetailDeviceType.Mouse && (control.Semantic is MouseXSemantic or MouseYSemantic || (control.Semantic == LeftButtonSemantic && metaMode == 0)))
        {
            return new KeyHitVerdict(KeyHitKind.Wait, qc, []);
        }

        if (type == RetailDeviceType.Keyboard && control.Semantic == EscapeSemantic)
        {
            return new KeyHitVerdict(KeyHitKind.Cancel, qc, []);
        }

        foreach (var key in current)
        {
            if (key.IsExactlyEqual(qc))
            {
                return new KeyHitVerdict(KeyHitKind.NoChange, qc, []);
            }
        }

        var conflicts = new List<(uint, RetailQualifiedControl, uint)>();
        foreach (var found in live.FindConflictingControls(qc, inputMapId))
        {
            if (found.ActionId != PlaceholderAction && !conflicts.Contains(found))
            {
                conflicts.Add(found);
            }
        }

        var reserved = lifestoneKey?.Invoke(qc) ?? false;
        if (skipConfirmation || (conflicts.Count == 0 && !reserved))
        {
            return new KeyHitVerdict(KeyHitKind.Bind, qc, conflicts);
        }

        if (reserved || conflicts.Exists(c => !actions.TryGetAction(c.Item1, c.Item3, out var a) || !a.IsUserBindable))
        {
            return new KeyHitVerdict(KeyHitKind.CantOverwrite, qc, conflicts);
        }

        return new KeyHitVerdict(KeyHitKind.Overwrite, qc, conflicts);
    }

    /// <summary>
    /// <c>UIOption_ActionKeyMap::SetBinding</c> (0x00487E50): binds <paramref name="control"/> to the row at <paramref name="slot"/> (clamped to the keys it has; one past them appends). Every
    /// conflicting control in every conflicting input map is unbound first; a replaced key stays bound to the placeholder action unless it conflicts with the new one. <paramref name="current"/>
    /// is updated. False when the control has no key or activation.
    /// </summary>
    public static bool SetBinding(RetailMasterInputMap live, uint inputMapId, uint actionId, List<RetailQualifiedControl> current, in RetailQualifiedControl control, int slot,
        int buttonCount = DefaultButtonCount)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(current);
        if (control.Control.Key == 0 || control.Activation == 0)
        {
            return false;
        }

        slot = Math.Clamp(slot, 0, current.Count);
        foreach (var (map, bound, _) in live.FindConflictingControls(control, inputMapId))
        {
            live.UnbindByKey(bound, map);
        }

        if (slot == current.Count)
        {
            if (current.Count >= buttonCount)
            {
                var first = current[0];
                live.UnbindByKey(first, inputMapId);
                if (!first.IsConflicting(control))
                {
                    live.BindAction(first, PlaceholderAction, inputMapId);
                }

                current.RemoveAt(0);
            }

            live.BindAction(control, actionId, inputMapId);
            current.Add(control);
            return true;
        }

        var old = current[slot];
        live.UnbindByKey(old, inputMapId);
        if (!old.IsConflicting(control))
        {
            live.BindAction(old, PlaceholderAction, inputMapId);
        }

        current[slot] = control;
        live.UnbindAllByAction(actionId, inputMapId);
        foreach (var key in current)
        {
            live.BindAction(key, actionId, inputMapId);
        }

        return true;
    }

    /// <summary><c>UIOption_ActionKeyMap::EraseBinding</c> (0x00487B40): key <paramref name="slot"/> is unbound and bound to the placeholder action. The row's list follows from the live map.</summary>
    public static bool EraseBinding(RetailMasterInputMap live, uint inputMapId, IReadOnlyList<RetailQualifiedControl> current, int slot)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(current);
        if (slot < 0 || slot >= current.Count)
        {
            return false;
        }

        var key = current[slot];
        live.UnbindByKey(key, inputMapId);
        live.BindAction(key, PlaceholderAction, inputMapId);
        return true;
    }

    /// <summary>
    /// <c>UIOption_ActionKeyMap::RestoreSavedValue</c> (0x004885B0): each current key the live map still binds to the action goes to the placeholder; the saved keys are unbound in every
    /// conflicting map and bound to the action; <paramref name="current"/> becomes <paramref name="saved"/>.
    /// </summary>
    public static void RestoreSaved(RetailMasterInputMap live, uint inputMapId, uint actionId, List<RetailQualifiedControl> current, IReadOnlyList<RetailQualifiedControl> saved)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(saved);
        foreach (var key in current)
        {
            if (live.ActionOf(key, inputMapId) == actionId)
            {
                live.UnbindByKey(key, inputMapId);
                live.BindAction(key, PlaceholderAction, inputMapId);
            }
        }

        foreach (var key in saved)
        {
            foreach (var map in live.ConflictingInputMaps(inputMapId))
            {
                live.UnbindByKey(key, map);
            }
        }

        foreach (var key in saved)
        {
            live.BindAction(key, actionId, inputMapId);
        }

        current.Clear();
        current.AddRange(saved);
    }

    /// <summary><c>UIOption_ActionKeyMap::Changed</c> (0x00487AA0): saved and current differ in length or in any key (exactly).</summary>
    public static bool Changed(IReadOnlyList<RetailQualifiedControl> saved, IReadOnlyList<RetailQualifiedControl> current)
    {
        ArgumentNullException.ThrowIfNull(saved);
        ArgumentNullException.ThrowIfNull(current);
        if (saved.Count != current.Count)
        {
            return true;
        }

        for (var i = 0; i < saved.Count; i++)
        {
            if (!saved[i].IsExactlyEqual(current[i]))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The wheel's control in its positive (up) or negative direction on the live map's mouse device, as <c>SetMouseTurningDefaults</c> builds it with activation 2 (an Up, so the key-hit
    /// steps take it); null when the map has no mouse.
    /// </summary>
    public static RetailControl? Wheel(RetailMasterInputMap live, bool up)
    {
        ArgumentNullException.ThrowIfNull(live);
        for (var i = 0; i < live.Devices.Count; i++)
        {
            if (live.Devices[i].Type == RetailDeviceType.Mouse)
            {
                return new RetailControl(((uint)WheelSemantic << 16) | ((up ? 1u : 2u) << 8) | (uint)i);
            }
        }

        return null;
    }

    /// <summary>
    /// <c>UIOption_ActionKeyMap::SetMouseTurningDefaults</c> (0x00488A20) for both zoom rows: with confirmation skipped, Zoom Camera In takes the wheel's positive axis and Zoom Camera Out its
    /// negative one, each in the row's slot 0 (the pending slot -1, clamped), through the key-hit steps. Returns the controls bound (none when the map has no mouse).
    /// </summary>
    public static IReadOnlyList<(uint ActionId, RetailQualifiedControl Control)> MouseTurningDefaults(RetailMasterInputMap live, RetailActionMap actions)
    {
        ArgumentNullException.ThrowIfNull(live);
        ArgumentNullException.ThrowIfNull(actions);
        var bound = new List<(uint, RetailQualifiedControl)>();
        foreach (var (action, up) in new[] { (ZoomInAction, true), (ZoomOutAction, false) })
        {
            if (Wheel(live, up) is not { } wheel)
            {
                continue;
            }

            var current = live.FindKeysForAction(action, MouseTurningInputMap);
            var verdict = KeyHit(live, actions, MouseTurningInputMap, current, wheel, 0, activation: 2, skipConfirmation: true);
            if (verdict.Kind == KeyHitKind.Bind)
            {
                SetBinding(live, MouseTurningInputMap, action, current, verdict.Control, slot: -1);
            }

            bound.Add((action, verdict.Control));
        }

        return bound;
    }
}
