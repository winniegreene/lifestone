using Lifestone.Client.Movement;
using Lifestone.Data.Motion;

namespace Lifestone.Client.Tests.Movement;

/// <summary>The spew-box lines of the movement notices (<see cref="MovementNoticeText"/>): the literals of <c>SetAutoRun</c>, <c>CommenceJump</c>, <c>DoJump</c> and <c>MovePlayer</c> (docs/retail-ui.md section 10.1).</summary>
public sealed class MovementNoticeTextTests
{
    [Theory]
    [InlineData(MovementNoticeKind.AutoRunOn, 0u, "AutoRun ON")]
    [InlineData(MovementNoticeKind.AutoRunOff, 0u, "AutoRun OFF")]
    [InlineData(MovementNoticeKind.JumpRefused, 0x24u, "You can't jump while in the air")]
    [InlineData(MovementNoticeKind.JumpRefused, 0x48u, "You can't jump from this position")]
    [InlineData(MovementNoticeKind.JumpRefused, 0x49u, "You're too loaded down to jump")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x3Eu, "You are too tired to move!")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x3Fu, "You can't crouch while in combat mode")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x40u, "You can't sit down while in combat mode")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x41u, "You can't lie down while in combat mode")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x42u, "You can't use chat emotes in combat mode")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x44u, "You can't use chat emotes from this position")]
    [InlineData(MovementNoticeKind.MotionRefused, 0x43u, null)] // no literal: the caller logs a named TODO
    [InlineData(MovementNoticeKind.JumpRefused, 0x3Eu, null)]
    public void Each_notice_has_retail_s_literal(MovementNoticeKind kind, uint error, string? text) =>
        Assert.Equal(text, MovementNoticeText.For(new MovementNotice(kind, (WeenieError)error, null)));

    [Fact]
    public void A_notice_that_carries_its_text_keeps_it() =>
        Assert.Equal("AutoRun ON", MovementNoticeText.For(new MovementNotice(MovementNoticeKind.AutoRunOn, WeenieError.None, "AutoRun ON")));
}
