using System.Buffers.Binary;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary><see cref="RetailExeValues"/> over a made-up PE image (invented bytes, no retail code): push operands and data words by address, and the refusals.</summary>
public sealed class RetailExeValuesTests
{
    private const uint ImageBase = 0x00400000;
    private const uint SectionVa = 0x1000;
    private const int SectionRaw = 0x200;
    private const int SectionSize = 0x200;

    [Fact]
    public void Push_operands_and_data_words_come_back_by_address_and_a_site_that_is_not_a_push_refuses_the_read()
    {
        var image = Image((0x10, [0x6A, 0xFF]), (0x20, [0x68, 0x00, 0x00, 0x80, 0x3F]), (0x40, [0x00, 0x00, 0x48, 0x42]), (0x50, [0x90, 0x01]));
        var read = RetailExeValues.Parse(image, [new(At(0x11), ExeValueKind.PushImm8), new(At(0x21), ExeValueKind.PushImm32), new(At(0x40), ExeValueKind.Data32)]);
        Assert.Null(read.Problem);
        Assert.Equal(0xFFFFFFFFu, read.Value(At(0x11))); // push imm8 is sign-extended
        Assert.Equal(1f, read.Float(At(0x21)));
        Assert.Equal(50f, read.Float(At(0x40)));
        Assert.Null(read.Value(At(0x60)));

        Assert.Contains("not the operand of a push", RetailExeValues.Parse(image, [new(At(0x51), ExeValueKind.PushImm8)]).Problem, StringComparison.Ordinal);
        Assert.Contains("outside the image", RetailExeValues.Parse(image, [new(At(0x1000), ExeValueKind.Data32)]).Problem, StringComparison.Ordinal);
        Assert.Contains("not a PE image", RetailExeValues.Parse(new byte[16], [new(At(0x10), ExeValueKind.Data32)]).Problem, StringComparison.Ordinal);
        Assert.Contains("no acclient.exe", RetailExeValues.Read(Path.Combine(Path.GetTempPath(), "lifestone-no-such-dir", "acclient.exe"), []).Problem, StringComparison.Ordinal);
    }

    private static uint At(int offset) => ImageBase + SectionVa + (uint)offset;

    private static byte[] Image(params (int Offset, byte[] Bytes)[] blocks)
    {
        var image = new byte[SectionRaw + SectionSize];
        image[0] = (byte)'M';
        image[1] = (byte)'Z';
        const int pe = 0x80;
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(0x3C), pe);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(pe), 0x00004550);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(pe + 6), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(pe + 20), 0xE0);
        const int optional = pe + 24;
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(optional), 0x010B);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(optional + 28), ImageBase);
        const int section = optional + 0xE0;
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 8), SectionSize);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 12), SectionVa);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 16), SectionSize);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 20), SectionRaw);
        foreach (var (offset, bytes) in blocks)
        {
            bytes.CopyTo(image, SectionRaw + offset);
        }

        return image;
    }
}
