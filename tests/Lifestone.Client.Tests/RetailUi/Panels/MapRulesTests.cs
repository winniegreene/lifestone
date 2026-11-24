using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Data.World.Sky;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The map page's rules (<see cref="MapRules"/>; docs/retail-ui.md section 23.15) on made-up inputs: <c>gmMapUI::PlaceMarkerOnMap</c>'s pixel (11.6096 0x004A1BE0: the area's first pixel, less half the marker,
/// plus the area's pixels times <c>10 x value + 1024</c> over 2048, truncated toward zero; north counted down from 2047), <c>CPlayerSystem::IsOutside</c>, the date text and the house marker's three outcomes.
/// </summary>
public sealed class MapRulesTests
{
    // An area of 2048 pixels on each axis makes one pixel one land coordinate.
    [Theory]
    [InlineData(0.0, 0.0, 17, 16, 1024 - 8, 1023 - 8)] // the map's centre; 17 / -2 is -8 and 16 / -2 is -8
    [InlineData(12.5, 25.0, 8, 8, 1149 - 4, 2047 - 1274 - 4)] // east 12.5 is land coordinate 1149, north 25 is 1274
    [InlineData(-25.0, -50.0, 1, 1, 774, 2047 - 524)] // west and south; a 1-pixel marker moves by 0
    public void A_marker_sits_at_its_land_coordinate_less_half_its_size(double eastWest, double northSouth, int width, int height, int x, int y) =>
        Assert.Equal((x, y), MapRules.MarkerPosition(0, 2047, 0, 2047, width, height, eastWest, northSouth));

    [Theory]
    [InlineData(0.0, 5)] // 10 x 1024 / 2048 = 5 exactly
    [InlineData(0.5, 5)] // 10 x 1029 / 2048 = 5.02: truncated
    [InlineData(102.0, 9)] // 10 x 2044 / 2048 = 9.98: truncated, not rounded
    [InlineData(-102.5, 0)] // 10 x -1 / 2048 = -0.005: truncated toward zero, so 0 (a floor would give -1)
    public void The_pixel_is_truncated_toward_zero_in_a_small_area(double eastWest, int x) =>
        Assert.Equal(x, MapRules.MarkerPosition(0, 9, 0, 9, 1, 1, eastWest, 0.0).X);

    [Fact]
    public void The_area_offset_moves_every_marker()
    {
        var (x, y) = MapRules.MarkerPosition(100, 2147, 50, 2097, 1, 1, 0.0, 0.0);
        Assert.Equal((100 + 1024, 50 + 1023), (x, y));
    }

    [Theory]
    [InlineData(0x7F7F0001u, true)] // a land cell
    [InlineData(0x7F7F0040u, true)]
    [InlineData(0x7F7F0100u, false)] // the first EnvCell
    [InlineData(0x7F7FFFFFu, false)] // the landblock id itself is not below 0x100
    public void Outside_is_a_cell_whose_low_word_is_below_0x100(uint cell, bool outside) => Assert.Equal(outside, MapRules.IsOutside(cell));

    [Fact]
    public void The_date_text_is_two_lines_and_blank_without_a_game_time()
    {
        Assert.Equal("Date:  \nTime:  ", MapRules.DateTimeText(null));
        var date = new DerethDate(0, 10, 0, 0, "Season", 1, 0, "Hour", false, 0, 0, 0, 0, 0, "Season 1, 10 P.Y.", "Hour");
        Assert.Equal("Date: Season 1, 10 P.Y.\nTime: Hour", MapRules.DateTimeText(date));
    }

    [Fact]
    public void No_house_or_an_invalid_one_hides_the_marker()
    {
        Assert.Equal(HouseMarkerAction.Hide, MapRules.HouseMarker(null, out _, out _));
        Assert.Equal(HouseMarkerAction.Hide, MapRules.HouseMarker(At(0x7F7F0000, 12, 12), out _, out _)); // low word 0 is no cell
    }

    [Fact]
    public void A_house_goes_to_the_map_point_of_its_outdoor_cell()
    {
        // Landblock 0x7F is land coordinate 1016 on each axis; 12 m in is still that cell, so each axis is (1016 - 1024) x 0.1 + 0.5.
        Assert.Equal(HouseMarkerAction.Place, MapRules.HouseMarker(At(0x7F7F0001, 12, 12), out var eastWest, out var northSouth));
        Assert.Equal(-0.3, eastWest, 9);
        Assert.Equal(-0.3, northSouth, 9);

        // A house inside an EnvCell goes to the outdoor cell over it: 30 m east and 60 m north is one cell east and two north.
        Assert.Equal(HouseMarkerAction.Place, MapRules.HouseMarker(At(0x7F7F0105, 30, 60), out eastWest, out northSouth));
        Assert.Equal(-0.2, eastWest, 9);
        Assert.Equal(-0.1, northSouth, 9);
    }

    [Fact]
    public void A_valid_house_with_no_land_coordinate_leaves_the_marker_where_it_was()
    {
        // Landblock 0xFE is on the map, but 500 m past its corner is land coordinate 2052, past the last (2039).
        Assert.Equal(HouseMarkerAction.Leave, MapRules.HouseMarker(At(0xFEFE0001, 500, 500), out _, out _));
    }

    private static CellFrame At(uint cell, float x, float y) => new(cell, new AcFrame(new Vector3(x, y, 0), Quaternion.Identity));
}
