using Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>The guid an equip line pins (<see cref="Equip.PinOf"/>; docs/instructions.md section 4, "Pins and keeps"): only <c>equip 0x&lt;guid&gt; pin</c> pins, and only by a guid. The guids and weenie here are test arguments.</summary>
public sealed class EquipPinOfTests
{
    [Fact]
    public void Only_a_guid_with_the_pin_word_pins()
    {
        Assert.Equal(0x80000101u, Equip.PinOf(["0x80000101", "pin"]));
        Assert.Equal(0x80000101u, Equip.PinOf(["0x80000101", "PIN"])); // a chat word, case-blind

        Assert.Null(Equip.PinOf(["0x80000101"])); // no pin word
        Assert.Null(Equip.PinOf(["2434", "pin"])); // a weenie class id names no one copy
        Assert.Null(Equip.PinOf(["0x80000101", "pinned"]));
        Assert.Null(Equip.PinOf(["0x00000000", "pin"])); // no guid is 0
        Assert.Null(Equip.PinOf(["0x80000101", "pin", "now"]));
        Assert.Null(Equip.PinOf([]));
    }
}
