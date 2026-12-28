using System.Collections.Concurrent;
using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Mage;

/// <summary>What <see cref="LogisticsCounters.Check"/> says the loop must do.</summary>
public enum LogisticsKind
{
    /// <summary>All is well: no stock line is under its lines and the load is under the burden line.</summary>
    None,

    /// <summary>A trip is due: a restockable line is under its <c>trip_under</c>, or the load passed the burden line. The loop finishes its fight step and goes.</summary>
    Trip,

    /// <summary>The loop must stop: a line is under its <c>stop_under</c> (for a carried line, which no trip restocks, the only trigger it has).</summary>
    Stop,

    /// <summary>The counts are not read yet: the pack's list is not known, or a held item's description has not arrived. Nothing is judged (a false stop at login would be worse); callers treat it as <see cref="None"/> and ask again.</summary>
    Unread,
}

/// <summary>Why a <see cref="LogisticsVerdict"/> is what it is.</summary>
public enum LogisticsCause
{
    /// <summary>Nothing is due.</summary>
    None,

    /// <summary>A restockable line is under its <c>trip_under</c> (a <see cref="LogisticsKind.Trip"/>).</summary>
    StockLow,

    /// <summary>A line is under its <c>stop_under</c> (a <see cref="LogisticsKind.Stop"/>).</summary>
    StockStop,

    /// <summary>The load passed the supplies' burden line (a <see cref="LogisticsKind.Trip"/>).</summary>
    Burden,

    /// <summary>M5 7 F29 (D96): the sell trip's schedule: the profile's <c>loot.trip_every_buff_cycles</c> buff cycles have run since the last trip (a <see cref="LogisticsKind.Trip"/>).</summary>
    Cadence,

    /// <summary>M5 7 F29 (D96): the main pack's free slots are under the profile's <c>loot.min_free_slots</c> (a <see cref="LogisticsKind.Trip"/>).</summary>
    Slots,

    /// <summary>The pack's list is not known yet, or is incomplete (<see cref="LogisticsKind.Unread"/>).</summary>
    PackUnread,

    /// <summary>A held item has no description yet, so its ware is unknown (<see cref="LogisticsKind.Unread"/>).</summary>
    ItemsUnsettled,

    /// <summary>The burden capacity is not known (no Strength), so the load cannot be judged (<see cref="LogisticsKind.Unread"/>).</summary>
    CapacityUnread,

    /// <summary>
    /// M6 item 1 c (D41): the spell plan's next level of a line is readable and a scrivener of the home town sells it (<see cref="ScrivenerLearnPlan"/>; a <see cref="LogisticsKind.Trip"/>, after every other trigger): the trip buys and reads it.
    /// </summary>
    Learn,

    /// <summary>M6 7 AT: the loot she carries is worth the ground's <c>loot.sale_trip_value</c> while a stock line or a scroll is wanted and the coin cannot pay it: a sale trip (a <see cref="LogisticsKind.Trip"/>, after every other trigger); the trip sells, and the buys the coin then pays are the same visit's.
    /// M6 14 T (the sprint of 2026-11-12: two sale trips in nine minutes, the first for 3,600 pyreals): only what the sale will offer is counted, and the trip is called only when the coin with the sale's payout pays a want.</summary>
    Sale,

    /// <summary>M6 7 AU: the Foci of Enchantment or of Artifice is due: the Burrow's gate conditions are met, the school is trained, the focus is not in the pack, a home scrivener sells it and the purse pays it (a <see cref="LogisticsKind.Trip"/>, before the learn trips).</summary>
    Foci,

    /// <summary>
    /// M6 14 pack room (<c>m6-pack-room</c>, amends <c>m6-full-pack-no-trip</c>; live 2026-11-14: the loot left 473 items over its load line in two hours and no trip was called): the loot's plans left an item over the load line since the
    /// last visit home (<see cref="PackRoomMemory.LoadLeftItems"/>): the pack is full of what she would sell, so a trip home sells it (a <see cref="LogisticsKind.Trip"/>, after the burden line). The visit clears it; the autopilot's minimum
    /// fight stint holds it after a trip.
    /// </summary>
    FullPack,

    /// <summary>
    /// M6 14 hour load (the owner, 2026-11-16: runs of about an hour, the pack at 150% when the trip leaves): the cycle's minutes of fighting on a comfortable ground are fought (<see cref="CycleLoad.HourDue"/>). The autopilot calls it after
    /// the counters' own triggers and the buff bot's (they win); the counters never return it (<see cref="LogisticsVerdict.HourUp"/>).
    /// </summary>
    Hour,

    /// <summary>
    /// The cycle's full-pack trip (the owner, 2026-12-13; replaces the hour's clocked trip, which <c>--autopilot-hour-trip on</c> restores): the loot line has risen to its top and holds there (<see cref="CycleLoad.TopLine"/>), and the
    /// pack is full at it: her burden has reached the line, or the loot plans turned items away for the load since the line held (<see cref="CycleLoad.LeftAtTop"/>), the swap having nothing left it would take.
    /// </summary>
    CycleFull,
}

/// <summary>
/// One answer of <see cref="LogisticsCounters.Check"/>: what is due, the trigger named (the line, the count it holds, the threshold it is under; or the burden and its line). A value: building it allocates nothing; the
/// words (<see cref="Reason"/>, <see cref="Trigger"/>) are made when asked, for a log line on a change, never per frame.
/// </summary>
/// <param name="Kind">None, trip, stop or unread.</param>
/// <param name="Cause">The trigger.</param>
/// <param name="Line">The stock line behind a stock trigger, else null.</param>
/// <param name="Held">The count the line holds (a stock trigger), or the items not yet described (<see cref="LogisticsCause.ItemsUnsettled"/>), else 0.</param>
/// <param name="Threshold">For a stock trigger, the count the line was judged against (<see cref="StockOutlook.Under"/>: the higher of its trip and stop lines as the counters read them); for the others, the trigger's own line; else 0.</param>
/// <param name="BurdenPercent">The load as a share of the capacity, rounded up (a burden trigger), else 0.</param>
/// <param name="LinePercent">The supplies' burden line (a burden trigger), else 0.</param>
/// <param name="Carried">True when the line is carried (no vendor of the ground sells it, so only its stop applies).</param>
public readonly record struct LogisticsVerdict(LogisticsKind Kind, LogisticsCause Cause, StockLine? Line, int Held, int Threshold, int BurdenPercent, int LinePercent, bool Carried = false)
{
    /// <summary>
    /// M6 safe load (the owner, 2026-11-20: never a trip home to sell before 40 minutes on the ground; other reasons are not held to it): true for a trip whose cure is a sale, the pack's weight or room or the loot's worth
    /// (<see cref="LogisticsCause.Burden"/>, <see cref="LogisticsCause.Cadence"/>, <see cref="LogisticsCause.Slots"/>, <see cref="LogisticsCause.Sale"/>, <see cref="LogisticsCause.FullPack"/>); the hour's own trip comes after its hour.
    /// </summary>
    public bool IsSale => Kind == LogisticsKind.Trip && Cause is LogisticsCause.Burden or LogisticsCause.Cadence or LogisticsCause.Slots or LogisticsCause.Sale or LogisticsCause.FullPack or LogisticsCause.CycleFull;

    /// <summary>M6 1 c: the plan's answer behind a <see cref="LogisticsCause.Learn"/> trip (the spell, the numbers), else null.</summary>
    public LearnNeed? Learn { get; init; }

    /// <summary>M6 7 AU: the focus behind a <see cref="LogisticsCause.Foci"/> trip, else null.</summary>
    public FocusNeed? Focus { get; init; }

    /// <summary>For the line of what heals him, the uses left in all the kits held; else null.</summary>
    public int? KitUses { get; init; }

    /// <summary>M6 14 T: the pyreals the sale behind a <see cref="LogisticsCause.Sale"/> trip is expected to pay (each offered item's Value at its best buyer's rate), else 0.</summary>
    public long SalePayout { get; init; }

    /// <summary>Nothing is due.</summary>
    public static LogisticsVerdict AllWell => new(LogisticsKind.None, LogisticsCause.None, null, 0, 0, 0, 0);

    /// <summary>M6 14 hour load: the hour's trip, with the minutes fought, the hour, the burden in percent of the capacity and the line at the top.</summary>
    /// <param name="minutesFought">The minutes since the cycle's first fight frame.</param>
    /// <param name="hourMinutes">The settings' minutes.</param>
    /// <param name="burdenPercent">The burden now, in percent of the capacity (rounded up).</param>
    /// <param name="topPercent">The line at the end of the ramp.</param>
    public static LogisticsVerdict HourUp(int minutesFought, int hourMinutes, int burdenPercent, int topPercent) => new(LogisticsKind.Trip, LogisticsCause.Hour, null, minutesFought, hourMinutes, burdenPercent, topPercent);

    /// <summary>The cycle's full-pack trip, with the burden, the capacity, the burden in percent of the capacity (rounded up) and the line at the top.</summary>
    /// <param name="burden">The burden now.</param>
    /// <param name="capacity">The capacity now.</param>
    /// <param name="burdenPercent">The burden in percent of the capacity, rounded up.</param>
    /// <param name="topPercent">The line the loot holds at.</param>
    public static LogisticsVerdict CycleFullUp(int burden, int capacity, int burdenPercent, int topPercent) => new(LogisticsKind.Trip, LogisticsCause.CycleFull, null, burden, capacity, burdenPercent, topPercent);

    /// <summary>True when a stock line a home vendor sells is under its line (a trip for <see cref="LogisticsCause.StockLow"/>, or a stop for <see cref="LogisticsCause.StockStop"/> that is no carried line): what only a buy cures.</summary>
    public bool IsStockDue => (Kind == LogisticsKind.Trip && Cause == LogisticsCause.StockLow) || (Kind == LogisticsKind.Stop && Cause == LogisticsCause.StockStop && !Carried);

    /// <summary>True when a trip is due.</summary>
    public bool IsTrip => Kind == LogisticsKind.Trip;

    /// <summary>True when the loop must stop.</summary>
    public bool IsStop => Kind == LogisticsKind.Stop;

    /// <summary>A trip for a stock line under its stop line: what the old stop restocked, and an urgent trip under fire (no stop: docs/autopilot-rules.md, "A missing supply never stops the climb").</summary>
    public bool IsUnderStop => IsTrip && Cause == LogisticsCause.StockLow && Line is { } line && Held < line.StopUnder;

    /// <summary>
    /// The reason in words, naming the trigger: the line, its count and its threshold (<c>Prismatic Taper: 11 held, under its stop line 12</c>), or <c>burden 91% over the line 90%</c>. Allocates: ask on a change, not per frame.
    /// </summary>
    public string Reason => Cause switch
    {
        LogisticsCause.StockLow => string.Create(CultureInfo.InvariantCulture, $"{Line?.Name}: {Held} held, under its trip line {Threshold}"),
        LogisticsCause.StockStop => string.Create(CultureInfo.InvariantCulture, $"{Line?.Name}: {Held} held, under its stop line {Threshold}{(Carried ? " (carried: no vendor of the ground restocks it)" : string.Empty)}"),
        LogisticsCause.Burden => string.Create(CultureInfo.InvariantCulture, $"burden {BurdenPercent}% over the line {LinePercent}%"),
        LogisticsCause.Cadence => string.Create(CultureInfo.InvariantCulture, $"{Held} buff cycles since the last trip, the schedule is {Threshold}"),
        LogisticsCause.Slots => string.Create(CultureInfo.InvariantCulture, $"{Held} free slot(s), under the floor {Threshold}"),
        LogisticsCause.PackUnread => "the pack's list is not known yet",
        LogisticsCause.ItemsUnsettled => string.Create(CultureInfo.InvariantCulture, $"{Held} held items have no description yet"),
        LogisticsCause.CapacityUnread => "the burden capacity is not known (no Strength)",
        LogisticsCause.Learn => $"learn {Learn?.Spell?.Name}: {Learn?.Why}",
        LogisticsCause.Foci => $"foci {Focus?.Focus.Name}: {Focus?.Why}",
        LogisticsCause.Sale => string.Create(CultureInfo.InvariantCulture, $"the loot carried is worth {Held} Value, the sale line is {Threshold}, and the coin cannot pay what is wanted{(SalePayout > 0 ? $"; its sale (about {SalePayout} pyreals) does" : string.Empty)}"),
        LogisticsCause.FullPack => string.Create(CultureInfo.InvariantCulture, $"full pack: the loot left {Held} great-cantrip piece(s) or quest want(s) over its load line {LinePercent}% since the last visit (burden {BurdenPercent}% of the capacity): a trip sells what she carries (m6-pack-room)"),
        LogisticsCause.Hour => string.Create(CultureInfo.InvariantCulture, $"the hour: {Held} minute(s) fought on a comfortable ground, the cycle's target is {Threshold}; burden {BurdenPercent}% of the capacity under the hour's line {LinePercent}%: a trip sells what she carries (m6-hour-load)"),
        LogisticsCause.CycleFull => string.Create(CultureInfo.InvariantCulture, $"the cycle's pack is full at its top line {LinePercent}%: burden {Held} of {Threshold} ({BurdenPercent}% of the capacity); a trip sells what she carries (m6-full-pack-trip)"),
        _ => "all well",
    };

    /// <summary>The trigger as the verdict's field reads it (<c>trigger=</c>): <c>stock:&lt;name&gt;</c>, <c>stop:&lt;name&gt;</c>, <c>burden</c>, <c>unread</c> or <c>none</c>. Allocates: ask on a change.</summary>
    public string Trigger => Cause switch
    {
        LogisticsCause.StockLow => "stock:" + Line?.Name,
        LogisticsCause.StockStop => "stop:" + Line?.Name,
        LogisticsCause.Burden => "burden",
        LogisticsCause.Cadence => "cadence",
        LogisticsCause.Slots => "slots",
        LogisticsCause.Learn => "learn:" + Learn?.Spell?.Name,
        LogisticsCause.Foci => "foci:" + Focus?.Focus.Name,
        LogisticsCause.Sale => "sale",
        LogisticsCause.FullPack => "full-pack",
        LogisticsCause.Hour => "hour",
        LogisticsCause.CycleFull => "cycle-full",
        LogisticsCause.None => "none",
        _ => "unread",
    };
}

/// <summary>How the counters judge a stock line (<see cref="LogisticsCounters.OutlookOf"/>).</summary>
public enum StockRule
{
    /// <summary>Under its line (the higher of its trip and stop lines) it calls a trip.</summary>
    Normal,

    /// <summary>The Prismatic Taper line while the counters fill tapers (<see cref="LogisticsCounters.FillsTapers"/>): its trip line is its keep.</summary>
    Fills,

    /// <summary>No vendor of the ground sells it: it calls no trip, and under its stop line it is named (<see cref="LogisticsCounters.UnderStop"/>).</summary>
    Carried,

    /// <summary>A carried line only the war options burn: under its stop line the spells that need it are dropped (<see cref="LogisticsCounters.AtFloor"/>).</summary>
    FloorOnly,

    /// <summary>A drink's line while the stamina dance covers her mana (<see cref="LogisticsCounters.DrinksDitched"/>): no stop, no trip, no buy.</summary>
    DrinksCovered,

    /// <summary>The Mana Potion's line over the rule's level (<c>potions_max_level</c>) (<see cref="LogisticsCounters.IsPotionOut"/>): no stop, no trip, no buy, and those held are sold.</summary>
    PotionsOut,

    /// <summary>An account formula's line (<see cref="FociComponents.IsAccountOnly"/>): never bought, judged by nothing.</summary>
    AccountOnly,

    /// <summary>A component only buffs she may skip burn (<see cref="LogisticsCounters.IsSkipOnly"/>): short, it calls no trip of its own.</summary>
    SkipOnly,

