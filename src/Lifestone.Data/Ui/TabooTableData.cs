using System.Text;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

namespace Lifestone.Data.Ui;

/// <summary>One rejection type of an audience: its patterns, in the record's order.</summary>
/// <param name="RejectionType">The type key (retail maps 1, 2, 3 and 4 to the results 3, 4, 6 and 5).</param>
/// <param name="Patterns">The banned patterns (lower case; <c>*</c> matches any run).</param>
public sealed record TabooRejection(uint RejectionType, IReadOnlyList<string> Patterns);

/// <summary>
/// The TabooTable (retail <c>TabooTable</c>, DB type 0x14; reached as <c>DBObj::GetByEnum(17, 2, 0x14)</c> in <c>TabooTableAdaptor::CheckCensorsW</c>, 11.6096 0x00683A30): per audience, the banned
/// patterns by rejection type, and <see cref="CheckCensors"/>, the check the FilterLanguage option runs on each chat word (docs/retail-ui.md section 21.8). Immutable and safe from any thread.
/// </summary>
/// <remarks>
/// <para>Layout, re-expressed from <c>TabooTable::Serialize</c> (11.6096 0x006839F0) and its serializers: the file id (u32); a hash table of audiences, a byte (the bucket size's index) and a compressed
/// count (<c>SB_As32Bit_Compressed</c>: one byte below 0x80; two bytes, the first ORed with 0x80, up to 0x3FFF; else four, the first ORed with 0xC0), then per audience a u32 key and a hash table of
/// rejection types of the same form, each a u32 key and a list: a u32 count and that many strings (a compressed length, then the bytes). The dat's archive is not aligned. The reader fails loudly
/// unless the record is consumed exactly.</para>
/// <para>The check (<c>TabooTable::CheckCensors</c> 0x00683050): the text lower-cased, made a check string (<c>CreateCheckString</c> 0x00682570: type 1 keeps every character, 2 the letters, 3 all
/// but spaces) and tested against each pattern with <c>*</c> wildcards (<c>StringMatchesFilter</c> 0x00682600); the first match's type gives the result.</para>
/// </remarks>
public sealed class TabooTableData
{
    /// <summary>The enum the client resolves the table by (group 2, the DB type 0x14).</summary>
    public const uint TableEnum = 17;

    /// <summary>The enum group (<see cref="EnumGroup"/> 2).</summary>
    public const uint TableEnumGroup = 2;

    private static readonly Encoding Windows1252 = CreateWindows1252();

    private TabooTableData(uint fileId, IReadOnlyDictionary<uint, IReadOnlyList<TabooRejection>> audiences)
    {
        FileId = fileId;
        Audiences = audiences;
    }

    /// <summary>The record's DID.</summary>
    public uint FileId { get; }

    /// <summary>Each audience's rejection types, in the record's order.</summary>
    public IReadOnlyDictionary<uint, IReadOnlyList<TabooRejection>> Audiences { get; }

    /// <summary>A table from parts (tests).</summary>
    public static TabooTableData FromAudiences(IReadOnlyDictionary<uint, IReadOnlyList<TabooRejection>> audiences)
    {
        ArgumentNullException.ThrowIfNull(audiences);
        return new TabooTableData(0, audiences);
    }

    /// <summary>The table's DID from the enum map; null when the group-2 map has no entry 17 (<c>TODO(s23-taboo-table-missing)</c> for the caller).</summary>
    public static uint? Resolve(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        return dats.EnumMaps.TryResolve(new EnumGroup(TableEnumGroup), TableEnum, out var did) ? did : null;
    }

    /// <summary>Reads the table the enum map names; null when the map has no entry or the portal lacks the record.</summary>
    /// <exception cref="InvalidDataException">The record does not match the layout.</exception>
    public static TabooTableData? Load(DatSet dats)
    {
        ArgumentNullException.ThrowIfNull(dats);
        if (Resolve(dats) is not { } did || dats.TryGetPortalBytes(did) is not { } raw)
        {
            return null;
        }

        return Decode(raw, did);
    }

    /// <summary>Decodes the record (the file id first).</summary>
    /// <exception cref="InvalidDataException">The bytes do not match the layout exactly.</exception>
    public static TabooTableData Decode(byte[] raw, uint fileId)
    {
        ArgumentNullException.ThrowIfNull(raw);
        var r = new DatByteReader(raw, fileId);
        var id = r.ReadUInt32();
        if (id != fileId)
        {
            throw new InvalidDataException($"TODO(s23-taboo-table-layout): the file id is 0x{id:X8}, not 0x{fileId:X8}.");
        }

        r.ReadByte(); // the bucket size's index
        var audiences = new Dictionary<uint, IReadOnlyList<TabooRejection>>();
        var count = Compressed(r);
        for (var a = 0u; a < count; a++)
        {
            var audience = r.ReadUInt32();
            r.ReadByte();
            var types = Compressed(r);
            var rejections = new List<TabooRejection>((int)Math.Min(types, 64u));
            for (var t = 0u; t < types; t++)
            {
                var type = r.ReadUInt32();
                var patterns = r.ReadUInt32();
                if (patterns > (uint)r.Remaining)
                {
                    throw new InvalidDataException($"TODO(s23-taboo-table-layout): {patterns} patterns for type {type} of audience {audience}, more than the {r.Remaining} bytes left.");
                }

                var list = new string[patterns];
                for (var i = 0; i < patterns; i++)
                {
                    var length = Compressed(r);
                    list[i] = Windows1252.GetString(r.ReadBytes(checked((int)length)));
                }

                rejections.Add(new TabooRejection(type, list));
            }

            if (!audiences.TryAdd(audience, rejections))
            {
                throw new InvalidDataException($"TODO(s23-taboo-table-layout): the audience {audience} appears twice.");
            }
        }

        r.RequireEnd("TabooTable");
        return new TabooTableData(fileId, audiences);
    }

