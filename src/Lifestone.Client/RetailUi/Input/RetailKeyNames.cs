using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Input;

/// <summary>The operating system's name for a keyboard key or a mouse control (retail's DirectInput object name, <c>IDirectInputDevice8::GetObjectInfo</c>), or null when it has none.</summary>
public interface IUiKeyNameSource
{
    /// <summary>The name of the keyboard key with DirectInput scan code <paramref name="dik"/> (0x80 marks an extended key), or null.</summary>
    string? KeyName(int dik);

    /// <summary>
    /// The name of the mouse control at DirectInput data offset <paramref name="offset"/> (<c>DIMOFS_*</c>): null when the host could not read the mouse's names (<see cref="MouseProblem"/> says
    /// why), and empty when it read them and the mouse has no control there (an optional button or the wheel the mouse lacks).
    /// </summary>
    string? MouseName(int offset) => null;

    /// <summary>Why the mouse's names could not be read, or null.</summary>
    string? MouseProblem => null;
}

/// <summary>
/// A control's name as the keyboard configuration window shows it (docs/retail-ui.md section 21.8.2): <c>CInputManager_WIN32::GetNameFromKey</c> (11.6096 0x00688F70) over
/// <c>GetNameFromKey_Internal</c> (0x00688890). The meta keys' names first, lowest meta bit first (<c>CMasterInputMap::KeyFromMetaMode</c> 0x0068E7E0 picks each bit's first meta key;
/// <c>GetNameFromMetaKey</c> 0x00688F50 reads only the override table enum 5), then the key's (only the override table enum 4), joined with <c>ID_KeyDescDelimiter</c> (table enum 3).
/// Table 4 holds Left Alt and Left Ctrl, table 5 the Windows keys, so a Ctrl or Alt meta key takes the operating system's name, as retail asked DirectInput; with a sub-control,
/// <c>ID_KeyNameWithSubControl</c> with <c>ID_sci_*</c>. A key or a mouse control no table names takes the host's name (<see cref="IUiKeyNameSource"/>: DirectInput's object name on Windows),
/// and the virtual device's mouse-look control the exe's own word (<see cref="RetailExeText.MouseLookName"/>). A mouse control DirectInput has no object for is named by nothing, as in retail.
/// </summary>
/// <remarks>
/// Lifestone's placeholders, logged once each: with no host name for a key, or no read of the mouse's names (tests, a host that is not Windows, a failed DirectInput query), its name is its
/// DirectInput name without the prefix (<c>TODO(s03-key-names)</c>, <c>TODO(s03-mouse-control-names)</c> with the host's reason), and with no exe beside the dats the mouse-look control's is
/// too (<c>TODO(s03-mouse-look-name)</c>).
/// </remarks>
public sealed class RetailKeyNames
{
    /// <summary>The override table enum for keys.</summary>
    public const uint KeyOverrideTable = 4;

    /// <summary>The override table enum for meta keys.</summary>
    public const uint MetaKeyOverrideTable = 5;

    private readonly IUiStringSource? _strings;
    private readonly IUiKeyNameSource? _os;
    private readonly Action<string, string> _logOnce;
    private readonly Func<RetailExeText>? _exeText;

    /// <summary>
    /// Names from <paramref name="strings"/>, <paramref name="os"/> and <paramref name="exeText"/> (the user's exe, <c>UiServices.ExeText</c>); <paramref name="logOnce"/> takes a key and a message
    /// (the element manager's <c>LogOnce</c>).
    /// </summary>
    public RetailKeyNames(IUiStringSource? strings, IUiKeyNameSource? os, Action<string, string> logOnce, Func<RetailExeText>? exeText = null)
    {
        ArgumentNullException.ThrowIfNull(logOnce);
        _strings = strings;
        _os = os;
        _logOnce = logOnce;
        _exeText = exeText;
    }

