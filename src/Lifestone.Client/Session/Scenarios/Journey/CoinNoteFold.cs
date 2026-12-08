using System.Globalization;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// Where a town trip's coin goes into trade notes (docs/autopilot-rules.md, "A town stop away from home is made for a line that is low"; docs/session.md section 56, "The purse's notes"): at the note vendor's counter on the buy walk she already makes,
/// keeping as coin the float and what the rest of the trip plans to spend. ACE stacks the Pyreal to 25,000 a slot and gives it no burden (weenie 273: MaxStackSize 25000, EncumbranceVal 0), so the notes guard pack slots only; the walk
/// back to the vendor at the trip's end is then made only when the notes would still free one.
/// </summary>
public static class CoinNoteFold
{
    /// <summary>The rule's tag in the log (the option <c>--autopilot-light-town-stock</c>).</summary>
    public const string Tag = TownStock.LightTag;

    /// <summary>The index of the buy walk's last visit to the note vendor, where the coin goes into notes, or -1 when the walk does not visit him.</summary>
    /// <param name="walk">The vendors of the buy walk, in its order.</param>
    /// <param name="noteVendor">The vendor of the purse's notes.</param>
    public static int At(IReadOnlyList<uint> walk, uint noteVendor)
    {
        ArgumentNullException.ThrowIfNull(walk);
        for (var i = walk.Count - 1; i >= 0; i--)
        {
            if (walk[i] == noteVendor)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The coin kept over the float at the fold: the buys of the walk's visits after it, and the dearest town of the learn trip. A trip goes to one town, chosen at its start by what the purse pays, so the dearest is kept: whichever
    /// town goes, its scrolls are paid in coin and change no note back into loose coin.
    /// </summary>
    /// <param name="visitSpend">The planned cost of each visit of the buy walk, in its order.</param>
    /// <param name="at">The index of the fold's visit.</param>
    /// <param name="townSpend">The planned cost of each town of the learn trip.</param>
    public static long Keep(IReadOnlyList<long> visitSpend, int at, IReadOnlyList<long> townSpend)
    {
        ArgumentNullException.ThrowIfNull(visitSpend);
        ArgumentNullException.ThrowIfNull(townSpend);
        return After(visitSpend, at) + (townSpend.Count == 0 ? 0 : Math.Max(0, townSpend.Max()));
    }

    /// <summary>The words of <see cref="Keep"/> for the log, with every number.</summary>
    /// <param name="visitSpend">The planned cost of each visit of the buy walk, in its order.</param>
    /// <param name="at">The index of the fold's visit.</param>
    /// <param name="townSpend">The planned cost of each town of the learn trip.</param>
    public static string Why(IReadOnlyList<long> visitSpend, int at, IReadOnlyList<long> townSpend)
    {
        ArgumentNullException.ThrowIfNull(visitSpend);
        ArgumentNullException.ThrowIfNull(townSpend);
        var later = Math.Max(0, visitSpend.Count - at - 1);
        return string.Create(CultureInfo.InvariantCulture, $"the {later} visit(s) after this one plan {After(visitSpend, at)}, and the dearest of the learn trip's {townSpend.Count} town(s) plans {(townSpend.Count == 0 ? 0 : Math.Max(0, townSpend.Max()))}");
    }

    private static long After(IReadOnlyList<long> visitSpend, int at) => visitSpend.Skip(Math.Max(0, at + 1)).Sum(s => Math.Max(0, s));
}
