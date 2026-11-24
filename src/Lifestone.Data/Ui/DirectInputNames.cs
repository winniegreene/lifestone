using System.Collections.Frozen;

namespace Lifestone.Data.Ui;

/// <summary>
/// The names a key map file gives a control's semantic (retail's <c>ControlNameMapper</c>: <c>LoadSemantics</c> 11.6096 0x0068C770 registers 248 names, <c>GetNameBySemantic</c>
/// 0x0068B800 and <c>GetSemanticByName</c> read them). They are DirectInput's own identifiers (dinput.h: <c>DIK_*</c> for keys, <c>DIMOFS_*</c> for the mouse, <c>DIJOFS_*</c> for
/// joysticks) and one of retail's (<c>DIV_MOUSELOOK</c>, the virtual device), so they are listed here, not read from the exe. See docs/retail-ui.md section 21.8.2.
/// </summary>
/// <remarks>
/// Several names share a semantic (<c>DIK_BACK</c> and <c>DIK_BACKSPACE</c>, <c>DIMOFS_Z</c> and <c>DIMOFS_WHEEL</c>, ...); every name is read. The name written for a semantic is
/// the one <c>GetNameBySemantic</c> meets first walking its device's hash table: <c>AddKeySemantic</c> (0x0068C560) files each name by its third letter into a table of 23 buckets (the
/// <c>ControlNameMapper</c> constructor 0x0068D5B0 asks for 0x17, which is in the exe's bucket-size table), at bucket <c>compute_str_hash</c> modulo 23, newest first in its bucket
/// (<c>IntrusiveHashTable::add_internal</c>), and the walk goes bucket by bucket from the first.
/// </remarks>
public static class DirectInputNames
{
    private static readonly (string Name, int Semantic)[] KeyboardNames =
    [
        ("DIK_ESCAPE", 0x01), ("DIK_1", 0x02), ("DIK_2", 0x03), ("DIK_3", 0x04), ("DIK_4", 0x05), ("DIK_5", 0x06), ("DIK_6", 0x07), ("DIK_7", 0x08), ("DIK_8", 0x09), ("DIK_9", 0x0A),
        ("DIK_0", 0x0B), ("DIK_MINUS", 0x0C), ("DIK_EQUALS", 0x0D), ("DIK_BACK", 0x0E), ("DIK_TAB", 0x0F), ("DIK_Q", 0x10), ("DIK_W", 0x11), ("DIK_E", 0x12), ("DIK_R", 0x13),
        ("DIK_T", 0x14), ("DIK_Y", 0x15), ("DIK_U", 0x16), ("DIK_I", 0x17), ("DIK_O", 0x18), ("DIK_P", 0x19), ("DIK_LBRACKET", 0x1A), ("DIK_RBRACKET", 0x1B), ("DIK_RETURN", 0x1C),
        ("DIK_LCONTROL", 0x1D), ("DIK_A", 0x1E), ("DIK_S", 0x1F), ("DIK_D", 0x20), ("DIK_F", 0x21), ("DIK_G", 0x22), ("DIK_H", 0x23), ("DIK_J", 0x24), ("DIK_K", 0x25), ("DIK_L", 0x26),
        ("DIK_SEMICOLON", 0x27), ("DIK_APOSTROPHE", 0x28), ("DIK_GRAVE", 0x29), ("DIK_LSHIFT", 0x2A), ("DIK_BACKSLASH", 0x2B), ("DIK_Z", 0x2C), ("DIK_X", 0x2D), ("DIK_C", 0x2E),
        ("DIK_V", 0x2F), ("DIK_B", 0x30), ("DIK_N", 0x31), ("DIK_M", 0x32), ("DIK_COMMA", 0x33), ("DIK_PERIOD", 0x34), ("DIK_SLASH", 0x35), ("DIK_RSHIFT", 0x36), ("DIK_MULTIPLY", 0x37),
        ("DIK_LMENU", 0x38), ("DIK_SPACE", 0x39), ("DIK_CAPITAL", 0x3A), ("DIK_F1", 0x3B), ("DIK_F2", 0x3C), ("DIK_F3", 0x3D), ("DIK_F4", 0x3E), ("DIK_F5", 0x3F), ("DIK_F6", 0x40),
        ("DIK_F7", 0x41), ("DIK_F8", 0x42), ("DIK_F9", 0x43), ("DIK_F10", 0x44), ("DIK_F11", 0x57), ("DIK_F12", 0x58), ("DIK_F13", 0x64), ("DIK_F14", 0x65), ("DIK_F15", 0x66),
        ("DIK_NUMLOCK", 0x45), ("DIK_SCROLL", 0x46), ("DIK_NUMPAD7", 0x47), ("DIK_NUMPAD8", 0x48), ("DIK_NUMPAD9", 0x49), ("DIK_SUBTRACT", 0x4A), ("DIK_NUMPAD4", 0x4B),
        ("DIK_NUMPAD5", 0x4C), ("DIK_NUMPAD6", 0x4D), ("DIK_ADD", 0x4E), ("DIK_NUMPAD1", 0x4F), ("DIK_NUMPAD2", 0x50), ("DIK_NUMPAD3", 0x51), ("DIK_NUMPAD0", 0x52),
        ("DIK_DECIMAL", 0x53), ("DIK_NUMPADENTER", 0x9C), ("DIK_RCONTROL", 0x9D), ("DIK_NUMPADCOMMA", 0xB3), ("DIK_DIVIDE", 0xB5), ("DIK_SYSRQ", 0xB7), ("DIK_RMENU", 0xB8),
        ("DIK_PAUSE", 0xC5), ("DIK_HOME", 0xC7), ("DIK_UP", 0xC8), ("DIK_PRIOR", 0xC9), ("DIK_LEFT", 0xCB), ("DIK_RIGHT", 0xCD), ("DIK_END", 0xCF), ("DIK_DOWN", 0xD0),
        ("DIK_NEXT", 0xD1), ("DIK_INSERT", 0xD2), ("DIK_DELETE", 0xD3), ("DIK_LWIN", 0xDB), ("DIK_RWIN", 0xDC), ("DIK_APPS", 0xDD), ("DIK_MUTE", 0xA0), ("DIK_CALCULATOR", 0xA1),
        ("DIK_PLAYPAUSE", 0xA2), ("DIK_MEDIASTOP", 0xA4), ("DIK_VOLUMEDOWN", 0xAE), ("DIK_VOLUMEUP", 0xB0), ("DIK_WEBHOME", 0xB2), ("DIK_WEBSEARCH", 0xE5),
        ("DIK_WEBFAVORITES", 0xE6), ("DIK_WEBREFRESH", 0xE7), ("DIK_WEBSTOP", 0xE8), ("DIK_WEBFORWARD", 0xE9), ("DIK_WEBBACK", 0xEA), ("DIK_MYCOMPUTER", 0xEB), ("DIK_MAIL", 0xEC),
        ("DIK_MEDIASELECT", 0xED), ("DIK_OEM_102", 0x56), ("DIK_ABNT_C1", 0x73), ("DIK_YEN", 0x7D), ("DIK_ABNT_C2", 0x7E), ("DIK_NUMPADEQUALS", 0x8D), ("DIK_PREVTRACK", 0x90),
        ("DIK_AT", 0x91), ("DIK_COLON", 0x92), ("DIK_UNDERLINE", 0x93), ("DIK_STOP", 0x95), ("DIK_AX", 0x96), ("DIK_UNLABELED", 0x97), ("DIK_NEXTTRACK", 0x99),
        ("DIK_BACKSPACE", 0x0E), ("DIK_NUMPADSTAR", 0x37), ("DIK_LALT", 0x38), ("DIK_CAPSLOCK", 0x3A), ("DIK_NUMPADMINUS", 0x4A), ("DIK_NUMPADPLUS", 0x4E),
        ("DIK_NUMPADPERIOD", 0x53), ("DIK_NUMPADSLASH", 0xB5), ("DIK_RALT", 0xB8), ("DIK_UPARROW", 0xC8), ("DIK_PGUP", 0xC9), ("DIK_LEFTARROW", 0xCB), ("DIK_RIGHTARROW", 0xCD),
        ("DIK_DOWNARROW", 0xD0), ("DIK_PGDN", 0xD1), ("DIK_CIRCUMFLEX", 0x90),
    ];

