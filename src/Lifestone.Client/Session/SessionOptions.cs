using System.Net;
using Lifestone.Client.Options;
using Lifestone.Net.Session;
using Lifestone.Net.Sockets;

namespace Lifestone.Client.Session;

/// <summary>
/// The Session option group's values (docs/milestones/m2-plan.md §5.4; registered with their help in
/// <c>OptionCatalog.Session</c>), as the game's options and the headless host parse them (<see cref="Parse(IEnumerable{string})"/>)
/// and <see cref="SessionBootstrap.CreateLive"/> takes them.
/// </summary>
/// <remarks>
/// <list type="table">
/// <item><term>--play</term><description>Play mode: log in instead of exploring (owner decision D9; tools\play.ps1 passes it; the headless host always logs in).</description></item>
/// <item><term>--account=NAME</term><description>A key of secrets.json's <c>accounts</c>, else a username (D10). A name only.</description></item>
/// <item><term>--character=NAME</term><description>Enter the world with this character instead of stopping at the list.</description></item>
/// <item><term>--server=IP:PORT</term><description>ACE's login endpoint: a loopback IP literal (default 127.0.0.1:9000).</description></item>
/// <item><term>--record-session[=DIR]</term><description>Record the session (D48), to DIR or cache/sessions.</description></item>
/// <item><term>--session-budget-ms=X</term><description>Per-tick dispatch budget in milliseconds (default 2).</description></item>
/// <item><term>--retail-net</term><description>Retail's network behaviour where Lifestone deviates (D18).</description></item>
/// </list>
/// <para>No option takes a secret: <see cref="Account"/> names an entry of server\runtime\secrets.json, which the host
/// reads as bytes. The parser never repeats an <c>--account</c> or <c>--character</c> value in an error (a mistyped
/// option could have been given a password).</para>
/// </remarks>
public sealed record SessionOptions
{
    /// <summary>The default login endpoint of the bundled ACE: 127.0.0.1:9000 (server/versions.json network).</summary>
    public const int DefaultPort = 9000;

    /// <summary>The default per-tick dispatch budget, in milliseconds (the frame-budget table's session share).</summary>
    public const double DefaultBudgetMs = 2.0;

    /// <summary>The largest per-tick budget accepted, in milliseconds.</summary>
    public const double MaxBudgetMs = 100.0;

    /// <summary>The longest <c>--character</c> name accepted.</summary>
    public const int MaxCharacterNameLength = 64;

    /// <summary>The default folder for recordings, relative to the repository root (gitignored).</summary>
    public const string DefaultRecordDirectory = "cache/sessions";

    /// <summary>The longest account name ACE accepts (net's <see cref="AcCredentials.MaxAccountLength"/>).</summary>
    private const int AcCredentialsLimit = AcCredentials.MaxAccountLength;

    /// <summary>The play switch: log in instead of exploring (owner decision D9).</summary>
    public bool Play { get; init; }

    /// <summary>The account to log in with: a key of secrets.json's <c>accounts</c>, else a username; null for its
    /// <c>defaultAccount</c> (owner decision D10). A name only, never a password.</summary>
    public string? Account { get; init; }

    /// <summary>The character to enter automatically, by name; null to stop at the character list.</summary>
    public string? Character { get; init; }

    /// <summary>
    /// ACE's login endpoint, an IP literal on loopback (the world port is Port + 1). The session gate refuses anything
    /// else before a socket exists. A fresh copy per options instance.
    /// </summary>
    public IPEndPoint Server { get; init; } = new(IPAddress.Loopback, DefaultPort);

    /// <summary>True to record the session (owner decision D48: only on request; the headless host always records).</summary>
    public bool RecordSession { get; init; }

    /// <summary>Where the host writes recordings; null for its default (<see cref="DefaultRecordDirectory"/>).</summary>
    public string? RecordDirectory { get; init; }

    /// <summary>How long each tick may spend dispatching server messages, in milliseconds (the transport sweeps always run).</summary>
    public double BudgetMs { get; init; } = DefaultBudgetMs;

    /// <summary>
    /// True restores retail's network behaviour where Lifestone deviates (owner decision D18): the 140 s silence
    /// timeout, a single login attempt, no tail probe, arrival-order delivery.
    /// </summary>
    public bool RetailNet { get; init; }

