using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 14 pack rules, the coin float (the owner, 2026-11-13: change coin over a float into trade notes before the sale and between its rounds, so the payouts have free slots). ACE pays a sale in new coin stacks of at most 25,000 and refuses
/// the whole sale when the stacks do not fit the free slots (<c>Player_Commerce.cs</c> 176-191, 302-318 @95ef426d); a trade note costs 1.15 times its face and is changed back at 1.0 (<c>Vendor.GetSellCost</c> and <c>GetBuyCost</c>,
/// <c>Vendor.cs</c> 577-599), and up to 250 notes share a slot. So the coin the trip spends stays coin (a note changed back for a buy loses the 15% it cost), and every pyreal over it becomes notes before the sale: that coin would turn into
/// notes after the trip anyway, so changing it first costs nothing more and gives its slots to the payout.
/// </summary>
public static class CoinFloat
{
    /// <summary>One coin stack (ACE's Pyreal MaxStackSize).</summary>
    public const long Stack = ResupplyRun.CoinStackMax;

    /// <summary>
    /// The float for a trip that will spend <paramref name="spend"/>: the spend rounded up to whole coin stacks, at least one. A stack takes one slot whether it holds 1 pyreal or 25,000, so the float holds the slots the spend needs anyway
    /// and no more, and the round-up is the margin for a price the profile under-reads.
    /// </summary>
    /// <param name="spend">The trip's own spend (<see cref="Spend"/>).</param>
    public static long Of(long spend) => Math.Max(1, (Math.Max(0, spend) + Stack - 1) / Stack) * Stack;

    /// <summary>The coin stacks <paramref name="coin"/> takes when merged (ACE stacks coin to 25,000; the run merges the payout's stacks, <c>MergeCoin</c>).</summary>
    /// <param name="coin">The pyreals.</param>
    public static long Stacks(long coin) => (Math.Max(0, coin) + Stack - 1) / Stack;

    /// <summary>
    /// The trip's own spend at the profile's prices: every home stock line a vendor sells, under its keep, to its keep (an account formula's line is left out while every focus is held: <see cref="FociComponents"/>), and every town stock
    /// line under its trip line to its keep (bought on the way out, from the same purse). The scrolls and the leather set are not in it: they wait on the sale's coin (D123), and a note changed for them is named at the buy. The buff bot's
    /// fee ware is not in it either (its keep of 100, <c>platinum_scarab_keep</c>'s default, is 1,550,000 pyreals at Uziz, 62 coin stacks): a buy of it is paid from the trade notes, changed at the counter.
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="held">The count the pack holds of a weenie.</param>
    /// <param name="allFociHeld">True when every focus is held (the account formula's lines are suspended).</param>
    /// <param name="home">The home walk's part.</param>
    /// <param name="town">The town stock's part.</param>
    /// <param name="level">D138: her level; the buff bot's fee line alone (<see cref="TownStockLine.FeeOnly"/>) counts only from its level (0: never, a caller that does not say).</param>
    /// <param name="state">Her state, or null: with it the lines are those her role has a use for (<see cref="SupplyLines"/>), and the Mana Potion's is priced at its counters' keep (<see cref="LogisticsCounters.StockKeepOf"/>).</param>
    public static long Spend(HuntingGround ground, Func<uint, int> held, bool allFociHeld, out long home, out long town, int level = 0, GameState? state = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(held);
        home = 0;
        town = 0;
        foreach (var line in state is null ? ground.Supplies.Stock : SupplyLines.Home(state, ground))
        {
            if (ground.SupplierOf(line.Wcid) is null || FociComponents.IsAccountOnly(line.Wcid) || ground.SupplyPriceOf(line.Wcid) is not { } price || price <= 0)
            {
                continue;
            }

            var keep = state is null ? line.Keep : LogisticsCounters.StockKeepOf(line, state);
            home += (long)Math.Max(0, keep - held(line.Wcid)) * price;
        }

        foreach (var line in state is null ? ground.TownStock : SupplyLines.Town(state, ground))
        {
            var have = held(line.Wcid);
            if (line.Wcid == BuffBotWire.FeeWcid || (line.FeeOnly && level < line.FeeFromLevel))
            {
                continue; // the fee's ware is paid from the notes; under the bot's fee level nothing asks for its line
            }

            if (have < line.TripUnder && line.Price > 0)
            {
                town += (long)Math.Max(0, line.Keep - have) * line.Price;
            }
        }

        return home + town;
    }
}

/// <summary>M6 14 pack rules in the resupply run: the components rule (<see cref="FociComponents"/>) over every pack, and the coin float (<see cref="CoinFloat"/>).</summary>
public sealed partial class ResupplyRun
{
    private const uint FocusSlotType = 2;
    private Dictionary<uint, int>? _bookBurns;
    private readonly HashSet<uint> _ruleLogged = [];
    private readonly List<uint> _floatScratch = [];

