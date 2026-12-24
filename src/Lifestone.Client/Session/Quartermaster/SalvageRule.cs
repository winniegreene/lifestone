using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>The <c>salvage</c> word of her settings file.</summary>
public enum SalvageMode : byte
{
    /// <summary>She salvages nothing: her loot, sale and bank are as without this rule.</summary>
    Off,

    /// <summary>She logs what she would salvage, and does none of it.</summary>
    Report,

    /// <summary>She salvages.</summary>
    On,
}

/// <summary>One material's line of <c>[Salvage]</c>: the lowest workmanship worth salvaging and the full bags to gather.</summary>
public sealed record SalvageWant(int MinWorkmanship, int FullBags, int LowerBags = 0)
{
    internal IEnumerable<SalvageBand> Bands
    {
        get
        {
            yield return new(MinWorkmanship, FullBags, LowerBags > 0);
            if (LowerBags > 0) yield return new(4, LowerBags, true);
        }
    }
}

// Only a split goal counts finished bags by quality. Preserve the ordinary single-goal
// accounting for existing profiles, including bags saved before their input floor changed.
internal readonly record struct SalvageBand(int Minimum, int Target, bool Split)
{
    internal bool Takes(float? work) => work >= Minimum && work <= 10 && MatchesBag(work);
    internal bool MatchesBag(float? work) => !Split || (Minimum == 4 ? work is >= 4 and < 8 : work is >= 8 and <= 10);
    internal string Label(string material) => !Split ? material : material + (Minimum == 4 ? " WM4–7" : " WM8+");
}

/// <summary>
/// One press of the salvage window: the part bags first, so their units go into the new bag, then the items. One material a press.
/// </summary>
/// <param name="Material">The material.</param>
/// <param name="PartBags">The carried part bags to pour in; their units never pass a full bag, which ACE would lose.</param>
/// <param name="Items">The items, the best workmanship first.</param>
/// <param name="Units">The units the press gives at least: the part bags' and each item's by her Salvaging.</param>
public sealed record SalvagePress(SalvageMaterial Material, IReadOnlyList<uint> PartBags, IReadOnlyList<uint> Items, int Units)
{
    internal SalvageBand Band { get; init; }

    /// <summary>Everything the window takes, in order.</summary>
    public IReadOnlyList<uint> Listed => [.. PartBags, .. Items];
}

/// <summary>
/// What she salvages this session (docs/autopilot-rules.md, "Gear and supplies"), and the questions the loot, the sale, the bank and the villa ask of it. The autopilot states her settings file's word and materials every frame;
/// without that it is <see cref="SalvageMode.Off"/>.
/// </summary>
public sealed class SalvageGoals
{
    internal SalvageLedger Ledger { get; } = new();

    internal bool Protects(GameState state, WorldObject item) =>
        Acting && TakesHeld(state, item) || Keeps(state, item) is not null;

    private static readonly ConditionalWeakTable<GameState, SalvageGoals> PerSession = new();
    private static readonly IReadOnlyDictionary<uint, SalvageWant> Nothing = ImmutableDictionary<uint, SalvageWant>.Empty;

    private SalvageGoals()
    {
    }

    /// <summary>The goals of a session, made on first use, off.</summary>
    /// <param name="state">The session's read model.</param>
    public static SalvageGoals For(GameState state) => PerSession.GetValue(state ?? throw new ArgumentNullException(nameof(state)), static _ => new SalvageGoals());

    /// <summary>The settings file's <c>salvage</c> word.</summary>
    public SalvageMode Mode { get; private set; }

    /// <summary>The materials of <c>[Salvage]</c> by ACE's material id.</summary>
    public IReadOnlyDictionary<uint, SalvageWant> Wants { get; private set; } = Nothing;

    /// <summary>The word in force at her level: <see cref="SalvageMode.Off"/> under <paramref name="fromLevel"/>, a level not yet read (0) included.</summary>
    /// <param name="mode">The settings file's word.</param>
    /// <param name="fromLevel">The settings file's <c>salvage_from_level</c>.</param>
    /// <param name="level">Her level.</param>
    public static SalvageMode ModeAt(SalvageMode mode, int fromLevel, int level) => level >= fromLevel || fromLevel <= 1 ? mode : SalvageMode.Off;

