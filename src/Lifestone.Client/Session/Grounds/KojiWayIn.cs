using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// A ground's optional <c>way_in</c> (docs/autopilot-rules.md, "Koji's portals"): the buff bot's portal her way out may take in place of the walk from Holtburg, <c>koji-left</c> or <c>koji-right</c>. Hand-written and generated profiles
/// write it alike (<see cref="AutoGroundInputs.KojiPortal"/>) and <see cref="GroundCatalog"/> reads both; any other word fails the load by name.
/// </summary>
public static class KojiWayIn
{
    /// <summary>The field's name in a profile.</summary>
    public const string Field = "way_in";

    /// <summary>The word for the portal he turns left for.</summary>
    public const string Left = "koji-left";

    /// <summary>The word for the portal he turns right for.</summary>
    public const string Right = "koji-right";

    /// <summary>The profile's word for <paramref name="side"/>.</summary>
    /// <param name="side">The side.</param>
    public static string Word(BuffBotPortalSide side) => side == BuffBotPortalSide.Left ? Left : Right;

    /// <summary>The side a profile's word names, or null when it is neither word (the load then fails, naming the field).</summary>
    /// <param name="word">The profile's word.</param>
    public static BuffBotPortalSide? Parse(string? word) => word switch
    {
        Left => BuffBotPortalSide.Left,
        Right => BuffBotPortalSide.Right,
        _ => null,
    };

    /// <summary>Writes <paramref name="side"/> into a generated profile's root (<see cref="AutoGround.Generate"/>); null writes nothing.</summary>
    /// <param name="root">The profile's root.</param>
    /// <param name="side">The side, or null.</param>
    public static void Write(System.Text.Json.Nodes.JsonObject root, BuffBotPortalSide? side)
    {
        ArgumentNullException.ThrowIfNull(root);
        if (side is { } s)
        {
            root[Field] = Word(s);
        }
    }

    /// <summary>Why <paramref name="word"/> is refused, for the load's failure.</summary>
    /// <param name="word">The profile's word.</param>
    public static string Refusal(string word) => $"'{word}' is not {Left} or {Right} (the buff bot's portal to his left or his right; no {Field} at all: the ground's own way in)";
}
