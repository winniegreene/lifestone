using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;

namespace Lifestone.ServerTools;

/// <summary>The kind of one property row of an item (ACE's property tables, and the item's spell book).</summary>
public enum ItemRowKind
{
    /// <summary>PropertyInt (a 32-bit signed number).</summary>
    Int,

    /// <summary>PropertyInt64.</summary>
    Int64,

    /// <summary>PropertyFloat (a double).</summary>
    Float,

    /// <summary>PropertyBool.</summary>
    Bool,

    /// <summary>PropertyString.</summary>
    String,

    /// <summary>PropertyDataId (an unsigned 32-bit id of a dat file).</summary>
    Did,

    /// <summary>PropertyInstanceId (an unsigned 32-bit guid).</summary>
    Iid,

    /// <summary>One entry of the item's spell book: <see cref="ItemRow.Id"/> is the spell id, <see cref="ItemRow.Real"/> its probability.</summary>
    Spell,
}

/// <summary>One property row of a built item: a kind, the property's id, and the value in the field its kind uses.</summary>
/// <param name="Kind">The table the row belongs to.</param>
/// <param name="Id">The property id (ACE's enum value) or the spell id.</param>
/// <param name="Whole">The value of an Int, Int64, Bool (0 or 1), Did or Iid row.</param>
/// <param name="Real">The value of a Float row, or a Spell row's probability.</param>
/// <param name="Text">The value of a String row.</param>
public readonly record struct ItemRow(ItemRowKind Kind, ushort Id, long Whole = 0, double Real = 0, string? Text = null);

/// <summary>
/// The grammar <c>item build</c> carries an item's property rows in: one word with no space and no double quote, entries separated by <c>;</c>, each <c>&lt;kind&gt;&lt;id&gt;=&lt;value&gt;</c> with the kind one of
/// <c>i</c> int, <c>j</c> int64, <c>f</c> float, <c>b</c> bool (0 or 1), <c>s</c> string (UTF-8 percent-encoded: every byte but A-Z a-z 0-9 - . _ ~ is <c>%XX</c>), <c>d</c> data id, <c>o</c> instance id, <c>p</c> spell (the id
/// and its probability). Example: <c>i5=150;i19=4000;f13=1.5;s1=Atlan%20Wand;p658=2</c>. The mod parses it and the client formats it, both here, so the two cannot disagree (docs/character-file.md, "The wire").
/// </summary>
public static class ItemRowsWire
{
    /// <summary>The most rows one item build carries: a loot item has under a hundred.</summary>
    public const int MaxRows = 512;

    /// <summary>The longest rows word, in characters: a rolled item's rows are a few thousand, and a long inscription is percent-encoded to three times its size.</summary>
    public const int MaxLength = 24_000;

    /// <summary>The longest text value, in characters (an inscription is under 300; a description under 1000).</summary>
    public const int MaxText = 2_048;

    /// <summary>The kind letters, by kind.</summary>
    public static char LetterOf(ItemRowKind kind) => kind switch
    {
        ItemRowKind.Int => 'i',
        ItemRowKind.Int64 => 'j',
        ItemRowKind.Float => 'f',
        ItemRowKind.Bool => 'b',
        ItemRowKind.String => 's',
        ItemRowKind.Did => 'd',
        ItemRowKind.Iid => 'o',
        _ => 'p',
    };

    /// <summary>The kind a letter names, or false.</summary>
    public static bool TryKindOf(char letter, out ItemRowKind kind)
    {
        (var found, kind) = letter switch
        {
            'i' => (true, ItemRowKind.Int),
            'j' => (true, ItemRowKind.Int64),
            'f' => (true, ItemRowKind.Float),
            'b' => (true, ItemRowKind.Bool),
            's' => (true, ItemRowKind.String),
            'd' => (true, ItemRowKind.Did),
            'o' => (true, ItemRowKind.Iid),
            'p' => (true, ItemRowKind.Spell),
            _ => (false, ItemRowKind.Int),
        };
        return found;
    }

    /// <summary>The word for <paramref name="rows"/>. Throws <see cref="ArgumentException"/> for rows the mod would refuse as a bad word: none, too many, a repeat, a non-finite float, a text over <see cref="MaxText"/>, a result over <see cref="MaxLength"/>.</summary>
    public static string Format(IReadOnlyList<ItemRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0 || rows.Count > MaxRows)
        {
            throw new ArgumentException($"an item build carries 1 to {MaxRows} rows, not {rows.Count}", nameof(rows));
        }

        var c = CultureInfo.InvariantCulture;
        var seen = new HashSet<(ItemRowKind, ushort)>();
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            if (!seen.Add((row.Kind, row.Id)))
            {
                throw new ArgumentException($"the row {LetterOf(row.Kind)}{row.Id} is given twice", nameof(rows));
            }

            if (text.Length > 0)
            {
                text.Append(';');
            }

