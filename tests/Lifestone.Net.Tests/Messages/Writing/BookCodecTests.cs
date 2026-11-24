using System.Text;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Packets;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Net.Tests.Messages.Writing;

/// <summary>
/// ACE's book writers (retail-gap S12), written here from ACE's source independently of Lifestone.Net's codecs:
/// <c>GameEventBookDataResponse</c> (u32 book, i32 maxPages twice, i32 maxChars, i32 count, each page as u32 author, String16L name,
/// String16L account, 0xFFFF0002, u32 textIncluded, u32 ignoreAuthor and the text only when included; then String16L inscription,
/// u32 scribe (0 for 0xFFFFFFFF), String16L scribe name), <c>GameEventBookPageDataResponse</c> (u32 book, i32 page, the page with
/// textIncluded 1) and the three {u32 book, i32 page, u32 success} answers.
/// </summary>
internal static class AceBookWriters
{
    public const uint Player = 0x50000001;

    public static byte[] Data(uint sequence, uint book, int maxPages, int maxChars, (uint Author, string Name, string Account, string? Text)[] pages, string inscription, uint scribe, string scribeName, bool ignoreAuthor = false) =>
        Event(sequence, 0x00B4, w =>
        {
            w.Write(book);
            w.Write(maxPages);
            w.Write(maxPages);
            w.Write(maxChars);
            w.Write(pages.Length);
            foreach (var page in pages)
            {
                w.Write(page.Author);
                AceWireWriters.WriteString16L(w, page.Name);
                AceWireWriters.WriteString16L(w, page.Account);
                w.Write(0xFFFF0002);
                w.Write(page.Text is null ? 0 : 1);
                w.Write(ignoreAuthor ? 1 : 0);
                if (page.Text is not null)
                {
                    AceWireWriters.WriteString16L(w, page.Text);
                }
            }

            AceWireWriters.WriteString16L(w, inscription);
            w.Write(scribe != 0xFFFFFFFF ? scribe : 0u);
            AceWireWriters.WriteString16L(w, scribeName);
        });

    public static byte[] PageData(uint sequence, uint book, int page, uint author, string name, string text, bool ignoreAuthor) =>
        Event(sequence, 0x00B8, w =>
        {
            w.Write(book);
            w.Write(page);
            w.Write(author);
            AceWireWriters.WriteString16L(w, name);
            AceWireWriters.WriteString16L(w, "Password is cheese");
            w.Write(0xFFFF0002);
            w.Write(1);
            w.Write(ignoreAuthor ? 1 : 0);
            AceWireWriters.WriteString16L(w, text);
        });

    public static byte[] Answer(uint sequence, uint type, uint book, int page, bool success) =>
        Event(sequence, type, w =>
        {
            w.Write(book);
            w.Write(page);
            w.Write(Convert.ToUInt32(success));
        });

    public static byte[] Raw(uint sequence, uint type, Action<BinaryWriter> payload) => Event(sequence, type, payload);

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

/// <summary>The book codecs (retail-gap S12) against ACE's writers, the dispatcher's routing, and the actions' bytes in ACE's reader order.</summary>
public sealed class BookCodecTests
{
    private const uint Book = 0x80000A01;
    private const string Envelope = "B1F70000";
    private static readonly InboundContext Context = new(3, MessageQueue.Ui, 99);

    [Fact]
    public void A_blank_book_reads_its_maxima_and_no_pages()
    {
        var message = AceBookWriters.Data(1, Book, 50, 1000, [], string.Empty, 0, string.Empty);

        Assert.True(BookCodecs.TryParseBookData(message, out var data, out var reason), reason);
        Assert.Equal(Book, data.Book);
        Assert.Equal(50, data.MaxPages);
        Assert.Equal(50, data.ListMaxPages);
        Assert.Equal(1000, data.MaxCharsPerPage);
        Assert.Empty(data.Pages);
        Assert.Equal(0u, data.ScribeId);
    }

