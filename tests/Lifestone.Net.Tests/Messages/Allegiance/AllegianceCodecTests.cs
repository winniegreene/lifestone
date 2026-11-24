using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Allegiance;

/// <summary>A member for <see cref="AceAllegianceWriters"/> (ACE's <c>AllegianceData</c> fields).</summary>
internal sealed record AceMember(uint Id, string Name, ushort Rank = 1, uint Level = 10, bool Online = true, uint Tithed = 0, byte Gender = 2, byte Heritage = 1, bool MayPassup = false);

/// <summary>
/// ACE's allegiance writers (retail-gap S07), written here from ACE's source independently of Lifestone.Net's codecs: <c>GameEventAllegianceUpdate</c> (u32 rank, then the profile),
/// <c>AllegianceProfileExtensions.Write</c> (u32 total members, u32 total vassals, the hierarchy), <c>AllegianceHierarchyExtensions.Write</c> (u16 record count, u16 0x000B, the officers
/// PackableHashTable with header buckets 256, the titles as a u32 count of String16L, four u32, two String16L, the chat room, the position as cell, Vector3, W X Y Z, the name, u32, u32 lock,
/// i32 approved vassal, the monarch's data, then each record as u32 parent and data), <c>AllegianceDataExtensions.Write</c> (bitfield HasAllegianceAge | HasPackedLevel, LoggedIn when online),
/// <c>GameEventAllegianceLoginNotification</c>, <c>GameEventAllegianceInfoResponse</c> and <c>GameEventAllegianceAllegianceUpdateDone</c>.
/// </summary>
internal static class AceAllegianceWriters
{
    public const uint Player = 0x50000001;

    public static byte[] Update(uint sequence, uint rank, uint members, uint vassals, string name, AceMember? monarch, (uint Parent, AceMember Member)[] records, (uint Guid, uint Level)[]? officers = null, string[]? titles = null, ushort version = 0x000B) =>
        Event(sequence, 0x0020, w =>
        {
            w.Write(rank);
            Profile(w, members, vassals, name, monarch, records, officers, titles, version);
        });

    public static byte[] Info(uint sequence, uint target, uint members, uint vassals, string name, AceMember? monarch, (uint Parent, AceMember Member)[] records) =>
        Event(sequence, 0x027C, w =>
        {
            w.Write(target);
            Profile(w, members, vassals, name, monarch, records, null, null, 0x000B);
        });

    public static byte[] Login(uint sequence, uint member, bool online) => Event(sequence, 0x027A, w =>
    {
        w.Write(member);
        w.Write(Convert.ToUInt32(online));
    });

    public static byte[] Done(uint sequence, uint error = 0) => Event(sequence, 0x01C8, w => w.Write(error));

    public static byte[] Aborted(uint sequence, uint error) => Event(sequence, 0x0003, w => w.Write(error));

    public static void Data(BinaryWriter w, AceMember m, bool packLevel = true, bool age = true)
    {
        uint bits = (age ? 4u : 0) | (packLevel ? 8u : 0) | (m.Online ? 1u : 0) | (m.MayPassup ? 0x10u : 0);
        w.Write(m.Id);
        w.Write(0u);
        w.Write(m.Tithed);
        w.Write(bits);
        w.Write(m.Gender);
        w.Write(m.Heritage);
        w.Write(m.Rank);
        if (packLevel)
        {
            w.Write(m.Level);
        }

        w.Write((ushort)0);
        w.Write((ushort)0);
        if (age)
        {
            w.Write(0u);
            w.Write(0u);
        }
        else
        {
            w.Write(0UL);
        }

        AceWireWriters.WriteString16L(w, m.Name);
    }

