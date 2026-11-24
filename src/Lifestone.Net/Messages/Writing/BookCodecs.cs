using System.Collections.Immutable;
using Lifestone.Net.Packets;
using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>
/// The books page's messages (docs/retail-ui.md section 23.19): the five GameEvents ACE writes
/// (<c>Network/GameEvent/Events/GameEventBook*Response.cs</c>) read as retail reads them (<c>UIQueueManager::ProcessNetBlobData</c>,
/// 11.6096 0x0055BCD0, cases 0xB4-0xB8; <c>PageDataList::UnPack</c> 0x005D30B0; <c>PageData::UnPack</c> 0x005D3460), and the five
/// GameActions retail's <c>CM_Writing</c> sends, in ACE's reader order (<c>Network/GameAction/Actions/GameActionBook*.cs</c>).
/// Every parser reads the whole F7B0 message, reads every byte and says why it refused.
/// </summary>
/// <remarks>
/// Two refusals are Lifestone's, not retail's (retail trusts the size and never fails): a page whose version word is 0xFFFF in its high
/// half but not 2 in its low half (retail then reads no flags, keeps textIncluded 1 from <c>PageData::PageData</c> 0x005D1FC0 and reads
/// the text; ACE never writes such a word, so it is refused loudly as <c>TODO(book-page-version)</c>), and a negative page count
/// (retail treats a count of 0 or below as no pages; ACE never writes one).
/// </remarks>
internal static class BookCodecs
{
    /// <summary>The smallest page: u32 author, two empty String16L (4 bytes each) and the u32 word.</summary>
    private const int MinimumPageSize = 16;

    /// <summary>The version word ACE writes before the two flags (<c>PageData::PackNoText</c>, 11.6096 0x005D3510, writes it too).</summary>
    public const uint PageVersionWord = 0xFFFF0002;

