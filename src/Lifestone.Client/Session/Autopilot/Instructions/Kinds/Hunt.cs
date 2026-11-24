using System.Text.Json;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// The hunt row's binder: <c>{"do":"hunt","ground":"&lt;key&gt;","until":"&lt;kind&gt;","n":&lt;n&gt;,"wcid":&lt;wcid&gt;}</c> to <c>hunt &lt;ground&gt; &lt;kind&gt; &lt;n&gt; [wcid]</c>, and its catalog check over the chat line. The live
/// half is the scenario's take (<see cref="AutopilotScenario.HuntTake"/>); a hunt is no errand, so it never fuses (docs/instructions.md section 3, the hunt row).
/// </summary>
internal static class Hunt
{
    /// <summary>The binder: the item's arguments to the chat line, then the line's check.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        var ground = InstructionKinds.Text(item, "ground");
        var until = InstructionKinds.Text(item, "until");
        if (ground is null || until is null || !item.TryGetProperty("n", out var n) || n.ValueKind != JsonValueKind.Number)
        {
            return InstructionKinds.Bad("hunt names its ground, its until and its n");
        }

        string[] args = item.TryGetProperty("wcid", out var wcid) && wcid.ValueKind != JsonValueKind.Null
            ? [ground, until, n.GetRawText(), wcid.GetRawText()]
            : [ground, until, n.GetRawText()];
        return LineRefusal(args) ?? InstructionKinds.Line("hunt " + string.Join(' ', args));
    }

    /// <summary>The catalog check over a chat line's arguments (<c>&lt;ground&gt; &lt;kind&gt; &lt;n&gt; [wcid]</c>), in order: <c>until-required</c>, <c>bad-args</c>, <c>unknown</c>, <c>unfightable</c>; or null.</summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (args.Count == 0)
        {
            return InstructionKinds.Bad("hunt takes <ground> <minutes|kills|level|item> <n> [wcid]");
        }

        if (HuntUntil.Parse([.. args.Skip(1)], out var refusal) is null)
        {
            var at = refusal!.IndexOf(": ", StringComparison.Ordinal);
            return new InstructionBind(null, refusal[..at], refusal[(at + 2)..]);
        }

        var key = args[0];
        if (GroundCatalog.TryGet(key) is null)
        {
            return new InstructionBind(null, "unknown", $"{key} has no ground profile (catalog kind=grounds lists them)");
        }

        return AutopilotScenario.GroundRefusal(key) is { } unfightable ? new InstructionBind(null, "unfightable", unfightable) : null;
    }
}
