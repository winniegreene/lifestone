using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 14 pack room (<c>m6-pack-room</c>; live 2026-11-14, <c>cache/m6/14/live/ladder18</c>: the level 66 climber in the Tusker Barracks stood at 17,700 to 17,801 of her capacity 17,850 from 20:56 UTC, the loot left 473 items over its load line by
/// 22:33, and her own supplies weighed about 14,000): what the session remembers between two visits home, so a visit can size what she carries by choice to her capacity. One per session (<see cref="For"/>: a login makes a new
/// <see cref="GameState"/>, so a new login measures afresh). Game thread only.
/// <list type="bullet">
/// <item><b>The loot since the last visit</b> (<see cref="NoteLoot(MageLootPlan)"/>, from every corpse's plan): the burden the plans kept, and the items, Value and burden they left over the load line. The left items are the full-pack
/// trigger (<see cref="LogisticsCause.FullPack"/>); kept and left together are the loot she would have taken between the two visits, the room the budget leaves for it.</item>
/// <item><b>The departure</b> (<see cref="Visited"/>, at the end of a visit home): the clock and the count of every ware the budget weighs, then the wares the town stock bought on the way out (<see cref="BoughtAfterVisit"/>). The next
/// visit's <see cref="Measure"/> reads from it what she used and the minutes between the two.</item>
/// <item><b>The keeps</b> the last visit's budget cut (<see cref="KeepOf"/>), which the town stock's stop on the way out buys to.</item>
/// </list>
/// </summary>
public sealed class PackRoomMemory
{
    private static readonly ConditionalWeakTable<GameState, PackRoomMemory> PerSession = new();
    private readonly Dictionary<uint, int> _departed = [];
    private readonly Dictionary<uint, int> _bought = [];
    private readonly Dictionary<uint, int> _looted = [];
    private readonly Dictionary<uint, int> _keeps = [];

    /// <summary>The memory of a session, made on first use.</summary>
    /// <param name="state">The session's read model.</param>
    public static PackRoomMemory For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new PackRoomMemory());
    }

    /// <summary>The items the loot plans left over the load line since the last visit (<see cref="MageLootVerdict.Load"/>): the full-pack trigger.</summary>
    public int LoadLeftItems { get; private set; }

    /// <summary>The Value of the items left over the load line since the last visit.</summary>
    public long LoadLeftValue { get; private set; }

    /// <summary>The burden of the items left over the load line since the last visit.</summary>
    public long LoadLeftBurden { get; private set; }

    /// <summary>The burden the loot plans kept since the last visit (pyreals weigh nothing to the rule).</summary>
    public long KeptBurden { get; private set; }

    /// <summary>The corpses' plans noted since the last visit.</summary>
    public int Plans { get; private set; }

    /// <summary>The session clock (seconds) at the end of the last visit, or NaN before the first.</summary>
    public double VisitedAt { get; private set; } = double.NaN;

    /// <summary>
    /// M6 14 (the lead, on the slice's own finding: her loot wants about eight times her capacity an hour, mostly heavy armour to sell, so a trip for every item left would come every 15 minutes of fighting at 6 to 9 minutes each):
    /// the pieces she would keep (a keep-aside cantrip piece, <see cref="MageLootItem.KeepAside"/>, or a wear upgrade, <see cref="MageLootItem.IsWearUpgrade"/>) the loot left over its load line since the last visit. Only these call the
    /// full-pack trip; sale loot left behind calls none (the room the budget leaves takes the sale loot between trips).
    /// </summary>
    public int LoadLeftKeepers { get; private set; }

    /// <summary>
    /// M6 14 (the owner, 2026-11-14: at her level the potions go, the stamina dance restores the mana): the resupply's last reading that the dance covers her mana (<c>StaminaDance.Covers</c>), or null when it does not or was not read,
    /// for the resupply's own log (a change is said again). M6 sprint (<c>m6-drinks-ditched</c>, docs/session.md section 143): no decision reads it. It is empty in a new session until a resupply runs, and the counters' reading of
    /// it called a Mana Potion trip at a session's start with the dance covering her (run 8, 2026-11-20 18:34:30 UTC); every part reads the rule live (<c>DrinkDitch.Now</c>).
    /// </summary>
    public string? DrinksDitched { get; set; }

    /// <summary>The visits ended this session.</summary>
    public int Visits { get; private set; }

    /// <summary>
    /// M6 sprint (<c>m6-session-top-up</c>, docs/session.md section 191): her use as this session measured it on one ground (<see cref="NoteUse"/>: every measured visit's use and minutes on that ground, summed), or null before the
    /// first such visit.
    /// </summary>
    public SupplyUse? Measured { get; private set; }

    /// <summary>
    /// M6 sprint (<c>m6-session-top-up</c>): her use as an earlier session measured it, carried by the autopilot's checkpoint (<see cref="Carry"/>; the bind's proof and the tie survive a relaunch the same way), or null. A new
    /// session holds no measure of its own until its second visit; this is what the session's first audit reads (<see cref="SupplyTopUp"/>).
    /// </summary>
    public SupplyUse? Carried { get; private set; }

    /// <summary>M6 sprint (<c>m6-session-top-up</c>): her measured use: this session's own when it has one, else the carried one, else null. The checkpoint writes it, so the next session carries it.</summary>
    public SupplyUse? UseRecord => Measured ?? Carried;

    /// <summary>M6 sprint (<c>m6-session-top-up</c>): true once the session's first audit read its supplies (<see cref="SupplyTopUp.Read"/>): a later audit of the session leaves them to the counters and the visit's budget.</summary>
    public bool StartTopUpRead { get; set; }

    /// <summary>The ground of the visit the departure was taken at (<see cref="Visited"/>), or null (none, or a caller that names none).</summary>
    public string? DepartedGround { get; private set; }

    /// <summary>M6 sprint (<c>m6-session-top-up</c>): the use an earlier session measured (the checkpoint's), kept beside this session's own; null carries nothing.</summary>
    /// <param name="use">The carried use, or null.</param>
    public void Carry(SupplyUse? use)
    {
        if (use is not null)
        {
            Carried = use;
        }
    }

    /// <summary>
    /// M6 sprint (<c>m6-session-top-up</c>): a visit's measure (<see cref="Measure"/>) is added to the session's measured use on <paramref name="ground"/>. Only a measure of a stretch on that ground counts: the departure was taken
    /// at a visit over the same ground (a trip's second resupply over the next rung's ground, section 149's <c>m6-trip-next-rung</c>, measures seconds from the first one's end), and some minutes passed. A measure on another
    /// ground starts the record again. Returns the line for the visit's log.
    /// </summary>
    /// <param name="ground">The visit's ground key.</param>
    /// <param name="level">Her level now.</param>
    /// <param name="measure">The visit's measure.</param>
    public string NoteUse(string ground, int level, PackUseMeasure measure)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ground);
        ArgumentNullException.ThrowIfNull(measure);
        if (!string.Equals(DepartedGround, ground, StringComparison.Ordinal) || !(measure.Minutes > 0))
        {
            return string.Create(CultureInfo.InvariantCulture, $"pack budget: her use is not added to the record (m6-session-top-up): the measure's departure was {(DepartedGround is null ? "taken at no visit with a ground" : "taken over " + DepartedGround)} and this visit is over {ground}, {measure.Minutes:0.0} min after it: not a stretch on this ground");
        }

        Measured = Measured is { } pool && string.Equals(pool.Ground, ground, StringComparison.Ordinal) ? pool.Add(level, measure) : SupplyUse.Of(ground, level, measure);
        return "pack budget: her use on this ground, the record the checkpoint carries (m6-session-top-up): " + Measured.Line();
    }

    /// <summary>Notes one corpse's plan: the items it left over the load line, the burden it kept, and the drinks and wares among the kept (their count, from the unit burden, so the next measure does not read a picked-up drink as unused).</summary>
    /// <param name="plan">The plan.</param>
    public void NoteLoot(MageLootPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        int left = 0, keepers = 0;
        long value = 0, leftBurden = 0, kept = 0;
        for (var i = 0; i < plan.Items.Count && i < plan.Verdicts.Count; i++)
        {
            var item = plan.Items[i];
            switch (plan.Verdicts[i])
            {
                case MageLootVerdict.Load:
                    left++;
                    if (item.GreatCantrip || MageLootRules.IsQuestWant(item))
                    {
                        // M6 14: a great cantrip (or the quest's want) left for the load: the full-pack trip's reason. Not a wear upgrade (live 2026-11-15 00:24, ladder19: the fight's loot judge called Leather Sleeves an
                        // upgrade, the station's wear pick found no gain, and the trip it called was wasted; TODO(m6-fight-wear-judge): the fight's judge reads the station's wear terms, then wear upgrades count again).
                        // M6 safe load (live run 6, 2026-11-19 21:38 to 2026-11-20 17:48 UTC): not a caster kept aside for its War Magic bonus alone either. The loot left about 27 such casters over the line, each counted
                        // here as "a great cantrip" and each calling a trip, while one great cantrip in the whole run was left for want of room; the station's caster rule sells most of them anyway (gear-caster-kept).
                        keepers++;
                    }

                    value += item.Value ?? 0;
                    leftBurden += item.Burden;
                    break;
                case MageLootVerdict.Slots when item.GreatCantrip:
                    keepers++; // M6 14 keep every great cantrip (the owner, 2026-11-15): a great-cantrip piece no room could be made for, for want of a slot, calls the trip as one left over the line does
                    break;
                case MageLootVerdict.Keep or MageLootVerdict.KeepAside or MageLootVerdict.KitStone or MageLootVerdict.Rare or MageLootVerdict.Salvage:
                    kept += item.Burden;
                    var remedy = HealerCatalog.Default.Ware(item.Wcid);
                    if (item.Wcid != 0 && (PackBudgetRule.UnitBurdenOf(item.Wcid, null) is > 0 and var known ? known : remedy?.Burden ?? 0) is > 0 and var unit)
                    {
                        var pieces = (int)(item.Burden / unit);
                        _looted[item.Wcid] = _looted.GetValueOrDefault(item.Wcid) + (remedy?.UnitsOf(pieces) ?? pieces);
                    }

                    break;
            }
        }

        NoteLoot(left, value, leftBurden, kept, keepers);
    }

    /// <summary>
    /// M6 14 keep every great cantrip (check, act, check): a great-cantrip piece the plan kept was taken off it after the loot step's check (its room was not made: a drop refused, or the burden or the slots read after it short): one more piece
    /// she would keep was left, so the full-pack trip is due (<see cref="LoadLeftKeepers"/>), as for one the plan left over its load line.
    /// </summary>
    public void NoteKeeperLeft() => LoadLeftKeepers++;

    /// <summary>Notes one corpse's plan by its numbers (<see cref="NoteLoot(MageLootPlan)"/>).</summary>
    /// <param name="leftItems">The items left over the load line.</param>
    /// <param name="leftValue">Their Value.</param>
    /// <param name="leftBurden">Their burden.</param>
    /// <param name="keptBurden">The burden kept.</param>
    /// <param name="leftKeepers">Of the items left, the pieces she would keep (a keep-aside cantrip piece or a wear upgrade).</param>
    public void NoteLoot(int leftItems, long leftValue, long leftBurden, long keptBurden, int leftKeepers = 0)
    {
        LoadLeftKeepers += Math.Max(0, leftKeepers);
        LoadLeftItems += Math.Max(0, leftItems);
        LoadLeftValue += Math.Max(0, leftValue);
        LoadLeftBurden += Math.Max(0, leftBurden);
        KeptBurden += Math.Max(0, keptBurden);
        Plans++;
    }

    /// <summary>
    /// A visit home ended at <paramref name="clock"/>: the loot record is cleared (the visit sold what it could; the full-pack trigger waits for the next item the loot leaves), and the departure is the counts held now, with the keeps the
    /// visit's budget cut (empty: none).
    /// </summary>
    /// <param name="clock">The session clock, seconds.</param>
    /// <param name="held">The count held of every ware the budget weighs.</param>
    /// <param name="keeps">The keeps the visit's budget cut, by weenie class id.</param>
    /// <param name="ground">M6 sprint (<c>m6-session-top-up</c>): the visit's ground key, which the next measure must share to count toward her use (<see cref="NoteUse"/>); null: none.</param>
    public void Visited(double clock, IReadOnlyDictionary<uint, int> held, IReadOnlyDictionary<uint, int> keeps, string? ground = null)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(keeps);
        DepartedGround = ground;
        (LoadLeftItems, LoadLeftValue, LoadLeftBurden, KeptBurden, Plans, LoadLeftKeepers) = (0, 0, 0, 0, 0, 0);
        _departed.Clear();
        _bought.Clear();
        _looted.Clear();
        _keeps.Clear();
        foreach (var (wcid, count) in held)
        {
            _departed[wcid] = count;
        }

        foreach (var (wcid, keep) in keeps)
        {
            _keeps[wcid] = keep;
        }

        VisitedAt = clock;
        Visits++;
    }

    /// <summary>The town stock bought <paramref name="count"/> of <paramref name="wcid"/> on the way out, after the visit: added to the departure, so the next measure does not count them as used. Before any visit, nothing.</summary>
    /// <param name="wcid">The ware.</param>
    /// <param name="count">The count the stop added.</param>
    public void BoughtAfterVisit(uint wcid, int count)
    {
        if (!double.IsNaN(VisitedAt) && count > 0)
        {
            _bought[wcid] = _bought.GetValueOrDefault(wcid) + (HealerCatalog.Default.Ware(wcid)?.UnitsOf(count) ?? count);
        }
    }

    /// <summary>The keep the last visit's budget cut for <paramref name="wcid"/>, or null (not cut, or no visit yet).</summary>
    /// <param name="wcid">The ware.</param>
    public int? KeepOf(uint wcid) => _keeps.TryGetValue(wcid, out var keep) ? keep : null;

    /// <summary>
    /// What she used since the last visit ended, read at <paramref name="clock"/>: for each ware the count held at the departure, plus what the town stock bought after it and the loot kept of it, less the count held now (never under 0;
    /// a ware not held at the departure counts from 0); the minutes between; and the loot since. Null before the first visit of the session (nothing to measure from).
    /// </summary>
    /// <param name="clock">The session clock, seconds.</param>
    /// <param name="wcids">The wares to measure.</param>
    /// <param name="heldNow">The count held now of a ware.</param>
    public PackUseMeasure? Measure(double clock, IEnumerable<uint> wcids, Func<uint, int> heldNow)
    {
        ArgumentNullException.ThrowIfNull(wcids);
        ArgumentNullException.ThrowIfNull(heldNow);
        if (double.IsNaN(VisitedAt))
        {
            return null;
        }

        var use = new Dictionary<uint, int>();
        foreach (var wcid in wcids.Distinct())
        {
            use[wcid] = Math.Max(0, _departed.GetValueOrDefault(wcid) + _bought.GetValueOrDefault(wcid) + _looted.GetValueOrDefault(wcid) - heldNow(wcid));
        }

        return new PackUseMeasure(Math.Max(0, (clock - VisitedAt) / 60.0), use, KeptBurden + LoadLeftBurden, KeptBurden, LoadLeftItems, LoadLeftBurden, LoadLeftValue);
    }
}

