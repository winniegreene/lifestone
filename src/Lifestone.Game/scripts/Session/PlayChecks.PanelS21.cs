using System.Globalization;
using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Game.Core;

namespace Lifestone.Game.Sessions;

// Retail-gap slice S21 (support-pages): the link status page (8), the abuse report page (1) and the urgent assistance page (14), on the stand-in (docs/retail-ui.md section 23.23).
// This file is the slice's alone. No check for the portal storm or the admin window: ACE sends a storm only from a developer command and nothing in retail opens the admin window, so the unit
// tests prove both (PortalStormIndicatorTests, SupportReducerTests, SupportPagesLayoutTests).
public sealed partial class PlayChecks
{
    /// <summary>
    /// The support pages on the stand-in: the link page opens from the link indicator, pings and shows the round trip (the loss reads 0.00: the stand-in has no link); the abuse page walks its three
    /// states and sends the report, which stays unanswered as ACE leaves it; the assistance page walks its states; until the chat channel API sends its request, the check judges that it stays on its form and says so.
    /// </summary>
    private async Task PanelS21ChecksAsync(GamePlayScreen shell)
    {
        const string linkOpens = "the-link-page-opens-from-the-link-indicator";
        const string linkPings = "the-link-page-pings-the-server-and-shows-the-round-trip";
        const string abuseWalks = "the-abuse-page-walks-its-three-states";
        const string assistanceWalks = "the-assistance-page-walks-its-three-states";
        var controllers = shell.PanelControllers;
        var link = controllers?.ControllersOf(GameLinkStatusPage.Page).OfType<GameLinkStatusPage>().FirstOrDefault();
        var abuse = controllers?.ControllersOf(SupportPageRules.AbusePage).OfType<GameAbusePage>().FirstOrDefault();
        var assistance = controllers?.ControllersOf(SupportPageRules.AssistancePage).OfType<GameUrgentAssistancePage>().FirstOrDefault();
        if (link is null || abuse is null || assistance is null || _ui?.Manager is not { } manager || shell.PanelHost is not { } host)
        {
            foreach (var name in (ReadOnlySpan<string>)[linkOpens, linkPings, abuseWalks, assistanceWalks])
            {
                Check(name, false, $"link={link is not null} abuse={abuse is not null} assistance={assistance is not null} ui_manager={_ui?.Manager is not null} host={shell.PanelHost is not null}");
            }

            return;
        }

        // --- The link status page (page 8), from the link indicator (0x100000F8, action 0x10000009).
        var indicator = shell.Root?.GetChildRecursive(0x100000F8);
        var clicked = indicator is not null && ClickSupportElement(manager, indicator);
        await Frames(4);
        var info = manager.Services.Strings is { } strings && strings.TryReference(Lifestone.Data.Ui.UiStringTables.UiEnum, "ID_LinkStatus_Info", out var infoRef) && strings.TryGetString(infoRef, out var infoText) ? infoText : null;
        Check(
            linkOpens,
            clicked && host.ElementFor(GameLinkStatusPage.Page)?.IsShown == true && link.Updates >= 1 && info is not null && link.Text.StartsWith(info, StringComparison.Ordinal),
            $"clicked={clicked} shown={host.ElementFor(GameLinkStatusPage.Page)?.IsShown} updates={link.Updates} info={(info is null ? "missing" : "found")}");

        // The stand-in answers the ping after StandInResponder's 0.6 s delay: a 3 s bound. The page shows it at its own next update (every 5.0 s while shown): a bound one second past that.
        var answered = await WaitFor(() => link.RoundTripSeconds > 0, 3);
        var updates = link.Updates;
        var updated = answered && await WaitFor(() => link.Updates > updates, LinkStatusPageRules.UpdateSeconds + 1);
        var pingShown = !link.Text.Contains(LinkStatusPageRules.UnknownPing, StringComparison.Ordinal);
        Check(
            linkPings,
            link.PingsRequested >= 1 && answered && updated && pingShown,
            string.Create(CultureInfo.InvariantCulture, $"pings={link.PingsRequested} answered={answered} updated={updated} round_trip_ms={link.RoundTripSeconds * 1000:0.0} ping_shown={pingShown} (offline: the loss reads 0.00, the stand-in sends no datagram)"));
        await ClosePanelAsync(shell, GameLinkStatusPage.Page);

        // --- The abuse report page (page 1).
        var opened = await OpenPanelAsync(shell, SupportPageRules.AbusePage);
        var page = host.ElementFor(SupportPageRules.AbusePage);
        var one = opened && abuse.PageState == SupportPageRules.AbusePageOne;
        var two = await ClickPageAsync(manager, page, SupportPageRules.AbuseReportButton) && abuse.PageState == SupportPageRules.AbusePageTwo && !abuse.ContinueEnabled;
        await TypeIntoAsync(manager, page, SupportPageRules.AbuseNameBox, "Grief Er");
        await TypeIntoAsync(manager, page, SupportPageRules.AbuseComplaintBox, "a stand-in report");
        var live = abuse.ContinueEnabled;
        SaveExtraFrame(PanelFramesPlan.AbuseFormFrame);
        var three = await ClickPageAsync(manager, page, SupportPageRules.AbuseContinueButton) && abuse.PageState == SupportPageRules.AbusePageThree;
        var completed = await WaitFor(() => abuse.LastReport?.Outcome is not null, 3);
        var wait = abuse.Result;
        var sent = completed && abuse.LastReport?.Outcome?.Kind == ActionOutcomeKind.Sent;
        SaveExtraFrame(PanelFramesPlan.AbuseWaitFrame);
        var done = await ClickPageAsync(manager, page, SupportPageRules.AbuseDoneButton) && page?.IsShown != true && abuse.PageState == SupportPageRules.AbusePageOne && abuse.Name.Length == 0;
        Check(
            abuseWalks,
            one && two && live && three && sent && wait.Length > 0 && done,
            $"page_one={one} page_two={two} continue_live={live} page_three={three} sent={sent} ({abuse.LastReport?.Outcome?.Detail}) wait='{wait}' done={done}");

        // --- The urgent assistance page (page 14).
        opened = await OpenPanelAsync(shell, SupportPageRules.AssistancePage);
        page = host.ElementFor(SupportPageRules.AssistancePage);
        one = opened && assistance.PageState == SupportPageRules.AssistancePageOne;
        two = await ClickPageAsync(manager, page, SupportPageRules.AssistanceOkButton) && assistance.PageState == SupportPageRules.AssistancePageTwo;
        await TypeIntoAsync(manager, page, SupportPageRules.AssistanceEntryBox, "a stand-in request");
        live = assistance.ContinueEnabled;
        SaveExtraFrame(PanelFramesPlan.AssistanceFormFrame);
        await ClickPageAsync(manager, page, SupportPageRules.AssistanceContinueButton);
        three = assistance.HasSender && assistance.PageState == SupportPageRules.AssistancePageThree && assistance.Sent == 1; // GamePanels.S21.cs wires the Help channel sender
        if (three)
        {
            SaveExtraFrame(PanelFramesPlan.AssistanceSentFrame);
        }

        Check(assistanceWalks, one && two && live && three, $"page_one={one} page_two={two} continue_live={live} has_sender={assistance.HasSender} page_three={three} sent={assistance.Sent}");
        // Cancel is on pages one and two only and Done on page three; either starts the page over, so the page's own frame later shows page one.
        var reset = assistance.PageState == SupportPageRules.AssistancePageThree ? SupportPageRules.AssistanceDoneButton : SupportPageRules.AssistanceCancelButton;
        var resetClicked = await ClickPageAsync(manager, page, reset);
        if (!resetClicked || assistance.PageState != SupportPageRules.AssistancePageOne)
        {
            Log.Warn(LogCategory, $"play-check S21: the assistance page did not start over: button=0x{reset:X8} clicked={resetClicked} state=0x{assistance.PageState:X8}; its page frame shows that state");
        }

        await ClosePanelAsync(shell, SupportPageRules.AssistancePage);
    }

