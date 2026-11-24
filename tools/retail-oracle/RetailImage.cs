using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Lifestone.RetailOracle;

/// <summary>
/// The user's retail client mapped into this process's memory as code to call, never run: its sections copied to a fresh allocation, its base relocations
/// applied, its imports bound through <see cref="ImportPolicy"/>. The entry point, the C runtime's start-up and the static initialisers are never called
/// (a caller runs a named initialiser itself when a function needs its globals). Lifestone's own loader, written from the PE format (Microsoft's "PE Format"
/// specification), not from any loader's source.
/// </summary>
internal sealed unsafe class RetailImage
{
    /// <summary>The retail client this tool is written against: 11.6096, 4,841,472 bytes (docs/research/retail-addresses-m2.md section 1).</summary>
    public const string PinnedSha256 = "bca95bbebed4b9ed1ff09d0da83144e2fc4208f63ad7ada5cb47c3ca207ccba9";

    /// <summary>The image base the client was linked at; its symbol addresses are given against it.</summary>
    public const uint LinkedBase = 0x00400000;

    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint PageExecuteReadWrite = 0x40;

    private RetailImage(nint baseAddress, uint size, ImportPolicy imports)
    {
        Base = baseAddress;
        Size = size;
        Imports = imports;
    }

    /// <summary>Where the image is mapped.</summary>
    public nint Base { get; }

    /// <summary>Its size in memory (SizeOfImage).</summary>
    public uint Size { get; }

    /// <summary>How its imports were bound.</summary>
    public ImportPolicy Imports { get; }

    /// <summary>The address in this process of a linked address of the client (a symbol table's 11.6096 address).</summary>
    /// <param name="linked">The address against <see cref="LinkedBase"/>.</param>
    public nint At(uint linked)
    {
        if (linked < LinkedBase || linked >= LinkedBase + Size)
        {
            throw new ArgumentOutOfRangeException(nameof(linked), $"0x{linked:X8} is outside the image (0x{LinkedBase:X8} + 0x{Size:X})");
        }

        return Base + (nint)(linked - LinkedBase);
    }

    /// <summary>Maps <paramref name="path"/> after checking it is the pinned client.</summary>
    /// <param name="path">The user's acclient.exe.</param>
    /// <param name="imports">The import policy.</param>
    /// <param name="log">Where the mapping is reported.</param>
    public static RetailImage Map(string path, ImportPolicy imports, TextWriter log)
    {
        var bytes = File.ReadAllBytes(path);
        var sha = Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (sha != PinnedSha256)
        {
            throw new InvalidDataException($"{path} is not the pinned retail client 11.6096 (SHA-256 {sha}, expected {PinnedSha256})");
        }

        var pe = (int)U32(bytes, 0x3C);
        if (U32(bytes, pe) != 0x00004550 || U16(bytes, pe + 4) != 0x014C)
        {
            throw new InvalidDataException("not a 32-bit x86 PE image");
        }

        var sections = U16(bytes, pe + 6);
        var optionalSize = U16(bytes, pe + 20);
        var opt = pe + 24;
        if (U16(bytes, opt) != 0x010B)
        {
            throw new InvalidDataException("not a PE32 optional header");
        }

        var linkedBase = U32(bytes, opt + 28);
        var sizeOfImage = U32(bytes, opt + 56);
        var sizeOfHeaders = U32(bytes, opt + 60);
        var importDir = U32(bytes, opt + 96 + (8 * 1));
        var relocDir = U32(bytes, opt + 96 + (8 * 5));
        var relocSize = U32(bytes, opt + 96 + (8 * 5) + 4);
        if (linkedBase != LinkedBase)
        {
            throw new InvalidDataException($"linked at 0x{linkedBase:X8}, not 0x{LinkedBase:X8}");
        }

        // The linked base when it is free (the symbol addresses then read as they are), else anywhere: the image carries its relocations.
        var mapped = VirtualAlloc((nint)LinkedBase, sizeOfImage, MemReserve | MemCommit, PageExecuteReadWrite);
        if (mapped == 0)
        {
            mapped = VirtualAlloc(0, sizeOfImage, MemReserve | MemCommit, PageExecuteReadWrite);
        }

        if (mapped == 0)
        {
            throw new InvalidOperationException($"VirtualAlloc of 0x{sizeOfImage:X} bytes failed ({Marshal.GetLastPInvokeError()})");
        }

        var image = new Span<byte>((void*)mapped, (int)sizeOfImage);
        bytes.AsSpan(0, (int)sizeOfHeaders).CopyTo(image);
        var table = opt + optionalSize;
        for (var i = 0; i < sections; i++)
        {
            var s = table + (40 * i);
            var virtualSize = U32(bytes, s + 8);
            var va = U32(bytes, s + 12);
            var rawSize = U32(bytes, s + 16);
            var rawPtr = U32(bytes, s + 20);
            var copy = (int)Math.Min(rawSize, virtualSize == 0 ? rawSize : virtualSize);
            bytes.AsSpan((int)rawPtr, copy).CopyTo(image[(int)va..]);
        }

        var delta = (uint)mapped - LinkedBase;
        var relocated = 0;
        if (delta != 0)
        {
            relocated = Relocate(image, relocDir, relocSize, delta);
        }

        var result = new RetailImage(mapped, sizeOfImage, imports);
        var bound = imports.Bind(image, importDir);
        log.WriteLine($"mapped acclient.exe 11.6096 at 0x{mapped:X8} (linked 0x{LinkedBase:X8}, {relocated} relocations), 0x{sizeOfImage:X} bytes; imports: {bound.Real} real, {bound.Trapped} trapped (never callable)");
        return result;
    }

    private static int Relocate(Span<byte> image, uint dir, uint size, uint delta)
    {
        var count = 0;
        var at = (int)dir;
        var end = (int)(dir + size);
        while (at < end)
        {
            var page = BinaryPrimitives.ReadUInt32LittleEndian(image[at..]);
            var block = (int)BinaryPrimitives.ReadUInt32LittleEndian(image[(at + 4)..]);
            if (block == 0)
            {
                break;
            }

            for (var e = at + 8; e < at + block; e += 2)
            {
                var entry = BinaryPrimitives.ReadUInt16LittleEndian(image[e..]);
                var type = entry >> 12;
                if (type == 0)
                {
                    continue; // padding
                }

                if (type != 3)
                {
                    throw new InvalidDataException($"relocation type {type} is not HIGHLOW");
                }

                var target = image[(int)(page + (uint)(entry & 0xFFF))..];
                BinaryPrimitives.WriteUInt32LittleEndian(target, BinaryPrimitives.ReadUInt32LittleEndian(target) + delta);
                count++;
            }

            at += block;
        }

        return count;
    }

    private static uint U32(byte[] b, int at) => BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(at));

    private static ushort U16(byte[] b, int at) => BinaryPrimitives.ReadUInt16LittleEndian(b.AsSpan(at));

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint VirtualAlloc(nint address, nuint size, uint type, uint protect);

    /// <summary>Allocates executable memory for the trap stubs.</summary>
    /// <param name="size">The size in bytes.</param>
    internal static nint AllocateCode(int size)
    {
        var at = VirtualAlloc(0, (nuint)size, MemReserve | MemCommit, PageExecuteReadWrite);
        return at != 0 ? at : throw new InvalidOperationException("VirtualAlloc for the trap stubs failed");
    }

    /// <inheritdoc/>
    public override string ToString() => $"RetailImage 0x{Base:X8}";
}
