using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Housing;

/// <summary>Where one piece an order names was last seen: a chest of the owned house, in this session's view of it or an earlier session's; or her packs, when she holds it already.</summary>
/// <param name="Guid">The piece.</param>
/// <param name="Name">Its name as the view lists it.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Chest">The chest that listed it; 0 when she holds it.</param>
/// <param name="Earlier">True when only an earlier session's view of that chest lists it.</param>
/// <param name="Held">True when she holds it already (a piece an earlier take of the same order took before a cut): no chest is opened for it.</param>
public readonly record struct StoredPiece(uint Guid, string Name, uint Wcid, uint Chest, bool Earlier, bool Held = false);

/// <summary>What a retrieve or discard order's check answers.</summary>
public enum StorageOrderAnswer
{
    /// <summary>Every piece is in a chest view: the order may be taken.</summary>
    Run,

    /// <summary>Not readable yet (the house status unread): it waits.</summary>
    Hold,

    /// <summary>A fact it cannot run against: refused by name.</summary>
    Refuse,
}

/// <summary>A retrieve or discard order's check.</summary>
/// <param name="Answer">What it answers.</param>
/// <param name="Token">The refusal's or the hold's token; <see cref="StorageOrderRule.RunToken"/> for a run.</param>
/// <param name="Detail">Why, in words, naming each piece.</param>
/// <param name="Pieces">Where each piece was last seen, for a run; empty otherwise.</param>
public sealed record StorageOrderVerdict(StorageOrderAnswer Answer, string Token, string Detail, IReadOnlyList<StoredPiece> Pieces);

/// <summary>
/// The retrieve and discard orders' rule, pure (docs/session.md section 117, "Retrieve and discard"): the pieces an order names, read from its line, and the check at its ask. A piece is found in the owned house's chests by the
/// views this session read, else by an earlier session's (<see cref="VillaChestMemory.Earlier"/>), only to know where to look and to refuse an unknown guid early; the storage trip opens the chest and reads its live view.
/// </summary>
public static class StorageOrderRule
{
    /// <summary>The token of a run.</summary>
    public const string RunToken = "run";

    /// <summary>The refusal when no owned house this file knows stands.</summary>
    public const string NoVilla = "no-villa";

    /// <summary>The hold while the house status is unread.</summary>
    public const string StatusUnread = VillaOrderRule.StatusUnread;

    /// <summary>The refusal when the walk to the house portal is not established (<see cref="StorageTripStation.WalkEstablished"/>).</summary>
    public const string WalkMissing = "walk-missing";

    /// <summary>The refusal of a guid no chest view lists and the buff bot does not hold.</summary>
    public const string NotInStorage = "not-in-storage";

    /// <summary>The refusal of a discard of a piece the buff bot holds: his own drop order discards it.</summary>
    public const string KojiHolds = "koji-holds";

    /// <summary>The refusal of a discard of a quest material (the owner's ruling of 2026-11-23: quest materials stay with her).</summary>
    public const string QuestMaterial = "quest-material";

    /// <summary>The end of a piece the trip did not find in the chests it opened.</summary>
    public const string NotInChest = "not-in-chest";

    /// <summary>The end of a piece her main pack had no slot or burden for.</summary>
    public const string NoRoom = "no-room";

    /// <summary>The end of a piece whose move into her pack the server refused.</summary>
    public const string TakeRefused = "take-refused";

    /// <summary>The refusal of a retrieve of a piece the buff bot holds: not built (<see cref="KojiTodo"/>).</summary>
    public const string KojiNotBuilt = "not-built";

    /// <summary>The TODO a retrieve of the buff bot's piece names: his piece comes back under a new guid, which is not mapped to the number he holds it by.</summary>
    public const string KojiTodo = "m7-retrieve-koji";

    /// <summary>The done outcome's prefix of a retrieve: <c>retrieved:&lt;n&gt;</c>.</summary>
    public const string RetrievedPrefix = "retrieved:";

    /// <summary>The done outcome of a discard: the pieces are held, on the discard list, until the next town trip drops them at home.</summary>
    public const string HeldToDiscard = "held-to-discard";

    /// <summary>The done outcome of a discard of pieces she carries: each was dropped where she stood and is gone from her packs.</summary>
    public const string Dropped = "dropped";

    /// <summary>The refusal of a discard of a pinned piece she carries: the owner's unpin goes first.</summary>
    public const string Pinned = "pinned";

    /// <summary>The refusal of a discard of a piece neither in her packs nor in a villa she owns.</summary>
    public const string NotHeld = "not-held";

    /// <summary>The end of a carried piece whose weenie the owner keeps: the unkeep goes first.</summary>
    public const string Kept = "kept";

