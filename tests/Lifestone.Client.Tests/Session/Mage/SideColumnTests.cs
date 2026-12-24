using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The side column's order (docs/autopilot-rules.md, "The side column"): the foci on top in their own order, the packs below in theirs, the major-cantrip pack lowest. The moves are applied by ACE's rule for a put into the
/// player's own column at a placement (<see cref="SideColumn.Apply"/>: out of its place, then in at the new one), over a table of starting columns. Pure: not proved here is ACE's answer to the move, which needs the server.
/// </summary>
public sealed class SideColumnTests
{
    private const uint Review = 0x700;

    private static readonly Dictionary<string, ColumnEntry> Entries = new()
    {
        ["F1"] = new(0x101, "Foci of Enchantment", true),
        ["F2"] = new(0x102, "Foci of Artifice", true),
        ["F3"] = new(0x103, "Foci of Verdancy", true),
        ["F4"] = new(0x104, "Foci of Strife", true),
        ["P1"] = new(0x501, "Pack", false),
        ["P2"] = new(0x502, "Pack", false),
        ["S"] = new(0x503, "Sack", false),
        ["R"] = new(Review, "Pack", false),
    };

    private static List<ColumnEntry> Column(string words) => [.. words.Split(' ').Select(w => Entries[w])];

    private static string Words(IEnumerable<ColumnEntry> column) => string.Join(' ', column.Select(e => Entries.Single(p => p.Value == e).Key));

    [Theory]
    [InlineData("F1 F2 F3 F4 P1 P2 R", true, "F1 F2 F3 F4 P1 P2 R", 0)] // in order: nothing moves
    [InlineData("P1 F1 F2 F3 F4 P2 R", true, "F1 F2 F3 F4 P1 P2 R", 1)] // a bought pack lands on top: it alone goes down
    [InlineData("R F1 F2 F3 F4 P1 P2", true, "F1 F2 F3 F4 P1 P2 R", 1)] // a pack taken back from a corpse lands on top
    [InlineData("F1 F2 F3 F4 R P1 P2", true, "F1 F2 F3 F4 P1 P2 R", 1)] // the major-cantrip pack above the others
    [InlineData("F1 P1 F2 P2 F3 R F4", true, "F1 F2 F3 F4 P1 P2 R", 3)] // interleaved: the foci keep their order, so do the packs
    [InlineData("S P1 P2 F3 F4", true, "F3 F4 S P1 P2", 2)] // two foci held, no major-cantrip pack: the packs keep their order under them
    [InlineData("P1 R F4", true, "F4 P1 R", 1)]
    [InlineData("R P1 P2", false, "R P1 P2", 0)] // no foci, and no pack is named lowest: as it is
    public void The_moves_put_the_foci_on_top_and_the_major_cantrip_pack_lowest(string start, bool reviewIsLowest, string expected, int moves)
    {
        var column = Column(start);
        var lowest = reviewIsLowest ? Review : 0u;

        var plan = SideColumn.Plan(column, new ColumnOrder(0, 0, lowest));
        var after = plan.Aggregate(column, (c, m) => SideColumn.Apply(c, m));

        Assert.Equal(expected, Words(SideColumn.Target(column, new ColumnOrder(0, 0, lowest))));
        Assert.Equal(expected, Words(after));
        Assert.Equal(moves, plan.Count);
        Assert.True(SideColumn.InOrder(after, new ColumnOrder(0, 0, lowest)));
        Assert.Empty(SideColumn.Plan(after, new ColumnOrder(0, 0, lowest))); // a second sort finds nothing to do
        Assert.All(plan, m => Assert.InRange(m.Placement, 0, column.Count - 1));
    }

    [Fact]
    public void A_move_is_logged_with_its_place_counted_from_one_and_its_reason()
    {
        var plan = SideColumn.Plan(Column("R F1 P1"), new ColumnOrder(0, 0, Review));

        Assert.Equal(["packs: column: move 'Pack' 0x00000700 to place 3 (the pack of her major-cantrip pieces: lowest)"], plan.Select(m => m.ToString()));
        Assert.Equal("focus 'Foci of Enchantment' 0x00000101, pack 'Pack' 0x00000501, pack 'Pack' 0x00000700", SideColumn.Words(plan.Aggregate(Column("R F1 P1"), (c, m) => SideColumn.Apply(c, m))));
    }

    [Fact]
    public void Ace_s_rule_takes_the_entry_out_then_puts_it_in_at_the_place()
    {
        var column = Column("F1 F2 P1 R");

        Assert.Equal("F2 F1 P1 R", Words(SideColumn.Apply(column, new ColumnMove(0x101, "Foci of Enchantment", 1, "test"))));
        Assert.Equal("F2 P1 R F1", Words(SideColumn.Apply(column, new ColumnMove(0x101, "Foci of Enchantment", 9, "test")))); // a place past the end: last
        Assert.Equal("F1 F2 P1 R", Words(SideColumn.Apply(column, new ColumnMove(0x999, "gone", 0, "test")))); // not in the column: unchanged
    }
}
