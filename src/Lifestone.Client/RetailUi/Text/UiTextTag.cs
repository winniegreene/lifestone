using Lifestone.Data.Dat;

namespace Lifestone.Client.RetailUi.Text;

/// <summary>
/// A text tag (retail's <c>TextTag</c>, made by <c>TextTagFactory::MakeTag</c>, 11.6096 0x00478880): a run of glyphs a click can act on. Retail writes a player's name in a chat line as
/// <c>&lt;Tell:IIDString:&lt;id&gt;:&lt;name&gt;&gt;name&lt;\Tell&gt;</c>; the tag's characters draw nothing, the glyphs between carry the tag (docs/retail-ui.md section 21.2.1).
/// </summary>
/// <param name="Type">The tag's type, an enum of EnumMapper 0x18 (0x10000001 Tell).</param>
/// <param name="Format">The tag's format, an enum of the same map's base: 1 DID, 2 IID, 3 IIDEnum, 4 IIDString.</param>
/// <param name="Id">The DID or IID the tag carries.</param>
/// <param name="Text">The IIDString's string (a player's name), empty for the other formats.</param>
/// <param name="StartText">The start tag exactly as it was written. The pre-parsed text does not use it: <c>GlyphList::InqText</c> with hidden text (11.6096 0x00473920) rebuilds the tags
/// (<see cref="UiTextTagParser.BuildStartTag"/>).</param>
public sealed record UiTextTag(uint Type, uint Format, uint Id, string Text, string StartText)
{
    /// <summary>The IIDEnum format's enum (<c>TextTag_IIDEnum::m_enum</c>: a value of EnumMapper 0x18 named in the tag), 0 for the other formats.</summary>
    public uint Enum { get; init; }
}

/// <summary>
/// The parse of retail's text tags: <c>TextTagFactory::MakeTag</c> (11.6096 0x00478880) and the formats' <c>ParseStartTag</c> (<c>TextTag_IIDString</c> 0x00478D10, <c>TextTag_IIDEnum</c> 0x00479030,
/// <c>TextTag_DID</c> 0x004792D0), and
/// <c>TextTag::ParseEndTag</c> (0x00479630). The type and format names are looked up in the user's dats (EnumMapper 0x18 and its base, <see cref="EnumMapperNames.TryGetEnum"/>), never typed here.
/// </summary>
public static class UiTextTagParser
{
    /// <summary>The enum-to-name map of the tags' types and formats (<c>EnumMapper::InqEnum(0x18, ...)</c>).</summary>
    public const uint MapId = 0x18;

    /// <summary>The Tell type's enum (map 0x18's 0x10000001): the only type with a click listener (<c>gmMainChatUI::RecvNotice_TextTag_IIDStringClick</c>, 11.6096 0x004CDA80) and the tag colour.</summary>
    public const uint TellType = 0x10000001;

    /// <summary>The DID format's enum.</summary>
    public const uint FormatDid = 1;

    /// <summary>The IID format's enum.</summary>
    public const uint FormatIid = 2;

    /// <summary>The IIDEnum format's enum.</summary>
    public const uint FormatIidEnum = 3;

    /// <summary>The IIDString format's enum.</summary>
    public const uint FormatIidString = 4;

    /// <summary>
    /// <c>TextTagFactory::MakeTag</c>: <paramref name="candidate"/> (from a <c>&lt;</c> to the next <c>&gt;</c>, both included) is a start tag when it starts with <c>&lt;</c>, ends with
    /// <c>&gt;</c>, and holds a type name, a <c>:</c>, a format name, a <c>:</c> and data the format accepts; the names are compared case-blind. A candidate that is no tag draws as written,
    /// as a failed parse does in retail.
    /// </summary>
    public static bool TryMakeTag(string candidate, EnumMapperNames names, out UiTextTag? tag)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(names);
        tag = null;
        if (candidate.Length < 3 || candidate[0] != '<' || candidate[^1] != '>')
        {
            return false;
        }

        var typeEnd = candidate.IndexOf(':', 1);
        if (typeEnd <= 1 || !names.TryGetEnum(MapId, candidate[1..typeEnd], out var type))
        {
            return false;
        }

        var formatEnd = candidate.IndexOf(':', typeEnd + 1);
        if (formatEnd <= typeEnd + 1 || !names.TryGetEnum(MapId, candidate[(typeEnd + 1)..formatEnd], out var format))
        {
            return false;
        }

        var data = candidate[(formatEnd + 1)..^1];
        if (data.Length == 0)
        {
            return false;
        }

