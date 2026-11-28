using System.Globalization;
using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>What <see cref="PolicyBody.Read"/> made of a <c>policy</c> order's arguments.</summary>
/// <param name="Set">The rule it sets: <c>default</c>, <c>pin</c>, <c>unpin</c>, <c>keep</c> or <c>unkeep</c>; as written when it is none of them; empty when it could not be read.</param>
/// <param name="Value">Its value as written (<c>ladder</c>, a guid, a weenie class id), or null when it named none.</param>
/// <param name="Refusal">The refusal's name; null when read.</param>
/// <param name="Detail">The reason in words, or what was read.</param>
/// <param name="Have">A keep's count, from 1 (1 when it named none, and for every other rule).</param>
public sealed record PolicyRead(string Set, string? Value, string? Refusal, string Detail, int Have = 1)
{
    /// <summary>A pin's asked lifetime (<c>until_level</c> or <c>until_hours</c>); forever when it named neither, and for every other rule.</summary>
    public PinAsk Until { get; init; }
}

/// <summary>
/// A pin's lifetime as asked, before it is stored (docs/instructions.md section 16, "2026-11-26, pin lifetimes"): neither (forever), a level above hers now, or hours of real time from when it is stored. A body names them
/// <c>until_level</c> and <c>until_hours</c>; a chat line <c>until level N</c> and <c>for N h</c>. A bad one is refused <see cref="BadUntil"/>.
/// </summary>
/// <param name="Level">The level that ends it, or null.</param>
/// <param name="Hours">The hours that end it, or null.</param>
public readonly record struct PinAsk(int? Level, double? Hours)
{
    /// <summary>The refusal of a lifetime that cannot be stored.</summary>
    public const string BadUntil = "bad-until";

    /// <summary>The most hours a pin is asked for: ten years. An input bound, so the time it ends at is always a date.</summary>
    public const double MostHours = 24 * 365 * 10;

    /// <summary>True when it names neither: the pin stands until an unpin.</summary>
    public bool Forever => Level is null && Hours is null;

    /// <summary>The ask in a chat line's words: <c>until level 60</c>, <c>for 6 h</c>; empty when forever.</summary>
    public IReadOnlyList<string> LineWords => Level is { } level ? ["until", "level", level.ToString(CultureInfo.InvariantCulture)]
        : Hours is { } hours ? ["for", hours.ToString(CultureInfo.InvariantCulture), "h"]
        : [];

    /// <summary>The ask in words for a report: <c>forever</c>, <c>until level 60</c>, <c>for 6 h</c>.</summary>
    public string Words => Forever ? "forever" : string.Join(' ', LineWords);

    /// <summary>The fault of an ask read with no live state, or null: both named, a level below 1, hours not above 0 or above <see cref="MostHours"/>.</summary>
    public string? Fault() => (Level, Hours) switch
    {
        ({ }, { }) => "name until_level or until_hours, not both",
        ({ } level, _) when level < 1 => string.Create(CultureInfo.InvariantCulture, $"until_level must be a whole number from 1 ({level})"),
        (_, { } hours) when double.IsNaN(hours) || hours <= 0 || hours > MostHours => string.Create(CultureInfo.InvariantCulture, $"until_hours must be a number above 0 and at most {MostHours} ({hours})"),
        _ => null,
    };

    /// <summary>
    /// The lifetime to store, read against her live level and the clock (hours become a UTC time now), or the fault: <see cref="Fault"/>, a level while hers is not read, or a level at or below hers.
    /// </summary>
    /// <param name="herLevel">Her level now, 0 when not read.</param>
    /// <param name="now">The session's UTC now.</param>
    public (PinUntil Until, string? Fault) At(int herLevel, DateTimeOffset now)
    {
        if (Fault() is { } fault)
        {
            return (default, fault);
        }

        if (Level is { } level)
        {
            return herLevel < 1 ? (default, "her level is not read yet, and until_level is read against it")
                : level <= herLevel ? (default, string.Create(CultureInfo.InvariantCulture, $"until_level {level} is not above her level now ({herLevel})"))
                : (PinUntil.AtLevel(level), null);
        }

        return Hours is { } hours ? (PinUntil.At(now.AddHours(hours)), null) : (PinUntil.Forever, null);
    }

    /// <summary>A chat line's lifetime words (after the guid, or after an equip's <c>pin</c>): none, <c>until level N</c>, <c>for N h</c> or <c>for Nh</c> (<c>hour</c> and <c>hours</c> too). The fault in words, or null.</summary>
    /// <param name="words">The words.</param>
    public static (PinAsk Ask, string? Fault) Read(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        static bool Is(string word, string want) => string.Equals(word, want, StringComparison.OrdinalIgnoreCase);
        static bool Unit(string word) => Is(word, "h") || Is(word, "hour") || Is(word, "hours");
        static double? Number(string word) => double.TryParse(word, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;
        PinAsk ask;
        switch (words)
        {
            case []:
                return (default, null);
            case [var u, var l, var n] when Is(u, "until") && Is(l, "level"):
                if (!int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var level))
                {
                    return (default, $"until level takes a whole number; '{n}' is not one");
                }

                ask = new(level, null);
                break;
            case [var f, var n, var h] when Is(f, "for") && Unit(h) && Number(n) is { } hours:
                ask = new(null, hours);
                break;
            case [var f, var nh] when Is(f, "for") && nh.Length > 1 && (nh[^1] is 'h' or 'H') && Number(nh[..^1]) is { } hours:
                ask = new(null, hours);
                break;
            default:
                return (default, $"a pin's lifetime is 'until level N' or 'for N h'; '{string.Join(' ', words)}' is neither");
        }

        return ask.Fault() is { } fault ? (default, fault) : (ask, null);
    }
}

