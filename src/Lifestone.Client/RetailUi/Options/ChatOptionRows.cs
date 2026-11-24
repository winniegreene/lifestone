using System.Globalization;
using Lifestone.Client.RetailUi.Chat;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>One filter of a chat window's bitfield option: its name (the string tokens <c>ID_ChatOption_TextFilter_&lt;Name&gt;</c> and <c>..._Desc</c>) and its text-type bits.</summary>
/// <param name="Name">The token's name part (retail's spelling, "Allegience" included).</param>
/// <param name="Mask">The text types it sets or clears.</param>
public readonly record struct ChatFilterChild(string Name, ulong Mask)
{
    /// <summary>The label's token.</summary>
    public string LabelToken => "ID_ChatOption_TextFilter_" + Name;

    /// <summary>The tooltip's token.</summary>
    public string TooltipToken => LabelToken + "_Desc";
}

/// <summary>
/// The chat windows' filters, in <c>gmChatOptionsUI::InitOptions</c>'s order (11.6096 0x0049FF20, and <c>AddCheckboxBitfield64Option</c>, 0x0049F020, for the floating chats): the main chat (window 8)
/// has twelve, each floating chat (windows 2 to 5) thirteen with Gameplay first. Types 1, 8, 9, 14, 15 and 33 have no filter: their bits keep whatever the mask holds.
/// </summary>
public static class ChatFilterTable
{
    /// <summary>The Gameplay filter (floating chats only).</summary>
    public static readonly ChatFilterChild Gameplay = new("Gameplay", 0x83912021);

    /// <summary>The filters every window has, in order.</summary>
    public static IReadOnlyList<ChatFilterChild> Common { get; } =
    [
        new("Combat", 0x600040), new("Magic", 0x20080), new("AreaSpeech", 0x1004), new("Tells", 0x18), new("Allegience", 0x40C00), new("Fellowship", 0x80000),
        new("General", 0x8000000), new("Trade", 0x10000000), new("LFG", 0x20000000), new("Roleplay", 0x40000000), new("Society", 0x100000000), new("Error", 0x4000000),
    ];

    /// <summary>The filters of window <paramref name="windowId"/>: Gameplay first for the floating chats (2 to 5).</summary>
    public static IReadOnlyList<ChatFilterChild> ForWindow(uint windowId) => windowId is >= 2 and <= 5 ? [Gameplay, .. Common] : Common;

    /// <summary>The window ids the tab lists, in order: the main chat, then floating chats 1 to 4.</summary>
    public static IReadOnlyList<uint> Windows { get; } = [8, 2, 3, 4, 5];

    /// <summary><c>UIOption_CheckboxBitfield64::Refresh</c> (11.6096 0x00485D80): a filter is checked when any of its bits is set, fully when all are.</summary>
    public static (bool Checked, bool Full) StateOf(ulong value, ulong mask) => ((value & mask) != 0, (value & mask) == mask);

    /// <summary>A click (<c>ListenToElementMessage</c>, 0x00485EA0): checked sets all the filter's bits, unchecked clears them.</summary>
    public static ulong Toggle(ulong value, ulong mask, bool check) => check ? value | mask : value & ~mask;
}

/// <summary>
/// The two opacity sliders' link (<c>gmChatOptionsUI::OnOptionChanged</c>, 11.6096 0x0049F890): the active opacity is never below the default (idle) one. Moving the default slider above the active one
/// raises the active; moving the active slider below the default one lowers the default.
/// </summary>
public static class ChatOptionLink
{
    /// <summary>The pair after the default slider moved to <paramref name="idle"/>.</summary>
    public static (float Default, float Active) DefaultMoved(float idle, float active) => (idle, active < idle ? idle : active);

    /// <summary>The pair after the active slider moved to <paramref name="active"/>.</summary>
    public static (float Default, float Active) ActiveMoved(float idle, float active) => (idle > active ? active : idle, active);
}

