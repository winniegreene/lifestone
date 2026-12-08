using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Why the keep holds a piece: the first rule that names it.</summary>
public enum GearKeepReason
{
    /// <summary>In the outfit for the ground she sets off for.</summary>
    Worn,

    /// <summary>In the outfit of one of the next two grounds of her ladder.</summary>
    NextGround,

    /// <summary>In the outfit she would wear at the lore she reaches (the reach profile).</summary>
    Growth,

    /// <summary>The best piece of a line a planned job names (the Atlan wand's Alchemy).</summary>
    Utility,

    /// <summary>Pinned, kept by an order, or a quest material: held, never ranked, never let go.</summary>
    Held,
}

/// <summary>The let-go order's classes, the first let go first.</summary>
public enum GearLetGo
{
    /// <summary>It can never light for her as she is built.</summary>
    NeverLights,

    /// <summary>Another piece of its shape is at least as good on every line, armour, light and burden.</summary>
    Dominated,

    /// <summary>It adds nothing to any outfit she plans.</summary>
    WorthZero,

    /// <summary>It serves a job's line, and no planned job names that line now.</summary>
    UtilityEnded,

    /// <summary>It waits on her lore: the lowest gain per point of lore first.</summary>
    Growth,

    /// <summary>The lowest worth first; a utility piece ranks under every positive worth.</summary>
    Worth,
}

/// <summary>A job that names a line the keep holds the best piece of.</summary>
/// <param name="Skill">The skill its roll needs (ACE's skill id).</param>
/// <param name="Name">The job, for the log.</param>
public sealed record GearKeepJob(uint Skill, string Name);

/// <summary>One piece as the keep judged it.</summary>
/// <param name="Piece">The piece and where it is.</param>
/// <param name="Held">True when the keep holds it.</param>
/// <param name="Reason">Why it is held, or null.</param>
/// <param name="Worth">Its marginal worth in percent of the hour, summed over the profiles it serves; 0 for a piece held by no profile.</param>
/// <param name="Ground">The name of the ground its worth is read on (the first profile it serves), or empty.</param>
/// <param name="Class">Its class in the let-go order.</param>
/// <param name="Key">Its order inside the class: the lowest first.</param>
/// <param name="Why">Why it is held or not, in words with the numbers.</param>
public sealed record GearKeepPiece(OwnedArmour Piece, bool Held, GearKeepReason? Reason, double Worth, string Ground, GearLetGo Class, double Key, string Why)
{
    /// <summary>The piece's guid (a banked piece's book guid).</summary>
    public uint Guid => Piece.Guid;

    /// <summary>True for a pinned, order-kept or quest piece: never ranked, never let go.</summary>
    public bool NeverLetGo => Reason == GearKeepReason.Held;

    /// <summary>For a next ground's piece whose only lines are wards, the damage it wards in a player's word; else null.</summary>
    public string? Ward { get; init; }

    /// <summary>True when its only lines can never light for her (the sale's sentence says so).</summary>
    public bool NeverLights { get; init; }

    /// <summary>Its place among the spares of its slot, 1 the best (<see cref="GearKeep.Balanced"/>); 0 for a piece the balance does not count.</summary>
    public int Spare { get; init; }
}

/// <summary>A sale's answer from the keep on one piece.</summary>
/// <param name="Held">True when the keep holds it.</param>
/// <param name="Why">The keep's reason, for the sale's row.</param>
public readonly record struct GearKeepAnswer(bool Held, string Why);

/// <summary>The keep of one town visit: every piece she owns that the outfit search weighed, held or not, with its worth and its place in the let-go order (<see cref="GearKeep"/>).</summary>
public sealed class GearKeepPlan
{
    private readonly Dictionary<uint, GearKeepPiece> _pieces;
    private readonly Dictionary<uint, int> _ranks;

    internal GearKeepPlan(IReadOnlyList<GearKeepPiece> pieces, string ground, IReadOnlyList<string> lines, bool report)
    {
        Pieces = [.. GearKeep.Balanced(pieces).OrderBy(p => p.Guid)];
        _pieces = Pieces.ToDictionary(p => p.Guid);
        var ranked = Pieces.Where(p => !p.NeverLetGo).Order(Comparer<GearKeepPiece>.Create(GearKeep.LetGoOrder)).ToList();
        _ranks = ranked.Select((p, i) => (p.Guid, Rank: ranked.Count - i)).ToDictionary(x => x.Guid, x => x.Rank);
        (Ground, Lines, Report) = (ground, lines, report);
    }

    /// <summary>Every piece judged, by guid.</summary>
    public IReadOnlyList<GearKeepPiece> Pieces { get; }

    /// <summary>The name of the ground she sets off for.</summary>
    public string Ground { get; }

    /// <summary>The keep's log lines (<c>gear-keep: holds</c> and <c>gear-keep: not held</c>; with <see cref="Report"/> each with "would").</summary>
    public IReadOnlyList<string> Lines { get; }

    /// <summary>True for <c>--gear-keep=report</c>: the lines say "would" and nothing acts on the plan.</summary>
    public bool Report { get; }

    /// <summary>The piece of <paramref name="guid"/>, or null when the keep did not judge it.</summary>
    /// <param name="guid">The item (a banked piece's book guid).</param>
    public GearKeepPiece? Of(uint guid) => _pieces.GetValueOrDefault(guid);

    /// <summary>True when the keep holds <paramref name="guid"/>.</summary>
    /// <param name="guid">The item.</param>
    public bool Holds(uint guid) => Of(guid) is { Held: true };

    /// <summary>The piece's rank, 1 the last let go; 0 for a piece never let go or not judged.</summary>
    /// <param name="guid">The item.</param>
    public int RankOf(uint guid) => _ranks.GetValueOrDefault(guid);
}

