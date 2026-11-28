using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Where a piece she owns is.</summary>
public enum ArmourPlace
{
    /// <summary>On her: a worn piece the set search keeps or takes off.</summary>
    Worn,

    /// <summary>In her packs.</summary>
    Pack,

    /// <summary>In the buff bot's bank (her book of it, <see cref="BankBook"/>).</summary>
    Koji,

    /// <summary>In a chest of her villa (<see cref="VillaArmourBook"/>).</summary>
    Villa,
}

/// <summary>One cantrip armour piece she owns and does not wear, wherever it is.</summary>
/// <param name="Piece">The piece with its appraisal; a banked piece's guid is her book's (<see cref="BankedPiece.Guid"/>).</param>
/// <param name="Place">Where it is.</param>
/// <param name="BankNumber">The bot's number for it, 0 unless banked.</param>
/// <param name="Chest">The chest that holds it, 0 unless in the villa.</param>
public sealed record OwnedArmour(GearCandidate Piece, ArmourPlace Place, int BankNumber = 0, uint Chest = 0)
{
    /// <summary>The guid her rules read it by.</summary>
    public uint Guid => Piece.Guid;

    /// <summary>The piece and where it is, for the log.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"'{Piece.Name}' {Place switch { ArmourPlace.Koji => $"with the bot #{BankNumber}", ArmourPlace.Villa => $"in the chest 0x{Chest:X8}", ArmourPlace.Worn => $"0x{Guid:X8} worn", _ => $"0x{Guid:X8} in her packs" }}");
}

/// <summary>
/// One view of the cantrip armour she owns: her packs, the buff bot's bank as her book records it (the bot's <c>held</c> list keeps the book true at each stop) and the villa's chests as last read. The wardrobe weighs a set
/// over it (<see cref="ArmourSetRule"/>). docs/session.md section 65, "The cantrip set".
/// </summary>
public static class ArmourStore
{
    /// <summary>
    /// True for a piece of body armour (armour or clothing that covers an outer part of the body, not a caster or jewellery) that the keep judge keeps for its cantrips: a useful (or unread) cantrip of Major or
    /// better (<see cref="CantripGrade.KeptOf"/>). A piece whose cantrips are all Minor is not kept for them (the owner, 2026-11-28: no Minor cantrip is kept).
    /// </summary>
    /// <param name="piece">The piece.</param>
    /// <param name="spellName">A spell's name by id.</param>
    /// <param name="judge">The judge of her cantrips (<see cref="CantripJudge.Of"/>: her skills live); null: <see cref="CantripJudge.Stateless"/>.</param>
    public static bool IsCantripArmour(GearCandidate piece, Func<uint, string?> spellName, CantripJudge? judge = null)
    {
        ArgumentNullException.ThrowIfNull(piece);
        ArgumentNullException.ThrowIfNull(spellName);
        return piece.Appraisal is { IsNotFound: false } a
            && GearScore.SlotOf(piece.ItemType, piece.Coverage, piece.ValidLocations) == GearSlot.Armour
            && (piece.Coverage & GearCoverage.Body) != 0
            && CantripGrade.KeptOf((judge ?? CantripJudge.Stateless).AllOf(a, spellName)).Any;
    }

