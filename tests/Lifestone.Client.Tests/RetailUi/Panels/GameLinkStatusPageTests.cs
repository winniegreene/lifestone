using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The link status page over the real layout (<see cref="GameLinkStatusPage"/>; docs/retail-ui.md section 23.23), through the shell the game builds: it opens from the
/// link indicator, shows retail's five strings, pings the stand-in server when it shows and shows the round trip at the next update, and closes from its X.
/// </summary>
public sealed class GameLinkStatusPageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint LinkIndicator = 0x100000F8;
    private const uint CloseButton = 0x100000FC;

    private static string Line(SupportPagesRig rig, string token, UiStringVariables? variables = null)
    {
        var strings = rig.Login.Manager.Services.Strings!;
        Assert.True(strings.TryReference(UiStringTables.UiEnum, token, out var reference));
        Assert.True(strings.TryGetString(reference, variables, out var text));
        return text;
    }

    private static string PingLine(SupportPagesRig rig, string value) =>
        Line(rig, "ID_LinkStatus_Ping", new UiStringVariables().SetText(LinkStatusPageRules.PingVariable, value));

    [RequiresLocalDatsFact]
    public void The_link_indicator_opens_the_page_which_shows_the_five_strings_and_asks_for_a_ping()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = rig.Controller<GameLinkStatusPage>(GameLinkStatusPage.Page);
        Assert.Equal(PanelPageKind.Built, rig.Host.KindOf(GameLinkStatusPage.Page));

        Assert.True(rig.Login.Click(rig.Screen.Root!.GetChildRecursive(LinkIndicator)!));
        rig.Login.Frame();
        Assert.True(rig.Host.ElementFor(GameLinkStatusPage.Page)!.IsShown);
        Assert.True(page.Updates >= 1);
        Assert.StartsWith(Line(rig, "ID_LinkStatus_Info"), page.Text, StringComparison.Ordinal);
        Assert.Contains(Line(rig, "ID_LinkStatus_Colors"), page.Text, StringComparison.Ordinal);
        Assert.Contains(Line(rig, "ID_LinkStatus_Disconnect"), page.Text, StringComparison.Ordinal);
        Assert.EndsWith(PingLine(rig, LinkStatusPageRules.UnknownPing), page.Text, StringComparison.Ordinal); // no answer yet

        // The stand-in sends no datagram, so none is lost: the loss reads 0.00.
        var language = rig.Login.Manager.Services.Strings!.Language!;
        Assert.Contains(Line(rig, "ID_LinkStatus_PacketLoss", new UiStringVariables().SetFloat(LinkStatusPageRules.LossVariable, 0, 2, language)), page.Text, StringComparison.Ordinal);
        Assert.Equal(1, page.PingsRequested);
        Assert.Contains(rig.Sends, static s => s.Type == GameActionTypes.PingRequest);
    }

    [RequiresLocalDatsFact]
    public void The_stand_ins_answer_is_timed_and_the_next_update_shows_it_and_pings_again()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = rig.Controller<GameLinkStatusPage>(GameLinkStatusPage.Page);
        rig.Open(GameLinkStatusPage.Page);

        Assert.True(rig.Login.RunUntil(() => page.RoundTripSeconds > 0, 5), "the stand-in did not answer the ping");
        Assert.Contains("01EA", rig.World.AnswerLog);
        Assert.Contains(rig.Sends, static s => s.Type == GameActionTypes.PingRequest);

        var pings = page.PingsRequested;
        Assert.True(rig.Login.RunUntil(() => page.PingsRequested > pings, LinkStatusPageRules.UpdateSeconds + 1), "the next update did not ping");
        var ms = LinkStatusPageRules.PingMilliseconds(page.RoundTripSeconds) ?? 0;
        Assert.True(ms > 0);
        Assert.DoesNotContain(LinkStatusPageRules.UnknownPing, page.Text, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Its_X_closes_it_and_hidden_it_neither_updates_nor_pings()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = rig.Controller<GameLinkStatusPage>(GameLinkStatusPage.Page);
        rig.Open(GameLinkStatusPage.Page);
        rig.Click(GameLinkStatusPage.Page, CloseButton);
        Assert.False(rig.Host.ElementFor(GameLinkStatusPage.Page)!.IsShown);

        var (updates, pings) = (page.Updates, page.PingsRequested);
        rig.Login.Run(LinkStatusPageRules.UpdateSeconds * 3);
        Assert.Equal((updates, pings), (page.Updates, page.PingsRequested));
    }

    [RequiresLocalDatsTheory]
    [InlineData(UiRetailGlitches.None, "10")]
    [InlineData(UiRetailGlitches.NumberCarry, "0")]
    public void A_round_trip_of_9_6_ms_reads_10_or_retails_0(UiRetailGlitches glitches, string shown)
    {
        using var rig = SupportPagesRig.Enter(fixture, glitches, answerSeconds: 60);
        var page = rig.Controller<GameLinkStatusPage>(GameLinkStatusPage.Page);
        Assert.True(rig.Host.Toggle(GameLinkStatusPage.Page)); // the ping goes out at the show; the stand-in answers in a minute
        var asked = page.Updates;
        Assert.Equal(1, page.PingsRequested);

        rig.Login.Frame(0.0096);
        rig.Sink.OnPingResponse(rig.Context, rig.Header(GameEventTypes.PingResponse));
        Assert.Equal(0.0096, page.RoundTripSeconds, 6);
        page.Update();

        Assert.True(page.Updates > asked);
        Assert.EndsWith(PingLine(rig, shown), page.Text, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void Idle_frames_between_updates_allocate_nothing()
    {
        using var rig = SupportPagesRig.Enter(fixture);
        var page = rig.Controller<GameLinkStatusPage>(GameLinkStatusPage.Page);
        rig.Open(GameLinkStatusPage.Page);
        rig.Login.Frame();
        var now = rig.Login.Manager.Now;
        page.Step(now);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 300; i++)
        {
            page.Step(now + (i * 0.01));
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