/// <summary>What the room plan of a bank stop decided.</summary>
/// <param name="AskBack">The banked pieces to ask back, with why: the ones not held and the ones let go for room.</param>
/// <param name="Offer">The deposits to give, the highest worth first.</param>
/// <param name="ToVilla">The deposits that go to the villa's chests instead.</param>
/// <param name="ToSale">The deposits the sale takes instead.</param>
/// <param name="LetGo">The banked pieces let go for room (a subset of <paramref name="AskBack"/>).</param>
/// <param name="Lines">The log lines (<c>gear-keep: let go</c> and <c>gear-keep: room:</c>).</param>
/// <param name="Trimmed">The banked pieces let go for the fill target (a subset of <paramref name="AskBack"/>).</param>
/// <param name="Discards">The stop's discard list, one row a piece the sale takes: every piece asked back, then the deposits sent to the sale.</param>
/// <param name="Fill">The bot's fill before and after the stop and the target, in words, or "not read".</param>
public sealed record GearKeepRoom(IReadOnlyList<(BankedPiece Piece, string Why)> AskBack, IReadOnlyList<BankDeposit> Offer, IReadOnlyList<uint> ToVilla, IReadOnlyList<uint> ToSale, IReadOnlyList<BankedPiece> LetGo, IReadOnlyList<string> Lines, IReadOnlyList<BankedPiece> Trimmed, IReadOnlyList<string> Discards, string Fill);

/// <summary>
/// The bounded gear keep (<c>--gear-keep</c>; docs/rating.md, "The gear keep"): what she banks, stores and sells, decided from the outfit search's profiles. A piece is held when one of these names it, the first being its reason:
/// the outfit for the ground she sets off for; an outfit of the next two grounds; the reach outfit; the best piece of a line a planned job names; a pin, an order's keep or a quest's material. A piece that can never light is not
/// held unless a job names its line. Everything else is loot. A held piece's worth is what losing it costs each outfit it serves (<see cref="Build"/>), and the let-go order (<see cref="LetGoOrder"/>) ranks every piece for room.
/// </summary>
public static class GearKeep
{
    /// <summary>A utility piece's worth: above 0 and below every positive worth, until the recipe's chance with and without it is read.</summary>
    public const string UtilityWorthTodo = "TODO(gear-keep-utility-worth): a utility piece ranks above every piece of worth 0 and under every positive worth; the recipe's success chance with and without it is not read from ACE yet";

    /// <summary>No job source was given.</summary>
    public const string UtilitySourceTodo = "TODO(gear-keep-utility-source): no planned job is read on this host, so no piece is held for a job's line";

    /// <summary>Jewellery is kept out of the villa: its book records body armour only.</summary>
    public const string VillaJewelleryTodo = "TODO(gear-keep-villa-jewellery): the villa's armour book records body armour only, so jewellery the bank cannot take goes to the sale, not the chests";

    /// <summary>
    /// The share of the bot's slots its bank is trimmed to at a bank stop, of the capacity as read: the owner's policy constant, from the ruling on trimming her gear store by score (docs/autopilot-rules.md, Gear and supplies).
    /// </summary>
    public const double BankFillTarget = 0.8;

    /// <summary>The most slots the bot's bank may fill after a stop: <see cref="BankFillTarget"/> of <paramref name="capacity"/>, rounded down.</summary>
    /// <param name="capacity">The bot's slots as read.</param>
    public static int TargetSlots(int capacity) => (int)Math.Floor(Math.Max(0, capacity) * BankFillTarget);

    /// <summary>
    /// The let-go order: the class, then the balance (the higher <see cref="GearKeepPiece.Spare"/> first; an uncounted piece as a first spare), then the key, then the piece not held before the held one, then the guid. The
    /// first is let go first.
    /// </summary>
    /// <param name="a">One piece.</param>
    /// <param name="b">The other.</param>
    public static int LetGoOrder(GearKeepPiece a, GearKeepPiece b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var by = a.Class.CompareTo(b.Class);
        by = by != 0 ? by : Math.Max(1, b.Spare).CompareTo(Math.Max(1, a.Spare));
        by = by != 0 ? by : a.Key.CompareTo(b.Key);
        by = by != 0 ? by : a.Held.CompareTo(b.Held);
        return by != 0 ? by : a.Guid.CompareTo(b.Guid);
    }

    /// <summary>
    /// The pieces with their <see cref="GearKeepPiece.Spare"/> set (docs/rating.md, "The gear keep", "The balance"). The counted pieces are what the bank holds or takes: every banked piece, and every held piece in her packs
    /// (a deposit); a pin, an order's keep or a quest's material is not counted. Walking them from the last let go to the first in the order without the balance, the k-th piece met of a slot (<see cref="SlotKey"/>) is its
    /// k-th spare. The let-go order then puts the k-th spare of any slot before the (k-1)-th of every other slot in its class, so the keep fills the n distinct slots round by round: a first spare of each of the n slots
    /// before a second of any.
    /// </summary>
    /// <param name="pieces">The pieces judged; a <see cref="GearKeepPiece.Spare"/> they carry is replaced.</param>
    public static IReadOnlyList<GearKeepPiece> Balanced(IEnumerable<GearKeepPiece> pieces)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        var bare = pieces.Select(p => p.Spare == 0 ? p : p with { Spare = 0 }).ToList();
        var counts = new Dictionary<(GearSlot, uint, uint), int>();
        var spares = new Dictionary<uint, int>();
        foreach (var p in bare.Where(p => !p.NeverLetGo && (p.Piece.Place == ArmourPlace.Koji || (p.Piece.Place == ArmourPlace.Pack && p.Held))).OrderDescending(Comparer<GearKeepPiece>.Create(LetGoOrder)))
        {
            var key = SlotKey(p.Piece.Piece);
            counts[key] = counts.GetValueOrDefault(key) + 1;
            spares.TryAdd(p.Guid, counts[key]);
        }