    /// <summary>
    /// False for <c>--autopilot-player-rules=off</c> (M6 item 15; default on): the session's automation casts only spells that are on a spell bar and drinks only from the shortcut bar, as a person does
    /// (<see cref="GameSession.PlayerRules"/>). The option is listed with the autopilot's (OptionCatalog.Autopilot) and read here because the rule is the session's: every automated path passes it, not the autopilot's loop alone.
    /// </summary>
    public bool PlayerRules { get; init; } = true;

    /// <summary>The option that names <see cref="PlayerRules"/>.</summary>
    public const string PlayerRulesOption = "--autopilot-player-rules";

    /// <summary>
    /// <c>--walk-awareness=pinned|own</c> (M6 16 E1f; default own since M6 16 Q3): which awareness range the session's walks keep off a hostile creature (<see cref="Movement.Wayfinding.WalkAwareness"/>): the pinned range of its kind, else ACE's
    /// default, as before; or the kind's own range by the world database. The option is listed with the autopilot's (OptionCatalog.Autopilot) and read here because the setting is the session's: every walk of every host reads it from
    /// the session's object table.
    /// </summary>
    public Movement.Wayfinding.WalkAwarenessMode WalkAwareness { get; init; } = Movement.Wayfinding.WalkAwarenessMode.Own;

    /// <summary>The option that names <see cref="WalkAwareness"/>.</summary>
    public const string WalkAwarenessOption = "--walk-awareness";

    /// <summary>
    /// <c>--pilot[=on|off]</c> (default on; docs/wayfinding.md, "The ghost pilot"): the session's walks are planned on the ghost of her body and played back, and her
    /// physics steps on the steady step (<see cref="Movement.MovementOptions.SteadyStepSeconds"/>). Off: retail's stepping by the frames' own times, and the steerings before the pilot.
    /// </summary>
    public bool Pilot { get; init; } = true;

    /// <summary>
    /// <c>--pilot-doors[=on|off]</c> (default on; docs/wayfinding.md, "The pilot at doors"): with the pilot, a walk is piloted inside buildings and through their
    /// doorways too, and to a stop within reach of each shut door. Off: the doorway rules of the steerings before the pilot take every door.
    /// </summary>
    public bool PilotDoors { get; init; } = true;

    /// <summary>
    /// <c>--lever-doors[=on|off]</c> (default on; docs/wayfinding.md, "Lever doors"): a walk whose route crosses a shut door the player cannot Use goes to the door's lever, Uses it and walks
    /// through. Off: such a door stops the walk by name.
    /// </summary>
    public bool LeverDoors { get; init; } = true;

    /// <summary>The option that names <see cref="LeverDoors"/>.</summary>
    public const string LeverDoorsOption = "--lever-doors";

    /// <summary>
    /// <c>--building-legs[=on|off]</c> (default off; docs/wayfinding.md, "Jump and drop legs"): a walk to a building's room that no walk reaches, from the land or from the building's rooms, is given the jumps
    /// and drops her body makes into and through that building, server objects standing where they stand. Off: such a walk takes none.
    /// </summary>
    public bool BuildingLegs { get; init; }

    /// <summary>The option that names <see cref="BuildingLegs"/>.</summary>
    public const string BuildingLegsOption = "--building-legs";

    /// <summary>
    /// <c>--hop-use-reach=off|report|on</c> (default on; docs/wayfinding.md, "A portal off her level"): what a hop does when, after its seek, the portal stands more than a storey over or under her
    /// (<see cref="Movement.Wayfinding.PortalUseReach"/>). report: the line is logged and the Use is sent. on: the hop ends by name before the Use.
    /// </summary>
    public Movement.Wayfinding.HopUseReachMode HopUseReach { get; init; } = Movement.Wayfinding.HopUseReachMode.On;

    /// <summary>The option that names <see cref="HopUseReach"/>.</summary>
    public const string HopUseReachOption = "--hop-use-reach";

