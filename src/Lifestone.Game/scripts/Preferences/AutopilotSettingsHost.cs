using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Game.Core;

namespace Lifestone.Game.Preferences;

/// <summary>
/// Reads and writes a character's autopilot settings file (<c>Autopilot-&lt;character&gt;.ini</c>, docs/session.md section 220) in the store that holds <c>UserPreferences.ini</c>
/// (<see cref="ClientPreferencesHost"/>): the user data, or memory for the checks.
/// </summary>
public static class AutopilotSettingsHost
{
    /// <summary>
    /// The character's settings. With no file yet, the first file (<see cref="AutopilotSettingsFile.First()"/>) is written and returned. A file that still has an old <c>[Ladder]</c> section is read once, its bands
    /// turned into ground ranges, and written back without it (<see cref="AutopilotSettingsFile.ConvertLadder"/>), each note at WARN. Each line kept out is logged by number; a file that cannot be read fails by name, so
    /// no run starts on settings it did not read.
    /// </summary>
    public static AutopilotSettingsRead Load(IScreenLayoutStore store, string character)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(character);
        var name = AutopilotSettingsFile.FileName(character);
        var text = store.Read(name);
        if (text is null)
        {
            var first = AutopilotSettingsFile.First();
            store.Write(name, AutopilotSettingsFile.Write(null, first));
            Log.Info("autopilot", "autopilot settings: no file yet, the first one written from today's ladder", ("file", name), ("grounds", first.Grounds.Count), ("ranges", first.Ranges.Count),
                ("items", first.Items.Count));
            return new AutopilotSettingsRead(first, []);
        }

        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        if (AutopilotSettingsFile.AddSprintLoyalty(name, text) is { } upgraded)
        {
            store.Write(name, upgraded);
            text = upgraded;
            Log.Info("autopilot", "added the sprint Loyalty budget to the existing settings", ("file", name));
        }

        if (AutopilotSettingsFile.ConvertLadder(text, catalog, name) is { } converted)
        {
            store.Write(name, converted.Text);
            foreach (var note in converted.Notes)
            {
                Log.Warn("autopilot", "autopilot settings: " + note, ("file", name));
            }

            text = converted.Text;
        }

        var read = AutopilotSettingsFile.Parse(text, catalog, AutopilotSettingsFile.QuestKeys());
        foreach (var problem in read.Problems)
        {
            Log.Warn("autopilot", $"autopilot settings: a line kept out: {problem}", ("file", name), ("kind", problem.Kind));
        }

