namespace Lifestone.Client.Tests.Repository;

/// <summary>The C# views the source scans read: comments and literals blanked, offsets and line breaks kept.</summary>
public sealed class CSharpTextTests
{
    [Theory]
    [InlineData("var a = \"x // y\"; // z", "var a = \"x // y\";     ", "var a =         ;     ")]
    [InlineData("a /* b\n c */ d", "a     \n      d", "a     \n      d")]
    [InlineData("var c = '\"'; var d = \"e\";", "var c = '\"'; var d = \"e\";", "var c =    ; var d =    ;")]
    [InlineData("var c = '\\''; f();", "var c = '\\''; f();", "var c =     ; f();")]
    [InlineData("var v = @\"a\"\"b // c\"; g();", "var v = @\"a\"\"b // c\"; g();", "var v =             ; g();")]
    [InlineData("var e = @\"\"; h();", "var e = @\"\"; h();", "var e =    ; h();")]
    [InlineData("var q = @\"\"\"q\"\"\"; i();", "var q = @\"\"\"q\"\"\"; i();", "var q =         ; i();")]
    [InlineData("var r = \"\"\"\n \"q\" // x\n \"\"\"; j();", "var r = \"\"\"\n \"q\" // x\n \"\"\"; j();", "var r =    \n         \n    ; j();")]
    public void Comments_and_literals_are_blanked(string source, string withoutComments, string codeOnly)
    {
        Assert.Equal(withoutComments, CSharpText.WithoutComments(source));
        Assert.Equal(codeOnly, CSharpText.CodeOnly(source));
    }

    [Theory]
    [InlineData("var s = $\"{File.Exists(p)} // {x}\"; k();", "File.Exists(p)", "k();")]
    [InlineData("var s = $\"{(a ? \"b\" : \"c\")}\"; k();", "(a ?     :    )", "k();")]
    [InlineData("var s = $@\"{{ {M(\"}\")} }}\"; k();", "M(   )", "k();")]
    [InlineData("var s = $$\"\"\"{{N()}} {lit}\"\"\"; k();", "N()", "k();")]
    [InlineData("var s = $\"{new[] { 1 }.Length}\"; k();", "new[] { 1 }.Length", "k();")]
    public void Interpolation_holes_stay_code(string source, string hole, string after)
    {
        var code = CSharpText.CodeOnly(source);
        Assert.Equal(source.Length, code.Length);
        Assert.Contains(hole, code, StringComparison.Ordinal);
        Assert.EndsWith(after, code, StringComparison.Ordinal);
        Assert.DoesNotContain("lit", code, StringComparison.Ordinal);
        Assert.DoesNotContain("//", code, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("f(\"a \\\"b\\\" c\"); // \"d\"", "a \"b\" c")]
    [InlineData("var v = @\"a\"\"b\";", "a\"b")]
    [InlineData("var s = $\"her {(x ? \"wand\" : $\"{n} foci\")} and {{{y}}}\";", "wand|# foci|her # and {#}")]
    [InlineData("var r = $$\"\"\"her {{n}} \"q\" {lit}\"\"\"; g(\"\");", "her # \"q\" {lit}")]
    public void Every_literal_is_read_with_its_holes_filled(string source, string literals) =>
        Assert.Equal(literals, string.Join('|', CSharpText.Literals(source, static _ => "#")));

    [Theory]
    [InlineData("f($\"{t:0.0} s ago, {(a ? b : 0)}\");", "<{t:0.0}> s ago, <{(a ? b : 0)}>")]
    [InlineData("f($$\"\"\"{{n:N0}} of {m}\"\"\");", "<{{n:N0}}> of {m}")]
    public void A_hole_is_filled_by_its_source(string source, string literal) =>
        Assert.Equal(literal, Assert.Single(CSharpText.Literals(source, static hole => $"<{hole}>")));

    [Fact]
    public void An_unterminated_literal_stops_at_the_line_end()
    {
        Assert.Equal("var s =     \nk();", CSharpText.CodeOnly("var s = \"abc\nk();"));
    }

    [Fact]
    public void Every_checkout_source_keeps_its_length_and_lines()
    {
        foreach (var path in CheckoutFiles.All.Where(p => p.EndsWith(".cs", StringComparison.Ordinal)))
        {
            var text = CheckoutFiles.ReadText(path);
            var code = CheckoutFiles.ReadCSharpCode(path);
            Assert.Equal(text.Length, code.Length);
            Assert.Equal(text.Count(c => c == '\n'), code.Count(c => c == '\n'));
        }
    }
}
