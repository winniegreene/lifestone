using System.Numerics;
using Lifestone.Client.Effects;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.Animation;
using Lifestone.Data.Geometry;
using Lifestone.Data.Models;
using Lifestone.Data.Motion;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The examine view's camera fit (<see cref="ExamineViewCamera"/>, <c>BasicCreatureExamineUI::Init</c> 11.6096 0x004ABD40): the box from the origin and each part's scaled GfxObj box through its frame, and the camera backed off along -Y
/// by the fitted height × 1.2071068 + half the depth. The numbers are worked by hand in each test.
/// </summary>
public sealed class ExamineViewCameraTests
{
    private const uint Cube = 0x01000001;
    private const uint Wide = 0x01000002;
    private static readonly BoundingBox UnitCube = new(new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 1f));
    private static readonly BoundingBox WideBox = new(new Vector3(-2f, -0.5f, 0f), new Vector3(2f, 0.5f, 1f));

    private static BoundingBox? Bounds(uint id) => id switch { Cube => UnitCube, Wide => WideBox, _ => null };

    private static PartDraw Draw(uint gfxObj, AcFrame frame, Vector3? scale = null) => new(0, gfxObj, frame, scale ?? Vector3.One, DegradeMode.Normal);

    [Fact]
    public void The_retail_constants_are_the_paperdolls_heading_and_creature_modes_quarter_turn_lens()
    {
        Assert.Equal(191.3679f, ExamineViewCamera.Heading);
        Assert.Equal(1.2071068f, ExamineViewCamera.FitFactor);
        Assert.True(MathF.Abs((0.5f / MathF.Tan(MathF.PI / 8f)) - ExamineViewCamera.FitFactor) < 1e-5f); // the fit of a 45-degree vertical angle
        Assert.True(MathF.Abs((MathF.PI / 4f) - ExamineViewCamera.FovRadians) < 1e-6f);
    }

    [Fact]
    public void A_unit_cube_standing_on_the_origin_measures_itself_and_fits_by_its_height()
    {
        PartDraw[] draws = [Draw(Cube, AcFrame.Identity)];
        var box = ExamineViewCamera.Measure(draws, Bounds);
        Assert.Equal(UnitCube, box);

        // 300x265: a = 0.8833; z/x = 1 >= a, so h = z = 1; d = 1 x 1.2071068 + 1 x 0.5 = 1.7071068; the centre (0, 0, 0.5) moved back along -Y.
        var camera = ExamineViewCamera.Fit(box, 300, 265);
        Assert.Equal(0f, camera.X, 5);
        Assert.Equal(-1.7071068f, camera.Y, 5);
        Assert.Equal(0.5f, camera.Z, 5);
    }

    [Fact]
    public void A_wide_box_fits_by_its_width_times_the_aspect()
    {
        PartDraw[] draws = [Draw(Wide, AcFrame.Identity)];
        var box = ExamineViewCamera.Measure(draws, Bounds);

        // x = 4, y = 1, z = 1: z/x = 0.25 < a = 265/300, so h = 4 x 265/300 = 3.5333333; d = 3.5333333 x 1.2071068 + 0.5 = 4.7651141.
        var camera = ExamineViewCamera.Fit(box, 300, 265);
        Assert.Equal(-((4f * 265f / 300f * 1.2071068f) + 0.5f), camera.Y, 4);
        Assert.Equal(-4.7651141f, camera.Y, 4);
    }

    [Fact]
    public void The_origin_seeds_the_box_so_a_part_floating_above_it_still_reaches_down_to_the_feet()
    {
        PartDraw[] draws = [Draw(Cube, new AcFrame(new Vector3(0f, 0f, 5f), Quaternion.Identity))];
        var box = ExamineViewCamera.Measure(draws, Bounds);
        Assert.Equal(new Vector3(-0.5f, -0.5f, 0f), box.Min); // z 0: the origin, not the part's 5
        Assert.Equal(new Vector3(0.5f, 0.5f, 6f), box.Max);
    }

    [Fact]
    public void A_part_is_scaled_per_axis_before_its_frame_and_a_quarter_turn_swaps_width_and_depth()
    {
        // The wide box (4 x 1 x 1) turned a quarter about +Z is 1 wide and 4 deep; scaled (1, 1, 2) first it is 2 high.
        var quarter = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2f);
        PartDraw[] draws = [Draw(Wide, new AcFrame(Vector3.Zero, quarter), new Vector3(1f, 1f, 2f))];
        var box = ExamineViewCamera.Measure(draws, Bounds);
        Assert.Equal(1f, box.Size.X, 4);
        Assert.Equal(4f, box.Size.Y, 4);
        Assert.Equal(2f, box.Size.Z, 4);
    }

    [Fact]
    public void A_box_turned_off_its_axes_grows_to_hold_its_corners()
    {
        // The unit cube at the copy's heading of 191.3679 degrees: 11.3679 degrees off the axes, so each side spans cos + sin of that angle = 0.98038 + 0.19712 = 1.17750.
        var turned = PositionFrames.WithHeading(Quaternion.Identity, ExamineViewCamera.Heading);
        PartDraw[] draws = [Draw(Cube, new AcFrame(Vector3.Zero, turned))];
        var box = ExamineViewCamera.Measure(draws, Bounds);
        var off = 11.3679f * MathF.PI / 180f;
        Assert.Equal(MathF.Cos(off) + MathF.Sin(off), box.Size.X, 4);
        Assert.Equal(MathF.Cos(off) + MathF.Sin(off), box.Size.Y, 4);
        Assert.Equal(1f, box.Size.Z, 4);
    }

    [Fact]
    public void Parts_with_no_GfxObj_or_no_box_add_nothing_and_a_viewport_of_no_size_gives_the_centre()
    {
        PartDraw[] draws = [Draw(0, new AcFrame(new Vector3(9f, 9f, 9f), Quaternion.Identity)), Draw(0x01000099, AcFrame.Identity)];
        var box = ExamineViewCamera.Measure(draws, Bounds);
        Assert.Equal(new BoundingBox(Vector3.Zero, Vector3.Zero), box);
        Assert.Equal(new Vector3(0f, 0f, 0.5f), ExamineViewCamera.Fit(UnitCube, 0, 265));
    }
}
