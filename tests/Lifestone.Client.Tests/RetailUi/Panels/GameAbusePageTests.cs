using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The abuse report page over the real layout (<see cref="GameAbusePage"/>; docs/retail-ui.md section 23.23), through the shell the game builds: its three states, the
/// selected player's name, Continue live only with both fields, the report sent as ACE reads it (and left unanswered, as ACE leaves it), the answers on page three, Cancel and Done.
/// </summary>
public sealed class GameAbusePageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Page = SupportPageRules.AbusePage;
    private const uint Other = 0x50000077;

    private static string Text(SupportPagesRig rig, string token)
    {
        var strings = rig.Login.Manager.Services.Strings!;
        Assert.True(strings.TryReference(UiStringTables.UiEnum, token, out var reference));
        Assert.True(strings.TryGetString(reference, out var text));
        return text;
    }

    private static GameAbusePage OpenForm(SupportPagesRig rig)
    {
        var page = rig.Controller<GameAbusePage>(Page);
        rig.Open(Page);
        Assert.Equal(SupportPageRules.AbusePageOne, page.PageState);
        rig.Click(Page, SupportPageRules.AbuseReportButton);
        Assert.Equal(SupportPageRules.AbusePageTwo, page.PageState);
        return page;
    }

    [RequiresLocalDatsFact]
    public void The_form_needs_both_fields_and_continue_sends_the_report_which_ace_leaves_unanswered()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        Assert.Equal(PanelPageKind.Built, rig.Host.KindOf(Page));
        var page = OpenForm(rig);
        Assert.False(page.ContinueEnabled);

        rig.Type(Page, SupportPageRules.AbuseNameBox, "Grief Er");
        Assert.False(page.ContinueEnabled);
        rig.Type(Page, SupportPageRules.AbuseComplaintBox, "spoke rudely");
        Assert.True(page.ContinueEnabled);

        // Deleting is a TextDeleted message: one character left keeps Continue live, none ghosts it.
        var complaint = Assert.IsAssignableFrom<UiTextElement>(rig.Host.ElementFor(Page)!.GetChildRecursive(SupportPageRules.AbuseComplaintBox));
        while (complaint.Text.Length > 1)
        {
            complaint.DeleteBackward();
        }

        Assert.True(page.ContinueEnabled);
        complaint.DeleteBackward();
        Assert.False(page.ContinueEnabled);
    }

    [RequiresLocalDatsFact]
    public void Continue_sends_the_name_status_1_and_the_complaint_and_page_three_waits()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = OpenForm(rig);
        rig.Type(Page, SupportPageRules.AbuseNameBox, "Grief Er");
        rig.Type(Page, SupportPageRules.AbuseComplaintBox, "rude");
        rig.Click(Page, SupportPageRules.AbuseContinueButton);
        rig.Login.Run(0.2);

        Assert.Equal(SupportPageRules.AbusePageThree, page.PageState);
        Assert.Equal(Text(rig, SupportPageRules.AbuseWaitToken), page.Result);
        Assert.Equal(ActionOutcomeKind.Sent, page.LastReport!.Outcome!.Value.Kind);
        Assert.Contains(rig.Sends, static s => s.Type == GameActionTypes.AbuseLogRequest && s.First == 1);
        Assert.Contains("0140 unhandled", rig.World.AnswerLog);

        // ACE answers nothing: a second later page three still waits.
        rig.Login.Run(1);
        Assert.Equal(Text(rig, SupportPageRules.AbuseWaitToken), page.Result);
    }

    [RequiresLocalDatsTheory]
    [InlineData(0x04B8u, "ID_Abuse_Response_NoSuchCharacter")]
    [InlineData(0x04B9u, "ID_Abuse_Response_Self")]
    [InlineData(0x04BAu, "ID_Abuse_Response_Success")]
    public void An_answer_replaces_page_threes_text_and_shows_no_chat_line(uint code, string token)
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = rig.Controller<GameAbusePage>(Page);
        var spew = rig.Screen.Chat!.Spew!;
        var accepted = spew.Accepted;

        rig.Sink.OnWeenieError(rig.Context, rig.Header(0x028A), new WeenieErrorEvent(code, null));
        rig.Login.Frame();

        Assert.Equal(Text(rig, token), page.Result);
        Assert.Equal(accepted, spew.Accepted);
    }

    [RequiresLocalDatsFact]
    public void A_selected_player_fills_the_name_and_continue_stays_ghosted()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var basis = ReducerHarness.Create(Other, ReducerHarness.Stamps(), ReducerHarness.Position(0x7D640013), name: "Grief Er");
        rig.Sink.OnCreateObject(rig.Context, basis with { Weenie = basis.Weenie with { ObjectDescriptionFlags = 0x8 } }, isUpdate: false);
        rig.Screen.SelectionUi!.SelectedProvider = static () => Other;
        rig.Screen.SelectionUi.Update();
        Assert.Equal(Other, rig.Screen.SelectionUi.Selected);

        var page = OpenForm(rig);
        Assert.Equal("Grief Er", page.Name);
        Assert.False(page.ContinueEnabled); // retail does not re-check Continue after filling the name
    }

    [RequiresLocalDatsFact]
    public void Done_and_both_cancels_hide_the_page_empty_the_boxes_and_go_back_to_page_one_while_the_x_keeps_the_state()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = OpenForm(rig);
        rig.Type(Page, SupportPageRules.AbuseNameBox, "Grief Er");

        rig.Click(Page, 0x100000FC); // the X
        Assert.False(rig.Host.ElementFor(Page)!.IsShown);
        rig.Open(Page);
        Assert.Equal((SupportPageRules.AbusePageTwo, "Grief Er"), (page.PageState, page.Name));

        rig.Click(Page, SupportPageRules.AbuseCancelButton); // page two's
        Assert.False(rig.Host.ElementFor(Page)!.IsShown);
        Assert.Equal((SupportPageRules.AbusePageOne, string.Empty, string.Empty, false), (page.PageState, page.Name, page.Complaint, page.ContinueEnabled));

        rig.Open(Page);
        rig.Click(Page, SupportPageRules.AbuseCancelButton); // page one's
        Assert.False(rig.Host.ElementFor(Page)!.IsShown);

        page = OpenForm(rig);
        rig.Type(Page, SupportPageRules.AbuseNameBox, "Grief Er");
        rig.Type(Page, SupportPageRules.AbuseComplaintBox, "rude");
        rig.Click(Page, SupportPageRules.AbuseContinueButton);
        rig.Click(Page, SupportPageRules.AbuseDoneButton);
        Assert.False(rig.Host.ElementFor(Page)!.IsShown);
        Assert.Equal((SupportPageRules.AbusePageOne, string.Empty, string.Empty), (page.PageState, page.Name, page.Complaint));
    }

    [RequiresLocalDatsFact]
    public void Report_abuse_with_a_field_empty_says_so_in_the_spew_box_and_sends_nothing()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = OpenForm(rig);
        rig.Type(Page, SupportPageRules.AbuseNameBox, "Grief Er");
        page.ReportAbuse();
        rig.Login.Frame();

        Assert.Equal(SupportPageRules.AbusePageTwo, page.PageState);
        Assert.DoesNotContain(rig.Sends, static s => s.Type == GameActionTypes.AbuseLogRequest);
        Assert.True(rig.Screen.Chat!.Spew!.Contains(SupportPageRules.AbuseRefusalLine));
    }

    [RequiresLocalDatsFact]
    public void A_name_the_wire_refuses_goes_back_to_the_form_and_says_why()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = OpenForm(rig);
        rig.Type(Page, SupportPageRules.AbuseNameBox, "Griéf");
        rig.Type(Page, SupportPageRules.AbuseComplaintBox, "rude");
        rig.Click(Page, SupportPageRules.AbuseContinueButton);
        rig.Login.Run(0.2);

        Assert.Equal(ActionOutcomeKind.Refused, page.LastReport!.Outcome!.Value.Kind);
        Assert.Equal(SupportPageRules.AbusePageTwo, page.PageState);
        Assert.DoesNotContain(rig.Sends, static s => s.Type == GameActionTypes.AbuseLogRequest);
        rig.Login.Frame();
        Assert.True(rig.Screen.Chat!.Spew!.Contains("[Lifestone] The report was not sent: the name must be plain ASCII."));
    }
}
