using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The <c>examine</c> sheet's arguments and its appraisal on request, over the desk rig (docs/autopilot-steer-contract.md, "The doll and examine sheets"). What this proves: only the examine section takes <c>guid</c> and
/// <c>appraise</c>; an examine with no guid, of an object the client lacks, of one she does not hold, or with no examination window is refused by name; an unappraised item answers <c>appraised:false</c> with no lines;
/// <c>appraise:true</c> sends the client's own Identify, waits for the answer and writes the window's lines, and with no answer within the action's own timeout ends <c>appraise-timeout</c> on the rig's clock.
/// The window's real lines against the drawn panel are <c>GameExaminePanelTests</c>' (the dats); here the window is a stand-in that writes the panel's builder's lines.
/// </summary>
public sealed partial class SteerDeskTests
{
    private const uint Ring = 0x8000D001, Stray = 0x8000D002, Ghost = 0x8000D003;

    /// <summary>A stand-in examination window: a fixed box, and the item window's own lines with no colour.</summary>
    private sealed class WindowStandIn : ISteerDollUi
    {
        public SteerDollLayout? Doll() => null;

        public SteerExamineWindow? ExamineWindow() => new(300, 400, [new SteerImage(0x06001234, new SteerBox(0, 0, 300, 400))]);

        public IReadOnlyList<SteerExamineLine>? ItemLines(uint guid, Appraisal appraisal) => [.. GameExaminePanel.ItemLines(appraisal, NullLogSink.Instance).Select(static l => new SteerExamineLine(l, null))];
    }

    private static AceAppraisal RingAnswer() => new()
    {
        Success = true,
        Ints = new Dictionary<uint, int> { [AppraisalIds.ItemType] = 0x8, [AppraisalIds.Value] = 750, [AppraisalIds.Burden] = 30 },
        Strings = new Dictionary<uint, string> { [AppraisalIds.Name] = "Iron Ring" },
    };

    private DeskRig ExamineRig(bool window = true)
    {
        var rig = new DeskRig(output, dollUi: window ? new WindowStandIn() : null);
        var v = rig.World.Trip.Vendor;
        v.Arrive(Ring, "Iron Ring", 46, 0x8, 30, validLocations: (uint)(EquipMask.FingerWearLeft | EquipMask.FingerWearRight));
        v.Put(Ring, DeskRig.Self); // the desk rig's character, whose main pack it is
        v.Arrive(Stray, "Stray Ring", 47, 0x8, 30); // known to the client, never put in her pack
        v.R.Tick();
        return rig;
    }

    private static JsonElement ExamineSheet(DeskRig rig) => JsonDocument.Parse(rig.Disk.Files["sheets/examine.json"]).RootElement.Clone();

