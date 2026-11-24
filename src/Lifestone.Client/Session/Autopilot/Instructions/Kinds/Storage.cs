using System.Text.Json;
using Lifestone.Client.Session.Housing;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// The retrieve and discard rows' binder: <c>{"do":"retrieve"|"discard","items":"0x80001234,0x80005678"}</c> to <c>retrieve|discard 0x80001234,0x80005678</c>, and its catalog check over the chat line (the pieces read:
/// <see cref="StorageOrderRule.ParseItems"/>). Where each piece is, and whether the buff bot holds it, is read live at the order's check (<see cref="StorageOrderRule.Judge"/>), never here.
/// </summary>
internal static class Storage
{
    /// <summary>The retrieve row's binder.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Retrieve(JsonElement item) => Bind("retrieve", item);

    /// <summary>The discard row's binder.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Discard(JsonElement item) => Bind("discard", item);

    /// <summary>The catalog check over a chat line's words: one word, the pieces (1 to a chest's 26 slots, hex guids by commas, none twice); anything else is <c>bad-args</c>.</summary>
    /// <param name="words">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (words.Count != 1)
        {
            return InstructionKinds.Bad("it takes the pieces as one word: hex guids joined by commas (0x80001234,0x80005678)");
        }

        return StorageOrderRule.ParseItems(words[0], out var fault) is null ? InstructionKinds.Bad(fault) : null;
    }

    private static InstructionBind Bind(string kind, JsonElement item)
    {
        var text = InstructionKinds.Text(item, "items");
        if (StorageOrderRule.ParseItems(text, out var fault) is not { } guids)
        {
            return InstructionKinds.Bad($"{kind}'s items: {fault}");
        }

        return InstructionKinds.Line(kind + " " + StorageOrderRule.ItemsText(guids));
    }
}
