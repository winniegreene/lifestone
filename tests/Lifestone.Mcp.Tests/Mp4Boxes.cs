using System.Buffers.Binary;

namespace Lifestone.Mcp.Tests;

/// <summary>Hand-built fragmented MP4 boxes for the live view's tests: no video, only the box structure the reader cuts.</summary>
internal static class Mp4Boxes
{
    public static byte[] Box(string type, params byte[][] payload)
    {
        var body = payload.SelectMany(p => p).ToArray();
        var box = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        body.CopyTo(box, 8);
        return box;
    }

    /// <summary>A box whose size is the 64-bit form.</summary>
    public static byte[] LargeBox(string type, byte[] body)
    {
        var box = new byte[16 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(box, 1);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        BinaryPrimitives.WriteUInt64BigEndian(box.AsSpan(8), (ulong)box.Length);
        body.CopyTo(box, 16);
        return box;
    }

    /// <summary>ftyp and a moov whose track names H.264 Main, level 4.0: <c>avc1.4D4028</c>.</summary>
    public static byte[] Init(byte profile = 0x4D, byte compatibility = 0x40, byte level = 0x28) =>
        [.. Box("ftyp", "isom"u8.ToArray(), new byte[] { 0, 0, 2, 0 }), .. Box("moov", "trak"u8.ToArray(), "avcC"u8.ToArray(), new byte[] { 1, profile, compatibility, level, 0xFF, 0xE1 })];

    /// <summary>One fragment: moof and mdat, the mdat carrying <paramref name="marker"/> so a test can tell fragments apart.</summary>
    public static byte[] Fragment(byte marker) => [.. Box("moof", new byte[] { 0, 0, 0, marker }), .. Box("mdat", new byte[] { marker, marker, marker })];
}
