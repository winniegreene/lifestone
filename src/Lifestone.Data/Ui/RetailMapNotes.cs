using System.Security.Cryptography;
using System.Text;

namespace Lifestone.Data.Ui;

/// <summary>One town note of the map page: a box on the map, in the map button's pixels, whose tooltip is the town's name (<c>gmMapUI::LocationRolloverInfo</c>).</summary>
/// <param name="X">The box's left edge, in the map button's pixels.</param>
/// <param name="Y">The box's top edge.</param>
/// <param name="Width">The box's width.</param>
/// <param name="Height">The box's height.</param>
/// <param name="Name">The tooltip text (the place's name).</param>
public readonly record struct MapNote(int X, int Y, int Width, int Height, string Name);

/// <summary>
/// The map page's town notes, read from the user's own <c>acclient.exe</c> (docs/retail-ui.md section 23.15). <c>gmMapUI::PostInit</c> (11.6096 0x004A1FA0) makes one note on the map for each row of a static
/// table in the exe (53 rows of four 32-bit integers, the box, and a pointer to the wide-character name), so the rows are not in the dats. Lifestone keeps no copy of them: like the dats they are read at
/// run time from the user's files, and only from the pinned 11.6096 build, so the table's address is known.
/// </summary>
/// <remarks>
/// <para><b>The read.</b> The file is opened for reading only and never run (the method of D4 and D55, docs/research/retail-addresses-m2.md section 1). Its SHA-256 must equal <see cref="PinnedSha256"/>;
/// otherwise nothing is read and <see cref="Problem"/> says why. Virtual addresses are mapped to file offsets through the PE section table. The table is at <see cref="TableAddress"/> (located in the 11.6096
/// build by its first row and the first name's string; it matches the 11.4186 decompile's <c>s_rgLocations</c> row for row, docs/research/retail-addresses-m2.md section 1.10).</para>
/// <para><b>Checks.</b> A row whose name pointer is outside the image, whose name is empty or does not end within <see cref="MaxNameLength"/> characters, or whose box is not inside the map is a problem:
/// the whole read is refused rather than shown in part.</para>
/// </remarks>
public sealed class RetailMapNotes
{
    /// <summary>The exe's file name, beside the dats in a retail install and in Lifestone's <c>client</c> folder.</summary>
    public const string ExeFileName = "acclient.exe";

    /// <summary>The SHA-256 of the 11.6096 <c>acclient.exe</c> the addresses are for (docs/research/retail-addresses-m2.md section 1).</summary>
    public const string PinnedSha256 = "bca95bbebed4b9ed1ff09d0da83144e2fc4208f63ad7ada5cb47c3ca207ccba9";

    /// <summary>The table's virtual address in the 11.6096 build.</summary>
    public const uint TableAddress = 0x007AB490;

    /// <summary>The number of rows <c>gmMapUI::PostInit</c> walks.</summary>
    public const int RowCount = 53;

    /// <summary>The bytes of one row: X, Y, width and height (32-bit each), then the name's address.</summary>
    public const int RowBytes = 20;

    /// <summary>The longest name accepted (the longest in the table is far shorter).</summary>
    public const int MaxNameLength = 64;

    /// <summary>The largest coordinate or size accepted (the map button is 257 by 267).</summary>
    public const int MaxCoordinate = 1024;

    private RetailMapNotes(IReadOnlyList<MapNote> notes, string? problem)
    {
        Notes = notes;
        Problem = problem;
    }

    /// <summary>The notes in the table's order (empty when <see cref="Problem"/> is set).</summary>
    public IReadOnlyList<MapNote> Notes { get; }

    /// <summary>Why no notes were read, or null.</summary>
    public string? Problem { get; }

    /// <summary>A read that found nothing, for <paramref name="problem"/>.</summary>
    public static RetailMapNotes Missing(string problem) => new([], problem);

    /// <summary>A read that found <paramref name="notes"/> (tests give made-up rows; the client reads the real ones with <see cref="Read"/>).</summary>
    public static RetailMapNotes From(IReadOnlyList<MapNote> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        return new RetailMapNotes([.. notes], null);
    }

    /// <summary>Reads the notes from the exe at <paramref name="exePath"/> (read-only; the hash is checked first).</summary>
    public static RetailMapNotes Read(string exePath)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        if (!File.Exists(exePath))
        {
            return Missing($"no {ExeFileName} at {exePath}");
        }