/// <summary>What <see cref="PackRoomMemory.Measure"/> read at a visit: the minutes since the last one, the count of each ware used, and the loot.</summary>
/// <param name="Minutes">The minutes since the last visit ended.</param>
/// <param name="Use">The count of each ware used, by weenie class id.</param>
/// <param name="LootWanted">The burden of the loot she took or would have taken: the plans' kept burden and the burden they left over the load line.</param>
/// <param name="LootKept">The plans' kept burden.</param>
/// <param name="LeftItems">The items left over the load line.</param>
/// <param name="LeftBurden">Their burden.</param>
/// <param name="LeftValue">Their Value.</param>
public sealed record PackUseMeasure(double Minutes, IReadOnlyDictionary<uint, int> Use, long LootWanted, long LootKept, int LeftItems, long LeftBurden, long LeftValue)
{
    /// <summary>The count of <paramref name="wcid"/> used, 0 when not measured.</summary>
    /// <param name="wcid">The ware.</param>
    public int UseOf(uint wcid) => Use.TryGetValue(wcid, out var used) ? used : 0;

    /// <summary>The measure in words, for the visit's log.</summary>
    public string Line() => string.Create(
        CultureInfo.InvariantCulture,
        $"{Minutes:0.0} min since the last visit: the loot kept {LootKept} burden and left {LeftItems} item(s) over its load line ({LeftBurden} burden, {LeftValue} Value), {LootWanted} wanted in all ({(Minutes > 0 ? LootWanted / Minutes : 0):0} a minute); used: {(Use.Any(u => u.Value > 0) ? string.Join(", ", Use.Where(u => u.Value > 0).OrderBy(u => u.Key).Select(u => $"{u.Key} x{u.Value}")) : "nothing")}");
}

