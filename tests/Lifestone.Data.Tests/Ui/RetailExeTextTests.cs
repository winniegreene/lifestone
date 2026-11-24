using System.Buffers.Binary;
using System.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// <see cref="RetailExeText"/>: a made-up PE image (invented lines, no retail bytes) gives its lines by address and refuses an unprintable or unended one; the user's own exe, when present,
/// gives the two mouse-turning lines (their text is not asserted, so nothing of the exe is in the repository).
/// </summary>
public sealed class RetailExeTextTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint ImageBase = 0x00400000;
    private const uint SectionVa = 0x1000;
    private const int SectionRaw = 0x200;
    private const int SectionSize = 0x200;

    private static byte[] Image(params (int Offset, byte[] Bytes)[] lines)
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
        foreach (var (offset, bytes) in lines)
        {
            bytes.CopyTo(image, SectionRaw + offset);
        }

        return image;
    }

    private static uint At(int offset) => ImageBase + SectionVa + (uint)offset;

    [Fact]
    public void Lines_come_back_by_address_and_a_bad_line_refuses_the_whole_read()
    {
        var image = Image((0x10, Encoding.ASCII.GetBytes("First made-up line.\0")), (0x40, Encoding.ASCII.GetBytes("Second.\0")), (0x80, [0x41, 0x07, 0x00]));
        var read = RetailExeText.Parse(image, [At(0x10), At(0x40)]);
        Assert.Null(read.Problem);
        Assert.Equal("First made-up line.", read.Line(At(0x10)));
        Assert.Equal("Second.", read.Line(At(0x40)));
        Assert.Null(read.Line(At(0x60)));

        Assert.Contains("not printable", RetailExeText.Parse(image, [At(0x10), At(0x80)]).Problem, StringComparison.Ordinal);
        Assert.Contains("empty", RetailExeText.Parse(image, [At(0x100)]).Problem, StringComparison.Ordinal);
        Assert.Contains("outside the image", RetailExeText.Parse(image, [At(0x1000)]).Problem, StringComparison.Ordinal);
        Assert.Contains("not a PE image", RetailExeText.Parse(new byte[16], [At(0x10)]).Problem, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void The_users_exe_gives_the_two_mouse_turning_lines()
    {
        var exe = Path.Combine(fixture.Dats.Directory, RetailMapNotes.ExeFileName);
        var read = RetailExeText.Read(exe, [RetailExeText.MouseTurningZoomInLine, RetailExeText.MouseTurningZoomOutLine]);
        if (!File.Exists(exe))
        {
            Assert.Contains("no acclient.exe", read.Problem, StringComparison.Ordinal);
            return;
        }

        Assert.Null(read.Problem);
        var zoomIn = read.Line(RetailExeText.MouseTurningZoomInLine);
        var zoomOut = read.Line(RetailExeText.MouseTurningZoomOutLine);
        Assert.False(string.IsNullOrEmpty(zoomIn));
        Assert.False(string.IsNullOrEmpty(zoomOut));
        Assert.NotEqual(zoomIn, zoomOut);
    }

    [RequiresLocalDatsFact]
    public void The_users_exe_gives_the_config_tab_s_six_lines_with_two_fields_on_the_three_slider_lines()
    {
        var exe = Path.Combine(fixture.Dats.Directory, RetailMapNotes.ExeFileName);
        if (!File.Exists(exe))
        {
            return; // no exe beside the dats: the read's own refusal is the test above
        }

        var read = RetailExeText.Read(exe, RetailExeText.AllLines);
        Assert.Null(read.Problem);
        uint[] sliders = [RetailExeText.ConfigStiffnessLine, RetailExeText.ConfigAdjustmentSpeedLine, RetailExeText.ConfigSensitivityLine];
        uint[] toggles = [RetailExeText.ConfigAlignToSlopeLine, RetailExeText.ConfigInvertLine, RetailExeText.ConfigMouseTurningLine];
        Assert.All(sliders, a => Assert.Equal(2, Fields(read.Line(a))));
        Assert.All(toggles, a => Assert.Equal(0, Fields(read.Line(a))));
        Assert.Equal(RetailExeText.AllLines.Count, RetailExeText.AllLines.Select(read.Line).Distinct().Count());
        Assert.Equal(0, Fields(read.Line(RetailExeText.MouseLookName))); // the mouse-look control's name: a word, no field
    }

    [RequiresLocalDatsFact]
    public void The_users_exe_gives_ten_distinct_olthoi_lines_and_ten_human_lines_with_no_fields()
    {
        // GetRandomOlthoiText (11.6096 0x00682710) and GetRandomHumanText (0x00682870) push one literal per roll; Lifestone keeps only their addresses (lengths are checked, never the text).
        var exe = Path.Combine(fixture.Dats.Directory, RetailMapNotes.ExeFileName);
        if (!File.Exists(exe))
        {
            return; // no exe beside the dats: the read's own refusal is the first test of the user's exe
        }

        var read = RetailExeText.Read(exe, [.. RetailExeText.OlthoiSpeechLines, .. RetailExeText.HumanSpeechLines]);
        Assert.Null(read.Problem);
        Assert.Equal(10, RetailExeText.OlthoiSpeechLines.Count);
        Assert.Equal(10, RetailExeText.HumanSpeechLines.Count);
        Assert.Equal(20, RetailExeText.OlthoiSpeechLines.Concat(RetailExeText.HumanSpeechLines).Select(read.Line).Distinct().Count());
        Assert.All(RetailExeText.OlthoiSpeechLines.Concat(RetailExeText.HumanSpeechLines), a => Assert.Equal(0, Fields(read.Line(a))));
        Assert.All(RetailExeText.OlthoiSpeechLines.Concat(RetailExeText.HumanSpeechLines), a => Assert.EndsWith(".", read.Line(a), StringComparison.Ordinal)); // each is a sentence after the name
    }

    [RequiresLocalDatsFact]
    public void The_users_exe_gives_endurance_s_paragraph_with_its_line_breaks()
    {
        // DoEndurance (11.6096 0x0057D3C0) pushes the paragraph at 0x0057D3DB; it is longer than a line and holds line breaks, which a paragraph keeps.
        var exe = Path.Combine(fixture.Dats.Directory, RetailMapNotes.ExeFileName);
        if (!File.Exists(exe))
        {
            return;
        }

        var read = RetailExeText.Read(exe, [RetailExeText.EnduranceHelpText]);
        Assert.Null(read.Problem);
        var text = read.Line(RetailExeText.EnduranceHelpText);
        Assert.NotNull(text);
        Assert.True(text.Length > RetailExeText.MaxLength, $"{text.Length} characters");
        Assert.Contains('\n', text);
    }

    private static int Fields(string? line)
    {
        Assert.False(string.IsNullOrEmpty(line));
        return (line.Length - line.Replace("%f", string.Empty, StringComparison.Ordinal).Length) / 2;
    }
}
