using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.Preferences;

/// <summary>
/// The client's preferences (docs/retail-ui.md section 21.8.1): retail's engine <c>UserPreferences</c> and UI <c>UIPreferences</c> in one (each preference's value, range and file text), kept in
/// <c>UserPreferences.ini</c> (<c>UserPreferences::FindDefaultFile</c>, 11.6096 0x00437FE0). Read once at start (<c>Client::InitPreferences</c> 0x00412310 then <c>UserPreferences::Load</c> 0x00438940); retail
/// writes it only at exit (<c>Client::CleanupPreferences</c> 0x004115A0) and when the keyboard window saves a keymap; Lifestone also writes it at each Apply on the Config tab (a crash loses nothing).
/// </summary>
/// <remarks>
/// <para><b>Changes</b> (<c>UIPreferences::ModifyPreference</c>, 11.4186 0x005DDAE0): <see cref="Set"/> writes the value at once (a float clamped to its range) and raises <see cref="Changed"/> when it differs,
/// so whatever reads the preference follows at once. Main thread only.</para>
/// <para><b>Other files.</b> A key no preference has is kept and written back as it was read; a known key whose value cannot be read keeps the start value (counted as bad).</para>
/// </remarks>
public sealed class UserPreferences
{
    /// <summary>The file's name (retail's, beside the executable; Lifestone's in the store).</summary>
    public const string FileName = "UserPreferences.ini";

    private readonly List<PreferenceDef> _defs = [];
    private readonly Dictionary<string, PreferenceDef> _byName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<UserPreferencesFile.Entry> _unknown = [];

    /// <summary>The preferences of <paramref name="defs"/> (default <see cref="PreferenceTable.All"/>), each at its start value.</summary>
    public UserPreferences(IEnumerable<PreferenceDef>? defs = null, ILogSink? log = null)
    {
        Log = log ?? NullLogSink.Instance;
        foreach (var def in defs ?? PreferenceTable.All)
        {
            Register(def);
        }
    }

    /// <summary>Where a refused write or a bad file is logged.</summary>
    public ILogSink Log { get; }

    /// <summary>Where <see cref="Save"/> writes (the window layouts' store, <c>--layout-store</c>); null saves nothing.</summary>
    public IScreenLayoutStore? Store { get; set; }

    /// <summary>True when a value changed since the last load or save.</summary>
    public bool Dirty { get; private set; }

    /// <summary>The preferences, in registration order.</summary>
    public IReadOnlyList<PreferenceDef> Defs => _defs;

    /// <summary>The display resolution menu's sizes (the host sets them from the adapter, <see cref="DisplayModes.FromAdapter"/>; empty: the current size alone).</summary>
    public IReadOnlyList<(int Width, int Height)> DisplayModeChoices { get; set; } = [];

    /// <summary>How many times <see cref="Save"/> wrote the file.</summary>
    public int Saves { get; private set; }

    /// <summary>A preference changed (<c>UserPreferenceChanged</c>): name, old and new values, and whether the player asked for it.</summary>
    public event Action<PreferenceChanged>? Changed;

    /// <summary>
    /// <c>UserPreferences::RegisterPreference</c>: adds a preference at its start value (S03 adds <c>Input.KeymapFile</c> this way). A second registration of a name keeps the first and logs; false then.
    /// </summary>
    public bool Register(PreferenceDef def)
    {
        ArgumentNullException.ThrowIfNull(def);
        if (_byName.ContainsKey(def.Name))
        {
            Log.Warn("preferences", $"the preference {def.Name} is registered twice; the first registration is kept");
            return false;
        }

        _defs.Add(def);
        _byName[def.Name] = def;
        _values[def.Name] = def.Start;
        TakeLoadedValue(def);
        return true;
    }

