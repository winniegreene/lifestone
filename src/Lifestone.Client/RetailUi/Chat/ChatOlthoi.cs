using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// Olthoi speech (docs/retail-ui.md section 21.2.1): whether the player is an Olthoi (<c>CPlayerSystem::IsOlthoi</c>, 11.6096 0x00560F80), and the swap
/// <c>Handle_Communication__HearSpeech</c> (0x00572070), <c>HearDirectSpeech</c> (0x00572370) and <c>HearEmote</c> (0x0057D9B0) make: a speaker on the other side of the Olthoi line has its words
/// replaced by a random line of the other kind (<c>GetRandomOlthoiText</c> 0x00682710, <c>GetRandomHumanText</c> 0x00682870), read from the user's own exe.
/// </summary>
public static class ChatOlthoi
{
    /// <summary>The heritage quality (PropertyInt 0xBC) <c>IsOlthoi</c> reads.</summary>
    public const uint HeritageProperty = 0xBC;

    /// <summary>The two Olthoi heritages (ACE's <c>HeritageGroup.Olthoi</c> 12 and <c>OlthoiAcid</c> 13).</summary>
    public static bool IsOlthoiHeritage(int heritage) => heritage is 12 or 13;

    /// <summary>The quality (PropertyBool 0x81, ACE's <c>NoOlthoiTalk</c>) that turns the swap off for the hearer.</summary>
    public const uint NoOlthoiTalkProperty = 0x81;

    /// <summary><c>CPlayerSystem::IsOlthoi</c>: the player's heritage is 12 or 13.</summary>
    public static bool IsOlthoi(PlayerQualities qualities)
    {
        ArgumentNullException.ThrowIfNull(qualities);
        return qualities.TryGetInt(HeritageProperty, out var heritage) && IsOlthoiHeritage(heritage);
    }

    /// <summary>
    /// True when the hearer sees a random line in place of <paramref name="line"/>'s words: a speech, tell or emote from someone else whose name carries no <c>^</c> (ACE's mark for a
    /// player whose words are never swapped), whose Olthoi side (a <c>&amp;</c> in the name) differs from the player's, while the player lacks NoOlthoiTalk. A soul emote is never swapped
    /// (<c>HearSoulEmote</c> 0x0057DDF0 adds the <c>^</c> before it calls <c>HearEmote</c>), nor is ranged speech: <c>Handle_Communication__HearRangedSpeech</c> (0x0056F300) hands it to
    /// <c>gmCCommunicationSystem::HandleRangedTalkEvent</c> (0x0058AD90), which tests the squelch and the range only.
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="self">The player's qualities.</param>
    /// <param name="selfGuid">The player's guid (the player's own lines are never swapped).</param>
    /// <param name="senderIsOlthoi">True when the speaker is the Olthoi (the Olthoi lines), false for a human speaker heard by an Olthoi player (the human lines).</param>
    public static bool Swaps(in ChatLine line, PlayerQualities self, uint selfGuid, out bool senderIsOlthoi)
    {
        ArgumentNullException.ThrowIfNull(self);
        senderIsOlthoi = false;
        if (line.Kind is not (ChatKind.Speech or ChatKind.Tell or ChatKind.Emote) || line.Sender is not { Length: > 0 } sender
            || (selfGuid != 0 && line.SenderGuid == selfGuid) || sender.Contains('^', StringComparison.Ordinal))
        {
            return false;
        }

        senderIsOlthoi = sender.Contains('&', StringComparison.Ordinal);
        return senderIsOlthoi != IsOlthoi(self) && !(self.TryGetBool(NoOlthoiTalkProperty, out var noTalk) && noTalk);
    }

    /// <summary>
    /// The roll of <c>GetRandomOlthoiText</c> and <c>GetRandomHumanText</c> (<c>Random::RollDice(1, 10)</c>): the index, 0 to 9, of the line to show. Retail's roll takes the low bound plus the
    /// whole part of a [0, 1] draw times ten; a draw of exactly 1 would roll 11 and show an empty line, so the index stops at the tenth line.
    /// </summary>
    public static int Roll(IUiRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        return Math.Clamp((int)(random.RollDice(0, 1) * 10), 0, 9);
    }

    /// <summary>The swapped line (<c>"%s %s"</c>: the name without its mark, a space, the line), or null when the exe's line was not read.</summary>
    public static string? SwappedText(string sender, bool senderIsOlthoi, int roll, RetailExeText? exe)
    {
        ArgumentNullException.ThrowIfNull(sender);
        var lines = senderIsOlthoi ? RetailExeText.OlthoiSpeechLines : RetailExeText.HumanSpeechLines;
        return exe?.Line(lines[Math.Clamp(roll, 0, 9)]) is { } text ? ChatTextTags.TrimSenderMark(sender) + " " + text : null;
    }
}
