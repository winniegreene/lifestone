namespace Lifestone.Client.Session.State;

/// <summary>
/// The local-notice codes (<see cref="Recording.RecordingNotice.Code"/>): changes the session makes to its state without
/// a server message, recorded so a replay reapplies them through the same reducer
/// (<see cref="GameStateReducer.ApplyLocal"/>). Codes 1 to <see cref="LastReducerCode"/> and <see cref="SecondBlockFirst"/> to
/// <see cref="SecondBlockLast"/> belong to the reducer (ST7, ST8); the Action API (ST9, ST10) takes the codes between. A replay that meets a code nobody knows fails loudly.
/// </summary>
/// <remarks>The values are part of the <c>.lsrec</c> format: never renumber one, only add.</remarks>
internal static class SessionNotices
{
    /// <summary>A character was selected in the list (<c>Value</c>: its guid, 0 for none).</summary>
    internal const ushort CharacterSelected = 1;

    /// <summary>LoginComplete was sent (the player goes from arriving to materialising).</summary>
    internal const ushort LoginCompleteSent = 2;

    /// <summary>The client added a line of its own to the chat (<c>Text</c>: the line, such as "Logging off...").</summary>
    internal const ushort ClientChatLine = 3;

    /// <summary>F656 CharacterCreate was sent (the next F643 answers it).</summary>
    internal const ushort CharacterCreateSent = 4;

    /// <summary>F7D9 CharacterRestore was sent (<c>Value</c>: the character; the next F643 answers it).</summary>
    internal const ushort CharacterRestoreSent = 5;

    /// <summary>A tool request is silent (<c>Text</c>: its request id): its reply line stays out of the chat.</summary>
    internal const ushort ToolRequestSilent = 6;

    /// <summary>
    /// The session was reset for a reconnect (<c>GameSession.Reconnect</c>, ST13): the state goes back to an empty one before
    /// login (<see cref="GameStateReducer.Reset"/>), and the next frames belong to a new network session.
    /// </summary>
    internal const ushort SessionReset = 7;

    /// <summary>
    /// The player changed an option for this session (the options panel; <c>IActionApi.SetSessionOption</c>): <c>Value</c> is the option's bit and <c>Text</c> is <c>word:on</c> (<c>1:1</c>, <c>2:0</c>).
    /// Nothing goes to the server (D42, <c>TODO(g6-options-save)</c>); the reducer owns the override and a replay reapplies it.
    /// </summary>
    internal const ushort SessionOptionSet = 8;

    /// <summary>
    /// The client composed retail's "&lt;spell&gt; has expired." for a 02C3 or 02C5 (<c>Value</c>: the spell id; <c>Text</c>: the line). The name comes from
    /// the SpellTable, which a recording does not hold, so the line is recorded for the replay (M4 P5b F4, TODO(m4-replay-vitae-digest)): a replay adds the
    /// recorded line and composes none of its own when the recording carries it.
    /// </summary>
    internal const ushort ExpiryLine = 9;

    /// <summary>
    /// The final state's digest parts (<c>Text</c>: <see cref="Recording.GameStateDigest.FormatParts"/>), written by the session just before the trailer
    /// (M4 P5b F4). It changes no state: a replay compares its own parts with it and names the parts that differ.
    /// </summary>
    internal const ushort DigestParts = 10;

    /// <summary>
    /// The player answered an open server question (M5 6 w2; <c>IActionApi.RespondToConfirmation</c>): <c>Value</c> is the type word and <c>Text</c> is
    /// <c>context:answer</c> (<c>17:1</c> yes, <c>17:0</c> no). The question closes locally when the answer is sent; a replay closes it again.
    /// </summary>
    internal const ushort ConfirmationAnswered = 11;

    /// <summary>
    /// The player set both character option words (M5 6 w2, D32; <c>IActionApi.SetCharacterOptions</c>): <c>Value</c> is the first word and <c>Text</c> the second
    /// in hexadecimal (eight digits). The reducer applies them at once, as retail's player module does, and GameAction 0x01A1 takes them to the server.
    /// </summary>
    internal const ushort CharacterOptionsSet = 12;

    /// <summary>
    /// The player set one character option (S05; <c>IActionApi.SetCharacterOption</c>, GameAction 0x0005): <c>Value</c> is the option's bit and <c>Text</c> is <c>word:on</c> (<c>1:1</c>, <c>2:0</c>).
    /// The reducer changes that bit of the server's word alone, as ACE stores it, and keeps the session-local overrides (<see cref="SessionOptionSet"/>).
    /// </summary>
    internal const ushort CharacterOptionSet = 13;

    /// <summary>
    /// The player cleared the friends list (<c>/friends remove -all</c>, <c>IActionApi.RemoveAllFriends</c>): retail's <c>gmFriendsUI::RecvNotice_ChatCommand_RemoveAllFriends</c> (11.6096
    /// 0x0048E300) empties the list itself, and ACE answers GameAction 0x0025 with nothing. No payload.
    /// </summary>
    internal const ushort FriendsCleared = 14;

    /// <summary>
    /// An object's client-side trade state was set (shared with the salvage window; <c>IActionApi.SetTradeState</c>, retail <c>ACCWeenieObject::SetTradeState</c>
    /// 0x0058CF70): <c>Value</c> is the object and <c>Text</c> the state in decimal. Takes the last reducer code.
    /// </summary>
    internal const ushort TradeStateSet = 15;

    /// <summary>The last code of the reducer's first block.</summary>
    internal const ushort LastReducerCode = 15;

    /// <summary>
    /// The first code of the reducer's second block. The first block (1 to <see cref="LastReducerCode"/>) is full, and raising its end would renumber the Action
    /// API's recorded codes, so later reducer codes start here, clear of the Action API's (<c>ActionNotices</c>, from 16).
    /// </summary>
    internal const ushort SecondBlockFirst = 256;

    /// <summary>The last code of the reducer's second block.</summary>
    internal const ushort SecondBlockLast = 511;

    /// <summary>
    /// A FinishBarber went out (<c>IActionApi.FinishBarber</c>; docs/retail-ui.md section 23.22): <c>Value</c> is the <c>BarberStart.Revision</c> it answers. The start is
    /// marked finished, as ACE clears <c>BarberActive</c> at every FinishBarber it reads; a replay marks it again.
    /// </summary>
    internal const ushort BarberFinished = SecondBlockFirst;

    /// <summary>True when <paramref name="code"/> belongs to the reducer (either block).</summary>
    internal static bool IsReducerCode(ushort code) => code is (> 0 and <= LastReducerCode) or (>= SecondBlockFirst and <= SecondBlockLast);
}
