using Lifestone.Client.Diagnostics;
using Lifestone.Client.Options;
using Lifestone.Client.Preferences;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// What the game does at its start with a character's settings file (docs/session.md section 220, "Read at the start"): the run's switches from <c>[Settings]</c> (<see cref="Switches"/>) and the graphics from
/// <c>[Display]</c> (<see cref="ApplyGraphics"/>). The window and the UI scale are the launchers' (<c>tools/lib/AutopilotSettings.psm1</c>).
/// </summary>
public static class AutopilotDisplay
{
    /// <summary>The option <c>stop_at_level</c> replaces.</summary>
    public const string LevelOption = "--autopilot-level";

    /// <summary>The option <c>stop_after_minutes</c> replaces.</summary>
    public const string MinutesOption = "--autopilot-minutes";

    /// <summary>The option <c>loot</c> replaces.</summary>
    public const string LootOption = "--fight-loot";

    /// <summary>The option <c>buff_bot</c> replaces.</summary>
    public const string BuffBotOption = "--autopilot-buff-bot";

    /// <summary>The option <c>pick</c> replaces (<c>RatingPlayOptions.Name</c>).</summary>
    public const string PickOption = "--rating-in-play";

    /// <summary>
    /// The <c>[Render]</c> preferences of <c>graphics = high</c>, by the names the preference table reads (<c>PreferenceTable.cs</c>), each with its file text: the top texture detail, anisotropic filtering and the
    /// VeryHigh draw distance (15 landblock rings).
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> HighGraphics { get; } =
    [
        KeyValuePair.Create("Render.LandscapeTextureDetail", "VeryHigh"),
        KeyValuePair.Create("Render.EnvironmentTextureDetail", "VeryHigh"),
        KeyValuePair.Create("Render.TextureFiltering", "Anisotropic"),
        KeyValuePair.Create("Render.LandscapeDrawDistance", "VeryHigh"),
    ];

    /// <summary>
    /// The run's arguments with the file's switches, the rows of the settings table that name an option: each such option that was not given is added with the file's value (<c>none</c> is 0; <c>pick</c>'s file,
    /// report and rating are off, report and on), and the first quest the file says <c>now</c> is added as <see cref="AutopilotOptions.StartQuestOption"/>. An option that was given wins for the run and a note says it
    /// overrides the file. The notes are for the log at WARN. A switch the session reads is also laid on the session (<see cref="ApplyToSession"/>).
    /// </summary>
    /// <param name="arguments">The run's user arguments.</param>
    /// <param name="settings">The file's values.</param>
    /// <param name="file">The file's name, for the notes.</param>
    /// <param name="startQuests">True when the run is the level up job's own loop, the one that takes a start quest; otherwise a <c>now</c> is named and not run.</param>
    public static (string[] Arguments, IReadOnlyList<string> Notes) Switches(IReadOnlyList<string> arguments, AutopilotSettings settings, string file, bool startQuests = true)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(settings);
        var given = CommandLineArgument.ParseAll(arguments);
        var output = new List<string>(arguments);
        var notes = new List<string>();
        foreach (var row in AutopilotSettingsFile.SettingRows.Where(r => r.Run is not null).OrderBy(r => r.Run!.Place))
        {
            var run = row.Run!;
            if (given.LastOrDefault(a => a.Name == run.Option) is { Raw.Length: > 0 } a)
            {
                notes.Add($"{a.Raw} overrides the settings file: {file} says {row.Key} = {row.Value.Text(settings)}, and the option is kept one release as an override");
                continue;
            }

            output.Add($"{run.Option}={(run.OptionText ?? row.Value.Text)(settings)}");
        }

        var now = settings.Quests.Keys.Where(settings.QuestsNow.Contains).ToList();
        if (now.Count > 0)
        {
            if (given.LastOrDefault(a => a.Name == AutopilotOptions.StartQuestOption) is { Raw.Length: > 0 } start)
            {
                notes.Add($"{start.Raw} overrides the settings file: {file} says {string.Join(", ", now.Select(q => q + " = " + AutopilotSettingsFile.NowWord))}, and the option is kept one release as an override");
            }
            else if (!startQuests)
            {
                notes.Add($"{file} says {AutopilotSettingsFile.NowWord} for {string.Join(", ", now)}, but this run is not the level up job's own loop, which alone starts a quest at its start: none is started");
            }
            else
            {
                output.Add($"{AutopilotOptions.StartQuestOption}={now[0]}");
                if (now.Count > 1)
                {
                    notes.Add($"{file} says {AutopilotSettingsFile.NowWord} for {string.Join(", ", now)}: the run starts one quest, the first, {now[0]}; the others are command this run");
                }
            }
        }

