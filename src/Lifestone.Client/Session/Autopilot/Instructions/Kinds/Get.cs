using System.Globalization;
using System.Text.Json;

namespace Lifestone.Client.Session.Autopilot.Instructions.Kinds;

/// <summary>
/// M7 S5 (section C4 of the S5 plan, the get row; decision E3): gets an item until she holds the count (<c>get &lt;wcid&gt; &lt;have&gt; [vendor|quest|ground]</c>), from the source <see cref="ItemSources.Of"/> names.
/// <list type="bullet">
/// <item>The catalog check: <see cref="ItemSources.Of"/>'s refusals (<c>unknown-item</c>, <c>no-source:&lt;wcid&gt;</c> naming a quest whose reward it is, <c>no-route:&lt;vendor&gt;</c>, <c>not-built</c> with
/// <c>TODO(m7-instr-get-world-object)</c> or <c>TODO(m7-instr-get-ground)</c>); <c>have</c> from 1.</item>
/// <item>Before, Already, the plan and the proof: the buy row's, at the source's stand (a catalog vendor, the first in her ground's home, then where she stands, <see cref="Go.SellerOrder"/>; or the vendor of a catalog quest's buy step, at the go step before it).</item>
/// </list>
/// </summary>
public sealed class Get : IErrandKind
{
    /// <summary>The one instance.</summary>
    public static Get Instance { get; } = new();

    /// <summary>The get row's binder: <c>{"do":"get","wcid":W,"have":n,"from":"vendor"}</c> to <c>get W n [vendor]</c>, then the line's check.</summary>
    /// <param name="item">The item, its declared arguments checked.</param>
    public static InstructionBind Bind(JsonElement item)
    {
        var from = InstructionKinds.Text(item, "from");
        string[] args = [Buy.Word(item, "wcid"), Buy.Word(item, "have"), .. from is null ? Array.Empty<string>() : [from]];
        return LineRefusal(args) ?? InstructionKinds.Line("get " + string.Join(' ', args));
    }

    /// <summary>The get row's catalog check over a chat line's arguments (<c>&lt;wcid&gt; &lt;have&gt; [vendor|quest|ground]</c>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    public static InstructionBind? LineRefusal(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (Buy.Counted("get", args, 3, out var wcid, out _) is { } bad)
        {
            return bad;
        }

        if (args.Count == 3 && !ItemSources.Froms.Contains(args[2]))
        {
            return InstructionKinds.Bad($"get's from must be one of {string.Join(", ", ItemSources.Froms)}, not '{args[2]}'");
        }

        _ = ItemSources.Of(wcid, args.Count == 3 ? args[2] : null, out var refusal);
        return refusal;
    }

    /// <summary>The source a get line names by the catalogs alone (a vendor in the travel file's start first: the place the go rule reads, <see cref="Go.PlaceOfLine"/>), or null.</summary>
    /// <param name="args">The words after the command.</param>
    internal static ItemSource? SourceOf(IReadOnlyList<string> args) =>
        args.Count >= 2 && InstructionKinds.WcidArg(args[0]) is { } wcid ? ItemSources.Of(wcid, args.Count >= 3 ? args[2] : null, out _) : null;

    /// <summary>The source a get line names at the take: a vendor in her ground's home first, then where she stands (<see cref="Go.SellerOrder"/>), then the rest; or null.</summary>
    /// <param name="turn">The take's read view.</param>
    /// <param name="args">The words after the command.</param>
    internal static ItemSource? SourceOf(OrderTurn turn, IReadOnlyList<string> args) =>
        args.Count >= 2 && InstructionKinds.WcidArg(args[0]) is { } wcid ? ItemSources.OfPreferring(wcid, args.Count >= 3 ? args[2] : null, Go.SellerOrder(turn), out _) : null;

    /// <inheritdoc />
    public ErrandRefusal? Before(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        if (Buy.AsRefusal(LineRefusal(item.Args)) is { } refused)
        {
            return refused;
        }

        if (Already(turn, item) is not null)
        {
            return null;
        }

        return SourceOf(turn, item.Args)?.Vendor is { } stand ? Buy.Counter(turn, stand) : new ErrandRefusal("no-source", $"the get line '{item.Line}' names no source with a stand");
    }

    /// <inheritdoc />
    public ErrandEvidence? Already(OrderTurn turn, ErrandItem item) => Buy.Holds(turn, item.Args, "already");

    /// <inheritdoc />
    public IReadOnlyList<ErrandStepPlan> Plan(OrderTurn turn, ErrandItem item)
    {
        ArgumentNullException.ThrowIfNull(turn);
        ArgumentNullException.ThrowIfNull(item);
        return SourceOf(turn, item.Args) is { Vendor: { } stand } source && Buy.Counted("get", item.Args, 3, out var wcid, out var have) is null
            ? Buy.Steps(turn, stand, wcid, have, string.Create(CultureInfo.InvariantCulture, $"get by {source.Kind}: {source.Source}"))
            : [];
    }

    /// <inheritdoc />
    public ErrandEvidence? Proof(OrderTurn turn, ErrandItem item, bool stepsPassed) => Buy.Holds(turn, item.Args, "done");
}