    /// <summary>States the word and the materials in force.</summary>
    /// <param name="mode">The word.</param>
    /// <param name="wants">The materials.</param>
    public void State(SalvageMode mode, IReadOnlyDictionary<uint, SalvageWant> wants)
    {
        Mode = mode;
        Wants = wants ?? Nothing;
    }

    /// <summary>The salvage window of the host, or null: the step then sends the salvage itself.</summary>
    public ISalvageWindow? Window { get; set; }

    /// <summary>When the pack was last read for a press (<see cref="SalvageRun.ReadSeconds"/>).</summary>
    internal double ReadAt { get; set; } = double.NegativeInfinity;

    /// <summary>When a press may be tried again after a set-aside.</summary>
    internal double RetryAt { get; set; } = double.NegativeInfinity;

    /// <summary>The items report mode has named.</summary>
    internal HashSet<uint> Reported { get; } = [];

    /// <summary>True when the pack is due a read for a press: watching, past any set-aside, and <see cref="SalvageRun.ReadSeconds"/> since the last.</summary>
    /// <param name="clock">The session's clock.</param>
    public bool Due(double clock) => Watching && clock >= RetryAt && clock - ReadAt >= SalvageRun.ReadSeconds;

    /// <summary>True when the word is not off and a material is listed.</summary>
    public bool Watching => Mode != SalvageMode.Off && Wants.Count > 0;

    /// <summary>True when she salvages, not only logs.</summary>
    public bool Acting => Mode == SalvageMode.On && Wants.Count > 0;

    /// <summary>True while the material is listed and she has fewer full bags of it than its number.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="material">ACE's material id.</param>
    public bool Open(GameState state, uint material) => Watching && Wants.TryGetValue(material, out var want) &&
        want.Bands.Any(b => Remaining(state, material, want, b) > 0);

    private static int Remaining(GameState state, uint material, SalvageWant want, SalvageBand band)
    {
        var remaining = band.Target - FullBags(state, material, band);
        // Unpaired bank and villa records have no workmanship. They count once toward
        // the combined limit, never as evidence for either particular quality.
        if (band.Split && !Scenarios.WrenOffice.Paired(state))
            remaining = Math.Min(remaining, want.FullBags + want.LowerBags - FullBags(state, material));
        return remaining;
    }

    /// <summary>True when the word is not off, a listed material is short of bags and she carries no Ust: a town visit buys one.</summary>
    /// <param name="state">The read model.</param>
    public bool WantsUst(GameState state) => Watching && HeldUst(state) == 0 && Wants.Keys.Any(m => Open(state, m));

    /// <summary>True when an item of this material and workmanship is one to salvage now: a listed material still open, and the workmanship at or over its line.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="material">ACE's material id, 0 for none.</param>
    /// <param name="workmanship">The item's workmanship, or null.</param>
    public bool Takes(GameState state, uint material, float? workmanship) =>
        Watching && Wants.TryGetValue(material, out var want) &&
        want.Bands.Any(b => b.Takes(workmanship) && Remaining(state, material, want, b) > 0);

    /// <summary>True when a held object is one to salvage (<see cref="Takes"/>): an item of a material, not a bag, not retained and not worn. Whether the sale would sell it is the caller's (<see cref="SaleVerdict"/>).</summary>
    /// <param name="state">The read model.</param>
    /// <param name="o">The object.</param>
    public bool TakesHeld(GameState state, WorldObject o)
    {
        ArgumentNullException.ThrowIfNull(o);
        return (o.ItemType & (SalvageRules.TinkeringMaterialType | SalvageRules.TinkeringToolType)) == 0
            && o.WielderId is not > 0
            && !VendorStock.Retained(o, null)
            && Takes(state, SalvageRules.MaterialOf(o), o.Weenie.Workmanship);
    }

