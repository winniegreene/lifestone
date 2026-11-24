using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// Retail-gap S15: the meta-language's numbered labels and choice blocks (<see cref="StringMeta"/>, <c>StringMeta.Choice.cs</c>) on made-up strings, against retail's rules as re-expressed from
/// <c>r_Var</c> (11.6096 0x0067EAB0), <c>CheckForErrorsInChoiceBlock</c> (0x0067E7F0), <c>RenderNodes</c> (0x0067D3C0), <c>ChooseChoice</c> (0x0067D1E0) and <c>GetMatchScore</c> (0x0067D080).
/// </summary>
public sealed class StringMetaChoiceTests
{
    private static string? Render(string[] parts, string[] values, Func<int, bool>? singular = null) => StringMeta.Render(parts, values, out _, out _, singular);

    private static (string? Text, string? Problem, bool Syntax) Try(string[] parts, string[] values)
    {
        var text = StringMeta.Render(parts, values, out var problem, out var syntax);
        return (text, problem, syntax);
    }

    [Theory]
    [InlineData("1", "1 day")]
    [InlineData("2", "2 days")]
    [InlineData("0", "0 days")]
    [InlineData("", "")]
    public void A_labelled_block_picks_the_singular_or_the_plural_and_a_blank_value_neither(string value, string expected) =>
        Assert.Equal(expected, Render(["#1:", " #1:{day[1!b]|days[!b]}"], [value]));

    [Fact]
    public void A_block_may_stand_before_its_variable_and_a_separator_shows_only_before_a_value()
    {
        // The duration's shape: variable 1, its unit, a separator block bound forward to variable 2, then variable 2 and its unit.
        string[] parts = ["#1:", " #1:{hour[1!b]|hours[!b]}#2:{ [!b]}#2:", " #2:{minute[1!b]|minutes[!b]}"];
        Assert.Equal("1 hour 3 minutes", Render(parts, ["1", "3"]));
        Assert.Equal("2 hours", Render(parts, ["2", ""])!.TrimEnd());
        Assert.Equal("5 minutes", Render(parts, ["", "5"]));
    }

    [Fact]
    public void An_unlabelled_block_binds_the_one_unlabelled_variable_or_falls_back_to_the_minus_one_label()
    {
        Assert.Equal("3 coins", Render(["", " {coin[1]|coins[!1]}"], ["3"]));
        Assert.Equal("a coin", Render(["a #-1:", "{coin[1]|coins[!1]}"], ["1"])); // the -1 variable drives the block and is not printed
    }

    [Fact]
    public void Alternatives_score_as_GetMatchScore_with_the_later_of_a_tie_winning_and_no_match_rendering_nothing()
    {
        Assert.Equal(1, StringMeta.GetMatchScore("1", string.Empty));
        Assert.Equal(2, StringMeta.GetMatchScore("1", "1"));
        Assert.Equal(4, StringMeta.GetMatchScore("1", "1!b"));
        Assert.Equal(0, StringMeta.GetMatchScore("b", "1!b"));
        Assert.Equal(0, StringMeta.GetMatchScore(string.Empty, "x!")); // a '!' at the end reads the terminator, which is always found

        Assert.Equal("v second", Render(["", " {first[x]|second[x]}"], ["v[x]"])); // a tie: the later alternative
        Assert.Equal("v plain", Render(["", " {plain|marked[y]}"], ["v[x]"])); // no flags scores 1, a miss scores 0
        Assert.Equal("v ", Render(["", " {marked[y]}"], ["v[x]"])); // nothing above 0: nothing (the trailing space goes in StripMetaLetters, later)
    }

    [Theory]
    [InlineData(" 1", true)]
    [InlineData("+1", true)]
    [InlineData("1x", false)]
    [InlineData("1,234", false)]
    [InlineData("  ", false)]
    [InlineData("2", false)]
    public void A_value_is_flagged_singular_only_when_wcstol_reads_all_of_it_as_a_singular_integer(string value, bool singular)
    {
        var text = Render(["#1:", "#1:{one[1]|many[!1]}"], [value])!;
        Assert.EndsWith(singular ? "one" : "many", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_empty_value_is_blank_and_singular_only_when_the_rule_calls_zero_singular()
    {
        string[] parts = ["#1:", "#1:{one[1]|blank[b]}"];
        Assert.Equal("blank", Render(parts, [""])); // b only: 0 is not singular by the fallback (only 1)
        Assert.Equal("blank", Render(parts, [""], static n => n is 0 or 1)); // 1 and b both score 2: the later wins
        Assert.Equal("one", Render(["#1:", "#1:{blank[b]|one[1]}"], [""], static n => n is 0 or 1));
        Assert.True(StringMeta.TryWcstolWhole(string.Empty, out var zero));
        Assert.Equal(0, zero);
    }

    [Fact]
    public void The_singular_rule_is_a_parameter_with_only_1_by_default()
    {
        string[] parts = ["#1:", " #1:{s[1]|p[!1]}"];
        Assert.Equal("2 p", Render(parts, ["2"]));
        Assert.Equal("2 s", Render(parts, ["2"], static n => n == 2));
    }

    [Fact]
    public void Retail_s_binding_and_block_errors_are_render_failures()
    {
        Assert.Equal((null, true), Strip(Try(["#1:", " #1:", ""], ["a", "b"]))); // two variables with one non-zero ID
        Assert.StartsWith("multiple variables with the same ID", Try(["#1:", " #1:", ""], ["a", "b"]).Problem, StringComparison.Ordinal);
        Assert.StartsWith("multiple un-numbered variables", Try(["", " ", " {x|y[1]}"], ["a", "b"]).Problem, StringComparison.Ordinal);
        Assert.StartsWith("no variable has the same ID 2", Try(["#1:", " #2:{x|y[1]}"], ["a"]).Problem, StringComparison.Ordinal);
        Assert.StartsWith("no default variable exists", Try(["#1:", " {x|y[1]}"], ["a"]).Problem, StringComparison.Ordinal);
        var defaults = Try(["", " {x|y}"], ["a"]);
        Assert.True(defaults.Syntax);
        Assert.StartsWith("multiple default choices", defaults.Problem, StringComparison.Ordinal);
        Assert.True(Try(["", " {x|y[1]"], ["a"]).Syntax); // no '}'
    }

    [Fact]
    public void Nesting_variables_in_blocks_gender_letters_capitals_and_outside_blocks_stay_unsupported()
    {
        Assert.Equal((null, false), Strip(Try(["{a{b}}"], [])));
        Assert.Contains("nested", Try(["{a{b}}"], []).Problem, StringComparison.Ordinal);
        Assert.Contains("variable inside", Try(["{a", "}"], ["x"]).Problem, StringComparison.Ordinal);
        Assert.Equal((null, false), Strip(Try(["", " {his[M]|her[F]}"], ["Pat[M]"])));
        Assert.Contains("gender", Try(["", " {his[M]|her[F]}"], ["Pat[M]"]).Problem, StringComparison.Ordinal);
        Assert.Equal((null, false), Strip(Try(["^", ""], ["x"])));
        Assert.Equal((null, false), Strip(Try(["{{keepspaces}}A  B"], [])));
    }

    private static (string? Text, bool Syntax) Strip((string? Text, string? Problem, bool Syntax) r) => (r.Text, r.Syntax);
}
