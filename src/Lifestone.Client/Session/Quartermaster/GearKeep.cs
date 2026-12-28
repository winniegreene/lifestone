using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;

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

    /// <summary>The best stand-in for a piece of an outfit she plans, over the bar (<see cref="GearKeep.SpareBar"/>): let go before every other held piece.</summary>
    Spare,

    /// <summary>Pinned, kept by an order, or a quest material: held, never ranked, never let go.</summary>
    Held,
}

/// <summary>The let-go order's classes, the first let go first.</summary>
public enum GearLetGo
{
    /// <summary>It can never light for her as she is built.</summary>
    NeverLights,

    /// <summary>Its magic lights only past the Arcane Lore she reaches within <see cref="GearKeep.HorizonLevels"/> levels, and at that lore she would not wear it.</summary>
    TooFar,

    /// <summary>Another piece of its shape is at least as good on every line, armour, light and burden.</summary>
    Dominated,

    /// <summary>It adds nothing to any outfit she plans.</summary>
    WorthZero,

    /// <summary>It serves a job's line, and no planned job names that line now.</summary>
    UtilityEnded,

    /// <summary>A stand-in for a piece of a planned outfit: the lowest share of that piece first.</summary>
    Spare,

    /// <summary>It waits on her lore: the lowest gain per point of lore first.</summary>
    Growth,

    /// <summary>The lowest worth first; a utility piece ranks under every positive worth.</summary>
    Worth,
}

/// <summary>A job that names a line the keep holds the best piece of.</summary>
/// <param name="Skill">The skill its roll needs (ACE's skill id).</param>
/// <param name="Name">The job, for the log.</param>
public sealed record GearKeepJob(uint Skill, string Name);

/// <summary>What the spare rule reads beside the search's answer (<see cref="GearKeep.Build"/>).</summary>
/// <param name="HorizonLore">The Arcane Lore she reaches within <see cref="GearKeep.HorizonLevels"/> levels (<see cref="GearKeep.HorizonLore"/>), or null when not read: then no piece is too far off.</param>
/// <param name="HorizonWhy">That reading in words.</param>
/// <param name="Margin">The swap margin, in percent of the hour (<see cref="Grounds.LadderWearScore.SwapMargin"/>).</param>
/// <param name="Storable">True for a piece the store may take: a cantrip of Major or better that is of use to her (docs/milestones/m6-finalization.md R8). A piece that is not is no spare.</param>
/// <param name="Report">True for <c>--gear-spares=report</c>: a piece only the bar or the horizon lets go stays held as the lowest spare, and its line says "would".</param>
public sealed record GearSpareTerms(int? HorizonLore, string HorizonWhy, double Margin, Func<OwnedArmour, bool> Storable, bool Report)
{
    /// <summary>
    /// True when no store holds a spare, so it rides in the pack. Then only a part of a better set is one: it covers less than the planned piece and gives as much alone, so it is worn once another piece covers the rest.
    /// </summary>
    public bool Carried { get; init; }

    /// <summary>The share of a planned piece a spare recovers at least.</summary>
    internal double Bar => Carried ? 1 : GearKeep.SpareBar;

    internal bool ProjectPeridot { get; init; }
}

/// <summary>A piece's best showing in her fight score in the place of a piece she plans to wear (<see cref="GearKeep.Fantastics"/>).</summary>
/// <param name="Backs">The planned piece's name.</param>
/// <param name="Ground">The ground of that outfit, by name.</param>
/// <param name="Share">The share of the planned piece's gain it recovers, 0 to 1 (<see cref="GearKeep.Share"/>).</param>
/// <param name="Value">Its gain over the slot empty, in the score's unit (<see cref="OutfitScore.Gain"/>).</param>
/// <param name="Saved">The health it saves her a fight over the slot empty, in health points; 0 when not read.</param>
public sealed record FightShowing(string Backs, string Ground, double Share, double Value, double Saved);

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
    internal string WorthUnit { get; init; } = "% of the hour";
    internal PeridotUpgrade? Peridot { get; init; }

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

    /// <summary>True for a spare the bar or the horizon would let go, held only because the spare rule is in report.</summary>
    public bool WouldLetGo { get; init; }

    /// <summary>The planned piece it is the best stand-in for, or null when it is no piece's.</summary>
    public string? StandsInFor { get; init; }

    /// <summary>True for a stand-in the store keeps (<see cref="GearKeepReason.Spare"/>): the ceiling may let it go, as it may no other held piece.</summary>
    public bool IsSpare => Reason == GearKeepReason.Spare;

    /// <summary>For a spare the slot's limit lets go, the better spare of its slot she keeps in its place; else null.</summary>
    public string? OutdoneBy { get; init; }

    /// <summary>True for a fantastic piece: kept beside the spares, and the last of them let go for room.</summary>
    public bool Fantastic { get; init; }

    /// <summary>Its best showing in her fight score in the place of a planned piece, when the spare rule weighed it; else null.</summary>
    public FightShowing? Showing { get; init; }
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

    // A missing vector means the search could not weigh the piece (for example, a
    // level requirement). A drained piece or one beyond the forecast can still improve.
    internal IReadOnlySet<uint> SalvageReleases(OutfitSearchResult search, int reach)
    {
        var released = new HashSet<uint>();
        if (!Report && search.Made && search.Vectors is { } vectors)
        {
            foreach (var p in Pieces)
            {
                if (!p.Held && p.Piece.Place == ArmourPlace.Pack && vectors.TryGetValue(p.Guid, out var v)
                    && (v.Light == OutfitLight.Now || (v.Light == OutfitLight.Lore && v.LoreAt <= reach)))
                {
                    released.Add(p.Guid);
                }
            }
        }

        return released;
    }

    /// <summary>The piece's rank, 1 the last let go; 0 for a piece never let go or not judged.</summary>
    /// <param name="guid">The item.</param>
    public int RankOf(uint guid) => _ranks.GetValueOrDefault(guid);
}