    /// <summary>A component nothing the role casts burns (<see cref="LogisticsCounters.IsNotCast"/>, and none of its own buffs by the stated plan): no stop, no trip, no buy, and those held are kept.</summary>
    NotCast,
}

/// <summary>What the last counted <see cref="LogisticsCounters.Check"/> made of a stock line.</summary>
public enum StockCall
{
    /// <summary>Not short, or judged by nothing.</summary>
    None,

    /// <summary>Short: it calls a trip (the verdict names the first such line).</summary>
    Due,

    /// <summary>Short, and the purse cannot pay the wares that lift it clear of its line (<see cref="LogisticsCounters.IsHeldBack"/>).</summary>
    HeldBack,

    /// <summary>Short, and only buffs she may skip burn it: those buffs wait for the next trip.</summary>
    WaitsForTrip,

    /// <summary>A floor-only line under its stop line: the spells that need it are dropped.</summary>
    AtFloor,
}

/// <summary>One stock line as the last counted <see cref="LogisticsCounters.Check"/> judged it. A value: reading it allocates nothing.</summary>
/// <param name="Line">The line as the check judged it (its keep raised or cut as it stood then).</param>
/// <param name="Held">The count held.</param>
/// <param name="Keep">The keep a visit buys to.</param>
/// <param name="Under">The count a short is judged against: the higher of <see cref="LogisticsCounters.TripUnderOf"/> and <see cref="LogisticsCounters.StopUnderOf"/>; a floor-only line's stop line; 0 for a line that calls nothing (carried, suspended).</param>
/// <param name="Rule">How the line is judged.</param>
/// <param name="Call">What the check made of it.</param>
/// <param name="CoinWanted">For <see cref="StockCall.HeldBack"/>, the purse in pyreals (coin and note faces) at which the trip goes (<see cref="LogisticsCounters.HeldBackCoin"/>); else 0.</param>
public readonly record struct StockOutlook(StockLine Line, int Held, int Keep, int Under, StockRule Rule, StockCall Call, long CoinWanted)
{
    /// <summary>True for a component only the character's own buffs burn, as it casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>).</summary>
    public bool OwnBuffs { get; init; }
}

/// <summary>
/// M6 item 1 d (slice c's loose end): the learn triggers held after a learn trip that bought nothing (a short purse, a refused buy), so the counters do not call the same trip again at once. A hold on a spell lasts until the purse
/// (M6 16 E5a2: what the scrivener's counter can pay with, the coin and the faces of the trade notes held, <see cref="PurseView.CounterCanPayUnreadAsZero"/>; until then the coin alone) covers the scroll's price (only when the purse was the reason, M6 1 fix 1-R1) or the character's level rises past the level at the hold; then it is released (and forgotten). One per session (<see cref="Shared"/>): the logistics
/// station sets it, every counters' <see cref="LogisticsCounters.LearnDue"/> reads it. Game thread only (the tests give each counters its own).
/// </summary>
public sealed class LearnHolds
{
    private readonly ConcurrentDictionary<uint, (int Price, int Level, bool Purse)> _holds = new(); // Shared is read by parallel tests

    /// <summary>The session's holds.</summary>
    public static LearnHolds Shared { get; } = new();

    /// <summary>The holds standing (an outgrown one stays counted until it is next read).</summary>
    public int Count => _holds.Count;

    /// <summary>Holds the learn trigger of <paramref name="spellId"/> until the coin reaches <paramref name="price"/> or the level passes <paramref name="level"/>; true when the hold is new (the caller logs it, once).</summary>
    /// <param name="spellId">The spell the trip did not buy.</param>
    /// <param name="price">The scroll's price.</param>
    /// <param name="level">The character's level at the trip.</param>
    /// <param name="purse">M6 1 fix (1-R1): true when the purse was the reason (the coin short of the price): the hold then releases on coin as well as on the level; false for any other cause (the scrivener not reached, the scroll not listed, no scroll after the walk, a refused buy): the coin proves nothing, so only a level rise releases it.</param>
    public bool Hold(uint spellId, int price, int level, bool purse = true)
    {
        if (_holds.ContainsKey(spellId))
        {
            return false;
        }

        _holds[spellId] = (price, level, purse);
        return true;
    }

    /// <summary>Lets go of the hold of <paramref name="spellId"/>: the scroll was bought after all.</summary>
    /// <param name="spellId">The spell.</param>
    public void Release(uint spellId) => _holds.TryRemove(spellId, out _);

    /// <summary>True while <paramref name="spellId"/> is held for this coin and level; a hold the coin or the level has outgrown is released here. Allocation-free.</summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="coins">The coin now.</param>
    /// <param name="level">The level now.</param>
    public bool Holds(uint spellId, int coins, int level)
    {
        if (!_holds.TryGetValue(spellId, out var hold))
        {
            return false;
        }

        if ((hold.Purse && coins >= hold.Price) || level > hold.Level)
        {
            _holds.TryRemove(spellId, out _);
            return false;
        }

        return true;
    }

    /// <summary>M6 14 T: true while <paramref name="spellId"/> would be held at this coin and level; nothing is released (a question about a purse she does not hold yet, the sale's). Allocation-free.</summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="coins">The coin asked about.</param>
    /// <param name="level">The level now.</param>
    public bool Standing(uint spellId, long coins, int level) => _holds.TryGetValue(spellId, out var hold) && !((hold.Purse && coins >= hold.Price) || level > hold.Level);

    /// <summary>A number that changes when the set of standing holds does (for the counters' cache). Allocation-free.</summary>
    /// <param name="coins">The coin now.</param>
    /// <param name="level">The level now.</param>
    internal int Key(int coins, int level)
    {
        var key = 0;
        foreach (var (spell, hold) in _holds)
        {
            if ((!hold.Purse || coins < hold.Price) && level <= hold.Level)
            {
                key = HashCode.Combine(key, spell);
            }
        }

        return key;
    }
}

/// <summary>
/// The mage's logistics counters over a ground's <c>supplies</c> section (M5 item 3 m4, D48): "is a trip due, or must I stop?". Every number is the profile's, none is in code: for each stock line the count held (the
/// stacks of that ware in the main pack and the side packs, summed), a <b>trip</b> when a restockable line is under its <c>trip_under</c>, a <b>stop</b> when any line is under its <c>stop_under</c>, a trip when the load
/// passes the supplies' <c>burden_trip_percent</c> of the capacity. A carried line (<see cref="HuntingGround.IsCarried"/>: no vendor of the ground sells it, the den's Platinum and Pyreal Scarabs, D8) has no trip, only its
/// stop, which the logistics station names as the buy-trip's (M6 item 1 d, D12: <see cref="BuyTripStation"/>). A ground whose supplies hold no stock line (the outdoor grounds) judges nothing: <see cref="Active"/> is false and every check is <see cref="LogisticsKind.None"/>.
/// <para>M5 7 P7s (D148): a carried line named floor-only (<see cref="ComponentFloor.FloorOnly"/>: only the war options need it) is no stop: under its <c>stop_under</c> it is <see cref="AtFloor"/>, the spells that need it are dropped
/// and the run goes on; every other line keeps its trip and stop.</para>
/// </summary>
/// <remarks>
/// <para><b>Order.</b> A stop outranks a trip; among stops and among trips the first line of the profile's order is named; a stock trip outranks the burden trip, and the burden trip the full-pack trip (M6 14 pack room,
/// <see cref="LogisticsCause.FullPack"/>: the loot left an item over its load line since the last visit, <see cref="PackRoomMemory"/>). The first trigger is the verdict's reason.</para>
/// <para><b>The load</b> is read as the loot rule reads it (<see cref="LootContext.Of"/>: the burden is the <c>EncumbranceVal</c> quality, the capacity comes from the Strength with the registry applied and the carrying
/// augmentations, as the inventory page computes it). The load "passes" the line when it is strictly over it: <c>burden * 100 &gt; capacity * burden_trip_percent</c>.</para>
/// <para><b>Unread.</b> Before the pack's list and the held items' descriptions have arrived the counts are not the truth, and a false stop at login would be worse than none; <see cref="Check"/> then says
/// <see cref="LogisticsKind.Unread"/>, which a caller treats as "not yet".</para>
/// <para><b>Cost.</b> <see cref="Check"/> is called every frame by a fight or a loop and allocates nothing once constructed (the lines and the counts are arrays made once; <c>LogisticsCountersTests</c> pins it). The words of
/// a verdict are made on demand.</para>
/// </remarks>
public sealed class LogisticsCounters
{
    private StockLine[] _lines;
    private StockLine[] _profile;
    private bool[] _spare;
    private int[] _spareKeep;
    private StockOutlook[] _outlook;
    private bool[] _skipOnly;
    private bool[] _skipShort;
    private int[] _keepBeforePlan;
    private bool[] _carried;
    private bool[] _floorOnly;
    private bool[] _atFloor;
    private bool[] _heldBack;
    private bool[] _accountOnly;
    private bool _accountOff;
    private bool[] _drinkLine;
    private bool _drinksOff;
    private CharacterRole _role = CharacterPolicy.Other.Role;
    private RemedyLines? _remedies;
    private int _level;
    private bool _ditchRead;
    private int _ditchKey;
    private object? _ditchBook;
    private object? _ditchTable;
    private int _ditchSlots;
    private string _drinksWhy = "not read yet: no counted check has read the stamina dance (" + DrinkDitch.Tag + ")";
    private readonly Func<uint, bool> _holdsFocus;
    private static readonly HashSet<uint> AllFociWcids = [.. GearKit.FociWcids];
    private long _noteFaces;
    private int[] _held;
    private readonly int _burdenTripPercent;
    private readonly int _lootLoadLinePercent;
    private readonly int _tripEveryCycles;
    private readonly int _minFreeSlots;
    private int _cyclesAtTrip;
    private readonly int _taperIndex;
    private TaperRule _taperRule;
    private TaperFigures _taperFigures = TaperFigures.Defaults;
    private bool _fillTapers;
    private readonly HuntingGround _ground;
    private readonly bool _sellsScrolls;
    private Ladder? _ladder; // LadderOf's last answer
    private bool _rungNamesGround; // whether a rung of it names the ground
    private object? _learnBook;
    private int _learnKey;

    /// <summary>M6 item 14 (the den run): the travel lines an order adds to the learn plan, read first (<see cref="ScrivenerLearnPlan.DenRunLines"/>), or empty. The autopilot sets it before the counters are read.</summary>
    public IReadOnlyList<string> OrderLines { get; set; } = [];
    private LearnNeed? _learnDue;
    private readonly LearnHolds _learnHolds;
    private readonly ComponentNeeds _needs;
    private int _needsSeen;
    private readonly int _saleTripValue;
    private bool _learnCoinShort;

    /// <summary>True when the coin of a sale may be raised for a scroll. No trip is made for a role that casts only its own buffs (<see cref="CharacterRole.CastsInTheField"/>): a visit made for another reason buys the scroll.</summary>
    private bool LearnShort => _learnCoinShort && _role.CastsInTheField;

    private const uint FocusContainerType = 2;
    private readonly HashSet<uint> _fociHeld = [];
    private readonly IReadOnlySet<uint> _fociWcids = FociPlan.WcidsOf(ScrivenerCatalog.Default);
    private int _fociKey = int.MinValue;
    private FocusNeed? _fociDue;
    private string _fociNote = string.Empty;
    private int _saleKey = int.MinValue;
    private long _saleValue;
    private long _salePayout;
    private readonly List<LearnNeed> _learnQueue = new(8);
    private readonly List<LearnNeed?> _learnFloor = new(8); // M6 sprint (m6-gate-learn-floor): each queued need's gate level, or null
    private long[] _heldBackCoin;
    private readonly LootBuyer[] _buyers;
    private readonly int _tripSpendPercent;
    private bool _saleWaits;

    /// <summary>Counters over <paramref name="ground"/>'s supplies; which lines are carried is read from its vendors once, here.</summary>
    /// <param name="ground">The ground (its supplies section and its vendors' wares).</param>
    /// <param name="floorOnly">M5 7 P7s (D148): the weenie class ids of the carried lines whose floor drops spells instead of stopping (<see cref="ComponentFloor.FloorOnly"/>); null: none (today's stop for every carried line). A wcid that is not a carried line is ignored.</param>
    /// <param name="learnHolds">M6 1 d: the learn triggers held after a trip that bought nothing; null: the session's (<see cref="LearnHolds.Shared"/>).</param>
    /// <param name="componentNeeds">M6 7 AT: the components the buff passes found the pack short of (<see cref="ComponentNeeds"/>); their stock lines are raised to the passes' want; null: the session's.</param>
    public LogisticsCounters(HuntingGround ground, IEnumerable<uint>? floorOnly = null, LearnHolds? learnHolds = null, ComponentNeeds? componentNeeds = null)
    {
        _learnHolds = learnHolds ?? LearnHolds.Shared;
        _needs = componentNeeds ?? ComponentNeeds.Shared;
        ArgumentNullException.ThrowIfNull(ground);
        var stock = ground.Supplies.Stock;
        var floor = new HashSet<uint>(floorOnly ?? []);
        _lines = new StockLine[stock.Count];
        _carried = new bool[stock.Count];
        _floorOnly = new bool[stock.Count];
        _atFloor = new bool[stock.Count];
        _heldBack = new bool[stock.Count];
        _accountOnly = new bool[stock.Count];
        _drinkLine = new bool[stock.Count];
        _heldBackCoin = new long[stock.Count];
        _held = new int[stock.Count];
        _spare = new bool[stock.Count];
        _spareKeep = new int[stock.Count];
        _outlook = new StockOutlook[stock.Count];
        _skipOnly = new bool[stock.Count];
        _skipShort = new bool[stock.Count];
        _keepBeforePlan = new int[stock.Count];
        _profile = [.. stock];
        _groundStock = stock;
        for (var i = 0; i < stock.Count; i++)
        {
            _lines[i] = stock[i];
            _carried[i] = ground.IsCarried(stock[i].Wcid);
            _floorOnly[i] = _carried[i] && floor.Contains(stock[i].Wcid);
            _accountOnly[i] = FociComponents.IsAccountOnly(stock[i].Wcid);
            _drinkLine[i] = PackBudgetRule.DrinkBurdens.ContainsKey(stock[i].Wcid);
            _spare[i] = !_carried[i] && IsSpare(stock[i]);
            if (_spare[i])
            {
                _spareKeep[i] = SpareKeep(stock[i], 0, 0);
                _lines[i] = stock[i] with { Keep = _spareKeep[i] }; // M6 sprint (m6-spare-burn): one burn over its lines before any use is measured
            }

            var rule = _floorOnly[i] ? StockRule.FloorOnly : _carried[i] ? StockRule.Carried : _accountOnly[i] ? StockRule.AccountOnly : StockRule.Normal;
            _outlook[i] = new StockOutlook(_lines[i], 0, _lines[i].Keep, 0, rule, StockCall.None, 0);
        }

        _taperIndex = Array.FindIndex(_lines, l => l.Wcid == GearKit.PrismaticTaperWcid);
        _holdsFocus = _fociHeld.Contains; // made once: Check allocates nothing

        (_burdenTripPercent, _lootLoadLinePercent) = (MageLootThresholds.LoadLineOf(ground, trip: true), MageLootThresholds.LoadLineOf(ground)); // the trip line is the loot section's load line when it names one; the loot's own line, for the full-pack trigger's words
        _tripEveryCycles = ground.Loot?.TripEveryBuffCycles ?? 0;
        _minFreeSlots = ground.Loot?.MinFreeSlots ?? 0;
        _ground = ground;
        _saleTripValue = ground.Loot?.SaleTripValue ?? 0;
        _buyers = [.. ground.LootBuyers];
        _tripSpendPercent = Math.Clamp(ground.Supplies.Purse.TripSpendPercent, 1, 100);
        _sellsScrolls = ground.Scriveners.Count > 0; // the learn trigger only where the home town has scriveners; its rung is the plan's (ScrivenerLearnPlan.RungOf) at each read
    }

