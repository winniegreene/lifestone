using System.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

// Local speech and its poses (docs/retail-ui.md section 21.2): PublicChat (11.6096 0x00581F70), RemoveTextBetween (0x00581E50) and Pose (0x00581190).
public sealed partial class ChatCommands
{
    /// <summary>The player's gender quality (PropertyInt 0x71) <c>Pose</c> reads for a soul emote's <c>%p</c>: 1 is "his", any other value "her".</summary>
    public const uint GenderProperty = 0x71;

    private bool _poseTableNoted;

    /// <summary>The ChatPoseTable the poses are looked up in (<c>DBObj::GetByEnum(7, 2, 0x11)</c>), or null where no dats are wired: then no word is a pose, as in retail without the table.</summary>
    public Func<ChatPoseTableData?>? Poses { get; set; }

    /// <summary>
    /// Starts a pose's motion: <c>Pose</c> hands the command to the interpreter as a pressed key does (<c>ACCmdInterp::SetMotion(command, true)</c>, the emote keys' path). By default the Action API's
    /// movement intent from the UI; a test's own otherwise.
    /// </summary>
    public Func<uint, ActionHandle>? PoseMotion { get; set; }

    /// <summary>
    /// <c>PublicChat</c>: the line's <c>*word*</c> and <c>&lt;word&gt;</c> poses are acted out and taken out of it, then what is left, trimmed, is local speech (nothing when nothing is left).
    /// </summary>
    /// <remarks>
    /// The two passes walk the line as retail's iterator does (<see cref="RemoveTextBetween"/>). Retail's loop is driven by the <c>&lt;</c> pass alone: each round runs the <c>*</c> pass once from
    /// where the round started, then the <c>&lt;</c> pass, and the next round starts where the <c>&lt;</c> pass stopped. So a line's <c>*word*</c> poses after a round's first are skipped up to
    /// the <c>&lt;...&gt;</c> pair that pass found, or to the end ("*wave* hi *bow*" and "*wave* *bow* &lt;x&gt;" bow not). That is a glitch: by default the next round starts at the nearer of the
    /// two passes' places, so every pose acts; <c>--retail-chat-commands</c> (<see cref="RetailQuirks"/>) restores retail's loop.
    /// </remarks>
    private ChatCommandResult PublicChat(string text)
    {
        var line = new StringBuilder(text);
        var poses = new PoseResults();
        var curr = 0;
        while (CharAt(line, curr) != '\0')
        {
            var from = curr;
            var starPlace = RemoveTextBetween(line, from, '*', '*', poses);
            curr = RemoveTextBetween(line, Math.Min(from, line.Length), '<', '>', poses);
            if (!RetailQuirks)
            {
                // The walk ends: a round that cuts a pose shortens the line, and one that cuts none leaves both places past its start (a closing mark or the end). A '*' place that the '<'
                // pass's cut moved is never the nearer one: that cut's place is before it.
                curr = Math.Min(curr, starPlace);
            }
        }

        var said = line.ToString().Trim();
        ActionHandle? talk = said.Length == 0 ? null : _actions.Talk(said, ActionSource.Ui);
        return new ChatCommandResult
        {
            Handle = talk ?? poses.LastHandle,
            FailurePrefix = talk is not null ? "your message was not sent" : "your pose was not sent",
            Lines = poses.Lines,
        };
    }

    // RemoveTextBetween: from curr, the next 'first' and the next 'second' after it; the text between is a pose word. When Pose acts it out, the word and its two marks are cut and the place is
    // one before the first mark; else the place is the second mark. Returns the place (the end when a mark is missing).
    private int RemoveTextBetween(StringBuilder line, int curr, char first, char second, PoseResults poses)
    {
        if (!FindChar(line, ref curr, first))
        {
            return curr;
        }

        curr = Math.Min(curr + 1, line.Length);
        var inner = curr;
        if (!FindChar(line, ref curr, second))
        {
            return curr;
        }

        if (Pose(line.ToString(inner, curr - inner), poses))
        {
            var open = inner - 1;
            line.Remove(open, curr + 1 - open);
            curr = Math.Max(open - 1, 0);
        }

        return curr;
    }

    // Pose: the word's command (InqChatPoseCommand). Its motion starts when string2command knows the command, and only that makes Pose say the word was a pose; the others' line (%p his or her) goes
    // as a SoulEmote 0x01E1, and the player's own line shows as HearEmote shows "You" (type 12, a space unless the line starts with an apostrophe).
    private bool Pose(string word, PoseResults poses)
    {
        var table = Poses?.Invoke();
        if (table is null)
        {
            if (!_poseTableNoted)
            {
                _poseTableNoted = true;
                TodoLog?.Invoke("chat:pose-table", "the ChatPoseTable (DBObj::GetByEnum(7, 2, 0x11)) is not loaded; no word of a chat line is a pose");
            }

            return false;
        }

        if (!table.TryGetPose(word, out var command, out var emote))
        {
            return false;
        }

        var posed = false;
        if (MotionCommandTable.TryFromRetailName(command, out var motion))
        {
            poses.LastHandle = PoseMotion is { } start ? start(motion) : _actions.Move.Command(motion, true, ActionSource.Ui);
            posed = true;
        }

        if (emote.OtherEmote.Length > 0)
        {
            var gender = State?.Invoke() is { } state && state.Self.Qualities.TryGetInt(GenderProperty, out var g) ? g : 1;
            var other = emote.OtherEmote.Replace("%p", gender == 1 ? "his" : "her", StringComparison.Ordinal);
            poses.LastHandle = _actions.CommandAction(CommandMessage.Of(0x01E1, CommandField.Str(other)), ActionSource.Ui);
        }

        if (emote.MyEmote.Length > 0)
        {
            poses.Lines.Add(new ChatCommandLine(ChatTextTypes.Emote, "You" + (emote.MyEmote[0] == '\'' ? string.Empty : " ") + emote.MyEmote));
        }

        return posed;
    }

    // PStringBaseIter_Common<char>::FindChar, forward: true at once when curr holds c; else curr steps on, stopping at the end (false) or at c (true).
    private static bool FindChar(StringBuilder line, ref int curr, char c)
    {
        if (CharAt(line, curr) == c)
        {
            return true;
        }

        while (true)
        {
            curr = Math.Min(curr + 1, line.Length);
            var at = CharAt(line, curr);
            if (at == '\0')
            {
                return false;
            }

            if (at == c)
            {
                return true;
            }
        }
    }

    // PStringBaseIter_Const<char>::IndexToChar: the character, or the terminator at and past the end.
    private static char CharAt(StringBuilder line, int index) => index < line.Length ? line[index] : '\0';

    private sealed class PoseResults
    {
        public List<ChatCommandLine> Lines { get; } = [];

        public ActionHandle? LastHandle { get; set; }
    }
}
