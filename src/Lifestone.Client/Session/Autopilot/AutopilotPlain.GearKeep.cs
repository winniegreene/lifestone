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

    /// <summary>The sale took a spare the keep let go to keep the villa's chests from filling.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="percent">The share of the chests' slots they are kept at or under.</param>
    public static string GearTrimmedVilla(string item, int percent) =>
        string.Create(CultureInfo.InvariantCulture, $"Sold the {item}: no outfit she plans wears it, and the villa's chests are kept {percent}% full or less.");

    /// <summary>The sale took a piece whose magic can never light for her.</summary>
    /// <param name="item">The piece's name.</param>
    public static string GearNeverWorks(string item) => $"Sold the {item}: its magic can never work for her.";

    /// <summary>The sale took a piece whose magic waits on more Arcane Lore than she gains in the levels the keep looks ahead.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="levels">The levels the keep looks ahead.</param>
    public static string GearTooFar(string item, int levels) =>
        string.Create(CultureInfo.InvariantCulture, $"Sold the {item}: its magic would not work for her for {levels} levels or more.");

    /// <summary>The sale took the best stand-in for a piece she plans to wear, because it gives too little of what that piece gives.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="other">The piece it would have stood in for.</param>
    public static string GearWeakSpare(string item, string other) => $"Sold the {item}: too weak to stand in for her {other}.";

    /// <summary>Her own buffs cast before her outfit is picked, <paramref name="down"/> of them down; null when they could not be counted yet (after a login).</summary>
    public static string BuffsBeforeOutfit(int? down) => down is { } n
        ? string.Create(CultureInfo.InvariantCulture, $"Casting her own spells before picking what to wear: {n} had run out, and she picks her gear with all of them up.")
        : "Casting her own spells before picking what to wear: she picks her gear with all of them up.";

    /// <summary>The sale took a good stand-in because she keeps only so many for one place on her body, and another is better.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="better">The stand-in she keeps in its place.</param>
    public static string GearSpareOutdone(string item, string better) => $"Sold the {item}: she keeps only her best backups for each place she wears gear, and her {better} is better.";

    /// <summary>The bot holds only better pieces, so she put the rest in the villa's chests.</summary>
    /// <param name="bot">The buff bot's name.</param>
    /// <param name="pieces">The pieces stored.</param>
    public static string GearToVilla(string bot, int pieces) =>
        string.Create(CultureInfo.InvariantCulture, $"{bot} holds only better pieces: put {PiecesOf(pieces)} in the villa's chests.");
}