    /// <summary>The ladder of the session's role, or null where the home town has no scriveners. Whether a rung names the ground is read once a ladder: a character no ladder builds gets no rung on any other ground. Allocation-free while the role stands.</summary>
    private Ladder? LadderOf(GameState state)
    {
        if (_sellsScrolls && LadderLoader.For(state.Policy.Role) is var ladder && !ReferenceEquals(ladder, _ladder))
        {
            (_ladder, _rungNamesGround) = (ladder, NamesGround(ladder, _ground.Key));
        }

        return _ladder;
    }

    private static bool NamesGround(Ladder ladder, string ground) => ladder.Rungs.Any(r => ScrivenerLearnPlan.RungOf(ladder, ground, r.Band.From) is not null);

    private bool _revitalizeWanted;

    /// <summary>
    /// The vitals keeper found no Revitalize Self in her book where nothing else fills her stamina and she may not rest for it (<c>VitalsKeeper.RevitalizeMissing</c>): the learn pick then calls a trip for that one scroll alone, whatever the batch rule.
    /// </summary>
    public void NoteRevitalizeWanted() => _revitalizeWanted = true;

    /// <summary>
    /// M6 item 1 c (D41): the first line of the spell plan whose next level is due (<see cref="LearnNeedKind.Due"/>: the book lacks it, it is readable, the home town sells it), not refused this session (<see cref="SaleDesk.Memory"/>), or null.
    /// Recomputed only when the spellbook, the level, the enchantments or the magic skills and attributes changed, so a per-frame call allocates nothing while they stand. M6 item 1 d: a spell held after a learn trip that bought nothing
    /// (<see cref="LearnHolds"/>: a short purse, a refused buy) is not due until the coin covers its scroll or the level rises. M6 7 X: a recovery line is bought on a trip that happens and never calls one, and a protective scroll the ground's
    /// trip budget (<see cref="GroundPurse.TripSpendPercent"/>) cannot pay calls no trip (the rule of M6 7 V: a trip the purse cannot pay is no trip).
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public LearnNeed? LearnDue(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (LadderOf(state) is not { } ladder || !state.Self.Spellbook.IsKnown || !state.Self.Qualities.IsKnown || (!_rungNamesGround && !state.Policy.PlaysLadder))
        {
            return null;
        }

        var q = state.Self.Qualities;
        var book = state.Self.Spellbook.Spells;
        var memory = SaleDesk.For(state).Memory;
        var refused = memory.LearnRefused;
        var botCovers = BuffBotCover.For(state).Covering; // M6 item 14 S3: the lines the buff bot casts (the run's profile) are never due while its stop applies to the run
        var coin = LearnPay(state); // M6 16 E5a2: what a scrivener's counter can pay with (the coin and the note faces): a hold is released by a note's face too
        var key = HashCode.Combine(HashCode.Combine(q.Level, q.ActiveEnchantments.IsDefault ? 0 : q.ActiveEnchantments.Length, SkillKey(q), book.Count, _learnHolds.Key(coin, q.Level), coin, _noteFaces, CoverKey(botCovers)), OrderLines.Count, _revitalizeWanted, _fociHeld.Count, memory.FociRefused.Count);
        if (ReferenceEquals(book, _learnBook) && key == _learnKey)
        {
            return _learnDue is { Spell: { } s } due && !refused.ContainsKey(s.SpellId) && !Held(s.SpellId, coin, q.Level) ? due : null;
        }

        (_learnBook, _learnKey, _learnDue) = (book, key, null);
        _learnCoinShort = false;
        _learnQueue.Clear();
        _learnFloor.Clear();
        if (ScrivenerLearnPlan.RungOf(ladder, _ground.Key, state) is { } rung)
        {
            // M6 7 AT (live, 2026-11-06: five trips in 25 minutes, one scroll each): a learn trip goes when the purse pays the next two scrolls due (the first the trip would buy and the one after it in the plan's order; the one alone when it is the last) or holds the ground's learn_trip_coin, not for each scroll.
            var casters = CasterGain.Of(state, rung.Element is { } element && SelfEquipJudge.ElementBits.TryGetValue(element, out var bits) ? bits : 0); // M6 14 (m6-caster): the caster auras pay only on a caster she holds
            foreach (var need in ladder.WithPlanCastChance(state.OwnerFigures.PlanCastChance).LearnNeeds(_ground, rung, q, state.Self.Spellbook, ScrivenerCatalog.Default, botCovers, OrderLines, casters, role: state.Policy.Role))
            {
                if (need is { Kind: LearnNeedKind.Due, Spell: { } spell } && !refused.ContainsKey(spell.SpellId))
                {
                    _learnQueue.Add(need);
                    _learnFloor.Add(need is { Gate: not null, GateSpell: { } gateSpell } && !refused.ContainsKey(gateSpell.SpellId)
                        ? need with { Target = gateSpell.Level, Spell = gateSpell, Why = need.Why + ScrivenerLearnPlan.GateNote(need) + "; the gate's level: the whole purse pays it and not the plan's (m6-gate-learn-floor)" }
                        : null); // M6 sprint (m6-gate-learn-floor): made here, so the pick below allocates nothing
                }
            }

            _fociReserve = FociReserveOf(state, memory.FociRefused);
            _learnDue = PickLearn(state, 0, out _learnCoinShort);
        }

        return _learnDue;
    }

    private long _fociReserve; // the price of the focus the plan names now: the gate's scrolls are paid after it (PickGate), read at the last learn plan

    /// <summary>
    /// The price of the focus the climber still needs (<see cref="FociPlan.Next"/>: a school she casts and trains, its focus not held, sold at home), or 0: the focus is bought before the gate's scrolls, so a gate trip counts it with them
    /// (owner ruling of 2026-12-10, in docs/autopilot-rules.md under foci first).
    /// </summary>
    private long FociReserveOf(GameState state, IReadOnlySet<uint> fociRefused) =>
        !_sellsScrolls || !state.Policy.StarterFoci
            ? 0
            : FociPlan.Next(_ground, ScrivenerCatalog.Default, state.Self.Qualities, w => _fociHeld.Contains(w) ? 1 : 0, fociRefused, out _, state.Policy.Role)?.Price ?? 0;

    /// <summary>Use the same session's focus and spell refusals for both shopping and the quest quote.</summary>
    private static SaleMemory ShopHistory(GameState state) => SaleDesk.For(state).Memory;

    /// <summary>
    /// The coin the way in to the rung whose band holds <paramref name="beforeLevel"/> still asks (<see cref="GateCashRead"/>): the focus the plan names first and the gate's scrolls she lacks, against the purse and the payout of the loot
    /// she carries. Read from the ladder and the catalog directly, never from the learn queue: the queue holds a gate's scrolls only once her level reaches the gate's rung (<see cref="ScrivenerLearnPlan.GateWant"/>), which is what
    /// this read is for. Null with <paramref name="why"/> when the ground has no scrivener, the state is unread, or a price is missing.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="beforeLevel">The level whose rung is asked.</param>
    /// <param name="want">What the settings file asks: <c>gate</c>, or a sum of pyreals, which is read against the purse and the payout alone.</param>
    /// <param name="why">Why there is no read, or empty.</param>
    /// <param name="spells">The same component and scarab formulas used by the town visit.</param>
    /// <param name="early">A harder destination the next pass could open.</param>
    public GateCashRead? NextGateCash(GameState state, int beforeLevel, QuestCashWant want, out string why, IReadOnlyDictionary<uint, SpellInfo>? spells = null, HuntingGround? early = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        _ = Check(state); // refresh pack counts, notes and held foci before pricing the trip
        if (want.Pyreals is { } sum)
        {
            why = string.Empty;
            return GateCashRead.Fixed(sum, PurseOf(state), CarriedSalePayout(state));
        }

        if (LadderOf(state) is not { } ladder || !state.Self.Spellbook.IsKnown || !state.Self.Qualities.IsKnown)
        {
            why = $"TODO(quest-hold-cash-state): {_ground.Key} has no scrivener ladder, or her book or qualities are unread";
            return null;
        }

        var memory = ShopHistory(state);
        var refused = memory.FociRefused;
        var focus = state.Policy.StarterFoci
            ? FociPlan.Next(_ground, ScrivenerCatalog.Default, state.Self.Qualities, w => _fociHeld.Contains(w) ? 1 : 0, refused, out _, state.Policy.Role)
            : null;
        var rung = ladder.Rungs.FirstOrDefault(r => r.Band.Holds(beforeLevel));
        if (rung?.GroundKey is not { } key || GroundCatalog.TryGet(key) is not { } destination)
        {
            why = $"no destination for the gate at level {beforeLevel}";
            return null;
        }

        var stock = TripDesk.For(state).Reading(destination);
        if (stock.Check(state).Kind == LogisticsKind.Unread)
        {
            why = "the destination stock cannot be counted yet";
            return null;
        }

        var scarabs = ScarabStock.Of(state, spells);
        var buys = ResupplyPlanner.BuyList(destination, stock, -1, null, scarabs).ToList();
        if (early is not null && early.Key != destination.Key && early.Home.Town == destination.Home.Town)
        {
            var extra = TripDesk.For(state).Reading(early);
            if (extra.Check(state).Kind != LogisticsKind.Unread)
            {
                foreach (var buy in ResupplyPlanner.BuyList(early, extra, -1, null, scarabs))
                {
                    ResupplyPlanner.Include(buys, buy);
                }
            }
        }
        var catalog = ScrivenerCatalog.Default;
        // The learn plan already includes travel spells. Adding every travel
        // scroll again charges for lines below the purchase chance.
        var planned = EverySpellKeep.PlanNeeds(state, destination, rung, OrderLines)
            .Where(n => n.Kind == LearnNeedKind.Due && n.Spell is not null)
            .Select(n => n.GateSpell ?? n.Spell!)
            .Where(s => !memory.LearnRefused.ContainsKey(s.SpellId) && GearInventory.CountOf(state, [], s.ScrollWcid) == 0);
        var gate = GateCashRead.Of(ladder, beforeLevel, catalog, state.Self.Spellbook.Knows, BuffBotCover.For(state).Covering, destination.PriceOf,
            focus is null ? null : (focus.Focus.Name, focus.Price), PurseOf(state), CarriedSalePayout(state), out why, planned);
        return gate is { } read ? read with { Supplies = ResupplyPlanner.Price(buys) } : null;
    }

    /// <summary>True when her load is over the trip's burden line (<see cref="BurdenTripPercent"/> of the capacity): she cannot carry more loot. False when the capacity is unread.</summary>
    /// <param name="state">The session's read model.</param>
    public bool PackAtBurdenLine(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var load = LootContext.Of(state);
        return load.Capacity > 0 && (long)load.Burden * 100 > (long)load.Capacity * _burdenTripPercent;
    }

    /// <summary>
    /// The scroll a learn trip would be called for at the purse she holds with <paramref name="extra"/> pyreals more (0: now; the sale's payout: after a sale), over the due scrolls of the last plan (<see cref="LearnDue"/>): the first not held
    /// (<see cref="LearnHolds"/>) that may call a trip, when the purse pays its batch (<see cref="LearnBatchPays"/>); else null, and <paramref name="coinShort"/> says a wanted scroll waits for coin. With <paramref name="extra"/> no hold is released
    /// (<see cref="LearnHolds.Standing"/>). Allocation-free.
    /// </summary>
    private LearnNeed? PickLearn(GameState state, long extra, out bool coinShort)
    {
        coinShort = false;
        var q = state.Self.Qualities;
        var purse = PurseOf(state) + extra;
        var coin = LearnPay(state); // M6 16 E5a2: a hold and the batch below read one purse: what a scrivener's counter can pay with
        if (PickGate(q, purse, coin, extra) is { } gate)
        {
            return gate; // M6 sprint (m6-gate-learn-floor): the gates' scrolls first, from the whole purse
        }

        var wanted = _revitalizeWanted;
        for (var i = 0; i < _learnQueue.Count; i++)
        {
            var need = _learnQueue[i];
            var spell = need.Spell!;
            if (wanted && need.Line.Kind == ScrivenerLineKind.Revitalize && _ground.PriceOf(spell.ScrollWcid) is { } own && own <= purse && !(extra == 0 ? Held(spell.SpellId, coin, q.Level) : _learnHolds.Standing(spell.SpellId, coin + extra, q.Level)))
            {
                return need; // the keeper found her stamina without its means (RestPolicy): this scroll alone, whatever the batch rule
            }

            var held = extra == 0 ? Held(spell.SpellId, coin, q.Level) : _learnHolds.Standing(spell.SpellId, coin + extra, q.Level);
            if (held || !CallsATrip(need.Line.Kind, spell, purse))
            {
                coinShort = true; // wanted, and the coin cannot pay it (a sale trip may)
                continue;
            }

            if (LearnBatchPays(_learnQueue, i, purse))
            {
                return need;
            }

            coinShort = true; // M6 7 AT: the batch waits for its coin
            return null;
        }

        return null;
    }

    /// <summary>
    /// M6 sprint (<c>m6-gate-learn-floor</c>, docs/session.md section 194): the gates' due scrolls (<see cref="LearnNeed.Gate"/>), asked before the plan's order and paid from the whole purse, as the first scrolls are: a gate opens only
    /// with every scroll it wants, so the batch is all of them. At the plan's levels when the whole purse (or the learn line) pays them; else at the gates' own levels where the plan's is higher (<see cref="LearnNeed.GateSpell"/>) when
    /// it pays those; else null, and the plan's own order decides as before. A need held (<see cref="LearnHolds"/>) is passed over. Allocation-free.
    /// </summary>
    private LearnNeed? PickGate(PlayerQualities q, long purse, int coin, long extra)
    {
        long plan = 0;
        long floor = 0;
        var first = -1;
        for (var i = 0; i < _learnQueue.Count; i++)
        {
            var need = _learnQueue[i];
            if (need.Gate is null || need.Spell is not { } spell)
            {
                continue;
            }

            var held = extra == 0 ? Held(spell.SpellId, coin, q.Level) : _learnHolds.Standing(spell.SpellId, coin + extra, q.Level);
            if (held)
            {
                continue;
            }

            var price = _ground.PriceOf(spell.ScrollWcid) ?? 0;
            plan += price;
            floor += _learnFloor[i] is { Spell: { } gateSpell } ? _ground.PriceOf(gateSpell.ScrollWcid) ?? 0 : price;
            first = first < 0 ? i : first;
        }

        if (first < 0)
        {
            return null;
        }

        purse -= _fociReserve; // the focus is paid before the gate's scrolls (the owner, 2026-12-10): the gate's trip needs the focus's price and the scrolls'
        if (purse >= _ground.Supplies.Purse.LearnTripCoin || plan <= purse)
        {
            return _learnQueue[first];
        }

        return floor <= purse ? _learnFloor[first] ?? _learnQueue[first] : null;
    }

