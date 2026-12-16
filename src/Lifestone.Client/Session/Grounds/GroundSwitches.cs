using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Options;

namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// What a run has of the three switches a ground can ask of it: <c>--leave-by-recall</c>, <c>--exit-portal-cells</c> and <c>--plate-crossing</c> (docs/session.md section 217.4). A hand profile or a generated ground's
/// proof names what the ground needs, and <see cref="Refusal"/> says by name why a run without it may not hunt the ground. The values are the session options' (<see cref="SessionOptions"/>), laid once at the session's
/// start and again when the settings file is read (<see cref="Laid"/>); no check reads the process's command line.
/// </summary>
/// <param name="LeaveByRecallOn">True under <c>--leave-by-recall=on</c>: a ground she leaves only by Lifestone Recall may be hunted.</param>
/// <param name="ExitCells">Whether a ground drawn with its exit portals' cells walkable may be hunted (<see cref="ExitPortalCellsMode.Clearance"/>).</param>
/// <param name="Plates">Whether a ground whose walk proof crossed priced plates may be hunted (<see cref="PlateCrossingMode.Priced"/>).</param>
public sealed record GroundSwitches(bool LeaveByRecallOn, ExitPortalCellsMode ExitCells, PlateCrossingMode Plates)
{
    /// <summary>The refusal's name for a proof that crossed priced plates.</summary>
    public const string PlateCrossingRefusal = "TODO(auto-ground-plate-crossing)";

    /// <summary>The switches of a run that was given none: the options' own defaults.</summary>
    public static GroundSwitches Defaults { get; } = Of(new SessionOptions());

    private static GroundSwitches _laid = Defaults;

    /// <summary>The switches the run holds now: the session's start, then the settings file's (<see cref="Lay"/>). Every ground check reads them here.</summary>
    public static GroundSwitches Laid => Volatile.Read(ref _laid);

    /// <summary>Lays the run's switches.</summary>
    /// <param name="switches">The values the checks read from now on.</param>
    public static void Lay(GroundSwitches switches)
    {
        ArgumentNullException.ThrowIfNull(switches);
        Volatile.Write(ref _laid, switches);
    }

    /// <summary>The switches of parsed session options.</summary>
    /// <param name="options">The session's options.</param>
    public static GroundSwitches Of(SessionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new(options.LeaveByRecall, options.ExitPortalCells, options.PlateCrossing);
    }

    /// <summary>The switches the arguments give (the last word on each wins; a bad word keeps the default).</summary>
    /// <param name="arguments">The run's arguments, as parsed.</param>
    public static GroundSwitches Of(IEnumerable<CommandLineArgument> arguments) => Of(SessionOptions.FromArguments(arguments));

    /// <summary>
    /// Why a run with these switches may not hunt <paramref name="ground"/>, or null: a profile left only by Lifestone Recall (<see cref="HuntingGround.LeaveByRecallPlates"/>) or a proof that names such plates
    /// (<see cref="HuntingGround.ProofRecallPlates"/>) needs <see cref="LeaveByRecallOn"/>; a profile drawn with its exit portals' cells walkable (<see cref="HuntingGround.ExitPortalCellsClearance"/>) needs
    /// <see cref="ExitPortalCellsMode.Clearance"/>; a proof that crossed priced plates (<see cref="HuntingGround.ProofPlateCrossings"/>) needs <see cref="PlateCrossingMode.Priced"/>. Each is refused by name, never walked silently.
    /// </summary>
    /// <param name="ground">The profile.</param>
    public string? Refusal(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (!LeaveByRecallOn && ground.LeaveByRecallPlates.Count > 0)
        {
            return $"{LeaveByRecall.Refusal}: '{ground.Key}' is left only by Lifestone Recall (the pressure plate(s) {string.Join(", ", ground.LeaveByRecallPlates.Select(p => $"0x{p:X8}"))} cut the walk back to its arrival), under {LeaveByRecall.Option}={LeaveByRecall.OnValue}, which this run does not have";
        }

        if (ground.ExitPortalCellsClearance && ExitCells != ExitPortalCellsMode.Clearance)
        {
            return $"{ExitPortalCells.Refusal}: '{ground.Key}' walks an exit portal's cell and keeps off the portal by its clearance, under {ExitPortalCells.Option}={ExitPortalCells.ClearanceValue}, which this run does not have";
        }

        if (ground.ProofPlateCrossings.Count > 0 && Plates != PlateCrossingMode.Priced)
        {
            return $"{PlateCrossingRefusal}: its walk proof crosses the priced plate(s) {string.Join(", ", ground.ProofPlateCrossings)} under {PlateCrossingPrice.Option}={PlateCrossingPrice.Priced}, which this run does not have";
        }

        return ground.ProofRecallPlates.Count > 0 && !LeaveByRecallOn
            ? $"{LeaveByRecall.Refusal}: a pressure plate's wall alone ({string.Join(", ", ground.ProofRecallPlates)}) stops its walk back from the hold spot to the arrival, so she leaves it only by Lifestone Recall, under {LeaveByRecall.Option}={LeaveByRecall.OnValue}, which this run does not have"
            : null;
    }
}