    private async Task<bool> ClickPageAsync(UiElementManager manager, UiElement? page, uint id)
    {
        var element = page?.GetChildRecursive(id);
        var clicked = element is not null && ClickSupportElement(manager, element);
        await Frames(2);
        return clicked;
    }

    private async Task TypeIntoAsync(UiElementManager manager, UiElement? page, uint id, string text)
    {
        if (page?.GetChildRecursive(id) is not { } box)
        {
            return;
        }

        manager.SetFocusElement(box);
        foreach (var c in text)
        {
            manager.Input.Character(c);
        }

        await Frames(2);
    }

    // A click at the element's centre when the hit test reaches it (PlayChecks.Vendor.cs's rule).
    private static bool ClickSupportElement(UiElementManager manager, UiElement element)
    {
        var box = element.ScreenBox;
        var x = (box.X0 + box.X1) / 2;
        var y = (box.Y0 + box.Y1) / 2;
        for (var e = manager.HitTest(x, y); e is not null; e = e.Parent)
        {
            if (ReferenceEquals(e, element))
            {
                manager.Input.MouseMove(x, y);
                manager.Input.MouseButton(UiMouseButton.Left, true);
                manager.Input.MouseButton(UiMouseButton.Left, false);
                return true;
            }
        }

        return false;
    }
}