        Log.Info("autopilot", "autopilot settings loaded", ("file", name), ("grounds", read.Settings.Grounds.Count), ("ranges", read.Settings.Ranges.Count), ("items", read.Settings.Items.Count),
            ("quests", read.Settings.Quests.Count), ("problems", read.Problems.Count),
            ("recall_dance", read.Settings.RecallDance), ("leave_without_mana", read.Settings.LeaveWithoutMana), ("pack_slots_kept_free", read.Settings.PackSlotsKeptFree), ("survival_hold_seconds", read.Settings.SurvivalHoldSeconds), ("survival_aside_seconds", read.Settings.SurvivalAsideSeconds), ("plan_cast_chance", read.Settings.PlanCastChancePercent), ("indoor_target_band", read.Settings.IndoorTargetBand),
            ("salvage", read.Settings.Salvage), ("salvage_materials", read.Settings.SalvageWants.Count)); // the report-only rules' modes, so a run's log names what it ran
        return read;
    }

    /// <summary>
    /// The game's start with the file <paramref name="name"/> names (the character's, or <c>--settings</c>'): <see cref="Load"/>, then <c>[Display] graphics</c> set through the game's own preferences
    /// (<see cref="AutopilotDisplay.ApplyGraphics"/>) and the preferences file saved, each value set logged. A memory store (the checks and the review frames) reads the file and sets no graphics: those runs keep their
    /// own view. Null with no store.
    /// </summary>
    /// <param name="store">The store that holds <c>UserPreferences.ini</c>, or null.</param>
    /// <param name="name">The file's name part: the character's, or <c>--settings</c>' value.</param>
    /// <param name="preferences">The game's preferences, or null without the retail UI.</param>
    public static AutopilotSettingsRead? Start(IScreenLayoutStore? store, string name, Lifestone.Client.Preferences.UserPreferences? preferences)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (store is null)
        {
            return null;
        }

        var read = Load(store, name);
        var file = AutopilotSettingsFile.FileName(name);
        var graphics = AutopilotSettingsFile.Word(read.Settings.Graphics);
        if (store is MemoryScreenLayoutStore)
        {
            Log.Info("autopilot", "autopilot settings: graphics not set: the store is memory (a check or review frames), which keeps its own view", ("file", file), ("graphics", graphics));
        }
        else if (preferences is null)
        {
            Log.Warn("autopilot", "autopilot settings: graphics not set: this run has no game preferences (no retail UI)", ("file", file), ("graphics", graphics));
        }
        else
        {
            var set = AutopilotDisplay.ApplyGraphics(preferences, read.Settings.Graphics);
            var saved = set.Count > 0 && preferences.Save();
            Log.Info("autopilot", $"autopilot settings: graphics = {graphics}: {(set.Count == 0 ? "nothing to set" : string.Join(" ", set))}", ("file", file), ("set", set.Count), ("saved", saved));
        }

        return read;
    }

    /// <summary>
    /// The settings file the autopilot plays <paramref name="character"/> by, read once at its start: <see cref="Load"/> (or <paramref name="read"/>, the start's read); then, when the catalog holds grounds the file lacks (a generated ground supplied at the start), the
    /// file saved with them as <c>command</c> (<see cref="Save"/>, at the start only, never in a fight); each thing the file asks that is not done and the overriding option logged at WARN; and the ladder's holds of its words
    /// noted in <paramref name="options"/>' holds (<see cref="AutopilotGroundRules.NoteHolds"/>). The holder it returns takes the steer desk's changes and reads the file again at her safe point
    /// (<see cref="AutopilotSettingsLive"/>). With no store, null: the committed ladder and the command line decide, as before, and one line says so.
    /// </summary>
    /// <param name="store">The store that holds <c>UserPreferences.ini</c>, or null.</param>
    /// <param name="character">The character the autopilot plays.</param>
    /// <param name="options">The autopilot's options: <see cref="AutopilotOptions.HoldGrounds"/> and the holds.</param>
    /// <param name="name">The file's name part (<see cref="Start"/>); null is the character's.</param>
    /// <param name="read">The start's read of the file; null reads it here.</param>
    public static AutopilotSettingsLive? Rules(IScreenLayoutStore? store, string character, AutopilotOptions options, string? name = null, AutopilotSettingsRead? read = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(character);
        ArgumentNullException.ThrowIfNull(options);
        name ??= character;
        if (store is null)
        {
            Log.Info("autopilot", AutopilotGroundRules.NoStoreLine, ("file", AutopilotSettingsFile.FileName(name)));
            return null;
        }

        read ??= Load(store, name);
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        var file = AutopilotSettingsFile.FileName(name);
        if (catalog.Any(k => !read.Settings.Grounds.ContainsKey(k)) || AutopilotSettingsFile.QuestDefaults(CharacterPolicy.Of(read.Settings).Role).Any(q => !read.Settings.Quests.ContainsKey(q.Key)) || AutopilotSettingsFile.LacksSalvage(store.Read(file)))
        {
            Save(store, name, read.Settings);
        }

        var questOverride = options.QuestsGiven ? options.Quests.Text : null;
        // The live holder pins launch-only keys before rebuilding, so loot floors can change with identity intact.
        AutopilotGroundRules Build(AutopilotSettings settings, IReadOnlySet<string> keys)
        {
            var plays = CharacterPolicy.Of(settings);
            return AutopilotGroundRules.Of(file, settings, LadderLoader.For(plays.Role), keys, options.HoldGrounds, plays, questOverride);
        }

        var rules = Build(read.Settings, catalog);
        foreach (var note in rules.Notes)
        {
            Log.Warn("autopilot", "autopilot settings: " + note, ("file", rules.File));
        }

        if (rules.QuestsLeftOut is { } leftOut)
        {
            Log.Info("autopilot", "autopilot settings: " + leftOut, ("file", rules.File));
        }

        var noted = rules.NoteHolds(options.ApproachHolds);
        Log.Info("autopilot", "autopilot settings: where she may hunt", ("file", rules.File), ("ladder_held", noted.Count == 0 ? "none" : string.Join(",", noted)),
            ("never", string.Join(",", read.Settings.Grounds.Where(g => g.Value == AutopilotGroundUse.Never).Select(g => g.Key)) is { Length: > 0 } never ? never : "none"),
            ("ranges_over_rungs", !ReferenceEquals(rules.Ladder, LadderLoader.For(rules.Policy.Role))));
        return new AutopilotSettingsLive(file, () => store.Read(file), text => store.Write(file, text), catalog, Build, rules,
            store is RetailUi.GodotScreenLayoutStore ? Sessions.GeneratedGroundsHost.Read : null)
        {
            LaunchOptions = store is RetailUi.GodotScreenLayoutStore
                ? Lifestone.Client.Options.CommandLineArgument.ParseAll(Godot.OS.GetCmdlineUserArgs()).Select(a => a.Name).ToHashSet(StringComparer.Ordinal)
                : null,
        };
    }

    /// <summary>
    /// Writes <paramref name="settings"/> over the character's file, every ground of the catalog not in it added as <c>command</c> and every quest not in it with today's word (<see cref="AutopilotSettingsFile.WithCatalog"/>).
    /// </summary>
    public static void Save(IScreenLayoutStore store, string character, AutopilotSettings settings)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentException.ThrowIfNullOrWhiteSpace(character);
        ArgumentNullException.ThrowIfNull(settings);
        var name = AutopilotSettingsFile.FileName(character);
        var text = store.Read(name);
        var (grounds, quests) = (settings.Grounds.Count, settings.Quests.Count);
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        store.Write(name, AutopilotSettingsFile.WithCatalog(text, settings, catalog, AutopilotSettingsFile.QuestDefaults(CharacterPolicy.Of(settings).Role)) ?? AutopilotSettingsFile.Write(text, settings, catalog));
        Log.Info("autopilot", "autopilot settings saved", ("file", name), ("grounds_added", settings.Grounds.Count - grounds), ("quests_added", settings.Quests.Count - quests));
    }
}