    /// <summary>The row of an item she salvages in place of selling it.</summary>
    public const string HeldRow = "salvage-held";

    /// <summary>
    /// The rule book's row that keeps an item for her salvage (docs/pack-rules.md, "The table"), with why, or null. Her Ust always; only while salvage acts: the bags of the listed materials, and, with the Ust held, an item to salvage.
    /// The last row stands only on an item the sale would sell (<see cref="SaleVerdict.Of"/>).
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="o">The object.</param>
    public (string Rule, string Why)? Keeps(GameState state, WorldObject o)
    {
        ArgumentNullException.ThrowIfNull(o);
        var wcid = o.Weenie.WeenieClassId;
        if (wcid == SalvageMaterials.UstWcid)
        {
            return ("salvage-ust", "her salvage tool"); // whatever the word and the level: she never sells or drops it (the owner, 2026-12-16)
        }

        if (!Acting)
        {
            return null;
        }

        if (SalvageMaterials.All.FirstOrDefault(m => m.BagWcid == wcid) is { } bag && Wants.ContainsKey(bag.Id))
        {
            return ("salvage-bag", bag.Name + " salvage");
        }

        return TakesHeld(state, o) && HeldUst(state) != 0
            ? (HeldRow, SalvageMaterials.ById(SalvageRules.MaterialOf(o))!.Name + " to salvage")
            : null;
    }

    /// <summary>True for a full bag of a listed material while salvage acts: the bank and the villa take it (docs/autopilot-rules.md, "Gear and supplies"). A part bag stays with her to be filled.</summary>
    /// <param name="o">The object.</param>
    public bool StoresBag(WorldObject o)
    {
        ArgumentNullException.ThrowIfNull(o);
        return Acting
            && (o.ItemType & SalvageRules.TinkeringMaterialType) != 0
            && (o.Weenie.Structure ?? 0) >= SalvageMaterials.BagUnits
            && SalvageMaterials.All.Any(m => m.BagWcid == o.Weenie.WeenieClassId && Wants.ContainsKey(m.Id));
    }

    /// <summary>The full bags in her packs that wait for the bank or the villa (<see cref="StoresBag"/>).</summary>
    /// <param name="state">The read model.</param>
    public int BagsToStore(GameState state)
    {
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        return guids.Count(g => state.Objects.TryGet(g, out var o) && StoresBag(o!));
    }

    /// <summary>The full bags of a material she has: in her packs, with the buff bot and in the villa's chests.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="material">ACE's material id.</param>
    /// <param name="bank">Her bank's pieces; null is the session's book.</param>
    public static int FullBags(GameState state, uint material, IReadOnlyCollection<BankedPiece>? bank = null) =>
        FullBags(state, material, default, bank);

    internal static int FullBags(GameState state, uint material, SalvageBand band, IReadOnlyCollection<BankedPiece>? bank = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (SalvageMaterials.ById(material) is not { } m)
        {
            return 0;
        }

        var bags = HeldBags(state, material, band).Where(b => b.Units >= SalvageMaterials.BagUnits);
        if (Scenarios.WrenOffice.Paired(state))
            return Scenarios.WrenOffice.CountBags(bags.Select(b => b.Guid), material, Scenarios.WrenOffice.Read("bags"), band);

        var held = bags.Count();
        if (band.Split) return held;
        var banked = (bank ?? BankBook.Shared.Pieces).Count(p => p.Wcid == m.BagWcid && FullByName(p.Name));
        var villa = VillaChestMemory.For(state).Everything().Count(t => t.Wcid == m.BagWcid && FullByName(t.Name));
        return held + banked + villa;
    }

    /// <summary>
    /// True for a bag whose name does not tell of fewer than a full bag's units: ACE names a bag <c>Salvage (N)</c>, and the bot's list and a chest's view give no more. Only full bags are banked or stored by her.
    /// </summary>
    /// <param name="name">The bag's name.</param>
    public static bool FullByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var open = name.LastIndexOf('(');
        var close = name.LastIndexOf(')');
        return open < 0 || close <= open || !int.TryParse(name.AsSpan(open + 1, close - open - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var units) || units >= SalvageMaterials.BagUnits;
    }

