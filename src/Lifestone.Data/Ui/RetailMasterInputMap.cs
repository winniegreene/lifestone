namespace Lifestone.Data.Ui;

/// <summary>
/// A control as a binding holds it (retail's <c>QualifiedControl</c>): the control, the meta keys that must be held and the activation.
/// </summary>
/// <param name="Control">The control.</param>
/// <param name="MetaMode">The meta-mode bits.</param>
/// <param name="Activation">The activation bits (<see cref="RetailBinding.ActivationType"/>).</param>
public readonly record struct RetailQualifiedControl(RetailControl Control, uint MetaMode, uint Activation)
{
    /// <summary>Retail's activation Click (3: Down and Up), the activation the keyboard window binds with.</summary>
    public const uint Click = 3;

    /// <summary><c>QualifiedControl::IsExactlyEqual</c> (11.6096 0x0068B160): the same control, meta mode and activation.</summary>
    public bool IsExactlyEqual(in RetailQualifiedControl other) =>
        Control == other.Control && MetaMode == other.MetaMode && Activation == other.Activation;

    /// <summary><c>QualifiedControl::IsConflicting</c> (11.6096 0x0068B190): the same control and meta mode, and an activation bit in common.</summary>
    public bool IsConflicting(in RetailQualifiedControl other) =>
        Control == other.Control && MetaMode == other.MetaMode && (Activation & other.Activation & 0x7FFFFFFFu) != 0;

    /// <summary>
    /// <c>QualifiedControl::operator==</c> (11.6096 0x0068B260), the rule an input map's hash list finds a binding by: the same control always; with the event flag (0x80000000) on both
    /// activations, the same meta mode and activation; on one, the other side's meta keys all held by the flagged side and an activation bit in common; on neither, the same meta mode
    /// and an activation bit in common.
    /// </summary>
    public bool Matches(in RetailQualifiedControl other)
    {
        if (Control != other.Control)
        {
            return false;
        }

        var mine = (Activation & 0x80000000u) != 0;
        var theirs = (other.Activation & 0x80000000u) != 0;
        if (mine && theirs)
        {
            return MetaMode == other.MetaMode && Activation == other.Activation;
        }

        var metaOk = mine ? (other.MetaMode & MetaMode) == other.MetaMode : theirs ? (MetaMode & other.MetaMode) == MetaMode : MetaMode == other.MetaMode;
        return metaOk && (Activation & other.Activation) != 0;
    }

    /// <summary>For logs.</summary>
    public override string ToString() => $"{Control} meta 0x{MetaMode:X8} act 0x{Activation:X}";
}

/// <summary>A device of a key map: its type and GUID (retail's <c>DeviceKeyMapEntry</c>).</summary>
/// <param name="Type">The device type.</param>
/// <param name="Guid">The device's GUID (DirectInput's <c>GUID_SysKeyboard</c>, <c>GUID_SysMouse</c>, or a joystick's instance).</param>
public readonly record struct RetailDevice(RetailDeviceType Type, Guid Guid);

/// <summary>
/// The client's live, editable key map (retail's <c>CMasterInputMap</c> with its <c>CInputMap</c>s, as the input manager holds it): devices, meta keys and, per input map
/// in order, its bindings in order. The keyboard configuration window (docs/retail-ui.md section 21.8.2) edits it; <c>RetailKeyBindings</c> is the
/// immutable search table the router reads, rebuilt from it after each edit. Not thread-safe.
/// </summary>
/// <remarks>
/// <para>
/// <b>Adding</b> re-expresses <c>CInputMap::AddMapping</c> (11.6096 0x0068FEE0) with <c>HashList&lt;QualifiedControl,unsigned long,1&gt;::push_tail</c> (0x0068FBB0): first, a control that
/// conflicts with a binding of another input map of the map's conflict list (<c>ActionMap::GetConflictingInputMaps</c>, 0x00685F30) in the <i>checked</i> map (retail's live input
/// manager, <c>CInputManager_WIN32::FindConflictingControls</c> 0x00688C80) is refused; then a binding the same input map holds that the control finds by
/// <c>QualifiedControl::operator==</c> (a same-key binding with a shared activation bit, not only an exact duplicate) keeps its control and action, moves to the end of the map's
/// order and counts as added; anything else is appended.
/// </para>
/// <para>
/// <b>Merging</b> re-expresses <c>CMasterInputMap::Merge</c> (0x00690640) over <c>CInputMap::Merge</c> (0x0068FFF0): devices matched by GUID (a new one appended), meta keys added
/// (one already bound to other bits is overwritten when forced, and stops an unforced merge), then each input map's bindings in order; a refused binding is skipped when forced and
/// stops an unforced merge entirely.
/// </para>
/// </remarks>
public sealed class RetailMasterInputMap
{
    private readonly List<RetailDevice> _devices = [];
    private readonly List<RetailMetaKey> _metaKeys = [];
    private readonly List<InputMap> _maps = [];
    private readonly Func<uint, IReadOnlyList<uint>> _conflicts;