    /// <summary>
    /// The merged view: the unworn cantrip armour in her packs (appraised; one unread is left out and counted in <paramref name="unread"/>), the banked pieces of her book that are cantrip armour, and the villa pieces
    /// <paramref name="villa"/> records that the chests' memory still lists.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="bank">Her book of the bot's bank.</param>
    /// <param name="villa">The villa's armour book.</param>
    /// <param name="spellName">A spell's name by id.</param>
    /// <param name="unread">The unworn armour pieces in her packs with no appraisal read.</param>
    public static List<OwnedArmour> View(GameState state, IEnumerable<BankedPiece> bank, VillaArmourBook villa, Func<uint, string?> spellName, out int unread)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(bank);
        ArgumentNullException.ThrowIfNull(villa);
        ArgumentNullException.ThrowIfNull(spellName);
        var judge = CantripJudge.Of(state);
        unread = 0;
        var view = new List<OwnedArmour>();
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        foreach (var g in guids)
        {
            if (!state.Objects.TryGet(g, out var o) || o is null || o.Weenie.WielderId is > 0 || state.Self.Inventory.Find(g).Kind == InventoryPlaceKind.Equipped)
            {
                continue;
            }

            var candidate = SelfEquipJudge.CandidateOf(state, o);
            if (GearScore.SlotOf(candidate.ItemType, candidate.Coverage, candidate.ValidLocations) != GearSlot.Armour || (candidate.Coverage & GearCoverage.Body) == 0)
            {
                continue;
            }

            if (candidate.Appraisal is not { IsNotFound: false })
            {
                unread++;
                continue;
            }

            if (IsCantripArmour(candidate, spellName, judge))
            {
                view.Add(new OwnedArmour(candidate, ArmourPlace.Pack));
            }
        }

        foreach (var p in bank)
        {
            var candidate = p.Candidate();
            if (IsCantripArmour(candidate, spellName, judge))
            {
                view.Add(new OwnedArmour(candidate, ArmourPlace.Koji, BankNumber: p.Number));
            }
        }

        foreach (var (chest, piece) in villa.Pieces(VillaChestMemory.For(state)))
        {
            if (IsCantripArmour(piece, spellName, judge))
            {
                view.Add(new OwnedArmour(piece, ArmourPlace.Villa, Chest: chest));
            }
        }

        return view;
    }

    /// <summary>
    /// Why the sale keeps a piece in her packs for a set, or null: while she wears a robe, a cantrip armour piece she could ever wear (no defence skill needed) that is among the best <see cref="ArmourSetRule.PerMask"/> of its
    /// ClothingPriority over everything she owns (<see cref="ArmourSetRule.Prune"/>; its lore is not asked, for her lore grows). The rest of its shape is sold. Read once a call of the returned function's first ask.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="spellName">A spell's name by id.</param>
    public static Func<uint, string?> Saves(GameState state, Func<uint, string?> spellName)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spellName);
        var kept = new Lazy<Dictionary<uint, string>>(() =>
        {
            if (ArmourSetRule.Robe(SelfEquipJudge.Worn(state)) is null)
            {
                return [];
            }

            var owned = View(state, spellName, out _).Where(p => KeepAsideRule.DefenceSkillNeeded(p.Piece.Appraisal) is null);
            return ArmourSetRule.Prune(owned, spellName, out _).Where(p => p.Place == ArmourPlace.Pack)
                .ToDictionary(p => p.Guid, p => string.Create(CultureInfo.InvariantCulture, $"saved for a full set of cantrip armour while she wears a robe: one of the best {ArmourSetRule.PerMask} pieces of its ClothingPriority 0x{p.Piece.Coverage:X} she owns"));
        });
        return guid => kept.Value.GetValueOrDefault(guid);
    }

    /// <summary>The view of the session as it stands (<see cref="BankBook.Shared"/>, the session's <see cref="VillaArmourBook"/>).</summary>
    /// <param name="state">The read model.</param>
    /// <param name="spellName">A spell's name by id.</param>
    /// <param name="unread">The unworn armour pieces in her packs with no appraisal read.</param>
    public static List<OwnedArmour> View(GameState state, Func<uint, string?> spellName, out int unread) =>
        View(state, BankBook.Shared.Pieces, VillaArmourBook.For(state), spellName, out unread);
}

/// <summary>The set rule's answer.</summary>
public enum ArmourSetKind
{
    /// <summary>Not weighed yet this session.</summary>
    None,

    /// <summary>What she owns and wears covers no full set of the parts the rule asks for.</summary>
    Incomplete,

