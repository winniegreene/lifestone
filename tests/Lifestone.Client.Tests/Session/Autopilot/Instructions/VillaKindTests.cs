using Lifestone.Client.Session.Housing;
using static Lifestone.Client.Tests.Session.Autopilot.Instructions.InstructionKindsTests;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>
/// The villa row's catalog half (docs/instructions.md section 3, the villa row): the binder writes <c>villa step|owned</c>, and the line's check takes none, <c>step</c> or <c>owned</c> and refuses every other line <c>bad-args</c>.
/// </summary>
public sealed class VillaKindTests
{
    [Theory]
    [InlineData("""{"do":"villa","until":"step"}""", "villa step")]
    [InlineData("""{"do":"villa","until":"owned"}""", "villa owned")]
    [InlineData("""{"do":"villa","until":"OWNED"}""", "villa owned")] // the line is written lower case
    public void The_binder_writes_the_chat_line(string item, string line)
    {
        var bound = Kinds.Villa.Bind(Json(item));
        Assert.Null(bound.Refusal);
        Assert.Equal(line, bound.Line);
        Assert.Equal("binds to /" + line, bound.Detail);
    }

    [Theory]
    [InlineData("""{"do":"villa"}""")]
    [InlineData("""{"do":"villa","until":null}""")]
    [InlineData("""{"do":"villa","until":7}""")]
    [InlineData("""{"do":"villa","until":"forever"}""")]
    [InlineData("""{"do":"villa","until":""}""")]
    [InlineData("""{"do":"villa","until":"walk"}""")] // the walk-only test is a chat or desk line, never an instruct item's
    public void The_binder_refuses_any_other_until_as_bad_args(string item) => RefusedAs(Kinds.Villa.Bind(Json(item)), "bad-args");

    [Fact]
    public void The_line_check_takes_none_step_owned_or_walk_and_refuses_the_rest()
    {
        foreach (var words in new[] { Array.Empty<string>(), ["step"], ["owned"], ["Step"], ["walk"] })
        {
            Assert.Null(Kinds.Villa.LineRefusal(words));
        }

        foreach (var words in new[] { ["now"], ["step", "owned"], ["owned", "now"], new[] { string.Empty } })
        {
            var refused = Kinds.Villa.LineRefusal(words)!;
            Assert.Null(refused.Line);
            Assert.Equal("bad-args", refused.Refusal);
            Assert.Contains("[step|owned|walk]", refused.Detail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_until_of_a_line_alone_is_step()
    {
        Assert.Equal(VillaUntil.Step, VillaOrderRule.UntilOf([]));
        Assert.Equal(VillaUntil.Step, VillaOrderRule.UntilOf(["step"]));
        Assert.Equal(VillaUntil.Owned, VillaOrderRule.UntilOf(["owned"]));
        Assert.Null(VillaOrderRule.UntilOf(["owned", "step"]));
        Assert.Null(VillaOrderRule.UntilOf(["house"]));
    }

    [Fact]
    public void The_purchase_refusal_is_not_built_and_names_its_todo()
    {
        Assert.Equal("not-built", VillaOrderRule.PurchaseToken);
        Assert.StartsWith("TODO(" + VillaOrderRule.PurchaseTodo + "): ", VillaOrderRule.PurchaseDetail, StringComparison.Ordinal);
        Assert.EndsWith("nothing was done", VillaOrderRule.PurchaseDetail, StringComparison.Ordinal);
    }
}