/// <summary>What a ware of the budget is to it.</summary>
public enum PackLineKind
{
    /// <summary>A stock line a home vendor sells: its buys are cut (a drink line's surplus is also sold).</summary>
    Stock,

    /// <summary>A town stock line: its buys on the way out are cut (a drink line's surplus is also sold).</summary>
    Town,

    /// <summary>A drink she uses that no line names (kept from the loot): what she does not drink between visits is sold when the budget is over.</summary>
    LootDrink,

    /// <summary>Weighed and never cut: a focus, a carried line (no vendor of the ground sells it), a line whose unit burden is not known.</summary>
    Held,
}

/// <summary>One ware the budget weighs.</summary>
/// <param name="Wcid">The weenie class id.</param>
/// <param name="Name">The name.</param>
/// <param name="Kind">What it is to the budget.</param>
/// <param name="Held">The count held.</param>
/// <param name="Keep">The line's keep (a loot drink's: the count held).</param>
/// <param name="Floor">The line's floor: the higher of its <c>trip_under</c> and <c>stop_under</c> (a town line's: its <c>trip_under</c>; a loot drink's: 0). A cut never goes under it.</param>
/// <param name="Unit">The burden of one.</param>
/// <param name="Drink">True for a drink she uses (<c>ResupplyRun.DrinkInUse</c>): its count over the cut keep is sold.</param>
/// <param name="Least">The least a cut leaves it at, never over its top: a scarab her book burns holds its stock keep (<see cref="ScarabStock"/>), the ruled taper line its ruled keep (<see cref="TaperRuling"/>); 0 for any other ware.</param>
public sealed record PackLine(uint Wcid, string Name, PackLineKind Kind, int Held, int Keep, int Floor, int Unit, bool Drink, int Least = 0)
{
    /// <summary>True when the budget may cut it.</summary>
    public bool Cuttable => Kind != PackLineKind.Held && Unit > 0;

    /// <summary>The least a cut leaves it at for the errand that comes next (<see cref="PackErrandHold.Least"/>); 0: none.</summary>
    public int Errand { get; init; }
}

/// <summary>What the hunt of the errand that comes next burns of one ware (<see cref="HuntStockMemory.Stated"/>): the visit buys the ware to its line plus this, under the load line.</summary>
/// <param name="Wcid">The ware.</param>
/// <param name="Count">The count the hunt burns.</param>
/// <param name="LoadLinePercent">The load line of the hunt's ground, in percent of her capacity (0: no limit of its own).</param>
/// <param name="Quest">The errand's key.</param>
/// <param name="Reserve">The burden kept free under the load line for what the errand's own steps gain (0: none known).</param>
public sealed record PackErrandNeed(uint Wcid, int Count, int LoadLinePercent, string Quest, int Reserve = 0);

