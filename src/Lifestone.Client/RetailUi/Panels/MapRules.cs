using Lifestone.Data.Physics;
using Lifestone.Data.World;
using Lifestone.Data.World.Sky;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What the map page does with the house marker on an update (<c>gmMapUI::Update</c>, 11.6096 0x004A21E0).</summary>
public enum HouseMarkerAction
{
    /// <summary>No valid house position: the marker is hidden.</summary>
    Hide,

    /// <summary>A valid position with no outdoor land coordinate: the marker is left as it was.</summary>
    Leave,

    /// <summary>The marker goes to the map point the rule gives.</summary>
    Place,
}

/// <summary>
/// The rules of the map page (panel 16, <c>gmMapUI</c>; docs/retail-ui.md section 23.15), with no UI in them: where a marker sits on the map, whether the player is outside, the date and time text and the
/// house's map point. Retail's functions are cited on each member.
/// </summary>
public static class MapRules
{
    /// <summary>
    /// The land coordinates the map's marker area spans on each axis: <c>gmMapUI::PlaceMarkerOnMap</c> (11.6096 0x004A1BE0) scales <c>10 x coordinate + 1024</c> by the area's size over 2048.
    /// </summary>
    public const double MapSpan = 2048.0;

    /// <summary>The land coordinate of map coordinate 0 on each axis.</summary>
    public const double MapOrigin = 1024.0;

    /// <summary>The land coordinates per map unit (one tenth of a map unit is a cell).</summary>
    public const double CellsPerMapUnit = 10.0;

    /// <summary>The last land coordinate row: the north-south axis is flipped against it (the map's top is north).</summary>
    public const double LastRow = 2047.0;

    /// <summary>
    /// <c>gmMapUI::PlaceMarkerOnMap</c> (11.6096 0x004A1BE0): the top-left corner, in the map button's pixels, of a marker of <paramref name="markerWidth"/> by <paramref name="markerHeight"/> whose centre stands
    /// for the map point (<paramref name="eastWest"/>, <paramref name="northSouth"/>) inside the marker area <paramref name="x0"/> to <paramref name="x1"/> and <paramref name="y0"/> to <paramref name="y1"/> (the map
    /// button's integer properties 0x1000004E, 0x1000004F, 0x10000050 and 0x10000051). Each axis: the area's first pixel, less half the marker (integer division), plus the area's pixel count times the land
    /// coordinate (<c>10 x value + 1024</c>, north-south counted down from <see cref="LastRow"/>) over <see cref="MapSpan"/>. Retail multiplies by -1/2048 and subtracts the truncated product, which is adding the
    /// product truncated toward zero; the sums wrap in 32 bits as retail's do.
    /// </summary>
    public static (int X, int Y) MarkerPosition(int x0, int x1, int y0, int y1, int markerWidth, int markerHeight, double eastWest, double northSouth)
    {
        var across = (double)(x1 - x0 + 1) * ((eastWest * CellsPerMapUnit) + MapOrigin) * (-1.0 / MapSpan);
        var down = (LastRow - ((northSouth * CellsPerMapUnit) + MapOrigin)) * (double)(y1 - y0 + 1) * (-1.0 / MapSpan);
        var x = unchecked(x0 + (markerWidth / -2) - (int)(long)across);
        var y = unchecked(y0 + (markerHeight / -2) - (int)(long)down);
        return (x, y);
    }

    /// <summary><c>CPlayerSystem::IsOutside</c> (11.6096 0x0055E5C0) over <c>SmartBox::is_player_outside</c> (0x00451EC0; the player body's cell): a land cell, low word below 0x100.</summary>
    public static bool IsOutside(uint cellId) => (cellId & 0xFFFFu) < 0x100;

    /// <summary>
    /// <c>gmMapUI::Update</c>'s date and time text: <c>"Date: %s\nTime: %s"</c> with <c>GameTime::GetDateTimeString</c>'s (11.6096 0x005A7640) two strings (<see cref="DerethDate.DateString"/> and <see cref="DerethDate.TimeString"/>),
    /// or one space each when there is no game time yet.
    /// </summary>
    public static string DateTimeText(DerethDate? date) =>
        date is { } d ? $"Date: {d.DateString}\nTime: {d.TimeString}" : "Date:  \nTime:  ";

    /// <summary>
    /// <c>gmMapUI::Update</c>'s house marker (11.6096 0x004A21E0): an invalid house position (<c>Position::IsValid</c>, <see cref="RetailFrames.PositionIsValid"/>; no house, an apartment or a failed
    /// transaction leave it invalid) hides the marker. A valid one is moved to its outdoor cell (<c>Position::get_outside_cell_id</c> 0x004527F0: <c>LandDefs::adjust_to_outside</c> 0x005AAC70) and, when that cell has land
    /// coordinates (<c>LandDefs::gid_to_lcoord</c>), the marker goes to <c>(lcoord - 1024) x 0.1 + 0.5</c> on each axis; otherwise it stays where it was.
    /// </summary>
    public static HouseMarkerAction HouseMarker(CellFrame? house, out double eastWest, out double northSouth)
    {
        eastWest = 0;
        northSouth = 0;
        if (house is not { } position || !RetailFrames.PositionIsValid(position))
        {
            return HouseMarkerAction.Hide;
        }

        var cell = position.CellId;
        var local = position.Origin;
        if (!LandDefs.AdjustToOutside(ref cell, ref local) || !LandDefs.TryGetLandCoord(cell, out var x, out var y))
        {
            return HouseMarkerAction.Leave;
        }

        eastWest = ((double)(x - 1024) * 0.1) + 0.5;
        northSouth = ((double)(y - 1024) * 0.1) + 0.5;
        return HouseMarkerAction.Place;
    }
}
