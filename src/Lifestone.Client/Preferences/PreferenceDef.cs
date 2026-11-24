namespace Lifestone.Client.Preferences;

/// <summary>The data type of a client preference (retail's <c>GRPTypedVariableObject</c> kinds: <c>UIPreferences</c> data types 4 bool, 3 float, 2 enum; a text file name).</summary>
public enum PreferenceKind
{
    /// <summary>True or false (<c>True</c>/<c>False</c> in the file).</summary>
    Bool,

    /// <summary>A float inside <see cref="PreferenceDef.Min"/> .. <see cref="PreferenceDef.Max"/> (<c>%.2f</c> in the file).</summary>
    Float,

    /// <summary>A choice: a uint value, written as its engine choice string (<see cref="PreferenceDef.FileChoices"/>), else as <c>%i</c>.</summary>
    Choice,

    /// <summary>A text value (a file name such as S03's keymap).</summary>
    Text,
}

/// <summary>
/// One client preference (docs/retail-ui.md section 21.8.1): retail registers it twice, once in the engine's <c>UserPreferences</c> (the owning subsystem's variable, its start value and the file's choice
/// strings; <c>UserPreferences::RegisterPreference</c>) and once in the UI's <c>UIPreferences</c> (the label and tooltip tokens of string table 0x10000003, the slider's range, the menu's tokens;
/// <c>gmClient::InitUIPreferences</c>, 11.6096 0x004037B0). Lifestone keeps both halves in one record.
/// </summary>
/// <param name="Name">The preference's name, <c>Section.Key</c> (retail's dotted name; the file's section is the part before the first dot).</param>
/// <param name="Kind">Its data type.</param>
/// <param name="Start">The value without a file (<c>bool</c>, <c>float</c>, <c>uint</c> or <c>string</c> by <paramref name="Kind"/>).</param>
/// <param name="Source">Where the start value and the range come from (the retail function and address, or the decompile line).</param>
public sealed record PreferenceDef(string Name, PreferenceKind Kind, object Start, string Source)
{
    /// <summary>The float range's lower end (<c>UIPreferences::SetPreferenceRange</c>); 0 by default.</summary>
    public float Min { get; init; }

    /// <summary>The float range's upper end; 1 by default.</summary>
    public float Max { get; init; } = 1f;

    /// <summary>The engine's choice strings, in the file (<c>Render_TextureFiltering_Choices</c> and the like); empty writes the number.</summary>
    public IReadOnlyList<string> FileChoices { get; init; } = [];

    /// <summary>The engine's choice values (<c>Render_LandscapeDrawDistance_Values</c> and the like); empty: the choice's index is its value.</summary>
    public IReadOnlyList<uint> ChoiceValues { get; init; } = [];

    /// <summary>The UI's label token in table 0x10000003 (<c>UIPreferences::AttachPreference</c>); empty for a preference with no control.</summary>
    public string LabelToken { get; init; } = string.Empty;

    /// <summary>The UI's menu tokens in table 0x10000003 (<c>UIPreferences::SetEnumChoices</c>), one per choice; empty for a menu of the engine's literal strings.</summary>
    public IReadOnlyList<string> MenuTokens { get; init; } = [];

    /// <summary>True for the display resolution, whose value is the mode's width and height packed <c>w &lt;&lt; 16 | h</c> and whose file text is <c>%ix%i</c> (<c>Device::InitializeDisplayPreferences</c>, 11.6096 0x0043B2D0).</summary>
    public bool PackedSize { get; init; }

    /// <summary>The tooltip token: the label's with <c>_Help</c> (gmClient::InitUIPreferences attaches both).</summary>
    public string TooltipToken => LabelToken.Length == 0 ? string.Empty : LabelToken + "_Help";

    /// <summary>The file's section (the name before the first dot; <c>Default</c> without one, as <c>UserPreferences::Save</c> 0x00438230).</summary>
    public string Section => Name.IndexOf('.', StringComparison.Ordinal) is var dot and > 0 ? Name[..dot] : "Default";

    /// <summary>The file's key (the name after the first dot).</summary>
    public string Key => Name.IndexOf('.', StringComparison.Ordinal) is var dot and > 0 ? Name[(dot + 1)..] : Name;

    /// <summary>The number of choices (the file's or the menu's).</summary>
    public int ChoiceCount => Math.Max(FileChoices.Count, Math.Max(MenuTokens.Count, ChoiceValues.Count));

    /// <summary>The value of the choice at <paramref name="index"/>.</summary>
    public uint ChoiceValue(int index) => ChoiceValues.Count > 0 ? ChoiceValues[index] : (uint)index;

    /// <summary>The index of the choice whose value is <paramref name="value"/>, or -1.</summary>
    public int IndexOfValue(uint value)
    {
        for (var i = 0; i < ChoiceCount; i++)
        {
            if (ChoiceValue(i) == value)
            {
                return i;
            }
        }

        return -1;
    }
}

/// <summary>A preference's change (<c>UIPreferences::ModifyPreference</c> then <c>SendNotice_UserPreferenceChanged</c>).</summary>
/// <param name="Name">The preference.</param>
/// <param name="Old">Its value before.</param>
/// <param name="New">Its value now.</param>
/// <param name="UserRequested">True for a player's change on the page (retail's <c>Apply(true)</c>).</param>
public readonly record struct PreferenceChanged(string Name, object Old, object New, bool UserRequested);

/// <summary>What a load took from the file.</summary>
/// <param name="Applied">Known keys whose value was read.</param>
/// <param name="Unknown">Keys no preference has (kept for the next save).</param>
/// <param name="Bad">Known keys whose value could not be read, and lines that were neither a section nor a key (each keeps the start value).</param>
public readonly record struct PreferencesLoad(int Applied, int Unknown, int Bad);
