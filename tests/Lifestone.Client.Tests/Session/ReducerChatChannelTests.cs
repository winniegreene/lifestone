using System.Collections.Immutable;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session;

/// <summary>S05 chat-commands, the read model: the rooms (0x0295), the room lines and answers (0xF7DE), the channel lines (0x0147), the age answer (0x01C3), the squelch DB (0x01F4) and its reset.</summary>
public sealed class ReducerChatChannelTests
{
    private static ReducerHarness InWorld()
    {
        var h = new ReducerHarness();
        h.EnterWorld();
        h.ClearEvents();
        return h;
    }

    private static GameEventHeader Header(uint type) => new(ReducerHarness.PlayerGuid, 1, type);

    [Fact]
    public void A_room_event_is_a_TurbineChat_line_and_a_response_is_an_answer()
    {
        var h = InWorld();
        h.Reducer.OnTurbineChat(h.Context, new TurbineChatMsg(TurbineChatBlobTypes.Event, 3, "Bob", "wts", 0x50000002, 0, 3, 0));
        h.Reducer.OnTurbineChat(h.Context, new TurbineChatMsg(TurbineChatBlobTypes.Response, 0, "", "", 0, 0, 0, 7));
        var line = Assert.Single(h.Of<ChatReceived>()).Line;
        Assert.Equal(ChatKind.TurbineChat, line.Kind);
        Assert.Equal(3u, line.ChatType);
        Assert.Equal("Bob", line.Sender);
        Assert.Equal(new TurbineChatAnswered(7, 0), Assert.Single(h.Of<TurbineChatAnswered>()));
    }

    [Fact]
    public void A_channel_broadcast_keeps_the_channel_and_an_empty_sender_is_the_players_own()
    {
        var h = InWorld();
        h.Reducer.OnChannelBroadcast(h.Context, Header(0x0147), new ChannelBroadcastEvent(0x800, string.Empty, "inc"));
        var line = Assert.Single(h.Of<ChatReceived>()).Line;
        Assert.Equal(ChatKind.ChannelBroadcast, line.Kind);
        Assert.Equal(0x800u, line.ChatType);
        Assert.Null(line.Sender);
    }

    [Fact]
    public void The_age_answer_reads_as_retail_prints_it()
    {
        var h = InWorld();
        h.Reducer.OnQueryAgeResponse(h.Context, Header(0x01C3), new QueryAgeResponseEvent(string.Empty, "2h 3m"));
        h.Reducer.OnQueryAgeResponse(h.Context, Header(0x01C3), new QueryAgeResponseEvent("Bob", "1d"));
        var lines = h.Of<ChatReceived>();
        Assert.Equal("You have played for 2h 3m.", lines[0].Line.Text);
        Assert.Equal("Bob has played for 1d.", lines[1].Line.Text);
        Assert.Equal(0u, lines[0].Line.ChatType);
    }

    [Fact]
    public void The_squelch_db_is_kept_and_cleared_at_the_next_world_entry()
    {
        var h = InWorld();
        var db = new SquelchDbEvent([], [(0x50000002u, new SquelchInfoWire([4, 4, 4, 4], "Bob", false))], new SquelchInfoWire([], string.Empty, false));
        h.Reducer.OnSetSquelchDb(h.Context, Header(0x01F4), db);
        Assert.Equal("Bob", Assert.Single(h.State.Squelches.Characters).Name);
        Assert.Equal(new SquelchesChanged(1), Assert.Single(h.Of<SquelchesChanged>()));
        h.Reducer.OnTurbineChatChannels(h.Context, Header(0x0295), new TurbineChatChannelsEvent(0, 2, 3, 4, 5, 10, 0, 7, 8, 9));
        Assert.True(h.State.ChatRooms.IsKnown);

        h.ClearEvents();
        h.Phase(SessionPhase.InWorld, SessionPhase.EnteringWorld);
        Assert.Empty(h.State.Squelches.Characters);
        Assert.False(h.State.ChatRooms.IsKnown);
        Assert.Contains(new SquelchesChanged(0), h.Of<SquelchesChanged>());
    }

    [Fact]
    public void The_character_list_keeps_the_TurbineChat_flag_as_nonzero()
    {
        var h = new ReducerHarness();
        h.Reducer.OnCharacterList(h.Context, new CharacterListMsg(0, [], 0, 11, "a", 2, 1));
        Assert.True(h.State.Characters.UseTurbineChat);
        h.Reducer.OnCharacterList(h.Context, new CharacterListMsg(0, ImmutableArray<CharacterListEntry>.Empty, 0, 11, "a", 0, 1));
        Assert.False(h.State.Characters.UseTurbineChat);
    }

    [Fact]
    public void The_squelch_rules_follow_SquelchDB_IsSquelched()
    {
        var db = SquelchState.From(new SquelchDbEvent(
            [("acct", 1u)],
            [(0x50000002u, new SquelchInfoWire([1u << 2, 1u << 2, 1u << 2, 1u << 2], "Bob", false)), (0x50000003u, new SquelchInfoWire([uint.MaxValue, uint.MaxValue, uint.MaxValue, uint.MaxValue], "Zed", false))],
            new SquelchInfoWire([1u << 6], string.Empty, false)));
        Assert.True(db.IsSquelched(0x50000002, string.Empty, 2)); // Bob's speech
        Assert.False(db.IsSquelched(0x50000002, string.Empty, 3)); // not his tells
        Assert.True(db.IsSquelched(0x50000003, string.Empty, 1)); // "all" needs every bit
        Assert.False(db.IsSquelched(0x50000002, string.Empty, 1));
        Assert.True(db.IsSquelched(0, string.Empty, 6)); // combat squelched globally
        Assert.False(db.IsSquelched(0x50000003, string.Empty, 17)); // spellcasting is never a person's
        Assert.False(db.IsSquelched(0x50000003, string.Empty, 5)); // System is not a legal type
        Assert.True(db.IsSquelched(0x50000009, "acct", 2)); // the account hash
    }
}