    /// <summary>An empty map whose input maps conflict as <paramref name="conflicts"/> says (null: each map conflicts with itself only).</summary>
    public RetailMasterInputMap(Func<uint, IReadOnlyList<uint>>? conflicts = null, string name = "gmDefaultMap", Guid guid = default)
    {
        _conflicts = conflicts ?? (static _ => []);
        Name = name;
        Guid = guid;
    }

    /// <summary>The map's name (the key map file's first node; <c>gmDefaultMap</c> for the default).</summary>
    public string Name { get; set; }

    /// <summary>The map's GUID.</summary>
    public Guid Guid { get; set; }

    /// <summary>The devices; a control's <see cref="RetailControl.DeviceIndex"/> indexes this list.</summary>
    public IReadOnlyList<RetailDevice> Devices => _devices;

    /// <summary>The meta keys, in order.</summary>
    public IReadOnlyList<RetailMetaKey> MetaKeys => _metaKeys;

    /// <summary>The input maps that hold bindings, in order.</summary>
    public IEnumerable<uint> InputMapIds => _maps.Select(static m => m.Id);

    /// <summary>The number of bindings in all.</summary>
    public int Count => _maps.Sum(static m => m.Bindings.Count);

    /// <summary>The conflict list the map was made with: the input maps whose bindings conflict with <paramref name="inputMapId"/>'s (its own included).</summary>
    public IReadOnlyList<uint> ConflictingInputMaps(uint inputMapId)
    {
        var listed = _conflicts(inputMapId);
        if (listed.Contains(inputMapId))
        {
            return listed;
        }

        var withSelf = new List<uint>(listed.Count + 1) { inputMapId };
        withSelf.AddRange(listed);
        return withSelf;
    }

    /// <summary>A map holding exactly <paramref name="source"/>'s devices, meta keys and bindings, unchecked (retail's copy of a dat object, <c>CMasterInputMap::CopyInto</c>).</summary>
    public static RetailMasterInputMap FromKeyMap(RetailKeyMap source, Func<uint, IReadOnlyList<uint>>? conflicts)
    {
        ArgumentNullException.ThrowIfNull(source);
        var map = new RetailMasterInputMap(conflicts, source.Name, source.Guid);
        for (var i = 0; i < source.Devices.Count; i++)
        {
            map._devices.Add(new RetailDevice(source.Devices[i], i < source.DeviceGuids.Count ? source.DeviceGuids[i] : default));
        }

        map._metaKeys.AddRange(source.MetaKeys);
        foreach (var binding in source.Bindings)
        {
            map.MapFor(binding.InputMapId, create: true)!.Add(new RetailQualifiedControl(binding.Control, binding.MetaMode, binding.Activation), binding.ActionId);
        }

        return map;
    }

