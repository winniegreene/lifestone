using Lifestone.ServerTools;

namespace Lifestone.ServerMod.Tests.Core;

public sealed class PortalTieRulesTests
{
    [Fact]
    public void Only_Koji_the_Enchanter_may_be_given_a_tie()
    {
        Assert.Null(PortalTieRules.CallerRefusal("Koji the Enchanter"));
        Assert.Null(PortalTieRules.CallerRefusal("KOJI THE ENCHANTER"));
        foreach (var other in new[] { "Dora", "Qwinnie", "Winnie", "Koji" })
        {
            var refusal = PortalTieRules.CallerRefusal(other);
            Assert.Equal(ToolErrors.NotTieTarget, refusal!.Code);
            Assert.Equal("only Koji the Enchanter may be given a portal tie; you are " + other, refusal.Message);
        }

        Assert.Contains(ToolErrors.NotTieTarget, ToolErrors.All);
    }
}