/// <summary>What the budget did with an errand's need (<see cref="PackBudgetRule.Plan"/>).</summary>
/// <param name="Need">The need.</param>
/// <param name="Name">The ware's name, or null when no line the budget may cut holds it (<see cref="Unmet"/>).</param>
/// <param name="Want">The ware's line plus the hunt's count.</param>
/// <param name="Fits">The most of the ware that fits under the load line with every other ware at its need, the errand's own gain kept room for (<see cref="PackErrandNeed.Reserve"/>) and no room kept for the loot.</param>
/// <param name="Least">The count the errand holds the line at: <see cref="Want"/>, or <see cref="Fits"/> when the load line caps it; never under where the line stood without the errand.</param>
/// <param name="Without">The count the budget gave the line with no errand.</param>
/// <param name="LoadLine">The burden at the load line the cap was read at.</param>
/// <param name="Unmet">Why the need could not be planned, or null.</param>
public sealed record PackErrandHold(PackErrandNeed Need, string? Name, int Want, int Fits, int Least, int Without, long LoadLine, string? Unmet = null)
{
    /// <summary>True when the load line holds the stock under the errand's need.</summary>
    public bool LoadCapped => Unmet is null && Least < Want;

    /// <summary>The hold in one line for the visit's log.</summary>
    /// <param name="target">The count the visit buys the ware to.</param>
    public string Line(int target)
    {
        var c = CultureInfo.InvariantCulture;
        if (Unmet is not null)
        {
            return string.Create(c, $"pack budget: errand stock ({HuntStockRule.Tag}): the errand {Need.Quest} needs {Need.Count} of {Need.Wcid} over its line: {Unmet}: the keeps stand as they are");
        }

        var cap = LoadCapped
            ? string.Create(c, $": capped by burden: the load line {LoadLine} holds {Fits}, {Want - Least} short of the need")
            : string.Empty;
        return string.Create(c, $"pack budget: errand stock ({HuntStockRule.Tag}): {Name} ({Need.Wcid}) for the errand {Need.Quest}: its line {Want - Need.Count} and the hunt's {Need.Count} = {Want}; {Fits} fit under the load line {LoadLine} with every other ware at its need, {Need.Reserve} burden kept for what the errand gains and no room kept for the loot; this visit buys to {target}, not {Without}{cap}");
    }
}

/// <summary>The budget's answer for one ware it may cut.</summary>
/// <param name="Line">The ware.</param>
/// <param name="Use">The count used between the two visits.</param>
/// <param name="Need">What the interval needs: the floor and the count used, at least one over the floor (a loot drink: the count used), never over the top.</param>
/// <param name="Top">The count with no cut: the higher of the keep and the count held.</param>
/// <param name="Low">The least the cut can bring it to: the need (a drink, which is sold down), or the higher of the need and the count held (a ware that is not sold, only not bought).</param>
/// <param name="Target">The count after the cut: the keep the buys go to, and for a drink the count kept.</param>
/// <param name="Sell">The drinks over the target, sold.</param>
public sealed record PackCut(PackLine Line, int Use, int Need, int Top, int Low, int Target, int Sell)
{
    /// <summary>The burden the cut takes off the top.</summary>
    public long Saved => (long)(Top - Target) * Line.Unit;

    /// <summary>True when the cut changes anything.</summary>
    public bool Cuts => Target < Top;
}

/// <summary>A cut the scarab stock kept from a line (<see cref="PackLine.Least"/>).</summary>
/// <param name="Line">The ware.</param>
/// <param name="Cut">The target the budget would have cut it to.</param>
/// <param name="Kept">The target it stands at.</param>
public sealed record PackStockHold(PackLine Line, int Cut, int Kept);

/// <summary>What the budget decided at a visit.</summary>
public enum PackBudgetVerdict
{
    /// <summary>No visit to measure from (the session's first): the keeps are the profile's, named.</summary>
    Unmeasured,

    /// <summary>The supplies at their keeps fit the budget: nothing is cut.</summary>
    Within,

    /// <summary>The supplies at their keeps are over the budget: the keeps are scaled toward the needs.</summary>
    Scaled,

    /// <summary>The needs alone are over the line even with no room for the loot: every cuttable ware stands between its need and one interval's use, by one scale.</summary>
    AtNeeds,

    /// <summary>M6 audit (the owner, 2026-11-19: about 75 minutes of consumables): the needs fit only with the loot's room cut: the loot yields, every cuttable ware stands at its need, the room left is the loot's.</summary>
    KitFirst,
}

