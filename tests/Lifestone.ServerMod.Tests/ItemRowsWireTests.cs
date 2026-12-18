using Lifestone.ServerTools;

namespace Lifestone.ServerMod.Tests;

/// <summary>The rows word of <c>@lifestone item build</c> (server/mod/Shared/ItemRowsWire.cs): the client formats it, the mod parses it, and neither takes what the other would not.</summary>
public sealed class ItemRowsWireTests
{
    private static readonly ItemRow[] Every =
    [
        new(ItemRowKind.Int, 5, 150),
        new(ItemRowKind.Int, 19, -4000),
        new(ItemRowKind.Int64, 1, 12_345_678_901),
        new(ItemRowKind.Float, 13, Real: 1.5),
        new(ItemRowKind.Float, 14, Real: 0.0099999997764825821),
        new(ItemRowKind.Bool, 23, 1),
        new(ItemRowKind.Bool, 24, 0),
        new(ItemRowKind.String, 1, Text: "Minor Smoldering Atlan Wand"),
        new(ItemRowKind.String, 16, Text: "a;b=c d\"e%\té中\n%41"),
        new(ItemRowKind.String, 17, Text: string.Empty),
        new(ItemRowKind.Did, 8, 100_671_889),
        new(ItemRowKind.Iid, 8, 0x5000018E),
        new(ItemRowKind.Spell, 658, Real: 2),
    ];

    [Fact]
    public void Every_kind_of_row_round_trips_with_its_exact_value()
    {
        var word = ItemRowsWire.Format(Every);

        Assert.False(word.Contains(' ', StringComparison.Ordinal));
        Assert.False(word.Contains('"', StringComparison.Ordinal));
        Assert.True(ItemRowsWire.TryParse(word, out var rows, out var problem), problem);
        Assert.Equal(Every, rows);
    }

    [Fact]
    public void The_word_is_the_documented_grammar()
    {
        Assert.Equal(
            "i5=150;i19=-4000;j1=12345678901;f13=1.5;b23=1;s1=Atlan%20Wand;s16=a%3Bb%3Dc%20d%22e%25%09%C3%A9%0A;d8=100671889;o8=1342177678;p658=2",
            ItemRowsWire.Format(
            [
                new ItemRow(ItemRowKind.Int, 5, 150), new ItemRow(ItemRowKind.Int, 19, -4000), new ItemRow(ItemRowKind.Int64, 1, 12_345_678_901), new ItemRow(ItemRowKind.Float, 13, Real: 1.5), new ItemRow(ItemRowKind.Bool, 23, 1),
                new ItemRow(ItemRowKind.String, 1, Text: "Atlan Wand"), new ItemRow(ItemRowKind.String, 16, Text: "a;b=c d\"e%\té\n"), new ItemRow(ItemRowKind.Did, 8, 100_671_889), new ItemRow(ItemRowKind.Iid, 8, 0x5000018E), new ItemRow(ItemRowKind.Spell, 658, Real: 2),
            ]));
    }

    [Theory]
    [InlineData("")]
    [InlineData("i5")]
    [InlineData("i=1")]
    [InlineData("=1")]
    [InlineData("x5=1")]
    [InlineData("i5=1;;i6=2")]
    [InlineData("i5=1;")]
    [InlineData("i5=1;i5=2")]
    [InlineData("i65536=1")]
    [InlineData("i-1=1")]
    [InlineData("i5=2147483648")]
    [InlineData("i5=1.5")]
    [InlineData("i5=")]
    [InlineData("j5=9223372036854775808")]
    [InlineData("b5=2")]
    [InlineData("b5=true")]
    [InlineData("d5=-1")]
    [InlineData("o5=4294967296")]
    [InlineData("f5=NaN")]
    [InlineData("f5=Infinity")]
    [InlineData("f5=1e999")]
    [InlineData("f5=abc")]
    [InlineData("p5=x")]
    [InlineData("s5=a b")]
    [InlineData("s5=a%2")]
    [InlineData("s5=a%G0")]
    [InlineData("s5=a%C3")]
    [InlineData("s5=a,b")]
    [InlineData("s5=a\"b")]
    [InlineData("s5=a;b=c")]
    public void A_word_that_is_not_the_grammar_is_refused_with_the_entry_named(string word)
    {
        Assert.False(ItemRowsWire.TryParse(word, out var rows, out var problem));
        Assert.Null(rows);
        Assert.False(string.IsNullOrEmpty(problem));
    }

    [Fact]
    public void The_problem_names_the_entry_that_is_wrong()
    {
        Assert.False(ItemRowsWire.TryParse("i5=1;b6=2", out _, out var problem));
        Assert.Equal("the value of 'b6=2' is not a Bool value", problem);
        Assert.False(ItemRowsWire.TryParse("i5=1;i5=2", out _, out problem));
        Assert.Equal("the row i5 is given twice", problem);
        Assert.False(ItemRowsWire.TryParse("i5=1;y6=2", out _, out problem));
        Assert.Contains("'y6=2' is not <kind letter><id>=<value>", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_id_in_two_kinds_is_two_rows()
    {
        Assert.True(ItemRowsWire.TryParse("i5=1;f5=2.5;b5=1", out var rows, out _));
        Assert.Equal(3, rows!.Count);
    }

    [Fact]
    public void Format_refuses_what_parse_would_refuse()
    {
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([new ItemRow(ItemRowKind.Int, 5, 1), new ItemRow(ItemRowKind.Int, 5, 2)]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([new ItemRow(ItemRowKind.Float, 5, Real: double.NaN)]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([new ItemRow(ItemRowKind.Bool, 5, 2)]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([new ItemRow(ItemRowKind.String, 5, Text: new string('x', ItemRowsWire.MaxText + 1))]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([new ItemRow(ItemRowKind.Int, 5, int.MaxValue + 1L)]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([new ItemRow(ItemRowKind.Did, 5, -1)]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([.. Enumerable.Range(0, ItemRowsWire.MaxRows + 1).Select(i => new ItemRow(ItemRowKind.Int, (ushort)i, 1))]));
        Assert.Throws<ArgumentException>(() => ItemRowsWire.Format([.. Enumerable.Range(0, 20).Select(i => new ItemRow(ItemRowKind.String, (ushort)i, Text: new string('é', ItemRowsWire.MaxText)))]));
    }

    [Fact]
    public void The_limits_are_the_documented_ones()
    {
        Assert.Equal((512, 24_000, 2_048), (ItemRowsWire.MaxRows, ItemRowsWire.MaxLength, ItemRowsWire.MaxText));
        var full = ItemRowsWire.Format([.. Enumerable.Range(0, ItemRowsWire.MaxRows).Select(i => new ItemRow(ItemRowKind.Int, (ushort)i, 1))]);
        Assert.True(ItemRowsWire.TryParse(full, out var rows, out _));
        Assert.Equal(ItemRowsWire.MaxRows, rows!.Count);
    }
}
