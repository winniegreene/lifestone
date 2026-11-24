using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Social;

/// <summary>The fellowship codecs (retail-gap S08) against ACE's writers, the dispatcher's routing and malformed path, and the eleven sends' bytes in ACE's reader order.</summary>
public sealed class SocialCodecTests
{
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);
    private static readonly AceFellowshipWriters.Fellow Ann = new(0x50000001, 12, 100, 200, 300, "Ann");
    private static readonly AceFellowshipWriters.Fellow Bob = new(0x50000002, 30, 150, 250, 350, "Bob");
    private static readonly AceFellowshipWriters.Fellow Cy = new(0x50000012, 5, 50, 60, 70, "Cy");

    [Fact]
    public void A_full_update_with_one_member_reads_every_field_and_the_lock_table()
    {
        var message = AceFellowshipWriters.FullUpdate(4, "Wanderers", Ann.Guid, shareXp: true, evenSplit: false, open: true, locked: false, departed: null, locks: [("Quest", 77)], Ann);

        Assert.True(SocialCodecs.TryParseFullUpdate(message, out var update, out var reason), reason);
        Assert.Equal((ushort)16, update.TableSize);
        Assert.Single(update.Fellows);
        var (guid, fellow) = update.Fellows[0];
        Assert.Equal(Ann.Guid, guid);
        Assert.Equal(new FellowDesc(0, 0, 12, 100, 200, 300, 99, 198, 297, 0x10, "Ann"), fellow);
        Assert.Equal("Wanderers", update.Name);
        Assert.Equal(Ann.Guid, update.Leader);
        Assert.Equal((1u, 0u, 1u, 0u), (update.ShareXp, update.EvenSplit, update.Open, update.Locked));
        Assert.Empty(update.Departed);
        Assert.True(update.HasLockTable);
        Assert.Equal(new FellowshipLockDesc("Quest", 0, 0, 0, 77, 1), Assert.Single(update.Locks));
    }

    [Fact]
    public void Three_members_and_departed_entries_keep_wire_order_and_the_lock_table_may_be_absent()
    {
        var message = AceFellowshipWriters.FullUpdate(4, "F", Bob.Guid, true, true, false, true, departed: [(0x50000009, 1234), (0x5000000A, -5)], locks: null, Ann, Cy, Bob);

        Assert.True(SocialCodecs.TryParseFullUpdate(message, out var update, out var reason), reason);
        Assert.Equal([Ann.Guid, Cy.Guid, Bob.Guid], update.Fellows.Select(static f => f.Guid));
        Assert.Equal([(0x50000009u, 1234), (0x5000000Au, -5)], update.Departed.ToArray());
        Assert.False(update.HasLockTable);
        Assert.Equal(1u, update.Locked);
    }

    [Fact]
    public void A_full_update_is_refused_with_a_reason()
    {
        var good = AceFellowshipWriters.FullUpdate(4, "F", Ann.Guid, true, false, false, false, null, [], Ann);
        Assert.False(SocialCodecs.TryParseFullUpdate(good.AsSpan(0, 74), out _, out var cut));
        Assert.Contains("cut short", cut, StringComparison.Ordinal);
        Assert.False(SocialCodecs.TryParseFullUpdate([.. good, 1, 2, 3, 4, 5], out _, out var tail));
        Assert.Contains("unread bytes", tail, StringComparison.Ordinal);
        var twice = AceFellowshipWriters.FullUpdate(4, "F", Ann.Guid, true, false, false, false, null, [], Ann, Ann);
        Assert.False(SocialCodecs.TryParseFullUpdate(twice, out _, out var duplicate));
        Assert.Contains("appears twice", duplicate, StringComparison.Ordinal);
        var noBuckets = (byte[])good.Clone();
        noBuckets[18] = 0; // the fellows table's bucket count (after the 16-byte F7B0 envelope and the u16 count)
        noBuckets[19] = 0;
        Assert.False(SocialCodecs.TryParseFullUpdate(noBuckets, out _, out var buckets));
        Assert.Contains("no buckets", buckets, StringComparison.Ordinal);
        var tooMany = (byte[])good.Clone();
        tooMany[16] = 0xFF;
        Assert.False(SocialCodecs.TryParseFullUpdate(tooMany, out _, out var fit));
        Assert.Contains("cannot fit", fit, StringComparison.Ordinal);
    }

    [Fact]
    public void Update_fellow_quit_dismiss_disband_and_the_done_events_parse()
    {
        Assert.True(SocialCodecs.TryParseUpdateFellow(AceFellowshipWriters.UpdateFellow(5, Bob, shareLoot: true, type: 3), out var update, out var reason), reason);
        Assert.Equal(Bob.Guid, update.Guid);
        Assert.Equal(2u, update.Fellow.ShareLoot);
        Assert.Equal(3u, update.UpdateType);
        Assert.Equal("Bob", update.Fellow.Name);
        Assert.False(SocialCodecs.TryParseUpdateFellow([.. AceFellowshipWriters.UpdateFellow(5, Bob, false, 1), 0], out _, out _));

        Assert.True(SocialCodecs.TryParseMember(AceFellowshipWriters.Member(6, 0x00A3, Cy.Guid), out var quit, out _));
        Assert.Equal(Cy.Guid, quit.Guid);
        Assert.False(SocialCodecs.TryParseMember(AceFellowshipWriters.Empty(6, 0x00A4), out _, out var none));
        Assert.Equal("not exactly one u32 guid", none);

        Assert.True(SocialCodecs.TryParseEmpty(AceFellowshipWriters.Empty(7, 0x02BF), out _));
        Assert.False(SocialCodecs.TryParseEmpty(AceFellowshipWriters.Member(7, 0x02BF, 1), out _));

        Assert.True(SocialCodecs.TryParseUpdateDone(AceFellowshipWriters.Empty(8, 0x01C9), out var noWord, out _));
        Assert.Null(noWord);
        Assert.True(SocialCodecs.TryParseUpdateDone(AceFellowshipWriters.Member(8, 0x01CA, 9), out var word, out _));
        Assert.Equal(9u, word);
        Assert.False(SocialCodecs.TryParseUpdateDone([.. AceFellowshipWriters.Member(8, 0x01CA, 9), 1], out _, out _));
    }

    [Fact]
    public void The_dispatcher_routes_each_fellowship_event_and_reports_a_malformed_one()
    {
        var handler = new Recorder();
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.FullUpdate(1, "F", Ann.Guid, true, false, false, false, null, [], Ann), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.UpdateFellow(2, Bob, false, 2), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.Member(3, 0x00A3, Bob.Guid), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.Member(4, 0x00A4, Cy.Guid), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.Empty(5, 0x02BF), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.Empty(6, 0x01C9), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceFellowshipWriters.Empty(7, 0x01CA), handler).Outcome);
        Assert.Equal(["full:1", "fellow:50000002:2", "quit:50000002", "dismiss:50000012", "disband", "done:1C9", "done:1CA"], handler.Calls);

        var bad = InboundDispatcher.Dispatch(Context, AceFellowshipWriters.Member(8, 0x00A3, 1).AsSpan(0, 18), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.Contains("0x00A3 FellowshipQuit", Assert.Single(handler.Malformed), StringComparison.Ordinal);
    }

    [Fact]
    public void The_eleven_sends_are_laid_out_as_ace_reads_them()
    {
        // F7B1, the sequence, the type, then the payload ACE's handler reads (GameActionFellowship*.cs, GameActionAddFriend.cs, GameActionRemoveFriend.cs, GameActionRemoveAllFriends.cs,
        // GameActionSetSingleCharacterOption.cs: ReadString16L and ReadUInt32 in this order).
        Assert.Equal("B1F70000" + "09000000" + "A2000000" + "03004A6F65000000" + "01000000", Bytes(w => SocialCodecs.WriteCreate(w, 9, "Joe", true)));
        Assert.Equal("B1F70000" + "09000000" + "A3000000" + "01000000", Bytes(w => SocialCodecs.WriteQuit(w, 9, true)));
        Assert.Equal("B1F70000" + "09000000" + "A4000000" + "02000050", Bytes(w => SocialCodecs.WriteDismiss(w, 9, 0x50000002)));
        Assert.Equal("B1F70000" + "09000000" + "A5000000" + "02000050", Bytes(w => SocialCodecs.WriteRecruit(w, 9, 0x50000002)));
        Assert.Equal("B1F70000" + "09000000" + "A6000000" + "00000000", Bytes(w => SocialCodecs.WriteUpdateRequest(w, 9, false)));
        Assert.Equal("B1F70000" + "09000000" + "90020000" + "02000050", Bytes(w => SocialCodecs.WriteAssignNewLeader(w, 9, 0x50000002)));
        Assert.Equal("B1F70000" + "09000000" + "91020000" + "01000000", Bytes(w => SocialCodecs.WriteChangeOpenness(w, 9, true)));
        Assert.Equal("B1F70000" + "09000000" + "18000000" + "02004162", Bytes(w => SocialCodecs.WriteAddFriend(w, 9, "Ab")));
        Assert.Equal("B1F70000" + "09000000" + "17000000" + "07000050", Bytes(w => SocialCodecs.WriteRemoveFriend(w, 9, 0x50000007)));
        Assert.Equal("B1F70000" + "09000000" + "25000000", Bytes(w => SocialCodecs.WriteRemoveAllFriends(w, 9)));
        Assert.Equal("CDF70000" + "00000000" + "00000000", Bytes(static w => SocialCodecs.WriteFriendsOld(w, 0, string.Empty))); // /friends old: top level, command 0, an empty String16L padded to 4
        Assert.Equal("B1F70000" + "09000000" + "05000000" + "27000000" + "01000000", Bytes(w => MagicActionCodecs.WriteSetSingleCharacterOption(w, 9, 0x27, true)));
    }

    private static string Bytes(Action<PacketWriter> write)
    {
        var writer = new PacketWriter();
        write(writer);
        return Convert.ToHexString(writer.ToArray());
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnFellowshipFullUpdate(in InboundContext context, in GameEventHeader header, FellowshipFullUpdateMsg message) => Calls.Add($"full:{message.Fellows.Length}");

        public void OnFellowshipUpdateFellow(in InboundContext context, in GameEventHeader header, in FellowshipUpdateFellowEvent message) => Calls.Add($"fellow:{message.Guid:X8}:{message.UpdateType}");

        public void OnFellowshipQuit(in InboundContext context, in GameEventHeader header, in FellowshipMemberEvent message) => Calls.Add($"quit:{message.Guid:X8}");

        public void OnFellowshipDismiss(in InboundContext context, in GameEventHeader header, in FellowshipMemberEvent message) => Calls.Add($"dismiss:{message.Guid:X8}");

        public void OnFellowshipDisband(in InboundContext context, in GameEventHeader header) => Calls.Add("disband");

        public void OnFellowshipUpdateDone(in InboundContext context, in GameEventHeader header, uint eventType) => Calls.Add($"done:{eventType:X}");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