    /// <summary>A full set is owned only with a piece no Arcane Lore she can reach lights (or one she cannot wield): it is not worn.</summary>
    Dark,

    /// <summary>No full set beats what she wears: she keeps it on.</summary>
    Keep,

    /// <summary>The best full set beats what she wears, and some of it is with the bot or in the villa: fetch it.</summary>
    Fetch,

    /// <summary>The best full set beats what she wears, and every piece is on her or in her packs: put it on.</summary>
    Wear,
}

/// <summary>The set rule's answer, with the pieces and the reason.</summary>
/// <param name="Kind">The answer.</param>
/// <param name="Pieces">The best set's pieces (worn ones included), for <see cref="ArmourSetKind.Keep"/>, <see cref="ArmourSetKind.Fetch"/> and <see cref="ArmourSetKind.Wear"/>; empty otherwise.</param>
/// <param name="TakeOff">The worn pieces the set takes off: the robe, and any other piece whose ClothingPriority it overlaps.</param>
/// <param name="Gain">The set's gain over what she wears, in percent of the hour.</param>
/// <param name="Why">The reason with the numbers: the chosen set and its runner-up with their scores.</param>
public sealed record ArmourSetPlan(ArmourSetKind Kind, IReadOnlyList<OwnedArmour> Pieces, IReadOnlyList<WornPiece> TakeOff, double Gain, string Why)
{
    /// <summary>No plan made yet this session.</summary>
    public static ArmourSetPlan None { get; } = new(ArmourSetKind.None, [], [], 0, "not weighed yet this session");

    /// <summary>The pieces of the set her Arcane Lore does not light yet but can reach (worn dark, lit later by a re-wield at that lore).</summary>
    public IReadOnlyList<OwnedArmour> Dark { get; init; } = [];

    /// <summary>The highest ItemDifficulty among <see cref="Dark"/>, 0 with none: the Arcane Lore the set wants.</summary>
    public int LoreWanted { get; init; }

    /// <summary>The answer as a token for the log: <c>wear (2 dark, lore wanted 265)</c> for a set worn before all its pieces light.</summary>
    public string Token => Kind switch
    {
        ArmourSetKind.None => "none",
        ArmourSetKind.Incomplete => "incomplete",
        ArmourSetKind.Dark => "dark",
        ArmourSetKind.Keep => "keep",
        ArmourSetKind.Fetch => "fetch" + DarkToken,
        _ => "wear" + DarkToken,
    };

    private string DarkToken => Dark.Count == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({Dark.Count} dark, lore wanted {LoreWanted})");

    /// <summary>True when the set beats what she wears and is to be worn (fetched first or not).</summary>
    public bool Wanted => Kind is ArmourSetKind.Fetch or ArmourSetKind.Wear;

    /// <summary>True when <paramref name="guid"/> is a piece of a wanted set: it is never banked or stored.</summary>
    /// <param name="guid">The item (a banked piece's book guid too).</param>
    public bool Holds(uint guid) => Wanted && Pieces.Any(p => p.Guid == guid);

    /// <summary>The wanted set's pieces at <paramref name="place"/>.</summary>
    /// <param name="place">Where.</param>
    public IEnumerable<OwnedArmour> At(ArmourPlace place) => Wanted ? Pieces.Where(p => p.Place == place) : [];

    /// <summary>The plan as a log line.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"armour set: {Token}: {Why}");
}

