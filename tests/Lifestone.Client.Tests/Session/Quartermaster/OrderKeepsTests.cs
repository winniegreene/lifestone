using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Tests.Session.Quartermaster;

/// <summary>
/// The keeps and pins in force for a session's read model (<see cref="OrderKeeps"/>, <see cref="Wardrobe.Pins"/>; docs/instructions.md section 4, "Pins and keeps"): one of each a read model, empty until stated; a statement replaces the
/// one before whole, with its revision; a kept weenie's reason, and none for any other. Every weenie, guid and reason here is a test argument.
/// </summary>
public sealed class OrderKeepsTests
{
    private const uint Taper = 2434, Tincture = 27329, Robe = 0x80000101, Ring = 0x80000102;

    [Fact]
    public void Each_read_model_has_its_own_keeps_empty_until_stated()
    {
        var first = new GameState();
        var second = new GameState();

        Assert.Same(OrderKeeps.For(first), OrderKeeps.For(first));
        Assert.NotSame(OrderKeeps.For(first), OrderKeeps.For(second));
        Assert.Equal(0, OrderKeeps.For(first).Revision);
        Assert.Null(OrderKeeps.For(first).ReasonOf(Taper));

        OrderKeeps.For(first).State(new Dictionary<uint, string> { [Taper] = "keep 2434 (2) by i1" }, 3);
        Assert.Equal("keep 2434 (2) by i1", OrderKeeps.For(first).ReasonOf(Taper));
        Assert.Null(OrderKeeps.For(second).ReasonOf(Taper)); // another session's model reads none
    }

    [Fact]
    public void A_statement_replaces_the_keeps_before_it_with_its_revision()
    {
        var keeps = OrderKeeps.For(new GameState());
        var reasons = new Dictionary<uint, string> { [Taper] = "keep 2434 (2) by i1", [Tincture] = "keep 27329 (1) by o1" };
        keeps.State(reasons, 3);
        reasons.Remove(Taper); // the stated set is a copy: the caller's later change is not read
        Assert.Equal(("keep 2434 (2) by i1", "keep 27329 (1) by o1", 3L), (keeps.ReasonOf(Taper), keeps.ReasonOf(Tincture), keeps.Revision));

        keeps.State(new Dictionary<uint, string> { [Tincture] = "keep 27329 (4) by o1, o2" }, 5);
        Assert.Null(keeps.ReasonOf(Taper));
        Assert.Equal(("keep 27329 (4) by o1, o2", 5L), (keeps.ReasonOf(Tincture), keeps.Revision));

        keeps.State(new Dictionary<uint, string>(), 6);
        Assert.Null(keeps.ReasonOf(Tincture));
        Assert.Equal(6, keeps.Revision);
    }

    [Fact]
    public void The_wardrobe_states_its_pins_whole_with_their_revision()
    {
        var wardrobe = Wardrobe.For(new GameState());
        Assert.Empty(wardrobe.Pins);
        Assert.Equal(0, wardrobe.PinsRevision);
        Assert.False(wardrobe.IsPinned(Robe));

        var pins = new HashSet<uint> { Robe, Ring };
        wardrobe.StatePins(pins, 4);
        pins.Remove(Ring); // a copy is stated
        Assert.True(wardrobe.IsPinned(Robe) && wardrobe.IsPinned(Ring));
        Assert.Equal(4, wardrobe.PinsRevision);

        wardrobe.StatePins(new HashSet<uint> { Ring }, 7);
        Assert.False(wardrobe.IsPinned(Robe));
        Assert.Equal([Ring], wardrobe.Pins);
        Assert.Equal(7, wardrobe.PinsRevision);
    }
}
