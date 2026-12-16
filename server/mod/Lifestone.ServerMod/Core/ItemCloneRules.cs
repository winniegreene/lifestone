using System.Globalization;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary>What a clone carries of the source item's instance ids, and what it leaves out (<see cref="ItemCloneRules.Plan"/>).</summary>
/// <param name="Iids">The instance ids the clone gets, by property id: the source's, less <see cref="ItemCloneRules.DroppedIids"/>, with the source character's guid replaced by the caller's.</param>
/// <param name="DropInts">The int properties taken off the clone (<see cref="ItemCloneRules.DroppedInts"/> that the source has).</param>
/// <param name="Dropped">Each row left out, with its name, for the reply.</param>
/// <param name="Remapped">Each instance id re-pointed from the source character to the caller, for the reply.</param>
internal sealed record ItemClonePlan(IReadOnlyDictionary<ushort, uint> Iids, IReadOnlyList<ushort> DropInts, IReadOnlyList<string> Dropped, IReadOnlyList<string> Remapped);

/// <summary>
/// The decisions of <c>@lifestone item clone</c> that need nothing from ACE, so Lifestone.ServerMod.Tests runs them (ItemCloneRulesTests): who may receive a clone, which source item
/// may be cloned, and which of its rows the clone keeps. ItemCloneVerb feeds them ACE's facts.
/// </summary>
/// <remarks>
/// A clone is the source item's biota with a new guid: every int, int64, float, bool, string, data id and spell row is kept, so its weenie, rolled properties, item spells, workmanship,
/// armour level and wield requirements are the source's. Left out are the rows that say where the source item is and whose it is (<see cref="DroppedIids"/>, <see cref="DroppedInts"/>,
/// its positions) and its enchantments, which are buffs cast on it, not properties of it. Any other instance id that names the source character (a bond such as AllowedWielder)
/// names the caller on the clone.
/// </remarks>
internal static class ItemCloneRules
{
    /// <summary>The one character a clone may be given to: Dora, the live test character (CLAUDE.md, "Accounts"; docs/development.md, "Live tests and the live gate").</summary>
    public const string Target = "Dora";

    /// <summary>ACE's PropertyInstanceId rows a clone leaves out: Owner (1), Container (2) and Wielder (3), where the source item is (PropertyInstanceId.cs @95ef426d). The pack and the wear set them again.</summary>
    public static IReadOnlyDictionary<ushort, string> DroppedIids { get; } = new Dictionary<ushort, string> { [1] = "Owner", [2] = "Container", [3] = "Wielder" };

    /// <summary>ACE's PropertyInt rows a clone leaves out: CurrentWieldedLocation (10, PropertyInt.cs @95ef426d), the slot the source wears it in. Her own wear sets it again.</summary>
    public static IReadOnlyDictionary<ushort, string> DroppedInts { get; } = new Dictionary<ushort, string> { [10] = "CurrentWieldedLocation" };

    /// <summary>The refusal for a caller and a source name before anything is read, or null: the caller must be <see cref="Target"/>, and the source someone else.</summary>
    /// <param name="caller">The calling player's name.</param>
    /// <param name="source">The source character's name, as asked.</param>
    public static ToolError? EarlyRefusal(string caller, string source)
    {
        if (!string.Equals(caller, Target, StringComparison.OrdinalIgnoreCase))
        {
            return new ToolError(ToolErrors.NotCloneTarget, "only " + Target + " may be given a clone; you are " + caller);
        }

        return string.Equals(caller, source, StringComparison.OrdinalIgnoreCase)
            ? new ToolError(ToolErrors.NotCloneTarget, "the source is you: name another character")
            : null;
    }

    /// <summary>The refusal for a source name the server does not know, or null.</summary>
    /// <param name="source">The source character's name, as asked.</param>
    /// <param name="found">Whether ACE's player manager knows the name (online or not).</param>
    public static ToolError? SourceRefusal(string source, bool found) =>
        found ? null : new ToolError(ToolErrors.UnknownCharacter, "no character is named " + source);

    /// <summary>The refusal for the source item, or null when it may be cloned.</summary>
    /// <param name="source">The source character's name.</param>
    /// <param name="item">The item's guid.</param>
    /// <param name="possessed">Whether the item is among what the source holds or wears, as last saved (ACE's possessed biotas of the character).</param>
    /// <param name="container">Whether the item is a container: a side pack and its contents are not cloned.</param>
    public static ToolError? ItemRefusal(string source, uint item, bool possessed, bool container)
    {
        if (!possessed)
        {
            return new ToolError(ToolErrors.NotTheirs, string.Create(CultureInfo.InvariantCulture, $"0x{item:X8} is not an item {source} holds or wears, as last saved"));
        }

        return container
            ? new ToolError(ToolErrors.NotCreatable, string.Create(CultureInfo.InvariantCulture, $"0x{item:X8} is a container: a pack and its contents are not cloned"))
            : null;
    }

    /// <summary>What the clone keeps of the source item's instance ids and ints, and the rows it leaves out.</summary>
    /// <param name="iids">The source item's instance ids, by property id.</param>
    /// <param name="ints">The source item's int property ids.</param>
    /// <param name="sourceGuid">The source character's guid.</param>
    /// <param name="callerGuid">The caller's guid: the clone's new owner.</param>
    /// <param name="positions">The source item's position rows: none is kept.</param>
    /// <param name="enchantments">The source item's enchantment rows: none is kept.</param>
    public static ItemClonePlan Plan(IReadOnlyDictionary<ushort, uint> iids, IEnumerable<ushort> ints, uint sourceGuid, uint callerGuid, int positions, int enchantments)
    {
        ArgumentNullException.ThrowIfNull(iids);
        ArgumentNullException.ThrowIfNull(ints);
        var c = CultureInfo.InvariantCulture;
        var kept = new SortedDictionary<ushort, uint>();
        var dropped = new List<string>();
        var remapped = new List<string>();
        foreach (var (type, value) in iids.OrderBy(p => p.Key))
        {
            if (DroppedIids.TryGetValue(type, out var name))
            {
                dropped.Add(string.Create(c, $"iid {type} {name}"));
                continue;
            }

            if (value == sourceGuid)
            {
                kept[type] = callerGuid;
                remapped.Add(string.Create(c, $"iid {type}"));
                continue;
            }

            kept[type] = value;
        }

        var dropInts = ints.Where(DroppedInts.ContainsKey).Distinct().Order().ToArray();
        dropped.AddRange(dropInts.Select(t => string.Create(c, $"int {t} {DroppedInts[t]}")));
        if (positions > 0)
        {
            dropped.Add(string.Create(c, $"position {positions}"));
        }

        if (enchantments > 0)
        {
            dropped.Add(string.Create(c, $"enchantments {enchantments}"));
        }

        return new ItemClonePlan(kept, dropInts, dropped, remapped);
    }
}
