namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// How long she waits for the buff bot's <c>held</c> list. The bot tells one line a piece and then the end line, so a long list outlasts one
/// <see cref="BuffBotStation.TellSeconds"/> wait: the live log of 2026-11-27 10:11:23 to 10:11:33.724 UTC
/// (<c>cache/m6/sprint/run-fresh-r3/step3-levelup.log</c>) has 42 piece lines about 0.25 s apart and the end line 28 ms after her one wait ran out.
/// A wait in which a piece line came earns another, and a wait with no new line ends it.
/// </summary>
public static class BankHeldWait
{
    /// <summary>
    /// The most waits: one a piece her book says the bot holds, plus two for the end line and a book a deposit behind. A wait that earns
    /// another needs a new line, so this bound is reached only by a bot that keeps talking.
    /// </summary>
    public static int MostWaits(int bookPieces) => Math.Max(0, bookPieces) + 2;

    /// <summary>True when she waits again: the list has not ended, a piece line came in the wait just over, and the waits are under the most.</summary>
    /// <param name="ended">The end line (or the none line) is in.</param>
    /// <param name="linesBefore">The piece lines seen when the wait began.</param>
    /// <param name="linesNow">The piece lines seen now.</param>
    /// <param name="waits">The waits made.</param>
    /// <param name="most">From <see cref="MostWaits"/>.</param>
    public static bool WaitAgain(bool ended, int linesBefore, int linesNow, int waits, int most) =>
        !ended && linesNow > linesBefore && waits < most;
}
