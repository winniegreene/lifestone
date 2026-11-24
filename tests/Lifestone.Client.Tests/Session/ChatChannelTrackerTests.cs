using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>
/// S05 chat-commands, the four new actions over the fake session: a command action is sent as its allow-listed row and completes Sent (or is refused for an opcode outside the table); a channel line is
/// confirmed by ACE's own echo, a ServerError on its WeenieError, Sent after 5 s of silence; a room line is confirmed by the player's own line in the room; the option change sends 0x0005 and applies its bit.
/// </summary>
public sealed class ChatChannelTrackerTests
{
    [Fact]
    public void A_command_action_is_sent_as_its_row_and_one_outside_the_table_is_refused()
    {
        var h = new ActionHarness();
        h.Present();
        var sent = h.Api.CommandAction(CommandMessage.Of(CommandOpcodes.ModifyCharacterSquelch, CommandField.Flag(true), CommandField.U32(0), CommandField.Str("Bob"), CommandField.U32(1)));
        h.Tick();
        var send = Assert.Single(h.Net.Of(FakeSendKind.CommandAction));
        Assert.Equal((0x0058u, "u:1 u:0 s:Bob u:1"), (send.Guid, send.Text));
        Assert.Equal(ActionOutcomeKind.Sent, sent.Outcome!.Value.Kind);

        var refused = h.Api.CommandAction(CommandMessage.Of(0x001D, CommandField.U32(1))); // swear: S07's typed message, not a row
        h.Tick();
        Assert.Equal(ActionOutcomeKind.Refused, refused.Outcome!.Value.Kind);
        Assert.Single(h.Net.Of(FakeSendKind.CommandAction));
    }

