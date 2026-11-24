using System.Globalization;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S12 (books): The books page (page 2, gmBookUI 0x10000019): reading and writing books, notes and scrolls (docs/retail-ui.md section 23.19). This file is the slice's alone: its play checks on the
// stand-in (the stand-in's own Book 364 and Parchment 365, ACE's rules in StandInWorld.Books.cs; every page text a Lifestone placeholder), run by PlayChecks.Panels.cs after the built pages' checks.
public sealed partial class PlayChecks
{
    /// <summary>The made-up author of the Parchment's seeded page (a placeholder id and name, not a character).</summary>
    private const uint S12StrangerGuid = 0x50009999;

    private const string S12Stranger = "Stand-in Scribe";

    /// <summary>
    /// The books page on the stand-in: a Use of a blank Book opens it and adds the player's page; a written page is saved when the page turns; a blank page left is deleted; the page menu goes to the first new page
    /// for a "(blank)" row past it and back; an inscribed book takes its inscription as title; another author's page cannot be changed and closing it writes nothing; the close button closes and clears the page.
    /// </summary>
    private async Task PanelS12ChecksAsync(GamePlayScreen shell)
    {
        const string openName = "the-books-page-opens-on-a-use-of-a-blank-book-and-adds-a-page";
        const string saveName = "a-written-page-is-saved-when-the-page-turns";
        const string deleteName = "a-blank-page-left-is-deleted";
        const string menuName = "the-page-menu-goes-to-the-first-new-page-and-back";
        const string titleName = "an-inscribed-book-takes-its-inscription-as-title";
        const string readOnlyName = "another-authors-page-cannot-be-changed";
        const string closeName = "the-close-button-closes-and-clears-the-page";
        string[] names = [openName, saveName, deleteName, menuName, titleName, readOnlyName, closeName];
        var books = shell.PanelControllers?.ControllersOf(GameBookPage.Page).OfType<GameBookPage>().FirstOrDefault();
        var session = _host.Session;
        var server = _host.StandIn;
        if (books is null || session is null || server is null || shell.PanelHost is not { } host || _ui?.Manager is not { } manager)
        {
            foreach (var name in names)
            {
                Check(name, false, "the books page has no controller, or there is no stand-in session");
            }

            return;
        }

        var types = StandInServer.BookSendTypes;
        int Sent(uint type) => server.BookSends.Count(s => s.Type == type);

        // The stand-in's Book and Parchment join the visit's item kinds (the stand-in reads the visit's table when it answers the item request).
        Visit.Items = StandInServer.WithBooks(Visit.Items);
        var bookSpawn = session.Tools.SpawnItem(StandInServer.BookWcid, null, ActionSource.Host);
        var parchmentSpawn = session.Tools.SpawnItem(StandInServer.ParchmentWcid, null, ActionSource.Host);
        await WaitFor(() => bookSpawn.IsCompleted && parchmentSpawn.IsCompleted, 10.0);
        var book = bookSpawn.Result?.Guid ?? 0;
        var parchment = parchmentSpawn.Result?.Guid ?? 0;
        await WaitFor(() => session.State.Self.Inventory.Contains(book) && session.State.Self.Inventory.Contains(parchment), 10.0);
        var player = session.State.Self.Name ?? string.Empty;

        // 1. A Use of the blank Book: the page shows, the stand-in got one BookAddPage, page 1 is the player's.
        var opens = books.Opens;
        session.Actions.Use(book, ActionSource.Ui);
        var opened = await WaitFor(() => books.Opens > opens && !books.RequestPending, 10.0);
        await Frames(2);
        var rows = books.MenuRows();
        Check(
            openName,
            opened && host.CurrentPanel == GameBookPage.Page && books.Title == "Book" && Sent(types.Add) == 1 && books.PageCount == 1 && books.PageEditable && rows.Count == books.MaxPages
                && rows.Count > 1 && rows[0].Text == "- " + player && rows.Skip(1).All(static r => r.Text == BookRules.BlankRow) && books.PrevGhosted && !books.NextGhosted,
            string.Create(CultureInfo.InvariantCulture, $"opened={opened} panel={host.CurrentPanel} title='{books.Title}' adds={Sent(types.Add)} pages={books.PageCount} max={books.MaxPages} editable={books.PageEditable} rows={rows.Count} first='{(rows.Count > 0 ? rows[0].Text : string.Empty)}' prev_ghosted={books.PrevGhosted} next_ghosted={books.NextGhosted}"));

        // 2. A line typed into page 1, then Next: the stand-in's page 0 holds it (0x00AB), page 2 is asked for (0x00AC), the menu's row 2 shows the author.
        const string line = "A Lifestone placeholder line (stand-in book).";
        books.TextElement?.SetText(line);
        var next = host.ElementFor(GameBookPage.Page)?.GetChildRecursive(GameBookPage.NextId);
        var clicked = next is not null;
        if (next is not null)
        {
            await ClickAsync(this, manager, next);
        }

        var saved = await WaitFor(() => !books.RequestPending && server.BookPages(book).Count == 2, 10.0);
        var stored = server.BookPages(book);
        Check(
            saveName,
            saved && stored[0].Text == line && Sent(types.Modify) >= 1 && Sent(types.Add) == 2 && books.CurrentPage == 1 && books.MenuLabel == "Page 2" && S12Row(books, 1) == "- " + player,
            string.Create(CultureInfo.InvariantCulture, $"clicked={clicked} saved={saved} page0='{(stored.Count > 0 ? stored[0].Text : string.Empty)}' modifies={Sent(types.Modify)} adds={Sent(types.Add)} current={books.CurrentPage} label='{books.MenuLabel}'"));

        // 3. Prev from the new blank page 2: it is deleted (0x00AD) and the menu shows "(blank)" again.
        var deletes = Sent(types.Delete);
        if (host.ElementFor(GameBookPage.Page)?.GetChildRecursive(GameBookPage.PrevId) is { } prev)
        {
            await ClickAsync(this, manager, prev);
        }

        var deleted = await WaitFor(() => server.BookPages(book).Count == 1, 10.0);
        await Frames(2);
        Check(
            deleteName,
            deleted && Sent(types.Delete) == deletes + 1 && books.CurrentPage == 0 && books.PageText == line && S12Row(books, 1) == BookRules.BlankRow,
            string.Create(CultureInfo.InvariantCulture, $"deleted={deleted} deletes={Sent(types.Delete) - deletes} current={books.CurrentPage} text_ok={books.PageText == line} row2='{S12Row(books, 1)}'"));

        // 4. The page menu: a "(blank)" row two past the end goes to the first new page (the fix; retail refuses it), then row 1 deletes that blank page and shows page 1 again.
        var menu = books.Menu;
        menu?.SetSelectedItem(menu.GetItem(4), broadcast: true);
        var toNew = await WaitFor(() => !books.RequestPending && books.CurrentPage == 1, 10.0);
        var labelNew = books.MenuLabel;
        menu?.SetSelectedItem(menu.GetItem(0), broadcast: true);
        var back = await WaitFor(() => books.CurrentPage == 0 && server.BookPages(book).Count == 1, 10.0);
        await Frames(2);
        Check(
            menuName,
            menu is not null && toNew && labelNew == "Page 2" && back && books.PageText == line && books.MenuLabel == "Page 1" && books.LastSpewLine is null,
            string.Create(CultureInfo.InvariantCulture, $"to_new={toNew} label_new='{labelNew}' back={back} label='{books.MenuLabel}' pages={server.BookPages(book).Count} spew='{books.LastSpewLine}'"));

        // The extra frame: the Book open on its written page.
        SaveExtraFrame(PanelFramesPlan.BookPageFrame);

        // 5. The Book inscribed through the examine window's path (M5 7 D137): closed and used again, its title is the inscription.
        const string inscription = "A Lifestone inscription (stand-in).";
        await ClosePanelAsync(shell, GameBookPage.Page);
        session.Actions.SetInscription(book, inscription, ActionSource.Ui);
        await Frames(10);
        opens = books.Opens;
        session.Actions.Use(book, ActionSource.Ui);
        var reopened = await WaitFor(() => books.Opens > opens && !books.RequestPending, 10.0);
        Check(titleName, reopened && books.Title == inscription, $"reopened={reopened} title='{books.Title}'");
        await ClosePanelAsync(shell, GameBookPage.Page);

        // 6. The Parchment with one page by another author: read-only, a click names the author, Next is ghosted (one page of one), and the close writes nothing.
        var seeded = server.SeedBookPages(parchment, S12StrangerGuid, S12Stranger, false, "A placeholder page by another author (stand-in).");
        opens = books.Opens;
        session.Actions.Use(parchment, ActionSource.Ui);
        var readOpened = await WaitFor(() => books.Opens > opens && !books.RequestPending, 10.0);
        if (host.ElementFor(GameBookPage.Page)?.GetChildRecursive(GameBookPage.TextId) is { } text)
        {
            await ClickAsync(this, manager, text);
        }

        var before = server.BookSends.Count;
        var editable = books.PageEditable;
        var spew = books.LastSpewLine;
        var nextGhosted = books.NextGhosted;
        await ClosePanelAsync(shell, GameBookPage.Page);
        await Frames(4);
        Check(
            readOnlyName,
            seeded && readOpened && !editable && spew == BookRules.OnlyAuthorLine(S12Stranger) && nextGhosted && server.BookSends.Count == before,
            string.Create(CultureInfo.InvariantCulture, $"seeded={seeded} opened={readOpened} editable={editable} spew='{spew}' next_ghosted={nextGhosted} sends_on_close={server.BookSends.Count - before}"));

        // 7. The close button: the Book open again, its close button clicked: the page hides; the toggle shows it cleared (the fix).
        opens = books.Opens;
        session.Actions.Use(book, ActionSource.Ui);
        await WaitFor(() => books.Opens > opens && !books.RequestPending, 10.0);
        var close = host.ElementFor(GameBookPage.Page)?.GetChildRecursive(GameBookPage.CloseId);
        if (close is not null)
        {
            await ClickAsync(this, manager, close);
        }

        var hidden = host.CurrentPanel != GameBookPage.Page;
        var reopenedEmpty = await OpenPanelAsync(shell, GameBookPage.Page);
        Check(
            closeName,
            close is not null && hidden && reopenedEmpty && books.Book == 0 && books.Title.Length == 0 && books.PageText.Length == 0 && books.MenuRows().Count == 0 && books.MenuFace.Length == 0 && books.MenuLabel.Length == 0 && !books.PageEditable,
            string.Create(CultureInfo.InvariantCulture, $"close_button={close is not null} hidden={hidden} reopened={reopenedEmpty} book=0x{books.Book:X8} title='{books.Title}' text_chars={books.PageText.Length} rows={books.MenuRows().Count} face='{books.MenuFace}' label='{books.MenuLabel}' editable={books.PageEditable}"));
        await ClosePanelAsync(shell, GameBookPage.Page);
    }

    /// <summary>Row <paramref name="index"/>'s text of the books page's menu, or "" when the menu has no such row (a book that never opened), so a failed check reports instead of throwing.</summary>
    private static string S12Row(GameBookPage books, int index)
    {
        var rows = books.MenuRows();
        return index < rows.Count ? rows[index].Text : string.Empty;
    }
}
