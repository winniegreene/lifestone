using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

// Quest page slice e2 (the Journal and Page List tabs of the quest page (page 25, gmJournalUI class 0x10000048 element 0x10000563, gmPageListUI class 0x10000049 element 0x10000564)), docs/retail-ui.md section 23.14. This file is the slice's alone (the quest page's seam): fill the two hooks and edit nothing else of GamePanels.
public sealed partial class GamePanels
{
    // The UI element classes the slice's page needs (UiClassRegistry.Register), called from GamePlayScreen.RegisterClasses.
    private static partial void RegisterE2Classes(UiClassRegistry registry)
    {
        // gmJournalUI::Register (11.6096 0x00495410) and gmPageListUI::Register (0x004945A0): both classes are UIElement_Field windows that GameJournalTab and GamePageListTab drive as controllers.
        registry.Register(GameJournalTab.ClassId, static (in UiElementInit init) => new UiField(init));
        registry.Register(GamePageListTab.ClassId, static (in UiElementInit init) => new UiField(init));
    }

    // One Queue call per controller, e.g. Queue(static p => new Game...(p)); each is built in a staged unit of its own (under 8 ms), after the shell's other controllers.
    private partial void QueueE2()
    {
        // The two tabs share one book of pages (retail's g_JournalPages); the page list deletes and opens pages through the journal (retail's g_JournalPanel), so the journal is built first.
        JournalBook? book = null;
        GameJournalTab? journal = null;
        Queue(p =>
        {
            book ??= Book(p);
            journal = GameJournalTab.Create(p, book);
            return journal;
        });
        Queue(p => GamePageListTab.Create(p, book ??= Book(p), journal));
    }

    // The journal clock is retail's Timer::cur_time: the server's time (set from each TimeSync, ClientNet::HandleTimeSynch 11.6096 0x005448F0, through Timer::set_time 0x0040FB00), or, before any, the
    // client's own elapsed time (the session clock here). The spew box takes ReportInScroll's lines (text type 26).
    private static JournalBook Book(GamePanels p)
    {
        var session = p.Context.Session;
        var book = new JournalBook(p.Context.Manager, () => session.State.Time.ServerSecondsAt(session.Clock.Now) ?? session.Clock.Now);
        if (p.Screen.Chat?.Spew is { } spew)
        {
            book.Report = text => spew.DisplayStringInfo(ChatTextTypes.SpewBox, UiStringRef.FromLiteral(text));
        }

        return book;
    }
}
