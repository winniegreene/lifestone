using System.Globalization;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary>
/// The decisions of <c>@lifestone item build</c> and <c>item remove</c> that need nothing from ACE, so Lifestone.ServerMod.Tests runs them (ItemBuildRulesTests): which accounts a build may be made for, which rows a
/// build may carry, where the item may go, and which item a removal may take. ItemBuildVerb and ItemRemoveVerb feed them ACE's facts.
/// </summary>
/// <remarks>
/// A build is the weenie's own biota with every property table replaced by the rows the request carries (a character file's item rows, docs/character-file.md): its weenie, rolled properties, item spells,
/// workmanship, armour level and wield requirements are the file's. The rows that say where the item is and whose it is are the pack's to set (<see cref="PackSets"/>), so a request that carries one is refused
/// by name, never dropped. A row for a property ACE's enum does not define is refused by name too.
/// </remarks>
internal static class ItemBuildRules
{
    /// <summary>
    /// The accounts a build may be made for: Dora's, whose character the owner lets agents grant in full, and the tools account, whose Lifestone Throwaway is free to level or purge (CLAUDE.md, "Accounts"). A climber's
    /// account (qwinnie, test), the buff bot's and the baseline characters' never are: nothing is ever granted to them. tools\lib\CharacterFile.psm1 (Get-CharacterLoadAccounts) lists the same two.
    /// </summary>
    public static IReadOnlyList<string> Accounts { get; } = ["dora", "test-tools"];

    /// <summary>
    /// The rows a build refuses, because the pack sets them when it takes the item: PropertyInstanceId 1 Owner, 2 Container and 3 Wielder (where the item is, PropertyInstanceId.cs @95ef426d), PropertyInt 10
    /// CurrentWieldedLocation (the slot, set by the wear) and 53 PlacementPosition (its place in its pack, <c>Container.TryAddToInventory</c>, Container.cs:564 @95ef426d, set from the request's position).
    /// </summary>
    public static IReadOnlyDictionary<(ItemRowKind Kind, ushort Id), string> PackSets { get; } = new Dictionary<(ItemRowKind, ushort), string>
    {
        [(ItemRowKind.Iid, 1)] = "Owner",
        [(ItemRowKind.Iid, 2)] = "Container",
        [(ItemRowKind.Iid, 3)] = "Wielder",
        [(ItemRowKind.Int, 10)] = "CurrentWieldedLocation",
        [(ItemRowKind.Int, 53)] = "PlacementPosition",
    };

    /// <summary>The refusal for a caller's account, or null: it must be one of <see cref="Accounts"/>.</summary>
    /// <param name="account">The calling session's account name.</param>
    public static ToolError? EarlyRefusal(string? account) =>
        account is not null && Accounts.Any(a => string.Equals(a, account, StringComparison.OrdinalIgnoreCase))
            ? null
            : new ToolError(ToolErrors.NotBuildTarget, "an item build or removal is made only for the live test accounts (" + string.Join(", ", Accounts) + "): this account may not be given one");

    /// <summary>The name of ACE's property enum a kind's ids come from, for a sentence.</summary>
    /// <param name="kind">The row's kind.</param>
    public static string EnumName(ItemRowKind kind) => kind switch
    {
        ItemRowKind.Int => "PropertyInt",
        ItemRowKind.Int64 => "PropertyInt64",
        ItemRowKind.Float => "PropertyFloat",
        ItemRowKind.Bool => "PropertyBool",
        ItemRowKind.String => "PropertyString",
        ItemRowKind.Did => "PropertyDataId",
        ItemRowKind.Iid => "PropertyInstanceId",
        _ => "SpellTable",
    };

    /// <summary>The refusal for the request's rows, or null when every row may be built: a pack-set row first, then every row whose id its table does not define (named, up to five).</summary>
    /// <param name="rows">The request's rows.</param>
    /// <param name="isDefined">Whether ACE's enum for the kind defines the id (a Spell row: whether the spell table holds the spell).</param>
    public static ToolError? RowsRefusal(IReadOnlyList<ItemRow> rows, Func<ItemRowKind, ushort, bool> isDefined)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(isDefined);
        var c = CultureInfo.InvariantCulture;
        foreach (var row in rows)
        {
            if (PackSets.TryGetValue((row.Kind, row.Id), out var name))
            {
                return new ToolError(ToolErrors.RowRefused, string.Create(c, $"the row {ItemRowsWire.LetterOf(row.Kind)}{row.Id} ({EnumName(row.Kind)} {row.Id} {name}) is set by where the item goes: send no such row"));
            }
        }

        var unknown = rows.Where(r => !isDefined(r.Kind, r.Id)).ToArray();
        return unknown.Length == 0
            ? null
            : new ToolError(
                ToolErrors.UnknownProperty,
                string.Create(c, $"{unknown.Length} row(s) name no ACE property: {string.Join(", ", unknown.Take(5).Select(r => $"{ItemRowsWire.LetterOf(r.Kind)}{r.Id} ({EnumName(r.Kind)} has no {r.Id})"))}{(unknown.Length > 5 ? ", ..." : string.Empty)}"));
    }

    /// <summary>The refusal for the container a request names, or null.</summary>
    /// <param name="container">The request's container: 0 for the main pack, else a guid.</param>
    /// <param name="heldBySender">Whether the caller holds an item of that guid in its main pack.</param>
    /// <param name="isContainer">Whether that item is a container (a side pack).</param>
    public static ToolError? ContainerRefusal(uint container, bool heldBySender, bool isContainer)
    {
        if (container == 0 || (heldBySender && isContainer))
        {
            return null;
        }

        return new ToolError(
            ToolErrors.NotYourPack,
            string.Create(CultureInfo.InvariantCulture, $"0x{container:X8} is not a side pack in your main pack: the item has nowhere to go"));
    }

    /// <summary>The refusal for the item a removal names, or null: it must be in the caller's main pack or a side pack, and must not hold other items (a removal would take them with it).</summary>
    /// <param name="item">The request's item guid.</param>
    /// <param name="held">Whether the caller holds the item in a pack (a worn item is not in one).</param>
    /// <param name="holdsItems">Whether the item holds other items.</param>
    public static ToolError? RemoveRefusal(uint item, bool held, bool holdsItems)
    {
        var c = CultureInfo.InvariantCulture;
        if (!held)
        {
            return new ToolError(ToolErrors.NotYourPack, string.Create(c, $"0x{item:X8} is not an item in your main pack or a side pack of it (a worn item is not removed)"));
        }

        return holdsItems
            ? new ToolError(ToolErrors.NotRemovable, string.Create(c, $"0x{item:X8} holds other items, which its removal would take with it: remove them first"))
            : null;
    }

    /// <summary>Where the item goes among its container's items of its kind: the request's position, or the end when it is past it.</summary>
    /// <param name="requested">The request's position.</param>
    /// <param name="alreadyThere">How many items of the item's kind the container holds.</param>
    public static int Position(int requested, int alreadyThere) => Math.Clamp(requested, 0, Math.Max(0, alreadyThere));
}
