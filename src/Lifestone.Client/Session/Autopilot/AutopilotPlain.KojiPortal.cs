using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's sentences for the buff bot: his portals on her way out (docs/autopilot-rules.md, "Koji's portals"), and a wait for his time.</summary>
public static partial class AutopilotPlain
{
    /// <summary>The buff bot's name as a player says it: his first name.</summary>
    public static string KojiName { get; } = BuffBotWire.Name.Split(' ')[0];

    /// <summary>The character stands by the bot while he serves another one (<see cref="BuffBotTurn"/>).</summary>
    public static string KojiTurnWaits { get; } = $"Waiting for {KojiName}: he buffs another character first.";

    /// <summary>She asks the bot for the portal her ground's way in starts at, and what the walk would have been.</summary>
    /// <param name="ground">The ground's name.</param>
    /// <param name="through">The places the walk would take her through (<see cref="KojiPortalRule.Through"/>), empty when it takes no portal.</param>
    public static string KojiPortalAsked(string ground, IReadOnlyList<string> through)
    {
        ArgumentNullException.ThrowIfNull(through);
        return through.Count == 0
            ? $"Asked {KojiName} for a portal to {Place(ground)}: saves the walk there."
            : $"Asked {KojiName} for a portal to {Place(ground)}: saves the walk through {Joined(through.Select(Place).ToList())}.";
    }

    /// <summary>She went through the bot's portal and stands where her way goes on.</summary>
    /// <param name="portal">The portal's name as the bot told it.</param>
    /// <param name="ground">The ground's name.</param>
    public static string KojiPortalTaken(string portal, string ground) => $"Took {KojiName}'s portal to {Place(portal)} on the way to {Place(ground)}.";

    /// <summary>No portal came of the asks: she walks the ground's own way.</summary>
    /// <param name="ground">The ground's name.</param>
    /// <param name="miss">The last ask's failure's name (<c>koji-portal:...</c>).</param>
    public static string KojiPortalWalks(string ground, string miss) => $"No portal from {KojiName} ({KojiMissWords(miss)}): walking to {Place(ground)} instead.";

    /// <summary>His portal took her somewhere her way does not go on from.</summary>
    /// <param name="ground">The ground's name.</param>
    public static string KojiPortalWrongPlace(string ground) => $"{KojiName}'s portal led somewhere off the way to {Place(ground)}: finding the way from here.";

    /// <summary>A failure's name of the ask in a player's words.</summary>
    /// <param name="miss">The failure's name.</param>
    internal static string KojiMissWords(string miss) => miss switch
    {
        "koji-portal:refused:not-set" => "he holds no portal that way",
        "koji-portal:refused:no-tie" => "he is not tied to it",
        "koji-portal:refused:low-mana" => "he is low on mana",
        "koji-portal:refused:failed" => "it did not open",
        "koji-portal:absent" => "he is not at his post",
        "koji-portal:no-answer" => "he did not answer",
        "koji-portal:no-gateway" => "no portal appeared",
        "koji-portal:gate" => "the portal does not take her level",
        "koji-portal:no-teleport" => "the portal did not take her",
        "koji-portal:tell-refused" => $"her tell could not reach {KojiName}",
        "koji-portal:walk" => $"she could not reach {KojiName}",
        _ => NotExplained,
    };

    private static string Joined(IReadOnlyList<string> names) =>
        names.Count switch
        {
            1 => names[0],
            2 => names[0] + " and " + names[1],
            _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
        };
}
