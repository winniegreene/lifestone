using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Mage;

/// <summary>Held stock and exact level VIII research recipes for the returning war mage's first six targets.</summary>
internal static class MageResearch
{
    // ACE world recipes and the inscription's Spell DID. See docs/mage-research.md.
    internal readonly record struct Supply(uint Wcid, string Name);
    internal sealed record Recipe(uint Spell, string Name, uint Inscription, Supply Raw, Supply Infused, Supply Ink, Supply Prepared, Supply Glyph);
    internal readonly record struct Key(uint Guid, uint Wcid, string Name, int? Uses);
    internal sealed record Check(Recipe Recipe, string Status, IReadOnlyList<Supply> Missing);
    internal sealed record Report(bool PackKnown, bool BookKnown, int Scarabs, IReadOnlyList<Key> Keys, IReadOnlyList<Check> Spells);

    internal const uint ManaForgeKey = 38456;
    internal static bool IsManaForgeKey(uint wcid) => wcid is ManaForgeKey or 38917 or 38918 or 38919 or 38920;

    private static readonly Supply Scarab = new(ManaScarabRestock.Component.Wcid, "Mana Scarab");
    private static readonly Supply Introspection = new(37364, "Quill of Introspection");
    private static readonly Supply Infliction = new(37363, "Quill of Infliction");
    private static readonly Supply InfusedIntrospection = new(38771, "Infused Quill of Introspection");
    private static readonly Supply InfusedInfliction = new(38770, "Infused Quill of Infliction");
    private static readonly Supply Formation = new(37353, "Ink of Formation");
    private static readonly Supply PreparedFormation = new(38755, "Introspective Quill of Formation");
    private static readonly Supply Flame = new(37301, "Glyph of Flame");

    internal static IReadOnlyList<Recipe> Recipes { get; } =
    [
        new(4638, "War Magic Mastery Self", 37980, Introspection, InfusedIntrospection, Formation, PreparedFormation,
            new(37340, "Glyph of War Magic")),
        new(4305, "Focus Self", 37787, Introspection, InfusedIntrospection, Formation, PreparedFormation,
            new(37303, "Glyph of Focus")),
        new(4596, "Magic Resistance Self", 38762, Introspection, InfusedIntrospection, Formation, PreparedFormation,
            new(37317, "Glyph of Magic Defense")),
        new(4311, "Heal Self", 37805, Introspection, InfusedIntrospection, Formation, PreparedFormation,
            new(37305, "Glyph of Health")),
        new(4439, "Flame Bolt", 37777, Infliction, InfusedInfliction, new(37361, "Ink of Direction"),
            new(38750, "Inflictive Quill of Direction"), Flame),
        new(4481, "Fire Vulnerability Other", 37757, Infliction, InfusedInfliction, new(37360, "Ink of Conveyance"),
            new(38751, "Inflictive Quill of Conveyance"), Flame),
    ];

    private static readonly IReadOnlySet<uint> Supplies = new HashSet<uint>(Recipes
        .SelectMany(r => new[] { r.Raw.Wcid, r.Infused.Wcid, r.Ink.Wcid, r.Prepared.Wcid, r.Glyph.Wcid })
        .Append(Scarab.Wcid));
    private static readonly IReadOnlySet<uint> Inscriptions = new HashSet<uint>(Recipes.Select(r => r.Inscription));

    internal static IEnumerable<uint> Reserves => Supplies.Concat(Inscriptions).Concat([ManaForgeKey, 38917u, 38918u, 38919u, 38920u]);

    internal static string? KeepReason(uint wcid) => IsManaForgeKey(wcid) ? "Mana Forge Key reserved for a chest"
        : Supplies.Contains(wcid) ? "Level VIII research supply"
        : Inscriptions.Contains(wcid) ? "Level VIII research inscription"
        : null;

    internal static int? Charges(GameState state, WorldObject item) =>
        state.Self.Inventory.TryGetInt(item.Guid, 92, out var uses) ? uses : item.Weenie.Structure;

    internal static Report Read(GameState state)
    {
        var counts = GearInventory.CountAll(state, out var unsettled);
        var pack = state.Self.Inventory;
        var book = state.Self.Spellbook;
        var keys = new List<Key>();
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        foreach (var guid in guids)
        {
            if (state.Objects.TryGet(guid, out var item) && IsManaForgeKey(item.Weenie.WeenieClassId))
                keys.Add(new Key(guid, item.Weenie.WeenieClassId, item.Name, Charges(state, item)));
        }

        return new Report(pack.IsKnown && unsettled == 0, book.IsKnown, counts.GetValueOrDefault(Scarab.Wcid), keys,
            Recipes.Select(recipe => Assess(recipe, counts, book)).ToList());
    }

    internal static Check Assess(Recipe recipe, IReadOnlyDictionary<uint, int> counts, Spellbook book)
    {
        bool Have(uint wcid) => counts.GetValueOrDefault(wcid) > 0;
        if (book.Knows(recipe.Spell))
            return new Check(recipe, "learned", []);
        if (Have(recipe.Inscription))
            return new Check(recipe, "inscription-held", []);

        Supply[] remaining = Have(recipe.Prepared.Wcid) ? [recipe.Glyph]
            : Have(recipe.Infused.Wcid) ? [recipe.Ink, recipe.Glyph]
            : [recipe.Raw, Scarab, recipe.Ink, recipe.Glyph];
        var missing = remaining.Where(s => !Have(s.Wcid)).ToList();
        return new Check(recipe, missing.Count == 0 ? "materials-held" : "missing", missing);
    }
}