    /// <summary>
    /// The live map with no key map file, and what the Defaults button builds (<c>gmClient::InitKeymap</c> 0x00402FE0 and <c>gmKeyboardUI::RestoreDefaultValues</c> 0x004DB4B0): cleared,
    /// then KEYMAP 0x10000001 (<paramref name="game"/>) and KEYMAP 1 (<paramref name="engine"/>) merged in, forced, each checked against the map being filled.
    /// </summary>
    public static RetailMasterInputMap Defaults(RetailKeyMap game, RetailKeyMap engine, Func<uint, IReadOnlyList<uint>>? conflicts)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(engine);
        var map = new RetailMasterInputMap(conflicts, game.Name, game.Guid);
        map.Merge(FromKeyMap(game, conflicts), force: true);
        map.Merge(FromKeyMap(engine, conflicts), force: true);
        return map;
    }

    /// <summary>A copy (devices, meta keys, bindings and order).</summary>
    public RetailMasterInputMap Clone()
    {
        var copy = new RetailMasterInputMap(_conflicts, Name, Guid);
        copy._devices.AddRange(_devices);
        copy._metaKeys.AddRange(_metaKeys);
        foreach (var map in _maps)
        {
            var target = copy.MapFor(map.Id, create: true)!;
            foreach (var (control, action) in map.Bindings)
            {
                target.Add(control, action);
            }
        }

        return copy;
    }

    /// <summary>Makes this map equal to <paramref name="other"/> (its devices, meta keys, bindings and name).</summary>
    public void CopyFrom(RetailMasterInputMap other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Clear();
        Name = other.Name;
        Guid = other.Guid;
        _devices.AddRange(other._devices);
        _metaKeys.AddRange(other._metaKeys);
        foreach (var map in other._maps)
        {
            var target = MapFor(map.Id, create: true)!;
            foreach (var (control, action) in map.Bindings)
            {
                target.Add(control, action);
            }
        }
    }

    /// <summary><c>CInputManager_WIN32::ClearKeyMap</c>: no devices, meta keys or bindings.</summary>
    public void Clear()
    {
        _devices.Clear();
        _metaKeys.Clear();
        _maps.Clear();
    }

    /// <summary>Adds a device (the file reader's <c>Devices</c> section); its index is returned.</summary>
    public int AddDevice(RetailDevice device)
    {
        _devices.Add(device);
        return _devices.Count - 1;
    }

    /// <summary>Adds a meta key (the file reader's <c>MetaKeys</c> section); false when its control is a meta key already.</summary>
    public bool AddMetaKey(RetailMetaKey metaKey)
    {
        if (_metaKeys.Any(m => m.Control == metaKey.Control))
        {
            return false;
        }

        _metaKeys.Add(metaKey);
        return true;
    }

    /// <summary>The type of <paramref name="control"/>'s device (<see cref="RetailDeviceType.Invalid"/> for an unknown index).</summary>
    public RetailDeviceType DeviceTypeOf(RetailControl control) =>
        control.DeviceIndex < _devices.Count ? _devices[control.DeviceIndex].Type : RetailDeviceType.Invalid;

    /// <summary>
    /// <c>CInputMap::AddMapping</c> (11.6096 0x0068FEE0) into input map <paramref name="inputMapId"/>. Refused (false) first when <paramref name="control"/> conflicts with a binding of
    /// another input map of the conflict list in <paramref name="checkAgainst"/> (retail's live map; null checks against this map; pass <see cref="NoCheck"/> to skip the check as retail
    /// does with no input manager). Then <c>push_tail</c> (0x0068FBB0): a binding the map already holds by <see cref="RetailQualifiedControl.Matches"/> keeps its control and action and
    /// moves to the end, and counts as added; anything else is appended.
    /// </summary>
    public bool AddMapping(uint inputMapId, uint actionId, in RetailQualifiedControl control, RetailMasterInputMap? checkAgainst = null)
    {
        var checkMap = checkAgainst ?? this;
        if (!ReferenceEquals(checkMap, NoCheck))
        {
            foreach (var other in ConflictingInputMaps(inputMapId))
            {
                if (other != inputMapId && checkMap.MapFor(other, create: false) is { } otherMap && otherMap.FirstConflict(control) >= 0)
                {
                    return false;
                }
            }
        }

        var map = MapFor(inputMapId, create: true)!;
        var held = map.IndexOf(control);
        if (held >= 0)
        {
            var kept = map.Bindings[held];
            map.RemoveAt(held);
            map.Add(kept.Control, kept.Action);
            return true;
        }

        map.Add(control, actionId);
        return true;
    }

    /// <summary>A map to pass as <c>checkAgainst</c> to skip the conflict check.</summary>
    public static RetailMasterInputMap NoCheck { get; } = new();

    /// <summary><c>CInputManager_WIN32::BindAction</c> (11.6096 0x006873F0): <see cref="AddMapping"/> on this map, checked against itself.</summary>
    public bool BindAction(in RetailQualifiedControl control, uint actionId, uint inputMapId) => AddMapping(inputMapId, actionId, control);

    /// <summary>
    /// <c>CMasterInputMap::Merge</c> (11.6096 0x00690640): <paramref name="source"/>'s devices (by GUID), meta keys and bindings into this map, each binding checked against
    /// <paramref name="checkAgainst"/> (null: this map). Unforced, the first refusal stops the merge and false is returned.
    /// </summary>
    public bool Merge(RetailMasterInputMap source, bool force, RetailMasterInputMap? checkAgainst = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        var remap = new int[source._devices.Count];
        for (var i = 0; i < source._devices.Count; i++)
        {
            var device = source._devices[i];
            var index = _devices.FindIndex(d => d.Guid == device.Guid);
            if (index < 0)
            {
                _devices.Add(device);
                index = _devices.Count - 1;
            }
            else if (_devices[index].Type != device.Type)
            {
                if (!force)
                {
                    return false;
                }

                _devices[index] = device;
            }

            remap[i] = index;
        }

        foreach (var meta in source._metaKeys)
        {
            var control = Remap(meta.Control, remap);
            var existing = _metaKeys.FindIndex(m => m.Control == control);
            if (existing < 0)
            {
                _metaKeys.Add(new RetailMetaKey(control, meta.MetaMode));
            }
            else if (_metaKeys[existing].MetaMode != meta.MetaMode)
            {
                if (!force)
                {
                    return false;
                }

                _metaKeys[existing] = new RetailMetaKey(control, meta.MetaMode);
            }
        }

        foreach (var map in source._maps)
        {
            foreach (var (control, action) in map.Bindings)
            {
                var qc = control with { Control = Remap(control.Control, remap) };
                if (!AddMapping(map.Id, action, qc, checkAgainst) && !force)
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary><c>CInputMap::UnbindByKey</c> (11.6096 0x0068F6B0): removes the binding <paramref name="control"/> finds in <paramref name="inputMapId"/> (<see cref="RetailQualifiedControl.Matches"/>); true when there was one.</summary>
    public bool UnbindByKey(in RetailQualifiedControl control, uint inputMapId)
    {
        if (MapFor(inputMapId, create: false) is not { } map)
        {
            return false;
        }

        var index = map.IndexOf(control);
        if (index < 0)
        {
            return false;
        }

        map.RemoveAt(index);
        return true;
    }

    /// <summary><c>CInputMap::UnbindAllByAction</c>: removes every binding of <paramref name="actionId"/> in <paramref name="inputMapId"/>.</summary>
    public void UnbindAllByAction(uint actionId, uint inputMapId)
    {
        if (MapFor(inputMapId, create: false) is { } map)
        {
            map.RemoveAction(actionId);
        }
    }

    /// <summary><c>CInputMap::FindKeysForAction</c>: the controls bound to <paramref name="actionId"/> in <paramref name="inputMapId"/>, in binding order.</summary>
    public List<RetailQualifiedControl> FindKeysForAction(uint actionId, uint inputMapId)
    {
        var keys = new List<RetailQualifiedControl>();
        if (MapFor(inputMapId, create: false) is { } map)
        {
            foreach (var (control, action) in map.Bindings)
            {
                if (action == actionId)
                {
                    keys.Add(control);
                }
            }
        }

        return keys;
    }

    /// <summary>The action of the binding <paramref name="control"/> finds in <paramref name="inputMapId"/> (<see cref="RetailQualifiedControl.Matches"/>), or null.</summary>
    public uint? ActionOf(in RetailQualifiedControl control, uint inputMapId)
    {
        if (MapFor(inputMapId, create: false) is { } map && map.IndexOf(control) is var index and >= 0)
        {
            return map.Bindings[index].Action;
        }

        return null;
    }

    /// <summary>
    /// <c>CInputManager_WIN32::FindConflictingControls</c> (11.6096 0x00688C80) over <c>CInputMap::FindConflictingControls</c> (0x0068E550): every binding that conflicts with
    /// <paramref name="control"/> in the input maps of <paramref name="inputMapId"/>'s conflict list (its own included), in map order.
    /// </summary>
    public List<(uint InputMapId, RetailQualifiedControl Control, uint ActionId)> FindConflictingControls(in RetailQualifiedControl control, uint inputMapId)
    {
        var found = new List<(uint, RetailQualifiedControl, uint)>();
        foreach (var mapId in ConflictingInputMaps(inputMapId))
        {
            if (MapFor(mapId, create: false) is not { } map)
            {
                continue;
            }

            foreach (var (bound, action) in map.Bindings)
            {
                if (bound.IsConflicting(control))
                {
                    found.Add((mapId, bound, action));
                }
            }
        }

        return found;
    }

    /// <summary>Every binding, input map by input map, each in binding order (the form <c>RetailKeyBindings</c> takes).</summary>
    public IEnumerable<RetailBinding> ToBindings()
    {
        foreach (var map in _maps)
        {
            foreach (var (control, action) in map.Bindings)
            {
                yield return new RetailBinding(map.Id, action, control.Control, control.MetaMode, control.Activation);
            }
        }
    }

    /// <summary>The bindings of <paramref name="inputMapId"/>, in order.</summary>
    public IReadOnlyList<(RetailQualifiedControl Control, uint Action)> BindingsOf(uint inputMapId) =>
        MapFor(inputMapId, create: false)?.Bindings ?? (IReadOnlyList<(RetailQualifiedControl, uint)>)[];

    /// <summary>True when both hold the same devices, meta keys and bindings in the same order (the input maps compared by id; empty maps ignored).</summary>
    public bool ContentEquals(RetailMasterInputMap other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (!_devices.SequenceEqual(other._devices) || !_metaKeys.SequenceEqual(other._metaKeys))
        {
            return false;
        }

        var mine = _maps.Where(static m => m.Bindings.Count > 0).ToList();
        var theirs = other._maps.Where(static m => m.Bindings.Count > 0).ToDictionary(static m => m.Id);
        if (mine.Count != theirs.Count)
        {
            return false;
        }

        foreach (var map in mine)
        {
            if (!theirs.TryGetValue(map.Id, out var match) || !map.Bindings.SequenceEqual(match.Bindings))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The bits <paramref name="control"/> sets while held (<c>CMasterInputMap::MetaModeFromKey</c>, 0x0068E7A0), or 0.</summary>
    public uint MetaModeOf(RetailControl control)
    {
        foreach (var meta in _metaKeys)
        {
            if (meta.Control == control)
            {
                return meta.MetaMode;
            }
        }

        return 0;
    }

    /// <summary><c>CMasterInputMap::KeyFromMetaMode</c> (0x0068E7E0): the first meta key that sets <paramref name="bit"/>, or false.</summary>
    public bool TryKeyFromMetaMode(uint bit, out RetailControl control)
    {
        foreach (var meta in _metaKeys)
        {
            if ((meta.MetaMode & bit) != 0)
            {
                control = meta.Control;
                return true;
            }
        }

        control = default;
        return false;
    }

    private static RetailControl Remap(RetailControl control, int[] remap) =>
        control.DeviceIndex < remap.Length ? new RetailControl((control.Key & ~0xFFu) | (uint)remap[control.DeviceIndex]) : control;

    private InputMap? MapFor(uint id, bool create)
    {
        foreach (var map in _maps)
        {
            if (map.Id == id)
            {
                return map;
            }
        }

        if (!create)
        {
            return null;
        }

        var made = new InputMap(id);
        _maps.Add(made);
        return made;
    }

    private sealed class InputMap(uint id)
    {
        private readonly List<(RetailQualifiedControl Control, uint Action)> _bindings = [];

        public uint Id { get; } = id;

        public List<(RetailQualifiedControl Control, uint Action)> Bindings => _bindings;

        public void Add(in RetailQualifiedControl control, uint action) => _bindings.Add((control, action));

        public void RemoveAt(int index) => _bindings.RemoveAt(index);

        public void RemoveAction(uint action) => _bindings.RemoveAll(b => b.Action == action);

        public int IndexOf(in RetailQualifiedControl control)
        {
            for (var i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].Control.Matches(control))
                {
                    return i;
                }
            }

            return -1;
        }

        public int FirstConflict(in RetailQualifiedControl control)
        {
            for (var i = 0; i < _bindings.Count; i++)
            {
                if (_bindings[i].Control.IsConflicting(control))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
