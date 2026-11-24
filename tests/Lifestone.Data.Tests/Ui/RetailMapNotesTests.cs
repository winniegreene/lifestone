using System.Buffers.Binary;
using System.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// <see cref="RetailMapNotes"/> over a small made-up PE image (no retail bytes: the rows are invented): the section table maps the table's address to its file offset, the 53 rows come back in order with
/// their boxes and names, and a bad row, a non-PE file, a missing file or another build's hash refuses the whole read with a reason.
/// </summary>
public sealed class RetailMapNotesTests
{
    private const uint ImageBase = 0x00400000;
    private const uint SectionVa = 0x1000;
    private const int SectionRaw = 0x400;
    private const int SectionSize = 0x1000;
    private const uint Table = ImageBase + SectionVa;
    private const int NamesAt = 0x500;
    private const int NameSlot = 32;

    /// <summary>An image with one section holding a table of <see cref="RetailMapNotes.RowCount"/> rows: row i is the box (i, 2i, 5, 6) named "Place i".</summary>
    private static byte[] Image(Action<byte[]>? edit = null)
    {
        var image = new byte[SectionRaw + SectionSize];
        image[0] = (byte)'M';
        image[1] = (byte)'Z';
        const int pe = 0x80;
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(0x3C), pe);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(pe), 0x00004550);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(pe + 4), 0x014C);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(pe + 6), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(pe + 20), 0xE0);
        const int optional = pe + 24;
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(optional), 0x010B);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(optional + 28), ImageBase);
        const int section = optional + 0xE0;
        Encoding.ASCII.GetBytes(".rdata").CopyTo(image, section);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 8), SectionSize);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 12), SectionVa);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 16), SectionSize);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(section + 20), SectionRaw);
        for (var i = 0; i < RetailMapNotes.RowCount; i++)
        {
            var row = SectionRaw + (i * RetailMapNotes.RowBytes);
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(row), i);
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(row + 4), 2 * i);
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(row + 8), 5);
            BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(row + 12), 6);
            var name = NamesAt + (i * NameSlot);
            BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(row + 16), Table + (uint)name);
            Encoding.Unicode.GetBytes($"Place {i}\0").CopyTo(image, SectionRaw + name);
        }

        edit?.Invoke(image);
        return image;
    }

    [Fact]
    public void Every_row_comes_back_in_order_with_its_box_and_name()
    {
        var notes = RetailMapNotes.Parse(Image(), Table);
        Assert.Null(notes.Problem);
        Assert.Equal(RetailMapNotes.RowCount, notes.Notes.Count);
        Assert.Equal(new MapNote(0, 0, 5, 6, "Place 0"), notes.Notes[0]);
        Assert.Equal(new MapNote(52, 104, 5, 6, "Place 52"), notes.Notes[52]);
    }

    [Fact]
    public void A_name_pointer_outside_the_image_refuses_the_whole_read()
    {
        var notes = RetailMapNotes.Parse(Image(i => BinaryPrimitives.WriteUInt32LittleEndian(i.AsSpan(SectionRaw + (7 * RetailMapNotes.RowBytes) + 16), 0x00900000)), Table);
        Assert.Empty(notes.Notes);
        Assert.Contains("row 7", notes.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_name_refuses_the_read()
    {
        var notes = RetailMapNotes.Parse(Image(i => i.AsSpan(SectionRaw + NamesAt + (3 * NameSlot), 2).Clear()), Table);
        Assert.Contains("row 3", notes.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_box_off_the_map_refuses_the_read()
    {
        var notes = RetailMapNotes.Parse(Image(i => BinaryPrimitives.WriteInt32LittleEndian(i.AsSpan(SectionRaw + (2 * RetailMapNotes.RowBytes) + 8), 0)), Table);
        Assert.Contains("row 2 has a box", notes.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_table_past_the_section_refuses_the_read()
    {
        var notes = RetailMapNotes.Parse(Image(), Table + SectionSize - 8);
        Assert.Contains("outside the image", notes.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_that_is_not_a_PE_image_refuses_the_read()
    {
        Assert.Contains("MZ", RetailMapNotes.Parse(new byte[0x200], Table).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Read_refuses_a_missing_file_and_a_file_of_another_build_before_parsing_it()
    {
        var folder = Directory.CreateTempSubdirectory("lifestone-map-notes-");
        try
        {
            var path = Path.Combine(folder.FullName, RetailMapNotes.ExeFileName);
            Assert.Contains("no acclient.exe", RetailMapNotes.Read(path).Problem, StringComparison.Ordinal);
            File.WriteAllBytes(path, Image());
            var other = RetailMapNotes.Read(path);
            Assert.Empty(other.Notes);
            Assert.Contains("not the 11.6096 build", other.Problem, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
