namespace Lifestone.Client.RetailUi.Panels;

/// <summary>What Escape in the world does (<see cref="WorldEscapeRules.Decide"/>).</summary>
public enum WorldEscapeStep
{
    /// <summary>The jump bar is charging: the jump finishes (<c>ACCmdInterp::FinishJump</c> 11.6096 0x0058C000).</summary>
    FinishJump,

    /// <summary>An element has the focus and gives it up (<c>UIElement::RelinquishFocus</c> 0x00461EC0).</summary>
    RelinquishFocus,

    /// <summary>A target mode ends (<c>ClientUISystem::SetTargetMode(0)</c>).</summary>
    EndTargetMode,

    /// <summary>The selection clears.</summary>
    ClearSelection,

    /// <summary>The gameplay options page shows or hides (<c>DoVisibilityToggleAction(0x1000001B)</c>).</summary>
    ToggleGameplayOptions,

    /// <summary>The player stops (<c>CommandInterpreter::StopCompletely</c> 0x006B4A90).</summary>
    StopCompletely,
}

/// <summary>The state Escape's chain reads.</summary>
/// <param name="JumpCharging">The jump bar is charging (<c>ClientCombatSystem::GetJumpPowerLevel</c> above 0).</param>
/// <param name="FocusHeld">An element has the focus.</param>
/// <param name="StandingStill"><c>CommandInterpreter::IsStandingStill</c>.</param>
/// <param name="RepeatAttack"><c>ClientCombatSystem::RepeatAttackInProgress</c> (the AutoRepeatAttack option and an attack or the combat bar under way).</param>
/// <param name="TargetMode">A target mode is on.</param>
/// <param name="Selected">An object is selected.</param>
public readonly record struct WorldEscapeState(bool JumpCharging, bool FocusHeld, bool StandingStill, bool RepeatAttack, bool TargetMode, bool Selected);

/// <summary>What Escape does and says.</summary>
/// <param name="Step">The step taken.</param>
/// <param name="Interrupted">"Action interrupted" shows (the player was moving).</param>
/// <param name="AbortAttack">The automatic attack is aborted (<c>ClientCombatSystem::AbortAutomaticAttack</c> 0x0056BBD0).</param>
/// <param name="Taken">The key is taken; when false the router's handlers hear it too.</param>
public readonly record struct WorldEscapeVerdict(WorldEscapeStep Step, bool Interrupted, bool AbortAttack, bool Taken);

/// <summary>
/// Escape (action 0x27 of map 0x10000009) in the world: the chain of <c>ClientUISystem::OnAction</c> (11.6096 0x00565930), docs/retail-ui.md section 10.1.
/// </summary>
public static class WorldEscapeRules
{
    /// <summary>The line a moving player's Escape prints (text type 26, the spew box).</summary>
    public const string InterruptedText = "Action interrupted";

    /// <summary>
    /// The jump first, then the focus; standing still with no automatic attack under way, the target mode, else the selection, else the gameplay options page; otherwise the player stops,
    /// "Action interrupted" when it was moving, the automatic attack aborted when one was under way, and the key not taken.
    /// </summary>
    public static WorldEscapeVerdict Decide(in WorldEscapeState s)
    {
        if (s.JumpCharging)
        {
            return new(WorldEscapeStep.FinishJump, false, false, true);
        }

        if (s.FocusHeld)
        {
            return new(WorldEscapeStep.RelinquishFocus, false, false, true);
        }

        if (s.StandingStill && !s.RepeatAttack)
        {
            var step = s.TargetMode ? WorldEscapeStep.EndTargetMode : s.Selected ? WorldEscapeStep.ClearSelection : WorldEscapeStep.ToggleGameplayOptions;
            return new(step, false, false, true);
        }

        return new(WorldEscapeStep.StopCompletely, !s.StandingStill, s.RepeatAttack, false);
    }
}
