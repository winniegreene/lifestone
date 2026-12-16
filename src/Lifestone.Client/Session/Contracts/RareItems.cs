namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// Rare finds. She always takes one, never sells, drops, banks or stores it, and holds it in the first slots of her last
/// side pack (docs/autopilot-rules.md, "Rare finds").
/// </summary>
public static class RareItems
{
    /// <summary>The icon underlay ACE puts on every rare it generates (<c>Corpse.TryGenerateRare</c>, ACE.Server/WorldObjects/Corpse.cs).</summary>
    public const uint Underlay = 0x06005B0C;

    private const uint ContainerType = 0x200;

    /// <summary>True when the item carries the rare underlay.</summary>
    public static bool Is(WorldObject item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Weenie.IconUnderlayId == Underlay;
    }

    /// <summary>
    /// The rare's name when <paramref name="line"/> is ACE's notice that <paramref name="player"/> found one
    /// (<c>"{killer} has discovered the {name}!"</c>, a System chat line: Corpse.cs, ACE.Server/WorldObjects); else null.
    /// </summary>
    public static string? Discovery(in ChatLine line, string? player)
    {
        if (line.Kind != ChatKind.System || string.IsNullOrEmpty(player) || line.Text is not { } text)
        {
            return null;
        }

        var head = player + " has discovered the ";
        return text.StartsWith(head, StringComparison.Ordinal) && text.EndsWith('!') && text.Length > head.Length + 1 ? text[head.Length..^1] : null;
    }

    /// <summary>
    /// The slot an automated move of <paramref name="item"/> into <paramref name="container"/> takes: past the rares that
    /// hold the pack's first slots. A rare, a pack or a focus, and a move into the main pack keep the slot asked for.
    /// </summary>
    public static int SlotFor(GameState state, uint item, uint container, int placement)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (container == 0 || container == state.Self.Guid || (state.Objects.TryGet(item, out var moved) && (Is(moved!) || (moved!.ItemType & ContainerType) != 0)))
        {
            return placement;
        }

        var rares = 0;
        foreach (var entry in state.Self.Inventory.ItemsIn(container))
        {
            if (entry.Guid != item && state.Objects.TryGet(entry.Guid, out var held) && Is(held!))
            {
                rares++;
            }
        }

        return Math.Max(placement, rares);
    }
}
