using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The abuse and assistance pages' rules without the UI (<see cref="SupportPageRules"/>; <c>gmAbuseUI::HandleTextEntry</c> 11.6096 0x004BCD00, <c>HandleSelection</c> 0x004BCF50,
/// <c>RecvNotice_AbuseReportResponse</c> 0x004BCE40; docs/retail-ui.md section 23.23).
/// </summary>
public sealed class SupportPageRulesTests
{
    private const uint Self = ReducerHarness.PlayerGuid;
    private const uint Other = 0x50000077;

    private static WorldObject Thing(uint guid, uint descriptionFlags, string name)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), name: name);
        return new WorldObject(basis with { Weenie = basis.Weenie with { ObjectDescriptionFlags = descriptionFlags } }, guid == Self, 0);
    }

    [Theory]
    [InlineData("", "", false)]
    [InlineData("Ann", "", false)]
    [InlineData("", "rude", false)]
    [InlineData("Ann", "rude", true)]
    [InlineData(" ", " ", true)]
    public void Continue_needs_both_fields_on_the_abuse_page(string name, string complaint, bool live) =>
        Assert.Equal(live, SupportPageRules.ContinueEnabled(name, complaint));

    [Theory]
    [InlineData("", false)]
    [InlineData(" ", true)]
    [InlineData("help", true)]
    public void Continue_needs_any_text_on_the_assistance_page(string entry, bool live) =>
        Assert.Equal(live, SupportPageRules.ContinueEnabled(entry));

    [Theory]
    [InlineData(0x04B8u, "ID_Abuse_Response_NoSuchCharacter")]
    [InlineData(0x04B9u, "ID_Abuse_Response_Self")]
    [InlineData(0x04BAu, "ID_Abuse_Response_Success")]
    [InlineData(0x04B7u, null)]
    [InlineData(0x0049u, null)]
    public void Each_abuse_answer_has_its_page_three_string(uint code, string? token) =>
        Assert.Equal(token, SupportPageRules.AbuseAnswerToken(code));

    [Fact]
    public void Only_a_known_player_other_than_oneself_fills_the_name()
    {
        Assert.Equal("Grief Er", SupportPageRules.ReportedName(Other, Self, Thing(Other, 0x8, "Grief Er")));
        Assert.Null(SupportPageRules.ReportedName(Self, Self, Thing(Self, 0x8, "Me")));
        Assert.Null(SupportPageRules.ReportedName(Other, Self, null));
        Assert.Null(SupportPageRules.ReportedName(Other, Self, Thing(Other, 0x0, "Drudge Prowler")));
        Assert.Null(SupportPageRules.ReportedName(0, Self, null));
    }
}