        return [.. bare.Select(p => spares.TryGetValue(p.Guid, out var k) ? p with { Spare = k } : p)];
    }

    /// <summary>
    /// The slot the balance counts a piece in: for armour and clothing its kind (ItemType Armor 0x2 or Clothing 0x4) and its coverage (ClothingPriority); for jewellery its EquipMask slots; else its slot kind, ItemType and
    /// EquipMask.
    /// </summary>
    /// <param name="piece">The piece.</param>
    public static (GearSlot Slot, uint Type, uint Mask) SlotKey(GearCandidate piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        return GearScore.SlotOf(piece.ItemType, piece.Coverage, piece.ValidLocations) switch
        {
            GearSlot.Armour => (GearSlot.Armour, piece.ItemType & ArmourOrClothing, piece.Coverage),
            GearSlot.Jewellery => (GearSlot.Jewellery, 0, piece.ValidLocations),
            var other => (other, piece.ItemType, piece.ValidLocations),
        };
    }

    /// <summary>The slot of <see cref="SlotKey"/> in words, for the log.</summary>
    /// <param name="piece">The piece.</param>
    public static string SlotName(GearCandidate piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        var c = CultureInfo.InvariantCulture;
        var (slot, type, mask) = SlotKey(piece);
        switch (slot)
        {
            case GearSlot.Armour:
                var parts = Mage.GearFloor.PartNames(mask);
                return string.Create(c, $"{((type & 0x2) != 0 ? "armour" : "clothing")} ClothingPriority 0x{mask:X}{(parts.Length > 0 ? " (" + parts + ")" : string.Empty)}");
            case GearSlot.Jewellery:
                var e = (EquipMask)mask;
                var word = (e & EquipMask.NeckWear) != 0 ? "neck"
                    : (e & (EquipMask.WristWearLeft | EquipMask.WristWearRight)) != 0 ? "wrist"
                    : (e & (EquipMask.FingerWearLeft | EquipMask.FingerWearRight)) != 0 ? "finger"
                    : "trinket";
                return string.Create(c, $"jewellery {word} 0x{mask:X}");
            default:
                return string.Create(c, $"{slot.ToString().ToLowerInvariant()} 0x{mask:X}");
        }
    }

    /// <summary>ACE's ItemType Armor 0x2 and Clothing 0x4.</summary>
    private const uint ArmourOrClothing = 0x2 | 0x4;

    /// <summary>
    /// The keep from the outfit search's answer. Null when the search did not finish (<see cref="OutfitSearchResult.Made"/> false): the visit has no keep.
    /// </summary>
    /// <param name="search">The search's answer: its profiles' picks, "now" first.</param>
    /// <param name="owned">Everything she owns that the search weighed (<see cref="ArmourStore.ViewAll(GameState, out int)"/>).</param>
    /// <param name="worn">What she wears and wields: a piece the search does not weigh stays in every outfit's sheet.</param>
    /// <param name="context">Her numbers (the pool's refusals, dominance and when a piece lights read them).</param>
    /// <param name="heldBack">Why a pin, an order's keep or a quest holds a piece, or null.</param>
    /// <param name="jobs">The planned jobs' lines, or null when no job source is read (<see cref="UtilitySourceTodo"/>).</param>
    /// <param name="report">True to write every line with "would".</param>
    public static GearKeepPlan? Build(OutfitSearchResult search, IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, Func<OwnedArmour, string?> heldBack, IReadOnlyList<GearKeepJob>? jobs, bool report)
    {
        ArgumentNullException.ThrowIfNull(search);
        ArgumentNullException.ThrowIfNull(owned);
        ArgumentNullException.ThrowIfNull(worn);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(heldBack);
        if (!search.Made || search.Profiles.Count == 0 || search.Profiles.Any(r => r.Pick is null))
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        var distinct = owned.DistinctBy(p => p.Guid).ToList();
        var pool = OutfitSearch.Pool(distinct, context, out _, out _, out var vectors);
        var inPool = pool.Select(p => p.Guid).ToHashSet();
        var lore = context.Skills.Current(MageTemplate.ArcaneLore) ?? 0;
        if (jobs is null)
        {
            lines.Add("gear-keep: " + UtilitySourceTodo);
        }

        var utility = Utility(distinct, jobs ?? [], vectors);
        if (utility.Count > 0)
        {
            lines.Add("gear-keep: " + UtilityWorthTodo);
        }

        var worths = Worths(search.Profiles, pool, worn, vectors, search.Tie);
        var pieces = new List<GearKeepPiece>();
        foreach (var p in distinct)
        {
            var name = p.ToString();
            var vector = vectors.GetValueOrDefault(p.Guid);
            var serves = search.Profiles.Where(r => r.Pick!.Pieces.Any(q => q.Guid == p.Guid)).ToList();
            var worth = worths.Where(w => w.Key.Guid == p.Guid).Sum(w => w.Value);
            var ground = serves.Count > 0 ? serves[0].Profile.GroundName : string.Empty;
            var never = vector is { Light: OutfitLight.Never };
            var job = utility.GetValueOrDefault(p.Guid);
            if (heldBack(p) is { } why)
            {
                pieces.Add(new GearKeepPiece(p, true, GearKeepReason.Held, 0, string.Empty, GearLetGo.Worth, double.MaxValue, why));
                continue;
            }

            var first = serves.Count > 0 ? ReasonOf(serves[0].Profile.Name) : (GearKeepReason?)null;
            if (never && first != GearKeepReason.Worn)
            {
                // the owner's decision: a piece that can never light is loot unless a job names its line (design section 4)
                first = null;
            }

            var reason = first ?? (job is not null ? GearKeepReason.Utility : null);
            if (reason is { } held)
            {
                var (cls, key) = held switch
                {
                    GearKeepReason.Utility => (GearLetGo.Worth, 0.0),
                    GearKeepReason.Growth => (GearLetGo.Growth, worth / Math.Max(1, (vector?.LoreAt ?? lore) - lore)),
                    _ when worth <= 0 => (GearLetGo.WorthZero, 0.0),
                    _ => (GearLetGo.Worth, worth),
                };
                var ward = held == GearKeepReason.NextGround && vector is not null ? WardOf(vector) : null;
                var because = held switch
                {
                    GearKeepReason.Utility => string.Create(c, $"the best piece of {MageTemplate.SkillName(job!.Skill)} for {job.Name}"),
                    _ => string.Join(", ", serves.Select(r => r.Profile.Name)),
                };
                pieces.Add(new GearKeepPiece(p, true, held, held == GearKeepReason.Utility ? 0 : worth, held == GearKeepReason.Utility ? string.Empty : ground, cls, key, because) { Ward = ward });
                continue;
            }

            var (letGo, notWhy) = never ? (GearLetGo.NeverLights, "its magic can never light for her as she is built")
                : vector is null ? (GearLetGo.WorthZero, KeepAsideRule.DefenceSkillNeeded(p.Piece.Appraisal) is { } skill ? "it needs " + skill : "she cannot wield it")
                : !inPool.Contains(p.Guid) ? (GearLetGo.Dominated, "another piece of its shape is as good on every line, armour, light and burden")
                : EndedJob(vector, jobs ?? []) is { } ended ? (GearLetGo.UtilityEnded, string.Create(c, $"no planned job needs {MageTemplate.SkillName(ended)}"))
                : (GearLetGo.WorthZero, "no outfit she plans uses it");
            pieces.Add(new GearKeepPiece(p, false, null, 0, string.Empty, letGo, 0, notWhy) { NeverLights = never });
        }

        var plan = new GearKeepPlan(pieces, search.Profiles[0].Profile.GroundName, lines, report);
        foreach (var p in plan.Pieces.Where(p => p.Piece.Place != ArmourPlace.Worn || !p.Held))
        {
            lines.Add(Line(p, report));
        }

        lines.Add(string.Create(c, $"gear-keep: {(report ? "would hold" : "holds")} {plan.Pieces.Count(p => p.Held)} of the {plan.Pieces.Count} pieces she owns ({plan.Pieces.Count(p => p.Held && p.Piece.Place == ArmourPlace.Worn)} worn, {plan.Pieces.Count(p => p.Held && p.Piece.Place == ArmourPlace.Koji)} with the bot, {plan.Pieces.Count(p => p.Held && p.Piece.Place == ArmourPlace.Villa)} in the villa)"));
        return plan;
    }

    /// <summary>The keep's line of one piece: <c>gear-keep: holds</c> or <c>gear-keep: not held</c>, with "would" in report.</summary>
    internal static string Line(GearKeepPiece p, bool report)
    {
        var c = CultureInfo.InvariantCulture;
        if (!p.Held)
        {
            return report
                ? string.Create(c, $"gear-keep: would not hold {p.Piece}: {p.Why}; the sale would take it")
                : string.Create(c, $"gear-keep: not held {p.Piece}: {p.Why}; the sale takes it");
        }

        var reason = p.Reason switch
        {
            GearKeepReason.Worn => "worn",
            GearKeepReason.NextGround => "next ground",
            GearKeepReason.Growth => "growth",
            GearKeepReason.Utility => "utility",
            _ => "held",
        };
        var worth = p.Reason switch
        {
            GearKeepReason.Held => "never let go",
            GearKeepReason.Utility => "worth above 0 and under every positive worth",
            _ => string.Create(c, $"worth {p.Worth:0.###}% of the hour"),
        };
        var ward = p.Ward is { } damage ? string.Create(c, $"; the ward against {damage} of {p.Ground}") : string.Empty;
        return string.Create(c, $"gear-keep: {(report ? "would hold" : "holds")} {p.Piece} as {reason}, {worth} ({(p.Ground.Length > 0 ? p.Ground : p.Why)}){ward}");
    }

    private static GearKeepReason ReasonOf(string profile) =>
        profile == "now" ? GearKeepReason.Worn : profile.StartsWith("next", StringComparison.Ordinal) ? GearKeepReason.NextGround : GearKeepReason.Growth;

    /// <summary>A skill line of the piece: (type has ACE's skill bit 0x10; the extract's <c>_why</c>), keyed by the skill.</summary>
    private static IEnumerable<(uint Skill, double Strength)> SkillLines(OutfitVector v) =>
        v.Lines.Where(l => (l.Key.Type & SkillStatMod) != 0 && (l.Key.Type & EnchantmentRules.Multiplicative) == 0).Select(l => (l.Key.Key, l.Value));

    /// <summary>ACE's EnchantmentTypeFlags.Skill (the extract's <c>_why</c>: 0x10 skill).</summary>
    private const uint SkillStatMod = 0x10;

    /// <summary>The best piece of each job's line: the strongest on its skill, the lower guid on a tie; a piece that never lights may be one.</summary>
    private static Dictionary<uint, GearKeepJob> Utility(IReadOnlyList<OwnedArmour> owned, IReadOnlyList<GearKeepJob> jobs, IReadOnlyDictionary<uint, OutfitVector> vectors)
    {
        var best = new Dictionary<uint, GearKeepJob>();
        foreach (var job in jobs.DistinctBy(j => j.Skill))
        {
            var top = owned.Where(p => vectors.ContainsKey(p.Guid))
                .Select(p => (p.Guid, Strength: SkillLines(vectors[p.Guid]).Where(l => l.Skill == job.Skill).Select(l => l.Strength).DefaultIfEmpty(0).Max()))
                .Where(x => x.Strength > 0)
                .OrderByDescending(x => x.Strength).ThenBy(x => x.Guid)
                .FirstOrDefault();
            if (top.Guid != 0)
            {
                best.TryAdd(top.Guid, job);
            }
        }

        return best;
    }

    /// <summary>The job skill (<see cref="MageTemplate.ClimberCreditsOnNeed"/>) the piece has a line of and no planned job names, or null.</summary>
    private static uint? EndedJob(OutfitVector v, IReadOnlyList<GearKeepJob> jobs)
    {
        foreach (var (skill, _) in SkillLines(v))
        {
            if (MageTemplate.ClimberCreditsOnNeed.Contains(skill) && jobs.All(j => j.Skill != skill))
            {
                return skill;
            }
        }

        return null;
    }

    /// <summary>For a piece whose only lines are wards (a multiplier on ACE's PropertyFloat ResistSlash 64 to ResistElectric 70, as <c>FightLines.ResistanceKey</c> maps them), the damage word of its first; else null.</summary>
    private static string? WardOf(OutfitVector v)
    {
        if (v.Lines.Count == 0 || v.Lines.Keys.Any(k => (k.Type & EnchantmentRules.Multiplicative) == 0 || Autopilot.AutopilotPlain.DamageOfWard(k.Key) is null))
        {
            return null;
        }

        return Autopilot.AutopilotPlain.DamageOfWard(v.Lines.Keys.Min(k => k.Key));
    }

    /// <summary>
    /// Each held piece's worth on each profile it serves: the pick's fast score, less the fast score with the piece replaced by the best other piece of its shape in the pool not in the pick, or by nothing; in percent of the hour
    /// (<see cref="OutfitScore.Gain"/>, with the search's health key), never under 0.
    /// </summary>
    private static Dictionary<(uint Guid, string Profile), double> Worths(IReadOnlyList<OutfitProfileRun> runs, IReadOnlyList<OwnedArmour> pool, IReadOnlyList<WornPiece> worn, IReadOnlyDictionary<uint, OutfitVector> vectors, OutfitHealthTie? tie)
    {
        var worths = new Dictionary<(uint, string), double>();
        var weighed = pool.Select(p => p.Guid).ToHashSet();
        var fixedWorn = worn.Where(w => !weighed.Contains(w.Guid)).ToList();
        var wornByGuid = worn.ToDictionary(w => w.Guid);
        foreach (var run in runs)
        {
            var pick = run.Pick!;
            OutfitVerdict Fast(IEnumerable<OwnedArmour> pieces) =>
                run.Profile.Terms.Fast(run.Profile.Terms.SheetOf([.. fixedWorn, .. pieces.Select(p => wornByGuid.TryGetValue(p.Guid, out var w) ? w : ArmourSetRule.AsWorn(p))], run.Profile.Lore));
            var picked = pick.Pieces.Select(p => p.Guid).ToHashSet();
            foreach (var piece in pick.Pieces)
            {
                if (!vectors.TryGetValue(piece.Guid, out var v))
                {
                    continue;
                }

                var rest = pick.Pieces.Where(p => p.Guid != piece.Guid).ToList();
                var best = Fast(rest);
                foreach (var other in pool.Where(o => !picked.Contains(o.Guid) && vectors.TryGetValue(o.Guid, out var ov) && ov.Jewellery == v.Jewellery && ov.Shape == v.Shape))
                {
                    var with = Fast([.. rest, other]);
                    if (OutfitScore.Compare(with, best, tie) > 0)
                    {
                        best = with;
                    }
                }

                worths[(piece.Guid, run.Profile.Name)] = Math.Max(0, OutfitScore.Gain(best, pick.Fast, tie));
            }
        }

        return worths;
    }

    /// <summary>
    /// The room plan at a bank stop (docs/rating.md, "The gear keep"), on the bot's free slots as last read: the banked pieces not held are asked back first (all of them when a vendor follows this stop, else only as many as room
    /// needs); then, while the deposits still exceed the room, the lowest-ranked banked piece is let go, but only for a deposit ranked above it; then, while the bank would fill more than <see cref="TargetSlots"/> after the stop,
    /// the next banked piece not held is let go for the fill target; a deposit ranked under everything banked goes to the villa when a chest has room on this trip (body armour only: <see cref="VillaJewelleryTodo"/>), else the
    /// sale takes it.
    /// </summary>
    /// <param name="keep">The visit's keep.</param>
    /// <param name="banked">Her book of the bank.</param>
    /// <param name="deposits">The planned deposits, the highest worth first (<see cref="BankBook.Deposits"/>).</param>
    /// <param name="free">The bot's free slots as last read, or null when not read.</param>
    /// <param name="capacity">The bot's slots as last read, or 0.</param>
    /// <param name="vendorAfter">True when a vendor follows the bank stop on this trip, so a piece asked back is sold before she leaves.</param>
    /// <param name="villaRoom">True when a storage trip is on this trip and a chest has room.</param>
    /// <param name="released">Pieces let go earlier (they are no longer held), or null.</param>
    public static GearKeepRoom Room(GearKeepPlan keep, IReadOnlyCollection<BankedPiece> banked, IReadOnlyList<BankDeposit> deposits, int? free, int capacity, bool vendorAfter, bool villaRoom, IReadOnlySet<uint>? released = null)
    {
        ArgumentNullException.ThrowIfNull(keep);
        ArgumentNullException.ThrowIfNull(banked);
        ArgumentNullException.ThrowIfNull(deposits);
        var c = CultureInfo.InvariantCulture;
        var would = keep.Report ? "would " : string.Empty;
        var lines = new List<string>();
        bool HeldNow(GearKeepPiece p) => p.Held && released?.Contains(p.Guid) != true;
        var judged = banked.Select(b => (Banked: b, Piece: keep.Of(b.Guid))).Where(x => x.Piece is not null).Select(x => (x.Banked, Piece: x.Piece!)).ToList();
        var unheld = judged.Where(x => !HeldNow(x.Piece)).OrderBy(x => x.Piece, Comparer<GearKeepPiece>.Create(LetGoOrder)).ToList();
        var held = judged.Where(x => HeldNow(x.Piece) && !x.Piece.NeverLetGo).OrderBy(x => x.Piece, Comparer<GearKeepPiece>.Create(LetGoOrder)).ToList();
        var ask = new List<(BankedPiece, string)>();
        var reasons = new List<string>();
        var letGo = new List<BankedPiece>();
        var room = free ?? int.MaxValue;
        var need = deposits.Count;
        var asked = 0;
        foreach (var (b, p) in unheld)
        {
            if (!vendorAfter && room >= need)
            {
                break;
            }

            ask.Add((b, string.Create(c, $"the keep no longer holds it: {p.Why}; the sale takes it")));
            reasons.Add("room: not held");
            asked++;
            room = room == int.MaxValue ? room : room + 1;
        }

        var placed = Math.Min(room, need);
        var h = 0;
        while (placed < need && h < held.Count)
        {
            var (b, p) = held[h];
            var d = deposits[placed];
            if (keep.Of(d.Guid) is not { } dp || LetGoOrder(p, dp) >= 0)
            {
                break;
            }

            ask.Add((b, string.Create(c, $"let go for '{Name(keep, d.Guid)}', ranked above it")));
            reasons.Add(string.Create(c, $"room: for '{Name(keep, d.Guid)}' rank {keep.RankOf(d.Guid)}"));
            letGo.Add(b);
            lines.Add(string.Create(c, $"gear-keep: {would}let go {p.Piece} #{b.Number} rank {keep.RankOf(p.Guid)} ({p.Worth:0.###}% of the hour on {(p.Ground.Length > 0 ? p.Ground : "no ground")}) for '{Name(keep, d.Guid)}' rank {keep.RankOf(d.Guid)}"));
            h++;
            placed++;
        }

        var offer = deposits.Take(placed).ToList();

        // The fill target: what the bank holds after this stop's asks and deposits, brought to TargetSlots by the pieces not held, in the let-go order. A held piece is never let go for it.
        int? usedBefore = free is { } read && capacity > 0 ? Math.Max(0, capacity - read) : null;
        var target = TargetSlots(capacity);
        var trimmed = new List<BankedPiece>();
        if (usedBefore is { } before)
        {
            var used = before - ask.Count + offer.Count;
            for (; used > target && asked < unheld.Count; asked++, used--)
            {
                var (b, p) = unheld[asked];
                ask.Add((b, string.Create(c, $"let go to keep the bot's bank at {BankFillTarget * 100:0}% of its slots or under: {p.Why}; the sale takes it")));
                reasons.Add(ForTarget);
                trimmed.Add(b);
            }
        }

        if (asked < unheld.Count)
        {
            lines.Add(string.Create(c, $"gear-keep: room: {unheld.Count - asked} piece(s) not held {would}wait with the bot: no vendor follows this stop, and neither the room nor the fill target needs them now"));
        }

        var discards = new List<string>();
        var start = usedBefore is { } u0 ? u0 + offer.Count : (int?)null;
        for (var i = 0; i < ask.Count; i++)
        {
            var (b, _) = ask[i];
            var row = DiscardRow(keep, keep.Of(b.Guid)!, b.Guid, string.Create(c, $"#{b.Number}"), reasons[i], start - i, start - i - 1, capacity, keep.Report);
            discards.Add(row);
            if (reasons[i] == ForTarget)
            {
                lines.Add("gear-keep: " + row);
            }
        }

        var after = usedBefore - ask.Count + offer.Count;
        if (after is { } left && left > target)
        {
            var heldLeft = held.Count - letGo.Count;
            lines.Add(string.Create(c, $"gear-keep: room: the fill target {(keep.Report ? "would not be" : "is not")} met: {Fill(left, capacity)} after this stop, over {Fill(target, capacity)}; she leaves {banked.Count - ask.Count} piece(s) with the bot and deposits {offer.Count}: {heldLeft + offer.Count} held for an outfit for now, next or reach, or a job, {judged.Count(x => x.Piece.NeverLetGo)} pinned, kept by an order or a quest's, {banked.Count - judged.Count} not judged by this visit's keep, and the other {Math.Max(0, left - (banked.Count - ask.Count) - offer.Count)} slot(s) not hers; a held piece is never let go for the target"));
        }
        var toVilla = new List<uint>();
        var toSale = new List<uint>();
        foreach (var d in deposits.Skip(placed))
        {
            var jewellery = keep.Of(d.Guid) is { } dp && GearScore.SlotOf(dp.Piece.Piece.ItemType, dp.Piece.Piece.Coverage, dp.Piece.Piece.ValidLocations) == GearSlot.Jewellery;
            if (villaRoom && !jewellery)
            {
                toVilla.Add(d.Guid);
            }
            else
            {
                toSale.Add(d.Guid);
                if (villaRoom && jewellery)
                {
                    lines.Add(string.Create(c, $"gear-keep: '{Name(keep, d.Guid)}' {would}go to the sale: {VillaJewelleryTodo}"));
                }
            }
        }

        foreach (var guid in toSale)
        {
            if (keep.Of(guid) is { } dp)
            {
                discards.Add(DiscardRow(keep, dp, guid, "from her packs", "ranked under everything banked", null, null, capacity, keep.Report));
            }
        }

        var fill = usedBefore is { } b0 && after is { } a0
            ? string.Create(c, $"the bot's fill {Fill(b0, capacity)} before, {Fill(a0, capacity)} after, target {Fill(target, capacity)}")
            : "the bot's fill not read";
        lines.Add(string.Create(c, $"gear-keep: room{(keep.Report ? " (would)" : string.Empty)}: {(free is { } f ? f.ToString(c) : "not read")} of {capacity} free with the bot, {offer.Count} to deposit, {letGo.Count} let go, {toVilla.Count} to the villa, {toSale.Count} to the sale; {ask.Count - letGo.Count - trimmed.Count} not held asked back, {trimmed.Count} let go for the fill target; {fill}"));
        return new GearKeepRoom(ask, offer, toVilla, toSale, letGo, lines, trimmed, discards, fill);
    }

    /// <summary>
    /// One row of a stop's discard list, and the log line of a piece let go for the fill target after <c>gear-keep: </c>: <c>[would ]let go '&lt;name&gt;' 0x&lt;guid&gt; &lt;where&gt; for &lt;reason&gt;: worth &lt;w&gt;% of the hour
    /// (&lt;class&gt;), slot &lt;slot&gt;, spare &lt;k&gt;, rank &lt;r&gt;; the bot's fill &lt;b&gt;% (&lt;n&gt; of &lt;c&gt;) to &lt;a&gt;% (&lt;m&gt; of &lt;c&gt;)</c>.
    /// </summary>
    /// <param name="keep">The visit's keep.</param>
    /// <param name="p">The piece.</param>
    /// <param name="guid">Its guid (a banked piece's book guid).</param>
    /// <param name="where">Where it is: <c>#n</c> with the bot, or <c>from her packs</c>.</param>
    /// <param name="reason">Why it goes.</param>
    /// <param name="before">The slots the bank fills before it goes, or null when not read or never banked.</param>
    /// <param name="after">The slots after.</param>
    /// <param name="capacity">The bot's slots as read.</param>
    /// <param name="report">True to write "would".</param>
    internal static string DiscardRow(GearKeepPlan keep, GearKeepPiece p, uint guid, string where, string reason, int? before, int? after, int capacity, bool report)
    {
        var c = CultureInfo.InvariantCulture;
        var fill = before is { } b && after is { } a ? string.Create(c, $"the bot's fill {Fill(b, capacity)} to {Fill(a, capacity)}") : "the bot's fill unchanged";
        return string.Create(c, $"{(report ? "would " : string.Empty)}let go '{p.Piece.Piece.Name}' 0x{guid:X8} {where} for {reason}: worth {p.Worth:0.###}% of the hour ({ClassWord(p)}), slot {SlotName(p.Piece.Piece)}, spare {p.Spare}, rank {keep.RankOf(guid)}; {fill}");
    }

    /// <summary>The stop's discard list as a file's text: a header with the time, the ground and the fill, then one row a piece.</summary>
    /// <param name="keep">The visit's keep.</param>
    /// <param name="room">The stop's room plan.</param>
    /// <param name="at">When, UTC.</param>
    public static string DiscardList(GearKeepPlan keep, GearKeepRoom room, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(keep);
        ArgumentNullException.ThrowIfNull(room);
        var c = CultureInfo.InvariantCulture;
        var head = string.Create(c, $"# gear-keep discard list{(keep.Report ? " (report: nothing moved)" : string.Empty)}, {at.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}, the keep for {keep.Ground}: {room.Discards.Count} piece(s); {room.Fill}");
        return string.Join('\n', [head, .. room.Discards, string.Empty]);
    }

    private const string ForTarget = "the fill target";

    private static string Fill(int used, int capacity) =>
        string.Create(CultureInfo.InvariantCulture, $"{(capacity > 0 ? 100.0 * used / capacity : 0):0.#}% ({used} of {capacity})");

    private static string ClassWord(GearKeepPiece p) => p.Class switch
    {
        GearLetGo.NeverLights => "never lights",
        GearLetGo.Dominated => "dominated",
        GearLetGo.WorthZero => "worth 0",
        GearLetGo.UtilityEnded => "utility whose job ended",
        GearLetGo.Growth => "growth",
        _ => p.Held ? "held" : "worth",
    };

    private static string Name(GearKeepPlan keep, uint guid) => keep.Of(guid)?.Piece.Piece.Name ?? guid.ToString("X8", CultureInfo.InvariantCulture);
}