/// <summary>The budget of one visit (<see cref="PackBudgetRule.Plan"/>): its numbers, the verdict and the cuts.</summary>
/// <param name="Verdict">What it decided.</param>
/// <param name="Capacity">Her capacity (the loot plan's: 150 a point of Strength, the buffs in).</param>
/// <param name="LoadLinePercent">The loot's load line, in percent.</param>
/// <param name="Line">The burden at the load line.</param>
/// <param name="Burden">Her burden.</param>
/// <param name="SaleBurden">The loot about to be sold.</param>
/// <param name="SuppliesHeld">The burden of the wares the budget weighs, as held.</param>
/// <param name="Fixed">What is neither loot nor the budget's wares: the worn gear, the packs, the coin and notes, the kept-aside finds.</param>
/// <param name="Room">The room left for the loot between two visits: what the loot kept and left over the load line since the last one.</param>
/// <param name="Minutes">The minutes between the two visits (0: unmeasured).</param>
/// <param name="Budget">The burden the budget's wares may weigh: the line less the fixed and the room.</param>
/// <param name="AtTop">The budget's wares at their keeps (none cut).</param>
/// <param name="AtLow">The budget's wares at their needs.</param>
/// <param name="Planned">The budget's wares after the cuts.</param>
/// <param name="Scale">How far from the needs to the keeps the cut keeps stand (1: no cut).</param>
/// <param name="Cuts">The cuttable wares, in the order given.</param>
/// <param name="Uncut">The wares weighed and never cut.</param>
public sealed record PackBudget(PackBudgetVerdict Verdict, int Capacity, int LoadLinePercent, long Line, long Burden, long SaleBurden, long SuppliesHeld, long Fixed, long Room, double Minutes, long Budget, long AtTop, long AtLow, long Planned, double Scale,
    IReadOnlyList<PackCut> Cuts, IReadOnlyList<PackLine> Uncut)
{
    /// <summary>M6 audit: the room the loot wanted between the two visits (<see cref="PackUseMeasure.LootWanted"/>); <see cref="Room"/> is what it is given, less when the needs come first (<see cref="PackBudgetVerdict.KitFirst"/>).</summary>
    public long Wanted { get; init; }

    /// <summary>The lines the scarab stock kept from a cut (<see cref="PackLine.Least"/>), each with the target the budget would have cut it to.</summary>
    public IReadOnlyList<PackStockHold> Holds { get; init; } = [];

    /// <summary>What the budget did with the need of the errand that comes next, or null when none was stated.</summary>
    public PackErrandHold? Errand { get; init; }

    /// <summary>The count this visit buys the errand's ware to, or null: no errand's need was planned.</summary>
    public int? ErrandKeep => Errand is { Unmet: null } hold && Cuts.FirstOrDefault(x => x.Line.Wcid == hold.Need.Wcid) is { } cut ? cut.Target : null;

    /// <summary>One line for each cut the scarab stock kept from a line, with its numbers.</summary>
    public IEnumerable<string> HoldLines() =>
        Holds.Select(h => h.Line.Wcid == GearKit.PrismaticTaperWcid
            ? string.Create(CultureInfo.InvariantCulture, $"pack budget: {h.Line.Name} ({h.Line.Wcid}, {h.Line.Kind}) stays at {h.Kept}, not cut to {h.Cut} (held {h.Line.Held}): the taper ruling (the owner, 2026-11-27): the budget never cuts the taper keep {h.Line.Least}")
            : string.Create(CultureInfo.InvariantCulture, $"pack budget: {h.Line.Name} ({h.Line.Wcid}, {h.Line.Kind}) stays at {h.Kept}, not cut to {h.Cut} (held {h.Line.Held}): {ScarabStock.Tag}: the budget never cuts a scarab her book burns under its stock keep {h.Line.Least}"));

    /// <summary>The room the plan leaves for the loot: the line less the fixed and the planned wares.</summary>
    public long RoomLeft => Line - Fixed - Planned;

    /// <summary>
    /// M6 14 (the owner, 2026-11-14): true when the stamina dance covered her mana at this visit, so every drink's target is 0 and every one held is sold (<see cref="PackBudgetRule.Plan"/>'s <c>ditchDrinks</c>). M6 sprint
    /// (<c>m6-drinks-ditched</c>): that 0 is the dance's, not a cut of the burden, so it is no keep (<see cref="KeepOf"/>, <see cref="Keeps"/>): a drink line is bought by no one while the dance covers her, and when it stops covering
    /// her the lines come back at the profile's keeps, never at a 0 that would leave them on their trip lines.
    /// </summary>
    public bool DrinksDitched { get; init; }

    /// <summary>True when <paramref name="cut"/> is a keep the buys go to: a stock or town line the budget cut, not a drink's 0 of the stamina dance (<see cref="DrinksDitched"/>).</summary>
    private bool IsKeep(PackCut cut) => cut.Cuts && cut.Line.Kind is PackLineKind.Stock or PackLineKind.Town && !(DrinksDitched && cut.Line.Drink && cut.Target == 0);

    /// <summary>The cut keep of <paramref name="wcid"/>, or null when it is not cut (or it is a drink the stamina dance ditched: <see cref="DrinksDitched"/>).</summary>
    /// <param name="wcid">The ware.</param>
    public int? KeepOf(uint wcid)
    {
        foreach (var cut in Cuts)
        {
            if (cut.Line.Wcid == wcid && IsKeep(cut))
            {
                return cut.Target;
            }
        }

        return null;
    }

    /// <summary>The drinks of <paramref name="wcid"/> to sell (0: none).</summary>
    /// <param name="wcid">The ware.</param>
    public int SellOf(uint wcid)
    {
        foreach (var cut in Cuts)
        {
            if (cut.Line.Wcid == wcid)
            {
                return cut.Sell;
            }
        }

        return 0;
    }

    /// <summary>The cut keeps of the lines, by weenie class id (for the memory: the town stock reads them on the way out); a drink the stamina dance ditched is none (<see cref="DrinksDitched"/>).</summary>
    public IReadOnlyDictionary<uint, int> Keeps => Cuts.Where(IsKeep).ToDictionary(c => c.Line.Wcid, c => c.Target);

    /// <summary>The budget in one line, every number named (the visit's log, once a visit).</summary>
    public string Summary()
    {
        var c = CultureInfo.InvariantCulture;
        var head = string.Create(c, $"pack budget (m6-pack-room): capacity {Capacity} at the loot's load line {LoadLinePercent}% = {Line}; her burden {Burden} less the loot to sell {SaleBurden} and the supplies weighed {SuppliesHeld} leaves {Fixed} fixed (worn gear, packs, coin, kept-aside)");
        return Verdict switch
        {
            PackBudgetVerdict.Unmeasured => head + string.Create(c, $"; not measured yet (m6-pack-budget-unmeasured: no visit of this session to measure her use and the loot from): the keeps are the profile's this visit; at them the supplies weigh {AtTop} and leave {Line - Fixed - AtTop} for the loot; the full-pack line calls the trip when it fills, and this visit's end starts the measure"),
            PackBudgetVerdict.Within => head + string.Create(c, $"; the loot's room {Room} ({Minutes:0.0} min of it since the last visit); the budget {Budget}; at the keeps the supplies weigh {AtTop}: within it, no keep is cut (room left {RoomLeft})"),
            PackBudgetVerdict.KitFirst => head + string.Create(c, $"; the loot wanted {Wanted} ({Minutes:0.0} min of it since the last visit); at the keeps {AtTop}, at the needs ({PackBudgetRule.SupplyMinutes:0} min of her use) {AtLow}: the needs come first, so the loot's room is cut to {Room} and every cut ware stands at its need: planned {Planned}, room left {RoomLeft}"),
            PackBudgetVerdict.Scaled => head + string.Create(c, $"; the loot's room {Room} ({Minutes:0.0} min of it since the last visit); the budget {Budget}; at the keeps {AtTop}, at the needs {AtLow}: over by {AtTop - Budget}, so the keeps stand {Scale:0.00} of the way from the needs to the keeps: planned {Planned}, room left {RoomLeft}"),
            _ => head + string.Create(c, $"; the loot wanted {Wanted} ({Minutes:0.0} min of it since the last visit); the line less the fixed {Budget}; at the keeps {AtTop}, at the needs ({PackBudgetRule.SupplyMinutes:0} min of her use) {AtLow}: over even with no room for the loot by {AtLow - Budget}, so every cut ware stands {Scale:0.00} of the way from one interval's use to its need, a component she burned at its need (m6-burned-75-min): planned {Planned}, room left {RoomLeft} (the full-pack line calls the trip when it fills)"),
        };
    }

    /// <summary>One line for each ware the budget cuts, with its numbers, and one for each drink sold.</summary>
    public IEnumerable<string> CutLines()
    {
        var c = CultureInfo.InvariantCulture;
        foreach (var cut in Cuts.Where(x => x.Cuts))
        {
            var line = cut.Line;
            var need = line.Kind == PackLineKind.LootDrink
                ? string.Create(c, $"need {cut.Need}: {cut.Use} drunk in {Minutes:0.0} min, no line names it")
                : string.Create(c, $"need {cut.Need}: its line {line.Floor} and {PackBudgetRule.SupplyMinutes:0} min of her use ({cut.Use} used in {Minutes:0.0} min)");
            yield return string.Create(c, $"pack budget: cut {line.Name} ({line.Wcid}, {line.Kind}): {cut.Top} -> {cut.Target} (held {line.Held}, keep {line.Keep}; {need}; burden {line.Unit} each, {cut.Saved} saved){(cut.Sell > 0 ? $"; sells {cut.Sell}, the drinks over {cut.Target} (m6-pack-room amends m6-sale-keeps-drinks)" : string.Empty)}");
        }
    }
}