/// <summary>
/// The <c>policy</c> order's body (docs/instructions.md section 3, Kinds; section 4, Default activity, Pins and keeps): <c>{"set":"default","value":"ladder"}</c>, <c>{"set":"pin","value":"0x80001234"}</c>,
/// <c>{"set":"keep","value":"2434","have":5}</c>; a pin may add <c>until_level</c> or <c>until_hours</c> (<see cref="PinAsk"/>). Catalog-only, shared by the desk and the MCP: the built default (<c>ladder</c>) is answered here; a pin, unpin, keep or unkeep is read here and stored by the runner
/// (<see cref="Commands.CommandRunner.Policy"/>), which reads what is live (her book, the piece held). Hold-home is refused by name with its TODO.
/// </summary>
public static class PolicyBody
{
    /// <summary>The default activity this build runs when the job lane empties: the ladder's own loop.</summary>
    public const string Ladder = "ladder";

    /// <summary>
    /// The scopes an unpin takes in place of a guid: <c>worn</c> ends the pins of the pieces she wears, <c>carried</c> those of every other
    /// piece (in her packs, or no longer held), <c>all</c> both (the owner's ruling of 2026-11-24, docs/autopilot-rules.md).
    /// </summary>
    public static IReadOnlyList<string> UnpinScopes { get; } = ["all", "carried", "worn"];