/// <summary>
/// The session's gear keep (<c>--gear-keep</c>): the mode, the last visit's plan, the pieces let go since (no longer held, whatever a plan said), the deposits sent to the villa, and the planned jobs' source. One a session, as
/// <see cref="ArmourSetMemory"/> is.
/// </summary>
public sealed class GearKeepMemory
{
    private static readonly ConditionalWeakTable<GameState, GearKeepMemory> PerSession = new();

    /// <summary>The memory of the session behind <paramref name="state"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static GearKeepMemory For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>The last visit's keep, or null before one.</summary>
    public GearKeepPlan? Plan { get; set; }

    /// <summary>
    /// Every piece she owned when an outfit search of this session began, its pool's or not (a wield unmet, a defence skill needed), and whether it finished or not (late, its terms not at hand): the sale asks its own
    /// rules for these, whatever the keep's mode, so an unweighed piece is held for one search at most (<see cref="Unweighed"/>).
    /// </summary>
    public HashSet<uint> Weighed { get; } = [];

    /// <summary>The pieces let go since a plan held them: a banked piece's book guid, and the guids it came back under.</summary>
    public HashSet<uint> Released { get; } = [];

    /// <summary>The pieces let go for the bot's fill target (a subset of <see cref="Released"/>): a banked piece's book guid, and the guids it came back under.</summary>
    public HashSet<uint> Trimmed { get; } = [];

