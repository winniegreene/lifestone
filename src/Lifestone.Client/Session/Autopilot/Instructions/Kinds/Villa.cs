using System.Text.Json;
using Lifestone.Client.Session.Housing;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// The villa row's binder: <c>{"do":"villa","until":"step"|"owned"}</c> to <c>villa step|owned</c>, and its catalog check over the chat line. Every villa fact is read live at the order's check (<see cref="VillaOrderRule"/>), never here
/// (docs/instructions.md section 3, the villa row).
/// </summary>
internal static class Villa
{
    /// <summary>The binder: the item's <c>until</c> to the chat line, then the line's check.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        if (InstructionKinds.Text(item, "until") is not { } until)
        {
            return InstructionKinds.Bad("villa names its until: step or owned");
        }

        if (VillaOrderRule.UntilOf([until]) == VillaUntil.Walk)
        {
            return InstructionKinds.Bad("villa's until walk is a test line of the chat or the desk, not an instruct item's");
        }

        return LineRefusal([until]) ?? InstructionKinds.Line("villa " + (VillaOrderRule.UntilOf([until]) == VillaUntil.Owned ? "owned" : "step"));
    }

    /// <summary>The catalog check over a chat line's words: none, <c>step</c> or <c>owned</c>; anything else is <c>bad-args</c>.</summary>
    /// <param name="words">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> words)
    {
        ArgumentNullException.ThrowIfNull(words);
        return VillaOrderRule.UntilOf(words) is null ? InstructionKinds.Bad("villa takes [step|owned|walk]: step runs the schedule's next step, owned every step until the house is hers, walk the purchase's walk alone (a test line under --villa-walk-only=on)") : null;
    }
}