    private static readonly (string Name, int Semantic)[] MouseNames =
    [
        ("DIMOFS_WHEEL", 8), ("DIMOFS_X", 0), ("DIMOFS_Y", 4), ("DIMOFS_Z", 8), ("DIMOFS_BUTTON0", 0x0C), ("DIMOFS_BUTTON1", 0x0D), ("DIMOFS_BUTTON2", 0x0E), ("DIMOFS_BUTTON3", 0x0F),
        ("DIMOFS_BUTTON4", 0x10), ("DIMOFS_BUTTON5", 0x11), ("DIMOFS_BUTTON6", 0x12), ("DIMOFS_BUTTON7", 0x13),
    ];

    private static readonly (string Name, int Semantic)[] JoystickNames = BuildJoystick();

    private static readonly (string Name, int Semantic)[] VirtualNames = [("DIV_MOUSELOOK", 1)];

    private static readonly FrozenDictionary<(RetailDeviceType, string), int> BySemanticName = BuildByName();
    private static readonly FrozenDictionary<(RetailDeviceType, int), string> ByDeviceSemantic = BuildBySemantic();

    /// <summary>The number of names, every device type, aliases included (retail's <c>LoadSemantics</c> registers 248).</summary>
    public static int Count => KeyboardNames.Length + MouseNames.Length + JoystickNames.Length + VirtualNames.Length;

