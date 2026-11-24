using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Lifestone.Data.Ui;

/// <summary>How a value sits in the executable.</summary>
public enum ExeValueKind
{
    /// <summary>The operand of a <c>push imm8</c> (opcode 0x6A), sign-extended to 32 bits as the processor pushes it.</summary>
    PushImm8,

    /// <summary>The operand of a <c>push imm32</c> (opcode 0x68).</summary>
    PushImm32,

    /// <summary>A 32-bit word of initialised data.</summary>
    Data32,
}

/// <summary>Where one value is: its virtual address in the pinned 11.6096 build and how it is stored.</summary>
/// <param name="Address">The value's own address (a push's operand, one byte after the opcode).</param>
/// <param name="Kind">How it is stored.</param>
public readonly record struct ExeValueSite(uint Address, ExeValueKind Kind);

/// <summary>
/// Numbers the retail client keeps in <c>acclient.exe</c> rather than the dats, read from the user's own exe (the method of <see cref="RetailExeText"/>: read-only, only the pinned 11.6096 build, virtual
/// addresses mapped through the PE section table). Lifestone's tables hold the 11.4186 decompile's values; the tests read these to prove the 11.6096 build agrees (docs/retail-ui.md section 21.8.1).
/// </summary>
public sealed class RetailExeValues
{
    private readonly Dictionary<uint, uint> _values;

    private RetailExeValues(Dictionary<uint, uint> values, string? problem)
    {
        _values = values;
        Problem = problem;
    }

    /// <summary>Why nothing was read, or null.</summary>
    public string? Problem { get; }

    /// <summary>A read that found nothing, for <paramref name="problem"/>.</summary>
    public static RetailExeValues Missing(string problem) => new([], problem);

    /// <summary>The 32-bit value at <paramref name="address"/> (a <see cref="ExeValueKind.PushImm8"/> sign-extended), or null when it was not read.</summary>
    public uint? Value(uint address) => _values.TryGetValue(address, out var value) ? value : null;

    /// <summary>The value at <paramref name="address"/> as a float's bit pattern, or null.</summary>
    public float? Float(uint address) => Value(address) is { } bits ? BitConverter.UInt32BitsToSingle(bits) : null;

    /// <summary>Reads <paramref name="sites"/> from the exe at <paramref name="exePath"/> (read-only; the hash is checked first). Any bad site refuses the whole read.</summary>
    public static RetailExeValues Read(string exePath, IReadOnlyList<ExeValueSite> sites)
    {
        ArgumentNullException.ThrowIfNull(exePath);
        ArgumentNullException.ThrowIfNull(sites);
        if (!File.Exists(exePath))
        {
            return Missing($"no {RetailMapNotes.ExeFileName} at {exePath}");
        }

        byte[] image;
        try
        {
            image = File.ReadAllBytes(exePath);
        }
        catch (IOException e)
        {
            return Missing($"{RetailMapNotes.ExeFileName} could not be read: {e.Message}");
        }
        catch (UnauthorizedAccessException e)
        {
            return Missing($"{RetailMapNotes.ExeFileName} could not be read: {e.Message}");
        }

        var hash = Convert.ToHexStringLower(SHA256.HashData(image));
        return hash == RetailMapNotes.PinnedSha256
            ? Parse(image, sites)
            : Missing($"{RetailMapNotes.ExeFileName} is not the 11.6096 build the values' addresses are for (SHA-256 {hash})");
    }

    /// <summary>Reads each site of a PE <paramref name="image"/> (no hash check). A push site whose byte before is not its opcode refuses the read.</summary>
    public static RetailExeValues Parse(ReadOnlySpan<byte> image, IReadOnlyList<ExeValueSite> sites)
    {
        ArgumentNullException.ThrowIfNull(sites);
        if (!RetailMapNotes.PeSections.TryRead(image, out var sections, out var problem))
        {
            return Missing(problem);
        }

        var values = new Dictionary<uint, uint>();
        foreach (var site in sites)
        {
            var (length, opcode) = site.Kind switch
            {
                ExeValueKind.PushImm8 => (1, (byte?)0x6A),
                ExeValueKind.PushImm32 => (4, (byte?)0x68),
                _ => (4, (byte?)null),
            };

            if (!sections.TryOffset(site.Address, length, out var offset) || (opcode is not null && offset == 0))
            {
                return Missing($"the value at 0x{site.Address:X8} is outside the image");
            }

            if (opcode is { } op && image[offset - 1] != op)
            {
                return Missing($"the value at 0x{site.Address:X8} is not the operand of a push (0x{op:X2})");
            }

            values[site.Address] = site.Kind == ExeValueKind.PushImm8
                ? (uint)(sbyte)image[offset]
                : BinaryPrimitives.ReadUInt32LittleEndian(image[offset..]);
        }

        return new RetailExeValues(values, null);
    }
}
