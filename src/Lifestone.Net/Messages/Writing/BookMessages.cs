using System.Collections.Immutable;

namespace Lifestone.Net.Messages;

/// <summary>
/// One page of a book as retail's <c>PageData::UnPack</c> reads it (11.6096 0x005D3460): u32 authorID, String16L authorName, String16L
/// authorAccount, then a u32 word (0xFFFF0002: u32 textIncluded, u32 ignoreAuthor follow; any word whose high half is not 0xFFFF is
/// itself textIncluded, ignoreAuthor 0), then the text String16L only when textIncluded. ACE writes the 0xFFFF0002 form always
/// (<c>GameEventBookDataResponse</c>, <c>GameEventBookPageDataResponse</c>).
/// </summary>
/// <param name="AuthorId">The author's guid (ACE writes 0xFFFFFFFF for every page the world database holds).</param>
/// <param name="AuthorName">The author's name ("" for a page with no author).</param>
/// <param name="AuthorAccount">The author's account: ACE sends it only to an admin; anyone else gets a fixed filler string.</param>
/// <param name="TextIncluded">True when the text follows (a page without it is asked for by BookPageData).</param>
/// <param name="IgnoreAuthor">True when anyone may change the page.</param>
/// <param name="Text">The page's text ("" when not included).</param>
public sealed record BookPage(uint AuthorId, string AuthorName, string AuthorAccount, bool TextIncluded, bool IgnoreAuthor, string Text);

/// <summary>
/// GameEvent 0x00B4 BookDataResponse: a book opened by a Use (ACE <c>Book.ActOnUse</c>) or asked for again by BookData (ACE
/// <c>Player.ReadBook</c>). Retail reads u32 book, i32 maxNumPages, the <c>PageDataList</c> (i32 maxNumPages, i32 maxNumCharsPerPage,
/// i32 count, count pages; <c>PageDataList::UnPack</c>, 11.6096 0x005D30B0), String16L inscription, u32 scribeID, String16L scribeName
/// (<c>UIQueueManager::ProcessNetBlobData</c> case 0xB4, 11.6096 0x0055BCD0).
/// </summary>
/// <param name="Book">The book's guid.</param>
/// <param name="MaxPages">The window's maxNumPages (the one gmBookUI keeps).</param>
/// <param name="ListMaxPages">The page list's own maxNumPages (ACE writes it equal to <paramref name="MaxPages"/>).</param>
/// <param name="MaxCharsPerPage">The list's maxNumCharsPerPage (the window caps the text by its layout instead).</param>
/// <param name="Pages">The pages, in order (0-based on the wire).</param>
/// <param name="Inscription">The book's inscription ("" when none).</param>
/// <param name="ScribeId">The inscriber's guid, 0 when none (the title is the inscription only when this is not 0).</param>
/// <param name="ScribeName">The inscriber's name (retail stores it and shows it nowhere).</param>
public sealed record BookDataMsg(uint Book, int MaxPages, int ListMaxPages, int MaxCharsPerPage, ImmutableArray<BookPage> Pages, string Inscription, uint ScribeId, string ScribeName);

/// <summary>
/// GameEvents 0x00B5 BookModifyPageResponse, 0x00B6 BookAddPageResponse and 0x00B7 BookDeletePageResponse: {u32 book, i32 page, u32 success}
/// (ACE <c>GameEventBook{ModifyPage,AddPage,DeletePage}Response</c>, the page 0-based).
/// </summary>
/// <param name="Book">The book's guid.</param>
/// <param name="Page">The page (0-based).</param>
/// <param name="Success">The success word, not 0.</param>
public readonly record struct BookPageAnswer(uint Book, int Page, bool Success);

/// <summary>
/// GameEvent 0x00B8 BookPageDataResponse {u32 book, i32 page, PageData}: one page's text, the answer to BookPageData (ACE
/// <c>Player.ReadBookPage</c>, <c>GameEventBookPageDataResponse</c>).
/// </summary>
/// <param name="Book">The book's guid.</param>
/// <param name="Page">The page (0-based).</param>
/// <param name="Data">The page.</param>
public sealed record BookPageDataMsg(uint Book, int Page, BookPage Data);