/// <summary>
/// M6 14 pack room (<c>m6-pack-room</c>, the owner's direction of 2026-11-14: size her supplies to her carrying capacity so loot has room): the burden budget for what she carries by choice, derived at each visit from her live state, every
/// number named in the log. No number is the profile's or a constant of the code: the capacity is the loot plan's, the line is the loot's own load line, the room is the loot she took between the last two visits, the needs are her own use
/// over the same minutes.
/// <para><b>The rule</b> (<see cref="Plan"/>, pure): the line (capacity times the loot's load line) less what is neither loot nor the budget's wares (her burden less the loot to sell and the wares weighed: worn gear, packs, coin) less the
/// room for the loot (what the loot plans kept and left over the load line between the two visits: the loot she takes between two trips, its burden a minute times the minutes) is the budget. Within it, nothing changes. Over it, each
/// cuttable ware (a stock or town line's buys; a drink she uses) moves from its top (the higher of its keep and the count held) toward its need (its line, the higher of <c>trip_under</c> and <c>stop_under</c>, plus what she used between the visits and at least one, so a cut line is never left on its trip line, one use from a trip: the M6 14 T failure;
/// a drink no line names: what she drank), all by one scale, so the larger lines give the most burden; a ware that is not a drink is never sold, only not bought, so it never goes under the count held. A drink over its cut
/// keep is sold: what she does not drink between trips. Never under a line's floor.</para>
/// <para><b>Unmeasured</b> (the session's first visit, or none before it this login): nothing is cut and it is said by name (<c>m6-pack-budget-unmeasured</c>); the full-pack line (<see cref="LogisticsCause.FullPack"/>) still calls the
/// trip when the loot fills the pack, and the visit's end starts the measure.</para>
/// </summary>
public static class PackBudgetRule
{
    /// <summary>
    /// M6 audit (the owner's decision of 2026-11-19): the minutes of her own measured use a consumable's need holds over its line, about 75, so a supply lasts past the hourly town trip that the buff bot's
    /// rebuff calls (its lines last an hour and <c>BuffBotRule.TripUnderSeconds</c> brings her home before they expire) with a margin. A policy figure, the owner's, not a game fact.
    /// </summary>
    public const double SupplyMinutes = 75;

    /// <summary>
    /// The burden of one of <paramref name="wcid"/>: the supply weenies (<see cref="GearKit.FloorWeenieOf"/>: the foci, the Mana Potion, the Potion of Healing), the spell components (<see cref="GearKit.PrismaticTaperBurden"/>,
    /// <see cref="GearKit.ComponentBurden"/>), the ground's town stock line, else the drinks she uses (<see cref="DrinkBurdens"/>); 0 when none knows it (the ware is weighed by the caller's live read or not at all).
    /// </summary>
    /// <param name="wcid">The ware.</param>
    /// <param name="ground">The ground (its town stock), or null.</param>
    public static int UnitBurdenOf(uint wcid, HuntingGround? ground)
    {
        if (GearKit.FloorWeenieOf(wcid) is { UnitBurden: > 0 } supply)
        {
            return supply.UnitBurden;
        }

        if (ComponentWeenies.TryGetByWcid(wcid, out _))
        {
            return wcid == GearKit.PrismaticTaperWcid ? GearKit.PrismaticTaperBurden : GearKit.ComponentBurden;
        }

        if (ground?.TownStockOf(wcid) is { Burden: > 0 } town)
        {
            return town.Burden;
        }

        return DrinkBurdens.TryGetValue(wcid, out var drink) ? drink : 0;
    }

    /// <summary>
    /// The burden of one of each drink she uses (<see cref="HealthDrinks.All"/>, <see cref="ManaDrinks.All"/>, the Stamina Potion): <c>weenie_properties_int</c> type 5 (EncumbranceVal) of the world database, a read-only SELECT on
    /// 2026-11-14: Health Philtre 27318 150, Health Tonic 27320 100, Health Elixir 2458 75, Health Tincture 27319 50, Potion of Healing 377 15, Health Draught 2457 5, Mana Tincture 27322 50, Mana Potion 379 15, Mana Draught 2460 5,
    /// Stamina Potion 378 15.
    /// </summary>
    public static IReadOnlyDictionary<uint, int> DrinkBurdens { get; } = new Dictionary<uint, int>
    {
        [27318] = 150,
        [27320] = 100,
        [2458] = 75,
        [HealthDrinks.TinctureWcid] = 50,
        [FighterKit.PotionWcid] = 15,
        [VitalsMeans.HealthDraughtWcid] = 5,
        [ManaDrinks.TinctureWcid] = 50,
        [FighterKit.ManaPotionWcid] = 15,
        [VitalsMeans.ManaDraughtWcid] = 5,
        [FighterKit.StaminaPotionWcid] = 15,
    };