    /// <summary>The held deposits the bank could not take, for the villa's storage trip.</summary>
    public HashSet<uint> ToVilla { get; } = [];

    /// <summary>The planned jobs' lines (the ladder errands' rolls), or null on a host that reads none.</summary>
    public Func<IReadOnlyList<GearKeepJob>>? Jobs { get; set; }

    /// <summary>True when the keep acts: the mode is on and a plan is made.</summary>
    /// <param name="mode">The mode (<see cref="OutfitScoreDesk.KeepMode"/>).</param>
    public bool Acts(GearJudgeMode mode) => mode == GearJudgeMode.On && Plan is { Report: false };

    /// <summary>
    /// The keep's answer on a piece while it acts under the session's <c>--gear-keep</c> (<see cref="Acts"/>, <see cref="Answer"/>), else null for every piece. The sale's verdict and the wear pick's review both ask it, so a piece the
    /// keep judged is kept or sold by the keep alone (docs/rating.md section 14, "The sale").
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public static Func<uint, GearKeepAnswer?> Deciding(GameState state) => For(state) is var keep && keep.Acts(OutfitScoreDesk.For(state).KeepMode) ? keep.Answer : static _ => null;

    /// <summary>The keep's answer for the sale on <paramref name="guid"/>, or null when the keep did not judge it.</summary>
    /// <param name="guid">The item she holds.</param>
    public GearKeepAnswer? Answer(uint guid)
    {
        if (Trimmed.Contains(guid))
        {
            return new GearKeepAnswer(false, string.Create(CultureInfo.InvariantCulture, $"the keep let it go to keep the bot's bank at {GearKeep.BankFillTarget * 100:0}% of its slots or under"));
        }

        if (Released.Contains(guid))
        {
            return new GearKeepAnswer(false, "the keep let it go for a better piece");
        }

        return Plan?.Of(guid) is { } p ? new GearKeepAnswer(p.Held, GearKeep.Line(p, false)["gear-keep: ".Length..]) : null;
    }

