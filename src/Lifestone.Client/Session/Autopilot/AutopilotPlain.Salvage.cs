using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What her salvage says on the screen.</summary>
public static partial class AutopilotPlain
{
    /// <summary>Full bags left with the buff bot.</summary>
    /// <param name="bags">The bags.</param>
    /// <param name="bot">The bot's name.</param>
    public static string SalvageBanked(int bags, string bot) =>
        bags == 1 ? $"Left a full bag of salvage with {bot} to hold." : string.Create(CultureInfo.InvariantCulture, $"Left {bags} full bags of salvage with {bot} to hold.");

    /// <summary>Full bags put in the villa's chests.</summary>
    /// <param name="bags">The bags.</param>
    public static string SalvageToVilla(int bags) =>
        bags == 1 ? "Put a full bag of salvage in the villa." : string.Create(CultureInfo.InvariantCulture, $"Put {bags} full bags of salvage in the villa.");

    /// <summary>An Ust bought to salvage with.</summary>
    /// <param name="vendor">The seller's name.</param>
    public static string SalvageToolBought(string vendor) => $"Bought an Ust from {vendor}: she had no tool to salvage with.";

    /// <summary>A press the server would not take.</summary>
    /// <param name="material">The material's name.</param>
    public static string SalvageFailed(string material) => $"Tried to salvage {material.ToLowerInvariant()}, but it did not take after two tries: leaving salvaging for a while.";
}