    /// <summary>
    /// <c>TabooTable::CheckCensors</c> (0x00683050): 0 when <paramref name="text"/> passes for <paramref name="audience"/>; 3, 4, 6 or 5 for the first matching pattern of the types 1, 2, 3 or 4 (another
    /// type's match gives 0, as retail's switch has no case for it). <paramref name="text"/> is 8-bit text (<see cref="Narrow"/>).
    /// </summary>
    public uint CheckCensors(string text, uint audience, uint checkType)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!Audiences.TryGetValue(audience, out var rejections))
        {
            return 0;
        }

        var check = CheckString(checkType, LowerAscii(text));
        foreach (var rejection in rejections)
        {
            foreach (var pattern in rejection.Patterns)
            {
                if (Matches(check, pattern))
                {
                    return rejection.RejectionType switch
                    {
                        1 => 3u,
                        2 => 4u,
                        4 => 5u,
                        3 => 6u,
                        _ => 0u,
                    };
                }
            }
        }

        return 0;
    }

    /// <summary>
    /// <c>PSUtils::narrowify</c> (11.6096 0x0040D4B0 through <c>PStringBase&lt;unsigned short&gt;::to_spstring</c>, code page 0): the wide word in the English client's ANSI code page, Windows-1252; a
    /// character it lacks becomes '?', as <c>WideCharToMultiByte</c>'s default character.
    /// </summary>
    public static string Narrow(string wide)
    {
        ArgumentNullException.ThrowIfNull(wide);
        return Windows1252.GetString(Windows1252.GetBytes(wide));
    }

    // _strlwr in the C locale: only A-Z.
    private static string LowerAscii(string text)
    {
        Span<char> buffer = text.Length <= 256 ? stackalloc char[text.Length] : new char[text.Length];
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            buffer[i] = c is >= 'A' and <= 'Z' ? (char)(c + 32) : c;
        }

        return new string(buffer);
    }

    // TabooTable::CreateCheckString (0x00682570).
    private static string CheckString(uint checkType, string text) => checkType switch
    {
        2 => string.Concat(text.Where(char.IsLetter)),
        3 => string.Concat(text.Where(static c => !char.IsWhiteSpace(c))),
        _ => text,
    };

    // TabooTable::StringMatchesFilter (0x00682600): the whole string against the pattern, anchored at both ends, '*' matching any run. After a star the scan looks for the pattern's next character from
    // where it stands; a later mismatch goes back to the last star but not in the text: the scan resumes at the mismatching character, so a run that needed a rewind does not match
    // ("*aab" against "aaab" fails, where a backtracking glob matches).
    private static bool Matches(string text, string pattern)
    {
        int s = 0, f = 0, star = -1;
        var fc = At(pattern, 0);
        var sc = At(text, 0);
        while (true)
        {
            if (fc == '*')
            {
                star = f;
                fc = At(pattern, ++f);
                while (sc != '\0' && sc != fc)
                {
                    sc = At(text, ++s);
                }

                if (sc == '\0')
                {
                    return fc == '\0';
                }

                continue;
            }

            if (fc == sc)
            {
                var mismatch = false;
                while (sc != '\0')
                {
                    fc = At(pattern, ++f);
                    sc = At(text, ++s);
                    if (fc == '*' || fc != sc)
                    {
                        mismatch = fc != '*';
                        break;
                    }
                }

                if (fc == '*')
                {
                    continue;
                }

                if (!mismatch)
                {
                    return true;
                }
            }

            if (star == -1)
            {
                return false;
            }

            f = star; // back to the last star; the text stays where it is
            fc = '*';
        }
    }

    // The character at k, or the terminator past the end (retail walks C strings).
    private static char At(string value, int k) => k < value.Length ? value[k] : '\0';

    // SB_As32Bit_Compressed: one byte below 0x80, two with the high bit, four with the two high bits.
    private static uint Compressed(DatByteReader r)
    {
        var first = r.ReadByte();
        if ((first & 0x80) == 0)
        {
            return first;
        }

        if ((first & 0x40) == 0)
        {
            return ((uint)(first & 0x7F) << 8) | r.ReadByte();
        }

        var medium = r.ReadByte();
        var low = r.ReadUInt16();
        return ((uint)(first & 0x3F) << 24) | ((uint)medium << 16) | low;
    }

    private static Encoding CreateWindows1252()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);
    }
}