    /// <summary>M6 14 pack rules: the components the rule sold this trip's sale offered (counted once a guid).</summary>
    public int ComponentsOffered { get; private set; }

    /// <summary>True when the pack holds the focus weenie <paramref name="wcid"/> (ACE lists a focus beside the side packs as ContainerType 2, <c>WorldObject.cs</c> 453-462 @95ef426d; one in the main pack counts too).</summary>
    private bool HoldsFocus(uint wcid)
    {
        foreach (var side in S.State.Self.Inventory.SidePacks)
        {
            if (side.ContainerType == FocusSlotType && S.State.Objects.TryGet(side.Guid, out var focus) && focus.Weenie.WeenieClassId == wcid)
            {
                return true;
            }
        }

        foreach (var (_, o) in PackItems())
        {
            if (o.Weenie.WeenieClassId == wcid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The components her book burns on the foci formula (<see cref="FociComponents.BookBurns(IEnumerable{uint}, IReadOnlyDictionary{uint, Lifestone.Data.Magic.SpellInfo}, out int)"/>), read once a trip; empty while the book is unread.</summary>
    private IReadOnlyDictionary<uint, int> BookBurns()
    {
        var book = S.State.Self.Spellbook;
        if (!book.IsKnown || book.Count == 0)
        {
            return new Dictionary<uint, int>();
        }

        if (_bookBurns is null)
        {
            _bookBurns = FociComponents.BookBurns(book.Spells.Keys, Context.Spells, out var unread);
            Log(Text($"pack rules: her book holds {book.Count} spells ({unread} not in the spell table); their foci formulas burn {_bookBurns.Count} components: {string.Join(", ", _bookBurns.Keys.Order().Select(w => Lifestone.Data.Magic.ComponentWeenies.TryGetByWcid(w, out var c) ? c.Name : w.ToString(CultureInfo.InvariantCulture)))}"));
        }

        return _bookBurns;
    }

    /// <summary>The components rule's verdict on one pack item (null: no component), logged once a trip with its rule name.</summary>
    private PackVerdict? ComponentVerdict(HuntingGround ground, uint guid, WorldObject o)
    {
        var wcid = o.Weenie.WeenieClassId;
        if (!FociComponents.IsComponent(wcid, o.ItemType))
        {
            return null;
        }

        var verdict = FociComponents.Judge(wcid, o.ItemType, SaleContext.AllFoci(S.State), BookBurns(), SupplyLines.Buys(S.State, ground, wcid));
        if (verdict is { } v && _ruleLogged.Add(guid))
        {
            Log(v.Line(o.Name, guid, (int)(o.Weenie.StackSize ?? 1)));
            if (v.Action == PackAction.Sell)
            {
                ComponentsOffered++;
            }
        }

        return verdict;
    }

    /// <summary>
    /// The items in her side packs (containers, not the foci) the sale may take: the components (<see cref="FociComponents"/>), the healing kits and the essences, and a piece the gear keep lets go, read where it lies
    /// (<see cref="SaleVerdict.Of"/>, the <c>side-pack-held</c> row). The sale's main-pack read does not see them, and ACE's sale takes any possession (<c>VerifySellItems</c>, Player_Commerce.cs 232-298 @95ef426d).
    /// </summary>
    private IEnumerable<(uint Guid, WorldObject Object)> SidePackSales()
    {
        var keep = GearKeepMemory.Deciding(S.State);
        foreach (var side in S.State.Self.Inventory.SidePacks)
        {
            if (side.ContainerType != 1)
            {
                continue;
            }

            foreach (var entry in S.State.Self.Inventory.ItemsIn(side.Guid))
            {
                if (entry.ContainerType == 0 && S.State.Objects.TryGet(entry.Guid, out var o)
                    && (SaleVerdict.SoldFromSidePack(o) || ((o.ItemType & SelfEquipJudge.CasterType) == 0 && keep(entry.Guid) is { Held: false })))
                {
                    yield return (entry.Guid, o);
                }
            }
        }
    }

    /// <summary>The items the pack rules dropped this trip.</summary>
    public int JunkDropped { get; private set; }

    /// <summary>M6 sprint (<c>m6-drop-refused</c>): the wait for a drop candidate's appraisal before its drop (Lifestone's own: an IdentifyObject is answered in one round trip, ACE's <c>Player.HandleActionIdentifyObject</c>, Player.cs:252 @95ef426d).</summary>
    private const double DropAppraisalSeconds = 3;

    /// <summary>
    /// M6 14 pack rules: the main pack's items the rules drop (<c>value-zero-drop</c>, <c>tinkering-tool</c>): check (still held, not worn, not dropped before), act (Drop: ACE puts it on the ground at her feet, where it rots in 5
    /// minutes, WorldObject_Decay.cs:18 @95ef426d), check (gone from the pack). One that stays (ACE refused it: an attuned piece, Player_Inventory.cs:1389-1393) is named and never tried again.
    /// M6 16 E5c2: what is dropped is the rule book's whole answer (<see cref="SaleVerdict.Of"/> is drop), where the pass asked the table alone behind two keeps of its own (dropped before, noted as kept aside). The sale's rows
    /// stand before the table now, so an item of no value that one of them keeps is no longer dropped: a mana stone the kit keeps, a stock, town stock or kit line.
    /// </summary>
    private IEnumerable<ActionHandle?> DropJunk(HuntingGround ground)
    {
        if (!_options.Loot || _options.Kit is not null)
        {
            yield break;
        }

        var junk = new List<(uint Guid, string Name, string Rule)>();
        var book = ReadBook(ground) with { Component = (guid, o) => ComponentVerdict(ground, guid, o) }; // the components rule names each component once a trip, as the sale does
        foreach (var (guid, o) in PackItems())
        {
            var answer = SaleVerdict.Of(guid, o, false, book);
            if (!answer.IsComponent && !Memory.Dropped.Contains(guid) && !Memory.KeptAside.Contains(guid) && _ruleLogged.Add(guid))
            {
                Log(PackRuleBook.Line(answer.Class, answer.Verdict, o.Name, guid, (int)(o.Weenie.StackSize ?? 1))); // each item the sale did not name gets its rule's line here, once a trip, as before; the row is now the verdict's
            }

            if (answer.Action == PackAction.Drop)
            {
                junk.Add((guid, o.Name, answer.Rule));
            }
        }

        foreach (var (guid, name, rule) in junk)
        {
            if (!S.State.Self.Inventory.Contains(guid) || S.State.Self.Inventory.Find(guid).Kind != InventoryPlaceKind.MainPack)
            {
                Log(Text($"pack rule {rule}: '{name}' 0x{guid:X8} is no longer in the main pack: not dropped"));
                continue;
            }

            if (!S.TryGetAppraisal(guid, out _))
            {
                // M6 sprint (m6-drop-refused, docs/session.md section 149): check before: ACE refuses the drop of an attuned item (Player.HandleActionDropItem, Player_Inventory.cs:1389-1393 @95ef426d), and only the appraisal
                // reads PropertyInt 114, so an item not appraised is appraised first and the rule book is asked again with it; one whose appraisal does not come is kept this visit, never dropped on a guess
                Log(Text($"pack rule {rule}: check before the drop: '{name}' 0x{guid:X8} has no appraisal, and ACE refuses the drop of an attuned item, which only the appraisal reads: it is appraised first (m6-drop-refused)"));
                yield return S.Actions.Identify(guid, ActionSource.Host);
                foreach (var h in Until(() => S.TryGetAppraisal(guid, out _), DropAppraisalSeconds)) { yield return h; }

                if (!S.TryGetAppraisal(guid, out _) || !S.State.Objects.TryGet(guid, out var again))
                {
                    Log(Text($"pack rule {rule}: '{name}' 0x{guid:X8}: its appraisal did not come within {DropAppraisalSeconds:0} s: kept this visit, not dropped (m6-drop-refused)"));
                    continue;
                }

                if (SaleVerdict.Of(guid, again, false, book) is { Action: not PackAction.Drop } now)
                {
                    Log(Text($"pack rule {rule}: '{name}' 0x{guid:X8}: its appraisal reads it {now.Rule}: kept, not dropped (m6-drop-refused)"));
                    continue;
                }
            }

            Memory.Dropped.Add(guid);
            var drop = S.Actions.Drop(guid, ActionSource.Automation);
            yield return drop;
            foreach (var h in Until(() => !S.State.Self.Inventory.Contains(guid), 2)) { yield return h; }

            var gone = !S.State.Self.Inventory.Contains(guid);
            if (gone)
            {
                JunkDropped++;
            }

            Log(Text($"pack rule {rule}: drop '{name}' 0x{guid:X8} at the home: {Describe(drop)}; check after: {(gone ? "gone from the pack" : "still held (ACE refused the drop): kept, not tried again this session")}"));
        }
    }

    /// <summary>The pieces on the discard list this trip dropped at the home.</summary>
    public int DiscardsDropped { get; private set; }

    /// <summary>
    /// The discard list (docs/instructions.md section 4, "The discard list"): each piece the owner's discard order took out of the villa's chests is dropped at the home, where it rots in 5 minutes (WorldObject_Decay.cs:18
    /// @95ef426d). Check before: held, not worn, not pinned and its weenie not kept (a pin or a keep holds it: the discard waits for the owner's unpin, named); appraised, since ACE refuses the drop of an attuned piece
    /// (Player_Inventory.cs:1389-1393 @95ef426d), which only the appraisal reads. An attuned piece is struck, named as a warning; one no longer held is struck. Act: the drop. Check after: gone from her packs, then struck
    /// (<see cref="OrderKeeps.EndDiscard"/>); one still held is struck too, named, never tried again.
    /// </summary>
    private IEnumerable<ActionHandle?> DropDiscards()
    {
        var keeps = OrderKeeps.For(S.State);
        var pins = Wardrobe.For(S.State);
        foreach (var (guid, reason) in keeps.Discards.ToList())
        {
            var name = S.State.Objects.TryGet(guid, out var o) ? o.Name : "?";
            if (!S.State.Self.Inventory.Contains(guid))
            {
                Log(Text($"discard: '{name}' 0x{guid:X8} ({reason}) is no longer in her packs: struck from the list"));
                keeps.EndDiscard(guid, "not-held");
                continue;
            }

            if (S.State.Self.Inventory.TryGetEquipped(guid, out _))
            {
                Log(Text($"discard: '{name}' 0x{guid:X8} ({reason}) is worn: not dropped; it stays on the list"));
                continue;
            }

            if ((pins.IsPinned(guid) ? $"pin 0x{guid:X8}" : o is null ? null : keeps.ReasonOf(o.Weenie.WeenieClassId)) is { } held)
            {
                Log(Text($"discard: '{name}' 0x{guid:X8} ({reason}) is held by the policy ({held}): not dropped; the discard waits until the owner ends it (/unpin or /unkeep)"));
                continue;
            }

            if (!S.TryGetAppraisal(guid, out _))
            {
                Log(Text($"discard: check before the drop: '{name}' 0x{guid:X8} has no appraisal, and ACE refuses the drop of an attuned item, which only the appraisal reads: it is appraised first"));
                yield return S.Actions.Identify(guid, ActionSource.Automation);
                foreach (var h in Until(() => S.TryGetAppraisal(guid, out _), DropAppraisalSeconds)) { yield return h; }

                if (!S.TryGetAppraisal(guid, out _))
                {
                    Log(Text($"discard: '{name}' 0x{guid:X8}: its appraisal did not come within {DropAppraisalSeconds:0} s: kept this visit, not dropped; it stays on the list"));
                    continue;
                }
            }

            if (S.TryGetAppraisal(guid, out var appraisal) && GearScore.Attuned(appraisal))
            {
                Context.Log.Warn("station", Text($"[live {Name} t={S.Clock.Now:0.0}] discard: '{name}' 0x{guid:X8} is attuned: ACE refuses its drop (Player_Inventory.cs:1389-1393 @95ef426d): struck from the list, kept in her packs"));
                keeps.EndDiscard(guid, "attuned");
                continue;
            }

            var discard = S.Actions.Drop(guid, ActionSource.Automation);
            yield return discard;
            foreach (var h in Until(() => !S.State.Self.Inventory.Contains(guid), 2)) { yield return h; }

            var gone = !S.State.Self.Inventory.Contains(guid);
            DiscardsDropped += gone ? 1 : 0;
            keeps.EndDiscard(guid, gone ? OrderKeeps.Dropped : "refused");
            Log(Text($"discard: drop '{name}' 0x{guid:X8} ({reason}) at the home: {Describe(discard)}; check after: {(gone ? "gone from her packs: struck from the list" : "still held (ACE refused the drop): struck from the list, kept, not tried again")}"));
        }
    }

    /// <summary>
    /// M6 14 pack rules: true when buying <paramref name="picks"/> with <paramref name="coin"/> leaves the purse in fewer slots: the coin's stacks after the buy, plus a new stack for each denomination not held yet, under the coin's stacks
    /// now. A change that frees no slot is no change (the 15% buys nothing the pack needs).
    /// </summary>
    private bool NotesSaveASlot(long coin, IReadOnlyList<PurseNotes.Pick> picks)
    {
        if (picks.Count == 0)
        {
            return false;
        }

        var spent = picks.Sum(p => p.Price * p.Count);
        var newStacks = picks.Count(p => HeldOf(p.Note.Wcid).Count == 0);
        return CoinFloat.Stacks(coin - spent) + newStacks < CoinFloat.Stacks(coin);
    }

    /// <summary>The coin float now (<see cref="CoinFloat"/>), with its reason for the log.</summary>
    private long FloatOf(HuntingGround ground, out string why)
    {
        var spend = CoinFloat.Spend(ground, w => GearInventory.CountOf(S.State, _floatScratch, w), FociComponents.AllFociHeld(HoldsFocus), out var home, out var town, S.State.Self.Qualities.Level, S.State);
        var value = CoinFloat.Of(spend);
        why = Text($"float {value}: the trip's own spend {spend} ({home} at home, {town} in town, at the profile's prices) rounded up to whole coin stacks of {CoinFloat.Stack}");
        return value;
    }
}
