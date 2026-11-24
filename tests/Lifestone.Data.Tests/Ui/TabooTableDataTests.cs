using System.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Data.Tests.Ui;

/// <summary>
/// The TabooTable (<see cref="TabooTableData"/>; <c>TabooTable::Serialize</c> 11.6096 0x006839F0, <c>CheckCensors</c> 0x00683050): a synthetic record decodes and a short one is refused; the check's
/// lower-casing, check strings, wildcards and result codes; and the user's table decodes exactly through the enum map (counts only: no pattern is printed or written).
/// </summary>
public sealed class TabooTableDataTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private static byte[] Record(uint id, params (uint Audience, (uint Type, string[] Patterns)[] Types)[] audiences)
    {
        using var s = new MemoryStream();
        using var w = new BinaryWriter(s);
        w.Write(id);
        w.Write((byte)1);
        w.Write((byte)audiences.Length);
        foreach (var (audience, types) in audiences)
        {
            w.Write(audience);
            w.Write((byte)1);
            w.Write((byte)types.Length);
            foreach (var (type, patterns) in types)
            {
                w.Write(type);
                w.Write((uint)patterns.Length);
                foreach (var p in patterns)
                {
                    var bytes = Encoding.ASCII.GetBytes(p);
                    w.Write((byte)bytes.Length);
                    w.Write(bytes);
                }
            }
        }

        return s.ToArray();
    }

    private static TabooTableData Synthetic() => TabooTableData.Decode(
        Record(0x0E00001E, (1, [(1, ["*zorp*", "blat"]), (2, ["quux"])]), (2, [(3, ["grum"])])),
        0x0E00001E);

    [Fact]
    public void A_synthetic_record_decodes_and_a_short_one_is_refused()
    {
        var table = Synthetic();
        Assert.Equal(0x0E00001Eu, table.FileId);
        Assert.Equal([1u, 2u], table.Audiences.Keys.Order());
        Assert.Equal(["*zorp*", "blat"], table.Audiences[1][0].Patterns);
        Assert.Equal(2u, table.Audiences[1][1].RejectionType);

        var raw = Record(0x0E00001E, (1, [(1, ["blat"])]));
        Assert.Throws<InvalidDataException>(() => TabooTableData.Decode(raw[..^1], 0x0E00001E));
        Assert.Throws<InvalidDataException>(() => TabooTableData.Decode([.. raw, 0], 0x0E00001E));
        Assert.Throws<InvalidDataException>(() => TabooTableData.Decode(raw, 0x0E00001F));
    }

    [Fact]
    public void The_check_lower_cases_matches_wildcards_and_maps_the_rejection_type()
    {
        var table = Synthetic();
        Assert.Equal(3u, table.CheckCensors("BLAT", 1, 1)); // _strlwr, then type 1 -> 3
        Assert.Equal(3u, table.CheckCensors("xxzorpyy", 1, 1)); // '*' at both ends
        Assert.Equal(0u, table.CheckCensors("blats", 1, 1)); // the whole word must match
        Assert.Equal(4u, table.CheckCensors("quux", 1, 1)); // type 2 -> 4
        Assert.Equal(0u, table.CheckCensors("blat", 3, 1)); // no such audience
        Assert.Equal(6u, table.CheckCensors("grum", 2, 1)); // type 3 -> 6
        Assert.Equal(0u, table.CheckCensors("bl4at", 1, 1));
        Assert.Equal(3u, table.CheckCensors("bl4at", 1, 2)); // check type 2 keeps the letters only
        Assert.Equal(3u, table.CheckCensors("bl at", 1, 3)); // check type 3 drops the spaces
        Assert.Equal("caf?", TabooTableData.Narrow("cafĀ")); // a character Windows-1252 lacks
    }

    [Fact]
    public void A_star_resumes_at_the_mismatch_without_rewinding_the_text_as_retails_matcher_does()
    {
        var table = TabooTableData.Decode(Record(0x0E00001E, (1, [(1, ["*aab", "a*b*c", "ab*"])])), 0x0E00001E);
        Assert.Equal(0u, table.CheckCensors("aaab", 1, 1)); // StringMatchesFilter 0x00682600: the second 'a' is not tried again after the 'b' fails
        Assert.Equal(3u, table.CheckCensors("xaab", 1, 1));
        Assert.Equal(3u, table.CheckCensors("axxbyyc", 1, 1));
        Assert.Equal(0u, table.CheckCensors("axxbyy", 1, 1)); // anchored at the end
        Assert.Equal(3u, table.CheckCensors("ab", 1, 1)); // a trailing star matches nothing
        Assert.Equal(0u, table.CheckCensors("xab", 1, 1)); // anchored at the start
    }

    [RequiresDatsFact]
    public void The_users_table_resolves_through_the_enum_map_and_decodes_exactly_with_audience_1()
    {
        Assert.Equal(0x0E00001Eu, TabooTableData.Resolve(fixture.Dats)); // ACE's fixed TabooTable id
        var table = TabooTableData.Load(fixture.Dats);
        Assert.NotNull(table);
        Assert.True(table.Audiences.ContainsKey(1)); // AddTextToScroll checks audience 1
        Assert.All(table.Audiences[1], static r => Assert.NotEmpty(r.Patterns));
    }
}
