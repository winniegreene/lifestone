namespace Lifestone.Client.Session.Autopilot;

/// <summary>The <c>indoor_target_band</c> setting of her settings file: whether a dungeon's pick skips a creature above her level plus the rung's <c>target_margin</c>, as an outdoor ground's does.</summary>
public enum IndoorTargetBandMode : byte
{
    /// <summary>Today's rule: a dungeon's pick takes every target of the ground at any level.</summary>
    Off,

    /// <summary>Today's rule acts; one line names the creatures the margin would skip.</summary>
    Report,

    /// <summary>The margin bands a dungeon's pick.</summary>
    On,
}
