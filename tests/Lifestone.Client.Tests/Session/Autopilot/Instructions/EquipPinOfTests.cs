using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Instructions;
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
        Assert.Equal(0x80000101u, Equip.PinOf(["0x80000101", "pin", "until", "level", "40"])); // a pin with its lifetime (docs/instructions.md section 16, "2026-11-26, pin lifetimes")
        Assert.Equal(0x80000101u, Equip.PinOf(["0x80000101", "pin", "for", "6", "h"]));
        Assert.Null(Equip.PinOf(["0x80000101", "pin", "for", "0", "h"])); // a bad lifetime pins nothing
    }

    /// <summary>The equip row binds <c>until_level</c> and <c>until_hours</c> to the line's lifetime words, with <c>pin=yes</c> alone; a bad one is refused <c>bad-until</c>.</summary>
    [Theory]
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes","until_level":40}""", "equip 0x80000101 pin until level 40", null)]
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes","until_hours":6}""", "equip 0x80000101 pin for 6 h", null)]
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes","until_hours":0.25}""", "equip 0x80000101 pin for 0.25 h", null)]
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes"}""", "equip 0x80000101 pin", null)]
    [InlineData("""{"do":"equip","guid":"0x80000101","until_level":40}""", null, "bad-args")] // a lifetime needs pin=yes
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes","until_level":40,"until_hours":6}""", null, "bad-until")]
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes","until_hours":0}""", null, "bad-until")]
    [InlineData("""{"do":"equip","guid":"0x80000101","pin":"yes","until_level":0}""", null, "bad-until")]
    public void The_equip_rows_pin_binds_its_lifetime_to_the_line(string item, string? line, string? refusal)
    {
        using var document = JsonDocument.Parse(item);
        var bind = Equip.Bind(document.RootElement);
        Assert.Equal((line, refusal), (bind.Line, bind.Refusal));
        if (line is not null)
        {
            Assert.Null(Equip.LineRefusal(line.Split(' ')[1..]));
        }
    }

    [Theory]
    [InlineData("0x80000101 pin until level forty")]
    [InlineData("0x80000101 pin for -1 h")]
    [InlineData("0x80000101 pin soon")]
    public void An_equip_lines_bad_lifetime_is_refused_bad_until(string words) =>
        Assert.Equal(PinAsk.BadUntil, Equip.LineRefusal(words.Split(' '))?.Refusal);
}