    private static void Profile(BinaryWriter w, uint members, uint vassals, string name, AceMember? monarch, (uint Parent, AceMember Member)[] records, (uint Guid, uint Level)[]? officers, string[]? titles, ushort version)
    {
        w.Write(members);
        w.Write(vassals);
        var count = (ushort)(monarch is null ? 0 : 1 + records.Length);
        w.Write(count);
        w.Write(version);
        officers ??= [];
        w.Write((ushort)officers.Length);
        w.Write((ushort)256);
        foreach (var (guid, level) in officers)
        {
            w.Write(guid);
            w.Write(level);
        }

        titles ??= [];
        w.Write(titles.Length);
        foreach (var title in titles)
        {
            AceWireWriters.WriteString16L(w, title);
        }

        w.Write(0u);
        w.Write(0u);
        w.Write(0u);
        w.Write(0u);
        AceWireWriters.WriteString16L(w, string.Empty);
        AceWireWriters.WriteString16L(w, string.Empty);
        w.Write(monarch is null ? 0u : 0x7E000001u);
        w.Write(0u);
        w.Write(0f);
        w.Write(0f);
        w.Write(0f);
        w.Write(1f);
        w.Write(0f);
        w.Write(0f);
        w.Write(0f);
        AceWireWriters.WriteString16L(w, name);
        w.Write(0u);
        w.Write(0u);
        w.Write(0);
        if (monarch is not null)
        {
            Data(w, monarch);
            foreach (var (parent, member) in records)
            {
                w.Write(parent);
                Data(w, member);
            }
        }
    }

    private static byte[] Event(uint sequence, uint type, Action<BinaryWriter> payload)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            payload(writer);
        }

        return AceWireWriters.GameEvent(Player, sequence, type, stream.ToArray());
    }
}

