namespace Lifestone.Client.Session.Grounds;

/// <summary>What a run does with a ground drawn with its exit portals' cells walkable (<c>--exit-portal-cells</c>; <see cref="GroundSwitches.Refusal"/>).</summary>
public enum ExitPortalCellsMode
{
    /// <summary>The default: a ground drawn with its exit portals' cells walkable is refused, and a generated ground closes them.</summary>
    Closed,

    /// <summary>A ground drawn with its exit portals' cells walkable may be hunted.</summary>
    Clearance,
}

/// <summary>
/// What a generated ground does with an exit portal's cell (<c>--exit-portal-cells=closed|clearance</c>, closed by default; docs/session.md section 217.1, "Exit portals' cells"). closed: the cell is closed, and so is every walkable cell
/// the arrival reaches only through it. clearance: the cell stays walkable, and the walk keeps off the portal by the pilot's own portal clearance (<see cref="Movement.Wayfinding.PortalKeepOff.ClearanceMetres"/>); an emote exit's
/// cells stay closed either way. <c>tools\auto-ground.ps1 -ExitPortalCells clearance</c> generates a ground with it.
/// </summary>
public static class ExitPortalCells
{
    /// <summary>The option.</summary>
    public const string Option = SessionOptions.ExitPortalCellsOption;

    /// <summary>The value that keeps an exit portal's cell walkable.</summary>
    public const string ClearanceValue = "clearance";

    /// <summary>The value that closes it.</summary>
    public const string ClosedValue = "closed";

    /// <summary>The environment variable <c>tools\auto-ground.ps1</c> hands the generator the value by.</summary>
    public const string Variable = "LIFESTONE_AUTO_GROUND_EXIT_PORTAL_CELLS";

    /// <summary>The cells a generated ground closes as exits: every exit's (the draft's), or with <paramref name="clearance"/> the emote exits' alone.</summary>
    /// <param name="world">The draft's world.</param>
    /// <param name="clearance">True under <c>--exit-portal-cells=clearance</c>.</param>
    public static IReadOnlyList<uint> Closed(DraftWorld world, bool clearance)
    {
        ArgumentNullException.ThrowIfNull(world);
        return clearance ? world.EmoteExits.SelectMany(e => e.Cells).Distinct().Order().ToArray() : world.ExitCells;
    }

    /// <summary>The refusal's name for a profile drawn with it (<see cref="HuntingGround.ExitPortalCellsClearance"/>) on a run without the option (<see cref="GroundSwitches.Refusal"/>).</summary>
    public const string Refusal = "exit-portal-cells";

    /// <summary>True when <paramref name="value"/> is <see cref="ClearanceValue"/>.</summary>
    /// <param name="value">The option's or the variable's value, or null.</param>
    public static bool IsClearance(string? value) => string.Equals(value, ClearanceValue, StringComparison.Ordinal);
}