/// <summary>
/// A chat window's text types as a bitfield option's source (<c>UIOption_CheckboxBitfield64::Apply</c>, 11.6096 0x004863B0, through <c>PlayerModule::SetChatWindowOption</c>, 0x005D66C0, with the
/// window id as the option's user data): the window takes a write at once (<c>ChatInterface::RecvNotice_GameplayOptionChanged</c>, 0x004F3D40, option 0x1000007F), and the window layout keeps it
/// only from the page's Apply (<see cref="GameChat.CommitOptions"/>). Window 8 is the main chat.
/// </summary>
public sealed class ChatWindowMaskSource(GameChat chat, uint windowId) : IUiOptionSource<ulong>
{
    /// <summary>The chat window option (<c>Option_TextType_Property</c>).</summary>
    public const uint TextTypeProperty = 0x1000007F;

    /// <summary>The window it filters.</summary>
    public uint WindowId { get; } = windowId;

    /// <inheritdoc/>
    public string Name => string.Create(CultureInfo.InvariantCulture, $"ChatWindow{WindowId}.TextTypes");

    /// <inheritdoc/>
    /// <remarks><c>UIOption_CheckboxBitfield64::GetValue</c> (0x00486510): the window's mask, else retail's default for the window.</remarks>
    public ulong Value => Window?.TextTypeMask ?? ChatTextTypes.DefaultMask(WindowId);

    private GameChatWindow? Window => chat.Windows.FirstOrDefault(w => w.WindowId == WindowId || (WindowId == 8 && w.IsMain));

    /// <inheritdoc/>
    public bool TrySet(ulong value, bool userRequested)
    {
        if (Window is not { } window)
        {
            return false;
        }

        window.ShowTextTypeMask(value);
        return true;
    }
}

/// <summary>
/// The two opacity options as the sliders' sources (options 0x10000080, the default or idle opacity, and 0x10000081, the active one). Each write reaches the windows at once and changes that
/// opacity alone (<see cref="GameChat.ShowDefaultOpacity"/>, <see cref="GameChat.ShowActiveOpacity"/>); the settings file keeps the pair only at the page's Apply (<see cref="ToKeep"/>). An option
/// reads its last write, else the applied value, else the option's default.
/// </summary>
public sealed class ChatOpacitySources
{
    private readonly GameChat _chat;
    private readonly float _idleDefault;
    private readonly float _activeDefault;
    private float? _idle;
    private float? _active;

    /// <summary>The sources over <paramref name="chat"/>, with the options' defaults.</summary>
    public ChatOpacitySources(GameChat chat, float idleDefault, float activeDefault)
    {
        ArgumentNullException.ThrowIfNull(chat);
        _chat = chat;
        _idleDefault = idleDefault;
        _activeDefault = activeDefault;
        Idle = new Source(this, active: false);
        Active = new Source(this, active: true);
    }

    /// <summary>The default (idle) opacity.</summary>
    public IUiOptionSource<float> Idle { get; }

    /// <summary>The active opacity.</summary>
    public IUiOptionSource<float> Active { get; }

    /// <summary>The pair the page's Apply keeps (<see cref="GameChat.CommitOptions"/>): both options' values once either was written, else null.</summary>
    public (float Default, float Active)? ToKeep => _idle is null && _active is null ? null : (IdleValue, ActiveValue);

    private float IdleValue => _idle ?? _chat.Settings.Opacities?.Default ?? _idleDefault;

    private float ActiveValue => _active ?? _chat.Settings.Opacities?.Active ?? _activeDefault;

    private sealed class Source(ChatOpacitySources owner, bool active) : IUiOptionSource<float>
    {
        public string Name => active ? "Chat.ActiveOpacity" : "Chat.DefaultOpacity";

        public float Value => active ? owner.ActiveValue : owner.IdleValue;

        public bool TrySet(float value, bool userRequested)
        {
            if (active)
            {
                owner._active = value;
                owner._chat.ShowActiveOpacity(value);
            }
            else
            {
                owner._idle = value;
                owner._chat.ShowDefaultOpacity(value);
            }

            return true;
        }
    }
}
