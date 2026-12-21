using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>What <see cref="ArmourSetSwap.Run"/> did; the caller makes it and reads it when the coroutine ends.</summary>
public sealed class ArmourSwapResult
{
    /// <summary>True once the swap was tried (its check before passed).</summary>
    public bool Tried { get; internal set; }

    /// <summary>True when every piece of the set is worn after and no part of the body is bare.</summary>
    public bool Worn { get; internal set; }

    /// <summary>The pieces put on.</summary>
    public int Put { get; internal set; }

    /// <summary>
    /// True when a piece the plan has on her or in her packs is gone: the plan is older than what she wears (try 5, 2026-11-26 08:37:25 UTC: the plan of 07:02 named Leather Vest 0x8000513F, which a later equip pass had
    /// replaced), so the caller drops it and the next resupply plans again.
    /// </summary>
    public bool Stale { get; internal set; }

    /// <summary>Why, in words: the named refusal of the check before, or the outcome.</summary>
    public string Why { get; internal set; } = "not run";
}

/// <summary>
/// The swap to a whole armour set (<see cref="ArmourSetRule"/>) as one act, check, act, check. Before: every piece of the set worn already or in her packs, no piece to take off pinned, a main-pack slot for each piece that comes
/// off. Act: the pieces in the set's way off to the main pack, then each piece of the set on. After: every piece worn and no part of the body bare. A piece that will not go on is the one named recovery
/// <c>armour-set-undo</c>: the pieces put on come off and the pieces taken off go back on. The robe stays in her pack for its return to its giver (an attuned piece no vendor is offered). docs/session.md section 65,
/// "The cantrip set".
/// </summary>
public static class ArmourSetSwap
{
    /// <summary>The swap of <paramref name="plan"/> (a <see cref="ArmourSetKind.Wear"/> plan, or a fetch whose pieces have all come in).</summary>
    /// <param name="session">The session.</param>
    /// <param name="plan">The set.</param>
    /// <param name="log">Where each step is logged.</param>
    /// <param name="describe">A handle's outcome in words.</param>
    /// <param name="result">What the swap did.</param>
    /// <param name="context">The journey's spell table and cast settings, when available.</param>
    public static IEnumerable<ActionHandle?> Run(IGameSessionView session, ArmourSetPlan plan, Action<string> log, Func<ActionHandle, string> describe, ArmourSwapResult result, JourneyContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(describe);
        ArgumentNullException.ThrowIfNull(result);
        var c = CultureInfo.InvariantCulture;
        var state = session.State;
        bool IsWorn(uint g) => state.Self.Inventory.Contains(g) && state.Self.Inventory.Find(g).Kind == InventoryPlaceKind.Equipped;
        bool InPack(uint g) => state.Self.Inventory.Contains(g) && !IsWorn(g);
        if (!plan.Wanted)
        {
            result.Why = "the plan wants no set (" + plan.Token + ")";
            yield break;
        }

        // her book's guid of a banked piece is not the item's: a fetched piece is found again by its name and weenie class in the pack (BankBook.Record keeps both)
        var on = new List<(uint Guid, string Name, uint Valid)>();
        foreach (var p in plan.Pieces)
        {
            var guid = p.Place == ArmourPlace.Koji ? FetchedGuid(state, p) : p.Guid;
            if (guid == 0 || !(IsWorn(guid) || InPack(guid)))
            {
                result.Stale = p.Place is ArmourPlace.Worn or ArmourPlace.Pack;
                result.Why = string.Create(c, $"armour-set-piece-away: {p} is not on her or in her packs{(result.Stale ? "; the plan is older than what she wears: it is dropped and the next resupply plans again" : string.Empty)}");
                log("armour set: swap not made (named: " + result.Why + "): what she wears stays on");
                yield break;
            }

            on.Add((guid, p.Piece.Name, state.Objects.TryGet(guid, out var o) ? o.Weenie.ValidLocations ?? p.Piece.ValidLocations : p.Piece.ValidLocations));
        }

        var off = plan.TakeOff.Where(w => IsWorn(w.Guid)).ToList();
        if (off.FirstOrDefault(w => Wardrobe.For(state).IsPinned(w.Guid)) is { } pinned)
        {
            result.Why = string.Create(c, $"armour-set-pinned: '{pinned.Name}' 0x{pinned.Guid:X8} is pinned and never taken off");
            log("armour set: swap not made (named: " + result.Why + ")");
            yield break;
        }

        if (PackView.MainPackFree(state) < off.Count)
        {
            result.Why = string.Create(c, $"armour-set-no-slot: {off.Count} piece(s) come off and the main pack has {PackView.MainPackFree(state)} free slot(s)");
            log("armour set: swap not made (named: " + result.Why + "): what she wears stays on");
            yield break;
        }

        if (context is not null)
        {
            var incoming = on.Select((item, i) => plan.Pieces[i].Piece with { Guid = item.Guid })
                .Where(p => !IsWorn(p.Guid)).ToList();
            var activation = new GearActivation(incoming, off.Select(w => w.Guid).ToHashSet());
            foreach (var h in activation.Prepare(session, context, log)) { yield return h; }
            if (activation.Problem is { } problem)
            {
                result.Why = problem;
                yield break;
            }
        }

        result.Tried = true;
        log(string.Create(c, $"armour set: swap: check before: {on.Count} piece(s) of the set on her or in her packs ({string.Join(", ", on.Select(x => $"'{x.Name}' 0x{x.Guid:X8}{(IsWorn(x.Guid) ? " (worn)" : string.Empty)}"))}); {off.Count} to take off ({string.Join(", ", off.Select(w => $"'{w.Name}' 0x{w.Guid:X8}"))}); main pack {PackView.MainPackFree(state)} free"));
        var tookOff = new List<WornPiece>();
        string? failed = null;
        foreach (var w in off)
        {
            var move = session.Actions.MoveToPack(w.Guid, state.Self.Guid, 0, ActionSource.Automation);
            yield return move;
            if (IsWorn(w.Guid))
            {
                failed = string.Create(c, $"'{w.Name}' stayed on ({describe(move)})");
                break;
            }

            tookOff.Add(w);
            log(string.Create(c, $"armour set: swap: '{w.Name}' 0x{w.Guid:X8} off to the main pack: {describe(move)}"));
        }

        var put = new List<uint>();
        foreach (var (guid, name, valid) in on)
        {
            if (failed is not null)
            {
                break;
            }

            if (IsWorn(guid))
            {
                continue;
            }

            var wield = new WieldResult();
            foreach (var h in Wardrobe.PutOn(session, new WieldRequest(guid) { Name = name, Valid = valid }, wield)) { yield return h; }

            log(string.Create(c, $"armour set: swap: '{name}' 0x{guid:X8} on at 0x{wield.Location:X}: {wield.Outcome(describe)}; check after: {(IsWorn(guid) ? "worn" : "not worn")}"));
            if (!IsWorn(guid))
            {
                failed = string.Create(c, $"'{name}' would not go on");
                break;
            }

            put.Add(guid);
        }

        var bare = GearFloor.BareParts(SelfEquipJudge.Worn(state));
        if (failed is null && bare == 0 && on.All(x => IsWorn(x.Guid)))
        {
            result.Worn = true;
            result.Put = put.Count;
            result.Why = string.Create(c, $"the set of {on.Count} is worn, {put.Count} put on, {tookOff.Count} taken off");
            log(string.Create(c, $"armour set: swap done: check after: every one of the {on.Count} pieces is worn and no part of the body is bare; {string.Join(", ", tookOff.Select(w => $"'{w.Name}'"))} in the main pack"));
            yield break;
        }

        result.Why = failed ?? string.Create(c, $"the body is bare at 0x{bare:X} ({GearFloor.PartNames(bare)}) with the set on");
        log(string.Create(c, $"WARNING: armour set: swap: recovery=armour-set-undo: {result.Why}: the {put.Count} piece(s) put on come off and the {tookOff.Count} taken off go back on"));
        foreach (var guid in put)
        {
            var undo = session.Actions.MoveToPack(guid, state.Self.Guid, 0, ActionSource.Automation);
            yield return undo;
        }

        foreach (var w in tookOff)
        {
            var back = new WieldResult();
            foreach (var h in Wardrobe.PutOn(session, new WieldRequest(w.Guid) { Name = w.Name, Location = w.Location }, back)) { yield return h; }

            log(string.Create(c, $"armour set: swap: recovery: '{w.Name}' back on at 0x{w.Location:X}: {back.Outcome(describe)}; check: {(IsWorn(w.Guid) ? "worn again" : "NOT worn")}"));
        }
    }

    /// <summary>The item in her packs that a banked piece came back as (a give-back makes a new guid): the one of its weenie class and name not worn, or 0.</summary>
    /// <param name="state">The read model.</param>
    /// <param name="piece">The banked piece.</param>
    public static uint FetchedGuid(GameState state, OwnedArmour piece)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(piece);
        var guids = new List<uint>();
        GearInventory.Collect(state, guids);
        return guids.FirstOrDefault(g => state.Objects.TryGet(g, out var o) && o is not null && string.Equals(o.Name, piece.Piece.Name, StringComparison.Ordinal)
            && SelfEquipJudge.CandidateOf(state, o) is { } candidate && candidate.Coverage == piece.Piece.Coverage && candidate.ItemType == piece.Piece.ItemType);
    }

    /// <summary>The pieces of <paramref name="pieces"/> held by the bot that are not yet read in her packs (<see cref="FetchedGuid"/> finds none): the bot's give-back has not arrived, or its piece is not described yet.</summary>
    public static List<OwnedArmour> AwayFromBot(GameState state, IEnumerable<OwnedArmour> pieces)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(pieces);
        return pieces.Where(p => p.Place == ArmourPlace.Koji && FetchedGuid(state, p) == 0).ToList();
    }
}
