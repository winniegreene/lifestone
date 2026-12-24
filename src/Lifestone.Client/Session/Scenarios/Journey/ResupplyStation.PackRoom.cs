using Lifestone.Client.Session.Actions;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 14 pack room (<c>m6-pack-room</c>, the owner's direction of 2026-11-14: size her supplies to her carrying capacity, so loot has room): the visit's burden budget (<see cref="PackBudgetRule"/>) in the home walk. Check, act, check:
/// <list type="number">
/// <item>At the count, what she used and the loot since the last visit are measured (<see cref="PackRoomMemory.Measure"/>), logged.</item>
/// <item>Before the sale walk, the budget is planned from her live capacity, burden and the loot about to be sold, logged with every cut.</item>
/// <item>The drinks over their cut keeps are sold with the loot (amends <c>m6-sale-keeps-drinks</c>): whole stacks first, the rest split off (<see cref="IActionApi.SplitToContainer"/>), each split checked by the new stack showing in the
/// main pack; a split that does not show is named and the stack stays for the next visit.</item>
/// <item>The stock's buy list buys to the cut keeps (<see cref="LogisticsCounters.CutKeep"/>); the town stock's stop on the way out reads them from the memory.</item>
/// <item>At the end, the counts held are the next measure's departure, and the loot record is cleared (<see cref="PackRoomMemory.Visited"/>).</item>
/// </list>
/// </summary>
public sealed partial class ResupplyRun
{
    private readonly HashSet<uint> _drinkSales = [];
    private readonly List<uint> _packScratch = [];
    private PackUseMeasure? _packMeasure;

    /// <summary>M6 14 pack room: this visit's burden budget, or null (not planned: a kit, replace or town trip, or the capacity unread).</summary>
    public PackBudget? PackBudget { get; private set; }

    /// <summary>M6 14 pack room: the drinks put on the sale over the budget's cut keeps this trip (whole stacks and split pieces, counted in drinks).</summary>
    public int DrinksOverBudget { get; private set; }

    private int HeldCount(uint wcid) => PackBudgetRead.CountOf(S.State, _packScratch, wcid);

    /// <summary>The scarab stock over her book as it stands (<see cref="ScarabStock"/>): the pack budget holds it and the buy list tops it up.</summary>
    private readonly Dictionary<uint, int> _scarabsAtStart = []; // what she held of each as this visit began: the early share is a visit's, not a buy list's

    private ScarabStock Scarabs
    {
        get
        {
            var stock = ScarabStock.Of(S.State, Context.Spells, _scarabsAtStart);
            return stock.Wcids.Count > 0 ? stock.WithSpare(SpareMoney()) : stock; // a scarab over the stock she needs is bought from spare money only
        }
    }

    /// <summary>Her spare money: the purse less the coin floor and every reserve (<see cref="BuffBotFee.KeepFor"/>), the villa's among them.</summary>
    private long SpareMoney() => Context.Dungeon is { } ground ? BuffBotFee.KeepFor(ground, S.State, Context.Facts, Context.Spells).Spare : long.MaxValue;

    /// <summary>The wares the budget weighs and the measure counts: the stock and town stock lines, the drinks she uses and the foci (M6 16 E5c2: <see cref="PackBudgetRead.Wcids"/>).</summary>
    private List<uint> PackWcids(HuntingGround ground) => PackBudgetRead.Wcids(ground, S.State.Policy.Role);

    /// <summary>Check (1): what she used and the loot since the last visit ended, logged.</summary>
    private void MeasurePackUse(HuntingGround ground)
    {
        var memory = PackRoomMemory.For(S.State);
        _packMeasure = memory.Measure(S.Clock.Now, PackWcids(ground), HeldCount);
        Log(_packMeasure is { } m
            ? "pack budget: measured: " + m.Line()
            : "pack budget: measured: nothing yet: this is the session's first visit, so there is no visit to measure her use and the loot from (m6-pack-budget-unmeasured)");
        if (_packMeasure is { } measured)
        {
            Log(memory.NoteUse(ground.Key, S.State.Self.Qualities.Level, measured)); // M6 sprint (m6-session-top-up, section 191): her use on this ground, which the checkpoint carries to the next session
        }
    }

    /// <summary>
    /// The full formula's components sized by her use (docs/session.md section 194.1, <c>m6-burn-keep</c>). Check: her buff plan is read from the live state (<see cref="BurnPlan.Of"/>) and stated with her measured use since the last
    /// visit (none on the session's first visit: the plan's floor alone). Act: the counters raise each such line's keep (<see cref="LogisticsCounters.SizeBurns"/>). Check after: each raised line is logged with its source; a plan that
    /// could not name a formula is a loud TODO.
    /// </summary>
    private void SizeBurns(LogisticsCounters counters)
    {
        var plan = BurnPlan.Of(S.State, Context.Spells, _options.AccountName ?? Context.Facts.FormulaAccount, Context.Facts.Buff.RebuffMarginSeconds);
        counters.Needs.StatePlan(plan);
        if (plan.Unknown is { } unknown)
        {
            Log("resupply: burn plan: " + unknown);
        }

        foreach (var c in plan.Components.Values)
        {
            if (_packMeasure is { } m)
            {
                counters.Needs.StateMeasured(c.Wcid, BurnPlan.MeasuredKeep(m.UseOf(c.Wcid), m.Minutes));
            }
        }

        foreach (var line in counters.SizeBurns())
        {
            Log("resupply: " + line);
        }
    }

    /// <summary>M6 14: the stamina dance's last reading logged this visit (a change is logged again).</summary>
    private string? _danceLogged;

    /// <summary>M6 sprint (<c>m6-drinks-ditched</c>): this visit's reading of the rule (<see cref="DrinkDitch.Now"/>, read when the budget is planned), or null before it.</summary>
    private bool? _drinksDitched;

    /// <summary>
    /// M6 sprint (<c>m6-drinks-ditched</c>): check after: the visit's buy list, once made, holds no drink while the stamina dance covers her mana (the counters suspend every drink line, <see cref="LogisticsCounters.IsSuspended"/>);
    /// one line; a drink on it is a failed check, counted in the verdict's <c>problems=</c>.
    /// </summary>
    private void DrinksCheckAfter()
    {
        if (_drinksDitched != true)
        {
            return;
        }

        var drinks = _buyList.Where(b => DrinkDitch.IsDrink(b.Line.Wcid) && b.Line.Wcid != ManaPotionRule.Wcid).ToList(); // the Mana Potion follows its own rule, not the dance's
        if (Check(drinks.Count == 0, Text($"potions: check after: the buy list holds {string.Join(", ", drinks.Select(b => Text($"{b.Count} {b.Line.Name}")))} while the stamina dance covers her mana: the rule was not honoured ({DrinkDitch.Tag})")))
        {
            Log("potions: check after: the buy list holds no drink: the stamina dance covers her mana (" + DrinkDitch.Tag + ")");
        }
    }

    /// <summary>Check (2): the visit's budget, planned before the sale walk from her live capacity and burden and the loot <paramref name="sale"/> is about to sell; logged once a visit with every cut.</summary>
    private void PlanPackBudget(HuntingGround ground, LogisticsCounters counters, List<(uint Guid, WorldObject Object)> sale)
    {
        // M6 14 (the owner, 2026-11-14: at her level the potions go): check before: does the stamina dance cover her mana; logged at each change; while it does no drink is bought or kept. M6 sprint (m6-drinks-ditched): the rule's one read
        var ditch = DrinkDitch.Now(S.State, Context.Spells, out var danceWhy);
        _drinksDitched = ditch;
        var memory = PackRoomMemory.For(S.State);
        var said = ditch ? danceWhy : null;
        if (!string.Equals(memory.DrinksDitched, said, StringComparison.Ordinal) || _danceLogged is null)
        {
            Log(ditch ? "potions: ditched: " + danceWhy : "potions: kept: " + danceWhy);
            _danceLogged = danceWhy;
        }

        memory.DrinksDitched = said;
        counters.DrinksOff(ditch);
        // M6 16 E5c2: the budget's reads are one place (PackBudgetRead), which the session's sale context asks too; the trip's own are the measure it took at the count and the counters' drink lines it has just stated
        var saleBurden = sale.Sum(k => (long)(k.Object.Weenie.Burden ?? 0));
        _errandStock = HuntStockMemory.For(S.State).Stated;
        var errand = _errandStock is { } need ? new PackErrandNeed(need.Ware, need.Wares, need.LoadLinePercent, need.Quest, need.GainBurden) : null;
        if (PackBudgetRead.Plan(S.State, ground, counters, counters.IsSuspended, saleBurden, _packMeasure, ditch, out var lines, Scarabs, errand) is not { } budget)
        {
            Log("pack budget: her Strength or her burden is not read (no player description's Strength, or no EncumbranceVal): no budget this visit, never one on a guessed capacity; the keeps are the profile's"
                + (errand is null ? string.Empty : Text($"; the errand {errand.Quest}'s stock ({errand.Count} of {errand.Wcid} over its line, {HuntStockRule.Tag}) is not bought to either")));
            return;
        }

        PackBudget = budget;
        Log(budget.Summary());
        if (budget.Errand is { } hold)
        {
            Log(hold.Line(budget.ErrandKeep ?? 0));
        }

        foreach (var line in budget.CutLines().Concat(budget.HoldLines()))
        {
            Log(line);
        }

        foreach (var unweighed in lines.Where(l => l.Unit <= 0 && l.Held > 0))
        {
            Log(Text($"pack budget: {unweighed.Name} ({unweighed.Wcid}): no burden of one is known (TODO(m6-pack-unit-burden)): its {unweighed.Held} are counted in the fixed part and never cut"));
        }
    }

    /// <summary>
    /// The verdict's context for the guards on a drink stack (<see cref="Quartermaster.SaleVerdict.Unsellable"/>): the trip's read-only context, asked as the trip's sale asks it (a Bread or an Arrow is not refused by class, as
    /// <see cref="SaleBook"/> has it) and with no caster kept: a drink is no caster.
    /// </summary>
    internal Quartermaster.SaleContext DrinkBook(HuntingGround ground) => ReadBook(ground) with { OffersRefusedClasses = true, FloorCaster = static _ => false };

    /// <summary>
    /// Act (3): the drinks over the budget's cut keeps join the sale (<paramref name="kept"/>): of each drink, the whole stacks that fit in its surplus, smallest first, then the rest split off the next stack into the main pack. Check
    /// before each split: the stack is held with more than the piece, and the main pack has a free slot; check after: a new stack of the drink shows in the main pack. A split that does not show is named, and the stack is kept whole for the
    /// next visit (no retry here). Looting off, there is no sale walk: the surplus is named and kept.
    /// </summary>
    private IEnumerable<ActionHandle?> SurplusDrinks(HuntingGround ground, List<(uint Guid, WorldObject Object)> kept)
    {
        if (PackBudget is not { } budget || !budget.Cuts.Any(c => c.Sell > 0))
        {
            yield break;
        }

        if (!_options.Loot)
        {
            Log(Text($"pack budget: looting is off (D38), so there is no sale walk: {string.Join(", ", budget.Cuts.Where(c => c.Sell > 0).Select(c => Text($"{c.Sell} {c.Line.Name}")))} over the cut keeps stay this trip"));
            yield break;
        }

        var book = DrinkBook(ground);
        foreach (var cut in budget.Cuts.Where(c => c.Sell > 0))
        {
            var wcid = cut.Line.Wcid;
            var before = HeldCount(wcid);
            var left = PackBudgetRead.Over(cut, before);
            if (left <= 0)
            {
                Log(Text($"pack budget: {cut.Line.Name}: {before} held now, at or under the cut keep {cut.Target}: none to sell"));
                continue;
            }

            if (Quartermaster.OrderKeeps.For(S.State).ReasonOf(wcid) is { } keep)
            {
                Log(Text($"pack budget: {cut.Line.Name}: {before} held, the cut keep {cut.Target}: kept by an order ({keep}): none offered")); // docs/instructions.md section 4, "Pins and keeps": every stack of a kept weenie stays
                continue;
            }

            var pins = Quartermaster.Wardrobe.For(S.State);
            var stacks = PackBudgetRead.Stacks(S.State, wcid, (g, o) => !Memory.KeptAside.Contains(g) && !pins.IsPinned(g) && Quartermaster.SaleVerdict.Unsellable(g, o, book) is null); // the sale would refuse a worn, valueless, attuned or retained stack; a pinned one is the owner's
            var offered = new List<string>();
            foreach (var (guid, size, whole) in PackBudgetRead.Whole(stacks, left))
            {
                _drinkSales.Add(guid);
                kept.Add((guid, whole));
                offered.Add(Text($"0x{guid:X8} x{size}"));
                DrinksOverBudget += size;
                left -= size;
            }

            var from = stacks.FirstOrDefault(s => s.Size > left && !_drinkSales.Contains(s.Guid));
            if (left > 0 && from.Guid != 0)
            {
                if (Quartermaster.PackView.MainPackFree(S.State) <= 0)
                {
                    Log(Text($"pack budget: {cut.Line.Name}: {left} more over the cut keep {cut.Target} cannot be split off 0x{from.Guid:X8} (x{from.Size}): the main pack has no free slot; kept whole for the next visit"));
                }
                else
                {
                    var others = InPack(wcid);
                    var split = S.Actions.SplitToContainer(from.Guid, 0, 0, left, ActionSource.Automation);
                    yield return split;
                    foreach (var h in Until(() => InPack(wcid).Except(others).Any(), 2)) { yield return h; } // ACE's 0022 confirms the split; the new stack's F745 follows it

                    var piece = InPack(wcid).Except(others).FirstOrDefault();
                    if (split.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || piece == 0 || !S.State.Objects.TryGet(piece, out var pieceObject))
                    {
                        Log(Text($"pack budget: {cut.Line.Name}: the split of {left} from 0x{from.Guid:X8} (x{from.Size}) {Describe(split)}; check after: no new stack showed: kept whole for the next visit"));
                    }
                    else
                    {
                        _drinkSales.Add(piece);
                        kept.Add((piece, pieceObject));
                        offered.Add(Text($"0x{piece:X8} x{left} (split from 0x{from.Guid:X8})"));
                        DrinksOverBudget += left;
                        left = 0;
                    }
                }
            }

            Log(Text($"pack budget: {cut.Line.Name}: {before} held, the cut keep {cut.Target}: offered for sale {(offered.Count == 0 ? "none" : string.Join(", ", offered))}{(left > 0 ? Text($"; {left} more stay") : string.Empty)} (m6-pack-room amends m6-sale-keeps-drinks: what she does not drink between trips is sold)"));
        }
    }

    /// <summary>Act (4): the stock lines' keeps of this visit's buy list cut to the budget's (<see cref="LogisticsCounters.CutKeep"/>), each change logged.</summary>
    private void CutPackKeeps(LogisticsCounters counters)
    {
        if (PackBudget is not { } budget)
        {
            return;
        }

        for (var i = 0; i < counters.LineCount; i++)
        {
            var line = counters.LineAt(i);
            if (budget.KeepOf(line.Wcid) is { } keep && counters.CutKeep(i, keep))
            {
                Log(Text($"pack budget: {line.Name}: this visit buys to {counters.LineAt(i).Keep}, not the profile's keep {line.Keep} (held {counters.HeldOf(i)})"));
            }

            if (budget.Errand?.Need.Wcid == line.Wcid && budget.ErrandKeep is { } stock && counters.RaiseKeep(i, stock))
            {
                Log(Text($"pack budget: {line.Name}: this visit buys to {stock} for the errand {budget.Errand.Need.Quest}'s hunt, over the keep {line.Keep} (held {counters.HeldOf(i)}; {HuntStockRule.Tag})"));
            }
        }
    }

    /// <summary>The need of the errand that comes next, as stated when this visit's budget was planned (<see cref="HuntStockMemory.Stated"/>), or null.</summary>
    private HuntStockNeed? _errandStock;

    /// <summary>
    /// The errand's stock on the buy list, one line (docs/session.md section 131, "The hunt's stock"): what she holds, what the list plans toward the budget's target, each cap by name (the load line, the trip's
    /// share of the purse), and the chance of the whole count in one hunt that the planned stock gives. The visit's end reads what was bought (<see cref="ErrandStockCheckAfter"/>).
    /// </summary>
    private void ErrandStockLine(LogisticsCounters counters, IReadOnlyList<ResupplyBuy> list)
    {
        if (_errandStock is not { } need || PackBudget is not { Errand: { Unmet: null } hold } budget || budget.ErrandKeep is not { } target)
        {
            return;
        }

        for (var i = 0; i < counters.LineCount; i++)
        {
            var line = counters.LineAt(i);
            if (line.Wcid != need.Ware)
            {
                continue;
            }

            var held = counters.HeldOf(i);
            var floor = Math.Max(counters.TripUnderOf(i), counters.StopUnderOf(i));
            var bought = list.Where(b => b.Line.Wcid == line.Wcid).Sum(b => b.Count);
            var want = Math.Max(0, target - held);
            var caps = new List<string>();
            if (hold.LoadCapped)
            {
                caps.Add(Text($"burden (the load line {hold.LoadLine} holds {hold.Fits} of the {hold.Want} needed)"));
            }

            if (bought < want)
            {
                caps.Add(Text($"money (the trip's share of the purse pays {bought} of the {want}; the purse now {FloorPurse()})"));
            }

            var leaves = held + bought;
            var chance = need.ChanceWith(leaves - floor);
            Log(Text($"resupply: errand stock ({HuntStockRule.Tag}): {line.Name} for the errand {need.Quest}: {need.Line()}; over its trip line {floor} that is {hold.Want}; held {held}, the list buys {bought} to {leaves}: {need.CorpsesWith(leaves - floor)} corpses before the trip line, a chance of {chance:0.###} of the {need.Missing} missing in one hunt{(caps.Count == 0 ? string.Empty : "; capped by " + string.Join(" and by ", caps))}"));
            return;
        }
    }

    /// <summary>
    /// Check after, at the visit's end: the errand's ware counted again against the target the budget gave, one line with the chance the stock she leaves with gives; short of the target, the cap is named: money when the
    /// purse left does not pay the rest at the profile's price, else the visit's own lines (a vendor not met, a buy that did not show).
    /// </summary>
    private void ErrandStockCheckAfter(HuntingGround ground)
    {
        if (_errandStock is not { } need || PackBudget is not { Errand: { Unmet: null } hold } budget || budget.ErrandKeep is not { } target)
        {
            return;
        }

        var held = HeldCount(need.Ware);
        var floor = hold.Want - need.Wares;
        var purse = FloorPurse();
        var shortBy = target - held;
        var why = shortBy <= 0 ? string.Empty
            : ground.SupplyPriceOf(need.Ware) is { } price && price > 0 && purse < (long)shortBy * price
                ? Text($"; {shortBy} short of the target {target}: capped by money (the purse left, {purse} pyreals, does not pay them at {price} each)")
                : Text($"; {shortBy} short of the target {target}: not bought, the visit's own lines name why");
        Log(Text($"resupply: errand stock ({HuntStockRule.Tag}): check after: {need.WareName} held {held} for the errand {need.Quest}: {need.CorpsesWith(held - floor)} corpses before its trip line {floor}, a chance of {need.ChanceWith(held - floor):0.###} of the {need.Missing} missing in one hunt{(hold.LoadCapped ? Text($"; capped by burden (the load line {hold.LoadLine} holds {hold.Fits} of the {hold.Want} needed)") : string.Empty)}{why}"));
    }

    /// <summary>Check (5): the visit ends: the counts held now are the next measure's departure, the cut keeps are kept for the town stock, and the loot record is cleared.</summary>
    private void PackVisited(HuntingGround ground)
    {
        ErrandStockCheckAfter(ground);
        var held = PackWcids(ground).ToDictionary(w => w, HeldCount);
        var keeps = PackBudget?.Keeps ?? new Dictionary<uint, int>();
        var room = PackRoomMemory.For(S.State);
        var left = room.LoadLeftItems;
        room.Visited(S.Clock.Now, held, keeps, ground.Key); // M6 sprint (m6-session-top-up): the departure's ground, which the next measure must share to count toward her use
        var load = LootContext.Of(S.State);
        Log(Text($"pack budget: the visit ends: burden {load.Burden} of {load.Capacity}; the measure starts again from {string.Join(", ", held.Where(h => h.Value > 0).OrderBy(h => h.Key).Select(h => Text($"{h.Key} x{h.Value}")))}; the loot record ({left} item(s) left over the load line) is cleared, so the full-pack line waits for the next item the loot leaves; {(keeps.Count == 0 ? "no keep cut" : Text($"the cut keeps {string.Join(", ", keeps.OrderBy(k => k.Key).Select(k => Text($"{k.Key}:{k.Value}")))} stand for the town stock"))}"));
    }
}
