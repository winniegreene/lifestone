using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;

namespace Lifestone.Client.Session.BuffBot;

/// <summary>What a piece she banked is.</summary>
public enum BankedKind
{
    /// <summary>A piece with a useful great cantrip she cannot light yet (<see cref="GreatOnBodyKind.NotYet"/>): asked back when ACE would light it.</summary>
    Great,

    /// <summary>A caster with a useful great cantrip she does not need in hand: asked back when she holds fewer casters than her gear floor wants.</summary>
    Caster,

    /// <summary>
    /// A piece with a useful great cantrip she could wear but does not: her wear pick, which runs at the town visit before the bot stop, chose another (the owner's ruling of 2026-11-22: she hands off the heavy great pieces she is not
    /// using, so the pack has room for the next sprint's quest). Given back only when asked (<c>giveback n</c>): a rule that asked it back at once would undo the bank.
    /// </summary>
    Spare,

    /// <summary>
    /// A piece with a useful great cantrip that can never light for her as she is built (<see cref="GreatOnBodyKind.Never"/>): a skill her plan never trains, or another heritage's piece. The owner's rule of 2026-11-18 keeps it
    /// (never sold, never dropped), so the bank holds it. A piece that needs a defence skill is not one: the owner's ruling of 2026-11-22 never picks it up, and the sale takes one she holds
    /// (<see cref="KeepAsideRule.DefenceSkillNeeded"/>; live, sprint 15: 23 such pieces rode in her review pack, 12,427 burden). Given back only when asked (<c>giveback n</c>).
    /// </summary>
    Keeper,

    /// <summary>
    /// A piece of cantrip armour she keeps and does not wear while she wears a robe (<see cref="Quartermaster.ArmourSetRule"/>): saved for a full set, so she does not carry it. Given back when a set the wardrobe wants names it
    /// (<see cref="BankBook.AskBacks"/>).
    /// </summary>
    Armour,

    /// <summary>
    /// A filler the sale keeps for a set out of the robe (<see cref="Quartermaster.ArmourStore.FillerKeeps"/>: the best plain piece of its ClothingPriority over a part her Majors leave open, while she wears the robe and her cantrip
    /// armour lights <see cref="Quartermaster.ArmourSetRule.MajorsForFillers"/> great lines). The owner's ruling of 2026-11-30: she need not carry it, but keeps no more than that keep holds. Given back when a set names it, and when
    /// the keep no longer holds it, so the sale takes it as plain loot (<see cref="BankBook.AskBacks"/>).
    /// </summary>
    Filler,

    /// <summary>
    /// A piece the gear keep holds (<c>--gear-keep=on</c>, <see cref="Quartermaster.GearKeep"/>): in an outfit of her ground, the next two, the lore she reaches, or the best piece of a planned job's line. Given back when the keep
    /// no longer holds it or lets it go for room (<see cref="BankBook.AskBacks"/>), or when the outfit she puts on names it.
    /// </summary>
    Kept,

    /// <summary>A full bag of salvage of a material her settings gather (<see cref="Quartermaster.SalvageGoals.StoresBag"/>). No rule asks it back: <c>giveback n</c> does.</summary>
    Salvage,
}

/// <summary>
/// One piece she gave the real bot to hold: the bot's number for it, what it is, and what its activation reads from its appraisal (its ints and data ids), so that her rules can judge it while the bot holds it.
/// </summary>
/// <param name="Number">The bot's number for it (<see cref="BuffBotBankWire.Banked"/>).</param>
/// <param name="Name">Its name.</param>
/// <param name="Wcid">Its weenie.</param>
/// <param name="Kind">What it is.</param>
/// <param name="ItemType">Its ItemType.</param>
/// <param name="ValidLocations">Where it may be worn.</param>
/// <param name="Coverage">What it covers.</param>
/// <param name="Burden">Its burden.</param>
/// <param name="Ints">Its appraisal's ints.</param>
/// <param name="DataIds">Its appraisal's data ids.</param>
/// <param name="Spells">Its appraisal's spell book.</param>
public sealed record BankedPiece(int Number, string Name, uint Wcid, BankedKind Kind, uint ItemType, uint ValidLocations, uint Coverage, int Burden, ImmutableDictionary<uint, int> Ints, ImmutableDictionary<uint, uint> DataIds, ImmutableArray<uint> Spells)
{
    /// <summary>The id her rules read it by while the bot holds it: outside every id the server gives (players 0x50000000 up, items 0x80000000 up), one a number.</summary>
    public uint Guid => BankBook.GuidBase | (uint)Number;