        return ([.. output], notes);
    }

    /// <summary>
    /// Lays on the live session the switches that the session reads and not the autopilot's options: <c>--walk-group</c>, <c>--travel-aggro</c>, <c>--walk-portal-run</c>, <c>--walk-losing-group</c>,
    /// <c>--walk-awareness</c>, <c>--hop-use-reach</c>, <c>--lever-doors</c>, <c>--building-legs</c>, <c>--plate-crossing</c> and <c>--autopilot-player-rules</c>, and the run's ground switches
    /// (<see cref="GroundSwitches"/>: <c>--leave-by-recall</c>, <c>--exit-portal-cells</c> and <c>--plate-crossing</c>). The session is made before the settings file is read, so
    /// <paramref name="arguments"/>, the run's with the file's switches (<see cref="Switches"/>), are read again here. Every reader of these switches reads them off the live session where it needs them
    /// (the walks' <see cref="Movement.Wayfinding.WalkAwareness"/> on the object table, the action API's player rules, the ground checks' <see cref="GroundSwitches.Laid"/>), so a value laid here reaches the walk or the cast that comes next.
    /// </summary>
    /// <param name="arguments">The run's arguments with the file's switches.</param>
    /// <param name="session">The live session, which a reconnect keeps.</param>
    /// <param name="log">Where a changed value is said.</param>
    public static void ApplyToSession(IReadOnlyList<string> arguments, GameSession session, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        var options = SessionOptions.FromArguments(CommandLineArgument.ParseAll(arguments));
        var walks = session.State.Objects.WalkAwareness;
        Lay(walks.WalkGroup, options.WalkGroup, v => walks.WalkGroup = v, SessionBootstrap.WalkGroupLine, log);
        Lay(walks.TravelAggro, options.TravelAggro, v => walks.TravelAggro = v, SessionBootstrap.TravelAggroLine, log);
        Lay(walks.WalkPortalRun, options.WalkPortalRun, v => walks.WalkPortalRun = v, SessionBootstrap.WalkPortalRunLine, log);
        Lay(walks.LosingGroup, options.LosingGroup, v => walks.LosingGroup = v, SessionBootstrap.WalkLosingGroupLine, log);
        Lay(walks.Mode, options.WalkAwareness, v => walks.Mode = v, SessionBootstrap.WalkAwarenessLine, log);
        Lay(walks.HopUseReach, options.HopUseReach, v => walks.HopUseReach = v, SessionBootstrap.HopUseReachLine, log);
        Lay(walks.LeverDoors, options.LeverDoors, v => walks.LeverDoors = v, SessionBootstrap.LeverDoorsLine, log);
        Lay(walks.BuildingLegs, options.BuildingLegs, v => walks.BuildingLegs = v, SessionBootstrap.BuildingLegsLine, log);
        Lay(session.PlayerRules, options.PlayerRules, v => session.PlayerRules = v, SessionBootstrap.PlayerRulesLine, log);
        Lay(walks.PlateCrossing, options.PlateCrossing, v => walks.PlateCrossing = v, SessionBootstrap.PlateCrossingLine, log);
        LayGrounds(GroundSwitches.Of(options), log);
    }

    // The ground checks' switches: a change is said by the option it came from; plate crossing is the walks' too and said with them.
    private static void LayGrounds(GroundSwitches wanted, ILogSink log)
    {
        var held = GroundSwitches.Laid;
        if (held.LeaveByRecallOn != wanted.LeaveByRecallOn)
        {
            log.Info(SessionLog.Category, SessionBootstrap.LeaveByRecallLine(wanted.LeaveByRecallOn));
        }

        if (held.ExitCells != wanted.ExitCells)
        {
            log.Info(SessionLog.Category, SessionBootstrap.ExitPortalCellsLine(wanted.ExitCells));
        }

        GroundSwitches.Lay(wanted);
    }

    private static void Lay<T>(T held, T wanted, Action<T> set, Func<T, string> line, ILogSink log)
        where T : struct
    {
        if (!EqualityComparer<T>.Default.Equals(held, wanted))
        {
            set(wanted);
            log.Info(SessionLog.Category, line(wanted));
        }
    }

    /// <summary>
    /// Sets the preferences of <paramref name="graphics"/> through the game's own preferences (each change raises their change event, so the game applies it as the Config tab would), and returns each one set as
    /// <c>Render.Key=Value</c>. <see cref="AutopilotGraphics.Default"/> sets nothing. A value already in force is not counted. The caller saves the file.
    /// </summary>
    public static IReadOnlyList<string> ApplyGraphics(UserPreferences preferences, AutopilotGraphics graphics)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        var set = new List<string>();
        if (graphics != AutopilotGraphics.High)
        {
            return set;
        }

        foreach (var (name, text) in HighGraphics)
        {
            var def = preferences.Def(name) ?? throw new InvalidOperationException($"the preference table has no {name}: the graphics of the settings file cannot be set");
            if (!UserPreferencesFile.TryParseValue(def, text, out var value))
            {
                throw new InvalidOperationException($"the preference {name} cannot read '{text}'");
            }

            if (preferences.Set(name, value, userRequested: false))
            {
                set.Add($"{name}={text}");
            }
        }

        return set;
    }
}
