using System.Buffers.Binary;
using System.Globalization;

namespace Lifestone.Mcp.Web;

/// <summary>One piece of a fragmented MP4 stream, as a browser's Media Source takes it.</summary>
/// <param name="Bytes">The piece: for the init segment <c>ftyp</c> and <c>moov</c>; for a fragment its <c>moof</c> and <c>mdat</c>.</param>
/// <param name="Codec">For the init segment, the browser's codec string of its H.264 track (<c>avc1.4D4028</c>); null for a fragment.</param>
public sealed record Mp4Piece(byte[] Bytes, string? Codec)
{
    /// <summary>True for the init segment.</summary>
    public bool IsInit => Codec is not null;
}

/// <summary>
/// Cuts the fragmented MP4 that ffmpeg writes (<c>-movflags +frag_keyframe+empty_moov+default_base_moof</c>) into the init segment and the fragments
/// after it, whatever the sizes of the reads that feed it (docs/gear-page.md, "The live view"). With a keyframe at each fragment's start, a viewer
/// that joins at a fragment can play from it after the init segment.
/// </summary>
public sealed class Mp4FragmentReader
{
    /// <summary>The largest box accepted, so a corrupt size cannot grow the buffer without end: one fragment is two seconds of video, 2 MB at the capture's highest rate.</summary>
    public const int MaxBoxBytes = 32 * 1024 * 1024;

    private byte[] _buffer = new byte[64 * 1024];
    private int _length;
    private readonly List<byte[]> _initBoxes = [];
    private byte[]? _moof;
    private bool _initDone;

    /// <summary>Takes the next bytes of the stream and returns the pieces they complete, in order.</summary>
    /// <param name="bytes">The bytes read.</param>
    /// <exception cref="FormatException">The stream is not a fragmented MP4 of one H.264 track.</exception>
    public List<Mp4Piece> Feed(ReadOnlySpan<byte> bytes)
    {
        if (_length + bytes.Length > _buffer.Length)
        {
            Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + bytes.Length));
        }

        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;

        var pieces = new List<Mp4Piece>();
        var at = 0;
        while (TryBox(at, out var size, out var type))
        {
            var box = _buffer.AsSpan(at, size).ToArray();
            at += size;
            Take(type, box, pieces);
        }

        if (at > 0)
        {
            Buffer.BlockCopy(_buffer, at, _buffer, 0, _length - at);
            _length -= at;
        }

        return pieces;
    }

    private bool TryBox(int at, out int size, out string type)
    {
        size = 0;
        type = string.Empty;
        var have = _length - at;
        if (have < 8)
        {
            return false;
        }

        var span = _buffer.AsSpan(at, have);
        long declared = BinaryPrimitives.ReadUInt32BigEndian(span);
        var header = 8;
        if (declared == 1)
        {
            if (have < 16)
            {
                return false;
            }

            declared = (long)BinaryPrimitives.ReadUInt64BigEndian(span[8..]);
            header = 16;
        }

        if (declared == 0)
        {
            throw new FormatException("a box with no size: the stream is not a fragmented MP4");
        }

        if (declared < header || declared > MaxBoxBytes)
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"a box of {declared} bytes: the stream is not a fragmented MP4"));
        }

        type = System.Text.Encoding.Latin1.GetString(span.Slice(4, 4));
        if (have < declared)
        {
            return false;
        }

        size = (int)declared;
        return true;
    }

    private void Take(string type, byte[] box, List<Mp4Piece> pieces)
    {
        if (!_initDone)
        {
            _initBoxes.Add(box);
            if (type == "moov")
            {
                var init = _initBoxes.SelectMany(b => b).ToArray();
                pieces.Add(new Mp4Piece(init, CodecOf(box)));
                _initDone = true;
            }

            return;
        }

        if (type == "moof")
        {
            _moof = box;
        }
        else if (type == "mdat" && _moof is not null)
        {
            pieces.Add(new Mp4Piece([.. _moof, .. box], null));
            _moof = null;
        }
    }

    // The avcC box of the track's sample entry: version, profile, profile compatibility, level.
    private static string CodecOf(byte[] moov)
    {
        var at = moov.AsSpan().IndexOf("avcC"u8);
        if (at < 0 || at + 8 > moov.Length)
        {
            throw new FormatException("the init segment has no avcC box: the stream is not H.264");
        }

        return string.Create(CultureInfo.InvariantCulture, $"avc1.{moov[at + 5]:X2}{moov[at + 6]:X2}{moov[at + 7]:X2}");
    }
}