    /// <summary>The budget of one visit (see the class).</summary>
    /// <param name="capacity">Her capacity (the loot plan's, <see cref="LootContext.Of"/>).</param>
    /// <param name="loadLinePercent">The loot's load line (<see cref="MageLootThresholds.LoadLineOf"/>); 0, no limit, reads as the whole capacity.</param>
    /// <param name="burden">Her burden (the <c>EncumbranceVal</c> quality).</param>
    /// <param name="saleBurden">The burden of the loot this visit sells.</param>
    /// <param name="lines">The wares weighed.</param>
    /// <param name="measure">What she used and the loot since the last visit, or null (unmeasured).</param>
    /// <param name="ditchDrinks">M6 14 (the owner, 2026-11-14): the stamina dance covers her mana: every drink's keep is 0 and those held are sold, measured or not.</param>
    /// <param name="potionsOut">The Mana Potion rule carries none now (<see cref="Vitals.ManaPotionRule.Carries(Contracts.GameState)"/> is false): its line is ditched, every one held sold.</param>
    /// <param name="errand">What the hunt of the errand that comes next burns of one ware, or null: its line is held at its floor plus that count, as far as the load line allows (<see cref="PackErrandHold"/>).</param>
    public static PackBudget Plan(int capacity, int loadLinePercent, long burden, long saleBurden, IReadOnlyList<PackLine> lines, PackUseMeasure? measure, bool ditchDrinks = false, bool potionsOut = false, PackErrandNeed? errand = null)
    {
        PackErrandHold? hold = null;
        if (errand is not null)
        {
            (lines, hold) = WithErrand(capacity, loadLinePercent, burden, saleBurden, lines, measure, errand);
        }

        var budget = Ditched(ditchDrinks, potionsOut, PlanCuts(capacity, loadLinePercent, burden, saleBurden, lines, measure)) with { Errand = hold };
        if (!lines.Any(l => l.Least > 0))
        {
            return budget;
        }

        // The scarab stock (ScarabStock): the same budget with no line held, so the log names each cut the stock kept from a line
        var bare = PlanCuts(capacity, loadLinePercent, burden, saleBurden, [.. lines.Select(l => l with { Least = 0 })], measure);
        var holds = new List<PackStockHold>();
        foreach (var cut in budget.Cuts.Where(c => c.Line.Least > 0))
        {
            if (bare.Cuts.FirstOrDefault(b => b.Line.Wcid == cut.Line.Wcid) is { } free && free.Target < cut.Target)
            {
                holds.Add(new PackStockHold(cut.Line, free.Target, cut.Target));
            }
        }

        return budget with { Holds = holds };
    }

    /// <summary>
    /// The lines with the errand's ware held at its line plus the hunt's count, as far as the load line allows. The budget is planned once without the errand: where the ware stood there, and every other ware at its need
    /// (at its keep while nothing is measured, when no keep is cut), give the most of it that fits under the load line: the lower of the visit's and the hunt's ground's, less the room the errand's own gain takes. The
    /// errand's need comes before the loot's room, as every need does; it never takes her over the line.
    /// </summary>
    private static (IReadOnlyList<PackLine> Lines, PackErrandHold Hold) WithErrand(int capacity, int loadLinePercent, long burden, long saleBurden, IReadOnlyList<PackLine> lines, PackUseMeasure? measure, PackErrandNeed errand)
    {
        var index = -1;
        for (var i = 0; i < lines.Count && index < 0; i++)
        {
            index = lines[i].Wcid == errand.Wcid ? i : -1;
        }

        if (index < 0 || !lines[index].Cuttable)
        {
            var unmet = index < 0 ? "no line of the visit holds the ware" : "its line is not one a visit buys (carried, sold by no home vendor, or of no known burden)";
            return (lines, new PackErrandHold(errand, null, 0, 0, 0, 0, 0, unmet));
        }

        var l = lines[index];
        var plain = PlanCuts(capacity, loadLinePercent, burden, saleBurden, lines, measure);
        var cut = plain.Cuts.First(x => x.Line.Wcid == errand.Wcid);
        var stood = measure is null ? cut.Top : cut.Low;
        var others = (measure is null ? plain.AtTop : plain.AtLow) - ((long)stood * l.Unit);
        var percent = Math.Min(loadLinePercent <= 0 ? 100 : loadLinePercent, errand.LoadLinePercent <= 0 ? 100 : errand.LoadLinePercent);
        var loadLine = (long)Math.Max(0, capacity) * percent / 100;
        var fits = (int)Math.Clamp((loadLine - plain.Fixed - others - Math.Max(0, errand.Reserve)) / l.Unit, 0, int.MaxValue / 2);
        var want = (int)Math.Min(int.MaxValue / 2, (long)l.Floor + Math.Max(0, errand.Count));
        var least = Math.Max(stood, Math.Min(want, fits));
        var held = new List<PackLine>(lines) { [index] = l with { Keep = Math.Max(l.Keep, least), Errand = least } };
        return (held, new PackErrandHold(errand, l.Name, want, fits, least, cut.Target, loadLine));
    }

    /// <summary>The budget with every drink but the Mana Potion ditched when <paramref name="ditch"/> (its target 0, every one held sold), and the Mana Potion's line ditched when <paramref name="potionsOut"/>; else as it is.</summary>
    private static PackBudget Ditched(bool ditch, bool potionsOut, PackBudget budget)
    {
        bool Out(PackLine l) => l.Drink && (l.Wcid == Vitals.ManaPotionRule.Wcid ? potionsOut : ditch);
        if (!budget.Cuts.Any(x => Out(x.Line)))
        {
            return budget;
        }

        var was = budget.Cuts.Where(x => Out(x.Line)).Sum(x => (long)x.Target * x.Line.Unit);
        var cuts = budget.Cuts.Select(x => !Out(x.Line) ? x : x with { Need = 0, Low = 0, Target = 0, Sell = x.Line.Held }).ToList();
        var kept = cuts.Where(x => Out(x.Line)).Sum(x => (long)x.Target * x.Line.Unit);
        return budget with { Cuts = cuts, Planned = budget.Planned - was + kept, DrinksDitched = true };
    }

    private static PackBudget PlanCuts(int capacity, int loadLinePercent, long burden, long saleBurden, IReadOnlyList<PackLine> lines, PackUseMeasure? measure)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var percent = loadLinePercent <= 0 ? 100 : loadLinePercent;
        var line = (long)Math.Max(0, capacity) * percent / 100;
        var held = lines.Sum(l => (long)l.Held * l.Unit);
        var fixedBurden = Math.Max(0, burden - Math.Max(0, saleBurden) - held);
        var uncut = lines.Where(l => !l.Cuttable).ToList();
        var uncutBurden = uncut.Sum(l => (long)l.Held * l.Unit);
        var cuts = new List<PackCut>();
        var shortLows = new List<int>(); // M6 audit: each ware's low at one interval's use, where the budget falls back to when even the needs do not fit the line
        foreach (var l in lines.Where(l => l.Cuttable))
        {
            var top = Math.Max(l.Held, l.Keep);
            var use = measure?.UseOf(l.Wcid) ?? 0;
            var interval = (long)l.Floor + (l.Kind == PackLineKind.LootDrink ? use : Math.Max(use, 1)); // a line at least one over its line: cut to it, her first use would call a trip (the M6 14 T failure)
            var need = NeedOf(l.Floor, top, use, measure?.Minutes ?? 0, l.Kind == PackLineKind.LootDrink); // M6 audit (the owner, 2026-11-19): 75 minutes of her use over its line
            cuts.Add(new PackCut(l, use, need, top, LowOf(l, need, top), top, 0));
            shortLows.Add(Burned(l, use) ? LowOf(l, need, top) : LowOf(l, (int)Math.Min(top, interval), top)); // M6 sprint (m6-burned-75-min): a component she burns never falls back under 75 min of her use
        }