    /// <summary>The name of <paramref name="semantic"/> on a device of type <paramref name="type"/> as retail writes it (the first in its hash table's order), or null.</summary>
    public static string? NameOf(RetailDeviceType type, int semantic) => ByDeviceSemantic.TryGetValue((type, semantic), out var name) ? name : null;

    /// <summary>The semantic <paramref name="name"/> means on a device of type <paramref name="type"/>; false when the name is not one of them.</summary>
    public static bool TryGetSemantic(RetailDeviceType type, string name, out int semantic) => BySemanticName.TryGetValue((type, name), out semantic);

    /// <summary>Every name of a device type, in registration order.</summary>
    public static IReadOnlyList<(string Name, int Semantic)> NamesOf(RetailDeviceType type) => type switch
    {
        RetailDeviceType.Keyboard => KeyboardNames,
        RetailDeviceType.Mouse => MouseNames,
        RetailDeviceType.Joystick => JoystickNames,
        RetailDeviceType.Virtual => VirtualNames,
        _ => [],
    };

    private static (string, int)[] BuildJoystick()
    {
        var list = new List<(string, int)>
        {
            ("DIJOFS_X", 0), ("DIJOFS_Y", 4), ("DIJOFS_Z", 8), ("DIJOFS_RX", 0x0C), ("DIJOFS_RY", 0x10), ("DIJOFS_RZ", 0x14),
            ("DIJOFS_SLIDER0", 0x18), ("DIJOFS_SLIDER1", 0x1C), ("DIJOFS_SLIDER(0)", 0x18), ("DIJOFS_SLIDER(1)", 0x1C),
        };
        for (var i = 0; i < 4; i++)
        {
            list.Add(($"DIJOFS_POV{i}", 0x20 + (4 * i)));
        }

        for (var i = 0; i < 4; i++)
        {
            list.Add(($"DIJOFS_POV({i})", 0x20 + (4 * i)));
        }

        for (var i = 0; i < 32; i++)
        {
            list.Add(($"DIJOFS_BUTTON{i}", 0x30 + i));
        }

        for (var i = 0; i < 32; i++)
        {
            list.Add(($"DIJOFS_BUTTON({i})", 0x30 + i));
        }

        return [.. list];
    }

    private static FrozenDictionary<(RetailDeviceType, string), int> BuildByName()
    {
        var map = new Dictionary<(RetailDeviceType, string), int>();
        foreach (var type in new[] { RetailDeviceType.Keyboard, RetailDeviceType.Mouse, RetailDeviceType.Joystick, RetailDeviceType.Virtual })
        {
            foreach (var (name, semantic) in NamesOf(type))
            {
                map.TryAdd((type, name), semantic);
            }
        }

        return map.ToFrozenDictionary();
    }

    private const int Buckets = 23;

    private static FrozenDictionary<(RetailDeviceType, int), string> BuildBySemantic()
    {
        var map = new Dictionary<(RetailDeviceType, int), string>();
        foreach (var type in new[] { RetailDeviceType.Keyboard, RetailDeviceType.Mouse, RetailDeviceType.Joystick, RetailDeviceType.Virtual })
        {
            foreach (var (name, semantic) in InTableOrder(NamesOf(type)))
            {
                map.TryAdd((type, semantic), name);
            }
        }

        return map.ToFrozenDictionary();
    }

    /// <summary>The names in the order <c>ControlNameMapper::GetNameBySemantic</c> (11.6096 0x0068B800) walks its hash table: bucket by bucket, newest first within a bucket.</summary>
    internal static IEnumerable<(string Name, int Semantic)> InTableOrder(IReadOnlyList<(string Name, int Semantic)> registered)
    {
        var buckets = new List<(string, int)>[Buckets];
        for (var i = 0; i < Buckets; i++)
        {
            buckets[i] = [];
        }

        foreach (var entry in registered)
        {
            buckets[(int)(StringHash(entry.Name) % Buckets)].Insert(0, entry);
        }

        return buckets.SelectMany(static b => b);
    }

    /// <summary>Retail's <c>compute_str_hash</c> (the ELF-style string hash; 0xFFFFFFFF becomes 0xFFFFFFFE).</summary>
    internal static uint StringHash(string text)
    {
        var hash = 0u;
        foreach (var c in text)
        {
            hash = (uint)(sbyte)c + (hash << 4);
            if ((hash & 0xF0000000) != 0)
            {
                hash = (hash ^ ((hash & 0xF0000000) >> 24)) & 0x0FFFFFFF;
            }
        }

        return hash == uint.MaxValue ? uint.MaxValue - 1 : hash;
    }
}