    [Fact]
    public void Pages_with_and_without_their_text_and_the_scribe_are_read()
    {
        var message = AceBookWriters.Data(2, Book, 50, 1000, [(0x50000002, "Stand-in Scribe", "beer good", "A Lifestone line."), (0xFFFFFFFF, string.Empty, "beer good", null)], "An inscription", 0x50000002, "Stand-in Scribe", ignoreAuthor: true);

        Assert.True(BookCodecs.TryParseBookData(message, out var data, out var reason), reason);
        Assert.Equal(2, data.Pages.Length);
        Assert.Equal(new BookPage(0x50000002, "Stand-in Scribe", "beer good", true, true, "A Lifestone line."), data.Pages[0]);
        Assert.False(data.Pages[1].TextIncluded);
        Assert.Equal(string.Empty, data.Pages[1].Text);
        Assert.Equal("An inscription", data.Inscription);
        Assert.Equal(0x50000002u, data.ScribeId);
        Assert.Equal("Stand-in Scribe", data.ScribeName);
    }

    [Fact]
    public void The_old_page_form_takes_the_word_as_text_included()
    {
        var message = AceBookWriters.Raw(3, 0x00B4, w =>
        {
            w.Write(Book);
            w.Write(1);
            w.Write(1);
            w.Write(1000);
            w.Write(1);
            w.Write(7u);
            AceWireWriters.WriteString16L(w, "Name");
            AceWireWriters.WriteString16L(w, "Account");
            w.Write(1u); // the old form: textIncluded
            AceWireWriters.WriteString16L(w, "Old text");
            AceWireWriters.WriteString16L(w, string.Empty);
            w.Write(0u);
            AceWireWriters.WriteString16L(w, string.Empty);
        });

        Assert.True(BookCodecs.TryParseBookData(message, out var data, out var reason), reason);
        Assert.True(data.Pages[0].TextIncluded);
        Assert.False(data.Pages[0].IgnoreAuthor);
        Assert.Equal("Old text", data.Pages[0].Text);
    }

    [Fact]
    public void An_unknown_page_version_a_negative_count_a_cut_and_extra_bytes_are_refused()
    {
        var version = AceBookWriters.Raw(4, 0x00B8, w =>
        {
            w.Write(Book);
            w.Write(0);
            w.Write(7u);
            AceWireWriters.WriteString16L(w, "Name");
            AceWireWriters.WriteString16L(w, "Account");
            w.Write(0xFFFF0003);
            w.Write(1);
            w.Write(0);
            AceWireWriters.WriteString16L(w, "Text");
        });
        Assert.False(BookCodecs.TryParseBookPageData(version, out _, out var versionReason));
        Assert.Contains("TODO(book-page-version)", versionReason, StringComparison.Ordinal);

        var negative = AceBookWriters.Raw(5, 0x00B4, w =>
        {
            w.Write(Book);
            w.Write(1);
            w.Write(1);
            w.Write(1000);
            w.Write(-1);
        });
        Assert.False(BookCodecs.TryParseBookData(negative, out _, out var negativeReason));
        Assert.Contains("negative", negativeReason, StringComparison.Ordinal);

        var good = AceBookWriters.Data(6, Book, 50, 1000, [(7, "Name", "beer good", "Text")], string.Empty, 0, string.Empty);
        Assert.False(BookCodecs.TryParseBookData(good.AsSpan(0, good.Length - 4), out _, out var cut));
        Assert.Contains("cut short", cut, StringComparison.Ordinal);
        Assert.False(BookCodecs.TryParseBookData([.. good, 0], out _, out var longer));
        Assert.Contains("unread bytes", longer, StringComparison.Ordinal);
    }

