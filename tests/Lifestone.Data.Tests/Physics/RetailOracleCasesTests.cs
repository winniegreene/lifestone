using System.Numerics;
using Lifestone.Data.Physics.Primitives;

namespace Lifestone.Data.Tests.Physics;

/// <summary>
/// Cases the retail oracle (docs/retail-oracle.md) read from the user's own client, 11.6096, at the precision its start-up sets (53-bit), on 2026-11-22: each
/// input and the client's own result, printed round-trip. The ports summed in single precision and gave another answer; they now sum as the client does, in double
/// precision and in its operand order. Kept here so the suite pins the client's answers where the 32-bit oracle cannot run.
/// </summary>
public sealed class RetailOracleCasesTests
{
    /// <summary><c>CSphere::find_time_of_collision</c> (11.6096 0x00537630): the client's time, to the last bit (the single-precision sums gave -1.9387908836882448).</summary>
    [Fact]
    public void The_time_of_collision_is_the_clients_to_the_last_bit()
    {
        var movement = new Vector3(-0.41985276f, 1.0598603f, -1.1757723f);
        var disp = new Vector3(-1.3665826f, 3.4497492f, -3.8270319f);

        var time = PhysSphere.FindTimeOfCollision(movement, disp, 2.15539f);

        Assert.Equal(BitConverter.DoubleToInt64Bits(-1.9387912024764153), BitConverter.DoubleToInt64Bits(time));
    }

    /// <summary><c>Plane::which_side</c> (11.6096 0x00444880): a point a hair behind the plane at epsilon 0 is behind it (1), as the client reads it; the single-precision distance read it as on the plane (2).</summary>
    [Fact]
    public void A_point_a_hair_off_the_plane_is_on_the_side_the_client_reads()
    {
        var plane = new Plane(new Vector3(-0.68785f, -0.14394368f, 0.711437f), -65.170525f);
        var point = new Vector3(-44.76348f, -50.023052f, 38.20361f);

        Assert.Equal(Sidedness.Negative, plane.WhichSide(point, 0f));
    }

    // The sweep's first stage (docs/retail-oracle.md, "Findings", 2026-11-22, second entry): each case is one the single-precision port answered differently,
    // with the client's own answer.

    /// <summary><c>Ray::InitFromOffset</c> (11.6096 0x0050DE00): the length's squares sum at 53-bit precision (the float sum gave 6.141631).</summary>
    [Fact]
    public void A_rays_length_and_direction_are_the_clients()
    {
        var ray = Ray.FromOffset(new Vector3(-0.9151841f, -21.145681f, 6.5153294f), new Vector3(3.45129f, 3.70482f, 3.4759955f));

        AssertSame(new Vector3(0.56195f, 0.6032306f, 0.5659726f), ray.Direction);
        Assert.Equal(BitConverter.SingleToInt32Bits(6.1416316f), BitConverter.SingleToInt32Bits(ray.Length));
    }

    /// <summary><c>Plane::compute_time_of_intersection</c> (11.6096 0x00539060): the client's time (the float dot products gave 4.736113920809045).</summary>
    [Fact]
    public void A_rays_time_to_a_plane_is_the_clients()
    {
        var plane = new Plane(new Vector3(-0.6900752f, 0.21262343f, 0.6918002f), 17.517782f);
        var ray = new Ray(new Vector3(-0.9741347f, 18.802713f, -25.912458f), new Vector3(0.32938522f, -0.11296746f, -0.93741333f), 6.54527f);

        Assert.True(plane.ComputeTimeOfIntersection(ray, out var time));
        Assert.Equal(BitConverter.DoubleToInt64Bits(4.73611300030989), BitConverter.DoubleToInt64Bits(time));
    }

    /// <summary><c>CSphere::intersects</c> (11.6096 0x005351E0): spheres within the epsilon of touching intersect, as the client's machine code tests (ACE's strict test said no).</summary>
    [Fact]
    public void Spheres_within_the_epsilon_of_touching_intersect()
    {
        var a = new PhysSphere(new Vector3(2.5203044f, -5.419566f, 3.4083924f), 1.4028636f);
        var b = new PhysSphere(new Vector3(3.7385254f, -5.965246f, 5.675843f), 1.2283262f);

        Assert.True(a.Intersects(b));
    }

    /// <summary><c>CSphere::collides_with_sphere</c> (11.6096 0x00537720): the client's squares miss by a hair where the float ones touched.</summary>
    [Fact]
    public void A_displacement_a_hair_beyond_the_radius_sum_does_not_collide()
    {
        Assert.False(PhysSphere.CollidesWithSphere(new Vector3(0.45546156f, -1.3662595f, 0.2883766f), 1.4687651f));
    }

