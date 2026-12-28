using System.Text.Json;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>The <c>settings</c> sheet: her settings file as it is now (docs/session.md section 220, "Changed in play").</summary>
public static partial class SteerPicture
{
    /// <summary>Her settings file's section of <c>sheet</c> (the MCP's <c>settings</c>).</summary>
    public const string SettingsSection = "settings";

    /// <summary>
    /// The file read now: <c>file</c>, <c>revision</c> (the latest accepted desk or local revision) and <c>read_revision</c> (the one her last safe point read), the settings, the display values (<c>display</c>), each ground's word or level range, the bands the
    /// ranges make in level order (<c>ladder</c>: the levels where the same grounds' ranges hold, the first her ground and the rest its alternates), each item's
    /// word, each quest's word in force (<c>quests</c>: the file's word, level or range, or today's word for a quest it does not list), and every line kept out (<c>problems</c>: line, kind, text). With no file read by this run's host, <c>file</c> is null and a note says why.
    /// </summary>
    /// <param name="live">The run's settings file, or null.</param>
    /// <param name="gender">The character's gender, for the words of a line kept out (<see cref="AutopilotVoice"/>).</param>
    public static string SettingsSheet(AutopilotSettingsLive? live, int gender) => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        w.WriteString("section", SettingsSection);
        if (live is null)
        {
            w.WriteNull("file");
            w.WriteString("note", "this run read no settings file: its host has no store for it, so the committed ladder and the command line decide");
            w.WriteEndObject();
            return;
        }

        var read = live.Read();
        var settings = read.Settings;
        w.WriteString("file", live.File);
        w.WriteNumber("revision", live.Revision);
        w.WriteNumber("read_revision", live.ReadRevision);
        w.WriteStartObject("settings");
        foreach (var key in AutopilotSettingsFile.SettingKeys)
        {
            w.WriteString(key, AutopilotSettingsFile.SettingText(settings, key));
        }

        w.WriteEndObject();
        w.WriteStartObject("display");
        foreach (var key in AutopilotSettingsFile.DisplayKeys)
        {
            w.WriteString(key, AutopilotSettingsFile.SettingText(settings, key));
        }

        w.WriteEndObject();
        w.WriteString("grounds_not_listed", AutopilotSettingsFile.Word(AutopilotGroundUse.Command));
        w.WriteStartObject("grounds");
        foreach (var (key, use) in settings.Grounds)
        {
            w.WriteString(key, settings.RangeOf(key)?.ToString() ?? AutopilotSettingsFile.Word(use));
        }

        w.WriteEndObject();
        w.WriteStartArray("ladder");
        foreach (var band in settings.Ladder)
        {
            w.WriteStartObject();
            w.WriteNumber("from", band.From);
            w.WriteNumber("to", band.To);
            w.WriteStartArray("grounds");
            foreach (var ground in band.Grounds)
            {
                w.WriteStringValue(ground);
            }

            w.WriteEndArray();
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteString("items_not_listed", AutopilotSettingsFile.Word(AutopilotItemKeep.Keep));
        w.WriteStartObject("items");
        foreach (var (name, keep) in settings.Items)
        {
            w.WriteString(name, AutopilotSettingsFile.Word(keep));
        }

        w.WriteEndObject();
        w.WriteStartObject("quests");
        foreach (var (key, first) in AutopilotSettingsFile.QuestDefaults(live.Rules.Policy.Role))
        {
            w.WriteString(key, settings.QuestsNow.Contains(key) ? AutopilotSettingsFile.NowWord : settings.QuestLevelsOf(key)?.ToString() ?? AutopilotSettingsFile.Word(settings.Quests.TryGetValue(key, out var use) ? use : first));
        }

        w.WriteEndObject();
        w.WriteStartArray("problems");
        foreach (var problem in read.Problems)
        {
            w.WriteStartObject();
            w.WriteNumber("line", problem.Line);
            w.WriteString("kind", problem.Kind.ToString());
            w.WriteString("text", AutopilotVoice.Of(problem.Text, gender));
            w.WriteEndObject();
        }

        w.WriteEndArray();
        w.WriteEndObject();
    });
}