    /// <summary>
    /// <c>--travel-aggro=pull|report|off</c> (default pull; docs/session.md section 200): what a travel leg does with each creature's wake disc on its route (<see cref="Movement.Wayfinding.WalkAwareness.TravelAggro"/>,
    /// <c>TravelLegWakeReach.cs</c>). Read here because the setting is the session's, as <see cref="WalkAwareness"/> is.
    /// </summary>
    public Movement.Wayfinding.TravelAggroMode TravelAggro { get; init; } = Movement.Wayfinding.TravelAggroMode.Pull;

    /// <summary>The option that names <see cref="TravelAggro"/>.</summary>
    public const string TravelAggroOption = "--travel-aggro";

    /// <summary>
    /// <c>--plate-crossing=off|priced</c> (default off; docs/session.md section 217.4, "Plate crossings"): whether a walk may walk over a pressure plate it can neither go round nor jump, when the plate's worst touch on her is small
    /// (<see cref="Movement.Wayfinding.WalkAwareness.PlateCrossing"/>, <c>PlateCrossingPrice</c>).
    /// </summary>
    public Movement.Wayfinding.PlateCrossingMode PlateCrossing { get; init; } = Movement.Wayfinding.PlateCrossingMode.Off;

    /// <summary>The option that names <see cref="PlateCrossing"/>.</summary>
    public const string PlateCrossingOption = "--plate-crossing";

    /// <summary>
    /// <c>--walk-losing-group=cost|wall</c> (default cost; docs/session.md section 200.6): what a walk's reroute does with a group she does not take at once (<see cref="Movement.Wayfinding.WalkAwareness.LosingGroup"/>).
    /// wall: its discs are a wall to the planner, and with no way round the travel leg leaves by its retreat.
    /// </summary>
    public Movement.Wayfinding.LosingGroupMode LosingGroup { get; init; } = Movement.Wayfinding.LosingGroupMode.Cost;

    /// <summary>The option that names <see cref="LosingGroup"/>.</summary>
    public const string WalkLosingGroupOption = "--walk-losing-group";

    /// <summary>
    /// <c>--walk-group=off|report|on</c> (default off; docs/session.md section 196.1): whether the as-they-come rule reads the wake rule's one group verdict for a creature chasing her
    /// (<see cref="Movement.Wayfinding.WalkAwareness.WalkGroup"/>). report: a line where the two differ, nothing decided. on: a chaser of a group too many is never stood for alone.
    /// </summary>
    public Movement.Wayfinding.WalkGroupMode WalkGroup { get; init; } = Movement.Wayfinding.WalkGroupMode.Off;

    /// <summary>The option that names <see cref="WalkGroup"/>.</summary>
    public const string WalkGroupOption = "--walk-group";

    /// <summary>
    /// <c>--walk-portal-run=off|report|on</c> (docs/session.md section 196.6): whether a travel walk whose portal is under the limit of its route left runs on into it instead of stopping to fight
    /// (<see cref="Movement.Wayfinding.WalkAwareness.WalkPortalRun"/>). On by default, flipped by Dora's report and acting proof (options-report, options-report-own, options-on). report: a line where on would differ, nothing decided.
    /// </summary>
    public Movement.Wayfinding.WalkPortalRunMode WalkPortalRun { get; init; } = Movement.Wayfinding.WalkPortalRunMode.On;

    /// <summary>The option that names <see cref="WalkPortalRun"/>.</summary>
    public const string WalkPortalRunOption = "--walk-portal-run";

    /// <summary>
    /// <c>--leave-by-recall=off|on</c> (default off; docs/session.md section 217.4, "Leaving by recall"): whether a ground she leaves only by Lifestone Recall may be hunted. The ground checks read it from
    /// <see cref="Grounds.GroundSwitches.Laid"/>, which the session's start and the settings file lay.
    /// </summary>
    public bool LeaveByRecall { get; init; }

    /// <summary>The option that names <see cref="LeaveByRecall"/>.</summary>
    public const string LeaveByRecallOption = "--leave-by-recall";

    /// <summary>
    /// <c>--exit-portal-cells=closed|clearance</c> (default closed, and <c>no-go</c> is read as closed; docs/session.md section 217.1, "Exit portals' cells"): whether a ground drawn with its exit portal's cell walkable may be hunted
    /// (<see cref="Grounds.GroundSwitches.Laid"/>).
    /// </summary>
    public Grounds.ExitPortalCellsMode ExitPortalCells { get; init; } = Grounds.ExitPortalCellsMode.Closed;

