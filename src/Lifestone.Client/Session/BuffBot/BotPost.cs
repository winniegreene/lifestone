using System.Numerics;
using Lifestone.Client.Movement;
using Lifestone.Client.Navigation;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.Motion;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>The two idle positions at Holtburg. Visitors still use the wider buff and workshop ranges.</summary>
internal sealed class BotPost
{
    // Koji's bearing to the lifestone (81.3304, 11.7974), rounded to the nearest degree.
    // Wren stands south, behind his right shoulder and clear of both side-facing summons.
    internal const float Heading = 50f;
    internal static readonly BotPost Koji = new("Koji's post", new(BuffBotWire.X, BuffBotWire.Y, BuffBotWire.Z));
    internal static readonly BotPost Wren = new("Wren's post", Koji.Frame.Origin - Vector3.UnitY * 2.5f);

    // Leave braking room inside the quarter-metre circle. Even on opposite edges the pair is 2-3 m apart.
    internal const float Radius = 0.25f;
    internal const float WalkRange = Radius / 2;
    internal CellFrame Frame { get; }
    internal TeleportDestination Destination { get; }

    private BotPost(string name, Vector3 point)
    {
        Frame = new(BuffBotWire.Cell, new AcFrame(point, PositionFrames.WithHeading(Quaternion.Identity, Heading)));
        Destination = new(name, [], new WorldLocation(name, new CellPosition(Frame.CellId, point), HasHeight: true,
            HeadingDegrees: Heading), nameof(BotPost));
    }

    internal bool Contains(CellFrame at)
    {
        var delta = at.Origin - Frame.Origin;
        return at.CellId == Frame.CellId && delta.X * delta.X + delta.Y * delta.Y <= Radius * Radius;
    }

    // An ordinary walk can finish facing any direction. Turn once the body settles, never during a server move.
    internal bool FaceWhenIdle(PlayerMovementController controller) =>
        Contains(controller.Position) && !controller.IsMovingTo && controller.IsStandingStill &&
        BotPortals.Off(PositionFrames.Heading(controller.Position.Orientation), Heading) > BotPortals.TurnToleranceDegrees &&
        controller.TurnToHeading(Heading);
}