    /// <summary>The bags of a material in her packs, with their units, the fullest first.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="material">ACE's material id.</param>
    public static IReadOnlyList<(uint Guid, int Units)> HeldBags(GameState state, uint material) =>
        HeldBags(state, material, default);

    internal static IReadOnlyList<(uint Guid, int Units)> HeldBags(GameState state, uint material, SalvageBand band)
    {
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        return [.. guids
            .Select(g => state.Objects.TryGet(g, out var o) ? o : null)
            .Where(o => o is not null && (o.ItemType & SalvageRules.TinkeringMaterialType) != 0 && SalvageRules.MaterialOf(o) == material
                && band.MatchesBag(o.Weenie.Workmanship))
            .DistinctBy(o => o!.Guid)
            .Select(o => (o!.Guid, Units: (int)(o.Weenie.Structure ?? 0)))
            .OrderByDescending(b => b.Units)
            .ThenBy(b => b.Guid)];
    }

    /// <summary>The Ust in her packs, or 0.</summary>
    /// <param name="state">The read model.</param>
    public static uint HeldUst(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        return guids.FirstOrDefault(g => state.Objects.TryGet(g, out var o) && o!.Weenie.WeenieClassId == SalvageMaterials.UstWcid);
    }

    /// <summary>
    /// The next press over the items held for salvage, or null when there is none: the first listed material that has items and is short of bags. It takes only as many items as fill the bags still wanted.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="candidates">The items the sale would sell that she salvages.</param>
    public SalvagePress? NextPress(GameState state, IReadOnlyCollection<uint> candidates)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(candidates);
        var skill = SalvageMaterials.SkillOf(state.Self.Qualities);
        var augs = state.Self.Qualities.Ints.TryGetValue(SalvageMaterials.AugmentationBonusProperty, out var a) ? a : 0;
        foreach (var (material, want) in Wants.OrderBy(w => w.Key))
        foreach (var band in want.Bands)
        {
            var short_ = Remaining(state, material, want, band);
            if (short_ <= 0 || SalvageMaterials.ById(material) is not { } m)
            {
                continue;
            }

            var items = candidates
                .Select(g => state.Objects.TryGet(g, out var o) ? o : null)
                .Where(o => o is not null && SalvageRules.MaterialOf(o) == material && band.Takes(o.Weenie.Workmanship)
                    && (o.ItemType & (SalvageRules.TinkeringMaterialType | SalvageRules.TinkeringToolType)) == 0)
                .Select(o => o!)
                .OrderByDescending(o => o.Weenie.Workmanship ?? 0f)
                .ThenBy(o => o.Guid)
                .ToList();
            if (items.Count == 0)
            {
                continue;
            }

            var units = 0;
            var parts = new List<uint>();
            foreach (var bag in HeldBags(state, material, band).Where(b => b.Units < SalvageMaterials.BagUnits))
            {
                // A legacy WM8-only profile may be restored while a lower partial is still carried.
                if (!band.Split && material is 23 or 64 && band.Minimum >= 8 &&
                    (!state.Objects.TryGet(bag.Guid, out var part) || part.Weenie.Workmanship is not (>= 8 and <= 10))) continue;
                if (units + bag.Units <= SalvageMaterials.BagUnits)
                {
                    parts.Add(bag.Guid);
                    units += bag.Units;
                }
            }

            var needed = short_ * SalvageMaterials.BagUnits;
            var taken = new List<uint>();
            foreach (var item in items)
            {
                if (units >= needed)
                {
                    break;
                }

                taken.Add(item.Guid);
                units += SalvageMaterials.CalcNumUnits(skill, item.Weenie.Workmanship ?? 1f, augs) * Math.Max(1, (int)(item.StackSize ?? 1));
            }

            return new SalvagePress(m, parts, taken, units) { Band = band };
        }

        return null;
    }
}
