using System.Globalization;
using Lifestone.Client.Options;
using Lifestone.Client.Preferences;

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
    /// The run's arguments with the file's switches: each of <see cref="LevelOption"/>, <see cref="MinutesOption"/>, <see cref="LootOption"/>, <see cref="BuffBotOption"/> and <see cref="PickOption"/> that was not given is
    /// added with the file's value (<c>none</c> is 0; <c>pick</c>'s file, report and rating are off, report and on), and the first quest the file says <c>now</c> is added as
    /// <see cref="AutopilotOptions.StartQuestOption"/>. An option that was given wins for the run and a note says it overrides the file. The notes are for the log at WARN.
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
        void One(string option, string key, string value)
        {
            if (given.LastOrDefault(a => a.Name == option) is { Raw.Length: > 0 } a)
            {
                notes.Add($"{a.Raw} overrides the settings file: {file} says {key} = {AutopilotSettingsFile.SettingText(settings, key)}, and the option is kept one release as an override");
                return;
            }

            output.Add($"{option}={value}");
        }

        One(LevelOption, AutopilotSettingsFile.StopAtLevelKey, (settings.StopAtLevel ?? 0).ToString(CultureInfo.InvariantCulture));
        One(MinutesOption, AutopilotSettingsFile.StopAfterMinutesKey, (settings.StopAfterMinutes ?? 0).ToString(CultureInfo.InvariantCulture));
        One(LootOption, AutopilotSettingsFile.LootKey, settings.Loot ? "on" : "off");
        One(BuffBotOption, AutopilotSettingsFile.BuffBotKey, settings.BuffBot ? "on" : "off");
        One(PickOption, AutopilotSettingsFile.PickKey, settings.Pick switch { AutopilotPick.Report => "report", AutopilotPick.Rating => "on", _ => "off" });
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