    // A preference registered after the load (S03's keymap file) takes the file's value, which the load kept as an unknown key, and the key leaves the unknown list so the file holds it once.
    private void TakeLoadedValue(PreferenceDef def)
    {
        for (var i = _unknown.Count - 1; i >= 0; i--)
        {
            var entry = _unknown[i];
            var name = entry.Section.Equals("Default", StringComparison.OrdinalIgnoreCase) ? entry.Key : entry.Section + "." + entry.Key;
            if (!string.Equals(name, def.Name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _unknown.RemoveAt(i);
            if (UserPreferencesFile.TryParseValue(def, entry.Value, out var value) && TryCoerce(def, value, out var coerced))
            {
                _values[def.Name] = coerced;
            }
            else
            {
                Log.Warn("preferences", $"{FileName}: [{entry.Section}] {entry.Key}={entry.Value} cannot be read; the preference keeps {UserPreferencesFile.FormatValue(def, _values[def.Name])}");
            }
        }
    }

    /// <summary>The preference named <paramref name="name"/>, or null.</summary>
    public PreferenceDef? Def(string name) => _byName.TryGetValue(name, out var def) ? def : null;

    /// <summary>True when the preference exists (what <c>ModifyPreference</c> reports).</summary>
    public bool Exists(string name) => _byName.ContainsKey(name);

    /// <summary>The value now (boxed: bool, float, uint or string); throws for an unknown name.</summary>
    public object Get(string name) => _values.TryGetValue(name, out var value) ? value : throw new KeyNotFoundException($"no preference {name}");

    /// <summary>A bool preference's value.</summary>
    public bool GetBool(string name) => (bool)Get(name);

    /// <summary>A float preference's value.</summary>
    public float GetFloat(string name) => (float)Get(name);

    /// <summary>A choice preference's value.</summary>
    public uint GetChoice(string name) => (uint)Get(name);

    /// <summary>A text preference's value.</summary>
    public string GetText(string name) => (string)Get(name);

    /// <summary>
    /// <c>UIPreferences::ModifyPreference</c>: sets the value (a float clamped to the range, converted to the preference's type); raises <see cref="Changed"/> and marks the file dirty when it changed.
    /// Returns true when the value changed; false for an unknown name, a value of the wrong type, or the same value.
    /// </summary>
    public bool Set(string name, object value, bool userRequested)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!_byName.TryGetValue(name, out var def) || !TryCoerce(def, value, out var coerced))
        {
            Log.Warn("preferences", $"refused a write of {value} to the preference {name} (unknown, or not a {def?.Kind})");
            return false;
        }

        var old = _values[def.Name];
        if (old.Equals(coerced))
        {
            return false;
        }

        _values[def.Name] = coerced;
        Dirty = true;
        Changed?.Invoke(new PreferenceChanged(def.Name, old, coerced, userRequested));
        return true;
    }

    /// <summary>Sets a start value the host reads from the live engine (the window's size and mode) before the file is loaded: no event, not dirty.</summary>
    public void Initialize(string name, object value)
    {
        if (_byName.TryGetValue(name, out var def) && TryCoerce(def, value, out var coerced))
        {
            _values[def.Name] = coerced;
        }
    }

    /// <summary>Reads the file's text (null or empty: nothing to read): every known key's value; the unknown keys are kept. Raises no <see cref="Changed"/>: the host applies the values after it.</summary>
    public PreferencesLoad Load(string? text)
    {
        _unknown.Clear();
        var entries = UserPreferencesFile.Parse(text, out var bad);
        var applied = 0;
        foreach (var entry in entries)
        {
            var name = entry.Section.Equals("Default", StringComparison.OrdinalIgnoreCase) ? entry.Key : entry.Section + "." + entry.Key;
            if (!_byName.TryGetValue(name, out var def))
            {
                _unknown.Add(entry);
                continue;
            }

            if (UserPreferencesFile.TryParseValue(def, entry.Value, out var value) && TryCoerce(def, value, out var coerced))
            {
                _values[def.Name] = coerced;
                applied++;
            }
            else
            {
                bad++;
                Log.Warn("preferences", $"{FileName}: [{entry.Section}] {entry.Key}={entry.Value} cannot be read; the preference keeps {UserPreferencesFile.FormatValue(def, _values[def.Name])}");
            }
        }

        Dirty = false;
        return new PreferencesLoad(applied, _unknown.Count, bad);
    }

    /// <summary>The file's text now (<c>UserPreferences::Save</c>'s content).</summary>
    public string Format() => UserPreferencesFile.Format(_defs, def => _values[def.Name], _unknown);

    /// <summary>Writes the file to <see cref="Store"/> (when there is one); false when there is none or the write failed (logged).</summary>
    public bool Save()
    {
        if (Store is null)
        {
            return false;
        }

        try
        {
            Store.Write(FileName, Format());
            Dirty = false;
            Saves++;
            return true;
        }
        catch (IOException e)
        {
            Log.Warn("preferences", $"{FileName} could not be written: {e.Message}");
            return false;
        }
        catch (UnauthorizedAccessException e)
        {
            Log.Warn("preferences", $"{FileName} could not be written: {e.Message}");
            return false;
        }
    }

    private static bool TryCoerce(PreferenceDef def, object value, out object coerced)
    {
        coerced = value;
        switch (def.Kind)
        {
            case PreferenceKind.Bool when value is bool:
                return true;
            case PreferenceKind.Float when value is float or double or int:
                var f = Convert.ToSingle(value, System.Globalization.CultureInfo.InvariantCulture);
                if (!float.IsFinite(f))
                {
                    return false;
                }

                coerced = Math.Clamp(f, def.Min, def.Max);
                return true;
            case PreferenceKind.Choice when value is uint:
                return true;
            case PreferenceKind.Choice when value is int i && i >= 0:
                coerced = (uint)i;
                return true;
            case PreferenceKind.Text when value is string:
                return true;
            default:
                return false;
        }
    }
}