    /// <summary>The end of a carried piece that is attuned: ACE refuses its drop (Player_Inventory.cs:1389-1393 @95ef426d).</summary>
    public const string Attuned = "attuned";

    /// <summary>The end of a carried piece whose appraisal did not come: whether it is attuned is unread, so it is not dropped.</summary>
    public const string Unappraised = "unappraised";

    /// <summary>The end of a worn piece that did not come off.</summary>
    public const string TakeOffRefused = "take-off-refused";

    /// <summary>The end of a carried piece still in her packs after its drop.</summary>
    public const string DropRefused = "drop-refused";

    /// <summary>
    /// The guids of an order's <c>items</c> (<c>0x80001234,0x80005678</c>): 1 to <see cref="VillaFacts.ChestItems"/> (a chest's item slots), each a hex guid from 1 with its <c>0x</c>, none twice. Null with <paramref name="fault"/> in
    /// words when the text does not read.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="fault">Why it does not read; empty when it does.</param>
    public static IReadOnlyList<uint>? ParseItems(string? text, out string fault)
    {
        fault = string.Empty;
        if (string.IsNullOrWhiteSpace(text))
        {
            fault = "items names no piece";
            return null;
        }

        var words = text.Split(',');
        if (words.Length > VillaFacts.ChestItems)
        {
            fault = string.Create(CultureInfo.InvariantCulture, $"items names {words.Length} pieces; at most {VillaFacts.ChestItems} (a chest's item slots)");
            return null;
        }

        var guids = new List<uint>(words.Length);
        foreach (var word in words)
        {
            var w = word.Trim();
            if (w.Length is < 3 or > 10 || !w.StartsWith("0x", StringComparison.OrdinalIgnoreCase) || !uint.TryParse(w.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var guid) || guid == 0)
            {
                fault = $"'{w}' is not a guid (0x80001234)";
                return null;
            }

            if (guids.Contains(guid))
            {
                fault = string.Create(CultureInfo.InvariantCulture, $"0x{guid:X8} is named twice");
                return null;
            }

            guids.Add(guid);
        }

        return guids;
    }

    /// <summary>The guids as an order's line writes them: <c>0x80001234,0x80005678</c>, in the order given.</summary>
    /// <param name="guids">The guids.</param>
    public static string ItemsText(IEnumerable<uint> guids) => string.Join(',', (guids ?? throw new ArgumentNullException(nameof(guids))).Select(g => string.Create(CultureInfo.InvariantCulture, $"0x{g:X8}")));

