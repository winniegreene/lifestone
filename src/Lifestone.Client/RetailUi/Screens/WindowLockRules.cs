using Lifestone.Client.RetailUi.Options;

namespace Lifestone.Client.RetailUi.Screens;

/// <summary>
/// One lockable window (docs/retail-ui.md section 21.4, "The lock"): its retail class, its element, the bars shown while the UI is not locked and the plain fields shown while it is. Both lists run
/// top, left, bottom, right, top-left, top-right, bottom-left, bottom-right, as each class's <c>PostInit</c> takes them.
/// </summary>
/// <param name="RetailClass">The retail class's name.</param>
/// <param name="ClassId">Its element class.</param>
/// <param name="WindowId">The window's element.</param>
/// <param name="Bars">The drag and resize bars, shown while unlocked.</param>
/// <param name="LockedFields">The plain borders, shown while locked (none for the SmartBox).</param>
/// <param name="Source">The 11.6096 functions the row is read from.</param>
public sealed record WindowLockSet(string RetailClass, uint ClassId, uint WindowId, IReadOnlyList<uint> Bars, IReadOnlyList<uint> LockedFields, string Source);

/// <summary>
/// The UI lock's rules (<c>PlayerModule::LockUI</c>, 11.6096 0x005D4330): the bit in options word 2, the option id the server knows it by, and the windows each lockable class's
/// <c>UpdateLockedStatus</c> changes. The element ids are retail code's (each class's <c>PostInit</c>); the dats test pins them to the layout. The radar's lock button and drag handle are
/// <see cref="Radar.GameRadar"/>'s. The four floating chats (<c>gmFloatyChatUI</c>) never register for the lock (<c>gmFloatyChatUI::PostInit</c> 0x004CEF70), so they have no row.
/// </summary>
public static class WindowLockRules
{
    /// <summary>The lock's bit in options word 2 (<c>PlayerModule::LockUI</c> 0x005D4330; ACE <c>CharacterOptions2.LockUI</c>).</summary>
    public const uint LockUiMask = 0x01000000;

    /// <summary>The lock's option id (<c>PlayerModule::SetOption</c> 0x005D6410, case 0x33; ACE <c>CharacterOption.LockUI</c>), which retail sends alone (GameAction 0x0005).</summary>
    public const uint LockUiPlayerOption = 0x33;

    /// <summary>The lock as an option of the two words, the option table's off-page row (id <see cref="LockUiPlayerOption"/>); not on the Character tab (<c>gmCharacterSettingsUI::InitOptions</c> 0x004A05B0 does not list it).</summary>
    public static PlayerOptionDef LockUi => PlayerOptionTable.LockUI;

    /// <summary>The lockable windows (each <c>UpdateLockedStatus</c>), in the layout file's order of their tags, then the SmartBox.</summary>
    public static IReadOnlyList<WindowLockSet> Windows { get; } =
    [
        Row("gmFloatyMainChatUI", 0x10000050, 0x10000601, 0x1000069C, 0x10000694, "gmFloatyMainChatUI::PostInit 0x004D32A0, UpdateLockedStatus 0x004D3000"),
        Row("gmFloatyExaminationUI", 0x1000004C, 0x100005F7, 0x1000067C, 0x10000674, "gmFloatyExaminationUI::PostInit 0x004D4B50, UpdateLockedStatus 0x004D4930"),
        Row("gmFloatyVitalsUI", 0x1000004D, 0x100005FA, 0x1000063C, 0x10000634, "gmFloatyVitalsUI::PostInit 0x004CF9C0, UpdateLockedStatus 0x004D1000 (gmFloatyPanelUI's, shared)"),
        Row("gmFloatySideVitalsUI", 0x10000056, 0x100006D5, 0x100006DF, 0x100006D7, "gmFloatySideVitalsUI::PostInit 0x004D1260, UpdateLockedStatus 0x004D1000 (shared)"),
        Row("gmFloatyEnvPanelUI", 0x1000004E, 0x100005FD, 0x1000066C, 0x10000664, "gmFloatyEnvPanelUI::PostInit 0x004D5740, UpdateLockedStatus 0x004D5520"),
        Row("gmFloatyPanelUI", 0x1000004F, 0x100005FF, 0x1000065C, 0x10000654, "gmFloatyPanelUI::PostInit 0x004D2860, UpdateLockedStatus 0x004D1000"),
        Row("gmFloatyToolbarUI", 0x10000051, 0x10000603, 0x1000062C, 0x10000624, "gmFloatyToolbarUI::PostInit 0x004D0470, UpdateLockedStatus 0x004D0210"),
        Row("gmFloatyIndicatorsUI", 0x10000052, 0x10000611, 0x1000064C, 0x10000644, "gmFloatyIndicatorsUI::PostInit 0x004D3E40, UpdateLockedStatus 0x004D3C20"),
        Row("gmFloatyPowerBarUI", 0x10000053, 0x10000613, 0x1000068C, 0x10000684, "gmFloatyPowerBarUI::PostInit 0x004D1D30, UpdateLockedStatus 0x004D1B10"),
        Row("gmFloatyCombatPanelUI", 0x10000054, 0x100006B5, 0x100006AE, 0x100006A6, "gmFloatyCombatPanelUI::PostInit 0x004D5D30, UpdateLockedStatus 0x004D5520 (gmFloatyEnvPanelUI's, shared)"),
        new("gmSmartBoxUI", 0x10000014, 0x1000049A, Eight(0x100006CB), [], "gmSmartBoxUI::PostInit 0x004D77C0, UpdateLockedStatus 0x004D70A0"),
    ];

    /// <summary>True when <paramref name="options2"/> (options word 2) has the lock.</summary>
    public static bool IsLocked(uint options2) => (options2 & LockUiMask) != 0;

    // Every framed window numbers its borders alike (the PostInits' ids): the top, left, bottom and right at the top's id plus 0, 2, 4 and 6; the four corners at minus 1, plus 1, 3 and 5.
    private static WindowLockSet Row(string retailClass, uint classId, uint windowId, uint topBar, uint topLocked, string source) =>
        new(retailClass, classId, windowId, Eight(topBar), Eight(topLocked), source);

    private static uint[] Eight(uint top) => [top, top + 2, top + 4, top + 6, top - 1, top + 1, top + 3, top + 5];
}
