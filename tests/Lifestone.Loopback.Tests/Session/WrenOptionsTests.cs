using Lifestone.Headless;

namespace Lifestone.Loopback.Tests.Session;

public sealed class WrenOptionsTests
{
    [Fact]
    public void Wren_requires_her_own_account_and_an_explicit_fresh_switch_to_reset()
    {
        var resume = HeadlessOptions.Parse(["--scenario=wren-run", "--account=wren"]);
        Assert.Empty(resume.Errors);
        Assert.False(resume.FreshCharacter);
        var reset = HeadlessOptions.Parse(["--scenario=wren-run", "--account=wren", "--fresh-character"]);
        Assert.Empty(reset.Errors);
        Assert.True(reset.FreshCharacter);
        Assert.NotEmpty(HeadlessOptions.Parse(["--scenario=wren-run", "--account=qwinnie", "--fresh-character"]).Errors);
        Assert.NotEmpty(HeadlessOptions.Parse(["--scenario=wren-run", "--account=wren", "--character=Qwinnie"]).Errors);
    }
}
