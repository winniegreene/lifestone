using Lifestone.Data.Motion;

namespace Lifestone.Client.Movement;

/// <summary>
/// The line retail prints for a movement notice (text type 26, which only the spew box shows; docs/retail-ui.md section 10.1). Every line is a literal of the code that refuses, not a
/// WeenieErrorText entry: <c>CommandInterpreter::SetAutoRun</c> (11.6096 0x006B5790), <c>ClientCombatSystem::CommenceJump</c> (0x0056BCD0) and <c>DoJump</c> (0x0056BE50), and
/// <c>CommandInterpreter::MovePlayer</c> (0x006B4E80), whose static strings <c>too_tired</c>, <c>cant_crouch_combat</c>, <c>cant_sit_combat</c>, <c>cant_lie_down_combat</c>,
/// <c>cant_emote_combat</c>, <c>cant_emote_position</c>, <c>cant_jump_load</c>, <c>cant_jump_in_air</c> and <c>cant_jump_position</c> hold them.
/// </summary>
public static class MovementNoticeText
{
    /// <summary>The line of <paramref name="notice"/>, or null when retail prints none for it (an unknown code: the caller logs a named TODO).</summary>
    public static string? For(in MovementNotice notice)
    {
        if (notice.Text is { } literal)
        {
            return literal;
        }

        return notice.Kind switch
        {
            MovementNoticeKind.AutoRunOn => "AutoRun ON",
            MovementNoticeKind.AutoRunOff => "AutoRun OFF",
            MovementNoticeKind.JumpRefused => notice.Error switch
            {
                WeenieError.CantJumpLoadedDown => "You're too loaded down to jump",
                WeenieError.YouCantJumpWhileInTheAir => "You can't jump while in the air",
                WeenieError.YouCantJumpFromThisPosition => "You can't jump from this position",
                _ => null,
            },
            MovementNoticeKind.MotionRefused => (uint)notice.Error switch
            {
                0x3E => "You are too tired to move!",
                0x3F => "You can't crouch while in combat mode",
                0x40 => "You can't sit down while in combat mode",
                0x41 => "You can't lie down while in combat mode",
                0x42 => "You can't use chat emotes in combat mode",
                0x44 => "You can't use chat emotes from this position",
                _ => null,
            },
            _ => null,
        };
    }
}