/// <summary>
/// The whole-set search (docs/session.md section 65, "The cantrip set"; the owner's armour rule in docs/autopilot-rules.md). The single-piece judge (<see cref="WearScore.Judge"/>) takes off every worn piece a candidate
/// overlaps, so a robe or another piece over many parts is beaten only by one piece; a suit of separate pieces never wins piece by piece. This rule searches combinations.
/// <list type="bullet">
/// <item><b>The pool:</b> the cantrip armour of the merged view (<see cref="ArmourStore"/>), and the armour she wears. While she wears a robe (<see cref="IsRobe"/>) the owner's rule holds: the robe stays until a full set of cantrip
/// armour beats it, so the pool's worn pieces are only the cantrip pieces clear of the robe, and the set must cover every outer part of the body (<see cref="GearCoverage.Body"/>). Otherwise the set must cover every part her worn
/// armour covers, so no part goes bare.</item>
/// <item><b>Legal:</b> no two pieces share a ClothingPriority bit (ACE refuses a clothing piece over any worn one it overlaps: <c>Creature.GetEquippedClothingArmor</c>, Creature_Equipment.cs:86-89 @95ef426d), each wieldable,
/// and each lit for her now or dark only for an Arcane Lore she can reach (<see cref="LoreCeiling"/>); a piece that needs a defence skill is out (the sale's). A set with dark pieces is judged as if they were lit (her lore
/// at the set's highest ItemDifficulty: the cantrips count, the armour, burden and load terms are the same), for she will light them or replace them.</item>
/// <item><b>Bounded and deterministic:</b> the pool is pruned to the best <see cref="PerMask"/> pieces of each ClothingPriority (a piece with a great cantrip and a worn piece are never pruned), ranked by great cantrips, then
/// cantrips, then armour level, then guid; the search then takes every exact cover, lowest open part first, up to <see cref="MaxSets"/>.</item>
/// <item><b>Scored</b> by the wear pick's own set score (<see cref="WearScore.JudgeSet"/>: the damage factor over the ground's damage types, the top cantrip of each family, burden and load, the great cantrips first) against
/// what she wears; the best set is swapped in only when that verdict says better, which needs the swap margin unless the great or core cantrips decide, by name. The chosen set and its runner-up are logged with their gains.</item>
/// </list>
/// Pure.
/// </summary>
public static class ArmourSetRule
{
    /// <summary>
    /// The coverage that makes a worn piece a robe: the outer chest, abdomen, upper legs and lower legs at once (ACE <c>CoverageMask</c> OuterwearChest 0x400, OuterwearAbdomen 0x800, OuterwearUpperLegs 0x100,
    /// OuterwearLowerLegs 0x200; ACE.Entity/Enum/CoverageMask.cs).
    /// </summary>
    public const uint RobeCoverage = 0xF00;

    /// <summary>The most full sets the search judges: a bound on the work (a search that reaches it says so).</summary>
    public const int MaxSets = 256;

    /// <summary>The pieces of one ClothingPriority the search keeps before it runs.</summary>
    public const int PerMask = 3;

    /// <summary>True for a worn robe (<see cref="RobeCoverage"/>).</summary>
    /// <param name="piece">A worn piece.</param>
    public static bool IsRobe(WornPiece piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        return (piece.ItemType & SelfEquipJudge.CasterType) == 0 && (GearCoverage.OfWorn(piece.Coverage, piece.Location) & RobeCoverage) == RobeCoverage;
    }

    /// <summary>The robe she wears, or null.</summary>
    /// <param name="worn">The pieces she wears.</param>
    public static WornPiece? Robe(IReadOnlyList<WornPiece> worn)
    {
        ArgumentNullException.ThrowIfNull(worn);
        return worn.FirstOrDefault(IsRobe);
    }

