using Lifestone.Mcp.Web;

namespace Lifestone.Mcp.Tests;

/// <summary>The live view's fragmented MP4 reader (<see cref="Mp4FragmentReader"/>): the init segment with its codec, then each moof and mdat as one piece, however the bytes arrive.</summary>
public sealed class Mp4FragmentReaderTests
{
    private static byte[] Stream() => [.. Mp4Boxes.Init(), .. Mp4Boxes.Fragment(1), .. Mp4Boxes.Fragment(2), .. Mp4Boxes.Fragment(3)];

    private static List<Mp4Piece> Read(byte[] bytes, int slice)
    {
        var reader = new Mp4FragmentReader();
        var pieces = new List<Mp4Piece>();
        for (var at = 0; at < bytes.Length; at += slice)
        {
            pieces.AddRange(reader.Feed(bytes.AsSpan(at, Math.Min(slice, bytes.Length - at))));
        }

        return pieces;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(4096)]
    public void The_init_segment_names_the_codec_and_each_moof_and_mdat_is_one_fragment_whatever_the_size_of_the_reads(int slice)
    {
        var pieces = Read(Stream(), slice);

        Assert.Equal(4, pieces.Count);
        Assert.True(pieces[0].IsInit);
        Assert.Equal("avc1.4D4028", pieces[0].Codec);
        Assert.Equal(Mp4Boxes.Init(), pieces[0].Bytes);
        Assert.All(pieces.Skip(1), p => Assert.False(p.IsInit));
        Assert.Equal([Mp4Boxes.Fragment(1), Mp4Boxes.Fragment(2), Mp4Boxes.Fragment(3)], pieces.Skip(1).Select(p => p.Bytes));
    }

    [Fact]
    public void A_box_between_fragments_is_dropped_and_a_64_bit_size_is_read()
    {
        var stream = new List<byte>(Mp4Boxes.Init());
        stream.AddRange(Mp4Boxes.Box("free", new byte[] { 9, 9, 9 }));
        stream.AddRange(Mp4Boxes.Box("moof", new byte[] { 0, 0, 0, 5 }));
        stream.AddRange(Mp4Boxes.LargeBox("mdat", new byte[] { 5, 5, 5 }));
        stream.AddRange(Mp4Boxes.Box("mfra", new byte[] { 1, 2 }));

        var pieces = Read([.. stream], 5);

        Assert.Equal(2, pieces.Count);
        Assert.Equal([.. Mp4Boxes.Box("moof", new byte[] { 0, 0, 0, 5 }), .. Mp4Boxes.LargeBox("mdat", new byte[] { 5, 5, 5 })], pieces[1].Bytes);
    }

    [Fact]
    public void A_stream_that_is_not_one_fragmented_h264_track_is_refused_by_name()
    {
        Assert.Contains("no avcC", Assert.Throws<FormatException>(() => Read([.. Mp4Boxes.Box("ftyp", "isom"u8.ToArray()), .. Mp4Boxes.Box("moov", "trak"u8.ToArray())], 64)).Message, StringComparison.Ordinal);
        Assert.Contains("no size", Assert.Throws<FormatException>(() => Read([0, 0, 0, 0, (byte)'f', (byte)'t', (byte)'y', (byte)'p'], 8)).Message, StringComparison.Ordinal);
        Assert.Contains("4 bytes", Assert.Throws<FormatException>(() => Read([0, 0, 0, 4, (byte)'f', (byte)'t', (byte)'y', (byte)'p'], 8)).Message, StringComparison.Ordinal);
        var huge = new byte[] { 0x7F, 0xFF, 0xFF, 0xFF, (byte)'m', (byte)'d', (byte)'a', (byte)'t' };
        Assert.Contains("bytes", Assert.Throws<FormatException>(() => Read(huge, 8)).Message, StringComparison.Ordinal);
    }
}
