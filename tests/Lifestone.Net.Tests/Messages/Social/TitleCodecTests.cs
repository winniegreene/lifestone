using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Social;

/// <summary>
/// The character title codecs (retail-gap S15) against ACE's writer, written here from ACE's source (@95ef426d) independently of Lifestone.Net's codecs: <c>GameEventUpdateTitle</c>
/// (<c>Network/GameEvent/Events/GameEventUpdateTitle.cs</c>: the title, then <c>Convert.ToUInt32(setAsDisplayTitle)</c>), the dispatcher's routing and malformed path, and the set-display
/// action's bytes in ACE's reader order (<c>GameActionSetTitle</c>: one <c>ReadUInt32</c>).
/// </summary>
public sealed class TitleCodecTests
{
    private const uint Player = 0x50000001;

    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    private static byte[] UpdateTitle(uint sequence, uint title, bool setAsDisplay) =>
        AceWireWriters.GameEvent(Player, sequence, 0x002B, [.. BitConverter.GetBytes(title), .. BitConverter.GetBytes(Convert.ToUInt32(setAsDisplay))]);

    [Fact]
    public void An_add_or_set_is_the_title_and_the_set_as_display_word()
    {
        Assert.True(TitleCodecs.TryParseAddOrSetCharacterTitle(UpdateTitle(1, 14, setAsDisplay: true), out var title, out var reason), reason);
        Assert.Equal(new AddOrSetCharacterTitleEvent(14, 1), title);
        Assert.True(TitleCodecs.TryParseAddOrSetCharacterTitle(UpdateTitle(2, 7, setAsDisplay: false), out title, out _));
        Assert.Equal(new AddOrSetCharacterTitleEvent(7, 0), title);
    }

    [Fact]
    public void A_short_or_long_add_or_set_is_refused_with_its_reason()
    {
        var whole = UpdateTitle(1, 14, setAsDisplay: true);
        Assert.False(TitleCodecs.TryParseAddOrSetCharacterTitle(whole.AsSpan(0, whole.Length - 2), out _, out var cut));
        Assert.Contains("set-as-display word is cut short", cut, StringComparison.Ordinal);
        Assert.False(TitleCodecs.TryParseAddOrSetCharacterTitle(whole.AsSpan(0, whole.Length - 6), out _, out var noTitle));
        Assert.Contains("title is cut short", noTitle, StringComparison.Ordinal);
        Assert.False(TitleCodecs.TryParseAddOrSetCharacterTitle([.. whole, 0], out _, out var trailing));
        Assert.Contains("1 bytes after the two words", trailing, StringComparison.Ordinal);
    }

    [Fact]
    public void The_dispatcher_routes_the_add_or_set_and_names_a_malformed_one()
    {
        var handler = new Recorder();
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, UpdateTitle(1, 14, setAsDisplay: true), handler).Outcome);
        Assert.Equal(["title:14:1"], handler.Calls);

        var bad = InboundDispatcher.Dispatch(Context, [.. UpdateTitle(2, 14, setAsDisplay: false), 0, 0, 0, 0], handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.StartsWith("F7B0 GameEvent 0x002B AddOrSetCharacterTitle: ", Assert.Single(handler.Malformed), StringComparison.Ordinal);
    }

    [Fact]
    public void Set_display_is_the_title_after_the_header()
    {
        var writer = new PacketWriter();
        TitleCodecs.WriteSetDisplayCharacterTitle(writer, 9, 14);

        // F7B1, sequence 9, type 0x002C (CM_Social::Event_SetDisplayCharacterTitle packs 44), then the title ACE reads with one ReadUInt32.
        Assert.Equal(Convert.FromHexString("B1F70000" + "09000000" + "2C000000" + "0E000000"), writer.ToArray());
    }

    private sealed class Recorder : IInboundMessageHandler
    {
        public List<string> Calls { get; } = [];

        public List<string> Malformed { get; } = [];

        public void OnAddOrSetCharacterTitle(in InboundContext context, in GameEventHeader header, AddOrSetCharacterTitleEvent message) => Calls.Add($"title:{message.Title}:{message.SetAsDisplay}");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
