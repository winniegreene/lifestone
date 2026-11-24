using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Options.Keyboard;
using Lifestone.Client.Tests.RetailUi.TestSupport;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;

namespace Lifestone.Client.Tests.RetailUi.Options.Keyboard;

/// <summary>
/// The keyboard window's rules, the key-hit capture of the router and the client's key map session (docs/retail-ui.md section 21.8.2), on the real action and key maps.
/// </summary>
public sealed class KeyboardConfigRulesTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Movement = 4;

    private (RetailMasterInputMap Live, RetailActionMap Actions) Defaults()
    {
        var actions = RetailActionMap.Load(fixture.Dats);
        return (RetailMasterInputMap.Defaults(RetailKeyMap.Load(fixture.Dats), RetailKeyMap.Load(fixture.Dats, 1), RetailKeyBindings.ConflictsOf(actions)), actions);
    }

    private static RetailQualifiedControl Key(int dik, uint meta = 0) => new(RetailKeyBindings.Keyboard(dik), meta, 3);

    private static int FreeKey(RetailMasterInputMap live)
    {
        foreach (var (_, dik) in DirectInputNames.NamesOf(RetailDeviceType.Keyboard))
        {
            if (dik is > 1 and < 0x80 && live.FindConflictingControls(Key(dik), Movement).Count == 0)
            {
                return dik;
            }
        }

        throw new InvalidOperationException("no free key");
    }

    [RequiresLocalDatsFact]
    public void The_plan_lists_every_user_bindable_action_once_by_class_and_input_map_in_dat_order()
    {
        var (_, actions) = Defaults();
        var plan = KeyboardConfigRules.Plan(actions);
        var bindable = actions.Actions.Where(static a => a.IsUserBindable).ToList();
        Assert.Equal(bindable.Count, plan.Sum(static c => c.ActionCount));
        Assert.Equal(bindable.Select(static a => a.ActionClass).Distinct().Order(), plan.Select(static c => c.ActionClass).Order());
        foreach (var group in plan)
        {
            foreach (var map in group.Maps)
            {
                Assert.Equal(bindable.Where(a => a.ActionClass == group.ActionClass && a.InputMapId == map.InputMapId), map.Actions);
            }
        }

        Assert.All(plan.SelectMany(static c => c.Maps), static m => Assert.NotNull(UiKeyboardPage.InputMapToken(m.InputMapId)));
    }

    [RequiresLocalDatsFact]
    public void The_key_hit_steps_eat_a_press_wait_on_a_plain_left_click_and_end_on_escape()
    {
        var (live, actions) = Defaults();
        var mouse = live.Devices.ToList().FindIndex(static d => d.Type == RetailDeviceType.Mouse);
        RetailControl Mouse(int semantic) => new(((uint)semantic << 16) | (uint)mouse);
        KeyHitKind Hit(RetailControl c, uint meta, uint activation) => KeyboardConfigRules.KeyHit(live, actions, Movement, [], c, meta, activation, false).Kind;

        Assert.Equal(KeyHitKind.Ignore, Hit(RetailKeyBindings.Keyboard(0x10), 0, 1)); // the press
        Assert.Equal(KeyHitKind.Ignore, Hit(KeyboardConfigRules.Wheel(live, true)!.Value, 0, 0x80)); // an axis
        Assert.Equal(KeyHitKind.Wait, Hit(Mouse(0), 0, 2)); // the mouse's X axis
        Assert.Equal(KeyHitKind.Wait, Hit(Mouse(12), 0, 2)); // a plain left click
        Assert.NotEqual(KeyHitKind.Wait, Hit(Mouse(12), 0x40000000, 2)); // Ctrl + left click binds
        Assert.Equal(KeyHitKind.Cancel, Hit(RetailKeyBindings.Keyboard(1), 0, 2));
        var free = FreeKey(live);
        Assert.Equal(KeyHitKind.Bind, Hit(RetailKeyBindings.Keyboard(free), 0, 2));
        Assert.Equal(KeyHitKind.NoChange, KeyboardConfigRules.KeyHit(live, actions, Movement, [Key(free)], RetailKeyBindings.Keyboard(free), 0, 2, false).Kind);
        Assert.Equal(KeyHitKind.CantOverwrite, KeyboardConfigRules.KeyHit(live, actions, Movement, [], RetailKeyBindings.Keyboard(free), 0, 2, false, _ => true).Kind);

        var (used, _) = live.BindingsOf(Movement).First(b => b.Control.MetaMode == 0 && b.Action != KeyboardConfigRules.PlaceholderAction);
        var verdict = KeyboardConfigRules.KeyHit(live, actions, Movement, [], used.Control, 0, 2, false);
        Assert.Equal(KeyHitKind.Overwrite, verdict.Kind);
        Assert.NotEmpty(verdict.Conflicts);
        Assert.True(verdict.EatenByRetail);
    }

    [RequiresLocalDatsFact]
    public void Replacing_a_key_leaves_it_on_the_placeholder_and_appending_adds_one()
    {
        var (live, _) = Defaults();
        var (first, action) = live.BindingsOf(Movement).First(static b => b.Action > 1);
        var current = live.FindKeysForAction(action, Movement);
        var free = Key(FreeKey(live));
        Assert.True(KeyboardConfigRules.SetBinding(live, Movement, action, current, free, slot: 0));
        Assert.Equal(free, current[0]);
        Assert.Equal(KeyboardConfigRules.PlaceholderAction, live.ActionOf(first, Movement));
        Assert.Equal(current, live.FindKeysForAction(action, Movement));

        var other = Key(FreeKey(live));
        var count = current.Count;
        KeyboardConfigRules.SetBinding(live, Movement, action, current, other, slot: 99); // clamped: appended
        Assert.Equal(Math.Min(count + 1, 3), current.Count);
        Assert.Equal(action, live.ActionOf(other, Movement));
    }

    [RequiresLocalDatsFact]
    public void Erase_then_restore_saved_puts_the_key_back_and_changed_follows()
    {
        var (live, _) = Defaults();
        var (_, action) = live.BindingsOf(Movement).First(static b => b.Action > 1);
        var saved = live.FindKeysForAction(action, Movement);
        var current = saved.ToList();
        Assert.True(KeyboardConfigRules.EraseBinding(live, Movement, current, 0));
        current = live.FindKeysForAction(action, Movement);
        Assert.True(KeyboardConfigRules.Changed(saved, current));
        KeyboardConfigRules.RestoreSaved(live, Movement, action, current, saved);
        Assert.False(KeyboardConfigRules.Changed(saved, current));
        Assert.Equal(saved.ToHashSet(), live.FindKeysForAction(action, Movement).ToHashSet());
    }

    [RequiresLocalDatsFact]
    public void Mouse_turning_puts_the_wheel_on_the_zoom_rows_and_takes_it_from_wherever_it_was()
    {
        var (live, actions) = Defaults();
        Assert.True(actions.TryGetAction(KeyboardConfigRules.MouseTurningInputMap, KeyboardConfigRules.ZoomInAction, out var zoomIn));
        Assert.True(zoomIn.IsUserBindable);
        var before = live.FindKeysForAction(KeyboardConfigRules.ZoomInAction, KeyboardConfigRules.MouseTurningInputMap);
        var bound = KeyboardConfigRules.MouseTurningDefaults(live, actions);
        Assert.Equal(2, bound.Count);
        var after = live.FindKeysForAction(KeyboardConfigRules.ZoomInAction, KeyboardConfigRules.MouseTurningInputMap);
        Assert.Equal(bound[0].Control, after[0]);
        Assert.Equal(before.Count == 0 ? 1 : before.Count, after.Count);
        Assert.DoesNotContain(live.FindConflictingControls(bound[1].Control, KeyboardConfigRules.MouseTurningInputMap), c => c.ActionId != KeyboardConfigRules.ZoomOutAction);
    }

    [RequiresLocalDatsFact]
    public void The_session_loads_the_defaults_with_no_file_and_the_file_first_with_one_and_rejects_a_broken_one()
    {
        var store = new MemoryKeymapStore();
        var log = new RecordingLogSink();
        var scene = new UiScene([]);
        var session = RetailKeyMapSession.FromDats(fixture.Dats, store, scene.Manager.Input, [], UiRetailGlitches.None, log, null);
        session.LoadAtStartup();
        Assert.Equal(RetailKeyMapSession.DefaultFileName, session.CurrentFileName);
        Assert.Equal(0, store.WriteCount);
        Assert.True(session.Live.ContentEquals(Defaults().Live));
        Assert.Equal(session.Live.Count, scene.Manager.Input.Bindings!.Bindings.Count);

        Assert.True(session.SaveAtShutdown());
        Assert.Equal(1, store.WriteCount);

        store.Write("broken.keymap", "gmDefaultMap [ GUID_SysKeyboard ] Devices [ ] MetaKeys [ ] Bindings [ NoSuchMap [ ] ]");
        session.Load("broken.keymap");
        Assert.NotEmpty(session.LastProblems);
        Assert.True(session.Live.ContentEquals(Defaults().Live));
        Assert.Contains(log.Lines, static l => l.Contains("was rejected", StringComparison.Ordinal));
        Assert.False(session.SaveAtShutdown()); // Lifestone's fix: a rejected file is not overwritten at exit
        var retail = RetailKeyMapSession.FromDats(fixture.Dats, store, null, [], UiRetailGlitches.KeymapOverwriteRejected, log, null);
        retail.Load("broken.keymap");
        Assert.True(retail.SaveAtShutdown()); // retail's: the defaults go over it
    }

    [RequiresLocalDatsFact]
    public void A_router_without_the_retail_ui_carries_the_users_key_map_file_and_writes_nothing()
    {
        // The keyboard window's session edits and saves the start-up file, as the retail UI's host does at exit.
        var store = new MemoryKeymapStore();
        var edit = RetailKeyMapSession.FromDats(fixture.Dats, store, null, [], UiRetailGlitches.None, NullLogSink.Instance, null);
        edit.LoadAtStartup();
        KeyboardConfigRules.MouseTurningDefaults(edit.Live, edit.Actions);
        Assert.True(edit.Save(RetailKeyMapSession.DefaultFileName));
        var writes = store.WriteCount;

        // gmClient::InitKeymap (11.6096 0x00402FE0): one live map for all input, so the player's own router reads the same file.
        var own = new UiScene([]);
        var session = RetailKeyMapSession.LoadWithoutUi(fixture.Dats, store, null, own.Manager.Input, NullLogSink.Instance);
        var up = KeyboardConfigRules.Wheel(session.Live, up: true)!.Value;
        Assert.True(own.Manager.Input.Bindings!.TryFindBestMatch(KeyboardConfigRules.MouseTurningInputMap, up, 0, 1, out var match));
        Assert.Equal(KeyboardConfigRules.ZoomInAction, match.ActionId);
        Assert.Equal(RetailKeyMapSession.DefaultFileName, session.CurrentFileName);
        Assert.Equal(writes, store.WriteCount);

        var defaults = new UiScene([]); // with no file, the defaults: the wheel is not on the zoom rows
        var log = new RecordingLogSink();
        RetailKeyMapSession.LoadWithoutUi(fixture.Dats, new MemoryKeymapStore(), null, defaults.Manager.Input, log);
        Assert.False(defaults.Manager.Input.Bindings!.TryFindBestMatch(KeyboardConfigRules.MouseTurningInputMap, up, 0, 1, out var none) && none.ActionId == KeyboardConfigRules.ZoomInAction);
        Assert.Contains(log.Lines, static l => l.Contains("this router never writes the file", StringComparison.Ordinal));
        Assert.DoesNotContain(log.Lines, static l => l.Contains("written at exit", StringComparison.Ordinal)); // nothing writes it on this path
    }

    [RequiresLocalDatsFact]
    public void Publishing_keeps_lifestones_own_keys()
    {
        var scene = new UiScene([]);
        var session = RetailKeyMapSession.FromDats(fixture.Dats, new MemoryKeymapStore(), scene.Manager.Input, Lifestone.Client.RetailUi.LifestonePanels.LifestoneHotkeys.Bindings, UiRetailGlitches.None, NullLogSink.Instance, null);
        session.LoadAtStartup();
        Assert.Contains(Lifestone.Client.RetailUi.LifestonePanels.LifestoneHotkeys.Bindings[0], scene.Manager.Input.Bindings!.Bindings);
    }

    [RequiresLocalDatsFact]
    public void Key_names_put_the_meta_keys_lowest_bit_first_read_the_override_table_and_name_the_wheels_direction()
    {
        var (live, _) = Defaults();
        var strings = new Lifestone.Client.RetailUi.Text.UiStringsSource(new UiStrings(new UiStringTables(fixture.Dats)));
        var logged = new List<string>();
        var names = new RetailKeyNames(strings, null, (key, _) => logged.Add(key));

        // Ctrl (bit 30) before Shift (bit 31). A meta key reads only table 5 (GetNameFromMetaKey 0x00688F50), which holds no Ctrl, so every name falls back to its DirectInput name with no host source.
        Assert.Equal("LCONTROL+LSHIFT+M", names.NameOf(Key(0x32, 0xC0000000), live));
        Assert.Equal("Left Ctrl", names.NameOf(Key(0x1D), live)); // the key itself reads table 4 (GetNameFromKey 0x00688F70)
        Assert.Equal("Z Up", names.NameOf(new RetailQualifiedControl(KeyboardConfigRules.Wheel(live, true)!.Value, 0, 3), live)); // DIMOFS_Z, first in the hash order; ID_KeyNameWithSubControl with ID_sci_PositiveAxis
        Assert.Contains("s03:key-names", logged);
        Assert.Contains("s03:mouse-names", logged);
        Assert.Equal("os-16", new RetailKeyNames(strings, new FixedNames(), (_, _) => { }).NameOf(Key(0x10), live)); // the host's name when the override tables have none
    }

    private sealed class FixedNames : IUiKeyNameSource
    {
        public string? KeyName(int dik) => $"os-{dik}";
    }

    [RequiresLocalDatsFact]
    public void Mouse_controls_take_directinputs_names_an_absent_one_none_and_mouse_look_the_exes_word()
    {
        // CInputManager_WIN32::GetNameFromKey_Internal (11.6096 0x00688890): GetObjectInfo by offset names a mouse control, the name stays empty when it fails, and the virtual device's control 1
        // takes the word the exe pushes (RetailExeText.MouseLookName).
        var (live, _) = Defaults();
        var strings = new Lifestone.Client.RetailUi.Text.UiStringsSource(new UiStrings(new UiStringTables(fixture.Dats)));
        var mouse = DeviceIndex(live, RetailDeviceType.Mouse);
        var look = new RetailControl((1u << 16) | (uint)live.AddDevice(new RetailDevice(RetailDeviceType.Virtual, Guid.Empty))); // the dat maps list no virtual device; a key map file's device list can
        var wheelUp = KeyboardConfigRules.Wheel(live, up: true)!.Value;
        RetailControl Button(int offset) => new(((uint)offset << 16) | (uint)mouse);

        var read = new MouseNames(new() { [8] = "Wheel", [0x0C] = "Left Button" }, problem: null);
        var failed = new MouseNames([], problem: "DirectInput8Create failed (0x80004005)");
        var rows = new (string What, IUiKeyNameSource? Source, RetailExeText? Exe, RetailControl Control, string Name, string? Logged)[]
        {
            ("the wheel's positive axis", read, null, wheelUp, "Wheel Up", null), // ID_KeyNameWithSubControl over DirectInput's name
            ("a button DirectInput names", read, null, Button(0x0C), "Left Button", null),
            ("a button the mouse lacks", read, null, Button(0x11), string.Empty, null),
            ("a failed DirectInput read", failed, null, Button(0x0C), "BUTTON0", "s03:mouse-names"),
            ("no host source", null, null, Button(0x0C), "BUTTON0", "s03:mouse-names"),
            ("mouse-look from the exe", null, RetailExeText.From(new Dictionary<uint, string> { [RetailExeText.MouseLookName] = "Look-Word" }), look, "Look-Word", null),
            ("mouse-look with no exe", null, null, look, "MOUSELOOK", "s03:mouse-look-name"),
        };

        foreach (var row in rows)
        {
            var logged = new List<(string Key, string Message)>();
            var exe = row.Exe;
            var names = new RetailKeyNames(strings, row.Source, (key, message) => logged.Add((key, message)), exe is null ? null : () => exe);
            Assert.True(row.Name == names.ControlName(row.Control, live, meta: false), row.What);
            Assert.True(row.Logged is null ? logged.Count == 0 : logged.Select(static l => l.Key).SequenceEqual([row.Logged]), row.What);
        }

        var problem = new List<string>();
        new RetailKeyNames(strings, failed, (_, message) => problem.Add(message)).ControlName(Button(0x0C), live, meta: false);
        Assert.Contains("DirectInput8Create failed (0x80004005)", Assert.Single(problem), StringComparison.Ordinal); // the host's reason is in the TODO line
    }

    private static int DeviceIndex(RetailMasterInputMap live, RetailDeviceType type)
    {
        for (var i = 0; i < live.Devices.Count; i++)
        {
            if (live.Devices[i].Type == type)
            {
                return i;
            }
        }

        throw new InvalidOperationException($"the default key map has no {type} device");
    }

    private sealed class MouseNames(Dictionary<int, string> names, string? problem) : IUiKeyNameSource
    {
        public string? MouseProblem => problem;

        public string? KeyName(int dik) => null;

        public string? MouseName(int offset) => problem is not null ? null : names.GetValueOrDefault(offset) ?? string.Empty;
    }

    [Fact]
    public void The_key_hit_handler_takes_keys_before_the_maps_and_the_wheel_as_an_axis()
    {
        var scene = new UiScene([]);
        var handler = new RecordingKeyHit();
        scene.Manager.Input.KeyHitHandler = handler;
        Assert.True(scene.Manager.Input.KeyDown(0x10));
        Assert.True(scene.Manager.Input.KeyUp(0x10));
        scene.Manager.Input.MouseWheel(1);
        Assert.Equal([(0x10, 1u), (0x10, 2u), (8, 0x81u), (8, 0x82u)], handler.Hits.Select(static h => (h.Control.Semantic, h.Activation)));
        Assert.True(scene.Manager.Input.MouseButton(UiMouseButton.Left, down: true));
        Assert.True(scene.Manager.Input.MouseButton(UiMouseButton.Left, down: false));
        scene.Manager.Input.KeyHitHandler = null;
        handler.Hits.Clear();
        scene.Manager.Input.KeyDown(0x10);
        Assert.Empty(handler.Hits);
    }

    private sealed class RecordingKeyHit : IUiKeyHitHandler
    {
        public List<(RetailControl Control, uint Meta, uint Activation)> Hits { get; } = [];

        public bool KeyHit(RetailControl control, uint metaMode, uint activation)
        {
            Hits.Add((control, metaMode, activation));
            return true;
        }
    }
}
