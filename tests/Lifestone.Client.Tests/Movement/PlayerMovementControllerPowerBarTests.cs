using Lifestone.Client.Movement;
using static Lifestone.Client.Tests.Movement.MovementTestKit;
using Kind = Lifestone.Client.Tests.Movement.RecordingMovementSink.Kind;

namespace Lifestone.Client.Tests.Movement;

/// <summary>
/// The controller's jump bar told to the UI (<see cref="IPowerBarSource"/>; docs/retail-ui.md section 23.8.1): <c>CommenceJump</c>'s allowed charge begins it once, every <c>FinishJump</c> of a pending jump ends it once, and the
/// shared build's two retail hooks act on the jump.
/// </summary>
public sealed class PlayerMovementControllerPowerBarTests
{
    [Fact]
    public void An_allowed_charge_begins_the_bar_once_and_the_release_ends_it_once_with_the_level_the_charge_reached()
    {
        var (controller, _, _) = FlatController();
        var events = new List<bool>();
        controller.JumpBarChanged += events.Add;
        var now = Run(controller, 0.5);
        Assert.Equal(0f, controller.JumpBarLevel);

        controller.CommenceJump(now);
        Assert.Equal([true], events);
        Assert.True(controller.JumpCharging);
        controller.CommenceJump(now); // already pending: nothing
        Assert.Equal([true], events);

        now = Run(controller, 0.5);
        Assert.Equal((float)controller.Jump.GetPowerBarLevel(now, controller.Motion.Interpreted.CurrentStyle), controller.JumpBarLevel, 4);
        Assert.Equal(0.5f, controller.JumpBarLevel, 2);
        Assert.Equal(controller.Motion.Interpreted.CurrentStyle, controller.InterpretedStyle);

        controller.DoJump(now);
        Assert.Equal([true, false], events);
        Assert.False(controller.JumpCharging);
        Assert.Equal(0f, controller.JumpBarLevel);
        controller.DoJump(now); // nothing pending: nothing more
        Assert.Equal([true, false], events);
    }

    [Fact]
    public void A_refused_charge_begins_nothing()
    {
        var (controller, _, _) = FlatController(weenie: new TestPlayerWeenie { CanJumpNow = false });
        var events = new List<bool>();
        controller.JumpBarChanged += events.Add;
        var now = Run(controller, 0.5);
        controller.CommenceJump(now);
        controller.DoJump(now + 0.5);
        Assert.Empty(events);
    }

    [Fact]
    public void Losing_control_to_the_server_or_the_keyboard_focus_ends_a_pending_jumps_bar_once_and_none_without_one()
    {
        var (controller, _, _) = FlatController();
        var events = new List<bool>();
        controller.JumpBarChanged += events.Add;
        var now = Run(controller, 0.5);
        controller.LoseKeyboardFocus();
        controller.LoseControlToServer();
        Assert.Empty(events);

        controller.TakeControlFromServer();
        now = Run(controller, 0.2);
        controller.CommenceJump(now);
        controller.LoseKeyboardFocus();
        Assert.Equal([true, false], events);

        now = Run(controller, 0.2);
        controller.CommenceJump(now);
        controller.LoseControlToServer();
        Assert.Equal([true, false, true, false], events);
    }

    [Fact]
    public void The_shared_builds_stop_makes_the_release_jump_at_the_minimum_extent_and_its_restart_charges_from_then()
    {
        var (controller, sink, _) = FlatController();
        var now = Run(controller, 0.5);
        controller.CommenceJump(now);
        now = Run(controller, 0.5);
        controller.StopJumpBuild();
        Assert.Equal(0f, controller.JumpBarLevel);
        Assert.True(controller.JumpCharging); // the jump stays pending
        controller.DoJump(now);
        Assert.Equal(JumpCharge.MinJumpExtent, sink.Of(Kind.Jump).Single().Extent);

        var (other, otherSink, _) = FlatController();
        now = Run(other, 0.5);
        other.CommenceJump(now);
        now = Run(other, 0.5);
        other.RestartJumpBuild();
        now = Run(other, 0.25);
        Assert.Equal(0.25f, other.JumpBarLevel, 2);
        other.DoJump(now);
        Assert.Equal(0.25f, otherSink.Of(Kind.Jump).Single().Extent, 2);
    }
}
