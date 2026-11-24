using System.Numerics;
using Lifestone.Client.Effects;
using Lifestone.Data.Geometry;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The examine window's creature view, its camera fit, pure (<c>BasicCreatureExamineUI::Init</c>, 11.6096 0x004ABD40; docs/retail-ui.md section 23, "The re-ask, the creature view and the words"): the copy is turned to
/// <see cref="Heading"/>, its box is measured from its parts (<see cref="Measure"/>) and the camera is backed off along -Y until the box fits a 45-degree view (<see cref="Fit"/>).
/// </summary>
public static class ExamineViewCamera
{
    /// <summary>The copy's heading, degrees: <c>CPhysicsObj::set_heading(191.3679)</c> in <c>Init</c>, the value the paperdoll's <c>RedressCreature</c> (0x004A3F30) uses too (<see cref="PaperDollFigure.FigureHeading"/>).</summary>
    public const float Heading = PaperDollFigure.FigureHeading;

    /// <summary><c>Init</c>'s factor on the fitted height: 0.5 / tan(22.5°), the distance at which a 45-degree vertical angle shows a height of 1.</summary>
    public const float FitFactor = 1.2071068f;

    /// <summary><c>Init</c>'s share of the depth added to the distance.</summary>
    public const float DepthShare = 0.5f;

    /// <summary>Creature mode's field of view, radians: <c>CreatureMode::CreatureMode</c> (11.6096 0x00454430) sets <c>m_fFOVRadians</c> to π/4, and the examine viewport never asks for the SmartBox's.</summary>
    public const float FovRadians = PortalSpace.PortalSpaceScene.OwnFovRadians;

    /// <summary>
    /// <c>CPhysicsObj::GetBoundingBox</c> (0x00510910) through <c>CPartArray::GetBoundingBox</c> (0x00519A20): the box starts at the origin (the object's feet), and each drawn part's GfxObj box, scaled per axis by the part's scale,
    /// adds its eight corners taken through the part's frame (<c>BBox::ConvertToGlobal</c> 0x005B3490, <c>BBox::BuildBoundingBox</c> 0x005B2E20). A part with no GfxObj or no box adds nothing.
    /// </summary>
    public static BoundingBox Measure(ReadOnlySpan<PartDraw> draws, Func<uint, BoundingBox?> bounds)
    {
        ArgumentNullException.ThrowIfNull(bounds);
        var min = Vector3.Zero;
        var max = Vector3.Zero;
        foreach (var draw in draws)
        {
            if (draw.GfxObjId == 0 || bounds(draw.GfxObjId) is not { } box)
            {
                continue;
            }

            var lo = box.Min * draw.Scale;
            var hi = box.Max * draw.Scale;
            for (var corner = 0; corner < 8; corner++)
            {
                var local = new Vector3((corner & 1) != 0 ? hi.X : lo.X, (corner & 2) != 0 ? hi.Y : lo.Y, (corner & 4) != 0 ? hi.Z : lo.Z);
                var world = draw.Frame.LocalToGlobal(local);
                min = Vector3.Min(min, world);
                max = Vector3.Max(max, world);
            }
        }

        return new BoundingBox(min, max);
    }

    /// <summary>
    /// <c>Init</c>'s camera: with the box's width x, depth y and height z and the viewport's aspect a = height / width, the fitted height is z when z / x is at least a, else x × a; the distance is that height ×
    /// <see cref="FitFactor"/> + y × <see cref="DepthShare"/>; the camera is the box's centre (<c>BBox::GetCenter</c> 0x005B3840) moved back along -Y by the distance, looking along +Y. A viewport of no size gives the centre.
    /// </summary>
    public static Vector3 Fit(BoundingBox box, int viewportWidth, int viewportHeight)
    {
        var center = box.Center;
        if (viewportWidth <= 0 || viewportHeight <= 0)
        {
            return center;
        }

        var size = box.Size;
        var aspect = viewportHeight / (float)viewportWidth;
        var height = size.X > 0f && size.Z / size.X >= aspect ? size.Z : size.X * aspect;
        if (size.X <= 0f)
        {
            height = size.Z; // a box of no width: the ratio is infinite, so the height decides
        }

        var distance = (height * FitFactor) + (size.Y * DepthShare);
        return center with { Y = center.Y - distance };
    }
}
