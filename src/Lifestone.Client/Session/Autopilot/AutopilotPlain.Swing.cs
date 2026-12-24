using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's words for a fight with a weapon in hand (docs/hazzard.md, "How a hunt goes").</summary>
public static partial class AutopilotPlain
{
    /// <summary>What he fights with, after "with": the swings and where they aim.</summary>
    public static string SwingsAt(AttackHeight height) => height switch
    {
        AttackHeight.High => "high swings",
        AttackHeight.Low => "low swings",
        _ => "swings at the middle",
    };

    /// <summary>The walk up to a creature, to where the weapon reaches it.</summary>
    /// <param name="creature">The creature with its article, and its health when it is known.</param>
    public static string WalksUpTo(string creature) => $"Walking up to {creature}, to swing at it.";

    /// <summary>A creature on the way that he fights before he walks on: one that attacked him, or one the walk or the quest is to fight.</summary>
    /// <param name="creature">The creature's name.</param>
    /// <param name="walksUp">True when he must walk up to it first.</param>
    public static string StopsToFight(string creature, bool walksUp) =>
        $"Stopped to fight {Article(creature)}: {(walksUp ? "walking up to it, to swing at it." : "swinging at it, then going on.")}";

    /// <summary>The run's end when the server answered neither the swings nor a new start of them.</summary>
    public const string SwingsUnanswered = "The game stopped answering the swings, even after putting the weapon away and drawing it again.";
}
