using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Her settings file over the desk (docs/session.md section 220, "Changed in play"): the owner's <c>settings</c> order writes one line through the file's own writer, a bad one is refused by name, and the
/// <c>settings</c> sheet reads the file with its revisions.
/// </summary>
public sealed partial class SteerDeskTests
{
    private const string SettingsFile = "Autopilot-Test.ini";

    [Fact]
    public void The_gear_page_can_preview_and_queue_only_for_the_displayed_session_with_owner_orders()
    {
        const string initial = "[Settings]\nrestock = trip\n";
        var text = initial + "melee_defense_from_level = 80\n";
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        AutopilotGroundRules Build(AutopilotSettings s) => AutopilotGroundRules.Of(SettingsFile, s);
        var live = new AutopilotSettingsLive(SettingsFile, () => text, _ => Assert.Fail("Reload wrote the INI"), catalog, Build, Build(AutopilotSettingsFile.Parse(initial, catalog).Settings));
        var rig = AsPlayer(new DeskRig(output, orders: true, boot: 23, settings: live));

        void Send(DeskRig desk, string id, bool check = false, string by = "owner", string boot = "23", uint? player = null)
        {
            var now = desk.View.Clock.Time.GetUtcNow();
            var args = new JsonObject { ["action"] = "reload", ["character"] = SteerJson.Guid(player ?? VendorRig.Player), ["boot"] = boot };
            desk.Disk.Drop("1-" + id + ".json", SteerEnvelope.Text(id, SteerKinds.Settings, args, by, "the gear page", now, 60, VendorRig.Player, boot: 23, dryRun: check), now);
            desk.Turn();
        }

        var closed = AsPlayer(new DeskRig(output, orders: false, boot: 23, settings: live));
        Send(closed, "closed");
        Assert.Equal(("refused", "orders-off"), closed.Result("closed"));
        Send(rig, "other", by: "director");
        Assert.Equal(("refused", "owner-only"), rig.Result("other"));
        Send(rig, "stale", boot: "22");
        Assert.Equal(("refused", "guard-boot"), rig.Result("stale"));
        Send(rig, "wrong", player: 1);
        Assert.Equal(("refused", "guard-character"), rig.Result("wrong"));
        Send(rig, "preview", check: true);
        Assert.Equal(("checked", "dry-run"), rig.Result("preview"));
        Assert.Contains("melee_defense_from_level", rig.Report("preview").GetProperty("evidence").GetProperty("lines").GetRawText(), StringComparison.Ordinal);
        Assert.Equal(0, live.Revision);
        Send(rig, "apply");
        Assert.Equal(("done", "queued"), rig.Result("apply"));
        Assert.Equal(1, live.Revision);
        Assert.True(live.HasPending);
        text = "[Settings]\nmelee_defense_from_level = bad\n";
        Send(rig, "bad");
        Assert.Equal(("refused", "reload-refused"), rig.Result("bad"));
        Assert.Equal(1, live.Revision);
        Assert.True(live.HasPending);
    }