    /// <summary>True once the town sale has said that no keep plan is made this session (the sale's line is said once).</summary>
    public bool SaleToldNoPlan { get; set; }

    /// <summary>
    /// Why the sale keeps <paramref name="guid"/> for the outfit score, whatever <c>--gear-keep</c>'s mode, or null: the last visit's keep holds it as worn, next ground or growth, and it has not been let go since. A utility,
    /// held or not-held answer is not this one's (docs/rating.md, "The gear keep", "The sale").
    /// </summary>
    /// <param name="guid">The item she holds.</param>
    public string? OutfitHold(uint guid)
    {
        if (Released.Contains(guid) || Plan is not { } plan || plan.Of(guid) is not { Held: true, Reason: GearKeepReason.Worn or GearKeepReason.NextGround or GearKeepReason.Growth } p)
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var why = p.Reason switch
        {
            GearKeepReason.Worn => string.Create(c, $"the outfit score wears it for {p.Ground}"),
            GearKeepReason.NextGround => string.Create(c, $"the outfit score wears it for {p.Ground}, a ground she goes to next"),
            _ => string.Create(c, $"the outfit score wears it for {p.Ground} at the Arcane Lore she reaches"),
        };
        return string.Create(c, $"kept: {why} (worth {p.Worth:0.###}% of the hour; the gear keep of the last visit{(plan.Report ? ", in report" : string.Empty)})");
    }

