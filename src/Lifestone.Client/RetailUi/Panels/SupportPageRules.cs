using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The abuse report page's and the urgent assistance page's ids and rules (<c>gmAbuseUI</c>, page 1; <c>gmUrgentAssistanceUI</c>, page 14; docs/retail-ui.md
/// section 23.23), without the UI. The ids are the dats' (the layouts of pages 1 and 14).
/// </summary>
public static class SupportPageRules
{
    /// <summary>The abuse page's panel id.</summary>
    public const uint AbusePage = 1;

    /// <summary><c>gmAbuseUI</c>'s UI class.</summary>
    public const uint AbuseClassId = 0x10000018;

    /// <summary>The abuse page's first state, passed to its children: page one (the explanation).</summary>
    public const uint AbusePageOne = 0x10000008;

    /// <summary>The abuse page's second state: page two (the form).</summary>
    public const uint AbusePageTwo = 0x10000009;

    /// <summary>The abuse page's third state: page three (the answer).</summary>
    public const uint AbusePageThree = 0x1000000A;

    /// <summary>Page one's Report Abuse button.</summary>
    public const uint AbuseReportButton = 0x10000102;

    /// <summary>The Cancel button of pages one and two (one id for both).</summary>
    public const uint AbuseCancelButton = 0x10000101;

    /// <summary>Page two's character name box (the layout limits it to 32 characters).</summary>
    public const uint AbuseNameBox = 0x10000105;

    /// <summary>Page two's complaint box (255 characters).</summary>
    public const uint AbuseComplaintBox = 0x10000107;

    /// <summary>Page two's Continue button (ghosted by default).</summary>
    public const uint AbuseContinueButton = 0x10000109;

    /// <summary>Page three's result text.</summary>
    public const uint AbuseResultText = 0x1000010B;

    /// <summary>Page three's Done button.</summary>
    public const uint AbuseDoneButton = 0x1000010C;

    /// <summary>The wait text page three shows once the report is sent.</summary>
    public const string AbuseWaitToken = "ID_Abuse_PageThree_WaitText";

    /// <summary><c>gmAbuseUI::ReportAbuse</c> (11.6096 0x004BD010)'s line for an empty field, a client string held in the exe, shown in the spew box.</summary>
    public const string AbuseRefusalLine = "Please specify character and complaint.";

    /// <summary>The urgent assistance page's panel id.</summary>
    public const uint AssistancePage = 14;

    /// <summary><c>gmUrgentAssistanceUI</c>'s UI class.</summary>
    public const uint AssistanceClassId = 0x1000001F;

    /// <summary>The assistance page's first state, passed to its children.</summary>
    public const uint AssistancePageOne = 0x1000000E;

    /// <summary>The assistance page's second state (the request box).</summary>
    public const uint AssistancePageTwo = 0x1000000F;

    /// <summary>The assistance page's third state (sent).</summary>
    public const uint AssistancePageThree = 0x10000010;

    /// <summary>Page one's OK button.</summary>
    public const uint AssistanceOkButton = 0x100001B7;

    /// <summary>The Cancel button of pages one and two (one id for both).</summary>
    public const uint AssistanceCancelButton = 0x100001B6;

    /// <summary>Page two's request box (255 characters).</summary>
    public const uint AssistanceEntryBox = 0x100001BA;

    /// <summary>Page two's Continue button (ghosted by default).</summary>
    public const uint AssistanceContinueButton = 0x100001BD;

    /// <summary>Page three's Done button.</summary>
    public const uint AssistanceDoneButton = 0x100001C0;

    /// <summary>The chat channel the request goes to: Help (ACE <c>Channel.Help</c>; <c>gmUrgentAssistanceUI::ListenToElementMessage</c> 0x004A7CC0 passes 0x400).</summary>
    public const uint HelpChannel = 0x400;

    /// <summary><c>gmAbuseUI::HandleTextEntry</c> (11.6096 0x004BCD00): Continue is live only when both the name and the complaint hold text.</summary>
    public static bool ContinueEnabled(string name, string complaint) => name.Length > 0 && complaint.Length > 0;

    /// <summary>The assistance page's rule: Continue is live when the request holds text (a space counts, as in retail).</summary>
    public static bool ContinueEnabled(string entry) => entry.Length > 0;

    /// <summary>
    /// The spew line when the Action API refuses a report retail would have sent. Lifestone's line, labelled: retail's <c>gmAbuseUI::ReportAbuse</c> (11.6096 0x004BD010)
    /// always sends. The full reason goes to the log.
    /// </summary>
    public static string AbuseNotSentLine(string name) =>
        Session.Mage.LifestoneNotices.Label(System.Text.Ascii.IsValid(name) ? "The report was not sent; the reason is in the log." : "The report was not sent: the name must be plain ASCII.");

    /// <summary>The spew line when Continue is pressed on a page built without a Help channel sender. Lifestone's line: retail always sends.</summary>
    public const string AssistanceNotWiredLine = Session.Mage.LifestoneNotices.Prefix + "Urgent assistance cannot be sent from this page; nothing was sent.";

    /// <summary>The spew line when the Help channel sender refuses the request. Lifestone's line: retail always sends.</summary>
    public const string AssistanceRefusedLine = Session.Mage.LifestoneNotices.Prefix + "The request was not sent; the reason is in the log.";

    /// <summary>
    /// <c>gmAbuseUI::RecvNotice_AbuseReportResponse</c> (11.6096 0x004BCE40): the page-three string for an answer, or null for a code that is not one
    /// (<see cref="WeenieErrorText.IsAbuseReportAnswer"/>).
    /// </summary>
    public static string? AbuseAnswerToken(uint code) => code switch
    {
        WeenieErrorText.AbuseNoSuchCharacter => "ID_Abuse_Response_NoSuchCharacter",
        WeenieErrorText.AbuseReportedSelf => "ID_Abuse_Response_Self",
        WeenieErrorText.AbuseComplaintHandled => "ID_Abuse_Response_Success",
        _ => null,
    };

    /// <summary>
    /// <c>gmAbuseUI::HandleSelection</c> (11.6096 0x004BCF50): the selected object's name when it is a player other than the player (description flag 0x8,
    /// <c>ACCWeenieObject::IsPlayer</c> 0x0058D6C0) that the client knows; else null, and the name box is left as it is.
    /// </summary>
    public static string? ReportedName(uint selected, uint self, WorldObject? selectedObject)
    {
        if (selected == 0 || selected == self || selectedObject is null || selectedObject.Guid != selected)
        {
            return null;
        }

        return (selectedObject.DescriptionFlags & RadarRules.PlayerBit) != 0 ? selectedObject.Name : null;
    }
}