            text.Append(LetterOf(row.Kind)).Append(row.Id.ToString(c)).Append('=');
            switch (row.Kind)
            {
                case ItemRowKind.Int:
                    text.Append(row.Whole is >= int.MinValue and <= int.MaxValue ? row.Whole.ToString(c) : throw new ArgumentException($"the int row i{row.Id} is {row.Whole}, outside an int", nameof(rows)));
                    break;
                case ItemRowKind.Int64:
                    text.Append(row.Whole.ToString(c));
                    break;
                case ItemRowKind.Bool:
                    text.Append(row.Whole == 0 ? '0' : row.Whole == 1 ? '1' : throw new ArgumentException($"the bool row b{row.Id} is {row.Whole}, not 0 or 1", nameof(rows)));
                    break;
                case ItemRowKind.Did or ItemRowKind.Iid:
                    text.Append(row.Whole is >= 0 and <= uint.MaxValue ? row.Whole.ToString(c) : throw new ArgumentException($"the id row {LetterOf(row.Kind)}{row.Id} is {row.Whole}, outside 0 to {uint.MaxValue}", nameof(rows)));
                    break;
                case ItemRowKind.Float or ItemRowKind.Spell:
                    text.Append(double.IsFinite(row.Real) ? row.Real.ToString("R", c) : throw new ArgumentException($"the row {LetterOf(row.Kind)}{row.Id} is not a finite number", nameof(rows)));
                    break;
                default:
                    var value = row.Text ?? string.Empty;
                    if (value.Length > MaxText)
                    {
                        throw new ArgumentException($"the text row s{row.Id} is {value.Length} characters; the most is {MaxText}", nameof(rows));
                    }

                    Encode(text, value);
                    break;
            }
        }

        return text.Length > MaxLength ? throw new ArgumentException($"the rows are {text.Length} characters; the most is {MaxLength}", nameof(rows)) : text.ToString();
    }

    /// <summary>Parses a rows word. False with <paramref name="problem"/> naming the first entry that is wrong.</summary>
    public static bool TryParse(string word, [NotNullWhen(true)] out IReadOnlyList<ItemRow>? rows, [NotNullWhen(false)] out string? problem)
    {
        rows = null;
        if (string.IsNullOrEmpty(word) || word.Length > MaxLength)
        {
            problem = $"the rows word is empty or over {MaxLength} characters";
            return false;
        }

        var c = CultureInfo.InvariantCulture;
        var parsed = new List<ItemRow>();
        var seen = new HashSet<(ItemRowKind, ushort)>();
        foreach (var entry in word.Split(';'))
        {
            var eq = entry.IndexOf('=', StringComparison.Ordinal);
            if (eq < 2 || !TryKindOf(entry[0], out var kind) || !ushort.TryParse(entry.AsSpan(1, eq - 1), NumberStyles.None, c, out var id))
            {
                problem = $"'{Shown(entry)}' is not <kind letter><id>=<value> (kinds i j f b s d o p)";
                return false;
            }

            var value = entry[(eq + 1)..];
            if (!seen.Add((kind, id)))
            {
                problem = $"the row {entry[0]}{id} is given twice";
                return false;
            }

            ItemRow? row = kind switch
            {
                ItemRowKind.Int => int.TryParse(value, NumberStyles.AllowLeadingSign, c, out var i) ? new ItemRow(kind, id, i) : null,
                ItemRowKind.Int64 => long.TryParse(value, NumberStyles.AllowLeadingSign, c, out var l) ? new ItemRow(kind, id, l) : null,
                ItemRowKind.Bool => value is "0" or "1" ? new ItemRow(kind, id, value == "1" ? 1 : 0) : null,
                ItemRowKind.Did or ItemRowKind.Iid => uint.TryParse(value, NumberStyles.None, c, out var u) ? new ItemRow(kind, id, u) : null,
                ItemRowKind.Float or ItemRowKind.Spell => double.TryParse(value, NumberStyles.Float, c, out var d) && double.IsFinite(d) ? new ItemRow(kind, id, Real: d) : null,
                _ => TryDecode(value, out var text) && text.Length <= MaxText ? new ItemRow(kind, id, Text: text) : null,
            };
            if (row is null)
            {
                problem = $"the value of '{Shown(entry)}' is not a {kind} value";
                return false;
            }

            parsed.Add(row.Value);
            if (parsed.Count > MaxRows)
            {
                problem = $"more than {MaxRows} rows";
                return false;
            }
        }

        rows = parsed;
        problem = null;
        return true;
    }

    private static string Shown(string entry) => entry.Length <= 40 ? entry : entry[..40] + "...";

    private static void Encode(StringBuilder into, string value)
    {
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if (b is (>= (byte)'A' and <= (byte)'Z') or (>= (byte)'a' and <= (byte)'z') or (>= (byte)'0' and <= (byte)'9') or (byte)'-' or (byte)'.' or (byte)'_' or (byte)'~')
            {
                into.Append((char)b);
            }
            else
            {
                into.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }
    }

    private static bool TryDecode(string value, [NotNullWhen(true)] out string? text)
    {
        var bytes = new List<byte>(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '%')
            {
                if (i + 2 >= value.Length || !byte.TryParse(value.AsSpan(i + 1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b))
                {
                    text = null;
                    return false;
                }

                bytes.Add(b);
                i += 2;
            }
            else if (value[i] is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '.' or '_' or '~')
            {
                bytes.Add((byte)value[i]);
            }
            else
            {
                text = null;
                return false;
            }
        }

        try
        {
            text = new UTF8Encoding(false, true).GetString([.. bytes]);
            return true;
        }
        catch (ArgumentException)
        {
            text = null;
            return false;
        }
    }
}