    /// <summary>The name of <paramref name="control"/> with its meta keys, as the row's key buttons show it; null when the control has no name.</summary>
    public string? NameOf(in RetailQualifiedControl control, RetailMasterInputMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (ControlName(control.Control, map, meta: false) is not { } key)
        {
            return null;
        }

        var delimiter = Table(3, "ID_KeyDescDelimiter") ?? "+";
        var text = new System.Text.StringBuilder();
        for (var bit = 0; bit < 32; bit++)
        {
            var mask = 1u << bit;
            if ((control.MetaMode & mask) != 0 && map.TryKeyFromMetaMode(mask, out var metaKey) && ControlName(metaKey, map, meta: true) is { } name)
            {
                text.Append(name).Append(delimiter);
            }
        }

        return text.Append(key).ToString();
    }

    /// <summary>The name of one control, without meta keys (<c>GetNameFromKey_Internal</c>).</summary>
    public string? ControlName(RetailControl control, RetailMasterInputMap map, bool meta)
    {
        ArgumentNullException.ThrowIfNull(map);
        var type = map.DeviceTypeOf(control);
        if (DirectInputNames.NameOf(type, control.Semantic) is not { } diName)
        {
            return null;
        }

        // GetNameFromKey_Internal: the override table first; else the device's DirectInput object name (GetObjectInfo by offset); else, for the virtual device's control 1, the exe's word.
        var name = Table(meta ? MetaKeyOverrideTable : KeyOverrideTable, diName);
        if (name is null && type == RetailDeviceType.Keyboard)
        {
            name = _os?.KeyName(control.Semantic);
            if (name is null)
            {
                _logOnce("s03:key-names", "TODO(s03-key-names): this host gave no name for a key, so the keyboard configuration window names it by its DirectInput name (DIK_ dropped); retail shows the operating system's names");
            }
        }
        else if (name is null && type == RetailDeviceType.Mouse)
        {
            // Empty when the mouse was read and has no object at that offset: GetNameFromKey_Internal's name stays empty when GetObjectInfo fails, with no fallback.
            name = _os?.MouseName(control.Semantic);
            if (name is null)
            {
                _logOnce("s03:mouse-names", $"TODO(s03-mouse-control-names): this host gave no names for the mouse ({_os?.MouseProblem ?? "no name source on this host"}), so a mouse control is named by its DirectInput name (DIMOFS_ dropped); retail shows DirectInput's names for the system mouse");
            }
        }
        else if (name is null && type == RetailDeviceType.Virtual && control.Semantic == 1)
        {
            var exe = _exeText?.Invoke();
            name = exe?.Line(RetailExeText.MouseLookName);
            if (name is null)
            {
                _logOnce("s03:mouse-look-name", $"TODO(s03-mouse-look-name): the mouse-look control's name is read from acclient.exe (CInputManager_WIN32::GetNameFromKey_Internal 0x00688890), which gave none ({exe?.Problem ?? "no exe beside the dats"}); its DirectInput name stands in");
            }
        }

        if (name is null)
        {
            var cut = diName.IndexOf('_', StringComparison.Ordinal);
            name = cut >= 0 ? diName[(cut + 1)..] : diName;
        }

        if (control.SubControl != 0)
        {
            var subToken = control.SubControl switch
            {
                1 => "ID_sci_PositiveAxis",
                2 => "ID_sci_NegativeAxis",
                3 => "ID_sci_POVUp",
                4 => "ID_sci_POVRight",
                5 => "ID_sci_POVDown",
                6 => "ID_sci_POVLeft",
                _ => null,
            };
            if (subToken is not null && Table(3, subToken) is { } sub && _strings is not null && _strings.TryReference(3, "ID_KeyNameWithSubControl", out var both))
            {
                var variables = new UiStringVariables().SetText("KEY", name).SetText("SUBCONTROL", sub);
                if (_strings.TryGetString(both, variables, out var joined))
                {
                    return joined;
                }
            }
        }

        return name;
    }

    private string? Table(uint tableEnum, string token) =>
        _strings is not null && _strings.TryReference(tableEnum, token, out var reference) && _strings.TryGetString(reference, out var text) ? text : null;
}