    /// <summary>Reads a <c>policy</c> order's arguments.</summary>
    /// <param name="args">The order's <c>args</c>.</param>
    public static PolicyRead Read(JsonElement args)
    {
        if (args.ValueKind != JsonValueKind.Object)
        {
            return new(string.Empty, null, "bad-args", "a policy order's args must be an object");
        }

        var set = Text(args, "set") ?? string.Empty;
        var value = Text(args, "value");
        var named = args.TryGetProperty("have", out var have) && have.ValueKind != JsonValueKind.Null;
        if (named && set != "keep")
        {
            return new(set, value, "bad-args", $"have is a keep's count alone; {(set.Length == 0 ? "a policy with no set" : set)} takes none");
        }

        var (until, untilFault) = UntilOf(args);
        if ((until is not null || untilFault is not null) && set != "pin")
        {
            return new(set, value, "bad-args", $"until_level and until_hours are a pin's alone; {(set.Length == 0 ? "a policy with no set" : set)} takes neither");
        }

        if (untilFault is not null)
        {
            return new(set, value, PinAsk.BadUntil, untilFault + "; nothing was stored");
        }

        if (set == "pin" && until is { } asked && InstructionKinds.GuidArg(value) is not null)
        {
            return new(set, value, null, $"pin {value} {asked.Words}: read; the runner stores it at once, in force at her next safe point") { Until = asked };
        }

        return (set, value) switch
        {
            ("default", Ladder) => new(set, value, null, "default ladder: the ladder's own loop runs when the job lane empties (the built default)"),
            ("default", "hold-home") => new(set, value, "not-built", "TODO(m7-instr-hold-home): recall home and hold when the job lane empties is not built yet (slice S9); nothing was done"),
            ("unpin", _) when value is not null && UnpinScopes.Contains(value) => new(set, value, null, $"unpin {value}: read; the runner ends those pins at once, in force at her next safe point"),
            ("pin", _) when InstructionKinds.GuidArg(value) is null => new(set, value, "bad-args", $"pin takes value: a held piece's guid (0x80001234); '{value}' is not one"),
            ("unpin", _) when InstructionKinds.GuidArg(value) is null => new(set, value, "bad-args", $"unpin takes value: a pinned piece's guid (0x80001234), or {string.Join(", ", UnpinScopes)}; '{value}' is none of them"),
            ("pin" or "unpin", _) => new(set, value, null, $"{set} {value}: read; the runner stores it at once, in force at her next safe point"),
            ("keep" or "unkeep", _) when InstructionKinds.WcidArg(value) is null => new(set, value, "bad-args", $"{set} takes value: a weenie class id (a whole number from 1, as text); '{value}' is not one"),
            ("keep", _) when named && Count(have) is null => new(set, value, "bad-args", "keep's have must be a whole number from 1"),
            ("keep" or "unkeep", _) => new(set, value, null, $"{set} {value}: read; the runner stores it at once, in force at her next safe point", named ? Count(have)!.Value : 1),
            ("default", _) => new(set, value, "unknown-value", $"default must be {Ladder} (or hold-home, not built yet); '{value}' is neither"),
            _ => new(set, value, "unknown-value", $"set must be default, pin, unpin, keep or unkeep; '{set}' is none of them"),
        };
    }

    /// <summary>A pin's <c>until_level</c> (a whole number) and <c>until_hours</c> (a number), as asked, or null when it names neither; the fault of a value of the wrong type or of both, in words.</summary>
    private static (PinAsk? Ask, string? Fault) UntilOf(JsonElement args)
    {
        var hasLevel = args.TryGetProperty("until_level", out var level) && level.ValueKind != JsonValueKind.Null;
        var hasHours = args.TryGetProperty("until_hours", out var hours) && hours.ValueKind != JsonValueKind.Null;
        if (!hasLevel && !hasHours)
        {
            return (null, null);
        }

        if (hasLevel && (level.ValueKind != JsonValueKind.Number || !level.TryGetInt32(out _)))
        {
            return (null, "until_level must be a whole number");
        }

        if (hasHours && hours.ValueKind != JsonValueKind.Number)
        {
            return (null, "until_hours must be a number");
        }

        var ask = new PinAsk(hasLevel ? level.GetInt32() : null, hasHours ? hours.GetDouble() : null);
        return ask.Fault() is { } fault ? (null, fault) : (ask, null);
    }

    private static string? Text(JsonElement args, string name) => args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Count(JsonElement have) => have.ValueKind == JsonValueKind.Number && have.TryGetInt32(out var n) && n >= 1 ? n : null;
}