    /// <summary>
    /// The most Arcane Lore she can ever reach by experience, or null when it is not read: her lore on her own now (<see cref="StandingLore.OwnOf"/>) plus the ranks left to the top of her class's XpTable list (ACE
    /// <c>CreatureSkill.IsMaxRank</c>, CreatureSkill.cs:124-133 @95ef426d: no rank is bought past the list's last). An untrained lore buys no rank: its ceiling is where it stands. Her Focus rising later is not counted, so
    /// the ceiling is never over what she reaches; each visit reads it again.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="table">The XpTable, or null when not read.</param>
    /// <param name="standing">Her Arcane Lore on her own now, or null when not read.</param>
    /// <param name="why">The reading in words.</param>
    public static int? LoreCeiling(PlayerQualities q, XpTableData? table, int? standing, out string why)
    {
        ArgumentNullException.ThrowIfNull(q);
        var c = CultureInfo.InvariantCulture;
        if (standing is not { } now)
        {
            why = "her Arcane Lore is not read";
            return null;
        }

        if (!q.TryGetSkill(MageTemplate.ArcaneLore, out var skill) || skill.AdvancementClass < SkillRules.TrainedClass)
        {
            why = string.Create(c, $"Arcane Lore {now}, untrained: no rank can be bought");
            return now;
        }

        if (table is null)
        {
            why = "the XpTable is not read";
            return null;
        }

        var list = skill.AdvancementClass >= SkillRules.SpecializedClass ? table.SpecializedSkillXpList : table.TrainedSkillXpList;
        var left = Math.Max(0, list.Count - 1 - (int)skill.Ranks);
        why = string.Create(c, $"Arcane Lore {now} on her own plus the {left} rank(s) left to its cap {list.Count - 1} (ranks {skill.Ranks})");
        return now + left;
    }