    /// <summary>
    /// The check of an order at its ask and again at its take: the house status read (else it holds <see cref="StatusUnread"/>); an owned house this file knows (<see cref="NoVilla"/>) whose portal walk is established
    /// (<see cref="WalkMissing"/>); then each piece in order: one the buff bot holds is <see cref="KojiHolds"/> for a discard and <see cref="KojiNotBuilt"/> for a retrieve; one she holds already counts as found (a take before a
    /// cut may have taken it); one no chest view lists is <see cref="NotInStorage"/>; a discard of a quest material is <see cref="QuestMaterial"/>. Room is not read here: the take reads it.
    /// <para>A discard whose every piece she holds needs no villa: no house check is read, and the pieces are dropped where she stands. A discard of a pinned piece she holds is <see cref="Pinned"/>; with no villa, one she
    /// does not hold is <see cref="NotHeld"/>.</para>
    /// </summary>
    /// <param name="discard">True for a discard, false for a retrieve.</param>
    /// <param name="guids">The pieces.</param>
    /// <param name="status">The house status.</param>
    /// <param name="house">The owned house this file knows, or null.</param>
    /// <param name="memory">The chests' views.</param>
    /// <param name="botHolds">The name of the piece the buff bot holds under a guid, or null.</param>
    /// <param name="holds">The piece she holds under a guid (its weenie and name), or null.</param>
    /// <param name="materials">The quest materials she keeps, read only for a discard.</param>
    /// <param name="pinned">True for a piece pinned now, read only for a discard of a piece she holds; null: none is.</param>
    public static StorageOrderVerdict Judge(bool discard, IReadOnlyList<uint> guids, HouseOwnership status, VillaHouse? house, VillaChestMemory memory, Func<uint, string?> botHolds, Func<uint, ChestThing?> holds, Func<QuestMaterials> materials, Func<uint, bool>? pinned = null)
    {
        ArgumentNullException.ThrowIfNull(guids);
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(botHolds);
        ArgumentNullException.ThrowIfNull(holds);
        ArgumentNullException.ThrowIfNull(materials);
        var c = CultureInfo.InvariantCulture;
        var fromChest = discard ? guids.FirstOrDefault(g => botHolds(g) is null && holds(g) is null) : 0u; // a discard of pieces she holds and the bot's reads no house
        if (!discard || fromChest != 0)
        {
            if (status == HouseOwnership.Unknown)
            {
                return Hold(StatusUnread, "the house status is unread: it is asked once a session, and the order waits for the answer");
            }

            if (status != HouseOwnership.Owned || house is null)
            {
                var none = status == HouseOwnership.Owned ? "the owned house is in no block this file knows (TODO(villa-more-houses))" : "the account owns no villa";
                return discard
                    ? Refuse(NotHeld, string.Create(c, $"0x{fromChest:X8} is not in her packs, and {none} to take it from"))
                    : Refuse(NoVilla, status == HouseOwnership.Owned ? none : none + ": there are no chests to take from");
            }

            if (!StorageTripStation.WalkEstablished(house))
            {
                return Refuse(WalkMissing, string.Create(c, $"the walk to house {house.HouseId}'s portal is not established ({house.PortalWalkTodo})"));
            }
        }

        var pieces = new List<StoredPiece>(guids.Count);
        QuestMaterials? kept = null;
        foreach (var guid in guids)
        {
            if (botHolds(guid) is { } held)
            {
                return discard
                    ? Refuse(KojiHolds, string.Create(c, $"0x{guid:X8} '{held}' is held by the buff bot: his own drop order discards it, not hers"))
                    : Refuse(KojiNotBuilt, string.Create(c, $"TODO({KojiTodo}): 0x{guid:X8} '{held}' is held by the buff bot; taking it back by order is not built (it comes back under a new guid, which is not mapped to his number for it); nothing was done"));
            }

            var piece = holds(guid) is { } own ? new StoredPiece(guid, own.Name, own.Wcid, 0, false, Held: true) : Find(house!, memory, guid);
            if (piece is not { } found)
            {
                return Refuse(NotInStorage, string.Create(c, $"0x{guid:X8} is in no chest of house {house!.HouseId} as last seen (this session's views and an earlier session's), not in her packs, and the buff bot does not hold it"));
            }

            if (discard && (kept ??= materials()).QuestOf(found.Wcid) is { } quest)
            {
                return Refuse(QuestMaterial, string.Create(c, $"0x{guid:X8} '{found.Name}' is a quest material (the quest {quest} uses it): quest materials stay with her"));
            }

            if (discard && found.Held && pinned?.Invoke(guid) == true)
            {
                return Refuse(Pinned, string.Create(c, $"0x{guid:X8} '{found.Name}' is pinned: send its unpin first (/unpin 0x{guid:X8}, or the policy tool's unpin), then the discard"));
            }

            pieces.Add(found);
        }

        var where = string.Join("; ", pieces.Select(p => p.Held
            ? string.Create(c, $"0x{p.Guid:X8} '{p.Name}' in her packs already")
            : string.Create(c, $"0x{p.Guid:X8} '{p.Name}' in the chest 0x{p.Chest:X8}{(p.Earlier ? " (an earlier session's view)" : string.Empty)}")));
        var lead = !discard || fromChest != 0 ? string.Create(c, $"{pieces.Count} piece(s) to take from house {house!.HouseId}") : string.Create(c, $"{pieces.Count} piece(s) she carries, to drop where she stands");
        return new StorageOrderVerdict(StorageOrderAnswer.Run, RunToken, $"{lead}: {where}", pieces);
    }

    /// <summary>Where <paramref name="guid"/> was last seen in <paramref name="house"/>'s chests: this session's view of a chest first, else an earlier session's; null when none lists it.</summary>
    /// <param name="house">The house.</param>
    /// <param name="memory">The chests' views.</param>
    /// <param name="guid">The piece.</param>
    public static StoredPiece? Find(VillaHouse house, VillaChestMemory memory, uint guid)
    {
        ArgumentNullException.ThrowIfNull(house);
        ArgumentNullException.ThrowIfNull(memory);
        foreach (var chest in house.Chests)
        {
            var earlier = !memory.Read(chest.Guid);
            var things = earlier ? memory.Earlier(chest.Guid)?.Things ?? [] : memory.Holding(chest.Guid);
            foreach (var thing in things)
            {
                if (thing.Guid == guid)
                {
                    return new StoredPiece(guid, thing.Name, thing.Wcid, chest.Guid, earlier);
                }
            }
        }

        return null;
    }

    private static StorageOrderVerdict Hold(string token, string detail) => new(StorageOrderAnswer.Hold, token, detail, []);

    private static StorageOrderVerdict Refuse(string token, string detail) => new(StorageOrderAnswer.Refuse, token, detail, []);
}
