using Lifestone.Client.Diagnostics;
using Lifestone.Client.Preferences;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Dat;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Input;

/// <summary>
/// The client's key map (docs/retail-ui.md section 21.8.2): retail's live map in the input manager and the key map file around it (<c>gmClient::InitKeymap</c> 11.6096 0x00402FE0,
/// <c>SetKeyMapFileName</c> 0x00402020, <c>Cleanup</c> 0x00401EC0; <c>CInputManager_WIN32::AddKeyMap</c> 0x00687AE0 and <c>SaveKeyMap</c> 0x00687C70). It owns the live
/// <see cref="RetailMasterInputMap"/> and publishes it to the router (<see cref="Publish"/>) after every change; the keyboard configuration window edits it. One per UI element manager
/// (<see cref="UiServices.KeyMaps"/>). Game thread only.
/// </summary>
public sealed class RetailKeyMapSession
{
    /// <summary>The string table enum of <c>ID_KeymapHelp</c>, the file's header comment.</summary>
    public const uint HelpTableEnum = 3;

    private const string Category = "retailui";
    private readonly RetailKeyMap _game;
    private readonly RetailKeyMap _engine;
    private readonly IRetailKeymapNames _names;
    private readonly IReadOnlyList<RetailBinding> _extras;
    private readonly ILogSink _log;
    private readonly Func<string?> _helpComment;
    private readonly HashSet<string> _rejected = new(StringComparer.OrdinalIgnoreCase);
    private string? _startup;
    private bool _readOnly;