    /// <summary>
    /// Why the sale keeps <paramref name="guid"/> until the outfit search has weighed it, or null: she did not own it when a search of this session began, no keep judged it, and it was not let go. The town visit sells
    /// before it plans, so a piece looted since the last visit is held for this visit's search; the next visit's sale asks that keep (docs/rating.md, "The gear keep", "The sale").
    /// </summary>
    /// <param name="guid">A piece of armour, clothing or jewellery she holds, its appraisal read.</param>
    public string? Unweighed(uint guid) =>
        Weighed.Contains(guid) || Released.Contains(guid) || Trimmed.Contains(guid) || Plan?.Of(guid) is not null
            ? null
            : Plan is null && Weighed.Count == 0
                ? "kept: the outfit search has not weighed it yet this session; this visit's search does, and the next visit's sale asks its keep"
                : "kept: looted since the last visit's outfit search, so it has not weighed it yet; this visit's search does, and the next visit's sale asks its keep";

    /// <summary>The player's sentence for a piece the sale took, or null when the keep has none for it.</summary>
    /// <param name="guid">The piece sold.</param>
    /// <param name="name">Its name.</param>
    public string? SoldSentence(uint guid, string name)
    {
        if (Trimmed.Contains(guid))
        {
            return Autopilot.AutopilotPlain.GearTrimmed(name, ServerTools.BuffBotWire.Name, (int)Math.Round(GearKeep.BankFillTarget * 100));
        }

        if (Released.Contains(guid))
        {
            return Autopilot.AutopilotPlain.GearLetGo(name, ServerTools.BuffBotWire.Name);
        }

        return Plan?.Of(guid) is { Held: false, NeverLights: true } ? Autopilot.AutopilotPlain.GearNeverWorks(name) : null;
    }
}