    /// <summary>The rest of the appraisal she read before the give: the sections the server wrote (IdentifyResponseFlags), or null for a record made before the book kept them (<see cref="Whole"/>).</summary>
    public uint? Flags { get; init; }

    /// <summary>Its appraisal's 64-bit ints.</summary>
    public ImmutableDictionary<uint, long>? Int64s { get; init; }

    /// <summary>Its appraisal's bools.</summary>
    public ImmutableDictionary<uint, bool>? Bools { get; init; }

    /// <summary>Its appraisal's floats (a piece's ArmorModVs protections 13 to 19, its ManaRate 5).</summary>
    public ImmutableDictionary<uint, double>? Floats { get; init; }

    /// <summary>Its appraisal's strings.</summary>
    public ImmutableDictionary<uint, string>? Strings { get; init; }

    /// <summary>Its armour profile (the eight protections), when the server sent one.</summary>
    public AppraisalArmorProfile? Armor { get; init; }

    /// <summary>Its weapon profile, when the server sent one.</summary>
    public AppraisalWeaponProfile? Weapon { get; init; }

    /// <summary>The highlight bits of its armour, weapon and resistance numbers, when the server sent them.</summary>
    public AppraisalBitfield? ArmorEnchantments { get; init; }

    /// <inheritdoc cref="ArmorEnchantments"/>
    public AppraisalBitfield? WeaponEnchantments { get; init; }

    /// <inheritdoc cref="ArmorEnchantments"/>
    public AppraisalBitfield? ResistEnchantments { get; init; }

    /// <summary>True when the record holds everything the server said of the piece. False for a record of before: only its ints, data ids and spells, so an armour piece's protections read 0 (<c>GearScore.ModVs</c>).</summary>
    public bool Whole => Flags is not null;

    /// <summary>True for a record that is not <see cref="Whole"/> of a piece with an armour level (PropertyInt 28): her rules weigh it with no protection, so she takes it back once to read it again.</summary>
    public bool ReadAgain => !Whole && Coverage != 0 && Ints.GetValueOrDefault(AppraisalIds.ArmorLevel) > 0;

    /// <summary>Its appraisal, as she read it before the give.</summary>
    public Appraisal Appraisal() => new(
        new IdentifyResponseMsg(
            Guid,
            Flags is { } flags ? (IdentifyResponseFlags)flags : IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.DidStatsTable | IdentifyResponseFlags.SpellBook,
            true,
            Ints,
            Int64s ?? ImmutableDictionary<uint, long>.Empty,
            Bools ?? ImmutableDictionary<uint, bool>.Empty,
            Floats ?? ImmutableDictionary<uint, double>.Empty,
            Strings ?? ImmutableDictionary<uint, string>.Empty,
            DataIds,
            Spells,
            Armor,
            null,
            Weapon,
            null,
            ArmorEnchantments,
            WeaponEnchantments,
            ResistEnchantments,
            null),
        0,
        0);

    /// <summary>It as a candidate of her gear rules (<see cref="LoreSpend.Wants"/> reads the pieces that wait on her Arcane Lore).</summary>
    public GearCandidate Candidate() => new(Guid, Name, ItemType, ValidLocations, Coverage, Burden, Appraisal());
}

/// <summary>A piece to give the bot, and why.</summary>
/// <param name="Guid">The item.</param>
/// <param name="Kind">What it is.</param>
/// <param name="Why">Why it is banked, for the log.</param>
public readonly record struct BankDeposit(uint Guid, BankedKind Kind, string Why);