    /// <summary>The rule's answer (see the class).</summary>
    /// <param name="owned">The merged view: the cantrip armour she owns and does not wear.</param>
    /// <param name="worn">The pieces she wears.</param>
    /// <param name="context">Her numbers and the ground.</param>
    /// <param name="terms">The wear pick's terms.</param>
    /// <param name="loreCeiling">The most Arcane Lore she can reach (<see cref="LoreCeiling"/>), or null when not read: then a piece dark for her lore counts as one she cannot light.</param>
    public static ArmourSetPlan Plan(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, WearTerms terms, int? loreCeiling = null)
    {
        ArgumentNullException.ThrowIfNull(owned);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(terms);
        var c = CultureInfo.InvariantCulture;
        var robe = Robe(worn);
        var robeMask = robe is null ? 0u : GearCoverage.OfWorn(robe.Coverage, robe.Location);
        var wornArmour = worn.Where(w => (w.ItemType & SelfEquipJudge.CasterType) == 0 && (GearCoverage.OfWorn(w.Coverage, w.Location) & GearCoverage.Body) != 0).ToList();
        var wornPool = wornArmour
            .Where(w => w != robe && (robe is null || ((GearCoverage.OfWorn(w.Coverage, w.Location) & robeMask) == 0 && IsCantripArmour(w, context.SpellName))))
            .Select(w => new OwnedArmour(new GearCandidate(w.Guid, w.Name, w.ItemType, w.Location, GearCoverage.OfWorn(w.Coverage, w.Location), 0, w.Appraisal), ArmourPlace.Worn))
            .ToList();
        var wornCover = wornArmour.Aggregate(0u, (m, w) => m | (GearCoverage.OfWorn(w.Coverage, w.Location) & GearCoverage.Body));
        var needed = robe is not null || wornCover == 0 ? GearCoverage.Body : wornCover;
        var why = robe is null ? string.Create(c, $"the parts her armour covers now ({GearFloor.PartNames(needed)})") : $"every outer part: she wears '{robe.Name}' until a full set of cantrip armour beats it";

        var lit = new List<OwnedArmour>(wornPool);
        var dark = new List<(OwnedArmour Piece, string Why)>();
        var reachable = new Dictionary<uint, int>(); // a piece dark for her lore alone, by guid, with its ItemDifficulty, within the lore she can reach
        foreach (var p in owned)
        {
            var a = p.Piece.Appraisal!;
            if (KeepAsideRule.DefenceSkillNeeded(a) is { } defence)
            {
                dark.Add((p, defence));
            }
            else if (SelfEquipJudge.WieldUnmet(a, context.Skills) is { } wield)
            {
                dark.Add((p, wield));
            }
            else if (SelfEquipJudge.ActivationUnmet(a, context.Skills) is { } unmet)
            {
                // ACE reads the current Arcane Lore against the ItemDifficulty at the wield (CheckUseRequirements, WorldObject_Use.cs:203-210 @95ef426d): a piece short of lore alone is possible when the lore is in reach
                if (SelfEquipJudge.LoreShort(a, context.Skills, out var lore, out var difficulty) is not null && SelfEquipJudge.ActivationUnmet(a, SelfEquipJudge.WithLore(context.Skills, lore, difficulty)) is null
                    && loreCeiling is { } ceiling && difficulty <= ceiling)
                {
                    reachable[p.Guid] = difficulty;
                    lit.Add(p);
                }
                else
                {
                    dark.Add((p, loreCeiling is null ? unmet + " (the lore she can reach is not read)" : unmet + string.Create(c, $" (the most Arcane Lore she can reach is {loreCeiling})")));
                }
            }
            else
            {
                lit.Add(p);
            }
        }

        var pool = Prune(lit, context.SpellName, out var pruned);
        var sets = new List<List<OwnedArmour>>();
        Covers(pool, needed, 0, [], sets);
        if (sets.Count == 0)
        {
            var any = new List<List<OwnedArmour>>();
            Covers(Prune([.. lit, .. dark.Select(d => d.Piece)], context.SpellName, out _), needed, 0, [], any);
            if (any.Count > 0)
            {
                var blocked = dark.Where(d => any[0].Contains(d.Piece)).Select(d => $"{d.Piece}: {d.Why}");
                return new ArmourSetPlan(ArmourSetKind.Dark, [], [], 0, string.Create(c, $"a full set for {why} needs a piece she can never light or wear as she is ({string.Join("; ", blocked)})"));
            }

            var union = lit.Concat(dark.Select(d => d.Piece)).Aggregate(0u, (m, p) => m | (p.Piece.Coverage & GearCoverage.Body));
            var missing = needed & ~union;
            return new ArmourSetPlan(ArmourSetKind.Incomplete, [], [], 0, missing != 0
                ? string.Create(c, $"no full set for {why}: {owned.Count} cantrip armour piece(s) owned ({Count(owned)}) leave {GearFloor.PartNames(missing)} uncovered")
                : string.Create(c, $"no full set for {why}: {owned.Count} cantrip armour piece(s) owned ({Count(owned)}) cover every part, but no set of them fits together without two pieces on one part"));
        }

        int LoreOf(List<OwnedArmour> set) => set.Select(p => reachable.GetValueOrDefault(p.Guid)).DefaultIfEmpty(0).Max();
        GearContext AsIfLit(List<OwnedArmour> set) =>
            LoreOf(set) is var want and > 0 ? context with { Skills = SelfEquipJudge.WithLore(context.Skills, context.Skills.Current(MageTemplate.ArcaneLore) ?? 0, want) } : context;
        var judged = sets
            .Select(s => (Set: s, Pick: WearScore.JudgeSet([.. s.Select(p => p.Piece)], worn, AsIfLit(s), terms)))
            .OrderByDescending(x => x.Pick, Comparer<ArmourSetPick>.Create((a, b) => a.CompareTo(b)))
            .ThenBy(x => x.Set.Count(p => reachable.ContainsKey(p.Guid)))
            .ThenBy(x => string.Join(",", x.Set.Select(p => p.Guid.ToString("X8", c))), StringComparer.Ordinal)
            .ToList();
        var (pieces, verdict) = judged[0];
        string Scored((List<OwnedArmour> Set, ArmourSetPick Pick) x) => string.Create(c, $"[{string.Join(", ", x.Set)}] great {string.Join("/", x.Pick.Great)} cantrips {x.Pick.Cantrips:0.###} gain {x.Pick.Gain:0.###}");
        var searched = string.Create(c, $"{sets.Count} full set(s){(sets.Count >= MaxSets ? $" (the search stopped at {MaxSets})" : string.Empty)} for {why}; {pool.Count} piece(s) searched, {pruned} pruned at {PerMask} a ClothingPriority");
        var runnerUp = judged.Count > 1 ? "; runner-up " + Scored(judged[1]) : "; no runner-up";
        var lead = string.Create(c, $"{searched}; chosen {Scored(judged[0])}{runnerUp}");
        var fresh = pieces.Count(p => p.Place != ArmourPlace.Worn);
        if (!verdict.Better || fresh == 0)
        {
            return new ArmourSetPlan(ArmourSetKind.Keep, pieces, [], verdict.Gain, lead + ": what she wears stays: " + verdict.Why);
        }

        var darkPieces = pieces.Where(p => reachable.ContainsKey(p.Guid)).ToList();
        var loreWanted = LoreOf(pieces);
        var darkWhy = darkPieces.Count == 0 ? string.Empty : string.Create(c, $" (judged as if lit: {darkPieces.Count} piece(s) wait on Arcane Lore {loreWanted}, within the {loreCeiling} she can reach: {string.Join(", ", darkPieces)})");
        var away = pieces.Count(p => p.Place is ArmourPlace.Koji or ArmourPlace.Villa);
        return (away == 0
            ? new ArmourSetPlan(ArmourSetKind.Wear, pieces, verdict.Displaced, verdict.Gain, lead + ": it beats what she wears" + darkWhy + ", every piece on her or in her packs: " + verdict.Why)
            : new ArmourSetPlan(ArmourSetKind.Fetch, pieces, verdict.Displaced, verdict.Gain, string.Create(c, $"{lead}: it beats what she wears{darkWhy}; {away} piece(s) to fetch ({pieces.Count(p => p.Place == ArmourPlace.Koji)} from the bot, {pieces.Count(p => p.Place == ArmourPlace.Villa)} from the villa): {verdict.Why}")))
            with { Dark = darkPieces, LoreWanted = loreWanted };
    }

