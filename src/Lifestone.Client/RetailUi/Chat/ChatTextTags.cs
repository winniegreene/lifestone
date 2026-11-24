using System.Globalization;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// A chat line as the windows show it (docs/retail-ui.md section 21.2.1): its text type, its text, and how much of the text is the client-composed head whose text tags are parsed. Retail parses
/// the whole composed line; Lifestone parses the head only, so a player's message is drawn as written (<c>--retail-chat-message-tags</c> restores retail).
/// </summary>
/// <param name="Type">The text type (0 to 33).</param>
/// <param name="Text">The line.</param>
/// <param name="TaggedLength">The characters from the start whose tags are parsed: -1 the whole line (the UI's own lines), 0 none.</param>
public readonly record struct ChatDisplayLine(int Type, string Text, int TaggedLength);

/// <summary>
/// The tags the client writes into a chat line (<c>Handle_Communication__HearSpeech</c>, 11.6096 0x00572070; <c>HearDirectSpeech</c>, 0x00572370; <c>gmCCommunicationSystem::HandleRangedTalkEvent</c>,
/// 0x0058AD90; <c>Handle_Communication__ChannelBroadcast</c>, 0x00571960): a player's name becomes <c>&lt;Tell:IIDString:&lt;id&gt;:&lt;name&gt;&gt;name&lt;\Tell&gt;</c>, so a click on it starts a tell.
/// ACE writes no tag (no <c>&lt;Tell:</c> in its source): every tag is the client's.
/// </summary>
public static class ChatTextTags
{
    /// <summary>The lowest player id the tell tag is written for.</summary>
    public const uint FirstPlayerId = 0x50000001;

    /// <summary>The highest player id the tell tag is written for.</summary>
    public const uint LastPlayerId = 0x6FFFFFFF;

    /// <summary>True for an id in the player range (0x50000001 to 0x6FFFFFFF), the only senders whose names retail tags.</summary>
    public static bool IsPlayerId(uint id) => id is >= FirstPlayerId and <= LastPlayerId;

    /// <summary>
    /// The sender's name as the line shows it: a trailing <c>^</c> or <c>&amp;</c> trimmed (the marks ACE appends for an Olthoi player, <c>Player.GetNameWithSuffix</c>, and for an Olthoi creature's
    /// tell, <c>GameEventTell</c>), as both speech handlers trim it first.
    /// </summary>
    public static string TrimSenderMark(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.Length > 0 && name[^1] is '^' or '&' ? name[..^1] : name;
    }

    /// <summary>The name, tagged for a tell when <paramref name="senderId"/> is a player's (retail writes the id with <c>%d</c>; in the player range that is the unsigned decimal), else plain.</summary>
    public static string TellName(uint senderId, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return IsPlayerId(senderId) ? Tag(senderId, name) : name;
    }

    /// <summary>The name tagged with id 0 (<c>Handle_Communication__ChannelBroadcast</c>'s speaker; S05's channel lines).</summary>
    public static string TellNameAnonymous(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Tag(0, name);
    }

    private static string Tag(uint id, string name) => "<Tell:IIDString:" + id.ToString(CultureInfo.InvariantCulture) + ":" + name + ">" + name + "<\\Tell>";
}