        switch (format)
        {
            case FormatDid or FormatIid:
                // TextTag_DID::ParseStartTag: the data is one unsigned 32-bit number (PSUtils::is_uint32, 11.6096 0x00478BD0, then wcstoul with base 0).
                if (!TryParseUInt32(data, out var did))
                {
                    return false;
                }

                tag = new UiTextTag(type, format, did, string.Empty, candidate);
                return true;
            case FormatIidString:
                // TextTag_IIDString::ParseStartTag: an unsigned 32-bit id (PSUtils::is_uint32 then PStringBase::to_uint32, both wcstoul with base 0), a ':', then a non-empty string (the rest).
                var idEnd = data.IndexOf(':', StringComparison.Ordinal);
                if (idEnd <= 0 || !TryParseUInt32(data[..idEnd], out var iid) || idEnd + 1 >= data.Length)
                {
                    return false;
                }

                tag = new UiTextTag(type, format, iid, data[(idEnd + 1)..], candidate);
                return true;
            case FormatIidEnum:
                // TextTag_IIDEnum::ParseStartTag: up to the first ':' a non-empty unsigned 32-bit id (PSUtils::is_uint32), then a non-empty enum name (the rest) that EnumMapper 0x18 knows.
                var enumAt = data.IndexOf(':', StringComparison.Ordinal);
                if (enumAt <= 0 || !TryParseUInt32(data[..enumAt], out var enumIid) || enumAt + 1 >= data.Length || !names.TryGetEnum(MapId, data[(enumAt + 1)..], out var value))
                {
                    return false;
                }

                tag = new UiTextTag(type, format, enumIid, string.Empty, candidate) { Enum = value };
                return true;
            default:
                return false;
        }
    }

    /// <summary><c>TextTag::ParseEndTag</c>: <paramref name="candidate"/> is <c>&lt;\Type&gt;</c> with the open tag's type name (looked up case-blind).</summary>
    public static bool IsEndTag(string candidate, UiTextTag open, EnumMapperNames names)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(names);
        return candidate.Length > 3 && candidate[0] == '<' && candidate[1] == '\\' && candidate[^1] == '>'
            && names.TryGetEnum(MapId, candidate[2..^1], out var type) && type == open.Type;
    }

    /// <summary>
    /// The start tag retail rebuilds for <paramref name="tag"/> (<c>TextTag::BuildStartTag</c>, 11.6096 0x004793E0): <c>&lt;Type:Format:data&gt;</c> with the names from EnumMapper 0x18, the data
    /// the id as <c>0x%08X</c> (<c>TextTag_IID::BuildStartTagData</c>) and, for an IIDString, a <c>:</c> and the string (<c>TextTag_IIDString::BuildStartTagData</c>, 0x00478CE0), for an IIDEnum a
    /// <c>:</c> and the enum's name (<c>TextTag_IIDEnum::BuildStartTagData</c>, 0x00478F90). Empty when a name is not in the map.
    /// </summary>
    public static string BuildStartTag(UiTextTag tag, EnumMapperNames names)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(names);
        if (!names.TryGetString(MapId, tag.Type, out var type) || !names.TryGetString(MapId, tag.Format, out var format))
        {
            return string.Empty;
        }

        string data;
        switch (tag.Format)
        {
            case FormatIidString:
                data = $"0x{tag.Id:X8}:{tag.Text}";
                break;
            case FormatIidEnum:
                if (tag.Enum == 0 || !names.TryGetString(MapId, tag.Enum, out var value))
                {
                    return string.Empty; // BuildStartTagData fails with no enum or no name for it
                }

                data = $"0x{tag.Id:X8}:{value}";
                break;
            default:
                data = $"0x{tag.Id:X8}";
                break;
        }

        return "<" + type + ":" + format + ":" + data + ">";
    }

    /// <summary>The end tag retail rebuilds for <paramref name="tag"/> (<c>TextTag::BuildEndTag</c>, 11.6096 0x00479590): <c>&lt;\</c>, the type's name, <c>&gt;</c>; empty when the name is not in the map.</summary>
    public static string BuildEndTag(UiTextTag tag, EnumMapperNames names)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentNullException.ThrowIfNull(names);
        return names.TryGetString(MapId, tag.Type, out var name) ? "<\\" + name + ">" : string.Empty;
    }

    // PSUtils::is_uint32 (11.6096 0x00478BD0): wcstoul with base 0 must read the whole text without overflow. Leading white space and one sign are taken, a minus negating the value as the
    // C library does; then 0x and hex digits, a leading 0 and octal digits, or decimal digits. At least one digit; nothing may follow.
    private static bool TryParseUInt32(string text, out uint value)
    {
        value = 0;
        var i = 0;
        while (i < text.Length && char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        var negative = false;
        if (i < text.Length && text[i] is '+' or '-')
        {
            negative = text[i] == '-';
            i++;
        }

        var radix = 10u;
        if (i + 2 < text.Length && text[i] == '0' && text[i + 1] is 'x' or 'X' && Uri.IsHexDigit(text[i + 2]))
        {
            radix = 16;
            i += 2;
        }
        else if (i < text.Length && text[i] == '0')
        {
            radix = 8;
        }

        var digits = 0;
        ulong total = 0;
        for (; i < text.Length; i++)
        {
            var d = DigitValue(text[i]);
            if (d < 0 || d >= radix)
            {
                return false; // the end pointer stops short of the text's end
            }

            total = (total * radix) + (uint)d;
            if (total > uint.MaxValue)
            {
                return false; // ERANGE
            }

            digits++;
        }

        if (digits == 0)
        {
            return false;
        }

        value = negative ? unchecked((uint)-(long)total) : (uint)total;
        return true;
    }

    private static int DigitValue(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'z' => c - 'a' + 10,
        >= 'A' and <= 'Z' => c - 'A' + 10,
        _ => -1,
    };
}