    /// <summary>
    /// The trip for the scrolls of <paramref name="gate"/>'s gate (<c>--autopilot-gate-first</c>, <see cref="Autopilot.GateFirstRule"/>): the learn trip when the whole purse pays them now (<see cref="LearnDue"/>); else the sale trip when the
    /// purse with the payout of the loot she carries (<see cref="CarriedSalePayout"/>, the sale rule's own estimate) pays them, the trip selling first and then buying; else null. No sale line is read: she is at home between stations.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="gate">The rung whose gate wants the scrolls.</param>
    public LogisticsVerdict? GateScrollTrip(GameState state, string gate)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (LearnDue(state) is { Gate: { } due } learn && string.Equals(due, gate, StringComparison.Ordinal))
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Learn, null, 0, 0, 0, 0) { Learn = learn };
        }

        var payout = CarriedSalePayout(state);
        if (payout > 0 && _learnQueue.Count > 0 && PickGate(state.Self.Qualities, PurseOf(state) + payout, LearnPay(state), payout) is { Gate: { } after } && string.Equals(after, gate, StringComparison.Ordinal))
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Sale, null, (int)Math.Min(CarriedSaleValue(state), int.MaxValue), _saleTripValue, 0, 0) { SalePayout = payout };
        }

        return null;
    }

    /// <summary>
    /// M6 14 T (no silent choices): the scrolls the plan wants and no trip is called for, in words: how many, the first by name with its price, and what releases it. Null when a learn trip is due or nothing is wanted. Allocates: the caller asks
    /// when <see cref="LearnWaitKey"/> changes, not per frame.
    /// </summary>
    /// <param name="state">The session's read model, read by the last <see cref="Check"/>.</param>
    public string? LearnWaitNote(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_learnDue is not null || _learnQueue.Count == 0 || _learnQueue[0].Spell is not { } first)
        {
            return null;
        }

        long total = 0;
        long gates = 0;
        foreach (var need in _learnQueue)
        {
            var price = need.Spell is { } s && _ground.PriceOf(s.ScrollWcid) is { } p ? p : 0;
            total += price;
            gates += need.Gate is not null ? price : 0;
        }

        if (_learnQueue.FirstOrDefault(n => n.Gate is not null)?.Gate is { } gate)
        {
            // M6 sprint (m6-gate-learn-floor): the gates' scrolls come first and are paid from the whole purse
            return string.Create(CultureInfo.InvariantCulture, $"learn held back: the {gate} gate's scroll(s) are asked first ({gates} pyreals at the plan's levels) and the whole purse {PurseOf(state)} pays neither them nor the gate's own levels, nor holds the learn line {_ground.Supplies.Purse.LearnTripCoin}: no trip is called; {_learnQueue.Count} scroll(s) are wanted in all ({total} pyreals); they are bought on the next visit the coin pays, or when a sale's payout does (m6-gate-learn-floor)");
        }

        return string.Create(CultureInfo.InvariantCulture, $"learn held back: {_learnQueue.Count} scroll(s) are wanted ({total} pyreals; the first {first.Name}, {_ground.PriceOf(first.ScrollWcid) ?? 0}) and the purse {PurseOf(state)} does not pay the next {LearnBatch} inside the trip's share ({_tripSpendPercent}%), nor holds the learn line {_ground.Supplies.Purse.LearnTripCoin}: no trip is called for them; they are bought on the next visit the coin pays, or when a sale's payout does");
    }

    /// <summary>M6 14 T: a number that changes when <see cref="LearnWaitNote"/>'s subject does (the scrolls waiting, the first of them). Allocation-free.</summary>
    public int LearnWaitKey => _learnDue is not null || _learnQueue.Count == 0 ? 0 : HashCode.Combine(_learnQueue.Count, _learnQueue[0].Spell?.SpellId ?? 0);

    /// <summary>The last foci decision in words (the plan's conditions, the purse or the burden that held it back): a log line for the caller, empty before the first check.</summary>
    public string FociNote => _fociNote;

    /// <summary>
    /// M6 7 AU: the focus a trip buys now (<see cref="FociPlan.Next"/>), or null: the plan names none, the purse (coin and note faces, <see cref="PurseOf"/>) does not pay its price, or its burden would put the load over the line
    /// (<see cref="GroundPurse"/> aside, the burden line the counters read). A short purse is no trip (the rule of M6 7 V): the school's spells wait and no full-formula component is bought (owner ruling of 2026-12-10), named in <see cref="FociNote"/>.
    /// Recomputed only when what it reads changed.
    /// </summary>
    /// <param name="state">The session's read model, read by the last <see cref="Check"/>.</param>
    public FocusNeed? FociDue(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_sellsScrolls || !state.Self.Spellbook.IsKnown || !state.Self.Qualities.IsKnown || !state.Policy.StarterFoci) // the climber's plan, over the foci the pack holds (_fociHeld): a lost starter focus is bought back first; BSD Mage keeps its kit's foci
        {
            return null;
        }

        var q = state.Self.Qualities;
        var load = LootContext.Of(state);
        var fociRefused = ShopHistory(state).FociRefused;
        var key = HashCode.Combine(q.Level, state.Self.Spellbook.Spells.Count, _fociHeld.Count, PurseOf(state), fociRefused.Count, load.Burden, SkillKey(q));
        if (key == _fociKey)
        {
            return _fociDue;
        }

        _fociKey = key;
        _fociDue = null;
        var need = FociPlan.Next(_ground, ScrivenerCatalog.Default, q, w => _fociHeld.Contains(w) ? 1 : 0, fociRefused, out var why, state.Policy.Role);
        if (need is null)
        {
            _fociNote = "foci: not due: " + why;
            return null;
        }

        var purse = PurseOf(state);
        if (purse < need.Price)
        {
            _fociNote = string.Create(CultureInfo.InvariantCulture, $"foci: {need.Focus.Name} waits: the purse {purse} (coin and note faces) does not pay {need.Price}: the {need.Focus.School} spells wait, no full-formula component is bought (owner ruling of 2026-12-10)");
            return null;
        }

        if (load.Capacity > 0 && (long)(load.Burden + need.Focus.Burden) * 100 > (long)load.Capacity * _burdenTripPercent)
        {
            _fociNote = string.Create(CultureInfo.InvariantCulture, $"foci: {need.Focus.Name} waits: the load {load.Burden} and the focus' {need.Focus.Burden} are over the line {_burdenTripPercent}% of the capacity {load.Capacity}: the {need.Focus.School} spells wait, no full-formula component is bought");
            return null;
        }

        _fociNote = "foci: due: " + need.Why;
        _fociDue = need;
        return need;
    }

    /// <summary>
    /// M6 7 X: whether a due line may call a trip. A bolt or a debuff does (a short purse is the hold's, M6 1 d); a protective line, a regeneration line (M6 7 AN, the owner: they are bought, no longer only on a trip that happens), a sustain line, M6 14's attack line (Harm Other), and M6 7 AD's dance line (with M6 14's Revitalize Self), only while the ground's trip budget pays its scroll at the purse now, so a rung with a poor
    /// purse is not walked home and back once a level for a scroll the trip would not buy (no budget: yes; no price listed: yes, the buy's own check stands).
    /// </summary>
    private bool CallsATrip(ScrivenerLineKind kind, ScrivenerSpell spell, long purse)
    {
        var percent = _ground.Supplies.Purse.TripSpendPercent;
        if (percent < 100 && _ladder is not null && IsFirstScroll(spell))
        {
            return _ground.PriceOf(spell.ScrollWcid) is not { } first || purse >= first; // M6 7 AK: the first scrolls are paid from the whole purse
        }

        return !(ScrivenerLearnPlan.IsBuffLine(kind) || kind is ScrivenerLineKind.Dance or ScrivenerLineKind.Revitalize or ScrivenerLineKind.Sustain or ScrivenerLineKind.Attack) || percent >= 100 || _ground.PriceOf(spell.ScrollWcid) is not { } price || purse * percent / 100 >= price;
    }

    private bool IsFirstScroll(ScrivenerSpell spell)
    {
        var firsts = _ladder!.FirstScrolls;
        for (var i = 0; i < firsts.Count; i++)
        {
            if (firsts[i].Line == spell.Line && firsts[i].Level == spell.Level)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// M6 7 AT: whether the purse pays a learn trip's batch: the first due scroll the trip would buy and the one after it in the plan's order (<paramref name="queue"/> from <paramref name="first"/>, <see cref="LearnBatch"/> at most) inside the ground's trip budget, or the coin line (<see cref="GroundPurse.LearnTripCoin"/>) reached. A scroll
    /// with no price listed counts as free (the buy's own check stands, as <see cref="CallsATrip"/>).
    /// </summary>
    private bool LearnBatchPays(List<LearnNeed> queue, int first, long purse)
    {
        if (purse >= _ground.Supplies.Purse.LearnTripCoin)
        {
            return true;
        }


        var percent = _ground.Supplies.Purse.TripSpendPercent;
        var budget = percent >= 100 ? purse : purse * percent / 100;
        long cost = 0;
        for (var i = first; i < queue.Count && i < first + LearnBatch; i++)
        {
            cost += queue[i].Spell is { } spell && _ground.PriceOf(spell.ScrollWcid) is { } price ? price : 0;
        }

        return cost <= budget;
    }

    /// <summary>
    /// M6 16 E5d: true for the session's reading twin (<see cref="Quartermaster.TripDesk.Reading"/>: the panel's, the audit's and the fight's floor read): a learn hold is asked and never released by it (<see cref="LearnHolds.Standing"/>),
    /// so a read moves nothing a decision reads. False for the counters that decide.
    /// </summary>
    public bool ReadOnly { get; init; }

    /// <summary>A learn hold on <paramref name="spellId"/>: released when outgrown by the counters that decide, only asked by the reading twin. Allocation-free.</summary>
    private bool Held(uint spellId, int coin, int level) => ReadOnly ? _learnHolds.Standing(spellId, coin, level) : _learnHolds.Holds(spellId, coin, level);

    /// <summary>M6 7 AT: how many due scrolls a learn trip waits to pay for (the next two).</summary>
    public const int LearnBatch = 2;

    /// <summary>M6 7 X: holds the learn trigger of <paramref name="spellId"/> after a trip whose budget could not pay its scroll (<see cref="LearnHolds.Hold"/>); true when the hold is new.</summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="coin">The coin that releases the hold.</param>
    /// <param name="level">The character's level at the trip.</param>
    public bool HoldLearn(uint spellId, int coin, int level) => _learnHolds.Hold(spellId, coin, level);

    /// <summary>Lets go of the hold <see cref="HoldLearn"/> set: the scroll was bought at a later stop of the visit.</summary>
    /// <param name="spellId">The spell.</param>
    public void ReleaseLearn(uint spellId) => _learnHolds.Release(spellId);

    private static readonly uint[] MagicSkills = [MageTemplate.WarMagic, MageTemplate.LifeMagic, MageTemplate.CreatureEnchantment, MageTemplate.ItemEnchantment, MageTemplate.ManaConversion]; // M6 14: the dance's round (ScrivenerLearnPlan.RevitalizeTarget) and the press's level read Mana Conversion

    /// <summary>The bot's cover as one number for a plan's key (M6 item 14): 0 with none, else the covering profile's identity, so a plan made under one profile is not kept under another; allocates nothing.</summary>
    private static int CoverKey(BuffBotProfile? covering) => covering is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(covering);

    /// <summary>The magic skills and the two magic attributes as one number (the plan's inputs besides the book and the level); allocates nothing.</summary>
    private static int SkillKey(PlayerQualities q)
    {
        var key = 0;
        foreach (var id in MagicSkills)
        {
            key = HashCode.Combine(key, q.TryGetSkill(id, out var skill) ? skill.GetHashCode() : 0);
        }

        // M6 14 T: the dance line's level reads the stamina's standing maximum: the Endurance and the vital's own ranks are the plan's inputs too (never the stamina she holds)
        return HashCode.Combine(key, q.TryGetAttribute(MageTemplate.Focus, out var focus) ? focus.GetHashCode() : 0, q.TryGetAttribute(MageTemplate.Self, out var self) ? self.GetHashCode() : 0,
            q.TryGetAttribute(MageTemplate.Endurance, out var endurance) ? endurance.GetHashCode() : 0, q.TryGetVital(MageTemplate.MaxStamina, out var stamina) ? HashCode.Combine(stamina.Start, stamina.Ranks) : 0);
    }

    /// <summary>M5 7 F29: a trip every this many buff cycles (the profile's <c>loot.trip_every_buff_cycles</c>); 0 is off.</summary>
    public int TripEveryBuffCycles => _tripEveryCycles;

    /// <summary>M5 7 F29: the free-slot floor under which a trip is due (the profile's <c>loot.min_free_slots</c>); 0 is off.</summary>
    public int MinFreeSlots => _minFreeSlots;

    /// <summary>M5 7 F29: the buff cycles counted when the last trip ended (the schedule counts from here).</summary>
    public int CyclesAtTrip => _cyclesAtTrip;

    /// <summary>M5 7 F29: notes that a trip ended with <paramref name="buffCycles"/> buff cycles counted, so the schedule counts the next ones from there.</summary>
    /// <param name="buffCycles">The buff cycles counted so far.</param>
    public void MarkTrip(int buffCycles) => _cyclesAtTrip = buffCycles;

    /// <summary>
    /// The main pack's free slots the last <see cref="Check"/> that reached the loads read (-1 before one did). Stale after a check that returned before them: one that called a stock trip, or found the pack unread.
    /// </summary>
    public int FreeSlots { get; private set; } = -1;

    /// <summary>True when the ground has stock lines to judge; false for the empty section (every check is <see cref="LogisticsKind.None"/>).</summary>
    public bool Active => _lines.Length > 0;

    /// <summary>The number of stock lines.</summary>
    public int LineCount => _lines.Length;

    /// <summary>The supplies' burden line, in percent of the capacity.</summary>
    public int BurdenTripPercent => _burdenTripPercent;

    /// <summary>The lower of the normal loot limit and the trip threshold, in percent of capacity.</summary>
    internal int CarryLimitPercent => Math.Min(_lootLoadLinePercent, _burdenTripPercent);

    /// <summary>
    /// M6 14 pit-hold (live 2026-11-13, the Tusker Abode: from 14:05 UTC her burden stood at 99% of 17,250 and from 14:53 her main pack was full, and no trip was called): what a full pack calls on this ground, for the audit's
    /// <c>load</c> line, said as it is. The slot line fires under <see cref="MinFreeSlots"/> free slots (the profile's <c>loot.min_free_slots</c>; 0, absent, is no line); the burden line fires strictly over
    /// <see cref="BurdenTripPercent"/>, which the loot alone can pass only when it is under the loot's own line <paramref name="lootLoadLinePercent"/> (the loot keeps the burden at or under that line).
    /// <para>M6 14 pack room (<c>m6-pack-room</c>, the owner's direction of 2026-11-14, which <b>amends</b> the decision <c>m6-full-pack-no-trip</c>: a full pack called no trip where neither line could fire; live 2026-11-14 in the Tusker
    /// Barracks the loot left 473 items worth about 2.9 M over its line in two hours, and her supplies were not sized to her capacity): on every ground the full-pack line (<see cref="LogisticsCause.FullPack"/>) calls a trip once the
    /// loot leaves an item over its load line since the last visit, held by the autopilot's minimum fight stint after a trip (<c>TripStint</c>) and by the trip loop guard after two trips that sold and bought nothing; the visit's burden
    /// budget (<see cref="PackBudgetRule"/>) sizes the supplies so the loot has room.</para>
    /// </summary>
    /// <param name="lootLoadLinePercent">The load line the fight's loot keeps under (<see cref="MageLootThresholds.LoadLineOf"/>; 0: no limit).</param>
    public string FullPackRule(int lootLoadLinePercent)
    {
        var c = CultureInfo.InvariantCulture;
        var slotLine = _minFreeSlots > 0 ? string.Create(c, $"the slot line calls a trip under {_minFreeSlots} free slot(s)") : "no slot line (the profile names no loot.min_free_slots)";
        var burdenFires = lootLoadLinePercent == 0 || _burdenTripPercent < lootLoadLinePercent;
        var burdenLine = burdenFires
            ? string.Create(c, $"the burden line calls a trip over {_burdenTripPercent}%")
            : string.Create(c, $"the burden line {_burdenTripPercent}% is at or over the loot's line {lootLoadLinePercent}%, so the loot never passes it");
        var fullLine = lootLoadLinePercent == 0
            ? "the loot has no load line, so it leaves nothing for the load"
            : string.Create(c, $"the full-pack line calls a trip once the loot leaves a great-cantrip piece or a quest's want over its line {lootLoadLinePercent}% (m6-pack-room, amends m6-full-pack-no-trip; the minimum fight stint holds it after a trip)");
        return $"none: {slotLine}; {burdenLine}; {fullLine}";
    }

    /// <summary>The stock line <paramref name="index"/> (the profile's order).</summary>
    /// <param name="index">The line's index.</param>
    public StockLine LineAt(int index) => _lines[index];

    /// <summary>M6 sprint (<c>m6-spare-burn</c>): the profile's own stock line <paramref name="index"/>, before the counters raised it (a spare's one burn, the passes' needs).</summary>
    /// <param name="index">The line's index.</param>
    public StockLine ProfileLineAt(int index) => _profile[index];

    /// <summary>M6 sprint (<c>m6-spare-burn</c>): true when the stock line <paramref name="index"/> is a spare (<see cref="IsSpare"/>), so its keep over the profile's is a margin against one burn, not a need.</summary>
    /// <param name="index">The line's index.</param>
    public bool IsSpareAt(int index) => _spare[index];

    /// <summary>True when the stock line <paramref name="index"/> is carried (no trip, only its stop).</summary>
    /// <param name="index">The line's index.</param>
    public bool IsCarried(int index) => _carried[index];

    /// <summary>M5 7 P7s (D148): true when the stock line <paramref name="index"/> is floor-only (carried, needed by the war options alone): under its <c>stop_under</c> it drops those spells, not the run.</summary>
    /// <param name="index">The line's index.</param>
    public bool IsFloorOnly(int index) => _floorOnly[index];

    /// <summary>
    /// M6 16 E5d: states the floor-only lines again, in place (the session's one set of counters is every site's: <see cref="Quartermaster.TripDesk"/>); a wcid that is not a carried line is ignored, as at construction. The
    /// floors read (<see cref="AtFloor"/>) follow at the next counted <see cref="Check"/>.
    /// </summary>
    /// <param name="floorOnly">The weenie class ids of the floor-only lines.</param>
    public void RestateFloorOnly(IReadOnlyCollection<uint> floorOnly)
    {
        ArgumentNullException.ThrowIfNull(floorOnly);
        for (var i = 0; i < _lines.Length; i++)
        {
            _floorOnly[i] = _carried[i] && floorOnly.Contains(_lines[i].Wcid);
        }
    }

    /// <summary>
    /// M5 7 P7s (D148): true when the floor-only line <paramref name="index"/> was under its <c>stop_under</c> in the last <see cref="Check"/> that counted the pack (an unread check keeps the last answer): the spells that need it are not
    /// cast, and what is held stays as the reserve.
    /// </summary>
    /// <param name="index">The line's index.</param>
    public bool AtFloor(int index) => _atFloor[index];

    /// <summary>
    /// M6 14 pack rules (components): true when the stock line <paramref name="index"/> is the account formula's alone (<see cref="FociComponents.IsAccountOnly"/>: a coloured taper, herb, powder, potion or talisman): such a line has no
    /// stop, no trip and no buy, whichever foci she holds (docs/autopilot-rules.md, "Components: Prismatic Tapers and scarabs only"), and the sale sells what is held.
    /// </summary>
    /// <param name="index">The line's index.</param>
    /// <remarks>
    /// M6 14 (the owner, 2026-11-14): also every drink's line while the stamina dance covers her mana. M6 sprint (<c>m6-drinks-ditched</c>, docs/session.md section 143): read live at each counted check
    /// (<see cref="DrinksDitched"/>, the rule's own read), never from the resupply's memory, which a new session holds empty until a resupply runs (run 8, 2026-11-20 18:34:30 UTC: the start audit called a trip for
    /// <c>Mana Potion 0&lt;2</c> with the dance covering her).
    /// </remarks>
    public bool IsSuspended(int index) => IsSuspendedLine(_lines[index].Wcid, _drinksOff, _potionsOut, _role, _level) && !IsForOwnBuffs(index);

    /// <summary>True for a component the role burns for its own buffs alone, by the stated plan (<see cref="BurnPlan"/>): bought at a visit made for another reason, to the plan's count.</summary>
    private bool IsForOwnBuffs(int index) => IsNotCast(_lines[index].Wcid, _role, _level) && _needs.KeepOf(_lines[index].Wcid) > 0;

    /// <summary>True for the Mana Potion's line over the rule's level (<c>potions_max_level</c>), as read at the last counted <see cref="Check"/>: the rule carries none.</summary>
    /// <param name="index">The line's index.</param>
    public bool IsPotionOut(int index) => _potionsOut && _lines[index].Wcid == Vitals.ManaPotionRule.Wcid;

    /// <summary>True for a drink's line while drinks are ditched, but the Mana Potion's: its line follows the Mana Potion rule alone (<see cref="IsSuspendedLine"/>).</summary>
    /// <param name="wcid">The line's weenie.</param>
    /// <param name="ditch">The stamina dance covers her mana.</param>
    public static bool IsDitchedDrink(uint wcid, bool ditch) => ditch && PackBudgetRule.DrinkBurdens.ContainsKey(wcid) && wcid != Vitals.ManaPotionRule.Wcid;

    /// <summary>True for a component's line (a scarab, the Prismatic Taper) of a role that casts nothing in the field (<see cref="CharacterRole.CastsInTheField"/>). From the fee's level the buff bot is paid in Platinum Scarabs, so their line stands.</summary>
    /// <param name="wcid">The line's weenie.</param>
    /// <param name="role">The character's role.</param>
    /// <param name="level">The character's level.</param>
    public static bool IsNotCast(uint wcid, CharacterRole role, int level)
    {
        ArgumentNullException.ThrowIfNull(role);
        return !role.CastsInTheField && FociComponents.IsFociSlot(wcid) && (wcid != BuffBotWire.FeeWcid || level < BuffBotWire.FeeLevel);
    }

    /// <summary>The line a trip, a stop and a buy leave alone: the account formula's alone (<see cref="FociComponents.IsAccountOnly"/>), a ditched drink (<see cref="IsDitchedDrink"/>), the Mana Potion's while the rule carries none, or one nothing is cast with (<see cref="IsNotCast"/>).</summary>
    /// <param name="wcid">The line's weenie.</param>
    /// <param name="ditch">The stamina dance covers her mana.</param>
    /// <param name="potionsOut">The Mana Potion rule carries none now (<see cref="Vitals.ManaPotionRule.Carries(GameState)"/> is false).</param>
    /// <param name="role">The character's role.</param>
    /// <param name="level">The character's level.</param>
    public static bool IsSuspendedLine(uint wcid, bool ditch, bool potionsOut, CharacterRole role, int level) =>
        FociComponents.IsAccountOnly(wcid) || IsDitchedDrink(wcid, ditch) || (potionsOut && wcid == Vitals.ManaPotionRule.Wcid) || IsNotCast(wcid, role, level);

    /// <summary>The trip line of the stock line <paramref name="index"/> as the counters judge it: the line's own; the Prismatic Taper line's is its keep while <see cref="FillsTapers"/>. Every reader of a line's short reads it here.</summary>
    /// <param name="index">The line's index.</param>
    public int TripUnderOf(int index) => index == _taperIndex && _fillTapers ? _lines[index].Keep : _lines[index].TripUnder;

    /// <summary>The count a buy list lifts the line to first: its stop line.</summary>
    /// <param name="index">The line's index.</param>
    public int BuyStopTargetOf(int index) => _lines[index].StopUnder;

    /// <summary>The stop line of the stock line <paramref name="index"/> as the counters judge it.</summary>
    /// <param name="index">The line's index.</param>
    public int StopUnderOf(int index) => _lines[index].StopUnder;

    private bool _potionsOut;

    /// <summary>A stock line's keep as the counters hold it: the Mana Potion's is the rule's count (<see cref="Vitals.ManaPotionRule.ToCarry"/>). For the readers that price a ground's lines without counters.</summary>
    /// <param name="line">The profile's line.</param>
    /// <param name="state">The read model.</param>
    public static int StockKeepOf(StockLine line, GameState state) => line.Wcid == Vitals.ManaPotionRule.Wcid ? Vitals.ManaPotionRule.ToCarry(state) : line.Keep;
    private readonly IReadOnlyList<StockLine> _groundStock;

    /// <summary>The Mana Potion line's keep, the profile's too, is the rule's count (<c>potions_to_carry</c>): one setting answers how many she carries.</summary>
    private void ApplyPotionLine(GameState state)
    {
        var keep = Vitals.ManaPotionRule.KeepOf(state);
        for (var i = 0; i < _lines.Length; i++)
        {
            if (_lines[i].Wcid == Vitals.ManaPotionRule.Wcid && _lines[i].Keep != keep) // a check allocates nothing: it writes only on a change
            {
                _lines[i] = _lines[i] with { Keep = keep };
            }

            if (_profile[i].Wcid == Vitals.ManaPotionRule.Wcid && _profile[i].Keep != keep)
            {
                _profile[i] = _profile[i] with { Keep = keep };
            }
        }
    }

    private ScarabFigures _scarabFigures = ScarabFigures.Defaults;

    /// <summary>
    /// A scarab line's figures are her settings file's (the owner, 2026-12-17): the stock she needs is its keep, and under <c>scarab_trip_under</c> she is out of it. A ground names the ware alone. Writes only on a change.
    /// </summary>
    private void ApplyScarabLines(GameState state)
    {
        var figures = state.OwnerFigures.Scarabs;
        if (figures == _scarabFigures)
        {
            return;
        }

        _scarabFigures = figures;
        for (var i = 0; i < _lines.Length; i++)
        {
            if (ScarabStock.IsScarab(_profile[i].Wcid))
            {
                _profile[i] = _profile[i] with { Keep = figures.TownStopUnder, TripUnder = figures.TripUnder, StopUnder = figures.TripUnder };
                _lines[i] = _profile[i];
                _keepBeforePlan[i] = 0;
                _needsSeen = int.MinValue; // the buff plan's raise is read again over the new line
            }
        }

        ApplyNeeds();
    }

    /// <summary>After the buff plan restates the lines: a pass short of a scarab raises no trip line, so she goes home for one only under <c>scarab_trip_under</c>. Allocation-free while nothing changed.</summary>
    private void AssertScarabLines()
    {
        var trip = _scarabFigures.TripUnder;
        for (var i = 0; i < _lines.Length; i++)
        {
            var line = _lines[i];
            if ((line.TripUnder != trip || line.StopUnder != trip) && ScarabStock.IsScarab(line.Wcid))
            {
                _lines[i] = line with { TripUnder = trip, StopUnder = trip };
            }
        }
    }

    /// <summary>M6 14: the station's reading that the stamina dance covers her mana, set at once; the next counted <see cref="Check"/> reads the rule again (<see cref="DrinksDitched"/>), on the same live state.</summary>
    /// <param name="off">True to suspend every drink's line.</param>
    public void DrinksOff(bool off) => _drinksOff = off;

    /// <summary>
    /// M6 sprint (<c>m6-drinks-ditched</c>): true when the last counted <see cref="Check"/> read that the stamina dance covers her mana (<see cref="DrinkDitch.Now"/> on her live state, with the session's SpellTable): every drink's line
    /// is then suspended (no stop, no trip, no buy). <see cref="DrinksWhy"/> says the reading with its numbers.
    /// </summary>
    public bool DrinksDitched => _drinksOff;

    /// <summary>The lines under their stop line at the last counted <see cref="Check"/>, in words, or null: no stop follows (docs/autopilot-rules.md, "A missing supply never stops the climb"); the caller warns by name.</summary>
    public string? UnderStop
    {
        get
        {
            if (_underStopDirty)
            {
                _underStopDirty = false;
                _underStop = UnderStopWords();
            }

            return _underStop;
        }
    }

    private int[] _underStopHeld = [];
    private bool _underStopDirty;
    private string? _underStop;

    private string? UnderStopWords()
    {
        string? words = null;
        for (var i = 0; i < _lines.Length; i++)
        {
            if (_underStopHeld[i] >= 0)
            {
                words = (words is null ? string.Empty : words + "; ") + string.Create(CultureInfo.InvariantCulture, $"{_lines[i].Name}: {_underStopHeld[i]} held, under its stop line {StopUnderOf(i)}{(_carried[i] ? " (carried: no home vendor sells it)" : string.Empty)}");
            }
        }

        return words;
    }

    /// <summary>M6 sprint (<c>m6-drinks-ditched</c>): the last reading of the stamina dance in words (<see cref="StaminaDance.Covers"/>'s), either way.</summary>
    public string DrinksWhy => _drinksWhy;

    /// <summary>M6 sprint (<c>m6-drinks-ditched</c>): the whole reads of the dance the counted checks made (one each time an input of it changed; the checks between them reuse the last).</summary>
    public int DrinkReads { get; private set; }

    /// <summary>
    /// M6 sprint (<c>m6-drinks-ditched</c>): the rule's read for a counted check, allocation-free while its inputs stand. The whole read (<see cref="DrinkDitch.Now"/>) runs again when one of them changed: the SpellTable stated, her book,
    /// her level, her Mana Conversion as it stands now, her stamina and mana maxima, the foci held and the count of each stock line up to the most a cast of the dance burns of one component (the formula's slots: the level floor's
    /// whole question, <see cref="LevelFloor.ShortOf"/>). A component no stock line holds is read again at the next change of the others.
    /// </summary>
    private bool DrinksDitchedNow(GameState state)
    {
        if (!_role.CastsInTheField)
        {
            return DrinkDitch.Now(state, null, out _drinksWhy);
        }

        var table = DrinkDitch.TableOf(state, null);
        if (table.Count == 0)
        {
            _drinksWhy = DrinkDitch.NotStated;
            return false;
        }

        var q = state.Self.Qualities;
        Vitals.ManaOrder.TryManaConversion(q, out var conversion);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out _, out var staminaMax);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var manaMax);
        var book = state.Self.Spellbook.Spells;
        var slots = ReferenceEquals(table, _ditchTable) ? _ditchSlots : DanceSlots(table);
        var held = 0;
        for (var i = 0; i < _held.Length; i++)
        {
            held = HashCode.Combine(held, Math.Min(_held[i], slots));
        }

        var key = HashCode.Combine(conversion, staminaMax, manaMax, held, _fociHeld.Count, q.Level, q.IsKnown, state.Self.Spellbook.IsKnown);
        if (_ditchRead && key == _ditchKey && ReferenceEquals(book, _ditchBook) && ReferenceEquals(table, _ditchTable))
        {
            return _drinksOff;
        }

        (_ditchRead, _ditchKey, _ditchBook, _ditchTable, _ditchSlots) = (true, key, book, table, slots);
        DrinkReads++;
        return DrinkDitch.Now(state, table, out _drinksWhy);
    }

    /// <summary>The most component slots a dance spell's formula has in <paramref name="table"/> (Revitalize Self and Stamina to Mana Self, every level the table holds): the most of one component a cast of it can burn.</summary>
    private static int DanceSlots(IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> table)
    {
        var slots = 0;
        foreach (var ids in (IReadOnlyList<uint>[])[Vitals.VitalsMeans.RevitalizeSelf, Vitals.VitalsMeans.StaminaToManaSelf])
        {
            foreach (var id in ids)
            {
                if (table.TryGetValue(id, out var info))
                {
                    slots = Math.Max(slots, info.Formula.Count);
                }
            }
        }

        return slots;
    }

    /// <summary>M6 14 pack rules: true when the last counted <see cref="Check"/> found the focus of every school she casts (the account formula's lines are suspended).</summary>
    public bool AllFociHeld => _accountOff;

    /// <summary>M5 7 P7s (D148): the floor-only lines at their floor as bits by line index (line 0 is bit 0; lines past 63 are not shown), for a cheap "has it changed" test. Allocation-free.</summary>
    public ulong FloorMask
    {
        get
        {
            var mask = 0UL;
            for (var i = 0; i < _atFloor.Length && i < 64; i++)
            {
                if (_atFloor[i])
                {
                    mask |= 1UL << i;
                }
            }

            return mask;
        }
    }

    /// <summary>
    /// M6 7 V: true when the stock line <paramref name="index"/> was under its <c>trip_under</c> in the last counted <see cref="Check"/> but its trip is held back: the purse (the coin and the face of the trade notes) cannot pay the vendor's price
    /// (the profile's) for the wares that would lift the line clear of its trip line (<see cref="ClearOf"/>, M6 14 T) inside one trip's share of it, so a trip would come back with the line still on its trip line and the fight goes on until
    /// the coin can pay it. A line under its <c>stop_under</c> is never held back.
    /// </summary>
    /// <param name="index">The line's index.</param>
    public bool IsHeldBack(int index) => _heldBack[index] || (RemedyAt(index) is { } kind && _remedies?.Choice(kind) is { Paid: false });

    /// <summary>M6 14 T: the pyreals the purse must hold before the held-back line <paramref name="index"/> calls its trip (the wares to <see cref="ClearOf"/> at the vendor's price, over the trip's share); 0 for a line not held back.</summary>
    /// <param name="index">The line's index.</param>
    public long HeldBackCoin(int index) => _heldBackCoin[index];

    /// <summary>
    /// M6 14 T (the sprint of 2026-11-12: ten lines sat on their trip lines after a visit, each one use from the next trip): the count a visit must leave a line at for it to be clear of its trip line: halfway from the line (the higher of
    /// <c>trip_under</c> and <c>stop_under</c>) to the keep, rounded up, so the next trip is at least half the keep's stretch away. A line whose keep is its line has no clear count above it (the line itself): the profile's numbers are the fix there.
    /// A trip is called for a line only when the purse pays the wares to this count, and a visit buys every line to it before any line is topped up to its keep.
    /// </summary>
    /// <param name="line">The stock line.</param>
    public static int ClearOf(StockLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return ClearCount(line.Keep, Math.Max(line.TripUnder, line.StopUnder));
    }

    /// <summary>The same for a line with <paramref name="keep"/> and the line <paramref name="floor"/>. Allocation-free.</summary>
    internal static int ClearCount(int keep, int floor) => keep <= floor ? floor : floor + ((keep - floor + 1) / 2);

    /// <summary>
    /// M6 14 pack room (<c>m6-pack-room</c>): the visit's burden budget cuts the keep of the stock line <paramref name="index"/> to <paramref name="keep"/> (<see cref="PackBudgetRule"/>), never under its trip and stop lines nor over the
    /// keep it has. For the buy list of the visit that holds these counters; the fight's counters keep the profile's keeps. True when the keep changed.
    /// </summary>
    /// <param name="index">The line's index.</param>
    /// <param name="keep">The cut keep.</param>
    public bool CutKeep(int index, int keep)
    {
        var line = _lines[index];
        var cut = Math.Max(Math.Max(Math.Max(TripUnderOf(index), StopUnderOf(index)), RuledKeepOf(index)), Math.Min(line.Keep, keep)); // the taper ruling's keep is never cut
        if (cut >= line.Keep)
        {
            return false; // never raised: a line whose keep is its line keeps it
        }

        _keepBeforeCut ??= new int[_lines.Length];
        if (_keepBeforeCut[index] == 0)
        {
            _keepBeforeCut[index] = line.Keep; // 0 is "not cut": a line that is cut had a keep over the cut, so over 0
        }

        _lines[index] = line with { Keep = cut };
        return true;
    }

    private int[]? _keepBeforeCut;

    /// <summary>The Prismatic Taper rule the lines stand at, as the last counted <see cref="Check"/> applied it (<see cref="TaperRule.Ground"/> while not every focus is held).</summary>
    public TaperRule TaperRuleNow => _taperRule;

    /// <summary>The keep the taper ruling holds the line <paramref name="index"/> at, which no budget cuts (<see cref="TaperRuling"/>), or that of a line of <see cref="RemedyLines"/>, which is what its use asks for; 0 for any other line, or while the ground's line stands.</summary>
    /// <param name="index">The line's index.</param>
    public int RuledKeepOf(int index) => IsRemedy(index) ? _lines[index].Keep : index == _taperIndex && _taperRule != TaperRule.Ground ? TaperRuling.KeepOf(_taperRule, _taperFigures) : 0;

    /// <summary>The index of the Prismatic Taper line, or -1 when the ground stocks none.</summary>
    public int TaperIndex => _taperIndex;

    /// <summary>
    /// True while the taper line calls a trip under its keep, as the last counted <see cref="Check"/> read <see cref="BuffBotCover.FillTapers"/>: a hunt until her tapers run low sets off with the full keep. Its trip line
    /// (<see cref="TripUnderOf"/>) is then the line's keep; the line itself is unchanged.
    /// </summary>
    public bool FillsTapers => _taperIndex >= 0 && _fillTapers;

    /// <summary>States the taper rule (see <see cref="TaperRuling"/>): the ruled keep over the profile's line, or the profile's keep back with the buff plan's raise read again.</summary>
    private void RuleTapers(TaperRule rule)
    {
        if (_taperIndex < 0)
        {
            return;
        }

        var i = _taperIndex;
        if (rule == TaperRule.Ground && _taperRule != TaperRule.Ground)
        {
            _taperRule = TaperRule.Ground;
            _lines[i] = _profile[i];
            _keepBeforePlan[i] = 0;
            if (_keepRaised is not null)
            {
                _keepRaised[i] = 0;
            }

            if (_keepBeforeCut is not null)
            {
                _keepBeforeCut[i] = 0;
            }

            _needsSeen = int.MinValue; // the buff plan's raise is read again over the profile's line
            ApplyNeeds();
        }

        _taperRule = rule;
        AssertTaperRule();
    }

    /// <summary>
    /// Holds the taper line at her settings file's trip line after anything that restates the lines (the buff plan's raise). Under the ground's rule the keep stands as it is; a ruled keep is stated again, with an errand's
    /// raise of this visit kept over it.
    /// </summary>
    private void AssertTaperRule()
    {
        if (_taperIndex < 0 || IsForOwnBuffs(_taperIndex)) // the plan's count stands: a ruled keep is for a mage's bolts
        {
            return;
        }

        var i = _taperIndex;
        var line = _lines[i];
        int keep, trip;
        if (_taperRule == TaperRule.Ground)
        {
            (keep, trip) = TaperRuling.Counts(line.Keep, _taperRule, _taperFigures);
        }
        else
        {
            (keep, trip) = TaperRuling.Counts(_profile[i].Keep, _taperRule, _taperFigures, _needs.KeepOf(_profile[i].Wcid));
            keep += _keepRaised?[i] ?? 0;
            _keepBeforePlan[i] = 0;
        }

        if (line.Keep != keep || line.TripUnder != trip || line.StopUnder != trip) // a check allocates nothing: it writes only on a change
        {
            _lines[i] = line with { Keep = keep, TripUnder = trip, StopUnder = trip };
        }
    }

    /// <summary>
    /// M6 16 E5d: the visit's buy list is made: every keep a visit cut (<see cref="CutKeep"/>) is the keep it was. The session's counters are the fight's too (<see cref="Quartermaster.TripDesk"/>), and the fight's keep the
    /// profile's keeps (a trip is called for a line when the purse lifts it clear of its trip line, <see cref="ClearOf"/>, which reads the keep): until this slice the cut died with the town trip's own counters.
    /// </summary>
    public void UncutKeeps()
    {
        for (var i = 0; i < _lines.Length; i++)
        {
            if (_keepRaised is not null && _keepRaised[i] > 0)
            {
                _lines[i] = _lines[i] with { Keep = _lines[i].Keep - _keepRaised[i] };
                _keepRaised[i] = 0;
            }

            if (_keepBeforeCut is not null && _keepBeforeCut[i] > 0)
            {
                _lines[i] = _lines[i] with { Keep = Math.Max(_lines[i].Keep, _keepBeforeCut[i]) };
                _keepBeforeCut[i] = 0;
            }
        }
    }

    private int[]? _keepRaised;

    /// <summary>
    /// The visit's burden budget holds the stock line <paramref name="index"/> at the need of the errand that comes next (<see cref="PackErrandHold"/>): its keep is raised to <paramref name="keep"/> for this visit's buy
    /// list, and <see cref="UncutKeeps"/> takes the raise back. True when the keep rose.
    /// </summary>
    /// <param name="index">The line's index.</param>
    /// <param name="keep">The keep the visit buys to.</param>
    public bool RaiseKeep(int index, int keep)
    {
        var line = _lines[index];
        if (keep <= line.Keep)
        {
            return false;
        }

        _keepRaised ??= new int[_lines.Length];
        _keepRaised[index] += keep - line.Keep;
        _lines[index] = line with { Keep = keep };
        return true;
    }

    /// <summary>M6 14 T: the pyreals one trip's stock buys may spend of <paramref name="purse"/> (the ground's <c>purse.trip_spend_percent</c>; 100 is all of it).</summary>
    private long TripShare(long purse) => _tripSpendPercent >= 100 ? purse : purse * _tripSpendPercent / 100;

    /// <summary>The purse (coin and note faces) at which one trip's share pays <paramref name="cost"/>.</summary>
    private long PurseFor(long cost) => _tripSpendPercent >= 100 ? cost : ((cost * 100) + _tripSpendPercent - 1) / _tripSpendPercent;

    /// <summary>M6 7 V: the held-back lines as bits by line index (line 0 is bit 0; lines past 63 are not shown), for a cheap "has it changed" test. Allocation-free.</summary>
    public ulong HeldBackMask
    {
        get
        {
            var mask = 0UL;
            for (var i = 0; i < _heldBack.Length && i < 64; i++)
            {
                if (_heldBack[i])
                {
                    mask |= 1UL << i;
                }
            }

            return mask;
        }
    }

    /// <summary>Face value already counted by Check for the trip budget.</summary>
    internal long NoteFaces => _noteFaces;

    /// <summary>
    /// The pyreals the trip trigger counts as the purse: the coin now (unread counted as 0) and the face of every trade note held at the last <see cref="Check"/>, the side packs' too (the resupply's <c>FloorPurse</c>). M6 16
    /// E5a1: both from the quartermaster's read (<see cref="PurseView.CoinUnreadAsZero"/>, <see cref="PurseView.NotesHeld"/>), the same sum as before. M6 16 E5a2: a buy changes a note inside a side pack too (<see cref="VendorCounter"/>),
    /// so a trip judged payable here on any held note is payable at a counter that takes a note (<see cref="PurseView.CounterCanPayUnreadAsZero"/>).
    /// </summary>
    private long PurseOf(GameState state) => PurseView.CoinUnreadAsZero(state) + _noteFaces;

    /// <summary>
    /// M6 16 E5a2: the pyreals a learn hold is judged on: what the counter of a scroll's seller can pay with (<see cref="PurseView.CounterCanPayUnreadAsZero"/>, with the notes of the last <see cref="Check"/>: <see cref="PurseOf"/>).
    /// A scroll's seller is a scrivener, and every scrivener's mask takes a trade note (<see cref="TownTripPurse.ScrivenersTakeNotes"/>), so the notes are counted; until this slice a hold read the coin alone, and stood
    /// beside notes the counter would have changed. Allocation-free.
    /// </summary>
    private int LearnPay(GameState state) => (int)Math.Min(int.MaxValue, TownTripPurse.ScrivenersTakeNotes ? PurseOf(state) : PurseView.CoinUnreadAsZero(state));

    /// <summary>The count of the stock line <paramref name="index"/> that the last <see cref="Check"/> read.</summary>
    /// <param name="index">The line's index.</param>
    public int HeldOf(int index) => _held[index];

    /// <summary>M5 7 audit: the index of the first carried stock line (no home vendor sells it) under its <c>stop_under</c> in the counts the last <see cref="Check"/> read, or -1 (meaningful after a Check that was not unread).</summary>
    public int FirstCarriedShort()
    {
        for (var i = 0; i < _lines.Length; i++)
        {
            if (_carried[i] && !_floorOnly[i] && !IsNotCast(_lines[i].Wcid, _role, _level) && _held[i] < _lines[i].StopUnder)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The load the last <see cref="Check"/> that reached it read (the <c>EncumbranceVal</c> quality). Stale after a check that returned before it: a stock trip, the schedule's trip, the slots' trip, or an unread pack.
    /// </summary>
    public int Burden { get; private set; }

    /// <summary>The capacity the last <see cref="Check"/> that reached the load read; stale as <see cref="Burden"/>.</summary>
    public int Capacity { get; private set; }

    /// <summary>The stock line <paramref name="index"/> as the last counted <see cref="Check"/> judged it: the one judgment the trip trigger acts on (an unread check keeps the last). Allocation-free.</summary>
    /// <param name="index">The line's index.</param>
    public StockOutlook OutlookOf(int index) => _outlook[index];

    /// <summary>True once a check counted the pack and judged the lines (<see cref="OutlookOf"/> before it holds the profile's lines, nothing held and no call).</summary>
    public bool OutlookCounted { get; private set; }

    /// <summary>The lines of the kits and the drinks the character carries, after the ground's own; null for a role that carries none, and before a check has read the role.</summary>
    public RemedyLines? RemedyLines => _remedies;

    /// <summary>True for a line of <see cref="RemedyLines"/>: the role's, in no ground's file.</summary>
    /// <param name="index">The line's index.</param>
    public bool IsRemedy(int index) => index >= _groundStock.Count;

    /// <summary>What the line <paramref name="index"/> is carried for when it is one of <see cref="RemedyLines"/>, else null.</summary>
    /// <param name="index">The line's index.</param>
    public RemedyKind? RemedyAt(int index) => IsRemedy(index) ? RemedyLines.Kinds[index - _groundStock.Count] : null;

    /// <summary>What a trip pays his kits and his drinks with: the purse, and what the loot he carries brings when the visit sells it first.</summary>
    private long RemedyPurse(GameState state) => PurseOf(state) + CarriedSalePayout(state);

    /// <summary>
    /// Chooses the kits and the drinks by <paramref name="purse"/>. A check counts the loot he carries in it. A visit that has sold, or has nothing to sell, asks again with the coin alone, which stands until the next check.
    /// </summary>
    /// <param name="state">The read model, read by the last check.</param>
    /// <param name="purse">The coin there is for them.</param>
    internal void ChooseRemedies(GameState state, long purse) =>
        _remedies?.Apply(state, TripShare(purse), purse, _lines, _profile, _held, _groundStock.Count, _keepBeforeCut);

    /// <summary>The ground's lines stand first for every role, and a role that carries kits and drinks has a line a kind after them.</summary>
    private void TakeRole(CharacterRole role)
    {
        _role = role;
        _needsSeen = int.MinValue; // a role that casts only its own buffs has its lines sized by the plan alone
        _remedies = role.Remedies is { } own ? new RemedyLines(_ground, own) : null;
        var (from, count) = (_groundStock.Count, _groundStock.Count + (_remedies is null ? 0 : RemedyLines.Kinds.Count));
        if (count == _lines.Length)
        {
            return;
        }

        Array.Resize(ref _lines, count);
        Array.Resize(ref _profile, count);
        Array.Resize(ref _spare, count);
        Array.Resize(ref _spareKeep, count);
        Array.Resize(ref _outlook, count);
        Array.Resize(ref _skipOnly, count);
        Array.Resize(ref _skipShort, count);
        Array.Resize(ref _keepBeforePlan, count);
        Array.Resize(ref _carried, count);
        Array.Resize(ref _floorOnly, count);
        Array.Resize(ref _atFloor, count);
        Array.Resize(ref _heldBack, count);
        Array.Resize(ref _accountOnly, count);
        Array.Resize(ref _drinkLine, count);
        Array.Resize(ref _held, count);
        Array.Resize(ref _heldBackCoin, count);
        (_keepBeforeCut, _keepRaised) = (null, null);
        for (var i = from; i < count; i++)
        {
            _lines[i] = _profile[i] = new StockLine(0, string.Empty, 0, 0, 0); // a check chooses the ware
            _outlook[i] = new StockOutlook(_lines[i], 0, 0, 0, StockRule.Normal, StockCall.None, 0);
        }
    }

    /// <summary>Stock only. HUD refreshes need the same counts as Check without planning sales, foci or spell purchases.</summary>
    internal LogisticsVerdict CheckStock(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_role != state.Policy.Role)
        {
            TakeRole(state.Policy.Role);
        }

        if (_lines.Length == 0)
        {
            return LogisticsVerdict.AllWell;
        }

        var inventory = state.Self.Inventory;
        if (!inventory.IsKnown || !inventory.ListsComplete)
        {
            return Unread(LogisticsCause.PackUnread, 0);
        }

        _level = state.Self.Qualities.Level;
        ApplyNeeds();
        Array.Clear(_held);
        _remedies?.BeginCount();
        _noteFaces = PurseView.NotesHeld(state); // M6 16 E5a1: the quartermaster's read of every note held (M6 7 V: a note pays at its face), kept until the next check
        _fociHeld.Clear();
        var unsettled = CountPack(state, inventory.Pack);
        var sides = inventory.SidePacks;
        for (var i = 0; i < sides.Count; i++)
        {
            unsettled += CountPack(state, inventory.ItemsIn(sides[i].Guid));
            if (sides[i].ContainerType == FocusContainerType)
            {
                // M6 7 AX (live: "not held" a run after the buy, 25,000 paid twice): ACE sends a focus as ContainerType 2 (WorldObject.cs:453-462 @95ef426d), so the model lists it beside the side packs, not in the pack
                if (!state.Objects.TryGet(sides[i].Guid, out var held))
                {
                    unsettled++;
                }
                else if (_fociWcids.Contains(held.Weenie.WeenieClassId) || AllFociWcids.Contains(held.Weenie.WeenieClassId)) // M6 14 pack rules: every focus, the ones the catalog does not sell too
                {
                    _fociHeld.Add(held.Weenie.WeenieClassId);
                }
            }
        }

        if (unsettled > 0)
        {
            return Unread(LogisticsCause.ItemsUnsettled, unsettled);
        }

        _accountOff = FociComponents.AllFociHeld(_holdsFocus); // M6 14 pack rules: every focus held, the account formula's lines are suspended
        var cover = BuffBotCover.For(state);
        _taperFigures = state.OwnerFigures.Taper; // her settings file's taper line, read at each count
        RuleTapers(_accountOff ? cover.Tapers : TaperRule.Ground); // the ruling is for the climber with all four foci held, whose spells burn tapers and scarabs only
        _fillTapers = cover.FillTapers;
        _drinksOff = DrinksDitchedNow(state); // M6 14 (the owner): the stamina dance covers her mana: no drink line stops, trips or buys; M6 sprint (m6-drinks-ditched): read live, never the resupply's memory
        _potionsOut = !Vitals.ManaPotionRule.Carries(state);
        ApplyPotionLine(state);
        ApplyScarabLines(state);
        if (_remedies is not null)
        {
            ChooseRemedies(state, RemedyPurse(state));
            TripDesk.For(state).Remedies = _remedies;
        }

        for (var i = 0; i < _lines.Length; i++)
        {
            _atFloor[i] = _floorOnly[i] && _held[i] < _lines[i].StopUnder; // M5 7 P7s (D148): a floor-only line under its stop drops its spells, not the run
        }

        // The owner's ruling of 2026-11-24 (docs/autopilot-rules.md, "A missing supply never stops the climb"): a line under its stop line stops nothing. It is named (UnderStop, the caller's loud warning), and a trip
        // is called for it as for a line under its trip line, when a trip can help.
        var changed = _underStopHeld.Length != _lines.Length;
        if (changed)
        {
            _underStopHeld = new int[_lines.Length];
        }

        for (var i = 0; i < _lines.Length; i++)
        {
            var under = _held[i] < StopUnderOf(i) && !_floorOnly[i] && !IsSuspended(i) && !_skipOnly[i] ? _held[i] : -1;
            changed |= _underStopHeld[i] != under;
            _underStopHeld[i] = under;
        }

        _underStopDirty |= changed; // the words are built when read (UnderStop), so a check allocates nothing

        Array.Clear(_heldBack);
        Array.Clear(_heldBackCoin);
        _saleWaits = false;
        var purse = -1L;
        var due = -1;
        for (var i = 0; i < _lines.Length; i++)
        {
            if (JudgeLine(i, state, ref purse) == StockCall.Due && due < 0)
            {
                due = i;
            }
        }

        OutlookCounted = true;
        if (due >= 0)
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.StockLow, _lines[due], _held[due], _outlook[due].Under, 0, 0) { KitUses = RemedyAt(due) is RemedyKind.Kit or RemedyKind.Health ? (int)_remedies!.Amount(RemedyKind.Kit) : null };
        }

        return LogisticsVerdict.AllWell;
    }

    /// <summary>
    /// Counts the stock and judges it. Allocation-free.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="buffCycles">M5 7 F29: the buff cycles the caller has counted so far (the schedule compares them with <see cref="CyclesAtTrip"/>); 0 for a caller that keeps no count, which then never sees the schedule.</param>
    /// <param name="skipSale">M6 safe load (the owner, 2026-11-20): true to pass over the triggers whose cure is a sale (<see cref="LogisticsVerdict.IsSale"/>), so a trip the sale's floor holds does not hide a later trigger that is not
    /// held to it (the foci, a scroll to learn).</param>
    /// <param name="cycleClock">The session clock for the cycle's full-pack trip (<see cref="LogisticsCause.CycleFull"/>); null for a caller that keeps no cycle, or when the hour's clocked trip is asked instead.</param>
    public LogisticsVerdict Check(GameState state, int buffCycles = 0, bool skipSale = false, double? cycleClock = null)
    {
        var stock = CheckStock(state);
        if (!Active || stock.Kind != LogisticsKind.None)
        {
            return stock;
        }

        FreeSlots = PackView.MainPackFree(state);
        if (!skipSale && _tripEveryCycles > 0 && buffCycles - _cyclesAtTrip >= _tripEveryCycles)
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Cadence, null, buffCycles - _cyclesAtTrip, _tripEveryCycles, 0, 0);
        }

        if (!skipSale && _minFreeSlots > 0 && FreeSlots < _minFreeSlots)
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Slots, null, FreeSlots, _minFreeSlots, 0, 0);
        }

        var load = LootContext.Of(state);
        Burden = load.Burden;
        Capacity = load.Capacity;
        if (load.Capacity <= 0)
        {
            return Unread(LogisticsCause.CapacityUnread, 0);
        }

        if (!skipSale && (long)load.Burden * 100 > (long)load.Capacity * _burdenTripPercent)
        {
            var percent = (int)((((long)load.Burden * 100) + load.Capacity - 1) / load.Capacity);
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Burden, null, 0, 0, percent, _burdenTripPercent);
        }

        if (!skipSale && cycleClock is { } now)
        {
            var cycle = CycleLoad.For(state);
            if (cycle.TopLine(_lootLoadLinePercent, _ground.Jumps.Count > 0, now) is { } top && (cycle.LeftAtTop > 0 || (long)load.Burden * 100 >= (long)load.Capacity * top))
            {
                var held = (int)((((long)load.Burden * 100) + load.Capacity - 1) / load.Capacity);
                return LogisticsVerdict.CycleFullUp(load.Burden, load.Capacity, held, top); // the loot line holds at its top and the pack is full at it: the sale trip, once the swap has nothing left to gain
            }
        }

        if (!skipSale && PackRoomMemory.For(state).LoadLeftKeepers is > 0 and var left)
        {
            // M6 14 pack room (m6-pack-room, amends m6-full-pack-no-trip): the loot left a piece she would keep (a keep-aside cantrip piece or a wear upgrade) over its load line since the last visit: a trip sells the rest and makes
            // room for it. Sale loot left behind calls no trip (her loot wants about eight times her capacity an hour: a trip for each would cost a third of the hour). The visit clears the record.
            var full = (int)((((long)load.Burden * 100) + load.Capacity - 1) / load.Capacity);
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.FullPack, null, left, 0, full, _lootLoadLinePercent);
        }

        if (FociDue(state) is { } focus)
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Foci, null, 0, 0, 0, 0) { Focus = focus }; // M6 7 AU: the foci, right after what the Burrow's gate names
        }

        if (_role.CastsInTheField && LearnDue(state) is { } learn)
        {
            return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Learn, null, 0, 0, 0, 0) { Learn = learn }; // M6 1 c (D41): the plan's next level, readable and sold at home
        }

        if (!skipSale && _saleTripValue > 0 && (LearnShort || AnyHeldBack()) && CarriedSaleValue(state) is var carried && carried >= _saleTripValue)
        {
            // M6 7 AT: the sale trip, after every other trigger. M6 14 T: only when the coin with the sale's payout pays a want (a scroll's batch, or a held-back line lifted clear): a sale that does not raise enough is no trip, it waits.
            if (SalePays(state, _salePayout))
            {
                return new LogisticsVerdict(LogisticsKind.Trip, LogisticsCause.Sale, null, (int)Math.Min(carried, int.MaxValue), _saleTripValue, 0, 0) { SalePayout = _salePayout };
            }

            _saleWaits = true;
        }

        return LogisticsVerdict.AllWell;
    }

    /// <summary>
    /// The stock judgment of line <paramref name="i"/> in a counted <see cref="Check"/>: records its outlook (<see cref="OutlookOf"/>), its skip-short and held-back marks, and returns its call. The purse is read once a check, at the
    /// first priced short line (<paramref name="purse"/> negative until then). Allocation-free.
    /// </summary>
    private StockCall JudgeLine(int i, GameState state, ref long purse)
    {
        var rule = _floorOnly[i] ? StockRule.FloorOnly
            : _carried[i] ? StockRule.Carried
            : _accountOnly[i] ? StockRule.AccountOnly
            : IsPotionOut(i) ? StockRule.PotionsOut
            : IsForOwnBuffs(i) ? StockRule.SkipOnly
            : IsNotCast(_lines[i].Wcid, _role, _level) ? StockRule.NotCast
            : IsSuspended(i) ? StockRule.DrinksCovered
            : _skipOnly[i] ? StockRule.SkipOnly
            : i == _taperIndex && _fillTapers ? StockRule.Fills
            : StockRule.Normal;
        var under = Math.Max(TripUnderOf(i), StopUnderOf(i));
        var call = StockCall.None;
        _skipShort[i] = false;
        if (_floorOnly[i])
        {
            under = _lines[i].StopUnder;
            call = _atFloor[i] ? StockCall.AtFloor : StockCall.None;
        }
        else if (_carried[i] || IsSuspended(i))
        {
            under = 0;
        }
        else if (_held[i] < under)
        {
            call = StockCall.Due;
            if (_skipOnly[i])
            {
                _skipShort[i] = true; // docs/session.md section 194.1 (m6-burn-skip): only buffs she may skip burn it: no trip of its own; the buff waits for the next trip, which buys it
                call = StockCall.WaitsForTrip;
            }
            else if (_ground.SupplyPriceOf(_lines[i].Wcid) is { } price && price > 0)
            {
                // M6 7 V (r1h: level 10, 14 coin, the Mana Potion trip called again and again): a trip the purse cannot pay for is no trip. M6 14 T: nor is one that would leave the line on its trip line: the wares to lift it clear (ClearOf) at the
                // vendor's price (the profile's), inside one trip's share of the purse; no price listed: the trip stands.
                purse = purse < 0 ? PurseOf(state) : purse;
                var cost = (long)price * (ClearOf(_lines[i]) - _held[i]);
                var spends = IsRemedy(i) ? RemedyPurse(state) : purse;
                var whole = IsRemedy(i) && _lines[i].StopUnder > 0; // nothing is left that heals him
                var unpaid = false;
                if (RemedyAt(i) is { } remedy && _remedies!.Choice(remedy) is { Paid: false })
                {
                    unpaid = true; // what a visit buys before it leaves its share too little
                    cost += remedy == RemedyKind.Stamina && _remedies.Choice(RemedyKind.Kit) is { } kits ? (long)kits.Price * Math.Max(0, kits.Keep - kits.Held) : 0;
                }

                if (unpaid || (whole ? spends : TripShare(spends)) < cost)
                {
                    _heldBack[i] = true;
                    _heldBackCoin[i] = whole ? cost : PurseFor(cost);
                    call = StockCall.HeldBack;
                }
            }
        }

        _outlook[i] = new StockOutlook(_lines[i], _held[i], _lines[i].Keep, under, rule, call, _heldBackCoin[i]) { OwnBuffs = IsForOwnBuffs(i) };
        return call;
    }

    /// <summary>M6 14 T: true when the purse with <paramref name="payout"/> more pays a want the coin alone cannot: the next scrolls' batch (<see cref="PickLearn"/>), or a held-back stock line lifted clear of its trip line. Allocation-free.</summary>
    private bool SalePays(GameState state, long payout)
    {
        if (LearnShort && PickLearn(state, payout, out _) is not null)
        {
            return true;
        }

        var purse = PurseOf(state) + payout;
        for (var i = 0; i < _heldBack.Length; i++)
        {
            if (_heldBack[i] && purse >= _heldBackCoin[i])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>M6 14 T: true when the last counted <see cref="Check"/> found the loot carried at the sale line and a want the coin cannot pay, and called no sale trip because the sale's payout would not pay it either.</summary>
    public bool SaleWaits => _saleWaits;

    /// <summary>M6 14 T (no silent choices): the sale that waits, in words with its numbers; null when none does. Allocates: the caller asks when <see cref="SaleWaits"/> changes.</summary>
    /// <param name="state">The session's read model, read by the last <see cref="Check"/>.</param>
    public string? SaleWaitNote(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_saleWaits)
        {
            return null;
        }

        var purse = PurseOf(state);
        var least = long.MaxValue;
        var what = string.Empty;
        for (var i = 0; i < _heldBack.Length; i++)
        {
            if (_heldBack[i] && _heldBackCoin[i] < least)
            {
                (least, what) = (_heldBackCoin[i], _lines[i].Name);
            }
        }

        var want = LearnShort && _learnQueue.Count > 0 && _learnQueue[0].Spell is { } first
            ? string.Create(CultureInfo.InvariantCulture, $"the next scrolls (the first {first.Name}, {_ground.PriceOf(first.ScrollWcid) ?? 0})")
            : string.Create(CultureInfo.InvariantCulture, $"{what} (a purse of {least})");
        return string.Create(CultureInfo.InvariantCulture, $"sale held back: the loot the sale would offer is worth {_saleValue} Value (the sale line {_saleTripValue}) and would pay about {_salePayout}; with the purse {purse} that is {purse + _salePayout}, which does not pay {want}: no trip, the fight goes on until the loot or the coin does");
    }

    private bool AnyHeldBack()
    {
        for (var i = 0; i < _heldBack.Length; i++)
        {
            if (_heldBack[i])
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// M6 7 AT: the Value of the loot the pack carries that a trip's sale will sell. M6 16 E5c2: the rule book's answer (<see cref="Quartermaster.SaleEstimate"/>: the items whose verdict is sell that a buyer of the ground takes),
    /// where the estimate had a list of its own; valued as before. It is worked out afresh only when what it reads changed, by the stamps a check can read without allocating: the count of the main pack, of the side packs and
    /// of what she holds in all, the coin, the worn count, the counts of the session's sale and pack memories (kept aside, dropped, rotation, review, shed stones), her spellbook's count and her level. A check that finds them
    /// unchanged reads the last answer and allocates nothing. The work itself allocates (one verdict an item held): what it costs is in the estimate's summary. Not in the stamps, by name: an appraisal of an item she already
    /// holds, and the loot and the use the pack budget measures; either moves the answer at the next change of a stamp.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    public long CarriedSaleValue(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inventory = state.Self.Inventory;
        var memory = SaleDesk.For(state).Memory;
        var packs = SaleDesk.For(state).Packs;
        var key = HashCode.Combine(
            HashCode.Combine(inventory.Pack.Count, inventory.SidePacks.Count, PurseView.CoinUnreadAsZero(state), memory.KeptAside.Count, inventory.Equipped.Count),
            inventory.Count,
            memory.Dropped.Count,
            HashCode.Combine(packs.Rotation.Count, packs.WearReview.Count, packs.Shed.Count),
            state.Self.Spellbook.Count,
            state.Self.Qualities.Level);
        if (key == _saleKey)
        {
            return _saleValue;
        }

        _saleKey = key;
        (_saleValue, _salePayout) = Quartermaster.SaleEstimate.Of(state, _ground, _buyers);
        return _saleValue;
    }

    /// <summary>M6 14 T: the pyreals the sale of <see cref="CarriedSaleValue"/>'s items is expected to pay: each item's Value at the best rate among the ground's buyers of its type (<see cref="HuntingGround.LootBuyers"/>), rounded down an item.</summary>
    /// <param name="state">The session's read model.</param>
    public long CarriedSalePayout(GameState state)
    {
        CarriedSaleValue(state);
        return _salePayout;
    }

    /// <summary>M6 16 E5d: the last sale estimate the counters made (<see cref="CarriedSaleValue"/>: the Value and the payout), or null when they made none yet (the trigger estimates only on a ground with a sale line, with a want the coin cannot pay). Allocation-free.</summary>
    public (long Value, long Payout)? SaleEstimate => _saleKey == int.MinValue ? null : (_saleValue, _salePayout);

    /// <summary>
    /// M6 7 AT: raises the stock line of every component the buff passes found short (<see cref="ComponentNeeds"/>): its trip line to one pass of the lines that burn it (under that, a pass cannot cast them), and its keep to
    /// <see cref="ComponentNeeds.PassesKept"/> passes above the trip line, so the trip is called by name (<c>stock:&lt;component&gt;</c>) and buys that many; the profile's own lines stay the floor. M6 sprint (run 6, 2026-11-19 22:01
    /// and 23:30 UTC, Vitriol, and 2026-11-20 00:05, Turquoise Taper, while the Foci of Artifice was not held): the keep and the trip line were both two passes, so the first component a pass burned called a trip of its own (each one
    /// left the fight 13 to 15 minutes); now a pass or two burns from the keep before the trip line is reached. A need whose component no stock line carries is named by <see cref="UnstockedNeeds"/>.
    /// </summary>
    private void ApplyNeeds()
    {
        if (_needs.Version == _needsSeen)
        {
            return;
        }

        _needsSeen = _needs.Version;
        for (var i = 0; i < _lines.Length; i++)
        {
            if (_carried[i])
            {
                continue;
            }

            if (IsForOwnBuffs(i))
            {
                var count = _needs.KeepOf(_profile[i].Wcid); // the plan's count alone: the ground's are a mage's, for her bolts
                _lines[i] = _profile[i] with { Keep = count, TripUnder = Math.Min(_profile[i].TripUnder, count), StopUnder = Math.Min(_profile[i].StopUnder, count) };
                _skipOnly[i] = true; // a buff waits for the next visit
                _keepBeforePlan[i] = _profile[i].Keep; // for the day the plan burns none of it
                continue;
            }

            var line = _lines[i];
            var baseKeep = _keepBeforePlan[i] > 0 ? _keepBeforePlan[i] : line.Keep; // the keep without the plan's raise
            var pass = _needs.PassOf(line.Wcid);
            if (pass > 0)
            {
                var trip = Math.Max(line.TripUnder, pass);
                baseKeep = Math.Max(baseKeep, trip + _needs.WantOf(line.Wcid));
                line = line with { TripUnder = trip };
            }

            // The buff plan (docs/session.md section 194.1): a component the full formula burns is kept for every planned cast before the next planned trip, over its own trip line unless only skippable buffs burn it.
            _skipOnly[i] = _needs.SkipOnly(line.Wcid);
            var planned = _needs.KeepOf(line.Wcid);
            var keep = planned > 0 ? Math.Max(baseKeep, (_skipOnly[i] ? 0 : Math.Max(line.TripUnder, line.StopUnder)) + planned) : baseKeep;
            _keepBeforePlan[i] = planned > 0 ? baseKeep : 0;
            if (keep != line.Keep || line.TripUnder != _lines[i].TripUnder)
            {
                _lines[i] = line with { Keep = keep };
            }
        }

        AssertScarabLines();
        AssertTaperRule();
    }

    /// <summary>
    /// States the buff plan's keeps on the lines now (the visit calls it after stating the plan and her measured use, before its buy list), and says each line whose keep the plan sets over the profile's, for the visit's log
    /// (<c>stock: burn ... (m6-burn-keep)</c>).
    /// </summary>
    public IReadOnlyList<string> SizeBurns()
    {
        ApplyNeeds();
        var said = new List<string>();
        for (var i = 0; i < _lines.Length; i++)
        {
            if (_keepBeforePlan[i] <= 0 || !_needs.Plan.Components.TryGetValue(_lines[i].Wcid, out var c))
            {
                continue;
            }

            var measured = _needs.MeasuredOf(c.Wcid);
            var source = measured > c.Floor
                ? string.Create(CultureInfo.InvariantCulture, $"her measured use, {measured} in {PackBudgetRule.SupplyMinutes:0} min, over the plan's floor {c.Floor}")
                : string.Create(CultureInfo.InvariantCulture, $"the plan's floor {c.Floor}: {c.FloorWords} in {PackBudgetRule.SupplyMinutes:0} min{(measured > 0 ? string.Create(CultureInfo.InvariantCulture, $" (her measured use {measured})") : ": no measure of her use yet")}");
            said.Add(string.Create(CultureInfo.InvariantCulture, $"stock: burn {c.Name} ({c.Wcid}): the full formula of a school without its focus burns it; keep {_lines[i].Keep} (the profile's {_profile[i].Keep}): {source}{(_skipOnly[i] ? "; only buffs she may skip burn it, so it calls no trip of its own" : string.Empty)} (m6-burn-keep)"));
        }

        return said;
    }

    /// <summary>The components the counters read the stock and the plan against: the buff passes' needs and the buff plan (<see cref="ComponentNeeds.Plan"/>).</summary>
    public ComponentNeeds Needs => _needs;

    /// <summary>
    /// True when the stock line <paramref name="index"/> is a component only buffs she may skip burn (<see cref="ComponentNeeds.SkipOnly"/>, read when the plan was last stated): under its lines it calls no trip and no stop; the buff
    /// waits for the next trip, which buys the line to its keep (docs/session.md section 194.1).
    /// </summary>
    /// <param name="index">The line's index.</param>
    public bool IsSkipOnly(int index) => _skipOnly[index];

    /// <summary>
    /// The skip-only lines under their trip or stop line at the last counted <see cref="Check"/>, as bits by line index (line 0 is bit 0; lines past 63 are not shown), for a cheap "has it changed" test. Allocation-free.
    /// </summary>
    public ulong SkipShortMask
    {
        get
        {
            var mask = 0UL;
            for (var i = 0; i < _skipShort.Length && i < 64; i++)
            {
                if (_skipShort[i])
                {
                    mask |= 1UL << i;
                }
            }

            return mask;
        }
    }

    /// <summary>
    /// The skip-only lines under their lines at the last counted <see cref="Check"/>: each line, the count held, the line it was judged against (<see cref="StockOutlook.Under"/>), the skippable buffs that burn it and whether they are its only use (<see cref="StockOutlook.OwnBuffs"/>). Allocates: ask
    /// when <see cref="SkipShortMask"/> changes.
    /// </summary>
    public IReadOnlyList<(StockLine Line, int Held, int Under, IReadOnlyList<string> Buffs, bool OwnBuffs)> SkipShort()
    {
        var list = new List<(StockLine, int, int, IReadOnlyList<string>, bool)>();
        for (var i = 0; i < _skipShort.Length; i++)
        {
            if (_skipShort[i])
            {
                list.Add((_lines[i], _held[i], _outlook[i].Under, _needs.Plan.Components.TryGetValue(_lines[i].Wcid, out var c) ? c.SkippableLines : [], _outlook[i].OwnBuffs));
            }
        }

        return list;
    }

    /// <summary>
    /// M6 sprint (<c>m6-spare-burn</c>, docs/session.md section 194): the count one burn of a component takes from the pack: ACE consumes one of a slot's component for each slot it burns (<c>Player.TryBurnComponents</c>,
    /// Player_Magic.cs 1181-1213 @95ef426d: <c>TryConsumeFromInventoryWithNetworking(item, 1)</c>). An engine fact, not a sizing.
    /// </summary>
    public const int OneBurn = 1;

    /// <summary>
    /// M6 sprint (<c>m6-spare-burn</c>): true for a spare: a spell component's stock line whose keep stands at or under its own trip or stop line (the account formula's backups, keep 2, trip 2, stop 2 on the tusker grounds), so a single
    /// burn takes it under its line and calls a trip (sprint run 5, cache/m6/sprint/run5/step3-levelup.log 2026-11-19 15:35:57 and 16:23:04 UTC: "Red Taper: 1 held, under its stop line 2", two trips of 304 s and 439 s).
    /// </summary>
    /// <param name="line">The profile's stock line.</param>
    public static bool IsSpare(StockLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var floor = Math.Max(line.TripUnder, line.StopUnder);
        return floor > 0 && line.Keep <= floor && ComponentWeenies.TryGetByWcid(line.Wcid, out _);
    }

    /// <summary>
    /// M6 sprint (<c>m6-spare-burn</c>): a spare's keep (<see cref="IsSpare"/>): its line (the higher of its trip and stop lines) plus the larger of one burn (<see cref="OneBurn"/>) and the owner's 75 minutes of her measured use
    /// (<see cref="PackBudgetRule.SupplyMinutes"/>, the rule <c>m6-burned-75-min</c> of docs/session.md section 149 sizes every burned component by); so one burn never takes it under its line, and a trip that happens buys what 75 minutes
    /// of her use burn. Any other line keeps its keep.
    /// </summary>
    /// <param name="line">The profile's stock line.</param>
    /// <param name="use">The count she used of it since the last visit (<see cref="PackUseMeasure.UseOf"/>; 0: none measured).</param>
    /// <param name="minutes">The minutes of that measure (0: none).</param>
    public static int SpareKeep(StockLine line, int use, double minutes)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!IsSpare(line))
        {
            return line.Keep;
        }

        var measured = use > 0 && minutes > 0 ? (int)Math.Min(int.MaxValue / 2, Math.Ceiling(use * PackBudgetRule.SupplyMinutes / minutes)) : 0;
        return Math.Max(line.TripUnder, line.StopUnder) + Math.Max(OneBurn, measured);
    }

    /// <summary>
    /// M6 sprint (<c>m6-spare-burn</c>), called by the visit once it has measured her use (<see cref="PackRoomMemory.Measure"/>): every spare's keep raised to <see cref="SpareKeep"/> on that measure (never lowered this session; a raise of
    /// the passes' needs stands over it, <see cref="ApplyNeeds"/>). Returns one line for each keep it raised, for the visit's log.
    /// </summary>
    /// <param name="measure">The visit's measure, or null (the session's first visit: the one burn of the counters' start stands).</param>
    /// <param name="stock">The ground's profile lines (<see cref="HuntingGround.Supplies"/>), by the counters' index.</param>
    public IReadOnlyList<string> SizeSpares(PackUseMeasure? measure, IReadOnlyList<StockLine> stock)
    {
        ArgumentNullException.ThrowIfNull(stock);
        var said = new List<string>();
        for (var i = 0; i < _lines.Length && i < stock.Count; i++)
        {
            if (!_spare[i])
            {
                continue;
            }

            var use = measure?.UseOf(stock[i].Wcid) ?? 0;
            var keep = SpareKeep(stock[i], use, measure?.Minutes ?? 0);
            var was = _lines[i].Keep;
            if (RaiseSpare(i, keep))
            {
                said.Add(string.Create(CultureInfo.InvariantCulture, $"stock: spare {stock[i].Name} ({stock[i].Wcid}): the profile keeps {stock[i].Keep} on its own lines (trip {stock[i].TripUnder}, stop {stock[i].StopUnder}), so one burn would call a trip; keep {was} -> {keep}: its line {Math.Max(stock[i].TripUnder, stock[i].StopUnder)} plus the larger of one burn ({OneBurn}) and {PackBudgetRule.SupplyMinutes:0} min of her use ({use} in {measure?.Minutes ?? 0:0.0} min) (m6-spare-burn)"));
            }
        }

        return said;
    }

    /// <summary>
    /// States on these counters every spare keep <paramref name="from"/> was sized to (<see cref="SizeSpares"/>), so a reading twin built or kept beside the deciding set judges the same keeps. The raise is a maximum, so stating the
    /// highest keep once leaves what stating each keep in turn would.
    /// </summary>
    /// <param name="from">The counters over the same ground whose spare keeps stand.</param>
    internal void TakeSpares(LogisticsCounters from)
    {
        ArgumentNullException.ThrowIfNull(from);
        for (var i = 0; i < _lines.Length && i < from._spareKeep.Length; i++)
        {
            if (_spare[i])
            {
                RaiseSpare(i, from._spareKeep[i]);
            }
        }
    }

    /// <summary>A spare's keep raised to <paramref name="keep"/> (never lowered; the buff plan's raise stands over it, and the spare's keep is what the line returns to when the plan leaves it). True when the line's keep rose.</summary>
    private bool RaiseSpare(int i, int keep)
    {
        _spareKeep[i] = Math.Max(_spareKeep[i], keep);
        if (_keepBeforePlan[i] > 0)
        {
            _keepBeforePlan[i] = Math.Max(_keepBeforePlan[i], keep);
        }

        if (keep <= _lines[i].Keep)
        {
            return false;
        }

        _lines[i] = _lines[i] with { Keep = keep };
        return true;
    }

    /// <summary>M6 7 AT: the noted components that no stock line of the ground carries (a trip cannot pay that pass: <c>TODO(m6-component-unstocked)</c>, named by the caller), by weenie class id.</summary>
    public IEnumerable<uint> UnstockedNeeds() => _needs.Wcids.Where(w => !_lines.Any(l => l.Wcid == w));

    private static LogisticsVerdict Unread(LogisticsCause cause, int held) => new(LogisticsKind.Unread, cause, null, held, 0, 0, 0);

    /// <summary>Adds the stacks of the stock wares among <paramref name="entries"/> to the counts; returns how many entries have no description yet.</summary>
    private int CountPack(GameState state, IReadOnlyList<InventoryEntry> entries)
    {
        var unsettled = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            if (!state.Objects.TryGet(entries[i].Guid, out var item))
            {
                unsettled++;
                continue;
            }

            var wcid = item.Weenie.WeenieClassId;
            if (_fociWcids.Contains(wcid))
            {
                _fociHeld.Add(wcid);
            }

            _remedies?.Count(state, item);
            for (var line = 0; line < _lines.Length; line++)
            {
                if (_lines[line].Wcid == wcid)
                {
                    _held[line] += StackOf(state, item);
                    break;
                }
            }
        }

        return unsettled;
    }

    /// <summary>The stack of a held item: the server's last SetStackSize, else the weenie description's, else 1.</summary>
    private static int StackOf(GameState state, WorldObject item)
    {
        if (state.Self.Inventory.TryGetStack(item.Guid, out var size, out _))
        {
            return (int)Math.Min(size, int.MaxValue);
        }

        return item.Weenie.StackSize is { } stack ? (int)Math.Min(stack, int.MaxValue) : 1;
    }
}
