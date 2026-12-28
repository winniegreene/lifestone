using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// Her settings file (docs/session.md section 220, "Changed in play"). This server reaches only the run folder, never her user data, so both tools go through the steer desk: <c>settings</c> reads the file by the desk's
/// <c>settings</c> sheet (every role), and <c>set_setting</c> (the owner's alone, as pins and keeps are) writes one line by the desk's <c>settings</c> order, which the game writes through the file's own writer and reads
/// again at her next safe point.
/// </summary>
public sealed partial class McpTools
{
    private static readonly string[] SetSettingArgs = ["section", "key", "value", "why", "dry_run"];

    // Bound only to the owner page. Keep reload out of the model's list of tools.
    internal ToolSpec GearReload => new("gear_reload", "Check or reload the displayed character's saved profile.", Schema(), false,
        (args, cancel) =>
        {
            if (_role != McpRole.Owner)
            {
                return Task.FromResult(ToolAnswer.Refused("owner-only: only the owner may reload the profile"));
            }

            if (args.Count != 3 || Arg(args, "guid") is not { } guid || Arg(args, "boot") is not { } boot ||
                args["preview"] is not JsonValue value || !value.TryGetValue<bool>(out var preview))
            {
                return Task.FromResult(ToolAnswer.Refused("bad-args: a character, game session and preview flag are required"));
            }

            var body = new JsonObject { ["action"] = "reload", ["character"] = guid, ["boot"] = boot };
            return SendEdit(InboxWriter.Settings, body, Web.GearApi.Why, InboxWriter.TakeBySeconds, cancel, dryRun: preview);
        });

    private ToolSpec SettingsTool() => new(
        "settings",
        "Her autopilot settings file (Autopilot-<character>.ini), read now from the game: file, revision (the writes this game made) and read_revision (the one her last safe point read: a change is in force once it reaches the change's revision), the settings (gates, restock, stop_at_level, stop_after_minutes, loot, buff_bot, pick), the display values (display: pc_window, mac_window, pc_ui_scale, mac_ui_scale, graphics), each ground's word (never, command or auto, or a level range from-to: auto at those levels, command outside; a ground not listed is command), the bands the ranges make in level order (ladder: from, to and the grounds whose ranges hold there, the first her ground and the rest its alternates in the file's order), each item's word (KEEP or DROP; an item not listed is kept), each quest's word in force (quests: off, command, auto, now (run first, once, at the run's start), a level (auto from it up) or a range from-to (auto at those levels); a quest not listed has the game's own word), and every line the game keeps out (problems: line, kind, text). Read only.",
        Schema(),
        true,
        (_, cancel) => Sheet(new JsonObject { ["section"] = SteerPicture.SettingsSection }, cancel));

    private ToolSpec SetSettingTool() => new(
        "set_setting",
        string.Create(CultureInfo.InvariantCulture, $"Changes one line of her settings file (the owner's role only): section is Settings, Grounds, Items, Quests or Display. Settings: key gates (check or ignore), restock (trip, grant or stop), stop_at_level (none or a level 1 to 275), stop_after_minutes (none or 1 to 10080 minutes), loot (on or off), buff_bot (on or off), pick (file, report or rating), potions_max_level (a level 1 to 275) or potions_to_carry (a whole number, 1 or more), recall_dance (off, report or on). Display: key pc_window or mac_window (WxH, at least 800x600, or fullscreen), pc_ui_scale or mac_ui_scale (a whole number 1 to 16) or graphics (high or default). Changes to stop_at_level, stop_after_minutes and loot apply during play unless overridden at launch. Changes to buff_bot, pick and Display apply at the next start. Grounds: key a ground's key, value never, command, auto or a level range from-to (auto at those levels, command outside them; where several ranges hold a level the first in the file is her ground and the rest its alternates in order, and a changed ground keeps its place). Items: key an item's exact name, value KEEP or DROP. Quests: key a quest's catalog key (a kill task or a trophy turn-in is a quest), value off (never run, not even by an order), command (only by an order), now (run first, once, at the next run's start; command after it), auto (she runs it by herself when its own rules allow), a level (auto from that level up) or a range from-to (auto at those levels; command below or past them). An empty value takes a ground, an item or a quest out (a ground not listed is command, an item kept, a quest the game's own word). A value the file would keep out is refused by name (settings:<kind>) and nothing is written; the game also refuses a ground its catalog does not hold and a quest the file does not hold (the first levels' quests are the ladder's). The game writes the line at once through the file's own writer, keeping every other line, and reads the file again at her next safe point, never in a fight (the settings tool's read_revision reaches the answer's revision). why is required. dry_run: every check, no write. Answers the desk's report: {{id, state, name, detail, evidence}}; done:written, or done:already when the file says so already. Budget: one of the {Budget.EditsPerWindow} edits in {Budget.EditWindow.TotalMinutes:0} minutes ({BudgetScope})."),
        Schema(
            ("section", Enum(AutopilotSettingsFile.Sections), true),
            ("key", Text("A setting's key, a ground's key, an item's exact name or a quest's key."), true),
            ("value", Text("The word, the count, a ground's level range (from-to), or a quest's level or range; empty takes the line out."), false),
            ("why", Text("Why, for her log (required)."), true),
            ("dry_run", Boolean("Every check, no write; the desk answers checked."), false)),
        false,
        SetSetting);

    private Task<ToolAnswer> SetSetting(JsonObject args, CancellationToken cancel)
    {
        // Defence in depth: the tool is listed for the owner's role only; were it reached by another, it refuses.
        if (_role != McpRole.Owner)
        {
            return Task.FromResult(ToolAnswer.Refused($"not-allowed: set_setting is the owner's alone; this server's role is {_by}"));
        }

        if (UnknownArg(args, "set_setting", SetSettingArgs) is { } unknown)
        {
            return Task.FromResult(unknown);
        }

        var why = SteerEnvelope.CleanWhy(Arg(args, "why"));
        if (why.Length == 0)
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: why is required: a few words on what the change is for (her log keeps it)"));
        }

        if (!TryBool(args, "dry_run", out var dryRun))
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: dry_run is true or false"));
        }

        var section = Arg(args, "section");
        var key = Arg(args, "key");
        string? value = null;
        if (args["value"] is { } given && (given is not JsonValue v || !v.TryGetValue(out value)))
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: value is text (empty takes the line out)"));
        }

        if (section is null || key is null)
        {
            return Task.FromResult(ToolAnswer.Refused("bad-args: section and key are required"));
        }

        // The line read here with the game's own reader, the catalog left to the game (it holds the generated grounds this server does not): a refusal writes nothing.
        var edit = AutopilotSettingsFile.Edit(null, section, key, value, null);
        if (edit.Name is { } refused)
        {
            return Task.FromResult(ToolAnswer.Refused(refused + ": " + edit.Detail));
        }

        var body = new JsonObject { ["section"] = section, ["key"] = key, ["value"] = value ?? string.Empty };
        return SendEdit(InboxWriter.Settings, body, why, InboxWriter.TakeBySeconds, cancel, dryRun);
    }
}