    /// <summary>True for a worn piece that is cantrip armour (its appraisal read).</summary>
    private static bool IsCantripArmour(WornPiece w, Func<uint, string?> spellName) =>
        ArmourStore.IsCantripArmour(new GearCandidate(w.Guid, w.Name, w.ItemType, w.Location, GearCoverage.OfWorn(w.Coverage, w.Location), 0, w.Appraisal), spellName);

    private static string Count(IReadOnlyList<OwnedArmour> owned) => string.Create(CultureInfo.InvariantCulture, $"{owned.Count(p => p.Place == ArmourPlace.Pack)} in her packs, {owned.Count(p => p.Place == ArmourPlace.Koji)} with the bot, {owned.Count(p => p.Place == ArmourPlace.Villa)} in the villa");

    /// <summary>
    /// The pool kept for the search, and the pieces the sale saves for a set (<see cref="ArmourStore.Saves"/>): per ClothingPriority, every worn piece and every piece with a great cantrip, then the best others up to <see cref="PerMask"/> by great cantrips, cantrips, armour level and guid; ordered by
    /// ClothingPriority and that rank, so the search is the same for the same pieces.
    /// </summary>
    public static List<OwnedArmour> Prune(IEnumerable<OwnedArmour> pieces, Func<uint, string?> spellName, out int pruned)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        ArgumentNullException.ThrowIfNull(spellName);
        var kept = new List<OwnedArmour>();
        var all = pieces.DistinctBy(p => p.Guid).ToList();
        foreach (var group in all.GroupBy(p => p.Piece.Coverage).OrderBy(g => g.Key))
        {
            var ranked = group
                .OrderByDescending(p => p.Place == ArmourPlace.Worn)
                .ThenByDescending(p => Cantrips(p, spellName, great: true))
                .ThenByDescending(p => Cantrips(p, spellName, great: false))
                .ThenByDescending(p => ArmourBase.Level(p.Piece.Appraisal!))
                .ThenBy(p => p.Guid)
                .ToList();
            var n = 0;
            foreach (var p in ranked)
            {
                if (p.Place == ArmourPlace.Worn || Cantrips(p, spellName, great: true) > 0 || n < PerMask)
                {
                    kept.Add(p);
                    n++;
                }
            }
        }

