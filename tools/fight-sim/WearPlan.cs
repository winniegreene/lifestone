using System.Globalization;

namespace Lifestone.FightSim;

/// <summary>
/// The plain part of <c>--wear</c> (docs/fight-sim.md, "Commands"): the pieces the option names, the slot ACE puts a piece in and the worn pieces that come off first. Plain C# with no ACE type, so the client tests prove
/// it on masks; Wear.cs puts the pieces on through ACE. The masks are ACE's EquipMask and CoverageMask (ACE.Entity/Enum) as numbers.
/// </summary>
internal static class WearPlan
{
    /// <summary>A piece the option names: one of her items by its name or its object id, or a fresh one of a world weenie.</summary>
    public sealed record Pick(string Text, string? Name, uint? Guid, uint? Wcid);

    /// <summary>A piece she wears: its id, name, ClothingPriority (a CoverageMask; 0 for none) and CurrentWieldedLocation (an EquipMask).</summary>
    public sealed record Worn(uint Guid, string Name, uint ClothingPriority, uint Location);

    /// <summary>The pieces of <paramref name="wear"/>, separated by semicolons: <c>wcid:N</c>, <c>0x</c> and a hex object id, or a name.</summary>
    /// <param name="wear">The pieces.</param>
    /// <param name="option">The option they were given to, for its errors.</param>
    public static IReadOnlyList<Pick> Parse(string wear, string option = "--wear")
    {
        var picks = new List<Pick>();
        foreach (var text in wear.Split(';', StringSplitOptions.TrimEntries))
        {
            if (text.Length == 0)
            {
                throw new ArgumentException($"{option} '{wear}' has an empty piece; name each piece once, separated by semicolons");
            }

            if (text.StartsWith("wcid:", StringComparison.OrdinalIgnoreCase))
            {
                picks.Add(uint.TryParse(text.AsSpan(5).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var wcid) && wcid > 0
                    ? new Pick(text, null, null, wcid)
                    : throw new ArgumentException($"{option}: '{text}' is not wcid: and a weenie class number"));
            }
            else if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                picks.Add(uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var guid)
                    ? new Pick(text, null, guid, null)
                    : throw new ArgumentException($"{option}: '{text}' is not 0x and an object id in hex"));
            }
            else
            {
                picks.Add(new Pick(text, text, null, null));
            }
        }

        return picks;
    }

    /// <summary>
    /// The EquipMask the piece goes on at. Clothing and armour go on at their whole ValidLocations (Player.DoHandleActionGetAndWieldItem, Player_Inventory.cs:1789-1791). Another piece, such as a ring or a bracelet whose
    /// ValidLocations names both hands, goes on at the first of its locations no worn piece holds, as the client picks a free slot, or at the first of them when every one is held.
    /// </summary>
    public static uint Slot(bool isClothing, uint validLocations, IEnumerable<Worn> worn)
    {
        if (isClothing || validLocations == 0)
        {
            return validLocations;
        }

        var held = worn.Aggregate(0u, (all, w) => all | w.Location);
        var bits = Enumerable.Range(0, 32).Select(b => 1u << b).Where(b => (validLocations & b) != 0).ToList();
        return bits.FirstOrDefault(b => (held & b) == 0, bits[0]);
    }

    /// <summary>
    /// The worn pieces that come off before the piece goes on at <paramref name="slot"/>, the ones ACE refuses it over (Creature.WieldedLocationIsAvailable through GetEquippedItems, Creature_Equipment.cs:50-107):
    /// for clothing and armour each one whose ClothingPriority overlaps the piece's (GetEquippedClothingArmor, :86-89), and for another piece each one whose location overlaps the slot. Clothing's locations are not
    /// compared: Studded Leather Boots (weenie 116) share LowerLegWear with Baggy Pants (2598), and go on over them.
    /// </summary>
    public static IReadOnlyList<Worn> TakenOff(bool isClothing, uint clothingPriority, uint slot, IEnumerable<Worn> worn) =>
        [.. worn.Where(w => isClothing ? (w.ClothingPriority & clothingPriority) != 0 : (w.Location & slot) != 0)];
}
