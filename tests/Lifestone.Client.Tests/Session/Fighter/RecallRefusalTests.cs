using Lifestone.Client.Session.Fighter;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>The one reading of the server's recall refusals (<see cref="RecallRefusal"/>).</summary>
public sealed class RecallRefusalTests
{
    [Theory]
    [InlineData(0u, RecallRefusalKind.None, false)]
    [InlineData(0x049Eu, RecallRefusalKind.NoLifestoneTie, true)]
    [InlineData(0x049Fu, RecallRefusalKind.Other, true)]
    [InlineData(0x04A3u, RecallRefusalKind.NoPortalTie, true)]
    [InlineData(0x04ADu, RecallRefusalKind.Other, true)]
    [InlineData(0x04CCu, RecallRefusalKind.Other, true)]
    [InlineData(0x0400u, RecallRefusalKind.Components, false)]
    [InlineData(0x0401u, RecallRefusalKind.None, false)]
    [InlineData(0x1234u, RecallRefusalKind.None, false)]
    public void Each_code_has_its_meaning_and_is_recorded_by_a_running_recall_or_not(uint code, RecallRefusalKind kind, bool recordedFromChat)
    {
        Assert.Equal(kind, RecallRefusal.Of(code));
        Assert.Equal(recordedFromChat, RecallRefusal.IsRecallChat(code));
    }

    [Theory]
    [InlineData("ServerError (code 0x49E) YouMustLinkToLifestoneToRecall 0x049E (x)", RecallRefusalKind.NoLifestoneTie, true)]
    [InlineData("YouMustLinkToPortalToRecall 0x04A3", RecallRefusalKind.NoPortalTie, true)]
    [InlineData("ServerError (code 0x400) YouDontHaveAllTheComponents 0x0400", RecallRefusalKind.Components, true)]
    [InlineData("ServerError (code 0x400)", RecallRefusalKind.Components, true)]
    [InlineData("ServerError (code 0x4A3)", RecallRefusalKind.NoPortalTie, false)]
    [InlineData("0x049E", RecallRefusalKind.Components, false)]
    [InlineData("0x049E", RecallRefusalKind.Other, false)]
    [InlineData(null, RecallRefusalKind.NoLifestoneTie, false)]
    public void A_failure_text_names_the_refusal_by_its_hex_code(string? text, RecallRefusalKind kind, bool named)
    {
        Assert.Equal(named, RecallRefusal.InText(text, kind));
    }

    [Fact]
    public void A_code_ACE_does_not_send_to_a_recall_is_named_by_its_number()
    {
        Assert.Equal("WeenieError 0x1234", RecallRefusal.Named(0x1234));
        Assert.StartsWith("YouMustLinkToLifestoneToRecall 0x049E", RecallRefusal.Named(0x049E), StringComparison.Ordinal);
    }
}
