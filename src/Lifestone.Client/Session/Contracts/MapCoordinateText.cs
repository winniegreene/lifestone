using System.Globalization;

namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The map-coordinate text of the quest page (docs/retail-ui.md section 23.14): the journal's recorded location (<c>gmJournalUI::UpdateLocation</c>, 11.6096 0x00495BD0)
/// and the contracts tab's contact and quest locations (<c>gmContractsUI::UpdateButtons</c>, 11.6096 0x004994E0) both write <c>"%.1f%s, %.1f%s"</c> of the north-south value
/// and its letter, then the east-west value and its letter: the magnitude with one decimal, N or S (E or W) by the sign, and no letter at exactly zero.
/// </summary>
public static class MapCoordinateText
{
    /// <summary>The text of a map point: <paramref name="northSouth"/> first (positive north), then <paramref name="eastWest"/> (positive east), e.g. "42.1N, 33.6E".</summary>
    public static string Format(double eastWest, double northSouth) =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Abs(northSouth):0.0}{Letter(northSouth, "N", "S")}, {Math.Abs(eastWest):0.0}{Letter(eastWest, "E", "W")}");

    // Retail tests >= 0 then <= 0, so exactly zero (and a negative zero) has no letter; a NaN fails every test and reads as negative.
    private static string Letter(double value, string positive, string negative) =>
        value >= 0.0 ? (value <= 0.0 ? string.Empty : positive) : negative;
}