    /// <summary><c>CSphere::sphere_intersects_ray</c> (11.6096 0x005384E0): the client's time (the float sums gave 3.203861203026884).</summary>
    [Fact]
    public void A_rays_time_to_a_sphere_is_the_clients()
    {
        var sphere = new PhysSphere(new Vector3(2.7754831f, -0.2443239f, -5.645198f), 0.4929117f);
        var ray = new Ray(new Vector3(4.846257f, 1.978568f, -3.5596006f), new Vector3(-0.55717146f, -0.6261828f, -0.5453944f), 3.597408f);

        Assert.True(sphere.SphereIntersectsRay(ray, out var time));
        Assert.Equal(BitConverter.DoubleToInt64Bits(3.2038621284668185), BitConverter.DoubleToInt64Bits(time));
    }

    /// <summary><c>CPolygon::point_in_polygon</c> (11.6096 0x00539AD0): one of an upright polygon's own corners is outside it, as the client rounds the edge normals.</summary>
    [Fact]
    public void A_corner_the_client_reads_as_outside_is_outside()
    {
        var polygon = new PhysPolygon(0,
        [
            new(44.338383f, 35.718067f, 5.0258923f), new(45.19276f, 32.893925f, 6.6552315f), new(45.711338f, 31.179773f, 5.4024053f),
            new(45.505505f, 31.86015f, 1.9170027f), new(45.120502f, 33.13278f, 1.4140055f), new(45.04233f, 33.391167f, 1.4034834f),
        ]);

        Assert.False(polygon.PointInPolygon(new Vector3(45.19276f, 32.893925f, 6.6552315f)));
    }

    /// <summary><c>CPolygon::polygon_hits_sphere_slow_but_sure</c> (11.6096 0x00539750): the client's contact point (the float projection gave x 13.560765).</summary>
    [Fact]
    public void A_spheres_contact_point_on_a_polygon_is_the_clients()
    {
        var polygon = new PhysPolygon(0,
        [
            new(10.775589f, -5.076562f, 19.168781f), new(11.079025f, -6.018065f, 16.816156f), new(11.786646f, -8.213671f, 15.21184f),
            new(13.377358f, -13.149333f, 16.734554f), new(13.56173f, -13.721402f, 17.666445f),
        ]);

        Assert.True(polygon.PolygonHitsSphereSlowButSure(new PhysSphere(new Vector3(13.2772045f, -13.809798f, 16.995686f), 0.48f), out var contact));
        AssertSame(new Vector3(13.560766f, -13.71841f, 16.995686f), contact);
    }

    /// <summary><c>CPolygon::find_crossed_edge</c> (11.6096 0x0053A040): the client's edge normal, made again from the stored edge (the float one differed in every component's last bit).</summary>
    [Fact]
    public void A_crossed_edges_normal_is_the_clients()
    {
        var polygon = new PhysPolygon(0,
        [
            new(1.681705f, 60.450436f, -15.655072f), new(1.2278839f, 60.011166f, -16.021961f), new(-1.5922759f, 57.28142f, -14.895411f),
            new(-1.4981345f, 57.372547f, -11.102431f), new(0.5306417f, 59.336277f, -9.901293f), new(2.0483236f, 60.805298f, -10.995814f),
            new(2.3061047f, 61.054817f, -11.503909f), new(2.5810277f, 61.320923f, -12.604768f),
        ]);
        var sphere = new PhysSphere(new Vector3(0.61593187f, 61.904053f, -15.057518f), 1.785709f);

        Assert.True(polygon.FindCrossedEdge(sphere, new Vector3(0.7341408f, -0.31888682f, 0.5994569f), out var normal));
        AssertSame(new Vector3(-0.6647473f, -0.6434344f, 0.3796093f), normal);
    }

    /// <summary>
    /// <c>CPolygon::adjust_sphere_to_plane</c> (11.6096 0x00538F50, the sweep's second stage): the client's centre and walk interpolation for a sphere
    /// moved back onto an upright wall (the float arithmetic gave -0.42000625).
    /// </summary>
    [Fact]
    public void A_sphere_moved_back_onto_a_wall_keeps_the_clients_interpolation()
    {
        var wall = new PhysPolygon(0, [new(-32.25f, 0f, 0f), new(-32.25f, 1f, 0f), new(-32.25f, 1f, 1f), new(-32.25f, 0f, 1f)]);
        var path = new Lifestone.Data.Physics.Transitions.SpherePath { WalkInterp = 0.6407528f };
        var sphere = new PhysSphere(new Vector3(-34.291096f, 36.5f, 4.5f), 1.4399184f);

        Assert.True(wall.AdjustSphereToPlane(path, ref sphere, new Vector3(0.3631419f, -0.06819034f, 0.119164735f)));
        AssertSame(new Vector3(-34.892273f, 36.61289f, 4.302724f), sphere.Center);
        Assert.Equal(BitConverter.SingleToInt32Bits(-0.42000628f), BitConverter.SingleToInt32Bits(path.WalkInterp));
    }

    private static void AssertSame(Vector3 expected, Vector3 actual)
    {
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.X), BitConverter.SingleToInt32Bits(actual.X));
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.Y), BitConverter.SingleToInt32Bits(actual.Y));
        Assert.Equal(BitConverter.SingleToInt32Bits(expected.Z), BitConverter.SingleToInt32Bits(actual.Z));
    }
}
