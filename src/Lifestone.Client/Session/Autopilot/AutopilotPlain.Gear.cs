using System.Globalization;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The player's sentences for the outfit search's moves (<c>--outfit-search</c>; docs/rating.md, "The outfit search"). A plan that waits on lore says <see cref="KeepsUntilLore"/>.</summary>
public static partial class AutopilotPlain
{
    /// <summary>She changed her gear to the outfit the search planned for a ground.</summary>
    /// <param name="ground">The ground's name.</param>
    /// <param name="pieces">The pieces she put on, counted from what she wears.</param>
    public static string OutfitWorn(string ground, int pieces) =>
        string.Create(CultureInfo.InvariantCulture, $"Her gear for {ground} earns more than what she wore: changed {PiecesOf(pieces)}.");

    /// <summary>She took the planned outfit's pieces back from where she keeps them.</summary>
    /// <param name="ground">The ground's name.</param>
    /// <param name="holder">The buff bot's name, or null for the villa's chests.</param>
    /// <param name="pieces">The pieces taken back, counted at the stop.</param>
    public static string OutfitFetched(string ground, string? holder, int pieces) => holder is null
        ? string.Create(CultureInfo.InvariantCulture, $"Her best gear for {ground} was in the villa's chests: took out {PiecesOf(pieces)}.")
        : string.Create(CultureInfo.InvariantCulture, $"Her best gear for {ground} was with {holder}: took back {PiecesOf(pieces)}.");

    /// <summary>Between two fights she put on a piece she had just looted, because her best gear for the ground now has it.</summary>
    /// <param name="item">The piece's name.</param>
    /// <param name="ground">The ground's name.</param>
    public static string FoundPieceWorn(string item, string ground) => $"Put on the {item} she just found: her gear for {ground} earns more with it.";

    /// <summary>Between two fights she took up a weapon she had looted, because it kills the ground's creatures faster than the one in her hand.</summary>
    /// <param name="item">The weapon's name.</param>
    /// <param name="ground">The ground's name.</param>
    public static string FoundWeaponTaken(string item, string ground) => $"Took up the {item} she found: she fights better with it at {ground}.";

    /// <summary>A quest gave her a weapon or a shield better than what her hands held, and she took it up.</summary>
    /// <param name="item">The piece's name.</param>
    public static string QuestGearTaken(string item) => $"Took up the {item}: it is better than what she held.";

    /// <summary>The swap to the planned outfit did not hold, and what she wore went back on.</summary>
    /// <param name="ground">The ground's name.</param>
    public static string OutfitUndone(string ground) => $"Could not put on her best gear for {ground}, so what she wore went back on.";

    /// <summary>She put on a ward because the creatures of her ground hit with its damage.</summary>
    /// <param name="ground">The ground's name.</param>
    /// <param name="damage">The damage the ward is against, in a player's word (cold, fire, acid, lightning, slashing, piercing, bludgeoning).</param>
    /// <param name="item">The ward's name.</param>
    public static string WardWorn(string ground, string damage, string item) => $"The creatures of {ground} hit with {damage}: put on the {item} against it.";

    /// <summary>The player's word for a damage type's resistance key (ACE PropertyFloat ResistSlash 64 to ResistElectric 70, as <c>FightLines.ResistanceKey</c> maps them), or null for another key.</summary>
    /// <param name="key">The ward's key.</param>
    public static string? DamageOfWard(uint key) => key switch
    {
        64 => "slashing",
        65 => "piercing",
        66 => "bludgeoning",
        67 => "fire",
        68 => "cold",
        69 => "acid",
        70 => "lightning",
        _ => null,
    };

    /// <summary>What the armour rule did at a stop for the outfit search's plan (<see cref="ArmourStoreEvent.Outfit"/>), or null for an event the set rule's sentence tells.</summary>
    private static string? OutfitStory(ArmourStoreEvent e) => e.Outfit is not { } ground ? null : e.Kind switch
    {
        ArmourStoreEventKind.FetchedFromBot => OutfitFetched(ground, BuffBotWire.Name, e.Count),
        ArmourStoreEventKind.FetchedFromVilla => OutfitFetched(ground, null, e.Count),
        ArmourStoreEventKind.SetWorn => OutfitWorn(ground, e.Count),
        ArmourStoreEventKind.SwapFailed => OutfitUndone(ground),
        _ => null,
    };

    private static string PiecesOf(int count) => count == 1 ? "1 piece" : string.Create(CultureInfo.InvariantCulture, $"{count} pieces");
}