/// <summary>
/// M6 item 17 R5 (m6-plan.md section 3.3, D141-D144; the owner's ruling of 2026-11-21: the loot rules may bank a piece with the bot, so it costs her no pack slot and no burden): her book of the pieces the real bot holds for her, and the rule of what goes to it and what
/// comes back. <see cref="Shared"/> is the one book of the session, as <c>SaleDesk.Packs</c> is, so every stop and her Arcane Lore spend read the same pieces.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>What is banked</b> (<see cref="Deposits"/>): a wearable she holds, not worn, that the gear keep holds and that casts a Major or better cantrip of use to her (<see cref="BankedKind.Kept"/>, the best rank first;
/// docs/rating.md section 14). With no keep acting no wearable is banked: it rides with her until the first town visit's keep judges it. A caster she does not wield whose element another caster she keeps holds, while she
/// keeps at least <see cref="CharacterRole.CastersWanted"/> casters. A piece with no appraisal is not judged: the stop appraises it first (<c>BuffBotStation</c>). A pinned piece and a weenie a standing keep names are never
/// banked (docs/instructions.md section 4, "Pins and keeps").</item>
/// <item><b>What comes back</b> (<see cref="AskBacks"/>): the pieces the stop's room plan asks (<see cref="Quartermaster.GearKeep.Room"/>: those the keep does not hold and those it lets go for room or for the ceiling), a caster
/// while she holds fewer casters than her floor wants, and the pieces of the armour set she puts on. Her wear pick decides what she wears.</item>
/// <item><b>The book follows the bot</b> (<see cref="Sync"/>): the bot's <c>held</c> list is the truth. A piece the bot holds that her book lacks (a restart lost the book) is asked back, to be judged anew; one in her book the bot does
/// not hold is dropped, loudly.</item>
/// <item><b>Her Arcane Lore</b> counts the banked great pieces as her own (<see cref="Candidates"/>, read by <see cref="LoreSpend.HeldPieces"/>): a piece in the bank still waits on her Lore.</item>
/// </list>
/// </remarks>
public sealed class BankBook
{
    /// <summary>The top bits of the ids her rules read banked pieces by (<see cref="BankedPiece.Guid"/>).</summary>
    public const uint GuidBase = 0x0BA00000;

    private readonly SortedDictionary<int, BankedPiece> _pieces = [];

    /// <summary>The session's one book.</summary>
    public static BankBook Shared { get; } = new();

    /// <summary>The pieces, by number.</summary>
    public IReadOnlyCollection<BankedPiece> Pieces => _pieces.Values;

    /// <summary>The banked great pieces, and the pieces the gear keep holds, as her gear rules' candidates.</summary>
    public IReadOnlyList<GearCandidate> Candidates() => [.. _pieces.Values.Where(p => p.Kind is BankedKind.Great or BankedKind.Kept).Select(p => p.Candidate())];

    /// <summary>Writes a piece into the book (the bot's number is its key).</summary>
    /// <param name="piece">The piece.</param>
    public void Add(BankedPiece piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        _pieces[piece.Number] = piece;
    }

    /// <summary>Takes a piece out of the book.</summary>
    /// <param name="number">The bot's number.</param>
    public bool Remove(int number) => _pieces.Remove(number);

    /// <summary>Empties the book (a test; a new character).</summary>
    public void Clear() => _pieces.Clear();

    /// <summary>The piece of a number, or null.</summary>
    /// <param name="number">The bot's number.</param>
    public BankedPiece? Find(int number) => _pieces.TryGetValue(number, out var p) ? p : null;

    /// <summary>
    /// The book set to the bot's <c>held</c> list: its pieces not in the list are dropped (each logged); the list's numbers not in the book are returned, to be asked back and judged anew.
    /// </summary>
    /// <param name="held">The bot's list: number and name.</param>
    /// <param name="log">Where each change is logged.</param>
    public List<int> Sync(IReadOnlyList<(int Number, string Name)> held, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(log);
        var c = CultureInfo.InvariantCulture;
        var numbers = held.Select(h => h.Number).ToHashSet();
        foreach (var gone in _pieces.Keys.Where(n => !numbers.Contains(n)).ToArray())
        {
            log(string.Create(c, $"bank: #{gone} '{_pieces[gone].Name}' is in her book but the bot does not list it: dropped from the book"));
            _pieces.Remove(gone);
        }

        var unknown = new List<int>();
        foreach (var (number, name) in held)
        {
            if (!_pieces.ContainsKey(number))
            {
                log(string.Create(c, $"bank: the bot holds #{number} '{name}' for her, which her book lacks (a restart): it is asked back, to be judged anew"));
                unknown.Add(number);
            }
        }

        return unknown;
    }

    /// <summary>Why a piece whose record is not whole is asked back (<see cref="BankedPiece.ReadAgain"/>), for the log.</summary>
    public const string ReadAgainWhy = "her record of it holds no armour protections (made before the book kept the whole appraisal): read again in her pack, weighed by the next visit's keep";