    [Fact]
    public void Only_the_examine_sheet_takes_a_guid_and_it_refuses_by_name_what_it_cannot_answer()
    {
        var rig = ExamineRig();
        rig.Drop("a", "sheet", "\"section\":\"examine\"");
        rig.Drop("b", "sheet", $"\"section\":\"armour\",\"guid\":\"{SteerJson.Guid(Ring)}\"", sequence: 2);
        rig.Drop("c", "sheet", "\"section\":\"examine\",\"guid\":\"ring\"", sequence: 3);
        rig.Drop("d", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ghost)}\"", sequence: 4);
        rig.Drop("e", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Stray)}\"", sequence: 5);
        rig.Drop("f", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\",\"appraise\":\"yes\"", sequence: 6);
        rig.Turn();
        Assert.Equal(("refused", "no-guid"), rig.Result("a"));
        Assert.Equal(("refused", "bad-args"), rig.Result("b"));
        Assert.Equal(("refused", "bad-args"), rig.Result("c"));
        Assert.Equal(("refused", "unknown-item"), rig.Result("d"));
        Assert.Equal(("refused", "not-held"), rig.Result("e"));
        Assert.Equal(("refused", "bad-args"), rig.Result("f"));

        var bare = ExamineRig(window: false);
        bare.Drop("g", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\"");
        bare.Turn();
        Assert.Equal(("refused", "no-window"), bare.Result("g"));
    }

    [Fact]
    public void An_unappraised_item_answers_appraised_false_with_no_lines_and_an_appraised_one_the_windows_lines()
    {
        var rig = ExamineRig();
        rig.Drop("a", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\"");
        rig.Turn();
        Assert.Equal(("done", "sheet:examine"), rig.Result("a"));
        var unappraised = ExamineSheet(rig);
        output.WriteLine(unappraised.GetRawText());
        Assert.Equal(["v", "section", "at_utc", "guid", "name", "appraised", "appraised_utc", "icon", "window", "lines"], unappraised.EnumerateObject().Select(p => p.Name));
        Assert.Equal((SteerJson.Guid(Ring), "Iron Ring", false), (unappraised.GetProperty("guid").GetString(), unappraised.GetProperty("name").GetString(), unappraised.GetProperty("appraised").GetBoolean()));
        Assert.Equal(JsonValueKind.Null, unappraised.GetProperty("appraised_utc").ValueKind);
        Assert.Empty(unappraised.GetProperty("lines").EnumerateArray());
        Assert.Equal(["id", "u", "o", "t", "e"], unappraised.GetProperty("icon").EnumerateObject().Select(p => p.Name));
        var window = unappraised.GetProperty("window");
        Assert.Equal((300, 400, "0x06001234", "Iron Ring"), (window.GetProperty("w").GetInt32(), window.GetProperty("h").GetInt32(), window.GetProperty("background").GetString(), window.GetProperty("title").GetString()));

        rig.World.Trip.Vendor.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, Ring, RingAnswer()));
        rig.Drop("b", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\"", sequence: 2);
        rig.Turn();
        var appraised = ExamineSheet(rig);
        output.WriteLine(appraised.GetRawText());
        Assert.True(appraised.GetProperty("appraised").GetBoolean());
        Assert.Equal(rig.Now, appraised.GetProperty("appraised_utc").GetString());
        Assert.True(rig.View.TryGetAppraisal(Ring, out var held));
        Assert.Equal(GameExaminePanel.ItemLines(held, NullLogSink.Instance), appraised.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("text").GetString()));
        Assert.All(appraised.GetProperty("lines").EnumerateArray(), l => Assert.Equal(JsonValueKind.Null, l.GetProperty("color").ValueKind));
    }

    [Fact]
    public void Appraise_sends_the_clients_identify_waits_for_the_answer_and_then_writes_the_lines()
    {
        var rig = ExamineRig();
        var before = rig.View.State.Appraisals.Sequence;
        rig.Drop("a", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\",\"appraise\":true");
        rig.Turn();
        Assert.Equal(("running", "appraising"), rig.Result("a"));
        Assert.False(rig.Disk.Files.ContainsKey("sheets/examine.json")); // nothing is answered before the appraisal
        rig.Drop("b", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\",\"appraise\":true", sequence: 2);
        rig.Turn();
        Assert.Equal(("refused", "busy"), rig.Result("b")); // one appraisal awaited at a time

        var r = rig.World.Trip.Vendor.R;
        r.Tick(); // the Identify goes out
        r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, Ring, RingAnswer()));
        r.Tick();
        rig.Turn();
        Assert.Equal(("done", "sheet:examine"), rig.Result("a"));
        Assert.True(rig.View.State.Appraisals.Sequence > before);
        var sheet = ExamineSheet(rig);
        Assert.True(sheet.GetProperty("appraised").GetBoolean());
        Assert.Contains("Value: 750", sheet.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("text").GetString()));
    }

    [Fact]
    public void Appraise_with_no_answer_within_the_identifys_own_timeout_ends_appraise_timeout_on_the_rigs_clock()
    {
        var rig = ExamineRig();
        rig.Drop("a", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\",\"appraise\":true");
        rig.Turn();
        Assert.Equal(("running", "appraising"), rig.Result("a"));
        rig.Advance(1);
        rig.Turn();
        Assert.Equal(("running", "appraising"), rig.Result("a")); // inside the wait

        rig.Advance(Lifestone.Client.Session.Actions.ActionPolicy.IdentifySeconds);
        rig.Turn();
        Assert.Equal(("failed", "appraise-timeout"), rig.Result("a"));
        Assert.False(rig.Disk.Files.ContainsKey("sheets/examine.json"));
    }

    [Fact]
    public void An_appraisal_still_awaited_when_the_desk_faults_is_ended_by_name_on_the_reopened_desk()
    {
        var rig = ExamineRig();
        rig.Drop("a", "sheet", $"\"section\":\"examine\",\"guid\":\"{SteerJson.Guid(Ring)}\",\"appraise\":true");
        rig.Turn();
        Assert.Equal(("running", "appraising"), rig.Result("a"));
        rig.Desk.Close("drill", rig.View);

        rig.Reopen();
        rig.Turn();
        Assert.Equal(("failed", "desk-fault"), rig.Result("a")); // the old desk's Identify is not the new desk's to follow
        var r = rig.World.Trip.Vendor.R;
        r.Tick();
        r.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, Ring, RingAnswer()));
        r.Tick();
        rig.Turn();
        Assert.Equal(("failed", "desk-fault"), rig.Result("a"));
        Assert.False(rig.Disk.Files.ContainsKey("sheets/examine.json"));
    }
}
