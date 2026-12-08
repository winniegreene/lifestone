using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's sentences for the gear keep's moves (<c>--gear-keep</c>; docs/rating.md, "The gear keep"). Every name and count is read from the live state by the caller.</summary>
public static partial class AutopilotPlain
{
    /// <summary>She left the pieces the keep holds with the bot rather than carry them.</summary>
    /// <param name="pieces">The pieces banked at the stop.</param>
    /// <param name="ground">The ground they are kept for.</param>
    /// <param name="bot">The buff bot's name.</param>
    public static string GearKept(int pieces, string ground, string bot) =>
        string.Create(CultureInfo.InvariantCulture, $"Kept {PiecesOf(pieces)} for {ground}: left them with {bot} rather than carry them.");

    /// <summary>The sale took a piece the keep let go for a better one.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="bot">The buff bot's name.</param>
    public static string GearLetGo(string item, string bot) => $"Sold the {item}: a better piece took its place with {bot}.";

    /// <summary>The sale took a piece the keep let go to keep the bot's bank from filling.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="bot">The buff bot's name.</param>
    /// <param name="percent">The share of the bot's slots the bank is kept at or under.</param>
    public static string GearTrimmed(string item, string bot, int percent) =>
        string.Create(CultureInfo.InvariantCulture, $"Sold the {item}: no outfit she plans wears it, and {bot}'s bank is kept {percent}% full or less.");

    /// <summary>The sale took a piece whose magic can never light for her.</summary>
    /// <param name="item">The piece's name.</param>
    public static string GearNeverWorks(string item) => $"Sold the {item}: its magic can never work for her.";

    /// <summary>The bot holds only better pieces, so she put the rest in the villa's chests.</summary>
    /// <param name="bot">The buff bot's name.</param>
    /// <param name="pieces">The pieces stored.</param>
    public static string GearToVilla(string bot, int pieces) =>
        string.Create(CultureInfo.InvariantCulture, $"{bot} holds only better pieces: put {PiecesOf(pieces)} in the villa's chests.");
}