    [Fact]
    public void A_settings_order_is_the_owners_written_at_once_refused_by_name_when_bad_and_the_sheet_reads_the_file()
    {
        // This test edits a custom upper ladder. The default sprint now rates
        // these grounds without imposing a level window.
        var settings = AutopilotSettingsFile.Sprint();
        settings.SetRange("tusker-armory", 50, 126);
        settings.SetRange("tusker-quarters", 40, 126);
        settings.SetRange("tusker-barracks", 40, 49);
        var text = AutopilotSettingsFile.Write(null, settings);
        var catalog = GroundCatalog.All.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
        AutopilotGroundRules Build(AutopilotSettings s) => AutopilotGroundRules.Of(SettingsFile, s);
        var live = new AutopilotSettingsLive(SettingsFile, () => text, t => text = t, catalog, Build, Build(AutopilotSettingsFile.Parse(text, catalog).Settings));
        var rig = AsPlayer(new DeskRig(output, observeOnly: true, orders: true, settings: live));

        SettingsSend(rig, "s1", "Grounds", "tusker-holding", "never", "director", 1);
        SettingsSend(rig, "s2", "Grounds", "tusker-holding", "never", CommandRunner.OwnerBy, 2, dryRun: true);
        SettingsSend(rig, "s3", "Grounds", "tusker-holding", "never", CommandRunner.OwnerBy, 3);
        SettingsSend(rig, "s4", "Grounds", "tusker-holding", "never", CommandRunner.OwnerBy, 4);
        SettingsSend(rig, "s5", "Settings", "restock", "sometimes", CommandRunner.OwnerBy, 5);
        SettingsSend(rig, "s6", "Grounds", "tusker-armory", "", CommandRunner.OwnerBy, 6);
        SettingsSend(rig, "s7", "Quests", "atlan-wand", "off", CommandRunner.OwnerBy, 7);
        SettingsSend(rig, "s8", "Quests", "pathwarden", "off", CommandRunner.OwnerBy, 8); // the ladder's first rung's quest is not the file's
        rig.Turn();

        Assert.Equal(("refused", "owner-only"), rig.Result("s1"));
        Assert.Equal(("checked", "dry-run"), rig.Result("s2"));
        Assert.Equal(("done", "written"), rig.Result("s3"));
        Assert.Equal(("done", "already"), rig.Result("s4"));
        Assert.Equal(("refused", "settings:not-a-word"), rig.Result("s5"));
        Assert.Equal(("done", "written"), rig.Result("s6"));
        Assert.Equal(("done", "written"), rig.Result("s7"));
        Assert.Equal(("refused", "settings:unknown-quest"), rig.Result("s8"));
        Assert.Contains("atlan-wand = off", text, StringComparison.Ordinal);
        var evidence = rig.Report("s3").GetProperty("evidence");
        Assert.Equal((SettingsFile, 1L, 0L), (evidence.GetProperty("file").GetString(), evidence.GetProperty("revision").GetInt64(), evidence.GetProperty("read_revision").GetInt64()));
        Assert.Contains("tusker-holding = never", text, StringComparison.Ordinal);
        var grounds = text[text.IndexOf("[Grounds]", StringComparison.Ordinal)..];
        Assert.DoesNotContain("tusker-armory =", grounds[..grounds.IndexOf("\n[", StringComparison.Ordinal)], StringComparison.Ordinal); // the [Grounds] line is gone; the [Loot] line stays
        Assert.Contains("restock = trip", text, StringComparison.Ordinal);

        rig.Drop("sh", "sheet", $"\"section\":\"{SteerPicture.SettingsSection}\"", guard: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"\"guard\":{{\"character_guid\":\"0x{VendorRig.Player:X8}\"}},"), sequence: 9);
        rig.Turn();
        Assert.Equal(("done", "sheet:settings"), rig.Result("sh"));
        using var sheet = JsonDocument.Parse(rig.Disk.Files["sheets/settings.json"]);
        var root = sheet.RootElement;
        Assert.Equal((SettingsFile, 3L, 0L), (root.GetProperty("file").GetString(), root.GetProperty("revision").GetInt64(), root.GetProperty("read_revision").GetInt64()));
        Assert.Equal("never", root.GetProperty("grounds").GetProperty("tusker-holding").GetString());
        Assert.Equal("trip", root.GetProperty("settings").GetProperty("restock").GetString());
        var top = root.GetProperty("ladder")[root.GetProperty("ladder").GetArrayLength() - 1];
        Assert.Equal((50, 126, "tusker-quarters"), (top.GetProperty("from").GetInt32(), top.GetProperty("to").GetInt32(), top.GetProperty("grounds")[0].GetString())); // the Armory out and the Holding never: the Quarters leads 50-80
        Assert.Equal("40-126", root.GetProperty("grounds").GetProperty("tusker-quarters").GetString()); // D149: her ladder runs to 126 // a range is written as the file has it
        Assert.Equal("DROP", root.GetProperty("items").GetProperty("Pink Taper").GetString());
        Assert.Equal(("off", "40-57", "command"), (root.GetProperty("quests").GetProperty("atlan-wand").GetString(), root.GetProperty("quests").GetProperty("tusker-guard-kill-task").GetString(), root.GetProperty("quests").GetProperty("academy").GetString()));
        Assert.Equal(0, root.GetProperty("problems").GetArrayLength());

        var bare = AsPlayer(new DeskRig(output, observeOnly: true, orders: true));
        SettingsSend(bare, "n1", "Grounds", "tusker-holding", "never", CommandRunner.OwnerBy, 1);
        bare.Turn();
        Assert.Equal(("refused", "no-settings-file"), bare.Result("n1"));
    }

    /// <summary>Drops a <c>settings</c> order as the MCP's own builder writes it, issued now, guarded by the scripted player's guid.</summary>
    private static void SettingsSend(DeskRig rig, string id, string section, string key, string value, string by, int sequence, bool dryRun = false)
    {
        var now = rig.View.Clock.Time.GetUtcNow();
        var args = new JsonObject { ["section"] = section, ["key"] = key, ["value"] = value };
        rig.Disk.Drop($"{sequence}-{id}.json", SteerEnvelope.Text(id, SteerKinds.Settings, args, by, "the desk's settings tests", now, 60, VendorRig.Player, boot: null, dryRun), now);
    }
}