    /// <summary>0x00B4 BookDataResponse.</summary>
    public static bool TryParseBookData(ReadOnlySpan<byte> message, out BookDataMsg data, out string reason)
    {
        data = null!;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var book)
            || !reader.TryReadI32(out var maxPages)
            || !reader.TryReadI32(out var listMaxPages)
            || !reader.TryReadI32(out var maxChars)
            || !reader.TryReadI32(out var count))
        {
            reason = $"the book header is cut short at offset {reader.Position}";
            return false;
        }

        if (count < 0)
        {
            reason = $"a negative page count {count} (offset {reader.Position - 4})";
            return false;
        }

        if (count > reader.Remaining / MinimumPageSize)
        {
            reason = $"{count} pages cannot fit in the {reader.Remaining} bytes left (offset {reader.Position})";
            return false;
        }

        var pages = ImmutableArray.CreateBuilder<BookPage>(count);
        for (var i = 0; i < count; i++)
        {
            var start = reader.Position;
            if (!TryReadPage(ref reader, out var page, out var pageReason))
            {
                reason = $"page {i} of {count} (it began at offset {start}): {pageReason}";
                return false;
            }

            pages.Add(page);
        }

        if (!reader.TryReadString16L(out var inscription) || !reader.TryReadU32(out var scribe) || !reader.TryReadString16L(out var scribeName))
        {
            reason = $"the inscription and scribe are cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the scribe name (offset {reader.Position})";
            return false;
        }

        data = new BookDataMsg(book, maxPages, listMaxPages, maxChars, pages.MoveToImmutable(), inscription, scribe, scribeName);
        return true;
    }

    /// <summary>0x00B5, 0x00B6 and 0x00B7: exactly {u32 book, i32 page, u32 success}.</summary>
    public static bool TryParsePageAnswer(ReadOnlySpan<byte> message, out BookPageAnswer answer, out string reason)
    {
        answer = default;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var book) || !reader.TryReadI32(out var page) || !reader.TryReadU32(out var success))
        {
            reason = $"the answer is cut short at offset {reader.Position}";
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the success word (offset {reader.Position})";
            return false;
        }

        answer = new BookPageAnswer(book, page, success != 0);
        return true;
    }

    /// <summary>0x00B8 BookPageDataResponse.</summary>
    public static bool TryParseBookPageData(ReadOnlySpan<byte> message, out BookPageDataMsg data, out string reason)
    {
        data = null!;
        if (!Begin(message, out var reader, out reason))
        {
            return false;
        }

        if (!reader.TryReadU32(out var book) || !reader.TryReadI32(out var index))
        {
            reason = $"the book or the page is cut short at offset {reader.Position}";
            return false;
        }

        if (!TryReadPage(ref reader, out var page, out reason))
        {
            return false;
        }

        if (!reader.IsAtEnd)
        {
            reason = $"{reader.Remaining} unread bytes after the page (offset {reader.Position})";
            return false;
        }

        data = new BookPageDataMsg(book, index, page);
        return true;
    }

    /// <summary><c>PageData::UnPack</c> (11.6096 0x005D3460), both forms; see the remarks for the refused word.</summary>
    internal static bool TryReadPage(ref WireReader reader, out BookPage page, out string reason)
    {
        page = null!;
        if (!reader.TryReadU32(out var author) || !reader.TryReadString16L(out var name) || !reader.TryReadString16L(out var account) || !reader.TryReadU32(out var word))
        {
            reason = $"the page's author or version word is cut short at offset {reader.Position}";
            return false;
        }

        bool textIncluded;
        var ignoreAuthor = false;
        if ((word >> 16) == 0xFFFF)
        {
            if ((word & 0xFFFF) != 2)
            {
                reason = $"TODO(book-page-version): a page version word 0x{word:X8} (only 0xFFFF0002 is known; ACE never writes another)";
                return false;
            }

            if (!reader.TryReadU32(out var included) || !reader.TryReadU32(out var ignore))
            {
                reason = $"the page's two flags are cut short at offset {reader.Position}";
                return false;
            }

            textIncluded = included != 0;
            ignoreAuthor = ignore != 0;
        }
        else
        {
            textIncluded = word != 0; // the old form: the word is textIncluded and ignoreAuthor stays 0
        }

        var text = string.Empty;
        if (textIncluded && !reader.TryReadString16L(out text))
        {
            reason = $"the page's text is cut short at offset {reader.Position}";
            return false;
        }

        page = new BookPage(author, name, account, textIncluded, ignoreAuthor, text);
        reason = string.Empty;
        return true;
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x00AA, book}: <c>CM_Writing::Event_BookData</c> (11.6096 0x006AA260); ACE <c>GameActionBookData</c> reads the guid.</summary>
    public static void WriteBookData(PacketWriter writer, uint sequence, uint book)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.BookData);
        writer.WriteUInt32(book);
    }

    /// <summary>
    /// Writes F7B1 {<paramref name="sequence"/>, 0x00AB, book, page, text}: <c>CM_Writing::Event_BookModifyPage</c> (11.6096 0x006AA6E0);
    /// ACE <c>GameActionBookModifyPage</c> reads the guid, an i32 page and <c>ReadString16L</c>. The text is the last field, so it stays CP1252.
    /// </summary>
    /// <exception cref="ArgumentException">A character has no CP1252 byte, or the text is too long; nothing is written.</exception>
    public static void WriteBookModifyPage(PacketWriter writer, uint sequence, uint book, int page, ReadOnlySpan<char> text)
    {
        _ = PacketWriter.String16LSize(text, "Page text");
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.BookModifyPage);
        writer.WriteUInt32(book);
        writer.WriteInt32(page);
        writer.WriteString16L(text, "Page text");
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x00AC, book}: <c>CM_Writing::Event_BookAddPage</c> (11.6096 0x006AA190); ACE <c>GameActionBookAddPage</c> reads the guid.</summary>
    public static void WriteBookAddPage(PacketWriter writer, uint sequence, uint book)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.BookAddPage);
        writer.WriteUInt32(book);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x00AD, book, page}: <c>CM_Writing::Event_BookDeletePage</c> (11.6096 0x006AA330); ACE <c>GameActionBookDeletePage</c> reads the guid and an i32 page.</summary>
    public static void WriteBookDeletePage(PacketWriter writer, uint sequence, uint book, int page)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.BookDeletePage);
        writer.WriteUInt32(book);
        writer.WriteInt32(page);
    }

    /// <summary>Writes F7B1 {<paramref name="sequence"/>, 0x00AE, book, page}: <c>CM_Writing::Event_BookPageData</c> (11.6096 0x006AA440); ACE <c>GameActionBookPageData</c> reads the guid and an i32 page.</summary>
    public static void WriteBookPageData(PacketWriter writer, uint sequence, uint book, int page)
    {
        GameActionEnvelope.WriteHeader(writer, sequence, GameActionTypes.BookPageData);
        writer.WriteUInt32(book);
        writer.WriteInt32(page);
    }

    private static bool Begin(ReadOnlySpan<byte> message, out WireReader reader, out string reason)
    {
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            reader = default;
            reason = "shorter than the GameEvent envelope";
            return false;
        }

        reader = new WireReader(message, GameEventEnvelope.HeaderSize);
        reason = string.Empty;
        return true;
    }
}