        byte[] image;
        try
        {
            using var stream = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            image = new byte[stream.Length];
            stream.ReadExactly(image);
        }
        catch (IOException e)
        {
            return Missing($"{ExeFileName} could not be read: {e.Message}");
        }
        catch (UnauthorizedAccessException e)
        {
            return Missing($"{ExeFileName} could not be read: {e.Message}");
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(image));
        return hash == PinnedSha256
            ? Parse(image, TableAddress)
            : Missing($"{ExeFileName} is not the 11.6096 build the table's address is for (SHA-256 {hash})");
    }

    /// <summary>Parses <see cref="RowCount"/> rows at <paramref name="tableAddress"/> of a PE <paramref name="image"/> (no hash check: <see cref="Read"/> makes it; tests give a small image).</summary>
    public static RetailMapNotes Parse(ReadOnlySpan<byte> image, uint tableAddress)
    {
        if (!PeSections.TryRead(image, out var sections, out var problem))
        {
            return Missing(problem);
        }

        var notes = new MapNote[RowCount];
        for (var i = 0; i < RowCount; i++)
        {
            var address = tableAddress + (uint)(i * RowBytes);
            if (!sections.TryOffset(address, RowBytes, out var row))
            {
                return Missing($"row {i} at 0x{address:X8} is outside the image");
            }

            var x = ReadInt(image, row);
            var y = ReadInt(image, row + 4);
            var width = ReadInt(image, row + 8);
            var height = ReadInt(image, row + 12);
            var nameAddress = (uint)ReadInt(image, row + 16);
            if (x is < 0 or > MaxCoordinate || y is < 0 or > MaxCoordinate || width is <= 0 or > MaxCoordinate || height is <= 0 or > MaxCoordinate)
            {
                return Missing($"row {i} has a box that is not on the map ({x},{y} {width}x{height})");
            }

            if (!TryReadWideString(image, sections, nameAddress, out var name))
            {
                return Missing($"row {i}'s name at 0x{nameAddress:X8} is not a short wide string in the image");
            }

            notes[i] = new MapNote(x, y, width, height, name);
        }

        return new RetailMapNotes(notes, null);
    }

    private static int ReadInt(ReadOnlySpan<byte> image, int offset) => System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(image[offset..]);

    private static bool TryReadWideString(ReadOnlySpan<byte> image, PeSections sections, uint address, out string text)
    {
        text = string.Empty;
        if (!sections.TryOffset(address, 2, out var start))
        {
            return false;
        }

        var builder = new StringBuilder();
        for (var offset = start; offset + 1 < image.Length; offset += 2)
        {
            var c = (char)System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(image[offset..]);
            if (c == '\0')
            {
                text = builder.ToString();
                return text.Length > 0;
            }

            if (builder.Length == MaxNameLength || char.IsControl(c))
            {
                return false;
            }

            builder.Append(c);
        }

        return false;
    }

    /// <summary>The section table of a 32-bit PE image: virtual address to file offset.</summary>
    internal sealed class PeSections
    {
        private readonly (uint Va, uint Size, uint Raw)[] _sections;

        private PeSections((uint, uint, uint)[] sections) => _sections = sections;

        public static bool TryRead(ReadOnlySpan<byte> image, out PeSections sections, out string problem)
        {
            sections = new PeSections([]);
            problem = string.Empty;
            if (image.Length < 0x40 || image[0] != (byte)'M' || image[1] != (byte)'Z')
            {
                problem = "not a PE image (no MZ header)";
                return false;
            }

            var pe = ReadInt(image, 0x3C);
            if (pe < 0 || pe + 24 > image.Length || ReadInt(image, pe) != 0x00004550)
            {
                problem = "not a PE image (no PE header)";
                return false;
            }

            var count = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(image[(pe + 6)..]);
            var optionalSize = System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(image[(pe + 20)..]);
            var optional = pe + 24;
            if (optional + 32 > image.Length || System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(image[optional..]) != 0x010B)
            {
                problem = "not a 32-bit PE image";
                return false;
            }

            var imageBase = (uint)ReadInt(image, optional + 28);
            var table = optional + optionalSize;
            if (table + (40 * count) > image.Length)
            {
                problem = "the PE section table is cut short";
                return false;
            }

            var list = new (uint, uint, uint)[count];
            for (var i = 0; i < count; i++)
            {
                var header = table + (40 * i);
                list[i] = (imageBase + (uint)ReadInt(image, header + 12), (uint)ReadInt(image, header + 16), (uint)ReadInt(image, header + 20));
            }

            sections = new PeSections(list);
            return true;
        }

        /// <summary>The file offset of <paramref name="length"/> bytes at <paramref name="va"/>, when they lie in one section's raw data.</summary>
        public bool TryOffset(uint va, int length, out int offset)
        {
            foreach (var (start, size, raw) in _sections)
            {
                if (va >= start && (ulong)va + (ulong)length <= (ulong)start + size)
                {
                    offset = (int)(raw + (va - start));
                    return true;
                }
            }

            offset = 0;
            return false;
        }
    }
}
