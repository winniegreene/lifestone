using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>What <see cref="PolicyBody.Read"/> made of a <c>policy</c> order's arguments.</summary>
/// <param name="Set">The rule it sets: <c>default</c>, <c>pin</c>, <c>unpin</c>, <c>keep</c> or <c>unkeep</c>; as written when it is none of them; empty when it could not be read.</param>
/// <param name="Value">Its value as written (<c>ladder</c>, a guid, a weenie class id), or null when it named none.</param>
/// <param name="Refusal">The refusal's name; null when read.</param>
/// <param name="Detail">The reason in words, or what was read.</param>
/// <param name="Have">A keep's count, from 1 (1 when it named none, and for every other rule).</param>
public sealed record PolicyRead(string Set, string? Value, string? Refusal, string Detail, int Have = 1);

/// <summary>
/// The <c>policy</c> order's body (docs/instructions.md section 3, Kinds; section 4, Default activity, Pins and keeps): <c>{"set":"default","value":"ladder"}</c>, <c>{"set":"pin","value":"0x80001234"}</c>,
/// <c>{"set":"keep","value":"2434","have":5}</c>. Catalog-only, shared by the desk and the MCP: the built default (<c>ladder</c>) is answered here; a pin, unpin, keep or unkeep is read here and stored by the runner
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

    private static string? Text(JsonElement args, string name) => args.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Count(JsonElement have) => have.ValueKind == JsonValueKind.Number && have.TryGetInt32(out var n) && n >= 1 ? n : null;
}