        var atTop = uncutBurden + cuts.Sum(x => (long)x.Top * x.Line.Unit);
        var atLow = uncutBurden + cuts.Sum(x => (long)x.Low * x.Line.Unit);
        if (measure is null)
        {
            return new PackBudget(PackBudgetVerdict.Unmeasured, capacity, percent, line, burden, saleBurden, held, fixedBurden, 0, 0, line - fixedBurden, atTop, atLow, atTop, 1, cuts, uncut);
        }

        var wanted = Math.Max(0, measure.LootWanted);
        var room = wanted;
        var budget = line - fixedBurden - room;
        if (atTop <= budget)
        {
            return new PackBudget(PackBudgetVerdict.Within, capacity, percent, line, burden, saleBurden, held, fixedBurden, room, measure.Minutes, budget, atTop, atLow, atTop, 1, cuts, uncut) { Wanted = wanted };
        }

        if (budget < atLow)
        {
            // M6 audit (the owner, 2026-11-19: about 75 minutes of consumables, a town trip an hour with the bot's rebuff): the needs come before the loot's room. Live 2026-11-19 04:03:03 and 04:26:05 UTC
            // (run 4, level 11, the Burrow): the rule of before cut the tapers to their line and one interval's use (200 -> 79, then 92), and the next trip came 23 minutes after the last.
            var free = line - fixedBurden;
            if (free >= atLow)
            {
                for (var i = 0; i < cuts.Count; i++)
                {
                    var x = cuts[i];
                    cuts[i] = x with { Target = x.Low, Sell = x.Line.Drink ? Math.Max(0, x.Line.Held - x.Low) : 0 };
                }

                var kit = uncutBurden + cuts.Sum(x => (long)x.Target * x.Line.Unit);
                return new PackBudget(PackBudgetVerdict.KitFirst, capacity, percent, line, burden, saleBurden, held, fixedBurden, free - atLow, measure.Minutes, atLow, atTop, atLow, kit, 0, cuts, uncut) { Wanted = wanted };
            }

            // Even with no room for the loot the needs are over the line: from the needs toward one interval's use, by one scale (at worst one interval, the rule of before).
            var atShort = uncutBurden + cuts.Select((x, i) => (long)shortLows[i] * x.Line.Unit).Sum();
            var back = atLow == atShort ? 0 : Math.Clamp((double)(free - atShort) / (atLow - atShort), 0, 1);
            for (var i = 0; i < cuts.Count; i++)
            {
                var x = cuts[i];
                var target = shortLows[i] + (int)Math.Floor((x.Low - shortLows[i]) * back);
                cuts[i] = x with { Target = target, Sell = x.Line.Drink ? Math.Max(0, x.Line.Held - target) : 0 };
            }

            var squeezed = uncutBurden + cuts.Sum(x => (long)x.Target * x.Line.Unit);
            return new PackBudget(PackBudgetVerdict.AtNeeds, capacity, percent, line, burden, saleBurden, held, fixedBurden, 0, measure.Minutes, free, atTop, atLow, squeezed, back, cuts, uncut) { Wanted = wanted };
        }

        var scale = atTop == atLow ? 0 : Math.Clamp((double)(budget - atLow) / (atTop - atLow), 0, 1);
        for (var i = 0; i < cuts.Count; i++)
        {
            var x = cuts[i];
            var target = x.Low + (int)Math.Floor((x.Top - x.Low) * scale);
            cuts[i] = x with { Target = target, Sell = x.Line.Drink ? Math.Max(0, x.Line.Held - target) : 0 };
        }

        var planned = uncutBurden + cuts.Sum(x => (long)x.Target * x.Line.Unit);
        return new PackBudget(PackBudgetVerdict.Scaled, capacity, percent, line, burden, saleBurden, held, fixedBurden, room, measure.Minutes, budget, atTop, atLow, planned, scale, cuts, uncut) { Wanted = wanted };
    }

    /// <summary>
    /// M6 sprint (<c>m6-burned-75-min</c>, docs/session.md section 149; the owner's rule of 2026-11-19: consumables about 75 minutes of her measured use): true for a spell component she burned between the two visits. Its need (its
    /// line and <see cref="SupplyMinutes"/> of that use) is its floor in every verdict: when even the needs do not fit the line, the other wares fall back toward one interval's use and the loot's room is none, but a burned
    /// component stays at its need; the full-pack line calls the trip when the pack fills. Run 9 (2026-11-20 20:50:55 UTC): "cut Pyreal Scarab ... 100 -> 56 (held 33, keep 100; need 63 ... 16 used in 54.1 min)", one
    /// interval's use under its need, and the Uziz stop on the way out bought to 56: 8 of the run's 20 ways out made the stop again (519 s by their <c>ms=</c> fields) for 8 to 37 scarabs.
    /// </summary>
    private static bool Burned(PackLine l, int use) => use > 0 && !l.Drink && ComponentWeenies.TryGetByWcid(l.Wcid, out _);

    /// <summary>
    /// M6 audit (the owner's decision of 2026-11-19: about <see cref="SupplyMinutes"/> of her measured use): a ware's need, the one formula of it. Its line (<paramref name="floor"/>) plus one interval's use, at least one (a loot
    /// drink: what she drank), or its line plus <see cref="SupplyMinutes"/> of that use over <paramref name="minutes"/> when that is more; never over <paramref name="top"/>. The visit's budget (<see cref="Plan"/>) and the session's
    /// first audit (<see cref="SupplyTopUp"/>, with the use the checkpoint carried) both read it.
    /// </summary>
    /// <param name="floor">The line: the higher of <c>trip_under</c> and <c>stop_under</c>.</param>
    /// <param name="top">The most it may be: the keep, or the count held when that is more.</param>
    /// <param name="use">The count used over <paramref name="minutes"/>.</param>
    /// <param name="minutes">The minutes the use was measured over (0: not measured).</param>
    /// <param name="lootDrink">True for a drink no line names (its need is what she drank, with no one over its line).</param>
    public static int NeedOf(int floor, int top, int use, double minutes, bool lootDrink = false)
    {
        var interval = (long)floor + (lootDrink ? use : Math.Max(use, 1));
        var horizon = minutes > 0 && use > 0 ? (long)floor + (long)Math.Ceiling(use * SupplyMinutes / minutes) : interval;
        return (int)Math.Min(top, Math.Max(interval, horizon));
    }

    /// <summary>M6 audit: a ware's low for a need: a drink may go down to it (the rest is sold), any other ware never under the count held (it is only not bought); never under its floor.</summary>
    private static int LowOf(PackLine l, int need, int top)
    {
        var low = l.Drink ? need : Math.Max(l.Held, need);
        return Math.Min(top, Math.Max(Math.Max(low, Math.Max(l.Least, l.Errand)), Math.Min(l.Floor, top)));
    }
}
