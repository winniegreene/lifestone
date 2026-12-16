using System.Net;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Credentials;
using Lifestone.Client.Session.Recording;
using Lifestone.Data.Dat;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Session;
using Lifestone.Net.Sockets;
using Lifestone.Net.Taps;

namespace Lifestone.Client.Session;

/// <summary>
/// Creates live sessions for both hosts (the Godot session host and the headless host): the one product caller of the
/// network session's factory (ArchitectureTests pin this file), so the gates below cannot be skipped by either host.
/// </summary>
public static class SessionBootstrap
{
    /// <summary>The runner name the gates log.</summary>
    internal const string Runner = "SessionBootstrap.CreateLive";

    /// <summary>What needs the language dat, for <see cref="DatSet.RequireLocal"/>'s message.</summary>
    internal const string LanguageDatFeature = "Logging in (the data check reports its iteration)";

    /// <summary>
    /// Creates a live session against the bundled ACE, ready to log in (<see cref="GameSession.Actions"/>'s
    /// <c>Login</c>): it returns in phase <c>Idle</c>, with no socket open yet.
    /// </summary>
    /// <remarks>
    /// <para>Checks, in this order, before anything touches the network; each refusal logs one WARNING naming this
    /// runner and the reason, then throws:</para>
    /// <list type="number">
    /// <item><b>Loopback.</b> <paramref name="options"/>' server must be a loopback IP literal (<see cref="LoopbackGate"/>
    /// over net's <c>LoopbackPolicy</c>). A refusal throws <see cref="LoopbackRequiredException"/> (an
    /// <see cref="InvalidOperationException"/>).</item>
    /// <item><b>Mod ready.</b> <paramref name="pidsJson"/> (server/runtime/pids.json, as bytes) must say
    /// <c>ace.modReady</c>: ACE's first account would otherwise be promoted to Admin (owner decision D11). A refusal
    /// throws <see cref="BackendNotReadyException"/> (an <see cref="InvalidOperationException"/>) naming the fix.</item>
    /// <item><b>Language dat.</b> <paramref name="dats"/> must have client_local_English.dat (the data check reports its
    /// iteration; <see cref="DatSet.RequireLocal"/> throws <see cref="InvalidOperationException"/>).</item>
    /// <item><b>Account.</b> <paramref name="secretsJson"/> (server/runtime/secrets.json, as bytes, schema 1 or 2) must
    /// hold the account <see cref="SessionOptions.Account"/> names, or its default account when null
    /// (<see cref="PlayAccounts"/>; the headless host passes <c>test</c> when no <c>--account</c> was given). The password
    /// is copied into the session's credentials and never becomes a string; a refusal throws
    /// <see cref="PlayAccountException"/> (an <see cref="InvalidOperationException"/>) naming keys and usernames only.</item>
    /// </list>
    /// <para>Then the network session is created (net's <c>AcSession.Create</c>: no socket until the login) with the
    /// data-check iterations from <c>dats.Iterations</c> (the language dat's is the Local one), never hard-coded; the
    /// session clock's time source; net's log adapted to <paramref name="log"/> under the category <c>net</c>; and, with
    /// <see cref="SessionOptions.RetailNet"/>, retail's timeouts, a single login attempt, no tail probe and arrival order
    /// (owner decision D18). The session keeps the credentials (a zeroable <see cref="char"/> array) until it is disposed,
    /// so <see cref="GameSession.Reconnect"/> needs no secret; the host should zero its own copy of
    /// <paramref name="secretsJson"/> after the call.</para>
    /// </remarks>
    /// <param name="options">The Session option group's values.</param>
    /// <param name="secretsJson">The bytes of server/runtime/secrets.json, which the host read.</param>
    /// <param name="pidsJson">The bytes of server/runtime/pids.json, which the host read.</param>
    /// <param name="dats">The opened dats.</param>
    /// <param name="time">The session clock's time source (<see cref="TimeProvider.System"/> in the hosts).</param>
    /// <param name="log">Where the session (and, under the category <c>net</c>, the network session) logs.</param>
    /// <param name="recording">Where to write the session recording (.lsrec), or null for none. The host opens and
    /// disposes it, after disposing the session.</param>
    /// <param name="recordingHeader">The recording's header (who records, the scenario, the ACE commit), or null for a
    /// default one (runner <c>session</c>); its iterations are filled in from the dats when absent.</param>
    /// <returns>The session.</returns>
    public static GameSession CreateLive(
        SessionOptions options,
        ReadOnlySpan<byte> secretsJson,
        ReadOnlySpan<byte> pidsJson,
        DatSet dats,
        TimeProvider time,
        ILogSink log,
        Stream? recording,
        RecordingHeader? recordingHeader = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(dats);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);
        var session = CreateLiveWith(options, secretsJson, pidsJson, () => LanguageIterations(dats), time, log, recording, socketFactory: null, recordingHeader);
        session.UseSpellsFrom(dats); // the cast tracker's SpellTable (read at the first cast)
        return session;
    }

    /// <summary>
    /// <see cref="CreateLive"/> with the dat check as a function, the network session's socket factory (null: the
    /// loopback UDP socket) and, for tests, the network session itself: the S8 test passes a socket-factory spy that must
    /// never be invoked for a refused endpoint, and the session tests pass a scripted network session.
    /// </summary>
    /// <param name="options">The Session option group's values.</param>
    /// <param name="secretsJson">The bytes of secrets.json.</param>
    /// <param name="pidsJson">The bytes of pids.json.</param>
    /// <param name="iterations">Checks the language dat and returns the data check's iterations (gate 3).</param>
    /// <param name="time">The session clock's time source.</param>
    /// <param name="log">Where the session logs.</param>
    /// <param name="recording">Where to write the recording, or null.</param>
    /// <param name="socketFactory">The network session's socket factory, or null for the default.</param>
    /// <param name="recordingHeader">The recording's header, or null for the default.</param>
    /// <param name="networkFactory">Creates the network session from its options, sink and tap; null for net's
    /// <c>AcSession.Create</c>.</param>
    /// <param name="credentialsObserver">Tests only: sees the credentials the session will hold, as soon as the account
    /// gate made them, so a test can check they are zeroed when the creation fails. Null in the hosts.</param>
    internal static GameSession CreateLiveWith(
        SessionOptions options,
        ReadOnlySpan<byte> secretsJson,
        ReadOnlySpan<byte> pidsJson,
        Func<DddIterations> iterations,
        TimeProvider time,
        ILogSink log,
        Stream? recording,
        Func<IPEndPoint, IDatagramSocket>? socketFactory,
        RecordingHeader? recordingHeader = null,
        Func<AcSessionOptions, IAcSessionSink, IRawMessageTap, IAcSession>? networkFactory = null,
        Action<AcCredentials>? credentialsObserver = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(iterations);
        ArgumentNullException.ThrowIfNull(time);
        ArgumentNullException.ThrowIfNull(log);

        // 1. Loopback, before anything else; nothing below runs for a refused endpoint (S8).
        var server = LoopbackGate.Require(options.Server, Runner, log);

        // 2. The Lifestone server mod is ready (D11).
        var backend = BackendReadiness.Require(pidsJson, Runner, log);

        // 3. The language dat, whose iteration the data check reports.
        DddIterations ddd;
        try
        {
            ddd = iterations();
        }
        catch (InvalidOperationException e)
        {
            log.Warn(SessionLog.Category, $"language dat: {Runner} refused: {e.Message}", new LogField("runner", Runner));
            throw;
        }

        // 4. The account.
        AcCredentials credentials;
        try
        {
            credentials = PlayAccounts.Parse(secretsJson, AccountChoice.FromOption(options.Account, AccountChoice.Default));
        }
        catch (PlayAccountException e)
        {
            log.Warn(SessionLog.Category, $"account: {Runner} refused: {e.Message}", new LogField("runner", Runner));
            throw;
        }

        try
        {
            credentialsObserver?.Invoke(credentials);
            log.Info(
                SessionLog.Category,
                "live session gates passed",
                new LogField("server", server),
                new LogField("account", credentials.Account),
                new LogField("mod", backend.ModVersion),
                new LogField("dats", $"p{ddd.Portal}-c{ddd.Cell}-l{ddd.Language}"),
                new LogField("recording", recording is not null),
                new LogField("sockets", socketFactory is null ? "loopback-udp" : "injected"));

            var netOptions = NetworkOptions(options, server, ddd, time, log, socketFactory);
            var create = networkFactory ?? CreateNetworkSession;
            var header = recordingHeader ?? new RecordingHeader { Runner = GameSession.DefaultRunner, CreatedUtc = time.GetUtcNow() };
            if (header.Iterations is null)
            {
                header = header with { Iterations = new DatIterations(ddd.Portal, ddd.Cell, ddd.Language, ddd.HighRes) };
            }

            var session = GameSession.CreateLive(
                new LiveSessionSetup(
                    server,
                    credentials,
                    (sink, tap) => create(netOptions, sink, tap),
                    TimeSpan.FromMilliseconds(options.BudgetMs),
                    recording,
                    header),
                time,
                log);
            session.PlayerRules = options.PlayerRules; // M6 15: --autopilot-player-rules (on by default)
            session.State.Objects.WalkAwareness.Mode = options.WalkAwareness; // M6 16 E1f: --walk-awareness (own by default since M6 16 Q3)
            session.State.Objects.WalkAwareness.TravelAggro = options.TravelAggro; // --travel-aggro (pull by default)
            session.State.Objects.WalkAwareness.PlateCrossing = options.PlateCrossing; // --plate-crossing (off by default)
            session.State.Objects.WalkAwareness.LosingGroup = options.LosingGroup; // --walk-losing-group (cost by default)
            session.State.Objects.WalkAwareness.WalkGroup = options.WalkGroup; // --walk-group (off by default)
            session.State.Objects.WalkAwareness.WalkPortalRun = options.WalkPortalRun; // --walk-portal-run (on by default)
            session.State.Objects.WalkAwareness.GhostPilot = options.Pilot; // --pilot (on by default)
            session.State.Objects.WalkAwareness.GhostPilotDoors = options.PilotDoors; // --pilot-doors (on by default)
            session.State.Objects.WalkAwareness.LeverDoors = options.LeverDoors; // --lever-doors (on by default)
            session.State.Objects.WalkAwareness.BuildingLegs = options.BuildingLegs; // --building-legs (off by default)
            session.State.Objects.WalkAwareness.HopUseReach = options.HopUseReach; // --hop-use-reach (on by default)
            Grounds.GroundSwitches.Lay(Grounds.GroundSwitches.Of(options)); // --leave-by-recall, --exit-portal-cells and --plate-crossing, which the ground checks read (off, no-go and off by default)
            log.Info(
                SessionLog.Category,
                "live session created: idle, no socket until the login",
                new LogField("retailNet", options.RetailNet),
                new LogField("playerRules", options.PlayerRules),
                new LogField("budgetMs", options.BudgetMs));
            if (options.TravelAggro != Movement.Wayfinding.TravelAggroMode.Pull)
            {
                log.Info(SessionLog.Category, TravelAggroLine(options.TravelAggro));
            }

            if (options.LosingGroup != Defaults.LosingGroup)
            {
                log.Info(SessionLog.Category, WalkLosingGroupLine(options.LosingGroup));
            }

            if (options.WalkGroup != Movement.Wayfinding.WalkGroupMode.Off)
            {
                log.Info(SessionLog.Category, WalkGroupLine(options.WalkGroup));
            }

            if (options.WalkPortalRun != Movement.Wayfinding.WalkPortalRunMode.On)
            {
                log.Info(SessionLog.Category, WalkPortalRunLine(options.WalkPortalRun));
            }

            if (options.WalkAwareness != Defaults.WalkAwareness)
            {
                log.Info(SessionLog.Category, WalkAwarenessLine(options.WalkAwareness));
            }

            if (options.HopUseReach != Defaults.HopUseReach)
            {
                log.Info(SessionLog.Category, HopUseReachLine(options.HopUseReach));
            }

            if (options.LeverDoors != Defaults.LeverDoors)
            {
                log.Info(SessionLog.Category, LeverDoorsLine(options.LeverDoors));
            }

            if (options.BuildingLegs != Defaults.BuildingLegs)
            {
                log.Info(SessionLog.Category, BuildingLegsLine(options.BuildingLegs));
            }

            if (options.PlateCrossing != Defaults.PlateCrossing)
            {
                log.Info(SessionLog.Category, PlateCrossingLine(options.PlateCrossing));
            }

            if (options.LeaveByRecall != Defaults.LeaveByRecall)
            {
                log.Info(SessionLog.Category, LeaveByRecallLine(options.LeaveByRecall));
            }

            if (options.ExitPortalCells != Defaults.ExitPortalCells)
            {
                log.Info(SessionLog.Category, ExitPortalCellsLine(options.ExitPortalCells));
            }

            return session;
        }
        catch
        {
            credentials.Dispose();
            throw;
        }
    }

    /// <summary>The options' own defaults, which the lines below name; read from the options record, not typed again.</summary>
    private static readonly SessionOptions Defaults = new();

    /// <summary>The log line of a <c>--travel-aggro</c> value: said at the start for one that is not the default, and by the host when the settings file changes it.</summary>
    internal static string TravelAggroLine(Movement.Wayfinding.TravelAggroMode mode) =>
        $"travel aggro: --travel-aggro={Word(mode)}: {mode switch
        {
            Movement.Wayfinding.TravelAggroMode.Off => "the travel legs read no wake disc (the run past as before)",
            Movement.Wayfinding.TravelAggroMode.Report => "the travel legs plan round the wake discs and log it, and decide nothing by it",
            _ => "the travel legs plan round the wake discs, pull a group she takes and walk round one she does not",
        }} (the default is {Word(Defaults.TravelAggro)})";

    /// <summary>The log line of a <c>--walk-portal-run</c> value.</summary>
    internal static string WalkPortalRunLine(Movement.Wayfinding.WalkPortalRunMode mode) =>
        $"walk portal run: --walk-portal-run={Word(mode)}: {mode switch
        {
            Movement.Wayfinding.WalkPortalRunMode.Off => "a travel walk stops to fight what chases or attacks her however near its portal is",
            Movement.Wayfinding.WalkPortalRunMode.Report => "the travel legs log where they would run on into the portal (walk-portal-run-shadow:), and decide nothing by it",
            _ => "a travel walk whose portal is near runs on into it instead of stopping to fight",
        }} (the default is {Word(Defaults.WalkPortalRun)})";

    /// <summary>The log line of a <c>--walk-group</c> value.</summary>
    internal static string WalkGroupLine(Movement.Wayfinding.WalkGroupMode mode) =>
        $"walk group: --walk-group={Word(mode)}: {mode switch
        {
            Movement.Wayfinding.WalkGroupMode.On => "a creature chasing her of a group she does not take at once is not fought as it comes; the wake rule's answer to the group stands",
            Movement.Wayfinding.WalkGroupMode.Report => "the travel legs log where the as-they-come rule stands her for a creature of a group she does not take at once (walk-group-shadow:), and decide nothing by it",
            _ => "a creature chasing her is counted alone, as before",
        }} (the default is {Word(Defaults.WalkGroup)})";

    /// <summary>The log line of a <c>--walk-losing-group</c> value.</summary>
    internal static string WalkLosingGroupLine(Movement.Wayfinding.LosingGroupMode mode) =>
        $"losing group: --walk-losing-group={Word(mode)}: {(mode == Movement.Wayfinding.LosingGroupMode.Wall
            ? "a group she does not take at once is a wall to the walk's planner, and with no way round it the travel leg leaves by its retreat"
            : "a group she does not take at once costs the walker more, never a wall, and with no other way the run past stands")} (the default is {Word(Defaults.LosingGroup)})";

    /// <summary>The log line of a <c>--walk-awareness</c> value.</summary>
    internal static string WalkAwarenessLine(Movement.Wayfinding.WalkAwarenessMode mode) =>
        $"walk awareness: the walks keep each creature kind's {(mode == Movement.Wayfinding.WalkAwarenessMode.Own ? "own" : "pinned")} awareness range off it (--walk-awareness={Word(mode)}; the default is {(Defaults.WalkAwareness == Movement.Wayfinding.WalkAwarenessMode.Own ? "each kind's own range" : "the pinned range")})";

    /// <summary>The log line of a <c>--hop-use-reach</c> value.</summary>
    internal static string HopUseReachLine(Movement.Wayfinding.HopUseReachMode mode) =>
        $"hop use reach: --hop-use-reach={Word(mode)}: {mode switch
        {
            Movement.Wayfinding.HopUseReachMode.Off => "a portal hop sends the Use whatever the portal's height",
            Movement.Wayfinding.HopUseReachMode.Report => "a portal hop logs a portal that stands off her level and sends the Use",
            _ => "a portal hop ends by name before the Use when its portal stands off her level",
        }} (the default is {Word(Defaults.HopUseReach)})";

    /// <summary>The log line of a <c>--lever-doors</c> value.</summary>
    internal static string LeverDoorsLine(bool on) =>
        $"lever doors: --lever-doors={Word(on)}: {(on ? "a walk whose route crosses a shut door a player cannot Use goes to the door's lever and works it" : "such a door stops the walk by name")} (the default is {Word(Defaults.LeverDoors)})";

    /// <summary>The log line of a <c>--building-legs</c> value.</summary>
    internal static string BuildingLegsLine(bool on) =>
        $"building legs: --building-legs={Word(on)}: {(on ? "a walk to a building's room that no walk reaches is given the jumps and drops her body makes into and through it" : "such a walk takes none")} (the default is {Word(Defaults.BuildingLegs)})";

    /// <summary>The log line of a <c>--plate-crossing</c> value.</summary>
    internal static string PlateCrossingLine(Movement.Wayfinding.PlateCrossingMode mode) =>
        $"plate crossing: --plate-crossing={Word(mode)}: {(mode == Movement.Wayfinding.PlateCrossingMode.Priced
            ? "a walk may cross a pressure plate it can neither go round nor jump when its worst touch is small, and a ground whose proof crossed priced plates may be hunted"
            : "every pressure plate is a wall to a walk, and a ground whose proof crossed priced plates is refused")} (the default is {Word(Defaults.PlateCrossing)})";

    /// <summary>The log line of a <c>--leave-by-recall</c> value.</summary>
    internal static string LeaveByRecallLine(bool on) =>
        $"leave by recall: --leave-by-recall={Word(on)}: {(on ? "a ground she leaves only by Lifestone Recall may be hunted" : "such a ground is refused by name")} (the default is {Word(Defaults.LeaveByRecall)})";

    /// <summary>The log line of a <c>--exit-portal-cells</c> value.</summary>
    internal static string ExitPortalCellsLine(Grounds.ExitPortalCellsMode mode) =>
        $"exit portal cells: --exit-portal-cells={Word(mode)}: {(mode == Grounds.ExitPortalCellsMode.Clearance ? "a ground drawn with its exit portals' cells walkable may be hunted" : "such a ground is refused by name")} (the default is {Word(Defaults.ExitPortalCells)})";

    /// <summary>The log line of a <c>--autopilot-player-rules</c> value, which the host says when the settings file changes it.</summary>
    internal static string PlayerRulesLine(bool on) =>
        $"player rules: --autopilot-player-rules={Word(on)}: {(on ? "the automation casts only spells that are on a spell bar and drinks only from the shortcut bar, as a person does" : "the automation casts and drinks without the bars")} (the default is {Word(Defaults.PlayerRules)})";

    private static string Word<T>(T mode)
        where T : struct, Enum => mode.ToString().ToLowerInvariant();

    private static string Word(bool on) => on ? "on" : "off";

    /// <summary>
    /// The network session's options for <paramref name="options"/>: the gated server, the data check's iterations, the
    /// session's time source, net's log adapted to <paramref name="log"/>, and Lifestone's defaults, or retail's with
    /// <see cref="SessionOptions.RetailNet"/> (<see cref="SessionTimeouts.Retail"/>, <see cref="LoginRetryPolicy.Retail"/>,
    /// no tail probe, <see cref="InboundOrder.Arrival"/>; D18).
    /// </summary>
    /// <param name="options">The Session option group's values.</param>
    /// <param name="server">The gated server.</param>
    /// <param name="iterations">The data check's iterations.</param>
    /// <param name="time">The session's time source.</param>
    /// <param name="log">Where net logs (category <c>net</c>).</param>
    /// <param name="socketFactory">The socket factory, or null for the default.</param>
    internal static AcSessionOptions NetworkOptions(
        SessionOptions options,
        IPEndPoint server,
        DddIterations iterations,
        TimeProvider time,
        ILogSink log,
        Func<IPEndPoint, IDatagramSocket>? socketFactory)
    {
        var retail = options.RetailNet;
        return new AcSessionOptions
        {
            Server = server,
            Iterations = iterations,
            Time = time,
            Timeouts = retail ? SessionTimeouts.Retail : SessionTimeouts.Default,
            Retry = retail ? LoginRetryPolicy.Retail : LoginRetryPolicy.Default,
            TailProbe = !retail,
            Order = retail ? InboundOrder.Arrival : InboundOrder.FragmentSequence,
            SocketFactory = socketFactory,
            Log = new NetLogAdapter(log),
        };
    }

    /// <summary>
    /// Gate 3: the language dat must be open (<see cref="DatSet.RequireLocal"/>), and the data check reports the dats'
    /// iterations (<see cref="ToDddIterations"/>).
    /// </summary>
    /// <exception cref="InvalidOperationException">The language dat is absent.</exception>
    internal static DddIterations LanguageIterations(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        dats.RequireLocal(LanguageDatFeature);
        return ToDddIterations(dats.Iterations);
    }

    /// <summary>
    /// The data check's iterations from the dats' (<see cref="DatIterations.Local"/> is the language dat's), never
    /// hard-coded (m2-plan §1.6 item 24).
    /// </summary>
    /// <exception cref="InvalidOperationException">The language dat's iteration is unknown (the dat is absent).</exception>
    internal static DddIterations ToDddIterations(DatIterations iterations) =>
        iterations.Local is { } language
            ? new DddIterations(iterations.Portal, iterations.Cell, language, iterations.HighRes)
            : throw new InvalidOperationException(
                $"{DatSet.LocalFileName} is required to log in: the data check reports its iteration (end of retail: 994)");

    /// <summary>The product's network session: net's factory (this file is its one product caller).</summary>
    private static IAcSession CreateNetworkSession(AcSessionOptions options, IAcSessionSink sink, IRawMessageTap tap) =>
        AcSession.Create(options, sink, tap);
}