    /// <summary>The option that names <see cref="ExitPortalCells"/>.</summary>
    public const string ExitPortalCellsOption = "--exit-portal-cells";

    /// <summary>The problems <see cref="Parse(IEnumerable{string})"/> found, one line each; the option keeps its default.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>
    /// Parses the Session group from the user arguments with the shared tokenizer (<see cref="CommandLineArgument"/>);
    /// other arguments are ignored here (the registry reports unknown ones). A value that does not parse is added to
    /// <see cref="Errors"/> and the option keeps its default.
    /// </summary>
    /// <param name="args">The user arguments (after <c>--</c>).</param>
    public static SessionOptions Parse(IEnumerable<string> args) => FromArguments(CommandLineArgument.ParseAll(args));

    /// <summary>Parses the Session group from arguments already split (see <see cref="Parse(IEnumerable{string})"/>).</summary>
    /// <param name="args">The user arguments.</param>
    public static SessionOptions FromArguments(IEnumerable<CommandLineArgument> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var o = new SessionOptions();
        var errors = new List<string>();
        foreach (var argument in args)
        {
            switch (argument.Name)
            {
                case "--play":
                    o = o with { Play = OptionValues.Switch(argument, errors, o.Play) };
                    break;
                case "--account":
                    o = o with { Account = Name(argument, errors, AcCredentialsLimit, "an account key or username", allowSpaces: false) ?? o.Account };
                    break;
                case "--character":
                    o = o with { Character = Name(argument, errors, MaxCharacterNameLength, "a character name", allowSpaces: true) ?? o.Character };
                    break;
                case "--server":
                    o = o with { Server = ServerEndPoint(argument, errors) ?? o.Server };
                    break;
                case "--record-session":
                    if (argument.HasValue && string.IsNullOrWhiteSpace(argument.Value))
                    {
                        errors.Add($"{argument.Name}: the folder is empty (give --record-session alone for {DefaultRecordDirectory})");
                    }
                    else
                    {
                        o = o with { RecordSession = true, RecordDirectory = argument.HasValue ? argument.Value : o.RecordDirectory };
                    }

                    break;
                case "--session-budget-ms":
                    var known = errors.Count;
                    var budget = OptionValues.Double(argument, errors, o.BudgetMs);
                    if (errors.Count == known && budget is > 0 and <= MaxBudgetMs)
                    {
                        o = o with { BudgetMs = budget };
                    }
                    else if (errors.Count == known)
                    {
                        errors.Add($"{argument.Name}: '{argument.Value}' is not more than 0 and at most {MaxBudgetMs} ms");
                    }

                    break;
                case "--retail-net":
                    o = o with { RetailNet = OptionValues.Switch(argument, errors, o.RetailNet) };
                    break;
                case PlayerRulesOption:
                    o = o with { PlayerRules = OptionValues.Switch(argument, errors, o.PlayerRules) };
                    break;
                case "--pilot":
                    o = o with { Pilot = OptionValues.Switch(argument, errors, o.Pilot) };
                    break;
                case "--pilot-doors":
                    o = o with { PilotDoors = OptionValues.Switch(argument, errors, o.PilotDoors) };
                    break;
                case LeverDoorsOption:
                    o = o with { LeverDoors = OptionValues.Switch(argument, errors, o.LeverDoors) };
                    break;
                case BuildingLegsOption:
                    o = o with { BuildingLegs = OptionValues.Switch(argument, errors, o.BuildingLegs) };
                    break;
                case HopUseReachOption:
                    o = o with { HopUseReach = OptionValues.Choice(argument, errors, o.HopUseReach, ("off", Movement.Wayfinding.HopUseReachMode.Off), ("report", Movement.Wayfinding.HopUseReachMode.Report), ("on", Movement.Wayfinding.HopUseReachMode.On)) };
                    break;
                case WalkAwarenessOption:
                    o = o with { WalkAwareness = OptionValues.Choice(argument, errors, o.WalkAwareness, ("pinned", Movement.Wayfinding.WalkAwarenessMode.Pinned), ("own", Movement.Wayfinding.WalkAwarenessMode.Own)) };
                    break;
                case TravelAggroOption:
                    o = o with { TravelAggro = OptionValues.Choice(argument, errors, o.TravelAggro, ("pull", Movement.Wayfinding.TravelAggroMode.Pull), ("report", Movement.Wayfinding.TravelAggroMode.Report), ("off", Movement.Wayfinding.TravelAggroMode.Off)) };
                    break;
                case PlateCrossingOption:
                    o = o with { PlateCrossing = OptionValues.Choice(argument, errors, o.PlateCrossing, ("off", Movement.Wayfinding.PlateCrossingMode.Off), (Grounds.PlateCrossingPrice.Priced, Movement.Wayfinding.PlateCrossingMode.Priced)) };
                    break;
                case WalkLosingGroupOption:
                    o = o with { LosingGroup = OptionValues.Choice(argument, errors, o.LosingGroup, ("cost", Movement.Wayfinding.LosingGroupMode.Cost), ("wall", Movement.Wayfinding.LosingGroupMode.Wall)) };
                    break;
                case WalkGroupOption:
                    o = o with { WalkGroup = OptionValues.Choice(argument, errors, o.WalkGroup, ("off", Movement.Wayfinding.WalkGroupMode.Off), ("report", Movement.Wayfinding.WalkGroupMode.Report), ("on", Movement.Wayfinding.WalkGroupMode.On)) };
                    break;
                case WalkPortalRunOption:
                    o = o with { WalkPortalRun = OptionValues.Choice(argument, errors, o.WalkPortalRun, ("off", Movement.Wayfinding.WalkPortalRunMode.Off), ("report", Movement.Wayfinding.WalkPortalRunMode.Report), ("on", Movement.Wayfinding.WalkPortalRunMode.On)) };
                    break;
                case LeaveByRecallOption:
                    o = o with { LeaveByRecall = OptionValues.Choice(argument, errors, o.LeaveByRecall, ("off", false), (Grounds.LeaveByRecall.OnValue, true)) };
                    break;
                case ExitPortalCellsOption:
                    o = o with { ExitPortalCells = OptionValues.Choice(argument, errors, o.ExitPortalCells, (Grounds.ExitPortalCells.ClosedValue, Grounds.ExitPortalCellsMode.Closed), ("no-go", Grounds.ExitPortalCellsMode.Closed), (Grounds.ExitPortalCells.ClearanceValue, Grounds.ExitPortalCellsMode.Clearance)) };
                    break;
            }
        }

        return o with { Errors = errors };
    }