    /// <summary>The record of a piece she holds now, read before the give (null when its object or appraisal is not read).</summary>
    /// <param name="state">The read model.</param>
    /// <param name="guid">The item.</param>
    /// <param name="number">The bot's number for it.</param>
    /// <param name="kind">What it is.</param>
    public static BankedPiece? Record(GameState state, uint guid, int number, BankedKind kind)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.Objects.TryGet(guid, out var o) || o is null || !state.Appraisals.TryGet(guid, out var a) || a is null || a.IsNotFound)
        {
            return null;
        }

        var candidate = SelfEquipJudge.CandidateOf(state, o);
        return new BankedPiece(number, o.Name, o.Weenie.WeenieClassId, kind, candidate.ItemType, candidate.ValidLocations, candidate.Coverage, candidate.Burden, a.Ints.ToImmutableDictionary(), a.DataIds.ToImmutableDictionary(), a.SpellBook)
        {
            Flags = (uint)a.Flags,
            Int64s = a.Int64s.ToImmutableDictionary(),
            Bools = a.Bools.ToImmutableDictionary(),
            Floats = a.Floats.ToImmutableDictionary(),
            Strings = a.Strings.ToImmutableDictionary(),
            Armor = a.Armor,
            Weapon = a.Weapon,
            ArmorEnchantments = a.ArmorEnchantments,
            WeaponEnchantments = a.WeaponEnchantments,
            ResistEnchantments = a.ResistEnchantments,
        };
    }

    /// <summary>What she gives the bot now (see the class).</summary>
    /// <param name="state">The read model.</param>
    /// <param name="spellName">A spell's name by id (the great cantrips' names: the session's spell table).</param>
    /// <param name="log">Where a piece a pin or a keep holds back is named, or null.</param>
    /// <param name="gearKeep">The gear keep that acts, or null: no wearable is banked. Set, a wearable is banked only when the keep holds it, as <see cref="BankedKind.Kept"/>, the highest worth first.</param>
    /// <param name="released">The pieces the keep let go since its plan (no longer held), or null.</param>
    public static List<BankDeposit> Deposits(GameState state, Func<uint, string?> spellName, Action<string>? log = null, Quartermaster.GearKeepPlan? gearKeep = null, IReadOnlySet<uint>? released = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spellName);
        var q = state.Self.Qualities;
        var skills = new QualitiesSkills(q);
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        var deposits = new List<BankDeposit>();
        var pieces = new List<(BankDeposit Deposit, double Burden, int Rank)>();
        var casters = new List<(uint Guid, string Name, bool Wielded, bool Usable, bool Great, uint Element, string? HeldBack)>();
        var pins = Quartermaster.Wardrobe.For(state);
        var salvage = Quartermaster.SalvageGoals.For(state);
        var bags = new List<BankDeposit>();
        var keeps = Quartermaster.OrderKeeps.For(state);
        var set = Quartermaster.ArmourSetMemory.For(state).Plan;
        void Kept(uint guid, string name, string why) => log?.Invoke(string.Create(CultureInfo.InvariantCulture, $"bank: '{name}' 0x{guid:X8} is {why}: not banked"));
        foreach (var g in guids)
        {
            if (!state.Objects.TryGet(g, out var o) || o is null || (o.ItemType & ContainerItemType) != 0)
            {
                continue;
            }

            if (CarriedScrolls.SpellOf(o) is not null)
            {
                Kept(g, o.Name, "a scroll carried to be read (the owner, 2026-12-11)");
                continue;
            }

            // docs/instructions.md section 4, "Pins and keeps": a pinned piece and a weenie a standing keep names stay with her
            var heldBack = RareItems.Is(o) ? Quartermaster.SaleVerdict.RareKept : pins.IsPinned(g) ? "pinned (policy)" : keeps.ReasonOf(o.Weenie.WeenieClassId) is { } keep ? "kept by an order (" + keep + ")" : null;
            var a = state.Appraisals.TryGet(g, out var read) && read is not null && !read.IsNotFound ? read : null;
            var wielded = state.Self.Inventory.Find(g).Kind == InventoryPlaceKind.Equipped || o.Weenie.WielderId is > 0;
            if (salvage.StoresBag(o))
            {
                if (Scenarios.WrenOffice.Paired(state))
                {
                    Kept(g, o.Name, "reserved for Wren");
                    continue;
                }
                if (heldBack is { } held_)
                {
                    Kept(g, o.Name, held_);
                }
                else
                {
                    bags.Add(new BankDeposit(g, BankedKind.Salvage, "a full bag of salvage"));
                }

                continue;
            }

            var great = a is not null && CantripRoom.IsUsefulGreatPiece(state, g, spellName);
            if ((o.ItemType & SelfEquipJudge.CasterType) != 0)
            {
                if (Scenarios.WrenCasters.Held(state, o) || (Scenarios.WrenCasters.Active(state) && a != null && WarFactor.RendsFire(a)))
                    heldBack ??= "reserved for Fire Rending review";
                casters.Add((g, o.Name, wielded, a is not null && SelfEquipJudge.WieldUnmet(a, skills) is null, great, (uint)Math.Max(0, a?.Int(SelfEquipJudge.DamageTypeInt) ?? 0), heldBack));
                continue;
            }

            if (wielded)
            {
                continue;
            }

            if (set.Holds(g))
            {
                log?.Invoke(string.Create(CultureInfo.InvariantCulture, $"bank: '{o.Name}' 0x{g:X8} is a piece of the armour set she is putting on: not banked"));
                continue;
            }

            // docs/rating.md, "The gear keep": one question, whether the keep holds the piece; one it does not hold is the sale's, and with no keep acting no wearable is banked
            if (gearKeep?.Of(g) is { Held: true } held && released?.Contains(g) != true)
            {
                if ((heldBack ?? (held.NeverLetGo ? held.Why : null)) is { } stays)
                {
                    Kept(g, o.Name, stays);
                    continue;
                }

                if (!great)
                {
                    // docs/milestones/m6-finalization.md R8: only pieces with a cantrip of Major or better that is of use to her are banked; a plainer piece the keep holds rides with her
                    Kept(g, o.Name, "held by the gear keep with no Major or better cantrip of use to her (only those are banked)");
                    continue;
                }

                pieces.Add((new BankDeposit(g, BankedKind.Kept, Quartermaster.GearKeep.Line(held, false)["gear-keep: ".Length..]), held.Worth, gearKeep.RankOf(g)));
            }
        }

        deposits.AddRange(pieces.OrderBy(p => p.Rank).ThenBy(p => p.Deposit.Guid).Select(p => p.Deposit)); // the keep's rank, the highest worth first: the room goes to the best pieces
        var kept = casters.Where(x => x.Wielded || x.Usable).ToList();
        foreach (var x in casters.Where(x => !x.Wielded && x.Great).OrderBy(x => x.Guid))
        {
            var others = kept.Where(k => k.Guid != x.Guid).ToList();
            if (others.Count >= state.Policy.Role.CastersWanted && others.Any(k => k.Element == x.Element))
            {
                if (x.HeldBack is { } why)
                {
                    Kept(x.Guid, x.Name, why); // it stays with her and counts among the casters she keeps
                    continue;
                }

                deposits.Add(new BankDeposit(x.Guid, BankedKind.Caster, string.Create(CultureInfo.InvariantCulture, $"a great caster she does not wield: {others.Count} other casters stay with her, one of its element 0x{x.Element:X}")));
                kept.RemoveAll(k => k.Guid == x.Guid);
            }
        }

        deposits.AddRange(bags.OrderBy(d => d.Guid)); // after the gear and the casters: a bag never takes their room
        return deposits;
    }

    /// <summary>
    /// The banked pieces to ask back now, with why (see the class): the stop's room plan's asks, a caster while she holds fewer than her floor wants, and every piece of an armour set the wardrobe wants that the bot holds.
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="room">The gear keep's room plan of this stop, or null when no keep acts: no wearable is asked back but the set's.</param>
    public List<(BankedPiece Piece, string Why)> AskBacks(GameState state, Quartermaster.GearKeepRoom? room = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        List<(BankedPiece Piece, string Why)> back = room is null ? [] : [.. room.AskBack.Where(a => Find(a.Piece.Number) is not null)];
        back.AddRange(CasterBack(state));
        foreach (var p in Quartermaster.ArmourSetMemory.For(state).Plan.At(Quartermaster.ArmourPlace.Koji))
        {
            if (Find(p.BankNumber) is { } piece && back.All(b => b.Piece.Number != piece.Number))
            {
                back.Add((piece, "a piece of the full armour set she puts on in place of her robe"));
            }
        }

        return back;
    }

    private List<(BankedPiece Piece, string Why)> CasterBack(GameState state)
    {
        var back = new List<(BankedPiece, string)>();
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        var held = guids.Count(g => state.Objects.TryGet(g, out var o) && o is not null && (o.ItemType & SelfEquipJudge.CasterType) != 0);
        foreach (var p in _pieces.Values.Where(p => p.Kind == BankedKind.Caster))
        {
            if (held >= state.Policy.Role.CastersWanted)
            {
                break;
            }

            back.Add((p, string.Create(CultureInfo.InvariantCulture, $"she holds {held} caster(s), under her floor's {state.Policy.Role.CastersWanted}")));
            held++;
        }

        return back;
    }

    /// <summary>ACE's ItemType bit of a container (a pack): never banked.</summary>
    private const uint ContainerItemType = 0x200;
}