    [Fact]
    public void A_channel_line_is_confirmed_by_the_empty_sender_echo()
    {
        var h = new ActionHarness();
        h.Present();
        var line = h.Api.ChatChannel(0x800, "inc");
        h.Tick();
        Assert.Equal((CommandActions.ChatChannel, "u:2048 s:inc"), (h.Net.Of(FakeSendKind.CommandAction)[0].Guid, h.Net.Of(FakeSendKind.CommandAction)[0].Text));
        h.R.Reducer.OnChannelBroadcast(h.R.Context, h.Header, new ChannelBroadcastEvent(0x1000, string.Empty, "inc")); // another channel's echo is not it
        h.Tick();
        Assert.Null(line.Outcome);
        h.R.Reducer.OnChannelBroadcast(h.R.Context, h.Header, new ChannelBroadcastEvent(0x800, string.Empty, "inc"));
        h.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, line.Outcome!.Value.Kind);
    }

    [Fact]
    public void A_channel_line_fails_on_aces_error_and_is_sent_after_five_quiet_seconds()
    {
        var h = new ActionHarness();
        h.Present();
        var fellow = h.Api.ChatChannel(0x800, "inc");
        h.Tick();
        h.R.Reducer.OnWeenieError(h.R.Context, h.Header, new WeenieErrorEvent(0x050F, null));
        h.Tick();
        Assert.Equal((ActionOutcomeKind.ServerError, 0x050Fu), (fellow.Outcome!.Value.Kind, fellow.Outcome.Value.Code));

        var quiet = h.Api.ChatChannel(0x200, "hello");
        h.Tick();
        h.Tick(4.9);
        Assert.Null(quiet.Outcome);
        h.Tick(0.2);
        Assert.Equal(ActionOutcomeKind.Sent, quiet.Outcome!.Value.Kind);
    }

    [Fact]
    public void A_room_line_is_confirmed_by_the_players_own_line_in_the_room()
    {
        var h = new ActionHarness();
        h.Present();
        var line = h.Api.TurbineChat(2, 2, "hello");
        h.Tick();
        var send = Assert.Single(h.Net.Of(FakeSendKind.TurbineChat));
        Assert.Equal((2u, 2, "hello"), (send.Guid, send.Index, send.Text));
        h.R.Reducer.OnTurbineChat(h.R.Context, new TurbineChatMsg(TurbineChatBlobTypes.Event, 2, "Someone", "hi", 0x50000099, 0, 2, 0)); // another's line
        h.Tick();
        Assert.Null(line.Outcome);
        h.R.Reducer.OnTurbineChat(h.R.Context, new TurbineChatMsg(TurbineChatBlobTypes.Event, 2, "Amy", "hello", h.R.State.Self.Guid, 0, 2, 0));
        h.Tick();
        Assert.Equal(ActionOutcomeKind.Confirmed, line.Outcome!.Value.Kind);
        Assert.Equal(ActionOutcomeKind.Refused, h.Api.TurbineChat(0, 2, "x").Outcome!.Value.Kind); // room 0
    }

    [Fact]
    public void The_option_change_sends_0005_and_applies_its_bit_at_once()
    {
        var h = new ActionHarness();
        h.Present();
        h.R.Reducer.OnPlayerDescription(h.R.Context, new GameEventHeader(h.R.State.Self.Guid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options2 = 0x100 }); // the option words are known
        var before = h.R.State.Self.Qualities.CharacterOptions2;
        var set = h.Api.SetCharacterOption(PlayerOptionTable.HearRoleplayChat.Id, true);
        h.Tick();
        var single = Assert.Single(h.Net.Of(FakeSendKind.SetSingleCharacterOption)); // IAcSession.SendSetSingleCharacterOption: the same bytes as the allow-listed command (ChatChannelCodecTests)
        Assert.Equal((0x26u, 1u), (single.Guid, single.Amount));
        Assert.Empty(h.Net.Of(FakeSendKind.CommandAction));
        Assert.Equal(ActionOutcomeKind.Sent, set.Outcome!.Value.Kind);
        Assert.Equal(before | 0x800u, h.R.State.Self.Qualities.CharacterOptions2);
        Assert.Equal(ActionOutcomeKind.Refused, h.Api.SetCharacterOption(0x34, true).Outcome!.Value.Kind); // not a retail PlayerOption id (PlayerOptionTable)
    }

    [Fact]
    public void The_option_change_goes_before_the_description_and_the_description_replaces_the_words()
    {
        // 0x0005 carries the id and the value, not a word: gmRadarUI::ListenToElementMessage (11.6096 0x004D8210) sets the UI lock whenever a player system exists, and ACE's
        // GameActionSetSingleCharacterOption has no world guard. The description that follows is the server's truth.
        var h = new ActionHarness();
        h.Present();
        Assert.False(h.R.State.Self.Qualities.IsKnown);
        var set = h.Api.SetCharacterOption(0x33, true); // LockUI: word 2 bit 0x01000000
        h.Tick();
        var single = Assert.Single(h.Net.Of(FakeSendKind.SetSingleCharacterOption));
        Assert.Equal((0x33u, 1u), (single.Guid, single.Amount));
        Assert.Equal(ActionOutcomeKind.Sent, set.Outcome!.Value.Kind);
        Assert.Equal(0x01000000u, h.R.State.Self.Qualities.CharacterOptions2);

        h.R.Reducer.OnPlayerDescription(h.R.Context, new GameEventHeader(h.R.State.Self.Guid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options2 = 0x100 });
        Assert.Equal(0x100u, h.R.State.Self.Qualities.CharacterOptions2);
    }

    [Fact]
    public void The_option_change_keeps_the_session_only_overrides()
    {
        var h = new ActionHarness();
        h.Present();
        h.R.Reducer.OnPlayerDescription(h.R.Context, new GameEventHeader(h.R.State.Self.Guid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg { Options1 = 0, Options2 = 0x100 });
        h.Api.SetSessionOption(1, 0x200000, true); // a session-only change (D42): side-by-side vitals
        h.Tick();
        h.Api.SetCharacterOption(PlayerOptionTable.HearTradeChat.Id, true);
        h.Tick();
        var q = h.R.State.Self.Qualities;
        Assert.Equal((0x200000u, 0x300u), (q.CharacterOptions1, q.CharacterOptions2)); // the override still shows on top
        Assert.Equal((0u, 0x300u), (q.ServerOptions1, q.ServerOptions2)); // and only the sent bit reached the server's words
    }
}