    /// <summary>A key map over the dat maps, publishing to <paramref name="router"/> (null publishes nowhere).</summary>
    public RetailKeyMapSession(RetailKeyMap game, RetailKeyMap engine, RetailActionMap actions, IRetailKeymapNames names, IRetailKeymapStore store, UiInputRouter? router,
        IEnumerable<RetailBinding>? extras, UiRetailGlitches glitches, ILogSink log, Func<string?>? helpComment = null)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(actions);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(log);
        _game = game;
        _engine = engine;
        Actions = actions;
        _names = names;
        Store = store;
        Router = router;
        _extras = extras?.ToArray() ?? [];
        Glitches = glitches;
        _log = log;
        _helpComment = helpComment ?? (static () => null);
        Conflicts = RetailKeyBindings.ConflictsOf(actions);
        Toggles = RetailKeyBindings.ToggleFunction(actions);
        Live = RetailMasterInputMap.Defaults(game, engine, Conflicts);
    }

    /// <summary>
    /// A key map from <paramref name="dats"/>: KEYMAP 0x10000001 and 1, the action map, the EnumMapper names, and the help comment from <paramref name="strings"/>. Not loaded yet:
    /// <see cref="LoadAtStartup"/> reads the file.
    /// </summary>
    public static RetailKeyMapSession FromDats(DatSet dats, IRetailKeymapStore store, UiInputRouter? router, IEnumerable<RetailBinding>? extras, UiRetailGlitches glitches, ILogSink log,
        IUiStringSource? strings)
    {
        ArgumentNullException.ThrowIfNull(dats);
        return new RetailKeyMapSession(
            RetailKeyMap.Load(dats),
            RetailKeyMap.Load(dats, RetailKeyBindings.EngineKeyMapEnum),
            RetailActionMap.Load(dats),
            new DatKeymapNames(new EnumMapperNames(dats)),
            store,
            router,
            extras,
            glitches,
            log,
            () => strings is not null && strings.TryReference(HelpTableEnum, "ID_KeymapHelp", out var help) && strings.TryGetString(help, out var text) ? text : null);
    }

    /// <summary>
    /// The user's key map on a router with no retail UI (the player's own router): <c>gmClient::InitKeymap</c> (11.6096 0x00402FE0) loads one live map for all of the client's input, so the file
    /// the keyboard window saves binds the player's keys there too. Nothing there edits the map, so it is not written back (the retail UI's host writes it at exit), and the key map glitch flags,
    /// which touch only the keyboard window and that write, do not apply.
    /// </summary>
    public static RetailKeyMapSession LoadWithoutUi(DatSet dats, IRetailKeymapStore store, UserPreferences? preferences, UiInputRouter router, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(router);
        var session = FromDats(dats, store, router, extras: null, UiRetailGlitches.None, log, strings: null);
        session.Preferences = preferences;
        session._readOnly = true;
        session.LoadAtStartup();
        return session;
    }

    /// <summary>
    /// The default file name: retail's is the process's own name with the extension <c>.keymap</c> (<c>gmClient::InitKeymap</c>; the help text names it <c>acclient.keymap</c>), derived here
    /// from the retail exe's name.
    /// </summary>
    public static string DefaultFileName => RetailMapNotes.ExeFileName[..RetailMapNotes.ExeFileName.LastIndexOf('.')] + ".keymap";

    /// <summary>The action map (user-bindable actions, toggles, conflict lists).</summary>
    public RetailActionMap Actions { get; }

    /// <summary>The live key map the router's bindings are published from.</summary>
    public RetailMasterInputMap Live { get; }

    /// <summary>The store the files live in.</summary>
    public IRetailKeymapStore Store { get; }

    /// <summary>The router the bindings are published to, or null.</summary>
    public UiInputRouter? Router { get; }

    /// <summary>The glitches restored (<see cref="UiRetailGlitches.KeymapDefaults"/>, <see cref="UiRetailGlitches.KeymapRefusalRelease"/>, <see cref="UiRetailGlitches.KeymapOverwriteRejected"/>).</summary>
    public UiRetailGlitches Glitches { get; }

    /// <summary>The action map's conflict lists.</summary>
    public Func<uint, IReadOnlyList<uint>> Conflicts { get; }

    /// <summary>The action map's toggle types.</summary>
    public Func<uint, uint, RetailToggleType> Toggles { get; }

    /// <summary>The names the file uses.</summary>
    public IRetailKeymapNames Names => _names;

    /// <summary>Lifestone's own bindings (map 0x7F000001: F7, Scroll Lock, Pause, Num Lock), published with the live map and not user-bindable.</summary>
    public IReadOnlyList<RetailBinding> Extras => _extras;

    /// <summary>The key map file's name (<c>gmClient::m_strKeymapFile</c>), or null before the start-up load.</summary>
    public string? CurrentFileName { get; private set; }

    /// <summary>
    /// The client preferences whose <c>Input.KeymapFile</c> names the start-up file (<see cref="PreferenceTable.KeymapFile"/>: retail registers <c>m_strKeymapFile</c> as that preference,
    /// <c>gmClient::InitPreferences</c> 0x00403170, so <c>UserPreferences.ini</c> keeps it). Null keeps the name in the session only (tests, rigs). The host sets it before <see cref="LoadAtStartup"/>.
    /// </summary>
    public UserPreferences? Preferences { get; set; }

    /// <summary>True once a load ran (<c>m_bKeymapLoaded</c>): the shutdown then writes the live map to <see cref="CurrentFileName"/>.</summary>
    public bool Loaded { get; private set; }

    /// <summary>A counter <see cref="Publish"/> raises (tests read it to see that an edit was published).</summary>
    public int Version { get; private set; }

    /// <summary>How many files <see cref="Save"/> and the shutdown wrote.</summary>
    public int Saves { get; private set; }

    /// <summary>The problems of the last file that was rejected, or empty.</summary>
    public IReadOnlyList<string> LastProblems { get; private set; } = [];

    /// <summary>
    /// <c>gmClient::InitKeymap</c> at start-up: the name is <paramref name="name"/>, else the <c>Input.KeymapFile</c> preference, else <see cref="DefaultFileName"/>; the live map is cleared, the file merged in
    /// (all or nothing), then the game and engine maps (forced), so the file's bindings come first and the defaults fill what it does not bind; then the bindings are published.
    /// </summary>
    public void LoadAtStartup(string? name = null) => Load(name ?? StartupFileName ?? DefaultFileName);

    /// <summary>The start-up file the preference names, or null for the default (an empty preference, as retail's <c>InitKeymap</c> reads it).</summary>
    public string? StartupFileName
    {
        get
        {
            var name = Preferences is { } prefs ? prefs.GetText(PreferenceTable.KeymapFile) : _startup;
            return string.IsNullOrEmpty(name) ? null : name;
        }
    }

    /// <summary>
    /// <c>gmClient::InitKeymap</c> with a name (the window's Load File..., <c>HandleCloseLoadKeymapDialog</c> 0x004DB880): as <see cref="LoadAtStartup"/>, for <paramref name="name"/>. The name
    /// becomes the start-up preference, as InitKeymap assigns it to <c>m_strKeymapFile</c>, the preference <see cref="PreferenceTable.KeymapFile"/> (<c>gmClient::InitPreferences</c> 0x00403170).
    /// </summary>
    public void Load(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        CurrentFileName = name;
        KeepPreference(name);
        Live.Clear();

        // Retail's input manager holds the system devices and matches a file's devices to them by GUID, so the file's device order cannot move a binding to another device. The live
        // map starts with the dats' devices (keyboard 0, mouse 1, which the router's bindings expect), and the merge maps the file's indices onto them by GUID.
        foreach (var device in RetailMasterInputMap.FromKeyMap(_game, Conflicts).Devices)
        {
            Live.AddDevice(device);
        }

        LastProblems = [];
        string? text;
        try
        {
            text = Store.Read(name);
        }
        catch (InvalidOperationException ex)
        {
            text = null;
            _log.Warn(Category, $"the key map file {name} could not be read ({ex.Message}); the default bindings apply");
        }

        if (text is not null)
        {
            var read = RetailKeymapFile.Parse(text, _names, Actions, Conflicts);
            if (read.Map is { } file)
            {
                Live.Merge(file, force: true);
                _rejected.Remove(name);
                _log.Info(Category, $"the key map file {name} was loaded ({file.Count} bindings)");
            }
            else
            {
                Live.Clear(); // CInputManager_WIN32::AddKeyMap(file): a failed read leaves the map cleared
                _rejected.Add(name);
                LastProblems = read.Problems;
                _log.Warn(Category, $"the key map file {name} was rejected as retail rejects it (any error rejects the whole file); the default bindings apply. Problems: {string.Join("; ", read.Problems)}");
            }
        }
        else
        {
            _log.Info(Category, _readOnly
                ? $"no key map file {name} yet: the default bindings apply (this router never writes the file)"
                : $"no key map file {name} yet: the default bindings apply, and the file is written at exit");
        }

        Live.Merge(RetailMasterInputMap.FromKeyMap(_game, Conflicts), force: true);
        Live.Merge(RetailMasterInputMap.FromKeyMap(_engine, Conflicts), force: true);
        Loaded = true;
        Publish();
    }

    /// <summary>
    /// The router's bindings from the live map with Lifestone's own added (retail's input manager searches its live map directly). Rebuilding costs about 1 ms (docs/session.md section 27), so it
    /// runs only after a change, never per frame.
    /// </summary>
    public void Publish()
    {
        Version++;
        if (Router is { } router)
        {
            router.Bindings = RetailKeyBindings.FromMap(Live, Toggles).With(_extras);
        }
    }

    /// <summary><c>gmKeyboardUI::RestoreDefaultValues</c> (0x004DB4B0): the live map cleared, then the game and engine maps added (forced); published.</summary>
    public void RestoreDefaults()
    {
        Live.CopyFrom(RetailMasterInputMap.Defaults(_game, _engine, Conflicts));
        Publish();
    }

    /// <summary>
    /// The defaults the window's rows hold (<c>gmKeyboardUI::InitOptions</c>, 0x004DE540). Lifestone's fix: exactly the map Defaults builds. With <see cref="UiRetailGlitches.KeymapDefaults"/>,
    /// retail's: the dat's game map unfiltered with the engine map merged in, unforced, checked against the live map.
    /// </summary>
    public RetailMasterInputMap DefaultsForRows()
    {
        if ((Glitches & UiRetailGlitches.KeymapDefaults) == 0)
        {
            return RetailMasterInputMap.Defaults(_game, _engine, Conflicts);
        }

        var map = RetailMasterInputMap.FromKeyMap(_game, Conflicts);
        map.Merge(RetailMasterInputMap.FromKeyMap(_engine, Conflicts), force: false, checkAgainst: Live);
        return map;
    }

    /// <summary>The files the load dialog lists.</summary>
    public IReadOnlyList<string> List() => Store.List();

    /// <summary>True when <paramref name="name"/> exists in the store.</summary>
    public bool Exists(string name) => Store.Exists(name);

    /// <summary>True when <paramref name="name"/> exists and cannot be written, or when the store cannot tell.</summary>
    public bool IsReadOnly(string name)
    {
        try
        {
            return Store.IsReadOnly(name);
        }
        catch (InvalidOperationException ex)
        {
            _log.Warn(Category, $"the key map file {name} could not be inspected ({ex.Message}); it is treated as read-only");
            return true;
        }
    }

    /// <summary>
    /// The write half of <c>gmKeyboardUI::SaveKeymap</c> (0x004DDC20): the file name becomes <paramref name="name"/> (<c>gmClient::SetKeyMapFileName</c>), the live map is written to it
    /// (<c>CInputManager_WIN32::SaveKeyMap</c>) and the name is kept as the start-up preference. False when the store refused the write.
    /// </summary>
    public bool Save(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        CurrentFileName = name;
        if (!Write(name))
        {
            return false;
        }

        KeepPreference(name);
        return true;
    }

    // InitKeymap assigns the name to m_strKeymapFile, the preference: the next start loads it, and the preferences file keeps it (written at exit and at a Config tab commit).
    private void KeepPreference(string name)
    {
        if (Preferences is { } prefs)
        {
            prefs.Set(PreferenceTable.KeymapFile, name, userRequested: true);
        }
        else
        {
            _startup = name;
        }
    }

    /// <summary>
    /// <c>gmClient::Cleanup</c>: when a file name is set and the map was loaded, the live map is written to it (so edits the window's toggle key closed, neither OK nor Cancel, are kept). A file
    /// that was rejected at its load is not overwritten unless <see cref="UiRetailGlitches.KeymapOverwriteRejected"/> restores retail's overwrite.
    /// </summary>
    public bool SaveAtShutdown()
    {
        if (CurrentFileName is not { } name || !Loaded)
        {
            return false;
        }

        if (_rejected.Contains(name) && (Glitches & UiRetailGlitches.KeymapOverwriteRejected) == 0)
        {
            _log.Warn(Category, $"the key map file {name} was rejected at its load, so the exit does not write the defaults over it (Lifestone's fix; --retail-bindings-file-overwrite restores retail's overwrite)");
            return false;
        }

        return Write(name);
    }

    /// <summary>The key map file's text of the live map (what <see cref="Save"/> writes).</summary>
    public string FormatLive() => RetailKeymapFile.Format(Live, _names, _helpComment());

    private bool Write(string name)
    {
        try
        {
            Store.Write(name, FormatLive());
            _rejected.Remove(name);
            Saves++;
            _log.Info(Category, $"the key map was written to {name}");
            return true;
        }
        catch (InvalidOperationException ex)
        {
            _log.Warn(Category, $"the key map file {name} could not be written: {ex.Message}");
            return false;
        }
    }
}
