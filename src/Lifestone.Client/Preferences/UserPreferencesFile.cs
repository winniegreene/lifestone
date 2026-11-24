using System.Globalization;
using System.Text;

namespace Lifestone.Client.Preferences;

/// <summary>
/// The text of <c>UserPreferences.ini</c> (docs/retail-ui.md section 21.8.1): an INI file, read by <c>UserPreferences::Load</c> (11.6096 0x00438940, <c>GetPrivateProfileSectionNames</c> and the sections'
/// keys) and written by <c>UserPreferences::Save</c> (0x00438230, <c>WritePrivateProfileString</c> per key). Each value is written as <c>GRPTypedVariableObject::ConvertToString</c> (0x004358E0) makes it:
/// a value with a matching choice as its choice string, a bool <c>True</c>/<c>False</c>, an int or uint (types 3 and 4) <c>%i</c>, also when it matches none of its choices (so <c>@render radius 6</c>
/// saves <c>LandscapeDrawDistance=6</c>), a float <c>%.2f</c> (so 0.2857143 is saved as 0.29). Only type 1, which no preference here uses, is written <c>0x%08X</c>.
/// </summary>
public static class UserPreferencesFile
{
    /// <summary>One key of a parsed file, in file order.</summary>
    public readonly record struct Entry(string Section, string Key, string Value);

    /// <summary>Reads <paramref name="text"/>: <c>[Section]</c> lines, <c>key=value</c> lines (trimmed), <c>;</c> comments and blank lines skipped; <paramref name="bad"/> counts the other lines.</summary>
    public static IReadOnlyList<Entry> Parse(string? text, out int bad)
    {
        bad = 0;
        var entries = new List<Entry>();
        if (string.IsNullOrEmpty(text))
        {
            return entries;
        }

        var section = "Default";
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';' || line[0] == '#')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                section = line[1..^1].Trim();
                continue;
            }

            var eq = line.IndexOf('=', StringComparison.Ordinal);
            if (eq <= 0)
            {
                bad++;
                continue;
            }

            entries.Add(new Entry(section, line[..eq].Trim(), line[(eq + 1)..].Trim()));
        }

        return entries;
    }

    /// <summary>The file text of <paramref name="value"/> for <paramref name="def"/> (retail's formats, see the class).</summary>
    public static string FormatValue(PreferenceDef def, object value)
    {
        ArgumentNullException.ThrowIfNull(def);
        switch (def.Kind)
        {
            case PreferenceKind.Bool:
                return (bool)value ? "True" : "False";
            case PreferenceKind.Float:
                return ((float)value).ToString("0.00", CultureInfo.InvariantCulture);
            case PreferenceKind.Choice:
                var v = (uint)value;
                if (def.PackedSize)
                {
                    return DisplayModes.Text(DisplayModes.Unpack(v));
                }

                var index = def.IndexOfValue(v);
                if (index >= 0 && index < def.FileChoices.Count)
                {
                    return def.FileChoices[index];
                }

                return v.ToString(CultureInfo.InvariantCulture); // an int or uint variable (types 3 and 4) with no matching choice: %i
            default:
                return (string)value;
        }
    }

    /// <summary>Reads a value written for <paramref name="def"/> (choice strings case-insensitively, as INI files are); false when it cannot be read.</summary>
    public static bool TryParseValue(PreferenceDef def, string text, out object value)
    {
        ArgumentNullException.ThrowIfNull(def);
        ArgumentNullException.ThrowIfNull(text);
        value = def.Start;
        switch (def.Kind)
        {
            case PreferenceKind.Bool:
                if (bool.TryParse(text, out var b))
                {
                    value = b;
                    return true;
                }

                if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var bi))
                {
                    value = bi != 0;
                    return true;
                }

                return false;
            case PreferenceKind.Float:
                if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) && float.IsFinite(f))
                {
                    value = f;
                    return true;
                }

                return false;
            case PreferenceKind.Choice:
                if (def.PackedSize)
                {
                    if (DisplayModes.TryParse(text, out var size))
                    {
                        value = DisplayModes.Pack(size.Width, size.Height);
                        return true;
                    }

                    return false;
                }

                for (var i = 0; i < def.FileChoices.Count; i++)
                {
                    if (string.Equals(def.FileChoices[i], text, StringComparison.OrdinalIgnoreCase))
                    {
                        value = def.ChoiceValue(i);
                        return true;
                    }
                }

                if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
                {
                    value = hex;
                    return true;
                }

                if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var u))
                {
                    value = u;
                    return true;
                }

                return false;
            default:
                value = text;
                return true;
        }
    }

    /// <summary>The whole file: the known preferences' sections in <paramref name="defs"/>' order, then the keys of <paramref name="unknown"/> as they were read.</summary>
    public static string Format(IEnumerable<PreferenceDef> defs, Func<PreferenceDef, object> valueOf, IEnumerable<Entry> unknown)
    {
        ArgumentNullException.ThrowIfNull(defs);
        ArgumentNullException.ThrowIfNull(valueOf);
        ArgumentNullException.ThrowIfNull(unknown);
        var sections = new List<(string Name, List<(string Key, string Value)> Keys)>();
        List<(string Key, string Value)> SectionOf(string name)
        {
            foreach (var s in sections)
            {
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return s.Keys;
                }
            }

            var keys = new List<(string, string)>();
            sections.Add((name, keys));
            return keys;
        }

        foreach (var def in defs)
        {
            SectionOf(def.Section).Add((def.Key, FormatValue(def, valueOf(def))));
        }

        foreach (var entry in unknown)
        {
            SectionOf(entry.Section).Add((entry.Key, entry.Value));
        }

        var text = new StringBuilder();
        foreach (var (name, keys) in sections)
        {
            text.Append('[').Append(name).Append("]\r\n");
            foreach (var (key, value) in keys)
            {
                text.Append(key).Append('=').Append(value).Append("\r\n");
            }

            text.Append("\r\n");
        }

        return text.ToString();
    }
}
