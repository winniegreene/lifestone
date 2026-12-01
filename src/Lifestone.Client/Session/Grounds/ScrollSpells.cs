using System.Collections.Frozen;
using System.Text.Json;

namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// The player spells: each spell a scroll in the world teaches (<c>Grounds/scroll-spells.json</c>, whose <c>source</c> holds the read-only SELECT of the world copy and its counts). The spell table also holds what only a
/// creature or an item casts; a spell with no scroll is none a player's book comes to hold.
/// </summary>
public sealed class ScrollSpells
{
    private const string ResourceName = "Lifestone.Client.Session.Grounds.scroll-spells.json";
    private static readonly Lazy<ScrollSpells> Loaded = new(Load);

    private ScrollSpells(IReadOnlyList<uint> ids, string source)
    {
        Ids = ids;
        Set = ids.ToFrozenSet();
        Source = source;
    }

    /// <summary>The embedded table.</summary>
    public static ScrollSpells Default => Loaded.Value;

    /// <summary>The spell ids, ascending.</summary>
    public IReadOnlyList<uint> Ids { get; }

    /// <summary>The same ids, for a lookup.</summary>
    public FrozenSet<uint> Set { get; }

    /// <summary>Where the table comes from: the query and its counts.</summary>
    public string Source { get; }

    private static ScrollSpells Load()
    {
        using var stream = typeof(ScrollSpells).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidDataException("TODO(scroll-spells): the embedded resource " + ResourceName + " is missing");
        using var doc = JsonDocument.Parse(stream);
        var root = doc.RootElement;
        var ids = root.GetProperty("spells").EnumerateArray().Select(e => e.GetUInt32()).ToArray();
        var count = root.GetProperty("count").GetInt32();
        if (ids.Length != count || ids.Distinct().Count() != count)
        {
            throw new InvalidDataException($"scroll-spells.json: its count says {count} and it lists {ids.Length} id(s), {ids.Distinct().Count()} distinct");
        }

        return new ScrollSpells(ids, root.GetProperty("source").GetString() ?? string.Empty);
    }
}