        pruned = all.Count - kept.Count;
        return kept;
    }

    /// <summary>The cantrips of a piece (Major or better alone when <paramref name="great"/>), by their names.</summary>
    private static int Cantrips(OwnedArmour p, Func<uint, string?> spellName, bool great) =>
        p.Piece.Appraisal!.Spells.Count(id => spellName(id) is { } name && WearScore.IsCantrip(name) && (!great || !name.StartsWith("Minor ", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Every way <paramref name="pieces"/> cover <paramref name="needed"/> with no two sharing a ClothingPriority bit, the lowest open part first; at most <see cref="MaxSets"/>.</summary>
    private static void Covers(IReadOnlyList<OwnedArmour> pieces, uint needed, uint taken, List<OwnedArmour> chosen, List<List<OwnedArmour>> found)
    {
        if (found.Count >= MaxSets)
        {
            return;
        }

        var open = needed & ~taken;
        if (open == 0)
        {
            found.Add([.. chosen]);
            return;
        }

        var part = open & (~open + 1);
        foreach (var p in pieces)
        {
            var mask = p.Piece.Coverage;
            if ((mask & part) == 0 || (mask & taken) != 0)
            {
                continue;
            }

            chosen.Add(p);
            Covers(pieces, needed, taken | mask, chosen, found);
            chosen.RemoveAt(chosen.Count - 1);
        }
    }
}

/// <summary>What the armour rule did at a stop, for the HUD's story.</summary>
public enum ArmourStoreEventKind
{
    /// <summary>Pieces left with the buff bot.</summary>
    Banked,

    /// <summary>Pieces put in the villa's chests.</summary>
    Stored,

    /// <summary>The set's pieces taken back from the buff bot.</summary>
    FetchedFromBot,

    /// <summary>The set's pieces taken out of the villa's chests.</summary>
    FetchedFromVilla,

    /// <summary>The full set put on in the robe's place.</summary>
    SetWorn,

    /// <summary>The swap failed and the robe went back on.</summary>
    SwapFailed,
}

/// <summary>One thing the armour rule did, with its count.</summary>
/// <param name="Kind">What.</param>
/// <param name="Count">How many pieces.</param>
/// <param name="Dark">Of a set put on, the pieces that wait on her Arcane Lore; 0 otherwise.</param>
public readonly record struct ArmourStoreEvent(ArmourStoreEventKind Kind, int Count, int Dark = 0);

/// <summary>
/// The session's armour plan (made at the town visit's equip pass, where the wear pick's terms are; read by the bot's bank and the villa's storage trip on the same trip) and the events its stops wrote for the HUD's story.
/// </summary>
public sealed class ArmourSetMemory
{
    private static readonly ConditionalWeakTable<GameState, ArmourSetMemory> PerSession = new();
    private readonly List<ArmourStoreEvent> _events = [];

    /// <summary>The memory of the session behind <paramref name="state"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static ArmourSetMemory For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>The last plan.</summary>
    public ArmourSetPlan Plan { get; set; } = ArmourSetPlan.None;

    /// <summary>Notes an event (a count of 0 is not noted).</summary>
    /// <param name="kind">What.</param>
    /// <param name="count">How many pieces.</param>
    /// <param name="dark">Of a set put on, the pieces that wait on her Arcane Lore.</param>
    public void Note(ArmourStoreEventKind kind, int count, int dark = 0)
    {
        if (count > 0)
        {
            _events.Add(new ArmourStoreEvent(kind, count, dark));
        }
    }

    /// <summary>The events since the last call.</summary>
    public IReadOnlyList<ArmourStoreEvent> TakeEvents()
    {
        if (_events.Count == 0)
        {
            return [];
        }

        var taken = _events.ToList();
        _events.Clear();
        return taken;
    }
}