/// <summary>What the keep decided for the villa's chests (<see cref="GearKeep.Villa"/>).</summary>
/// <param name="Store">The carried pieces the trip stores.</param>
/// <param name="Refused">The carried spares the ceiling refuses: the sale takes them.</param>
/// <param name="TakeOut">The stored pieces the trip takes out for the sale: those not held, then <paramref name="Trimmed"/>.</param>
/// <param name="Trimmed">The stored spares that come out for the ceiling.</param>
/// <param name="Lines">The log lines (<c>gear-keep: villa:</c>).</param>
public sealed record GearKeepVilla(IReadOnlyList<uint> Store, IReadOnlyList<uint> Refused, IReadOnlyList<uint> TakeOut, IReadOnlyList<uint> Trimmed, IReadOnlyList<string> Lines);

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

    /// <summary>
    /// The share of the bot's slots its bank is trimmed to at a bank stop, of the capacity as read: the owner's policy constant, from the ruling on trimming her gear store by score (docs/autopilot-rules.md, Gear and supplies).
    /// </summary>
    public const double BankFillTarget = 0.8;

    /// <summary>The spares she keeps for one slot (<see cref="SlotKey"/>), the best first: the owner's policy constant (docs/autopilot-rules.md, Gear and supplies, "One gear store").</summary>
    public const int SparesPerSlot = 2;

    /// <summary>The most fantastic pieces she keeps beside the spares: the owner's policy constant (docs/autopilot-rules.md, Gear and supplies, "One gear store").</summary>
    public const int FantasticCount = 10;


    /// <summary>The free slots her packs keep when she takes back pieces for the sale: the owner's policy constant (docs/autopilot-rules.md, Gear and supplies, "One gear store").</summary>
    public const int TakeBackFreeSlots = 5;

    /// <summary>The share of her burden capacity she stays at or under when she takes back pieces for the sale: the owner's policy constant (docs/autopilot-rules.md, Gear and supplies, "One gear store").</summary>
    public const double TakeBackBurden = 1.5;

    /// <summary>
    /// Whether she takes back one more piece the sale is to have: only while her packs keep more than <see cref="TakeBackFreeSlots"/> free slots and the piece leaves her at <see cref="TakeBackBurden"/> of her capacity or under. With
    /// her burden or her capacity not read only the slots are asked. A piece she is to wear is not asked here: it needs one free slot.
    /// </summary>
    /// <param name="freeSlots">Her packs' free slots now (<c>PackView.ReceiveRoom</c>).</param>
    /// <param name="burden">Her burden now, or null when not read.</param>
    /// <param name="capacity">Her burden capacity, or 0 when not read.</param>
    /// <param name="pieceBurden">The piece's burden.</param>
    /// <param name="stop">Why not, for the log.</param>
    public static bool TakesBack(int freeSlots, int? burden, int capacity, int pieceBurden, out string? stop)
    {
        var c = CultureInfo.InvariantCulture;
        if (freeSlots <= TakeBackFreeSlots)
        {
            stop = string.Create(c, $"her packs have {freeSlots} free slot(s) and keep {TakeBackFreeSlots} free");
            return false;
        }

        if (burden is { } b && capacity > 0 && b + pieceBurden > TakeBackBurden * capacity)
        {
            stop = string.Create(c, $"her burden {b} and the piece's {pieceBurden} pass {TakeBackBurden * 100:0}% of her capacity {capacity} ({TakeBackBurden * capacity:0})");
            return false;
        }

        stop = null;
        return true;
    }

    /// <summary>
    /// The share of what a worn piece gives its outfit that a stand-in must recover to be kept as its spare: the owner's policy constant, from the ruling that a spare must be great for her level (docs/autopilot-rules.md, Gear
    /// and supplies). The bar is read against what she wears, so it rises as her outfit does.
    /// </summary>
    public const double SpareBar = 0.5;

    /// <summary>The bar's figure is a proposal.</summary>
    public const string SpareBarTodo = "TODO(gear-spare-bar): the spare bar 50% is a proposal; the owner sets it from a report run's list of stand-in shares";

    /// <summary>How many levels ahead a piece's Arcane Lore may lie before it is too far off to keep: the owner's policy constant, from the same ruling.</summary>
    public const int HorizonLevels = 30;

    /// <summary>
    /// The Arcane Lore she reaches within <see cref="HorizonLevels"/> levels at the share of her experience she has put in Arcane Lore so far: the skill's experience over ACE's PropertyInt64 TotalExperience, both hers as read
    /// (<see cref="OutfitSearch.ReachLore(PlayerQualities, XpTableData, int?, int?, out string, int, double)"/>). Null when her lore, the table, the ceiling or her total experience is not read.
    /// </summary>
    /// <param name="q">Her qualities.</param>
    /// <param name="table">The XpTable.</param>
    /// <param name="standing">Her Arcane Lore on her own now.</param>
    /// <param name="ceiling">The most Arcane Lore she can reach (<see cref="ArmourSetRule.LoreCeiling"/>).</param>
    /// <param name="why">The reading in words.</param>
    public static int? HorizonLore(PlayerQualities q, XpTableData? table, int? standing, int? ceiling, out string why)
    {
        ArgumentNullException.ThrowIfNull(q);
        if (q.TotalExperience <= 0)
        {
            why = "her total experience is not read";
            return null;
        }

        var share = q.TryGetSkill(MageTemplate.ArcaneLore, out var skill) ? Math.Clamp((double)skill.Experience / q.TotalExperience, 0, 1) : 0;
        return OutfitSearch.ReachLore(q, table, standing, ceiling, out why, HorizonLevels, share);
    }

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
    /// <param name="spares">What the spare rule reads, or null: no stand-in is kept.</param>
    public static GearKeepPlan? Build(OutfitSearchResult search, IReadOnlyList<OwnedArmour> owned, IReadOnlyList<WornPiece> worn, GearContext context, Func<OwnedArmour, string?> heldBack, IReadOnlyList<GearKeepJob>? jobs, bool report, GearSpareTerms? spares = null)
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
        var pool = search.Pool;
        var vectors = search.Vectors;
        if (pool is null || vectors is null)
        {
            pool = OutfitSearch.Pool(distinct, context, out _, out _, out var rebuilt);
            vectors = rebuilt;
        }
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
        var keptAlready = distinct.Where(p => heldBack(p) is not null || utility.ContainsKey(p.Guid) || search.Profiles.Any(r => r.Pick!.Pieces.Any(q => q.Guid == p.Guid))).Select(p => p.Guid).ToHashSet();
        // A full slot with a better copy needs no backup of the same lines. Other profiles,
        // utility jobs and explicit holds have first claim, even on a duplicate.
        var selected = search.Profiles[0].Pick!;
        var rating = search.Profiles[0].Profile.Terms.Gear;
        var slots = selected.Pieces.Where(p => vectors.ContainsKey(p.Guid))
            .ToLookup(p => (vectors[p.Guid].Jewellery, vectors[p.Guid].Shape));
        bool Superseded(OwnedArmour piece)
        {
            if (rating is null || keptAlready.Contains(piece.Guid) || !vectors.TryGetValue(piece.Guid, out var v))
            {
                return false;
            }

            var replacements = slots[(v.Jewellery, v.Shape)];
            if (replacements.Count() < v.Places)
            {
                return false;
            }

            // A better cantrip can pay for less base armour. Keep alternatives with a distinct line.
            double Points(OwnedArmour item) => rating.Of([ArmourSetRule.AsWorn(item)], null).Total;
            return replacements.Any(r => vectors[r.Guid].Dominates(v)
                || (v.Light == OutfitLight.Now && vectors[r.Guid].CoversLines(v) && Points(r) > Points(piece)));
        }

        var superseded = distinct.Where(Superseded).Select(p => p.Guid).ToHashSet();
        var shows = new Dictionary<uint, FightShowing>();
        var standIns = spares is null ? [] : StandIns(search.Profiles, [.. distinct.Where(p => !superseded.Contains(p.Guid))], pool, worn, vectors, search.Tie, keptAlready, spares, lines, shows);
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

            if (superseded.Contains(p.Guid))
            {
                pieces.Add(new GearKeepPiece(p, false, null, 0, string.Empty, GearLetGo.Dominated, 0, "the planned outfit fills this slot with better gear covering its lines"));
                continue;
            }

            if (!never && vector is not null && spares is not null && SpareOf(p, vector, standIns.GetValueOrDefault(p.Guid), spares) is { } spare)
            {
                pieces.Add(spare);
                continue;
            }

            var (letGo, notWhy) = never ? (GearLetGo.NeverLights, "its magic can never light for her as she is built")
                : vector is null ? (GearLetGo.WorthZero, KeepAsideRule.DefenceSkillNeeded(p.Piece.Appraisal, context.GreatJudge?.Plan) is { } skill ? "it needs " + skill : "she cannot wield it")
                : !inPool.Contains(p.Guid) ? (GearLetGo.Dominated, "another piece of its shape is as good on every line, armour, light and burden")
                : EndedJob(vector, jobs ?? []) is { } ended ? (GearLetGo.UtilityEnded, string.Create(c, $"no planned job needs {MageTemplate.SkillName(ended)}"))
                : (GearLetGo.WorthZero, "no outfit she plans uses it");
            pieces.Add(new GearKeepPiece(p, false, null, 0, string.Empty, letGo, 0, notWhy) { NeverLights = never });
        }

        if (spares is not null)
        {
            pieces = SlotSpares(pieces, spares);
            pieces = spares.Carried ? pieces : Fantastics(pieces, p => spares.Storable(p.Piece) ? shows.GetValueOrDefault(p.Guid) : null);
            pieces = [.. pieces.Select(p => shows.TryGetValue(p.Guid, out var shown) ? p with { Showing = shown } : p)];
            if (spares.ProjectPeridot && !report && rating is not null)
                PeridotUpgrade.Project(pieces, search, worn, inPool, vectors, context.Pinned, spares.Margin);
        }

        if (selected.Fast.Gear.HasValue)
        {
            pieces = [.. pieces.Select(p => p with { WorthUnit = " equipment points" })];
        }

        var plan = new GearKeepPlan(pieces, search.Profiles[0].Profile.GroundName, lines, report);
        foreach (var p in plan.Pieces.Where(p => p.Piece.Place != ArmourPlace.Worn || !p.Held))
        {
            lines.Add(Line(p, report));
        }

        lines.Add(string.Create(c, $"gear-keep: {(report ? "would hold" : "holds")} {plan.Pieces.Count(p => p.Held)} of the {plan.Pieces.Count} pieces she owns ({plan.Pieces.Count(p => p.Held && p.Piece.Place == ArmourPlace.Worn)} worn, {plan.Pieces.Count(p => p.Held && p.Piece.Place == ArmourPlace.Koji)} with the bot, {plan.Pieces.Count(p => p.Held && p.Piece.Place == ArmourPlace.Villa)} in the villa; {plan.Pieces.Count(p => p.IsSpare)} of them spares{(plan.Pieces.Count(p => p.WouldLetGo) is > 0 and var would ? string.Create(c, $", {would} of those only while --gear-spares is in report") : string.Empty)})"));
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

        if (p.IsSpare)
        {
            return string.Create(c, $"gear-keep: {(report ? "would hold" : "holds")} {p.Piece} as a {(p.Fantastic ? "fantastic piece" : "spare")}{(p.WouldLetGo ? " (--gear-spares=report: it would be let go)" : string.Empty)}: {p.Why}");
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
            _ => string.Create(c, $"worth {p.Worth:0.###}{p.WorthUnit}"),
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

    /// <summary>A piece's best showing as a stand-in, or as a piece she would wear at the lore it needs.</summary>
    /// <param name="Backs">The name of the picked piece it stands in for.</param>
    /// <param name="Profile">The profile's name.</param>
    /// <param name="Ground">The profile's ground, by name.</param>
    /// <param name="Share">The share of the picked piece's gain it recovers, 0 to 1; for <paramref name="Far"/>, 1.</param>
    /// <param name="Value">Its gain over the slot empty; for <paramref name="Far"/>, over the picked piece at the lore it needs.</param>
    /// <param name="Far">True for a piece past the horizon that would be worn at the lore it needs.</param>
    private sealed record StandIn(string Backs, string Profile, string Ground, double Share, double Value, bool Far);

    /// <summary>The verdict on a profile's outfit of <paramref name="pieces"/> over what she wears that the search does not weigh, with her Arcane Lore at <paramref name="lore"/> (null: the profile's).</summary>
    private static OutfitVerdict FastOf(OutfitProfileRun run, IReadOnlyList<WornPiece> fixedWorn, IReadOnlyDictionary<uint, WornPiece> wornByGuid, IEnumerable<OwnedArmour> pieces, int? lore) =>
        run.Profile.Terms.Evaluate([.. fixedWorn, .. pieces.Select(p => wornByGuid.TryGetValue(p.Guid, out var w) ? w : ArmourSetRule.AsWorn(p))], lore ?? run.Profile.Lore, out _, run.Memo);

    /// <summary>
    /// The share of a picked piece's gain a stand-in recovers: the gain of the outfit with the stand-in over the slot empty, over the gain with the picked piece (<see cref="OutfitScore.Gain"/>). 1 when the stand-in is at least
    /// as good (<see cref="OutfitScore.Compare"/>). Where the health key decides one gain and not the other, both are read on the hour, so the two are in one unit. Where the picked piece gains nothing in that unit, the
    /// share is read on the health lost a fight; 0 when it saves none there either.
    /// </summary>
    internal static double Share(OutfitVerdict empty, OutfitVerdict pick, OutfitVerdict with, OutfitHealthTie? tie)
    {
        if (OutfitScore.Compare(with, pick, tie) >= 0)
        {
            return 1;
        }

        var unit = OutfitScore.ByHealth(empty, pick, tie) == OutfitScore.ByHealth(empty, with, tie) ? tie : null;
        var full = OutfitScore.Gain(empty, pick, unit);
        if (full > 0)
        {
            return Math.Clamp(OutfitScore.Gain(empty, with, unit) / full, 0, 1);
        }

        // An armour piece moves the hour by nothing, and the health key reads a cut under its least (OutfitHealthTie.Cut) as none: both gains are then 0, and every stand-in of the slot would read 0. The health the piece
        // saves a fight is still read, so the share is taken on it.
        var saved = empty.HealthLost - pick.HealthLost;
        return empty.Survives && pick.Survives && with.Survives && double.IsFinite(saved) && double.IsFinite(with.HealthLost) && saved > 0
            ? Math.Clamp((empty.HealthLost - with.HealthLost) / saved, 0, 1)
            : 0;
    }

    /// <summary>
    /// The spare rule's weighing (docs/rating.md, "The gear keep", "Spares"). For each piece of each profile's outfit, its stand-ins: the pieces not in that outfit that may take its place (<see cref="StandsFor"/>) and recover
    /// <see cref="SpareBar"/> or more of it (<see cref="Share"/>), among the pieces already kept and the ones the store may take; the smaller first, then the lower workmanship, then the higher share, as many as the slot's
    /// spares. A piece that lights later is weighed at the lore it needs, the outfit beside it at the same lore. A stand-in already kept takes a place and is no new spare. And for each piece past the horizon, whether she
    /// would wear it at the lore it needs: its gain over the piece of its shape in the outfit for now, at that lore, over the swap margin. Each stand-in is logged with its share; <paramref name="shows"/> gets every
    /// weighed piece's best showing.
    /// </summary>
    private static Dictionary<uint, StandIn> StandIns(IReadOnlyList<OutfitProfileRun> runs, IReadOnlyList<OwnedArmour> owned, IReadOnlyList<OwnedArmour> pool, IReadOnlyList<WornPiece> worn, IReadOnlyDictionary<uint, OutfitVector> vectors, OutfitHealthTie? tie, HashSet<uint> keptAlready, GearSpareTerms spares, List<string> lines, Dictionary<uint, FightShowing> shows)
    {
        var c = CultureInfo.InvariantCulture;
        var best = new Dictionary<uint, StandIn>();
        var weighed = pool.Select(p => p.Guid).ToHashSet();
        var fixedWorn = worn.Where(w => !weighed.Contains(w.Guid)).ToList();
        var fixedGuids = fixedWorn.Select(w => w.Guid).ToHashSet();
        var wornByGuid = worn.ToDictionary(w => w.Guid);
        bool TooFar(OutfitVector v) => v.Light == OutfitLight.Lore && spares.HorizonLore is { } h && v.LoreAt > h;
        bool Stands(OutfitVector other, OutfitVector planned) => StandsFor(other, planned) && (!spares.Carried || other.Shape != planned.Shape);
        var candidates = owned.Where(o => !fixedGuids.Contains(o.Guid) && vectors.TryGetValue(o.Guid, out var v) && v.Light != OutfitLight.Never && !TooFar(v) && (keptAlready.Contains(o.Guid) || spares.Storable(o))).ToList();
        var count = 0;
        foreach (var run in runs)
        {
            var pick = run.Pick!;
            var picked = pick.Pieces.Select(p => p.Guid).ToHashSet();
            foreach (var piece in pick.Pieces)
            {
                if (!vectors.TryGetValue(piece.Guid, out var v))
                {
                    continue;
                }

                var rest = pick.Pieces.Where(p => p.Guid != piece.Guid).ToList();
                var at = new Dictionary<int, (OutfitVerdict Empty, OutfitVerdict Pick)>();
                var found = new List<(OwnedArmour Piece, double Share, double Value)>();
                foreach (var other in candidates.Where(o => !picked.Contains(o.Guid) && Stands(vectors[o.Guid], v)))
                {
                    var ov = vectors[other.Guid];
                    var lore = ov.Light == OutfitLight.Lore ? Math.Max(run.Profile.Lore ?? 0, ov.LoreAt) : run.Profile.Lore ?? 0;
                    int? asked = lore == 0 ? null : lore;
                    if (!at.TryGetValue(lore, out var sides))
                    {
                        at[lore] = sides = (FastOf(run, fixedWorn, wornByGuid, rest, asked), asked == run.Profile.Lore ? pick.Fast : FastOf(run, fixedWorn, wornByGuid, pick.Pieces, asked));
                    }

                    var with = FastOf(run, fixedWorn, wornByGuid, [.. rest, other], asked);
                    count++;
                    var value = OutfitScore.Gain(sides.Empty, with, tie);
                    var share = spares.Carried && value <= 0 ? 0 : Share(sides.Empty, sides.Pick, with, tie);
                    var saved = sides.Empty.HealthLost - with.HealthLost;
                    found.Add((other, share, value));
                    if (!shows.TryGetValue(other.Guid, out var shown) || share > shown.Share || (share == shown.Share && value > shown.Value))
                    {
                        shows[other.Guid] = new FightShowing(piece.Piece.Name, run.Profile.GroundName, share, value, double.IsFinite(saved) ? Math.Max(0, saved) : 0);
                    }
                }

                // the stand-ins over the bar, the preferred first (smaller, then the lower workmanship, then the higher share), as many as the slot's spares; with none over it, the best one is named for the log
                var chosen = found.Where(f => f.Share >= spares.Bar)
                    .OrderBy(f => PartsOf(f.Piece.Piece)).ThenBy(f => WorkmanshipOf(f.Piece.Piece)).ThenByDescending(f => f.Share).ThenByDescending(f => f.Value).ThenBy(f => f.Piece.Guid)
                    .Take(SparesPerSlot * v.Places).ToList();
                if (chosen.Count == 0 && found.Count > 0)
                {
                    chosen.Add(found.OrderByDescending(f => f.Share).ThenByDescending(f => f.Value).ThenBy(f => f.Piece.Guid).First());
                }

                foreach (var f in chosen)
                {
                    var kept = keptAlready.Contains(f.Piece.Guid);
                    var verdict = kept ? "already kept, so no spare is added" : f.Share >= spares.Bar ? "a spare" : "under the bar";
                    lines.Add(string.Create(c, $"gear-keep: stand-in for '{piece.Piece.Name}' 0x{piece.Guid:X8} ({run.Profile.Name}, {run.Profile.GroundName}): {f.Piece} ({SizeOf(f.Piece.Piece)}) recovers {f.Share * 100:0.#}% of it (the bar {spares.Bar * 100:0}%): {verdict}"));
                    if (!kept && (!best.TryGetValue(f.Piece.Guid, out var had) || f.Share > had.Share))
                    {
                        best[f.Piece.Guid] = new StandIn(piece.Piece.Name, run.Profile.Name, run.Profile.GroundName, f.Share, f.Value, false);
                    }
                }
            }
        }

        var now = runs[0];
        foreach (var far in owned.Where(o => !spares.Carried && !keptAlready.Contains(o.Guid) && !fixedGuids.Contains(o.Guid) && vectors.TryGetValue(o.Guid, out var v) && TooFar(v) && spares.Storable(o)))
        {
            var fv = vectors[far.Guid];
            var all = FastOf(now, fixedWorn, wornByGuid, now.Pick!.Pieces, fv.LoreAt);
            foreach (var piece in now.Pick.Pieces.Where(p => vectors.TryGetValue(p.Guid, out var pv) && pv.Jewellery == fv.Jewellery && pv.Shape == fv.Shape))
            {
                var gain = OutfitScore.Gain(all, FastOf(now, fixedWorn, wornByGuid, [.. now.Pick.Pieces.Where(p => p.Guid != piece.Guid), far], fv.LoreAt), tie);
                count++;
                if (gain > spares.Margin && (!best.TryGetValue(far.Guid, out var had) || gain > had.Value))
                {
                    best[far.Guid] = new StandIn(piece.Piece.Name, now.Profile.Name, now.Profile.GroundName, 1, gain, true);
                }
            }
        }

        lines.Add(string.Create(c, $"gear-keep: spares: {count} stand-in(s) weighed over {candidates.Count} piece(s); the horizon: {spares.HorizonWhy}; {SpareBarTodo}"));
        return best;
    }

    /// <summary>
    /// The slot's limit on spares (docs/rating.md, "The gear keep", "Spares"): of the spares of one slot (<see cref="SlotKey"/>) she keeps <see cref="SparesPerSlot"/>, and as many again for each further place the slot has
    /// (two fingers, two wrists). The order: a piece she would wear at its own lore, then the lower workmanship, then the higher key, then the lower guid. The others are let go, each naming the last spare kept. With
    /// <see cref="GearSpareTerms.Report"/> they stay held as the lowest spares (<see cref="GearKeepPiece.WouldLetGo"/>). A spare already only held for the report is not counted.
    /// </summary>
    internal static List<GearKeepPiece> SlotSpares(IReadOnlyList<GearKeepPiece> pieces, GearSpareTerms spares)
    {
        var c = CultureInfo.InvariantCulture;
        var over = new Dictionary<uint, GearKeepPiece>();
        foreach (var slot in pieces.Where(p => p.IsSpare && !p.WouldLetGo).GroupBy(p => SlotKey(p.Piece.Piece)))
        {
            // a piece she would wear at its own lore first; then the lower workmanship (more tinkers left); then the higher share
            var ranked = slot.OrderBy(p => p.StandsInFor is null ? 0 : 1).ThenBy(p => WorkmanshipOf(p.Piece.Piece)).ThenByDescending(p => p.Key).ThenBy(p => p.Guid).ToList();
            var keeps = SparesPerSlot * (slot.Key.Slot == GearSlot.Jewellery ? Math.Max(1, BitOperations.PopCount(slot.Key.Mask)) : 1);
            foreach (var p in ranked.Skip(keeps))
            {
                var better = ranked[keeps - 1];
                var why = string.Create(c, $"she keeps {keeps} spare(s) of this slot ({SlotName(p.Piece.Piece)}), and {better.Piece} is the better one; {p.Why}");
                over[p.Guid] = spares.Report && spares.Storable(p.Piece)
                    ? p with { WouldLetGo = true, Key = Math.Min(p.Key, 1) - 1, Why = why, OutdoneBy = better.Piece.Piece.Name }
                    : new GearKeepPiece(p.Piece, false, null, 0, string.Empty, GearLetGo.WorthZero, 0, why) { OutdoneBy = better.Piece.Piece.Name };
            }
        }

        return [.. pieces.Select(p => over.GetValueOrDefault(p.Guid) ?? p)];
    }

    /// <summary>
    /// The fantastic pieces (docs/rating.md, "The gear keep", "Fantastic pieces"): of the pieces no rule keeps, the ones her fight score rates as good as a piece she plans to wear in their place (a share of 1:
    /// <see cref="Share"/>). She keeps <see cref="FantasticCount"/> of them beside the spares, by what they add to her fight: the higher gain over the slot empty first, then the more health saved a fight, then the lower
    /// workmanship, then the lower guid. They are held as spares that go last for room.
    /// </summary>
    /// <param name="pieces">The pieces judged, the slot's limit applied.</param>
    /// <param name="read">A piece's best showing in her fight score; null for a piece not weighed (past the horizon, or one that cannot light) or one the store may not take.</param>
    internal static List<GearKeepPiece> Fantastics(IReadOnlyList<GearKeepPiece> pieces, Func<GearKeepPiece, FightShowing?> read)
    {
        var c = CultureInfo.InvariantCulture;
        var picked = pieces.Where(p => (!p.Held || p.WouldLetGo) && !p.NeverLights)
            .Select(p => (Piece: p, Read: read(p)))
            .Where(x => x.Read is { Share: >= 1 } r && (r.Value > 0 || r.Saved > 0)) // a share of 1 with nothing gained is a piece as idle in her fight as the one it stands for
            .OrderByDescending(x => x.Read!.Value).ThenByDescending(x => x.Read!.Saved).ThenBy(x => WorkmanshipOf(x.Piece.Piece.Piece)).ThenBy(x => x.Piece.Guid)
            .Take(FantasticCount)
            .ToDictionary(x => x.Piece.Guid, x => x.Read!);
        return [.. pieces.Select(p => picked.TryGetValue(p.Guid, out var r)
            ? new GearKeepPiece(p.Piece, true, GearKeepReason.Spare, r.Value, r.Ground, GearLetGo.Spare, 10 + r.Value, string.Create(c, $"a fantastic piece: in her fight it is as good as '{r.Backs}' she plans to wear ({r.Ground}): over the slot empty it gains {r.Value:0.###} and saves {r.Saved:0.#} health a fight; {SizeOf(p.Piece.Piece)}; one of the {FantasticCount} she keeps beside her spares")) { Fantastic = true, StandsInFor = r.Backs }
            : p)];
    }

    /// <summary>How many parts of the body a piece covers (its ClothingPriority bits); for jewellery, its places.</summary>
    private static int PartsOf(GearCandidate piece) => Math.Max(1, BitOperations.PopCount(SlotKey(piece).Mask));

    /// <summary>The piece's workmanship (the appraisal's ItemWorkmanship), or the highest int for a piece with none: it cannot be tinkered, so it is preferred last.</summary>
    /// <remarks>A tinker's difficulty rises with the item's workmanship (ACE RecipeManager.GetTinkerChance), so the lower one takes salvage more easily.</remarks>
    private static int WorkmanshipOf(GearCandidate piece) => piece.Appraisal?.Workmanship ?? int.MaxValue;

    private static string SizeOf(GearCandidate piece) =>
        string.Create(CultureInfo.InvariantCulture, $"{PartsOf(piece)} part(s), {(piece.Appraisal?.Workmanship is { } w ? "workmanship " + w.ToString(CultureInfo.InvariantCulture) : "no workmanship")}");

    /// <summary>Whether a piece may stand in for a planned one: jewellery of the same slots; armour or clothing that covers the same parts or fewer of them, so a smaller piece may stand in for a larger.</summary>
    private static bool StandsFor(OutfitVector standIn, OutfitVector planned) =>
        standIn.Jewellery == planned.Jewellery && (planned.Jewellery ? standIn.Shape == planned.Shape : standIn.Shape != 0 && (standIn.Shape & ~planned.Shape) == 0);

    /// <summary>
    /// The spare rule's answer on a piece no other rule holds, or null when the rule has none (the reasons of before decide): a spare when it is the best stand-in of a planned piece over the bar, or past the horizon and worn
    /// at the lore it needs; let go when it is past the horizon, or under the bar. With <see cref="GearSpareTerms.Report"/> a piece the bar or the horizon lets go is held as the lowest spare (<see cref="GearKeepPiece.WouldLetGo"/>).
    /// </summary>
    private static GearKeepPiece? SpareOf(OwnedArmour p, OutfitVector v, StandIn? standIn, GearSpareTerms spares)
    {
        var c = CultureInfo.InvariantCulture;
        if (standIn is { Far: true } worn)
        {
            return new GearKeepPiece(p, true, GearKeepReason.Spare, worn.Value, worn.Ground, GearLetGo.Spare, 1 + worn.Value, string.Create(c, $"its magic lights at Arcane Lore {v.LoreAt}, past the horizon ({HorizonLevels} levels), and at that lore she would wear it in place of '{worn.Backs}' ({worn.Ground}): a gain of {worn.Value:0.###}, over the swap margin {spares.Margin:0.###}"));
        }

        var far = v.Light == OutfitLight.Lore && spares.HorizonLore is { } h && v.LoreAt > h
            ? string.Create(c, $"its magic lights at Arcane Lore {v.LoreAt}, past the {h} she reaches in {HorizonLevels} levels, and at that lore she would not wear it")
            : null;
        if (far is null && standIn is null)
        {
            return null;
        }

        var under = far is null && standIn!.Share < spares.Bar;
        var why = far ?? string.Create(c, $"the stand-in for '{standIn!.Backs}' ({standIn.Profile}, {standIn.Ground}): it recovers {standIn.Share * 100:0.#}% of what that piece gives, {(under ? "under" : "over")} the bar {spares.Bar * 100:0}%");
        if (spares.Carried && far is null)
        {
            why = string.Create(c, $"alone it gives {standIn!.Share * 100:0.#}% of what '{standIn.Backs}' gives ({standIn.Profile}, {standIn.Ground}) and it leaves a part of the body bare: {(under ? "no store holds it, so it goes" : "it waits for a piece that covers the rest")}");
        }

        if (far is null && !under)
        {
            return new GearKeepPiece(p, true, GearKeepReason.Spare, standIn!.Value, standIn.Ground, GearLetGo.Spare, standIn.Share, why) { StandsInFor = standIn.Backs };
        }

        return spares.Report && spares.Storable(p)
            ? new GearKeepPiece(p, true, GearKeepReason.Spare, standIn?.Value ?? 0, standIn?.Ground ?? string.Empty, GearLetGo.Spare, (standIn?.Share ?? 0) - 1, why) { WouldLetGo = true, StandsInFor = far is null ? standIn!.Backs : null }
            : new GearKeepPiece(p, false, null, 0, string.Empty, far is null ? GearLetGo.WorthZero : GearLetGo.TooFar, 0, why) { StandsInFor = far is null ? standIn!.Backs : null };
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
                FastOf(run, fixedWorn, wornByGuid, pieces, null);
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
    /// the next banked piece not held is let go for the fill target, and after those the spares, banked or offered, the lowest first; a deposit the bank does not take goes to the villa when a chest has room on this trip, else
    /// the sale takes it.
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
            lines.Add(string.Create(c, $"gear-keep: {would}let go {p.Piece} #{b.Number} rank {keep.RankOf(p.Guid)} ({p.Worth:0.###}{p.WorthUnit} on {(p.Ground.Length > 0 ? p.Ground : "no ground")}) for '{Name(keep, d.Guid)}' rank {keep.RankOf(d.Guid)}"));
            h++;
            placed++;
        }

        var offer = deposits.Take(placed).ToList();
        var over = new List<BankDeposit>();

        // The fill target: what the bank holds after this stop's asks and deposits, brought to TargetSlots by the pieces not held, in the let-go order. A held piece is never let go for it.
        int? usedBefore = free is { } read && capacity > 0 ? Math.Max(0, capacity - read) : null;
        var target = TargetSlots(capacity);
        var trimmed = new List<BankedPiece>();
        var spared = 0;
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

            // then the spares, the lowest share first, banked or offered at this stop: the only held pieces the ceiling lets go
            var spares = held.Skip(h).Where(x => x.Piece.IsSpare).Select(x => (Piece: x.Piece, Banked: (BankedPiece?)x.Banked, Deposit: (BankDeposit?)null))
                .Concat(offer.Select(d => (Piece: keep.Of(d.Guid), Banked: (BankedPiece?)null, Deposit: (BankDeposit?)d)).Where(x => x.Piece is { IsSpare: true }).Select(x => (Piece: x.Piece!, x.Banked, x.Deposit)))
                .OrderBy(x => x.Piece, Comparer<GearKeepPiece>.Create(LetGoOrder));
            foreach (var (p, b, d) in spares)
            {
                if (used <= target)
                {
                    break;
                }

                used--;
                if (d is { } deposit)
                {
                    offer.Remove(deposit);
                    over.Add(deposit);
                    lines.Add(string.Create(c, $"gear-keep: room: the spare {p.Piece} {would}not go to the bot: it ranks under every spare he holds, and his bank is kept at {BankFillTarget * 100:0}% of its slots or under"));
                    continue;
                }

                ask.Add((b!, string.Create(c, $"a spare let go to keep the bot's bank at {BankFillTarget * 100:0}% of its slots or under: {p.Why}; the sale takes it")));
                reasons.Add(ForTarget);
                trimmed.Add(b!);
                spared++;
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
            var heldLeft = held.Count - letGo.Count - spared;
            lines.Add(string.Create(c, $"gear-keep: room: the fill target {(keep.Report ? "would not be" : "is not")} met: {Fill(left, capacity)} after this stop, over {Fill(target, capacity)}; she leaves {banked.Count - ask.Count} piece(s) with the bot and deposits {offer.Count}: {heldLeft + offer.Count} held for an outfit for now, next or reach, or a job, {judged.Count(x => x.Piece.NeverLetGo)} pinned, kept by an order or a quest's, {banked.Count - judged.Count} not judged by this visit's keep, and the other {Math.Max(0, left - (banked.Count - ask.Count) - offer.Count)} slot(s) not hers; a held piece that is no spare is never let go for the target"));
        }
        var toVilla = new List<uint>();
        var toSale = new List<uint>();
        foreach (var d in deposits.Skip(placed).Concat(over))
        {
            if (d.Kind == BankedKind.Salvage && !villaRoom)
            {
                continue; // a bag of salvage is never sold: it waits with her
            }

            (villaRoom ? toVilla : toSale).Add(d.Guid); // the villa's own ceiling judges a spare sent there (Villa)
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
    /// Whether the villa's chests take a piece: the keep holds it, it casts a Major or better cantrip of use to her (the bank's own test, m6-finalization.md R8: a plainer piece the keep holds rides with her), and the bank cannot take it,
    /// because the room plan sent it to the villa or the bank is not on this trip's way.
    /// </summary>
    /// <param name="held">The keep holds the piece.</param>
    /// <param name="sentByRoom">The bank stop's room plan sent it to the villa.</param>
    /// <param name="bankOnWay">The buff bot's bank serves this trip.</param>
    /// <param name="great">It casts a Major or better cantrip of use to her (<c>CantripRoom.IsUsefulGreatPiece</c>).</param>
    public static bool VillaTakes(bool held, bool sentByRoom, bool bankOnWay, bool great) => held && great && (sentByRoom || !bankOnWay);

    /// <summary>
    /// The villa's side of the store (docs/rating.md, "The gear keep", "The villa"): its chests are kept at <see cref="BankFillTarget"/> of their item slots or under, as the bot's bank is. Every stored piece the keep does not
    /// hold comes out. A held piece that is no spare is always stored. A spare is stored only while the chests stay at the ceiling or under, the highest share first; over the ceiling the stored spares come out, the lowest
    /// share first. With the chests' fill not read, nothing is refused or trimmed.
    /// </summary>
    /// <param name="keep">The visit's keep.</param>
    /// <param name="stored">The gear in the chests, by guid.</param>
    /// <param name="toStore">The held pieces she carries that the trip may store.</param>
    /// <param name="used">The item slots the chests fill now, or null when a chest is unread.</param>
    /// <param name="capacity">The chests' item slots.</param>
    /// <param name="released">Pieces let go earlier (they are no longer held), or null.</param>
    public static GearKeepVilla Villa(GearKeepPlan keep, IReadOnlyCollection<uint> stored, IReadOnlyCollection<uint> toStore, int? used, int capacity, IReadOnlySet<uint>? released = null)
    {
        ArgumentNullException.ThrowIfNull(keep);
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(toStore);
        var c = CultureInfo.InvariantCulture;
        var order = Comparer<GearKeepPiece>.Create(LetGoOrder);
        var lines = new List<string>();
        var target = TargetSlots(capacity);
        var judged = stored.Select(g => keep.Of(g)).Where(p => p is not null).Select(p => p!).ToList();
        var takeOut = judged.Where(p => !p.Held || released?.Contains(p.Guid) == true).Select(p => p.Guid).ToList();
        var carried = toStore.Select(g => keep.Of(g)).Where(p => p is { Held: true } && released?.Contains(p.Guid) != true).Select(p => p!).ToList();
        var store = carried.Where(p => !p.IsSpare).Select(p => p.Guid).ToList();
        var refused = new List<uint>();
        var trimmed = new List<uint>();
        var after = used - takeOut.Count + store.Count;
        foreach (var p in carried.Where(p => p.IsSpare).OrderByDescending(p => p, order))
        {
            if (after is { } now && now >= target)
            {
                refused.Add(p.Guid);
                lines.Add(string.Create(c, $"gear-keep: villa: the spare {p.Piece} is not stored: the chests are kept at {BankFillTarget * 100:0}% of their item slots or under ({Fill(now, capacity)}); the sale takes it"));
                continue;
            }

            store.Add(p.Guid);
            after++;
        }

        foreach (var p in judged.Where(p => p.Held && p.IsSpare && released?.Contains(p.Guid) != true).OrderBy(p => p, order))
        {
            if (after is not { } now || now <= target)
            {
                break;
            }

            trimmed.Add(p.Guid);
            takeOut.Add(p.Guid);
            after--;
            lines.Add(string.Create(c, $"gear-keep: villa: the spare {p.Piece} comes out to keep the chests at {BankFillTarget * 100:0}% of their item slots or under ({Fill(now, capacity)} before it): {p.Why}; the sale takes it"));
        }

        if (after is { } left && left > target)
        {
            lines.Add(string.Create(c, $"gear-keep: villa: the ceiling is not met: {Fill(left, capacity)} after this trip, over {Fill(target, capacity)}; no spare is left in the chests, and a held piece that is no spare is never let go for the ceiling"));
        }

        return new GearKeepVilla(store, refused, takeOut, trimmed, lines);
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
        return string.Create(c, $"{(report ? "would " : string.Empty)}let go '{p.Piece.Piece.Name}' 0x{guid:X8} {where} for {reason}: worth {p.Worth:0.###}{p.WorthUnit} ({ClassWord(p)}), slot {SlotName(p.Piece.Piece)}, spare {p.Spare}, rank {keep.RankOf(guid)}; {fill}");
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
        GearLetGo.TooFar => "too far off",
        GearLetGo.Spare => "spare",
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

    /// <summary>Pieces in a completed search snapshot. Starting a job alone cannot release an item for sale.</summary>
    public HashSet<uint> Weighed { get; } = [];

    /// <summary>True from a search that was made to the beginning of the next one: a visit that made none has weighed nothing.</summary>
    public bool SearchStands { get; private set; }

    internal void BeginSearch() => SearchStands = false;

    internal void RecordSearch(OutfitSearchResult result, IReadOnlySet<uint> snapshot, OutfitField field)
    {
        SearchStands = result.Made;
        if (!result.Made)
        {
            return;
        }

        Weighed.UnionWith(snapshot);
        field.Retain(guid => !snapshot.Contains(guid));
        if (field.Due.Count == 0)
        {
            field.Clear();
        }
    }

    /// <summary>The pieces let go since a plan held them: a banked piece's book guid, and the guids it came back under.</summary>
    public HashSet<uint> Released { get; } = [];

    /// <summary>The pieces let go for the bot's fill target (a subset of <see cref="Released"/>): a banked piece's book guid, and the guids it came back under.</summary>
    public HashSet<uint> Trimmed { get; } = [];

    /// <summary>The spares let go for the villa's ceiling (a subset of <see cref="Released"/>): refused by the chests, or taken out of them.</summary>
    public HashSet<uint> VillaTrimmed { get; } = [];

    /// <summary>The held deposits the bank could not take, for the villa's storage trip.</summary>
    public HashSet<uint> ToVilla { get; } = [];

    /// <summary>The planned jobs' lines (the ladder errands' rolls), or null on a host that reads none.</summary>
    public Func<IReadOnlyList<GearKeepJob>>? Jobs { get; set; }

    /// <summary>True when the keep acts: the mode is on and a plan is made.</summary>
    /// <param name="mode">The mode (<see cref="OutfitScoreDesk.KeepMode"/>).</param>
    public bool Acts(GearJudgeMode mode) => mode == GearJudgeMode.On && Plan is { Report: false };

    /// <summary>
    /// The keep's answer on a piece while it acts under the session's <c>--gear-keep</c> (<see cref="Acts"/>, <see cref="Answer"/>), else null for every piece. The sale's verdict and the wear pick's review both ask it, so a piece the
    /// keep judged is kept or sold by the keep alone (docs/rating.md section 14, "The sale"). It never holds what the hands of the role judge (<see cref="RoleHands.Judges"/>): they hold what they need themselves.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public static Func<uint, GearKeepAnswer?> Deciding(GameState state)
    {
        Func<uint, GearKeepAnswer?> keep = For(state) is var memory && memory.Acts(OutfitScoreDesk.For(state).KeepMode) ? memory.Answer : static _ => null;
        return state.Policy.Role.Attack != RoleAttack.Swing ? keep
            : guid => state.Objects.TryGet(guid, out var o) && RoleHands.Judges(state, SelfEquipJudge.CandidateOf(state, o)) ? new GearKeepAnswer(false, "the hands hold the weapons and shields they need") : keep(guid);
    }

    /// <summary>The keep's answer for the sale on <paramref name="guid"/>, or null when the keep did not judge it.</summary>
    /// <param name="guid">The item she holds.</param>
    public GearKeepAnswer? Answer(uint guid)
    {
        if (VillaTrimmed.Contains(guid))
        {
            return new GearKeepAnswer(false, string.Create(CultureInfo.InvariantCulture, $"the keep let it go to keep the villa's chests at {GearKeep.BankFillTarget * 100:0}% of their item slots or under"));
        }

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
        return string.Create(c, $"kept: {why} (worth {p.Worth:0.###}{p.WorthUnit}; the gear keep of the last visit{(plan.Report ? ", in report" : string.Empty)})");
    }

    /// <summary>
    /// Why the sale keeps <paramref name="guid"/> until the outfit search has weighed it, or null: she did not own it when a search of this session began, no keep judged it, and it was not let go. The search runs before
    /// every sale, so a piece is unweighed only when that search did not have it (no search ran, or the piece was not appraised when it began); the sale holds it for the next search (docs/rating.md, "The gear keep", "The sale").
    /// </summary>
    /// <param name="guid">A piece of armour, clothing or jewellery she holds, its appraisal read.</param>
    public string? Unweighed(uint guid) =>
        Weighed.Contains(guid) || Released.Contains(guid) || Trimmed.Contains(guid) || Plan?.Of(guid) is not null
            ? null
            : Plan is null && Weighed.Count == 0
                ? "kept: no outfit search has weighed it yet this session; the next search before a sale does"
                : "kept: the outfit search before this sale did not have it (not appraised when the search began); the next search before a sale does";

    /// <summary>The player's sentence for a piece the sale took, or null when the keep has none for it.</summary>
    /// <param name="guid">The piece sold.</param>
    /// <param name="name">Its name.</param>
    public string? SoldSentence(uint guid, string name)
    {
        if (VillaTrimmed.Contains(guid))
        {
            return Autopilot.AutopilotPlain.GearTrimmedVilla(name, (int)Math.Round(GearKeep.BankFillTarget * 100));
        }

        if (Trimmed.Contains(guid))
        {
            return Autopilot.AutopilotPlain.GearTrimmed(name, BuffBotWire.Name, (int)Math.Round(GearKeep.BankFillTarget * 100));
        }

        if (Released.Contains(guid))
        {
            return Autopilot.AutopilotPlain.GearLetGo(name, BuffBotWire.Name);
        }

        return Plan?.Of(guid) switch
        {
            { Held: false, NeverLights: true } => Autopilot.AutopilotPlain.GearNeverWorks(name),
            { Held: false, Class: GearLetGo.TooFar } => Autopilot.AutopilotPlain.GearTooFar(name, GearKeep.HorizonLevels),
            { Held: false, OutdoneBy: { } better } => Autopilot.AutopilotPlain.GearSpareOutdone(name, better),
            { Held: false, StandsInFor: { } other } => Autopilot.AutopilotPlain.GearWeakSpare(name, other),
            _ => null,
        };
    }
}
