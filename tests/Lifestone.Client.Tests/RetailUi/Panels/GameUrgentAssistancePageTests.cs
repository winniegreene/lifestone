using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The urgent assistance page over the real layout (<see cref="GameUrgentAssistancePage"/>; docs/retail-ui.md section 23.23): its three states, Continue live with text,
/// the request handed once to the Help channel sender (the shell's: the Action API's ChatChannel, answered by the stand-in as ACE answers), and never "sent" for a request that was
/// not (no sender, or a refusing one), which a labelled spew line says.
/// </summary>
public sealed class GameUrgentAssistancePageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint Page = SupportPageRules.AssistancePage;

    private static GameUrgentAssistancePage Rebuilt(SupportPagesRig rig, Func<string, bool>? sender)
    {
        // A second controller over the same page, with the sender under test in place of the shell's.
        var page = GameUrgentAssistancePage.Create(rig.Screen.PanelControllers!, sender)!;
        rig.Controller<GameUrgentAssistancePage>(Page).Dispose();
        return page;
    }

    private static void ToForm(SupportPagesRig rig, GameUrgentAssistancePage page)
    {
        rig.Open(Page);
        Assert.Equal(SupportPageRules.AssistancePageOne, page.PageState);
        rig.Click(Page, SupportPageRules.AssistanceOkButton);
        Assert.Equal(SupportPageRules.AssistancePageTwo, page.PageState);
        Assert.False(page.ContinueEnabled);
    }

    [RequiresLocalDatsFact]
    public void Continue_hands_the_request_once_to_the_help_channel_and_shows_page_three()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        Assert.Equal(PanelPageKind.Built, rig.Host.KindOf(Page));
        var sent = new List<string>();
        var page = Rebuilt(rig, text =>
        {
            sent.Add(text);
            return true;
        });
        ToForm(rig, page);

        rig.Type(Page, SupportPageRules.AssistanceEntryBox, "stuck in a wall");
        Assert.True(page.ContinueEnabled);
        rig.Click(Page, SupportPageRules.AssistanceContinueButton);

        Assert.Equal(["stuck in a wall"], sent);
        Assert.Equal(SupportPageRules.AssistancePageThree, page.PageState);

        rig.Click(Page, SupportPageRules.AssistanceDoneButton);
        Assert.False(rig.Host.ElementFor(Page)!.IsShown);
        Assert.Equal((SupportPageRules.AssistancePageOne, string.Empty, false), (page.PageState, page.Entry, page.ContinueEnabled));
        page.Dispose();
    }

    [RequiresLocalDatsFact]
    public void Without_a_sender_the_page_stays_on_its_form_and_says_so_once()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = Rebuilt(rig, null);
        ToForm(rig, page);
        rig.Type(Page, SupportPageRules.AssistanceEntryBox, "help");
        rig.Click(Page, SupportPageRules.AssistanceContinueButton);
        page.Continue();

        Assert.Equal(SupportPageRules.AssistancePageTwo, page.PageState);
        Assert.Equal(0, page.Sent);
        Assert.Single(rig.Login.Log.Lines, static l => l.Contains("built without a Help channel sender", StringComparison.Ordinal));
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("TODO(", StringComparison.Ordinal) && l.Contains("help", StringComparison.OrdinalIgnoreCase));
        rig.Login.Frame();
        Assert.True(rig.Screen.Chat!.Spew!.Contains(SupportPageRules.AssistanceNotWiredLine));
        Assert.StartsWith("[Lifestone] ", SupportPageRules.AssistanceNotWiredLine, StringComparison.Ordinal);
        page.Dispose();
    }

    [RequiresLocalDatsFact]
    public void The_shell_s_page_sends_the_request_on_the_help_channel_and_the_stand_in_answers_as_ace()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = rig.Controller<GameUrgentAssistancePage>(Page);
        Assert.True(page.HasSender);
        ToForm(rig, page);
        rig.Type(Page, SupportPageRules.AssistanceEntryBox, "stuck in a wall");
        rig.Click(Page, SupportPageRules.AssistanceContinueButton);

        Assert.Equal((SupportPageRules.AssistancePageThree, 1), (page.PageState, page.Sent));
        Assert.Contains((Lifestone.Net.Messages.GameActionTypes.ChatChannel, SupportPageRules.HelpChannel, 0u, 0u), rig.Sends);

        // ACE's GameActionChatChannel, case Channel.Help: one server line for a sender whose ChannelsActive lacks Help (StandInWorld.HelpChannelAnswer).
        Assert.True(rig.Login.RunUntil(() => rig.World.AnswerLog.Contains("F7E0 help"), 3), "the stand-in did not answer the Help channel within 3 s");
        Assert.DoesNotContain(rig.Login.Log.Lines, static l => l.Contains("built without a Help channel sender", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_refused_send_stays_on_the_form_and_cancel_starts_over()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = Rebuilt(rig, static _ => false);
        ToForm(rig, page);
        rig.Type(Page, SupportPageRules.AssistanceEntryBox, "help");
        rig.Click(Page, SupportPageRules.AssistanceContinueButton);
        Assert.Equal(SupportPageRules.AssistancePageTwo, page.PageState);
        rig.Login.Frame();
        Assert.True(rig.Screen.Chat!.Spew!.Contains(SupportPageRules.AssistanceRefusedLine));

        rig.Click(Page, SupportPageRules.AssistanceCancelButton);
        Assert.False(rig.Host.ElementFor(Page)!.IsShown);
        Assert.Equal((SupportPageRules.AssistancePageOne, string.Empty), (page.PageState, page.Entry));
        page.Dispose();
    }
}