    /// <summary>
    /// A name option's value: printable ASCII, 1 to <paramref name="maxLength"/> characters. On failure the error never
    /// repeats the value.
    /// </summary>
    private static string? Name(CommandLineArgument argument, List<string> errors, int maxLength, string what, bool allowSpaces)
    {
        var value = argument.Value.Trim();
        if (value.Length == 0)
        {
            errors.Add($"{argument.Name}: needs {what} (--name=VALUE)");
            return null;
        }

        if (value.Length > maxLength || !value.All(c => c is > ' ' and <= '~' || (allowSpaces && c == ' ')))
        {
            errors.Add($"{argument.Name}: the value is not {what} (1 to {maxLength} printable ASCII characters{(allowSpaces ? string.Empty : ", no spaces")}); it is not shown");
            return null;
        }

        return value;
    }

    /// <summary><c>--server</c>: a loopback IP literal and a port (net's <see cref="LoopbackPolicy.TryParse"/>), not the last port.</summary>
    private static IPEndPoint? ServerEndPoint(CommandLineArgument argument, List<string> errors)
    {
        if (!LoopbackPolicy.TryParse(argument.Value, out var endPoint, out var error))
        {
            errors.Add($"{argument.Name}: {error}");
            return null;
        }

        if (endPoint.Port >= IPEndPoint.MaxPort)
        {
            errors.Add($"{argument.Name}: the port must be at most {IPEndPoint.MaxPort - 1} (ACE's world port is the login port + 1)");
            return null;
        }

        return endPoint;
    }
}
