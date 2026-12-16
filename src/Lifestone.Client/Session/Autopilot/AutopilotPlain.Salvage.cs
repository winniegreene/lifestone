using System.Globalization;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What her salvage says on the screen.</summary>
public static partial class AutopilotPlain
{
    /// <summary>A press that landed.</summary>
    /// <param name="material">The material's name.</param>
    /// <param name="items">The items salvaged.</param>
    /// <param name="full">The full bags she has now, banked and stored ones counted.</param>
    /// <param name="want">The full bags her settings ask.</param>
    /// <param name="part">The units in her part bags.</param>
    public static string Salvaged(string material, int items, int full, int want, int part)
    {
        var next = part > 0 ? string.Create(CultureInfo.InvariantCulture, $", and {part} of the 100 units of the next") : string.Empty;
        var some = items == 1 ? "1 item" : string.Create(CultureInfo.InvariantCulture, $"{items} items");
        return string.Create(CultureInfo.InvariantCulture, $"Salvaged {some} she would have sold, for {material.ToLowerInvariant()}: she now has {full} of {want} full bags{next}.");
    }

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