/// <summary>The allegiance codecs (retail-gap S07) against ACE's writers, retail's version gates, the dispatcher's routing, and the actions' bytes in ACE's reader order.</summary>
public sealed class AllegianceCodecTests
{
    private const string Envelope = "B1F70000";
    private const uint Player = AceAllegianceWriters.Player;
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);
    private static readonly AceMember Monarch = new(0x50000010, "Monarch One", 3, 60);
    private static readonly AceMember Patron = new(0x50000011, "Patron Two", 2, 40, Online: false);
    private static readonly AceMember Self = new(Player, "Self Three", 2, 30, Tithed: 1234);
    private static readonly AceMember VassalA = new(0x50000020, "Vassal A", 1, 10, Tithed: 55);
    private static readonly AceMember VassalB = new(0x50000021, "Vassal B", 1, 11, Online: false, Tithed: 66);

    [Fact]
    public void No_allegiance_is_aces_empty_form()
    {
        var message = AceAllegianceWriters.Update(1, 0, 0, 0, string.Empty, null, []);

        Assert.True(AllegianceCodecs.TryParseAllegianceUpdate(message, out var update, out var reason), reason);
        Assert.Equal(0u, update.Rank);
        Assert.Equal(0u, update.Profile.TotalMembers);
        Assert.Equal(0x000B, update.Profile.Hierarchy.OldVersion);
        Assert.Empty(update.Profile.Hierarchy.Nodes);
        Assert.Equal(256, update.Profile.Hierarchy.OfficerBuckets);
        Assert.Equal(string.Empty, update.Profile.Hierarchy.Name);
    }

    [Fact]
    public void A_full_profile_reads_every_record_in_wire_order_with_its_parent()
    {
        var message = AceAllegianceWriters.Update(2, 2, 6, 2, "The Order", Monarch, [(Monarch.Id, Patron), (Patron.Id, Self), (Player, VassalA), (Player, VassalB)]);

        Assert.True(AllegianceCodecs.TryParseAllegianceUpdate(message, out var update, out var reason), reason);
        var p = update.Profile;
        Assert.Equal((6u, 2u), (p.TotalMembers, p.TotalVassals));
        Assert.Equal("The Order", p.Hierarchy.Name);
        Assert.Equal(0x7E000001u, p.Hierarchy.ChatRoomId);
        Assert.Equal(5, p.Hierarchy.Nodes.Length);
        Assert.Equal((0u, Monarch.Id), (p.Hierarchy.Nodes[0].Parent, p.Hierarchy.Nodes[0].Data.Id));
        Assert.Equal((Monarch.Id, Patron.Id), (p.Hierarchy.Nodes[1].Parent, p.Hierarchy.Nodes[1].Data.Id));
        Assert.Equal((Patron.Id, Player), (p.Hierarchy.Nodes[2].Parent, p.Hierarchy.Nodes[2].Data.Id));
        var self = p.Hierarchy.Nodes[2].Data;
        Assert.Equal(("Self Three", (ushort)2, (uint?)30, 1234u), (self.Name, self.Rank, self.Level, self.CpTithed));
        Assert.True(self.LoggedIn);
        Assert.False(p.Hierarchy.Nodes[1].Data.LoggedIn);
        Assert.Equal(0u, self.Bitfield & AllegianceRecord.MayPassupExperienceBit);
    }

    [Fact]
    public void Officers_and_titles_are_read_when_present()
    {
        var message = AceAllegianceWriters.Update(3, 3, 1, 0, "Solo", Monarch, [], [(0x50000099, 2)], ["Speaker", "Seneschal", "Castellan"]);

        Assert.True(AllegianceCodecs.TryParseAllegianceUpdate(message, out var update, out var reason), reason);
        Assert.Equal([(0x50000099u, 2u)], update.Profile.Hierarchy.Officers.ToArray());
        Assert.Equal(["Speaker", "Seneschal", "Castellan"], update.Profile.Hierarchy.OfficerTitles.ToArray());
    }

    [Fact]
    public void A_record_without_a_packed_level_may_pass_up_and_one_without_an_age_reads_the_double()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream))
        {
            w.Write(1u);
            w.Write(1u);
            w.Write(0u);
            w.Write((ushort)1);
            w.Write((ushort)0x000B);
            w.Write((ushort)0);
            w.Write((ushort)256);
            w.Write(0);
            for (var i = 0; i < 4; i++)
            {
                w.Write(0u);
            }

            AceWireWriters.WriteString16L(w, string.Empty);
            AceWireWriters.WriteString16L(w, string.Empty);
            w.Write(0u);
            w.Write(new byte[32]);
            AceWireWriters.WriteString16L(w, "Solo");
            w.Write(0u);
            w.Write(0u);
            w.Write(0);
            AceAllegianceWriters.Data(w, Monarch, packLevel: false, age: false);
        }

        var message = AceWireWriters.GameEvent(Player, 4, 0x0020, stream.ToArray());
        Assert.True(AllegianceCodecs.TryParseAllegianceUpdate(message, out var update, out var reason), reason);
        var monarch = update.Profile.Hierarchy.Nodes[0].Data;
        Assert.Null(monarch.Level);
        Assert.NotEqual(0u, monarch.Bitfield & AllegianceRecord.MayPassupExperienceBit); // retail sets it when the level is not packed
        Assert.Equal("Monarch One", monarch.Name);
    }

    [Fact]
    public void A_version_5_hierarchy_skips_the_old_word_in_the_officers_place()
    {
        using var stream = new MemoryStream();
        using (var w = new BinaryWriter(stream))
        {
            w.Write(0u); // rank
            w.Write(1u);
            w.Write(0u);
            w.Write((ushort)1);
            w.Write((ushort)5);
            w.Write(0xDEADBEEFu); // the old word
            for (var i = 0; i < 4; i++)
            {
                w.Write(0u);
            }

            AceWireWriters.WriteString16L(w, "motd");
            AceWireWriters.WriteString16L(w, "by");
            w.Write(77u); // chat room (version 4 and later)
            AceAllegianceWriters.Data(w, Monarch);
        }

        var message = AceWireWriters.GameEvent(Player, 5, 0x0020, stream.ToArray());
        Assert.True(AllegianceCodecs.TryParseAllegianceUpdate(message, out var update, out var reason), reason);
        Assert.Equal(5, update.Profile.Hierarchy.OldVersion);
        Assert.Equal("motd", update.Profile.Hierarchy.Motd);
        Assert.Equal(77u, update.Profile.Hierarchy.ChatRoomId);
        Assert.Equal(string.Empty, update.Profile.Hierarchy.Name); // version 8 and later
        Assert.Equal(Monarch.Id, Assert.Single(update.Profile.Hierarchy.Nodes).Data.Id);
    }

    [Fact]
    public void A_cut_short_or_over_long_message_is_refused_with_its_offset()
    {
        var message = AceAllegianceWriters.Update(6, 2, 3, 1, "The Order", Monarch, [(Monarch.Id, Self), (Player, VassalA)]);

        Assert.False(AllegianceCodecs.TryParseAllegianceUpdate([.. message, 0], out _, out var longer));
        Assert.Contains("unread bytes", longer, StringComparison.Ordinal);
        Assert.False(AllegianceCodecs.TryParseAllegianceUpdate(message.AsSpan(0, message.Length - 3), out _, out var shorter));
        Assert.Contains("record 2 of 3", shorter, StringComparison.Ordinal);
        Assert.Contains("offset", shorter, StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_with_less_than_0x20_bytes_left_is_refused()
    {
        var message = AceAllegianceWriters.Update(7, 1, 1, 0, "Solo", Monarch, []);
        // The monarch's record is 52 bytes (36 of words and a 16-byte String16L); 30 fewer leave 22, under retail's 0x20.
        Assert.False(AllegianceCodecs.TryParseAllegianceUpdate(message.AsSpan(0, message.Length - 30), out _, out var reason));
        Assert.Contains("record 0 of 1", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void The_events_and_the_info_response_parse()
    {
        Assert.True(AllegianceCodecs.TryParseLoginNotification(AceAllegianceWriters.Login(1, VassalA.Id, true), out var login));
        Assert.Equal(new AllegianceLoginNotificationEvent(VassalA.Id, true), login);
        Assert.True(AllegianceCodecs.TryParseUpdateDone(AceAllegianceWriters.Done(2), out var done));
        Assert.Equal(0u, done.Error);
        Assert.True(AllegianceCodecs.TryParseUpdateAborted(AceAllegianceWriters.Aborted(3, 0x0414), out var aborted));
        Assert.Equal(0x0414u, aborted.Error);
        Assert.False(AllegianceCodecs.TryParseUpdateDone(AceAllegianceWriters.Done(2).AsSpan(0, 15), out _));

        var info = AceAllegianceWriters.Info(4, VassalA.Id, 3, 0, "The Order", Self, [(Player, VassalA)]);
        Assert.True(AllegianceCodecs.TryParseAllegianceInfoResponse(info, out var response, out var reason), reason);
        Assert.Equal(VassalA.Id, response.Target);
        Assert.Equal(2, response.Profile.Hierarchy.Nodes.Length);
    }

    [Fact]
    public void The_dispatcher_routes_each_allegiance_event()
    {
        var handler = new Recorder();
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceAllegianceWriters.Update(1, 0, 0, 0, string.Empty, null, []), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceAllegianceWriters.Done(2), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceAllegianceWriters.Login(3, 7, false), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceAllegianceWriters.Aborted(4, 1), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceAllegianceWriters.Info(5, Player, 1, 0, "Solo", Self, []), handler).Outcome);
        Assert.Equal(["update:0", "done:0", "login:7:False", "aborted:1", "info:50000001"], handler.Calls);

        var bad = InboundDispatcher.Dispatch(Context, AceAllegianceWriters.Update(6, 0, 0, 0, string.Empty, null, []).AsSpan(0, 30), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
    }

    [Fact]
    public void The_actions_are_one_word_each_in_aces_reader_order()
    {
        Assert.Equal(Convert.FromHexString(Envelope + "01000000" + "1D000000" + "20000050"), Build(w => AllegianceActionCodecs.WriteSwearAllegiance(w, 1, 0x50000020)));
        Assert.Equal(Convert.FromHexString(Envelope + "02000000" + "1E000000" + "11000050"), Build(w => AllegianceActionCodecs.WriteBreakAllegiance(w, 2, 0x50000011)));
        Assert.Equal(Convert.FromHexString(Envelope + "03000000" + "1F000000" + "01000000"), Build(w => AllegianceActionCodecs.WriteAllegianceUpdateRequest(w, 3, true)));
        Assert.Equal(Convert.FromHexString(Envelope + "04000000" + "1F000000" + "00000000"), Build(w => AllegianceActionCodecs.WriteAllegianceUpdateRequest(w, 4, false)));
    }

    private static byte[] Build(Action<PacketWriter> write)
    {
        var writer = new PacketWriter();
        write(writer);
        return writer.ToArray();
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public void OnAllegianceUpdate(in InboundContext context, in GameEventHeader header, AllegianceUpdateMsg message) => Calls.Add($"update:{message.Rank}");

        public void OnAllegianceUpdateDone(in InboundContext context, in GameEventHeader header, in AllegianceUpdateDoneEvent message) => Calls.Add($"done:{message.Error}");

        public void OnAllegianceLoginNotification(in InboundContext context, in GameEventHeader header, in AllegianceLoginNotificationEvent message) => Calls.Add($"login:{message.Member}:{message.LoggedIn}");

        public void OnAllegianceUpdateAborted(in InboundContext context, in GameEventHeader header, in AllegianceUpdateAbortedEvent message) => Calls.Add($"aborted:{message.Error}");

        public void OnAllegianceInfoResponse(in InboundContext context, in GameEventHeader header, AllegianceInfoResponseMsg message) => Calls.Add($"info:{message.Target:X8}");
    }
}