    [Fact]
    public void The_three_answers_are_exactly_book_page_and_success()
    {
        var add = AceBookWriters.Answer(7, 0x00B6, Book, 3, true);

        Assert.True(BookCodecs.TryParsePageAnswer(add, out var answer, out var reason), reason);
        Assert.Equal(new BookPageAnswer(Book, 3, true), answer);
        Assert.True(BookCodecs.TryParsePageAnswer(AceBookWriters.Answer(8, 0x00B7, Book, 0, false), out var delete, out _));
        Assert.False(delete.Success);
        Assert.False(BookCodecs.TryParsePageAnswer(add.AsSpan(0, add.Length - 1), out _, out _));
        Assert.False(BookCodecs.TryParsePageAnswer([.. add, 0], out _, out var longer));
        Assert.Contains("unread bytes", longer, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_answer_carries_the_page_and_its_own_ignore_author()
    {
        var message = AceBookWriters.PageData(9, Book, 2, 0xFFFFFFFF, "Somebody", "Page text", ignoreAuthor: true);

        Assert.True(BookCodecs.TryParseBookPageData(message, out var page, out var reason), reason);
        Assert.Equal(Book, page.Book);
        Assert.Equal(2, page.Page);
        Assert.Equal(new BookPage(0xFFFFFFFF, "Somebody", "Password is cheese", true, true, "Page text"), page.Data);
    }

    [Fact]
    public void The_dispatcher_routes_each_book_event_to_its_callback()
    {
        var handler = new Recorder();

        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceBookWriters.Data(1, Book, 1, 1000, [], string.Empty, 0, string.Empty), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceBookWriters.Answer(2, 0x00B5, Book, 0, true), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceBookWriters.Answer(3, 0x00B6, Book, 1, true), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceBookWriters.Answer(4, 0x00B7, Book, 2, true), handler).Outcome);
        Assert.Equal(DispatchOutcome.Decoded, InboundDispatcher.Dispatch(Context, AceBookWriters.PageData(5, Book, 3, 1, "A", "B", false), handler).Outcome);

        Assert.Equal(["data:1", "modify:0", "add:1", "delete:2", "page:3"], handler.Calls);
        var bad = InboundDispatcher.Dispatch(Context, AceBookWriters.Answer(6, 0x00B6, Book, 1, true).AsSpan(0, 20), handler);
        Assert.Equal(DispatchOutcome.Malformed, bad.Outcome);
        Assert.StartsWith("F7B0 GameEvent 0x00B6 BookAddPageResponse: ", handler.Malformed[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Each_request_is_written_in_ACE_reader_order()
    {
        Assert.Equal(Convert.FromHexString(Envelope + "01000000" + "AA000000" + "010A0080"), Build(w => BookCodecs.WriteBookData(w, 1, Book)));
        Assert.Equal(Convert.FromHexString(Envelope + "02000000" + "AC000000" + "010A0080"), Build(w => BookCodecs.WriteBookAddPage(w, 2, Book)));
        Assert.Equal(Convert.FromHexString(Envelope + "03000000" + "AD000000" + "010A0080" + "04000000"), Build(w => BookCodecs.WriteBookDeletePage(w, 3, Book, 4)));
        Assert.Equal(Convert.FromHexString(Envelope + "04000000" + "AE000000" + "010A0080" + "05000000"), Build(w => BookCodecs.WriteBookPageData(w, 4, Book, 5)));

        // "Hi" as a String16L: u16 2, the bytes, padded to 4 from the length.
        Assert.Equal(Convert.FromHexString(Envelope + "05000000" + "AB000000" + "010A0080" + "01000000" + "0200" + "4869"), Build(w => BookCodecs.WriteBookModifyPage(w, 5, Book, 1, "Hi")));
    }

    [Fact]
    public void A_page_text_Windows_1252_cannot_write_is_refused_before_anything_is_written()
    {
        var writer = new PacketWriter();

        Assert.Throws<ArgumentException>(() => BookCodecs.WriteBookModifyPage(writer, 1, Book, 0, "中"));
        Assert.Empty(writer.ToArray());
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

        public List<string> Malformed { get; } = [];

        public void OnBookData(in InboundContext context, in GameEventHeader header, BookDataMsg message) => Calls.Add($"data:{message.MaxPages}");

        public void OnBookModifyPageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message) => Calls.Add($"modify:{message.Page}");

        public void OnBookAddPageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message) => Calls.Add($"add:{message.Page}");

        public void OnBookDeletePageResponse(in InboundContext context, in GameEventHeader header, in BookPageAnswer message) => Calls.Add($"delete:{message.Page}");

        public void OnBookPageData(in InboundContext context, in GameEventHeader header, BookPageDataMsg message) => Calls.Add($"page:{message.Page}");

        public void OnMalformed(in InboundContext context, uint opcode, int length, string reason) => Malformed.Add(reason);
    }
}
