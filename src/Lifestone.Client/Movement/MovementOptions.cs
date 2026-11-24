namespace Lifestone.Client.Movement;

/// <summary>
/// The player's movement settings that retail reads from the character's options rather than from the keys: what
/// <see cref="PlayerMovementController"/> needs besides its physics object and its sink.
/// </summary>
/// <remarks>Fields may be added (init-only); none is removed or renamed.</remarks>
public sealed record MovementOptions
{
    /// <summary>The defaults: walking unless the run key is held.</summary>
    public static MovementOptions Default { get; } = new();

    /// <summary>
    /// Retail <c>ACCmdInterp::UITogglesRun</c> (11.4186 0x0058B180, 11.6096 0x0058BFB0), the character option
    /// <c>PlayerModule::ToggleRun</c> (player option 10): when true the player runs by default and the run key walks
    /// (<c>CommandInterpreter::SetHoldRun</c> gives the motion interpreter the run key XOR this option).
    /// </summary>
    /// <remarks>
    /// False by default. A logged-in character's value comes from its options in PlayerDescription; the game passes it at
    /// the rig's build and again on each change (<see cref="PlayerMovementController.SetRunByDefault"/>).
    /// </remarks>
    public bool RunByDefault { get; init; }

    /// <summary>
    /// The player's steady physics step in seconds, or 0 (the default) for none. With one, the controller steps physics on its own clock's multiples of it, so every
    /// step is this long whatever the host's frames are: at 60 frames a second two frames are 1/30 s to the last bit and retail's 30 Hz gate lets physics run every
    /// second or third frame by the clock's rounding. A step the ghost pilot planned is then the step the body takes (docs/wayfinding.md, "The ghost pilot").
    /// Just over 1/30 s (<see cref="SteadyStep"/>), so the gate always passes it. Not retail: Lifestone's own.
    /// </summary>
    public double SteadyStepSeconds { get; init; }

    /// <summary>The steady step a host uses: 0.034 s, the first millisecond-and-a-bit above retail's 1/30 s gate.</summary>
    public const double SteadyStep = 0.034;

    /// <summary>
    /// With a steady step, for a player a server answers: how many physics steps after the player reports its position the server's echo of that report
    /// constrains it (<c>PlayerMovementController.Apply</c>, <c>ConstrainTo</c>), or 0 (the default) to constrain when the echo arrives, as retail does, a
    /// frame or more later as the network has it. Held to this step, the step the leash is reset on is known before it is taken, and the ghost of her body
    /// (docs/physics.md section 17) is leashed as she will be. An echo that arrives later constrains at once. A body no server answers (the rigs) leaves it 0:
    /// its ghost would wait for echoes that never come. Not retail: Lifestone's own.
    /// </summary>
    public int EchoDelaySteps { get; init; }

    /// <summary>The echo's hold a host uses: 5 steps of 0.034 s, 0.17 s.</summary>
    public const int EchoDelay = 5;
}
