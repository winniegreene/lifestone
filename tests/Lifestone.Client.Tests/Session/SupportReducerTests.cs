using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The support pages' session side (docs/retail-ui.md section 23.23): the ping answer (GameEvent 0x01EA), the portal storm's lines, script and level
/// (0x02C9 to 0x02CC, <c>ClientUISystem::Handle_Misc__PortalStorm*</c>), the abuse report's answers (WeenieError 0x04B8 to 0x04BA, no chat line), and the
/// <see cref="IActionApi.RequestPing"/> and <see cref="IActionApi.ReportAbuse"/> actions.
/// </summary>
public sealed class SupportReducerTests
{
    private const uint Player = WorldActionRig.Player;

    private static void Storm(WorldActionRig r, PortalStormStage stage, float extent = 0f) =>
        r.H.R.Reducer.OnPortalStorm(r.H.R.Context, new GameEventHeader(Player, 7, 0x02C9u + (uint)stage), new PortalStormEvent(stage, extent));

    [Fact]
    public void A_ping_answer_raises_the_ping_notice()
    {
        var r = new WorldActionRig();
        r.H.R.Reducer.OnPingResponse(r.H.R.Context, new GameEventHeader(Player, 3, GameEventTypes.PingResponse));

        Assert.Single(r.H.R.Of<PingReturned>());
    }

    [Theory]
    [InlineData(PortalStormStage.Brewing, 0.4f, "This area is getting too crowded - a Portal Storm is brewing.", 0x1Au, 0f)]
    [InlineData(PortalStormStage.Imminent, 0.6f, "A Portal Storm is imminent - leave this crowded area!", 0x1Au, 1f)]
    public void A_brewing_or_imminent_storm_adds_its_spew_line_plays_the_script_then_raises_the_level(PortalStormStage stage, float extent, string line, uint type, float mod)
    {
        var r = new WorldActionRig();
        r.H.R.Events.Clear();
        Storm(r, stage, extent);

        var events = r.H.R.Events;
        var chat = Assert.IsType<ChatReceived>(events.First(e => e is ChatReceived or ObjectScriptPlayed or PortalStormChanged));
        Assert.Equal((ChatKind.Notice, type, line), (chat.Line.Kind, chat.Line.ChatType, chat.Line.Text));
        Assert.True(ChatLineText.TryFormat(chat.Line, Player, out var textType, out _));
        Assert.Equal(26, textType); // the spew box
        var script = Assert.Single(r.H.R.Of<ObjectScriptPlayed>());
        Assert.Equal((Player, (uint)DatReaderWriter.Enums.PlayScript.PortalStorm, mod), (script.Guid, script.ScriptType, script.Speed));
        Assert.Equal(115u, script.ScriptType);
        var level = Assert.Single(r.H.R.Of<PortalStormChanged>());
        Assert.Equal(extent, level.Extent);
        Assert.True(events.IndexOf(chat) < events.FindIndex(e => e is ObjectScriptPlayed));
        Assert.True(events.FindIndex(e => e is ObjectScriptPlayed) < events.FindIndex(e => e is PortalStormChanged));
    }

    [Fact]
    public void The_storm_itself_adds_a_chat_line_of_type_0_and_subsiding_a_spew_line_both_at_level_0_without_a_script()
    {
        var r = new WorldActionRig();
        r.H.R.Events.Clear();
        Storm(r, PortalStormStage.Stormed);
        Storm(r, PortalStormStage.Subsided);

        var chats = r.H.R.Of<ChatReceived>().ToArray();
        var lines = chats.Select(static c => (c.Line.Kind, c.Line.ChatType, c.Line.Text)).ToArray();
        Assert.Equal(
            [(ChatKind.System, 0u, "The Portal Storm has teleported you away from the crowded area!"), (ChatKind.Notice, 0x1Au, "The Portal Storm has subsided")],
            lines);
        var shown = chats.Select(static c => ChatLineText.TryFormat(c.Line, Player, out var textType, out _) ? textType : -1).ToArray();
        Assert.Equal([0, 26], shown); // the type shown: retail's log text type 0, then the spew box
        Assert.Empty(r.H.R.Of<ObjectScriptPlayed>());
        Assert.Equal([new PortalStormChanged(PortalStormNotice.Stormed, 0f), new PortalStormChanged(PortalStormNotice.Subsided, 0f)], r.H.R.Of<PortalStormChanged>());
    }

    [Fact]
    public void No_script_plays_before_the_player_is_known()
    {
        var r = new WorldActionRig(present: false);
        Assert.Equal(0u, r.H.State.Self.Guid);
        r.H.R.Events.Clear();
        Storm(r, PortalStormStage.Brewing, 0.4f);

        Assert.Empty(r.H.R.Of<ObjectScriptPlayed>());
        Assert.Single(r.H.R.Of<PortalStormChanged>());
    }

    [Theory]
    [InlineData(0x04B8u)]
    [InlineData(0x04B9u)]
    [InlineData(0x04BAu)]
    public void An_abuse_reports_answer_shows_no_chat_line_but_reaches_the_page_as_an_event(uint code)
    {
        var r = new WorldActionRig();
        r.H.R.Events.Clear();
        r.WeenieError(code);

        Assert.False(WeenieErrorText.RetailShows(code));
        Assert.True(WeenieErrorText.IsAbuseReportAnswer(code));
        Assert.False(WeenieErrorText.IsRetailTextUnknown(code));
        var chat = Assert.Single(r.H.R.Of<ChatReceived>());
        Assert.Equal((ChatKind.WeenieError, code), (chat.Line.Kind, chat.Line.ChatType));
        Assert.False(ChatLineText.TryFormat(chat.Line, Player, out _, out _));
        Assert.Contains(r.H.Log.Entries, static e => e.Message.Contains("shown on the abuse page", StringComparison.Ordinal));
    }

    [Fact]
    public void A_ping_request_is_sent_and_completes_as_sent()
    {
        var r = new WorldActionRig();
        var ping = r.Api.RequestPing();
        r.Tick();

        Assert.Single(r.H.Net.Of(FakeSendKind.PingRequest));
        Assert.Equal(ActionOutcomeKind.Sent, ping.Outcome!.Value.Kind);
        Assert.Contains("0x01EA", ping.Outcome.Value.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void An_abuse_report_sends_the_name_status_1_and_the_complaint_and_completes_as_sent()
    {
        var r = new WorldActionRig();
        var report = r.Api.ReportAbuse("Grief Er", "spoke rudely");
        r.Tick();

        var sent = Assert.Single(r.H.Net.Of(FakeSendKind.AbuseLogRequest));
        Assert.Equal(("Grief Er", 1u, "spoke rudely"), (sent.Target, sent.Amount, sent.Text));
        Assert.Equal(ActionOutcomeKind.Sent, report.Outcome!.Value.Kind);
        Assert.Contains("no answer comes", report.Outcome.Value.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "spoke rudely")]
    [InlineData("Grief Er", "")]
    [InlineData("Griéf", "spoke rudely")]
    public void An_abuse_report_without_both_fields_or_with_a_non_ascii_name_is_refused(string name, string complaint)
    {
        var r = new WorldActionRig();
        var report = r.Api.ReportAbuse(name, complaint);
        r.Tick();

        Assert.Empty(r.H.Net.Of(FakeSendKind.AbuseLogRequest));
        Assert.Equal(ActionOutcomeKind.Refused, report.Outcome!.Value.Kind);
    }
}
