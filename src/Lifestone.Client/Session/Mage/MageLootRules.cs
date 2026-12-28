using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using System.Globalization;

namespace Lifestone.Client.Session.Mage;

/// <summary>Why the mage's loot rule kept an item of a corpse, or left it (<see cref="MageLootPlan.VerdictOf"/>).</summary>
public enum MageLootVerdict
{
    /// <summary>Kept: the item's value per burden is at or over the floor and it fits the load line and the pack's free slots.</summary>
    Keep,

    /// <summary>Kept: pyreals are always taken, whatever the floor and the bounds.</summary>
    Pyreals,

    /// <summary>Left: no Value in the description or in an appraisal (<c>TODO(m5-loot-value-unknown)</c>); the item counts as worth nothing.</summary>
    ValueUnknown,

    /// <summary>Left: the value (or the value per burden) is under the floor.</summary>
    ValuePerBurden,

    /// <summary>Left: taking it would carry the burden over the load line.</summary>
    Load,

    /// <summary>Left (M5 7 F28): the value per burden reaches the floor, but the item's type is one no vendor of the ground buys, so it cannot be sold (<see cref="MageLootThresholds.SellableItemTypes"/>).</summary>
    NotSold,

    /// <summary>Left: the main pack has no free slot for it (counting the slots already planned and the ones kept free).</summary>
    Slots,

    /// <summary>Left: the player already holds the item.</summary>
    AlreadyHeld,

    /// <summary>Left: the corpse is the player's own, which is the death handler's.</summary>
    OwnCorpse,

    /// <summary>Left (M5 7 F29, D96, the owner's point that weight is bad): the item alone is heavier than the per-item burden cap (<see cref="MageLootThresholds.MaxItemBurden"/>), whatever its value.</summary>
    TooHeavy,

    /// <summary>Left (M5 7 F29, D96): the value per burden reaches the floor, but the payout (the Value times the best buyer's BuyPrice) is under <see cref="MageLootThresholds.MinPayout"/>.</summary>
    Payout,

    /// <summary>Kept (M5 7 F30, the owner): a caster with a War Magic bonus at the profile's floor or a piece with a cantrip the mage wants (<see cref="KeepAsideRule"/>), whatever the value, burden and payout floors say; "worth a look", and never sold.</summary>
    KeepAside,

    /// <summary>Kept (M5 7 S2b, D125): a mana stone, empty or charged, while the kit holds fewer than its stone target (<see cref="ItemManaKeeper.StoneTarget"/>), whatever the value, burden and payout floors say; it goes to the kit pack.</summary>
    KitStone,

    /// <summary>Left (the owner's ruling of 2026-11-26): a mana stone while the kit already holds its <see cref="ItemManaKeeper.StoneTarget"/>, whatever its value; a quest's want is not left by it.</summary>
    StoneKeepFull,

    /// <summary>The mage is already carrying a batch of this colour for the next review.</summary>
    SigilReviewFull,

    /// <summary>
    /// Left (M5 7 D149, the owner's rule: only wearable upgrades; amends F30): the keep-aside rule matched the item, but it is heavier than <see cref="MageLootThresholds.MaxItemBurden"/> and the self-equip judge
    /// (<see cref="SelfEquipJudge"/>) does not rate it a wearable upgrade (<see cref="SelfEquipChoice.IsUpgrade"/>): a requirement unmet, no free slot (the robe's coverage counted, D129), its cantrips worn already, or no gain.
    /// </summary>
    HeavyNotUpgrade,

    /// <summary>
    /// Left (M6 sprint, <c>m6-loot-next-drop</c>; session.md section 145): plain sell loot that fits, but the corpse shows the room is short and, taken, it would rank first in the swap's own drop order among the sell loot she would
    /// carry: the next better find would drop it (<see cref="MageLootRules.Plan"/>, <see cref="MageLootPlan.NextDropWhy"/>). Run 11 took and dropped 74 such items, each the next drop after its own pick-up.
    /// </summary>
    NextDrop,

    /// <summary>
    /// Left (M6 sprint, <c>m6-loot-drinks-ditched</c>; the owner's ruling of 2026-11-22; docs/session.md section 191): a drink she uses (<c>DrinkDitch.IsDrink</c>) while the stamina dance covers her mana (<c>DrinkDitch.Now</c>, read by
    /// the caller and given to <see cref="MageLootRules.Plan"/>): no drink is bought or kept then, so none is picked up. A quest's want is not left by it. When the dance stops covering her the caller gives no reading and the drinks go by the
    /// value rules again.
    /// </summary>
    Ditched,

    /// <summary>
    /// Left (M6 sprint, <c>m6-loot-potions-unused</c>; the owner's ruling of 2026-11-22: drinks are never looted to sell, they are not worth it; docs/session.md section 191): a potion (<see cref="MageLootItem.Potion"/>) that is no drink she
    /// uses (<c>DrinkDitch.IsDrink</c> false: no path of hers drinks it), whatever its value. A quest's want is not left by it. The drinks she uses go by <see cref="Ditched"/> and the value rules.
    /// </summary>
    PotionUnused,

    /// <summary>
    /// Left (the owner's ruling of 2026-11-22: a piece that needs a defence skill is never picked up): a wearable or caster whose wield or activation requirement names Melee, Missile or Magic Defense
    /// (<see cref="MageLootItem.DefenceSkill"/>, <see cref="KeepAsideRule.DefenceSkillNeeded"/>), whatever its value or cantrips. A quest's want is not left by it.
    /// </summary>
    DefenceSkill,

    /// <summary>Left (the owner's ruling of 2026-12-12): a scroll whose spell's school is not trained (<see cref="MageLootItem.UntrainedScroll"/>), whatever its value. A quest's want is not left by it.</summary>
    UntrainedScroll,

    /// <summary>Kept: a rare find (<see cref="RareItems"/>), whatever any floor or line says.</summary>
    Rare,

    /// <summary>Kept: an item of a salvage material she is short of, at or over its workmanship line, whatever the value floors say (docs/autopilot-rules.md, "Salvage"); it is salvaged, not sold.</summary>
    Salvage,

    /// <summary>Left: a coin pile under <see cref="MageLootThresholds.SmallestCoinPile"/> (her settings file's <c>smallest_coin_pile</c>): its pick-up earns less a second than the hunt (docs/autopilot-rules.md, "Small coin piles").</summary>
    SmallCoinPile,
}

/// <summary>
/// The numbers of the mage's loot rule (M5 item 3 m2, D46): options of the run, never a dungeon's constants. The floor and the load line start at Lifestone's own values and are set from the measured loot value of a ground
/// (<c>m5-den-loot-value</c>) and, for the load line, from the ground's supplies section (the burden line, m5-plan.md section 4.5 m0) when the autopilot sets them.
/// </summary>
public sealed record MageLootThresholds
{
    /// <summary>The default floor: one pyreal of value for each unit of burden, the floor of a ground with no <c>[Loot]</c> line. Lifestone's own start value, not a game fact.</summary>
    public const double DefaultMinValuePerBurden = 1.0;

    /// <summary>The default load line: the whole capacity the inventory page reads (the share of it the burden may reach with the item taken, in percent; 0 is no limit).</summary>
    public const int DefaultLoadLinePercent = 100;

    /// <summary>
    /// M6 14 pit-hold: the highest load line on a ground with jumps (<see cref="Lifestone.Client.Session.Grounds.HuntingGround.Jumps"/>): 100%. Retail's load modifier is 1 up to a load of 1.0 and falls as 2 - load past it
    /// (<c>EncumbranceSystem::LoadMod</c>, 11.6096 0x004FD810), and it scales both the run rate and the jump's height (<c>MovementSystem::GetRunRate</c> 0x006B1820, <c>GetJumpHeight</c> 0x006B1880), so up to 100% the flight the
    /// runner checks against a jump's need is her whole one, and past it the flight falls about as the load's 1.5th power: Qwinnie's buffed 11.54 m (Run 103, Jump 178) falls under the Abode's need of 10.75 m at about 107%
    /// (<see cref="Lifestone.Client.Movement.Routes.JumpReach.FlightMetres(int, int, float)"/>). The loot never carries her past it there.
    /// </summary>
    public const int JumpLoadLinePercent = 100;

    /// <summary>The default for the slots kept free in the main pack: none.</summary>
    public const int DefaultSlotsKeptFree = 0;

    /// <summary>
    /// M6 14 pit-hold: <paramref name="loadLinePercent"/> held to <see cref="JumpLoadLinePercent"/> on a ground with jumps (0, no limit, becomes the jump line too); unchanged on any other ground.
    /// </summary>
    /// <param name="loadLinePercent">The load line before the jumps (0: no limit).</param>
    /// <param name="hasJumps">True when the ground's walk takes a running jump.</param>
    public static int JumpCapped(int loadLinePercent, bool hasJumps) =>
        hasJumps && (loadLinePercent == 0 || loadLinePercent > JumpLoadLinePercent) ? JumpLoadLinePercent : loadLinePercent;

    /// <summary>
    /// M6 14 pit-hold: the load line the fight's loot keeps under on <paramref name="ground"/> with the run's thresholds at their defaults: the ground's <c>loot.load_line_percent</c> when it names one, else
    /// <see cref="DefaultLoadLinePercent"/>, held to <see cref="JumpLoadLinePercent"/> on a ground with jumps (<c>FightOptions.EffectiveLootThresholds</c>' rule, for the audit's line).
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="trip">True: the buy's and the trip's line instead: the loot's named line, else the ground's <c>burden_trip_percent</c>, and no jump cap (the loot line is held to 100 on a ground with jumps, the buy is not).</param>
    public static int LoadLineOf(Lifestone.Client.Session.Grounds.HuntingGround ground, bool trip = false)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (trip)
        {
            return ground.Loot is { LoadLinePercent: > 0 } loot ? loot.LoadLinePercent : ground.Supplies.BurdenTripPercent;
        }

        return JumpCapped(ground.Loot is { LoadLinePercent: > 0 } named ? named.LoadLinePercent : DefaultLoadLinePercent, ground.Jumps.Count > 0);
    }

    /// <summary>The least value per burden unit an item must have to be kept (pyreals excepted); a <c>[Loot]</c> line sets it to 0 (<see cref="LootFloors.Apply"/>).</summary>
    public double MinValuePerBurden { get; init; } = DefaultMinValuePerBurden;

    /// <summary>The least payout a burden unit an item must fetch (<see cref="PayoutOf"/> over its burden); 0 is off. Set by a <c>[Loot]</c> line (<see cref="LootFloors.Apply"/>).</summary>
    public double MinPayoutPerBurden { get; init; }

    /// <summary>The smallest coin pile taken, in pyreals; a pile under it is left (<see cref="MageLootVerdict.SmallCoinPile"/>). 0 takes every pile.</summary>
    public long SmallestCoinPile { get; init; }

    /// <summary>The <see cref="SmallestCoinPile"/> of <c>smallest_coin_pile = off</c>: every coin pile is left.</summary>
    public const long NoCoin = long.MaxValue;

    /// <summary>The <c>[Loot]</c> line in force (<see cref="LootFloors.Apply"/>), or null: the log names it beside the floors it set.</summary>
    public LootFloorInForce? OwnerFloor { get; init; }

    /// <summary>
    /// M5 7 F28 (D95): the item types the ground's vendors buy (<see cref="Lifestone.Client.Session.Grounds.HuntingGround.SellableItemTypes"/>); an item whose type has no bit in it is left (<see cref="MageLootVerdict.NotSold"/>). 0, the default, is
    /// unrestricted: nothing is known of what sells.
    /// </summary>
    public uint SellableItemTypes { get; init; }

    /// <summary>M5 7 F29 (D96): the least payout (<c>max(1, floor(rate x Value + 0.1))</c> at the best buyer of the item's type) an item must fetch; 0 is off.</summary>
    public long MinPayout { get; init; }

    /// <summary>M5 7 F29 (D96): the heaviest single item kept, whatever its value; 0 is off.</summary>
    public int MaxItemBurden { get; init; }

    /// <summary>M5 7 F29 (D96): the ground's vendors as (mask, rate) pairs, which price an item at its best buyer; empty reads a rate of 1 (the whole Value).</summary>
    public IReadOnlyList<LootBuyer> Buyers { get; init; } = [];

    /// <summary>The best buyer's rate for an item of type <paramref name="itemType"/>: the highest BuyPrice among the buyers whose mask has a bit of it; 1 when no buyer is listed; 0 when some are listed and none buys the type.</summary>
    /// <param name="itemType">The item's ItemType.</param>
    public double BestRate(uint itemType)
    {
        if (Buyers.Count == 0)
        {
            return 1.0;
        }

        var best = 0.0;
        for (var i = 0; i < Buyers.Count; i++)
        {
            if ((Buyers[i].ItemTypes & itemType) != 0 && Buyers[i].Rate > best)
            {
                best = Buyers[i].Rate;
            }
        }

        return best;
    }

    /// <summary>What the best buyer pays for an item of type <paramref name="itemType"/> whose whole stack is worth <paramref name="value"/>: ACE's <c>max(1, floor(rate x Value + 0.1))</c> (Vendor.cs 591-598 @95ef426d); 0 when no buyer takes the type.</summary>
    /// <param name="itemType">The item's ItemType.</param>
    /// <param name="value">The stack's Value.</param>
    public long PayoutOf(uint itemType, long value)
    {
        var rate = BestRate(itemType);
        return rate <= 0 ? 0 : Math.Max(1, (long)Math.Floor((rate * value) + 0.1));
    }

    /// <summary>The share of the capacity the burden may reach with an item taken, in percent (the load line); 0 for no limit.</summary>
    public int LoadLinePercent { get; init; } = DefaultLoadLinePercent;

    /// <summary>
    /// The main pack's slots left empty for the finds that matter (the owner, 2026-12-09): only plain sell loot is bound by them (<see cref="MageLootRules.HoldsReserve"/>); coin, the kept-aside finds and the kit's mana stones
    /// may use them. The settings file's <c>pack_slots_kept_free</c> carries the figure.
    /// </summary>
    public int SlotsKeptFree { get; init; } = DefaultSlotsKeptFree;

    /// <summary>
    /// M6 sprint (<c>m6-loot-next-drop</c>; session.md section 145): true (the default) when the plan leaves the plain sell loot the swap would drop next (<see cref="MageLootVerdict.NextDrop"/>); false takes it as before the rule, so the
    /// tests can show what the rule changes.
    /// </summary>
    public bool NextDropCheck { get; init; } = true;

    /// <summary>M5 7 F30: the keep-aside rule (the ground's <c>loot.keep_aside</c> block), or null for none.</summary>
    public KeepAsideRule? KeepAside { get; init; }

    /// <summary>
    /// M6 item 1's scroll keep rule (the hook item 2 lands for it): the reason a found scroll is kept to be read, or null when it is not.
    /// A reason is the <see cref="MageLootVerdict.KeepAside"/> verdict, so the sale never sells it; null keeps no scroll.
    /// </summary>
    public Func<WorldObject, string?>? KeepScroll { get; init; }

    /// <summary>The owner's ruling of 2026-12-12: why a scroll is not picked up for lack of the school's training (<see cref="CarriedScrolls.UntrainedReason(WorldObject, PlayerQualities, IReadOnlyDictionary{uint, Lifestone.Data.Magic.SpellInfo})"/>), or null; read at each corpse's plan.</summary>
    public Func<WorldObject, string?>? UntrainedScroll { get; init; }

    /// <summary>The thresholds in one phrase, for the log.</summary>
    public override string ToString() => string.Create(
        CultureInfo.InvariantCulture,
        $"{(OwnerFloor is { } owner ? owner + ", " : string.Empty)}value per burden at least {MinValuePerBurden:0.##}{(MinPayout > 0 ? $", payout at least {MinPayout}" : string.Empty)}{(MinPayoutPerBurden > 0 ? $", payout per burden at least {MinPayoutPerBurden:0.##}" : string.Empty)}{(SmallestCoinPile > 0 ? $", coin piles from {SmallestCoinPile}" : string.Empty)}{(MaxItemBurden > 0 ? $", no item over {MaxItemBurden} burden" : string.Empty)}{(SellableItemTypes == 0 ? string.Empty : $", types sold here 0x{SellableItemTypes:X}")}, load line {(LoadLinePercent == 0 ? "unlimited" : LoadLinePercent + "% of the capacity")}, {SlotsKeptFree} slot(s) kept free");
}

/// <summary>One item of a corpse as the rule sees it: what the description (or an appraisal) said of it.</summary>
/// <param name="Guid">The item's object id.</param>
/// <param name="Name">The item's name, for the log.</param>
/// <param name="ItemType">The item type bits.</param>
/// <param name="Value">The pyreal value of the whole stack, or null when neither the description nor an appraisal gave one.</param>
/// <param name="Burden">The burden of the whole stack (0 when none was sent).</param>
/// <param name="Held">True when the player already holds the item.</param>
/// <param name="KeepAside">M5 7 F30: why the keep-aside rule keeps the item (its bonus or cantrips), or null when it does not.</param>
/// <param name="Wcid">M5 7 D121: the item's weenie class id, which the pack layout's rules read (a stock line, a kit line); 0 when not known.</param>
/// <param name="Gear">The wear decision for an appraised caster or wearable, including swaps that wait for town.</param>
/// <param name="Look">M6 14 (<c>m6-lore-cantrips</c>): true when <paramref name="KeepAside"/> is the keep-aside rule's own match (a wand's bonus, a great cantrip): the soak line's <c>worth_a_look=</c> counts these alone, not a scroll the scroll rule keeps or a quest's want.</param>
/// <param name="GreatCantrip">
/// M6 14 keep every great cantrip (the owner, 2026-11-15): true when the keep-aside rule's match casts one of its cantrips at Major or above (<see cref="KeepAsideRule.GreatCantrips"/>; M6 14 useful cantrips, the owner 2026-11-16: a useful
/// one, <see cref="CantripJudge"/>, the same predicate as <see cref="CantripRoom.IsUsefulGreatPiece(GameState, uint, Func{uint, string}, CantripPlan, Action{string}, string)"/>): the piece outranks every piece of sell loot, the heavy rule
/// never leaves it, and the plan makes room for it from the sell loot she carries (<see cref="MageLootRules.Plan"/>). A wand kept for its War Magic bonus alone is not one.
/// </param>
/// <param name="Potion">M6 sprint (<c>m6-loot-potions-unused</c>): true for a potion as its description shows it (<see cref="MageLootRules.IsPotion"/>: ACE's consumable flag and the Misc item type).</param>
/// <param name="DefenceSkill">The owner's ruling of 2026-11-22: the defence skill the appraisal says the piece needs (<see cref="KeepAsideRule.DefenceSkillNeeded"/>), or null: such a piece is never picked up (<see cref="MageLootVerdict.DefenceSkill"/>).</param>
/// <param name="UntrainedScroll">The owner's ruling of 2026-12-12: why the item is a scroll of an untrained school, or null: it is never picked up (<see cref="MageLootVerdict.UntrainedScroll"/>).</param>
/// <param name="StackSize">How many the stack holds (0 when not read: it takes a slot).</param>
/// <param name="MergeInto">The held stack of its weenie class with room for all of it, or 0 (<see cref="MageLootRules.WithMergeRoom"/>).</param>
/// <param name="Rare">True for a rare find (<see cref="RareItems"/>): always taken.</param>
/// <param name="Salvage">What her salvage asks of it (<see cref="MageLootRules.WithPackMarks"/>): <see cref="SalvageMode.On"/> takes it whatever the value floors say; <see cref="SalvageMode.Report"/> only says it would.</param>
/// <param name="Heals">True for a kit or a drink a swordsman takes for himself (<see cref="RemedyLines.Wants"/>): no floor leaves it, and it is ranked before plain loot.</param>
/// <param name="MergeRoom">That stack's room read at the plan; pick-ups of one target use it up in the plan's order (<see cref="MergeLedger"/>).</param>
/// <param name="Cantrips">The grade of the cantrips the piece casts, any tier (<see cref="CantripGrade"/>; none for plain loot): no floor leaves it, it is ranked before plain loot, and its room is made from plain loot, then from carried pieces of a
/// lower grade (<see cref="MageLootRules.Plan"/>).</param>
public readonly record struct MageLootItem(uint Guid, string Name, uint ItemType, long? Value, long Burden, bool Held = false, string? KeepAside = null, uint Wcid = 0, SelfEquipChoice? Gear = null, bool Look = false, bool GreatCantrip = false, bool Potion = false, string? DefenceSkill = null, CantripGrade Cantrips = default, string? UntrainedScroll = null, int StackSize = 0, uint MergeInto = 0, long MergeRoom = 0, bool Rare = false, SalvageMode Salvage = SalvageMode.Off, bool Heals = false)
{
    /// <summary>True when the pick-up joins a held stack that has room for all of it (<see cref="MageLootRules.WithMergeRoom"/>): it then takes no main-pack slot once merged (<see cref="StackMerge.TryPlanWhole"/>).</summary>
    public bool MergesIntoHeld => MergeInto != 0 && StackSize > 0;

    internal bool SigilReviewFull { get; init; }

    /// <summary>True for money (pyreals): the rule always takes it.</summary>
    public bool IsMoney => (ItemType & SellRules.ItemTypeMoney) != 0;

    /// <summary>M6 14 (<c>m6-lore-cantrips</c>): true for a find the self-equip judge would put on (a wear in a free slot, a swap for the held caster, a replace of a worn piece): ranked first with the keep-aside finds.</summary>
    public bool IsWearUpgrade => Gear is { IsUpgrade: true };

    /// <summary>The value per burden unit: infinite for a weightless item with a value, 0 for one without.</summary>
    public double ValuePerBurden => Value is not > 0 ? 0 : Burden <= 0 ? double.PositiveInfinity : (double)Value.Value / Burden;
}

/// <summary>
/// The mage's loot rule (M5 item 3 m2; DoD 6): which items of a creature's corpse the mage keeps, ranked by value per burden and bounded by the load line (the capacity the inventory page reads, as
/// <see cref="LootRules"/> reads it) and the main pack's free slots. Pure: it decides from a list of <see cref="MageLootItem"/> and the numbers of the load, touches no session and allocates once per plan.
/// </summary>
/// <remarks>
/// <para><b>The order.</b> Pyreals first, always taken (no floor, no bound: money is weightless to the rule) unless the pile is under <see cref="MageLootThresholds.SmallestCoinPile"/>. Then the items whose value per burden reaches the floor (<see cref="MageLootThresholds.MinValuePerBurden"/>), the
/// highest ratio first (a tie goes to the greater value, then to the corpse's order); each is kept while it fits under the load line and a free slot remains, else it is left with the reason, and a lighter item further down the list
/// may still fit. A weightless item with a value is the best ratio.</para>
/// <para><b>The value.</b> The description's <c>Value</c> when it has one, else an appraisal's (session.md section 38, <see cref="ValueOf"/>); with neither the item is worth nothing to the rule and is left as
/// <see cref="MageLootVerdict.ValueUnknown"/> (<c>TODO(m5-loot-value-unknown)</c>, named once by the caller). ACE's own <c>wo.Value ?? 0</c> reads the same.</para>
/// <para><b>The swap's next drop</b> (M6 sprint, <c>m6-loot-next-drop</c>, session.md section 145). The take reads the swap's own drop order: when the corpse shows the room is short (a find met the load line or found no slot, or after
/// the plan no slot or less room than the find's own burden is left), a find of plain sell loot that would rank first in that order among the sell loot she would carry is left (<see cref="MageLootVerdict.NextDrop"/>), and so is the
/// swap that would make it so; the fit runs again without it. Great cantrips, quest wants, kit stones, keep-asides and wear upgrades are never left by it.</para>
/// <para><b>The own corpse.</b> A corpse named for the player itself (<c>Corpse of &lt;name&gt;</c>) is never looted by this rule: it is the death handler's, which takes everything and walks the trip (m5-plan.md section 4.5 d1).</para>
/// <para><b>Retail and ACE.</b> Nothing here is retail's: the choice of what to pick up is the player's. The load is the inventory page's (<c>gmBackpackUI::SetLoadLevel</c> 11.6096 0x004A7210, <c>CACQualities::InqLoad</c> 0x0058FF60) and the
/// main pack's 102 slots are ACE's human weenie (<c>Container.cs</c> 527 @95ef426d, <see cref="GearKit.PackCapacity"/>).</para>
/// </remarks>
public sealed class MageLootRules
{
    /// <summary>The name <c>TODO(m5-loot-value-unknown)</c> carries in the log: an item whose Value is in neither the description nor an appraisal.</summary>
    public const string ValueUnknownTodo = "TODO(m5-loot-value-unknown)";

    private readonly IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo>? _spells;

    /// <summary>The thresholds in force.</summary>
    public MageLootThresholds Thresholds { get; }

    /// <summary>The name of a spell id from the SpellTable, or null.</summary>
    /// <param name="id">The spell id.</param>
    public string? SpellName(uint id) => _spells is not null && _spells.TryGetValue(id, out var info) ? info.Name : null;

    internal const double AppraiseSeconds = 5;

    internal static bool NeedsGearRead(GameState state, WorldObject item) =>
        (KeepAsideRule.NeedsAppraisal(item.ItemType) || RoleHands.ReadsFound(state, item)) && !state.Appraisals.TryGet(item.Guid, out _);

    /// <summary>One worn set per corpse. A quest and a hunt differ in their budgets, not in what fits her.</summary>
    internal List<MageLootItem> ReadCorpse(GameState state, ContainerView view, Func<SelfEquipJudge> judge, Action<WorldObject, Appraisal?, CantripJudge>? note = null)
    {
        var items = new List<MageLootItem>(view.Entries.Count);
        Dictionary<uint, int>? sigilRoom = null;
        var finds = new List<Scenarios.WrenCasters.Candidate>();
        var reserve = Scenarios.WrenCasters.Active(state);
        var cantrips = CantripJudge.Of(state);
        var skills = new QualitiesSkills(state.Self.Qualities);
        SelfEquipJudge? wear = null;
        IReadOnlyList<WornPiece>? worn = null;
        SelfEquipChoice Pick(GearCandidate candidate) => (wear ??= judge()).Judge(candidate, worn ??= SelfEquipJudge.Worn(state), skills);
        foreach (var entry in view.Entries)
        {
            if (entry.Resolved && state.Objects.TryGet(entry.Guid, out var item))
            {
                var read = state.Appraisals.TryGet(entry.Guid, out var appraisal) ? appraisal : null;
                var cloak = state.Policy.WarLadder && item.Weenie.ValidLocations == GrowingEquipment.CloakSlot;
                var loot = ItemFor(item, read, state.Self.Inventory.Find(entry.Guid).Held, cloak ? null : Pick, cantrips);
                if (!loot.Held && !loot.Rare && state.Policy.WarLadder
                    && GrowingEquipment.SigilSlotFor(loot.Wcid) is > 0 and var slot)
                {
                    sigilRoom ??= [];
                    if (!sigilRoom.TryGetValue(slot, out var left))
                        left = GrowingEquipment.ReviewRoom(state, slot);
                    loot = loot with { SigilReviewFull = left <= 0 };
                    sigilRoom[slot] = left - 1;
                }
                if (!loot.Held && state.Policy.WarLadder && loot.KeepAside is null)
                {
                    if (MageResearch.KeepReason(loot.Wcid) is { } research)
                        loot = loot with { KeepAside = research };
                    else if (Quests.MageMilestones.Reserves.Contains(loot.Wcid))
                        loot = loot with { KeepAside = "mage quest or growing equipment" };
                    else if (GrowingEquipment.KeepsCloak(state, item))
                        loot = loot with { KeepAside = "combat cloak", Look = true };
                }
                if (reserve && !loot.Held && Scenarios.WrenCasters.Read(state, item, read) is { } candidate)
                    finds.Add(candidate);
                if (!loot.Held && read != null && Scenarios.WrenArmor.Wanted(state, item, read))
                    loot = Scenarios.WrenArmor.Mark(loot, read);
                if (!loot.Held && RoleHands.JudgeFound(state, item, read) is { } hands)
                {
                    // the hands' word stands alone: a great cantrip on a shield they leave is not worth a look
                    loot = loot with { Gear = hands, KeepAside = loot.Look ? null : loot.KeepAside, Look = false, GreatCantrip = false, Cantrips = default };
                }

                items.Add(loot);
                note?.Invoke(item, read, cantrips);
            }
        }

        if (finds.Count > 0)
        {
            var winners = Scenarios.WrenCasters.Shortlist(state, finds).ToDictionary(c => c.Id);
            for (var i = 0; i < items.Count; i++)
            {
                var loot = items[i];
                if (loot.Held || !winners.TryGetValue(loot.Guid, out var pick)) continue;
                var reason = pick.Element == Scenarios.WrenCasters.Bludgeon ? BludgeonReserve : FireReserve;
                items[i] = loot with { KeepAside = loot.KeepAside ?? reason, Look = true };
            }
        }
        return WithPackMarks(items, state);
    }

    internal const string BludgeonReserve = "Wren: Bludgeon Rending";
    internal const string FireReserve = "Wren: Fire Rending";

    /// <summary>A rule.</summary>
    /// <param name="thresholds">The thresholds, or null for the defaults.</param>
    /// <param name="spells">The SpellTable's spells, which name the spells of an appraisal for the keep-aside rule (M5 7 F30); null names none, so no cantrip matches.</param>
    public MageLootRules(MageLootThresholds? thresholds = null, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo>? spells = null)
    {
        _spells = spells;
        Thresholds = thresholds ?? new MageLootThresholds();
        ArgumentOutOfRangeException.ThrowIfNegative(Thresholds.MinValuePerBurden);
        ArgumentOutOfRangeException.ThrowIfNegative(Thresholds.LoadLinePercent);
        ArgumentOutOfRangeException.ThrowIfNegative(Thresholds.SlotsKeptFree);
        ArgumentOutOfRangeException.ThrowIfNegative(Thresholds.MinPayout);
        ArgumentOutOfRangeException.ThrowIfNegative(Thresholds.MaxItemBurden);
    }

    /// <summary>The same rule with <paramref name="slots"/> kept free (the settings file's <c>pack_slots_kept_free</c>); itself when null or unchanged.</summary>
    /// <param name="slots">The slots kept free, or null for the thresholds' own.</param>
    public MageLootRules WithSlotsKeptFree(int? slots) => slots is not { } n || n == Thresholds.SlotsKeptFree ? this : new MageLootRules(Thresholds with { SlotsKeptFree = n }, _spells);

    /// <summary>
    /// True when the slots kept free (<see cref="MageLootThresholds.SlotsKeptFree"/>) bind the item: plain sell loot (ranked loot, graded cantrip pieces, the value and load picks). Coin, the kit's mana stones, the kept-aside finds
    /// (learnable scrolls, great cantrips, a quest's wants) and the wear upgrades may use them.
    /// </summary>
    /// <param name="item">The corpse's item.</param>
    /// <param name="kitStone">True when the plan keeps it as a stone for the kit.</param>
    public static bool HoldsReserve(in MageLootItem item, bool kitStone) => !kitStone && !item.Heals && !item.IsMoney && !item.Rare && item.KeepAside is null && !item.IsWearUpgrade && !item.GreatCantrip && !IsQuestWant(item);

    /// <summary>
    /// The sell loot to drop so that <paramref name="wanted"/> main-pack slots are free: the swap's own order where the slots bind (<see cref="MakeRoom"/>: the lowest value first, a tie to the lower value per burden), as many as
    /// the sell loot allows when it cannot make all. Empty when the slots are free already. Kit, components, quest items and keepers are not in <paramref name="sellLoot"/> (<see cref="CantripRoom.SellLoot"/>).
    /// </summary>
    /// <param name="sellLoot">The sell loot she carries in her main pack, or null for none.</param>
    /// <param name="freeSlots">The main-pack slots free now.</param>
    /// <param name="wanted">The slots to have free.</param>
    /// <param name="dropped">The guids already chosen to drop, or null.</param>
    public static List<CarriedLoot> SlotDrops(IReadOnlyList<CarriedLoot>? sellLoot, int freeSlots, int wanted, HashSet<uint>? dropped = null)
    {
        var slot = new MageLootItem(0, "a free slot", 0, 0, 0);
        for (var target = wanted; target > freeSlots; target--)
        {
            if (MakeRoom(slot, true, 0, freeSlots, 0, 0, sellLoot, dropped ?? [], out var picked, out _, belowValue: long.MaxValue - 1, reserve: target - 1))
            {
                return picked;
            }
        }

        return [];
    }

    /// <summary>The same rule with <paramref name="floors"/> laid over its figures (<see cref="LootFloors.Apply"/>, the one place a <c>[Loot]</c> line becomes figures); itself when nothing changes.</summary>
    /// <param name="floors">Her settings file's <c>[Loot]</c> section.</param>
    /// <param name="ground">The ground's key.</param>
    /// <param name="selfBuffs">True once she no longer visits the buff bot for buffs (<see cref="BuffBotCover.SelfBuffs"/>, read live).</param>
    public MageLootRules WithFloors(LootFloors floors, string? ground, bool selfBuffs)
    {
        ArgumentNullException.ThrowIfNull(floors);
        var laid = floors.Apply(Thresholds, ground, selfBuffs);
        return laid == Thresholds ? this : new MageLootRules(laid, _spells);
    }

    // Resolve each corpse against the current profile, level and buff mode. The quest may have
    // steered the climber away from the normal rung, even when this is an open-ended fight.
    internal MageLootRules WithLiveFloors(GameState state, string? ground, bool quest, LootFloors? fallback = null)
    {
        if ((state.Policy.LootFloors ?? fallback) is not { } floors)
        {
            return this;
        }

        var selfBuffs = BuffBotCover.For(state).SelfBuffs;
        if (quest && state.Policy.PlaysLadder && floors.LineFor(ground) is null && state.Self.Qualities.Level is > 0 and var level)
        {
            var ladder = LadderLoader.For(state.Policy.Role);
            var home = ladder.RungFor(Math.Min(level, ladder.TopLevel)).GroundKey;
            if (home is not null && floors.Grounds.ContainsKey(home))
            {
                // Some quest profiles (e.g. Dryreach) leave selling to the normal town trip.
                // Price those at the rung's buyers instead of assuming a full face-value payout.
                var basis = (ground is null || Thresholds.Buyers.Count == 0) && GroundCatalog.TryGet(home) is { } hunt
                    ? Thresholds with { Buyers = hunt.LootBuyers } : Thresholds;
                return new MageLootRules(floors.Apply(basis, home, selfBuffs), _spells);
            }
        }

        return WithFloors(floors, ground, selfBuffs);
    }

    /// <summary>Only ordinary sale loot must pay its share of the remaining budget.
    /// Start from the configured thresholds each time the pack changes.</summary>
    internal MageLootRules WithCashTarget(long shortfall, int freeBurden)
    {
        if (shortfall <= 0 || freeBurden <= 0)
        {
            return this;
        }

        var needed = (double)shortfall / freeBurden;
        return needed <= Thresholds.MinPayoutPerBurden
            ? this
            : new MageLootRules(Thresholds with { MinPayoutPerBurden = needed }, _spells);
    }

    /// <summary>True when some vendor of the ground buys the item's type (or the ground's sellable types are not known, mask 0). Pyreals are not asked.</summary>
    /// <param name="item">The corpse's item.</param>
    public bool IsSoldHere(in MageLootItem item) => Thresholds.SellableItemTypes == 0 || (item.ItemType & Thresholds.SellableItemTypes) != 0;

    private const string CorpsePrefix = "Corpse of ";

    // ACE's Creature_Death.CreateCorpse: a creature with PropertyBool.TreasureCorpse (a wisp, a gout) leaves its corpse object named as a treasure pile.
    private const string TreasurePrefix = "Treasure of ";

    /// <summary>The name ACE gives most creatures' corpses: <c>Corpse of &lt;creature&gt;</c>. A search matches by <see cref="IsCorpseOf"/>.</summary>
    /// <param name="creatureName">The creature's name.</param>
    public static string CorpseNameOf(string creatureName) => CorpsePrefix + creatureName;

    /// <summary>The length of what stands before the creature's name in a corpse's or a treasure pile's name; 0 for any other name.</summary>
    /// <param name="objectName">The object's name.</param>
    public static int CorpsePrefixLength(string? objectName) =>
        objectName is null ? 0
        : objectName.StartsWith(CorpsePrefix, StringComparison.Ordinal) ? CorpsePrefix.Length
        : objectName.StartsWith(TreasurePrefix, StringComparison.Ordinal) ? TreasurePrefix.Length
        : 0;

    /// <summary>True when the name is that of what <paramref name="creatureName"/> leaves: its corpse or its treasure pile.</summary>
    /// <param name="objectName">The object's name.</param>
    /// <param name="creatureName">The creature's name.</param>
    public static bool IsCorpseOf(string? objectName, string creatureName) =>
        CorpsePrefixLength(objectName) is > 0 and var skip && objectName.AsSpan(skip).SequenceEqual(creatureName);

    /// <summary>True when the corpse is the player's own (named for the player): the death handler's, never this rule's.</summary>
    /// <param name="corpseName">The corpse's name.</param>
    /// <param name="playerName">The player's name.</param>
    public static bool IsOwnCorpse(string? corpseName, string? playerName) =>
        !string.IsNullOrEmpty(playerName) && string.Equals(corpseName, CorpseNameOf(playerName), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The value the rule reads: the description's <c>Value</c>, else the appraisal's (PropertyInt 19, session.md section 38; a not-found answer has none), else null.
    /// </summary>
    /// <param name="item">The item's world object.</param>
    /// <param name="appraisal">The appraisal the session holds of it, or null.</param>
    public static long? ValueOf(WorldObject item, Appraisal? appraisal)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Weenie.Value is { } described)
        {
            return described;
        }

        return appraisal is { IsNotFound: false, Value: { } appraised } ? appraised : null;
    }

    /// <summary>
    /// The CreateObject's ObjectDescriptionFlags bit of a consumable (<c>ObjectDescriptionFlag.Food</c> 0x8000, <c>ACE.Entity/Enum/ObjectDescriptionFlag.cs</c> 24 @95ef426d). ACE's <c>Food</c> object sets it on every weenie of
    /// WeenieType Food, potions and food alike (<c>Food.SetEphemeralValues</c>, <c>WorldObjects/Food.cs</c> 33-36), and the CreateObject writes it as it stands (<c>WorldObject_Networking.cs</c> 69-71).
    /// </summary>
    public const uint ConsumableFlag = 0x00008000;

    /// <summary>The ItemType of a potion: Misc (<c>ItemType.Misc</c> 0x80; food is <c>ItemType.Food</c> 0x20, <c>ACE.Entity/Enum/ItemType.cs</c> @95ef426d).</summary>
    public const uint PotionItemType = 0x80;

    /// <summary>
    /// M6 sprint (<c>m6-loot-potions-unused</c>, docs/session.md section 191): true for a potion as the client sees it: a consumable (<see cref="ConsumableFlag"/>) of the Misc item type (<see cref="PotionItemType"/>). The world
    /// database's consumables (WeenieType 18) of ItemType 128 are 52 weenies, every Health, Mana and Stamina potion, draught, tincture, elixir, tonic and philtre among them; 50 have the drink sound (UseSound, PropertyDataId 23,
    /// = 65, Drink1) and the other two are the black-market elixirs (38794, 38795), which name none (read-only SELECTs, 2026-11-22). Its use sound is what makes a consumable a drink in ACE (<c>Food.ActOnUse</c>), but it is no
    /// assessment property (<c>PropertyDataId.cs</c> 41 @95ef426d), so neither the CreateObject nor an appraisal sends it. A consumable of ItemType Food (0x20: 66 drinks such as Kumiss and Mead, 309 foods) cannot be told drink from
    /// food on the wire, and is left to the value rules.
    /// </summary>
    /// <param name="itemType">The item's ItemType.</param>
    /// <param name="descriptionFlags">Its CreateObject's ObjectDescriptionFlags.</param>
    public static bool IsPotion(uint itemType, uint descriptionFlags) => (descriptionFlags & ConsumableFlag) != 0 && (itemType & PotionItemType) != 0;

    /// <summary>
    /// The corpse's items with each stack that joins a held stack of its weenie class marked (<see cref="StackMerge.TryPlanWhole"/>, the looter's own merge rule): such a pick-up takes no main-pack slot after its merge. The one read the
    /// fight's corpse plan and the errand hunt's plan share.
    /// </summary>
    /// <param name="items">The corpse's items.</param>
    /// <param name="state">The read model.</param>
    public static List<MageLootItem> WithMergeRoom(IReadOnlyList<MageLootItem> items, GameState state)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(state);
        var marked = new List<MageLootItem>(items.Count);
        var scratch = new List<uint>();
        foreach (var item in items)
        {
            marked.Add(!item.Held && state.Objects.TryGet(item.Guid, out var world) && StackMerge.TryPlanWhole(state, world, scratch, out var target, out var size, out var room)
                ? item with { StackSize = size, MergeInto = target, MergeRoom = room }
                : item);
        }

        return marked;
    }

    /// <summary>
    /// The corpse's items marked by what her pack says of them: merge room (<see cref="WithMergeRoom"/>), what a swordsman heals with (<see cref="RemedyLines.Wants"/>) and what her salvage takes (<see cref="SalvageGoals.Takes"/>). The one read both corpse plans share.
    /// </summary>
    /// <param name="items">The corpse's items.</param>
    /// <param name="state">The read model.</param>
    public static List<MageLootItem> WithPackMarks(IReadOnlyList<MageLootItem> items, GameState state)
    {
        var marked = WithMergeRoom(items, state);
        if (state.Policy.Role.Remedies is not null && TripDesk.For(state).Remedies is { } lines)
        {
            for (var i = 0; i < marked.Count; i++)
            {
                marked[i] = marked[i] with { Heals = !marked[i].Held && state.Objects.TryGet(marked[i].Guid, out var on) && lines.Wants(state, on) };
            }
        }

        var goals = SalvageGoals.For(state);
        if (!goals.Watching || (goals.Acting && SalvageGoals.HeldUst(state) == 0))
        {
            return marked; // acting, she picks nothing up for salvage without the tool; report only says what it would
        }

        for (var i = 0; i < marked.Count; i++)
        {
            if (!marked[i].Held && state.Objects.TryGet(marked[i].Guid, out var o) && goals.TakesHeld(state, o))
            {
                marked[i] = marked[i] with { Salvage = goals.Mode };
            }
        }

        return marked;
    }

    /// <summary>The rule's view of one item of a corpse.</summary>
    /// <param name="item">The item's world object.</param>
    /// <param name="appraisal">The appraisal the session holds of it, or null.</param>
    /// <param name="held">True when the player already holds it.</param>
    /// <param name="plan">The skills of the character's role (<see cref="KeepAsideRule.DefenceSkillNeeded"/>), or null.</param>
    public static MageLootItem ItemOf(WorldObject item, Appraisal? appraisal, bool held, CantripPlan? plan = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        var burden = item.Weenie.Burden is { } described ? described : appraisal is { IsNotFound: false, Burden: { } appraised } ? appraised : 0;
        var defence = KeepAsideRule.NeedsAppraisal(item.ItemType) ? KeepAsideRule.DefenceSkillNeeded(appraisal, plan) : null; // the owner, 2026-11-22: never picked up
        return new MageLootItem(item.Guid, item.Name, item.ItemType, ValueOf(item, appraisal), burden, held, Wcid: item.Weenie.WeenieClassId, Potion: IsPotion(item.ItemType, item.Weenie.ObjectDescriptionFlags), DefenceSkill: defence, Rare: RareItems.Is(item));
    }

    /// <summary>
    /// The wear judge and keep-aside rule share the corpse appraisal. Every wearable can improve a slot.
    /// </summary>
    /// <param name="item">The item's world object.</param>
    /// <param name="appraisal">The appraisal the session holds of it, or null.</param>
    /// <param name="held">True when the player already holds it.</param>
    /// <param name="judgeWear">The same judge the gear phase uses, when available.</param>
    /// <param name="cantrips">M6 14 useful cantrips (the owner, 2026-11-16): the judge of her cantrips (<see cref="CantripJudge.Of"/>, her skills live): only a useful great cantrip is kept aside and outranks sell loot; null:
    /// <see cref="CantripJudge.Stateless"/>.</param>
    public MageLootItem ItemFor(WorldObject item, Appraisal? appraisal, bool held, Func<GearCandidate, SelfEquipChoice>? judgeWear = null, CantripJudge? cantrips = null)
    {
        var plain = ItemOf(item, appraisal, held, cantrips?.Plan);
        if (!plain.IsMoney && Thresholds.KeepScroll?.Invoke(item) is { } scroll)
        {
            return plain with { KeepAside = scroll };
        }

        if (!plain.IsMoney && Thresholds.UntrainedScroll?.Invoke(item) is { } untrained)
        {
            return plain with { UntrainedScroll = untrained };
        }

        if (plain.IsMoney)
        {
            return plain;
        }

        var match = Thresholds.KeepAside?.Match(item.ItemType, appraisal, SpellName, cantrips);
        var grade = KeepAsideRule.NeedsAppraisal(item.ItemType) && plain.DefenceSkill is null ? CantripGrade.KeptOf((cantrips ?? CantripJudge.Stateless).AllOf(appraisal, SpellName)) : default; // a useful Major or better: no floor leaves the piece
        var aside = plain with { KeepAside = match, Look = match is not null, GreatCantrip = match is not null && Thresholds.KeepAside!.GreatCantrips(item.ItemType, appraisal, SpellName, cantrips).Count > 0, Cantrips = grade }; // M6 14 keep every great cantrip; M6 14 useful cantrips: the useful ones only
        if (judgeWear is null || appraisal is not { IsNotFound: false } || !KeepAsideRule.NeedsAppraisal(item.ItemType))
        {
            return aside;
        }

        return aside with { Gear = judgeWear(SelfEquipJudge.CandidateOf(item, appraisal)) };
    }

    /// <summary>M6 5 q4 (D57): the keep-aside verdict of an item the fight wants for a quest (<c>quest: want &lt;wcid&gt;</c>, the fight scenario's hook over <c>FightOptions.Want</c>): the heavy rule never leaves it (a tusk weighs 100), the slots and the load line still bound it.</summary>
    public const string QuestWantPrefix = "quest: want ";

    /// <summary>M6 5 q4 (D57): true when the item's keep-aside verdict is a quest want (<see cref="QuestWantPrefix"/>).</summary>
    /// <param name="item">The corpse's item.</param>
    public static bool IsQuestWant(in MageLootItem item) => item.KeepAside is { } why && why.StartsWith(QuestWantPrefix, StringComparison.Ordinal);

    /// <summary>M5 7 F29 (D96), D149: true when the item alone is heavier than <see cref="MageLootThresholds.MaxItemBurden"/> (never with the cap off, 0).</summary>
    /// <param name="item">The corpse's item.</param>
    public bool IsHeavy(in MageLootItem item) => Thresholds.MaxItemBurden > 0 && item.Burden > Thresholds.MaxItemBurden;

    /// <summary>Plans one corpse: which of its items the mage keeps, in the order they are taken.</summary>
    /// <param name="corpseName">The corpse's name.</param>
    /// <param name="playerName">The player's name (the own corpse is refused).</param>
    /// <param name="items">The corpse's items, in its order.</param>
    /// <param name="burden">The burden now.</param>
    /// <param name="capacity">The capacity (<see cref="LootContext.Capacity"/>); 0 with a load line is a load refusal for everything but pyreals, as <see cref="LootRules"/>'s.</param>
    /// <param name="freeSlots">The main pack's free slots now (<see cref="Quartermaster.PackView.MainPackFree"/>).</param>
    /// <param name="layout">M5 7 D121: the packs' jobs and free slots, or null for the main pack alone: a kept item whose job has a side pack with a free slot goes there (counted against that pack, not the main pack's slots); a full side pack falls back to the main pack.</param>
    /// <param name="packRules">M5 7 D121: the rules that give a kept item its job (with <paramref name="layout"/>).</param>
    /// <param name="stonesWanted">The mana stones the kit still wants (<see cref="ItemManaKeeper.StonesWanted"/>): that many of the corpse's stones are kept whatever the floors say (<see cref="MageLootVerdict.KitStone"/>), and the rest are left (<see cref="MageLootVerdict.StoneKeepFull"/>). Null when the keep is not read: every stone goes by the value rules.</param>
    /// <param name="stoneBar">The efficiencies of the empty stones the kit holds, the lowest first (<see cref="ItemManaKeeper.StoneBar(GameState)"/>), or null for none: with the keep full, a corpse's stone of a higher efficiency than the lowest of them is taken too (<see cref="ItemManaKeeper.Takes"/>), and the sale sheds the one it replaces.</param>
    /// <param name="sellLoot">
    /// M6 14 keep every great cantrip (the owner, 2026-11-15): the sell loot she carries in her main pack that may be dropped to make room (<see cref="CantripRoom.SellLoot"/>), or null for none. A great-cantrip piece
    /// (<see cref="MageLootItem.GreatCantrip"/>) the load line or the slots would refuse is kept by dropping from it the lowest value per burden first, until the piece fits under the line and a slot is free (<see cref="MageLootPlan.Drops"/>);
    /// when dropping all of it cannot make room, nothing is dropped and the piece is left with its reason (<see cref="MageLootPlan.Shorts"/>).
    /// M6 14 hour load (the owner's ruling, 2026-11-16: she is not married to something just because she picked it up): the same list makes room for plain sell loot the line or the slots would refuse, by a swap (<see cref="MageLootPlan.Swaps"/>):
    /// only sell loot of a lower value per burden than the find's is dropped, the lowest first, and the swap never makes her heavier than the line or than she is now; when it cannot make room nothing is dropped and the find is left
    /// (<see cref="MageLootPlan.SwapShorts"/>).
    /// </param>
    /// <param name="loadLinePercent">M6 14 hour load: the load line for this plan (the cycle's rising line, <see cref="CycleLoad.LineFor"/>), or null for the thresholds' own (<see cref="MageLootThresholds.LoadLinePercent"/>).</param>
    /// <param name="cantripOverLine">
    /// M6 sprint (<c>m6-cantrip-over-line</c>; run 10, 2026-11-21 07:36:00 and 07:49:57 UTC): when dropping all of her sell loot cannot bring a great-cantrip piece under the load line (what she may not drop already passes the line with the
    /// piece), the line holds back nothing a drop could give, so the piece is taken over it, with no drop for the line, up to this limit (<see cref="CantripOverLine.For"/>: the lowest of the hour load's top, the jump's cap and strictly
    /// under 200% of her unbuffed capacity); null keeps it left (the rule before).
    /// Only the slots or this limit can then leave a great cantrip (<see cref="MageLootPlan.Shorts"/>).
    /// </param>
    /// <param name="wantOverLine">
    /// M6 sprint (<c>m6-want-over-line</c>, docs/session.md section 157; run 13, 2026-11-22 03:03:46 UTC: the Atlan wand's hunt left a Pyreal Mote of burden 1 over the load line): the same for a quest's wanted item, up to this limit
    /// (<see cref="CantripOverLine.ForWant"/>: on an errand's hunt, with no hour load, the body's own limits only); null keeps it left (the rule before).
    /// </param>
    /// <param name="drinksDitched">
    /// M6 sprint (<c>m6-loot-drinks-ditched</c>; the owner's ruling of 2026-11-22; docs/session.md section 191): the stamina dance's reading when it covers her mana (<c>DrinkDitch.Now</c>, the rule's one read, made by the caller on
    /// her live state), else null. While set, every drink she uses (<c>DrinkDitch.IsDrink</c>) is left (<see cref="MageLootVerdict.Ditched"/>), whatever its value: after each run's first <c>potions: ditched</c> reading, run 6 made 20 pick-ups
    /// of them, run 9 20, run 11 4 and run 12 4 (their <c>loot: took</c> lines), and the pull rest drinks a Mana Tincture held (<c>FightScenario.PullRest.cs</c>). A quest's want is never left by it.
    /// </param>
    /// <param name="potionsOut">The Mana Potion rule carries none now (<c>ManaPotionRule.Carries</c> is false): a Mana Potion is left on the corpse (<see cref="MageLootVerdict.PotionUnused"/>), whatever its value; a quest's want is not left by it.</param>
    public MageLootPlan Plan(string? corpseName, string? playerName, IReadOnlyList<MageLootItem> items, int burden, int capacity, int freeSlots, PackLayout? layout = null, PackRules? packRules = null, int? stonesWanted = null, IReadOnlyList<CarriedLoot>? sellLoot = null, int? loadLinePercent = null, CantripOverLine? cantripOverLine = null, CantripOverLine? wantOverLine = null, string? drinksDitched = null, IReadOnlyList<double>? stoneBar = null, bool potionsOut = false)
    {
        ArgumentNullException.ThrowIfNull(items);
        var line = loadLinePercent ?? Thresholds.LoadLinePercent;
        var over = cantripOverLine;
        var wantOver = wantOverLine;
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        var verdicts = new MageLootVerdict[items.Count];
        var order = new List<int>(items.Count);
        if (IsOwnCorpse(corpseName, playerName))
        {
            Array.Fill(verdicts, MageLootVerdict.OwnCorpse);
            return new MageLootPlan(this, items, verdicts, order, burden, capacity, freeSlots, ownCorpse: true, [], loadLinePercent: line);
        }

        var ranked = new List<int>(items.Count);
        var aside = new List<int>();
        var kitStones = new List<int>(); // M5 7 S2b: the mana stones kept for the kit
        var graded = new List<int>(); // the pieces with a cantrip the keep-aside rule does not keep
        var salvage = new List<int>(); // the salvage items: no value floor leaves them
        var heals = new List<int>();
        var rares = new List<int>();
        var slots = freeSlots;
        var merges = new MergeLedger();
        var carried = (long)burden;
        var stoneTakes = new HashSet<int>();
        if (stonesWanted is not null)
        {
            var corpseStones = Enumerable.Range(0, items.Count).Where(j => !items[j].Held && (items[j].ItemType & PackRules.ManaStoneType) != 0).ToList();
            var taken = ItemManaKeeper.Takes([.. corpseStones.Select(j => ItemManaKeeper.EfficiencyByWcid.GetValueOrDefault(items[j].Wcid))], stonesWanted.Value, stoneBar ?? []);
            stoneTakes = [.. taken.Select(t => corpseStones[t])];
        }

        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item.Held)
            {
                verdicts[i] = MageLootVerdict.AlreadyHeld;
            }
            else if (item.IsMoney && (Thresholds.SmallestCoinPile == MageLootThresholds.NoCoin || (Thresholds.SmallestCoinPile > 0 && item.Value is { } pile && pile < Thresholds.SmallestCoinPile)))
            {
                verdicts[i] = MageLootVerdict.SmallCoinPile; // the owner, 2026-12-17: a coin pick-up took 2.9 s in run m6r18, so a small pile earns less a second than the hunt
            }
            else if (item.IsMoney)
            {
                verdicts[i] = MageLootVerdict.Pyreals;
                order.Add(i);
                if (!merges.Take(item))
                {
                    slots--;
                }
            }
            else if (item.Rare)
            {
                rares.Add(i); // no floor, no load line and no other rule leaves a rare find (docs/autopilot-rules.md, "Rare finds")
            }
            else if (item.Heals)
            {
                heals.Add(i);
            }
            else if (drinksDitched is not null && Lifestone.Client.Session.Scenarios.Journey.DrinkDitch.IsDrink(item.Wcid) && !IsQuestWant(item))
            {
                verdicts[i] = MageLootVerdict.Ditched; // M6 sprint (m6-loot-drinks-ditched): the dance covers her mana, so no drink is kept: none is picked up
            }
            else if (item.Potion && (!Lifestone.Client.Session.Scenarios.Journey.DrinkDitch.IsDrink(item.Wcid) || (potionsOut && item.Wcid == Lifestone.Client.Session.Vitals.ManaPotionRule.Wcid)) && !IsQuestWant(item))
            {
                verdicts[i] = MageLootVerdict.PotionUnused; // M6 sprint (m6-loot-potions-unused; the owner's ruling of 2026-11-22): a potion no path of hers drinks is not looted to sell
            }
            else if (item.SigilReviewFull && !IsQuestWant(item))
            {
                verdicts[i] = MageLootVerdict.SigilReviewFull;
            }
            else if (item.DefenceSkill is not null && !IsQuestWant(item))
            {
                verdicts[i] = MageLootVerdict.DefenceSkill; // the owner's ruling of 2026-11-22: a piece that needs a defence skill is never picked up
            }
            else if (item.UntrainedScroll is not null && !IsQuestWant(item))
            {
                verdicts[i] = MageLootVerdict.UntrainedScroll; // the owner's ruling of 2026-12-12: no scroll of a school she has not trained is picked up
            }
            else if (stoneTakes.Contains(i))
            {
                // the owner, 2026-12-09: the best stones, not the first found (ItemManaKeeper.Takes). M5 7 S2b: round 12 left 38 mana stones under the value floors (22 Moderate, 12 Mana Stone, 3 Lesser, 1 Minor) while the kit wanted them
                kitStones.Add(i);
            }
            else if (stonesWanted is not null && (item.ItemType & PackRules.ManaStoneType) != 0 && !IsQuestWant(item))
            {
                verdicts[i] = MageLootVerdict.StoneKeepFull; // the owner's ruling of 2026-11-26: no more stones than the keep; run r2 carried 13 against the keep of 4 (18:17 UTC, its pack line "mana-stones (keep) 13")
            }
            else if (item.KeepAside is not null && IsHeavy(item) && !item.IsWearUpgrade && item.Gear?.LoreNeed is null && !IsQuestWant(item) && !item.GreatCantrip && !item.Cantrips.Any) // M6 5 q4 (D57): a quest want is no gear: the heavy rule does not apply; M6 14 keep every great cantrip (the owner, 2026-11-15, amends D149): nor to a piece with a great cantrip
            {
                if (item.Salvage == SalvageMode.On)
                {
                    salvage.Add(i);
                    continue;
                }

                verdicts[i] = MageLootVerdict.HeavyNotUpgrade; // M5 7 D149 (the owner): a heavy find is kept aside only as a wearable upgrade; the long run of 2026-10-30 pinned its load over the trip line with heavy armour it could not wear
            }
            else if (item.KeepAside is not null || item.IsWearUpgrade)
            {
                // M5 7 F30 (the owner): kept whatever the value, burden and payout floors say; the slots and the load line still bound it (D149: a heavy one only as an upgrade, or, M6 14 (m6-lore-cantrips; the owner, 2026-11-14), one her
                // Arcane Lore alone keeps dark: the lore will rise). M6 14: a find the self-equip would put on is ranked with them, first, as plain loot for the station's pick (sold if it is not worn).
                aside.Add(i);
            }
            else if (item.Cantrips.Any)
            {
                graded.Add(i); // a piece with any cantrip: no floor (value, value per burden, payout, burden cap) and no next-drop leaves it; ranked before plain loot, the higher grade first
            }
            else if (item.Salvage == SalvageMode.On)
            {
                salvage.Add(i); // docs/autopilot-rules.md, "Salvage": whatever the value floors say; the load line and the slots still bound it
            }
            else if (item.Value is null)
            {
                verdicts[i] = MageLootVerdict.ValueUnknown;
            }
            else if (Thresholds.MaxItemBurden > 0 && item.Burden > Thresholds.MaxItemBurden)
            {
                verdicts[i] = MageLootVerdict.TooHeavy; // M5 7 F29 (D96): weight is bad, whatever the value
            }
            else if (item.Value < 1 || item.ValuePerBurden < Thresholds.MinValuePerBurden)
            {
                verdicts[i] = MageLootVerdict.ValuePerBurden;
            }
            else if (!IsSoldHere(item))
            {
                verdicts[i] = MageLootVerdict.NotSold;
            }
            else if ((Thresholds.MinPayout > 0 && Thresholds.PayoutOf(item.ItemType, item.Value ?? 0) < Thresholds.MinPayout)
                || (Thresholds.MinPayoutPerBurden > 0 && item.Burden > 0 && Thresholds.PayoutOf(item.ItemType, item.Value ?? 0) < Thresholds.MinPayoutPerBurden * item.Burden))
            {
                verdicts[i] = MageLootVerdict.Payout;
            }
            else
            {
                ranked.Add(i);
            }
        }

        ranked.Sort((a, b) => Compare(items, a, b));
        aside.Sort((a, b) =>
        {
            var first = items[a];
            var second = items[b];
            var priority = (IsQuestWant(second), second.IsWearUpgrade, second.Gear?.UpgradeGain ?? 0, second.GreatCantrip)
                .CompareTo((IsQuestWant(first), first.IsWearUpgrade, first.Gear?.UpgradeGain ?? 0, first.GreatCantrip));
            return priority != 0 ? priority : Compare(items, a, b);
        });
        graded.Sort((a, b) => items[b].Cantrips.CompareTo(items[a].Cantrips) is var byGrade && byGrade != 0 ? byGrade : Compare(items, a, b));
        ranked.InsertRange(0, salvage); // the salvage items before the plain loot
        ranked.InsertRange(0, graded); // the cantrip pieces before the plain loot
        ranked.InsertRange(0, kitStones); // M5 7 S2b: the kit's stones before the ranked loot
        ranked.InsertRange(0, heals);
        ranked.InsertRange(0, aside); // M6 14 (m6-lore-cantrips; the owner, 2026-11-14): the keep-aside finds and the wear upgrades first of all, so no lighter loot of the corpse takes the room under the load line or the last slot before them
        ranked.InsertRange(0, rares);

        // M6 sprint (m6-loot-next-drop, session.md section 145): the fit runs again with each find the swap would drop next left out, until none is left; what the corpse showed of the room (a find that met the line or found no
        // slot) is kept from pass to pass, so leaving a find never makes the room look less short than the corpse proved it
        var baseVerdicts = (MageLootVerdict[])verdicts.Clone();
        var baseOrder = order.ToArray();
        var baseSlots = slots;
        var nextDrops = new Dictionary<uint, string>();
        var lineShort = false;
        var slotShort = false;
        var sideFree = new int[4];
        var into = new Dictionary<uint, (PackJob Job, uint Container)>();
        var drops = new List<RoomDrop>();
        var shorts = new List<RoomShort>();
        var swapShorts = new List<RoomShort>();
        var overs = new List<RoomOver>();
        var dropped = new HashSet<uint>();
        while (true)
        {
            Array.Copy(baseVerdicts, verdicts, verdicts.Length);
            order.Clear();
            order.AddRange(baseOrder);
            slots = baseSlots;
            carried = burden;
            Array.Clear(sideFree);
            into.Clear();
            drops.Clear();
            shorts.Clear();
            swapShorts.Clear();
            overs.Clear();
            dropped.Clear();
            Fit();
            if (!Thresholds.NextDropCheck || sellLoot is null || NextDropOf() is not { } next)
            {
                break;
            }

            nextDrops.Add(next.Guid, next.Why);
        }

        // The reserve made whole again: a find that had to be taken (a quest item, a gift, a keep-aside piece) may have used the slots kept free; the sell loot of the lowest value goes, by the swap's own rule, until the free slots
        // left after the plan's takes and drops (slots) reach the reserve (Thresholds.SlotsKeptFree)
        if (Thresholds.SlotsKeptFree > 0 && sellLoot is { Count: > 0 })
        {
            foreach (var loot in SlotDrops(sellLoot, slots, Thresholds.SlotsKeptFree, dropped))
            {
                drops.Add(new RoomDrop(loot, 0, "the slots kept free", Reserve: true));
                dropped.Add(loot.Guid);
            }
        }

        // The pyreals' burden counts toward nothing the rule checks (money is weightless to it); the plan's burden is what the kept items add.
        return new MageLootPlan(this, items, verdicts, order, burden, capacity, freeSlots, ownCorpse: false, into, drops, shorts, swapShorts, line, nextDrops, overs) { DrinksDitchedWhy = drinksDitched };

        // M6 sprint (m6-loot-next-drop): the first of the kept finds of plain sell loot (to the main pack, not a wear upgrade) that ranks first in the swap's own drop order among the sell loot she would carry after the plan,
        // by the measure the room binds on: the value per burden where the corpse met the line or the room left is under the find's own burden, the value where it found no slot or none is left; null when none does
        (uint Guid, string Why)? NextDropOf()
        {
            var keptLoot = new List<(int Index, CarriedLoot Loot)>();
            foreach (var i in order)
            {
                var item = items[i];
                if (verdicts[i] == MageLootVerdict.Keep && IsSwappable(item, kitStones.Contains(i)) && !item.GreatCantrip && !item.Cantrips.Any && !IsQuestWant(item) && !item.IsWearUpgrade && !into.ContainsKey(item.Guid))
                {
                    keptLoot.Add((i, new CarriedLoot(item.Guid, item.Name, item.Value ?? 0, item.Burden, "the corpse")));
                }
            }

            if (keptLoot.Count == 0)
            {
                return null;
            }

            var carriedLoot = sellLoot!.Where(c => !dropped.Contains(c.Guid) && !c.Cantrips.Any).ToList(); // a plain find is never ranked against a cantrip piece: no swap drops one for it
            var roomAfter = line > 0 && capacity > 0 ? ((long)capacity * line / 100) - carried : long.MaxValue;
            keptLoot.Sort((a, b) => DropOrder(a.Loot, b.Loot, byValue: false));
            foreach (var (_, find) in keptLoot)
            {
                var others = carriedLoot.Concat(keptLoot.Where(k => k.Loot.Guid != find.Guid).Select(k => k.Loot)).ToList();
                if (others.Count == 0)
                {
                    continue; // nothing she carries to rank it against (the pack's first sell loot of the cycle): it is the swap's only choice, not its first of many
                }

                var byLine = lineShort || roomAfter < find.Burden;
                var bySlot = slotShort || slots <= Thresholds.SlotsKeptFree;
                var lowestRatio = FirstToDrop(others, byValue: false);
                var lowestValue = FirstToDrop(others, byValue: true);
                var room = roomAfter == long.MaxValue ? "no load line" : string.Create(CultureInfo.InvariantCulture, $"{roomAfter} burden left under the line after the plan");
                if (byLine && DropOrder(find, lowestRatio, byValue: false) < 0)
                {
                    var why = lineShort ? "a find of this corpse met the load line" : string.Create(CultureInfo.InvariantCulture, $"the room left is under its own burden {find.Burden}");
                    return (find.Guid, string.Create(CultureInfo.InvariantCulture, $"the room is short ({why}; {room}) and, taken, its value per burden {CantripRoom.Ratio(find.ValuePerBurden)} would be the lowest of the {others.Count + 1} pieces of sell loot she would carry (the lowest other: '{lowestRatio.Name}' 0x{lowestRatio.Guid:X8} at {CantripRoom.Ratio(lowestRatio.ValuePerBurden)}): the next find of a higher value per burden would drop it first (m6-loot-next-drop)"));
                }

                if (bySlot && DropOrder(find, lowestValue, byValue: true) < 0)
                {
                    var why = slotShort ? "a find of this corpse found no free slot" : "no free slot is left after the plan";
                    return (find.Guid, string.Create(CultureInfo.InvariantCulture, $"the slots are short ({why}) and, taken, its value {find.Value} would be the lowest of the {others.Count + 1} pieces of sell loot she would carry (the lowest other: '{lowestValue.Name}' 0x{lowestValue.Guid:X8} at {lowestValue.Value}): the next find of a higher value that needs a slot would drop it first (m6-loot-next-drop)"));
                }
            }

            return null;
        }

        void Fit()
        {
            if (layout is not null)
            {
                for (var j = 1; j < sideFree.Length; j++)
                {
                    sideFree[j] = layout.PackOf((PackJob)j) is { } pack ? pack.Free : 0;
                }
            }

            var droppedRatio = 0.0; // M6 14 hour load: the highest value per burden this corpse's room drops leave on the ground
            foreach (var i in ranked)
            {
                var item = items[i];
                if (nextDrops.ContainsKey(item.Guid))
                {
                    verdicts[i] = MageLootVerdict.NextDrop; // M6 sprint (m6-loot-next-drop): left; it takes no room and makes none
                    continue;
                }

                var job = PackJob.Main;
                if (layout is not null && packRules is not null)
                {
                    var wanted = packRules.JobOf(new PackItem(item.Guid, item.Name, item.Wcid, item.ItemType, 0, item.Rare), item.GreatCantrip, rotation: false); // the review pack: great-cantrip pieces only (the owner, 2026-11-16: evaluate the armour out of the main pack)
                    job = wanted != PackJob.Main && sideFree[(int)wanted] > 0 ? wanted : PackJob.Main; // M5 7 D121: a full side pack falls back to the main pack
                }

                var reserve = HoldsReserve(item, kitStones.Contains(i)) ? Thresholds.SlotsKeptFree : 0; // the owner, 2026-12-09: the reserved slots are for finds that matter
                var noSlot = job == PackJob.Main && slots <= reserve && !merges.Fits(item);
                var overLine = !item.Rare && line > 0 && (capacity <= 0 || (carried + item.Burden) * 100 > (long)capacity * line);
                lineShort |= overLine; // M6 sprint (m6-loot-next-drop): the corpse shows the room is short
                slotShort |= noSlot;
                if (!noSlot && !overLine && droppedRatio > 0 && IsSwappable(item, kitStones.Contains(i)) && !item.Cantrips.Any && !salvage.Contains(i) && item.ValuePerBurden < droppedRatio)
                {
                    // M6 14 hour load: the room a drop freed is never filled with loot worth less a burden than what was dropped for it
                    overLine = true;
                    swapShorts.Add(new RoomShort(item.Guid, item.Name, item.Burden, MageLootVerdict.Load, string.Create(CultureInfo.InvariantCulture, $"its value per burden {CantripRoom.Ratio(item.ValuePerBurden)} is under the {CantripRoom.Ratio(droppedRatio)} of the sell loot this corpse's room drops leave on the ground: the room they freed is not filled with worse")));
                }
                else if ((noSlot || overLine) && !item.Rare && !item.GreatCantrip && !item.Cantrips.Any && !IsQuestWant(item) && sellLoot is not null && IsSwappable(item, kitStones.Contains(i)))
                {
                    // M6 14 hour load (the owner's ruling, 2026-11-16: she is not married to something just because she picked it up): sell loot of a lower value per burden she carries makes way for a better find, on every ground and at every load.
                    // M6 14 (live ladder42 19:51:19 UTC: 0 of 102 slots free at 108% burden, under the line 136%): where the slots bind and the burden does not, a slot is worth its item's value: the lowest value she carries makes way
                    var bySlot = noSlot && !overLine;
                    if (MakeRoom(item, job == PackJob.Main, carried, slots, capacity, line, sellLoot, dropped, out var swapped, out var refused, belowRatio: bySlot ? double.PositiveInfinity : item.ValuePerBurden, noHeavier: true, belowValue: bySlot ? item.Value ?? 0 : long.MaxValue, reserve: reserve)
                        && (salvage.Contains(i) || WorthSwapping(item, swapped, out refused)))
                    {
                        foreach (var loot in swapped)
                        {
                            drops.Add(new RoomDrop(loot, item.Guid, item.Name, Swap: true, ForRatio: item.ValuePerBurden, BySlot: bySlot, ForValue: item.Value ?? 0));
                            dropped.Add(loot.Guid);
                            if (!bySlot)
                            {
                                droppedRatio = Math.Max(droppedRatio, loot.ValuePerBurden); // a slot swap's freed slot is the find's: no room is left to fill
                            }

                            carried -= loot.Burden;
                            slots++; // a main-pack item: its slot is free once it lies on the ground
                        }

                        noSlot = overLine = false;
                    }
                    else
                    {
                        swapShorts.Add(new RoomShort(item.Guid, item.Name, item.Burden, noSlot ? MageLootVerdict.Slots : MageLootVerdict.Load, refused));
                    }
                }

                var want = IsQuestWant(item);
                if ((noSlot || overLine) && (item.Rare || item.IsWearUpgrade || item.GreatCantrip || want || item.Cantrips.Any))
                {
                    // M6 14 keep every great cantrip (the owner, 2026-11-15): the piece outranks every piece of sell loot: room is made from what she carries, the lowest value per burden first.
                    // M6 14 want room (live 2026-11-17 09:58:23 and 10:01:59, ladder57: three Pyreal Motes the Atlan wand's hunt wanted were left "over the load line" and "no free slot" while the pack held 65 pieces of sell loot): a quest's wanted
                    // item outranks every sell loot line by the same rule; it is left only when dropping all of it cannot make room, loudly (an error).
                    if (MakeRoom(item, job == PackJob.Main, carried, slots, capacity, line, sellLoot, dropped, out var picked, out var why, forGrade: want || item.Rare ? MaxGrade : item.Cantrips, reserve: reserve))
                    {
                        foreach (var loot in picked)
                        {
                            drops.Add(new RoomDrop(loot, item.Guid, item.Name, Want: want, ForCantrips: want || item.GreatCantrip ? null : item.Cantrips.ToString()) { Upgrade = item.IsWearUpgrade });
                            dropped.Add(loot.Guid);
                            droppedRatio = Math.Max(droppedRatio, loot.ValuePerBurden);
                            carried -= loot.Burden;
                            slots++; // a main-pack item: its slot is free once it lies on the ground
                        }

                        noSlot = overLine = false;
                    }
                    else if (item.GreatCantrip && !want && overLine && line > 0 && capacity > 0 && over is { } beyond && beyond.Percent > line
                        && MakeRoom(item, job == PackJob.Main, carried, slots, capacity, beyond.Percent, sellLoot, dropped, out var slotPicked, out _, forGrade: item.Cantrips))
                    {
                        // M6 sprint (m6-cantrip-over-line; run 10 07:36:00 UTC: 'Shoes' with Major Focus left at 22,477 of the line 21,750 while she carried 15 burden of sell loot): no drop can meet the line, so the line
                        // holds back nothing a drop could give: the piece is taken over it, the great cantrip first; a drop is made only where the body's own limit or a slot needs one
                        foreach (var loot in slotPicked)
                        {
                            drops.Add(new RoomDrop(loot, item.Guid, item.Name));
                            dropped.Add(loot.Guid);
                            droppedRatio = Math.Max(droppedRatio, loot.ValuePerBurden);
                            carried -= loot.Burden;
                            slots++; // a main-pack item: its slot is free once it lies on the ground
                        }

                        overs.Add(new RoomOver(item.Guid, item.Name, item.Burden, why, beyond.Percent, beyond.Why));
                        noSlot = overLine = false;
                    }
                    else if (want && overLine && line > 0 && capacity > 0 && wantOver is { } wantBeyond && wantBeyond.Percent > line
                        && MakeRoom(item, job == PackJob.Main, carried, slots, capacity, wantBeyond.Percent, sellLoot, dropped, out var wantPicked, out _, forGrade: MaxGrade))
                    {
                        // M6 sprint (m6-want-over-line, section 157; run 13 03:03:46 UTC: a Pyreal Mote of burden 1 left at 29,140 of the line 22,800 while what she may not drop weighed 26,925): no drop can meet the line, so the
                        // line holds back nothing a drop could give, and the hunt is for this item: it is taken over the line up to the body's own limit; a drop is made only where that limit or a slot needs one
                        foreach (var loot in wantPicked)
                        {
                            drops.Add(new RoomDrop(loot, item.Guid, item.Name, Want: true));
                            dropped.Add(loot.Guid);
                            droppedRatio = Math.Max(droppedRatio, loot.ValuePerBurden);
                            carried -= loot.Burden;
                            slots++; // a main-pack item: its slot is free once it lies on the ground
                        }

                        overs.Add(new RoomOver(item.Guid, item.Name, item.Burden, why, wantBeyond.Percent, wantBeyond.Why, Want: true));
                        noSlot = overLine = false;
                    }
                    else
                    {
                        shorts.Add(new RoomShort(item.Guid, item.Name, item.Burden, noSlot ? MageLootVerdict.Slots : MageLootVerdict.Load, why, want, Cantrips: want || item.GreatCantrip ? null : item.Cantrips.ToString()));
                    }
                }

                if (noSlot)
                {
                    verdicts[i] = MageLootVerdict.Slots;
                }
                else if (overLine)
                {
                    verdicts[i] = MageLootVerdict.Load;
                }
                else
                {
                    verdicts[i] = item.Rare ? MageLootVerdict.Rare : kitStones.Contains(i) ? MageLootVerdict.KitStone : salvage.Contains(i) ? MageLootVerdict.Salvage : items[i].KeepAside is not null ? MageLootVerdict.KeepAside : MageLootVerdict.Keep;
                    order.Add(i);
                    if (job == PackJob.Main)
                    {
                        if (!merges.Take(item))
                        {
                            slots--;
                        }
                    }
                    else
                    {
                        sideFree[(int)job]--;
                        into[item.Guid] = (job, layout!.ContainerOf(job));
                    }

                    carried += item.Burden;
                }
            }
        }
    }

    /// <summary>
    /// The swap's own drop order (<see cref="MakeRoom"/>'s, and the next-drop rule's, <c>m6-loot-next-drop</c>): negative when <paramref name="a"/> is dropped before <paramref name="b"/>. By the value per burden, the lowest first (a tie to
    /// the lower value, then the heavier, then the guid); with <paramref name="byValue"/> (the slots bind) the lowest value first, then the same.
    /// </summary>
    private static int DropOrder(CarriedLoot a, CarriedLoot b, bool byValue)
    {
        if (byValue && a.Value != b.Value)
        {
            return a.Value.CompareTo(b.Value);
        }

        var byRatio = a.ValuePerBurden.CompareTo(b.ValuePerBurden);
        if (byRatio != 0)
        {
            return byRatio;
        }

        var byValueTie = a.Value.CompareTo(b.Value);
        return byValueTie != 0 ? byValueTie : b.Burden.CompareTo(a.Burden) is var byBurden && byBurden != 0 ? byBurden : a.Guid.CompareTo(b.Guid);
    }

    // One lighter replacement can free burden for the next find. Before spending
    // several drops on plain sale loot, require a gain across the whole trade.
    private bool WorthSwapping(in MageLootItem item, List<CarriedLoot> swapped, out string why)
    {
        why = string.Empty;
        if (swapped.Count < 2)
        {
            return true;
        }

        var payout = Thresholds.PayoutOf(item.ItemType, item.Value ?? 0);
        long lost = 0;
        foreach (var carried in swapped)
        {
            lost += carried.ItemType == 0 ? carried.Value : Thresholds.PayoutOf(carried.ItemType, carried.Value);
        }

        if (payout > lost)
        {
            return true;
        }

        why = $"the {swapped.Count} drops would give up {lost} in sale proceeds for {payout}";
        return false;
    }

    /// <summary>The first of <paramref name="loot"/> in the swap's drop order (<see cref="DropOrder"/>); <paramref name="loot"/> is not empty.</summary>
    private static CarriedLoot FirstToDrop(List<CarriedLoot> loot, bool byValue)
    {
        var first = loot[0];
        for (var i = 1; i < loot.Count; i++)
        {
            if (DropOrder(loot[i], first, byValue) < 0)
            {
                first = loot[i];
            }
        }

        return first;
    }

    /// <summary>The grade over every piece's: a quest's want may drop any cantrip piece, after all the plain loot.</summary>
    private static readonly CantripGrade MaxGrade = new(int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, null);

    /// <summary>Only plain sale loot competes on price. A wear upgrade may make room from sale loot even at a lower price.</summary>
    private static bool IsSwappable(in MageLootItem item, bool kitStone) => !kitStone && !item.Heals && !item.IsWearUpgrade && !item.IsMoney && !item.Rare && item.KeepAside is null && item.Value is > 0;

    /// <summary>
    /// M6 14 keep every great cantrip: the sell loot to drop so that <paramref name="piece"/> fits under the load line and, when it goes to the main pack (<paramref name="mainSlot"/>), finds a free slot: from <paramref name="sellLoot"/> not
    /// already dropped, the lowest value per burden first (a tie to the lower value, then the heavier, then the guid), until it fits. False, with nothing picked, when dropping all of it cannot make room (or the capacity is not read, or
    /// she carries none); <paramref name="why"/> then says so with the numbers.
    /// M6 14 hour load (the swap): with <paramref name="belowRatio"/> only sell loot of a value per burden strictly under it may be dropped; with <paramref name="noHeavier"/> the piece fits when the burden after it is at or under the
    /// line or at or under the burden now (a line the rising line fell back under never makes her shed loot: the swap only trades).
    /// </summary>
    /// M6 14 (the slots): with <paramref name="belowValue"/> only sell loot of a value strictly under it may be dropped, the lowest value first (where the slots bind, a slot is worth its item's value).
    private static bool MakeRoom(in MageLootItem piece, bool mainSlot, long carried, int slots, int capacity, int line, IReadOnlyList<CarriedLoot>? sellLoot, HashSet<uint> dropped, out List<CarriedLoot> picked, out string why, double belowRatio = double.PositiveInfinity, bool noHeavier = false, long belowValue = long.MaxValue, CantripGrade forGrade = default, int reserve = 0)
    {
        picked = [];
        if (line > 0 && capacity <= 0)
        {
            why = "the capacity is not read, so no room under the load line can be measured";
            return false;
        }

        var bySlot = belowValue != long.MaxValue;
        var swap = !double.IsPositiveInfinity(belowRatio) || bySlot;
        var candidates = (sellLoot ?? []).Where(c => !dropped.Contains(c.Guid) && (c.Cantrips.Any ? c.Cantrips < forGrade : c.ValuePerBurden < belowRatio && c.Value < belowValue)).ToList();
        candidates.Sort((a, b) => a.Cantrips.Any != b.Cantrips.Any ? (a.Cantrips.Any ? 1 : -1) // the plain loot first, then the cantrip pieces of a lower grade than the piece's, the lowest grade first
            : a.Cantrips.Any && a.Cantrips.CompareTo(b.Cantrips) is var byGrade && byGrade != 0 ? byGrade
            : DropOrder(a, b, byValue: bySlot)); // the slots bind: the lowest value first; else the lowest value per burden (M6 sprint m6-loot-next-drop: one order, the take's check reads it too)

        long freed = 0;
        var count = 0;
        var pieceBurden = piece.Burden;
        var limit = line <= 0 ? 0 : noHeavier ? Math.Max((long)capacity * line, carried * 100) : (long)capacity * line;
        bool Fits() => (line <= 0 || (carried - freed + pieceBurden) * 100 <= limit) && (!mainSlot || slots + count > reserve);
        foreach (var loot in candidates)
        {
            if (Fits())
            {
                break;
            }

            picked.Add(loot);
            freed += loot.Burden;
            count++;
        }

        if (Fits())
        {
            why = string.Empty;
            return true;
        }

        picked.Clear();
        var lineBurden = line <= 0 ? 0 : (long)capacity * line / 100;
        var which = bySlot ? string.Create(CultureInfo.InvariantCulture, $" of a value under its {belowValue} (the slots bind: a slot is worth its item's value)") : swap ? string.Create(CultureInfo.InvariantCulture, $" of a value per burden under its {CantripRoom.Ratio(belowRatio)}") : string.Empty;
        var against = noHeavier && line > 0 && carried > lineBurden ? string.Create(CultureInfo.InvariantCulture, $" (or the burden now, {carried}: a swap never makes her heavier)") : string.Empty;
        why = string.Create(
            CultureInfo.InvariantCulture,
            $"dropping all {candidates.Count} sell loot item(s) she carries{which} (burden {candidates.Sum(c => c.Burden)}, value {candidates.Sum(c => c.Value)}) cannot make room: burden {carried} + {pieceBurden} against the load line {(line <= 0 ? "(none)" : line + "% = " + lineBurden)}{against}, {Math.Max(0, slots)} free slot(s){(mainSlot ? " (the piece goes to the main pack)" : string.Empty)}");
        return false;
    }

    private static int Compare(IReadOnlyList<MageLootItem> items, int a, int b)
    {
        var byRatio = items[b].ValuePerBurden.CompareTo(items[a].ValuePerBurden);
        if (byRatio != 0)
        {
            return byRatio;
        }

        var byValue = (items[b].Value ?? 0).CompareTo(items[a].Value ?? 0);
        return byValue != 0 ? byValue : a.CompareTo(b);
    }
}

/// <summary>
/// What <see cref="MageLootRules.Plan"/> decided for one corpse. It is a <see cref="LootRules"/> for the shared <see cref="CorpseLooter"/> (M5 3 m2): the looter asks it item by item and it answers from the plan, so the same loop
/// that takes the fighters' loot takes the mage's, one pick-up at a time, in the corpse's order. An item that arrived after the plan was made is not in it and is left.
/// </summary>
public sealed class MageLootPlan : LootRules
{
    private readonly MageLootRules _rules;
    private readonly Dictionary<uint, (PackJob Job, uint Container)> _into;
    private readonly Dictionary<uint, MageLootVerdict> _byGuid;
    private readonly int[] _counts = new int[Enum.GetValues<MageLootVerdict>().Length];
    private readonly MageLootVerdict[] _verdicts;
    private readonly List<uint> _kept;
    private readonly Dictionary<uint, string> _withdrawn = [];
    private readonly Dictionary<uint, string> _nextDrops;

    /// <summary>M6 sprint (<c>m6-loot-next-drop</c>): why the plan left <paramref name="guid"/> as the swap's next drop (<see cref="MageLootVerdict.NextDrop"/>), or null when it did not.</summary>
    /// <param name="guid">The item.</param>
    public string? NextDropWhy(uint guid) => _nextDrops.TryGetValue(guid, out var why) ? why : null;

    /// <summary>
    /// M6 sprint (<c>m6-loot-drinks-ditched</c>, docs/session.md section 191): the stamina dance's reading the plan was made on when it covers her mana (the drinks it left are <see cref="MageLootVerdict.Ditched"/>), or null when the
    /// drinks went by the value rules.
    /// </summary>
    public string? DrinksDitchedWhy { get; init; }

    internal MageLootPlan(MageLootRules rules, IReadOnlyList<MageLootItem> items, MageLootVerdict[] verdicts, List<int> order, int burden, int capacity, int freeSlots, bool ownCorpse, Dictionary<uint, (PackJob Job, uint Container)> into, List<RoomDrop>? drops = null, List<RoomShort>? shorts = null, List<RoomShort>? swapShorts = null, int? loadLinePercent = null, Dictionary<uint, string>? nextDrops = null, List<RoomOver>? overs = null)
        : base(LootOptions.AllTypes, 0, long.MaxValue, 0)
    {
        _rules = rules;
        _into = into;
        _nextDrops = nextDrops ?? [];
        OverLine = overs ?? [];
        LoadLinePercent = loadLinePercent ?? rules.Thresholds.LoadLinePercent;
        SwapShorts = swapShorts ?? [];
        OwnCorpse = ownCorpse;
        Burden = burden;
        Capacity = capacity;
        FreeSlots = freeSlots;
        Items = items;
        _verdicts = verdicts;
        Verdicts = verdicts;
        Drops = drops ?? [];
        Shorts = shorts ?? [];
        _byGuid = new Dictionary<uint, MageLootVerdict>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            _byGuid[items[i].Guid] = verdicts[i];
            _counts[(int)verdicts[i]]++;
        }

        _kept = new List<uint>(order.Count);
        long value = 0;
        long weight = 0;
        foreach (var i in order)
        {
            _kept.Add(items[i].Guid);
            value += items[i].Value ?? 0;
            weight += items[i].Burden;
        }

        Kept = _kept;
        KeptValue = value;
        KeptBurden = weight;
    }

    /// <summary>
    /// M6 14 keep every great cantrip (the owner, 2026-11-15): the sell loot the plan drops from her main pack to make room for its great-cantrip pieces, in the order to drop (the lowest value per burden first, piece by piece). The loot step drops
    /// them, checks each, and only then takes the corpse's items (<see cref="Refit"/> with what it reads after).
    /// </summary>
    public IReadOnlyList<RoomDrop> Drops { get; }

    /// <summary>M6 14 keep every great cantrip: the great-cantrip pieces the plan could not make room for (dropping all her sell loot would not), each with its reason: left, loudly, and the full-pack trip is due.</summary>
    public IReadOnlyList<RoomShort> Shorts { get; }

    /// <summary>
    /// M6 sprint (<c>m6-cantrip-over-line</c>): the great-cantrip pieces the plan takes over the load line, because no drop of sell loot could bring her under it, each with the limit it is taken under instead. <see cref="Refit"/>
    /// holds each to that limit.
    /// </summary>
    public IReadOnlyList<RoomOver> OverLine { get; }

    /// <summary>The burden the plan's drops free.</summary>
    public long DroppedBurden => Drops.Sum(d => d.Loot.Burden);

    /// <summary>The Value the plan's drops leave on the ground.</summary>
    public long DroppedValue => Drops.Sum(d => d.Loot.Value);

    /// <summary>The pieces the plan made room for (the pieces its drops are for: the great-cantrip pieces and the swaps' finds), in the order they are taken.</summary>
    public IEnumerable<uint> RoomMadeFor => Drops.Where(d => !d.Reserve).Select(d => d.ForGuid).Distinct();

    /// <summary>M6 14 hour load: the finds of sell loot the plan swapped in (the pieces its swap drops are for), in the order they are taken.</summary>
    public IEnumerable<uint> Swaps => Drops.Where(d => d.Swap).Select(d => d.ForGuid).Distinct();

    /// <summary>M6 14 hour load: the plain sell loot the line or the slots refused and no swap could make room for, each with the reason (every sell loot she carries is worth as much a burden or more, or dropping it cannot make room).</summary>
    public IReadOnlyList<RoomShort> SwapShorts { get; }

    /// <summary>M6 14 hour load: the load line the plan used, in percent of the capacity (the cycle's rising line, or the thresholds' own; 0 is no limit).</summary>
    public int LoadLinePercent { get; }

    /// <summary>
    /// M6 14 keep every great cantrip (check, act, check): takes a kept item off the plan after the loot step's check read that it no longer fits (the room was not made, or the burden or the slots read after the drops are short): its verdict
    /// becomes <paramref name="verdict"/> (<see cref="MageLootVerdict.Load"/> or <see cref="MageLootVerdict.Slots"/>), it leaves <see cref="Kept"/>, and the looter skips it. False when the plan does not keep it.
    /// </summary>
    /// <param name="guid">The item.</param>
    /// <param name="verdict">The verdict it is left with.</param>
    /// <param name="why">Why, for the log (<see cref="WithdrawnWhy"/>).</param>
    public bool Withdraw(uint guid, MageLootVerdict verdict, string why)
    {
        if (!_kept.Remove(guid))
        {
            return false;
        }

        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i].Guid == guid)
            {
                _counts[(int)_verdicts[i]]--;
                _verdicts[i] = verdict;
                _counts[(int)verdict]++;
                KeptValue -= Items[i].Value ?? 0;
                KeptBurden -= Items[i].Burden;
                break;
            }
        }

        _byGuid[guid] = verdict;
        _withdrawn[guid] = why;
        return true;
    }

    /// <summary>Why <paramref name="guid"/> was taken off the plan (<see cref="Withdraw"/>), or null when it was not.</summary>
    /// <param name="guid">The item.</param>
    public string? WithdrawnWhy(uint guid) => _withdrawn.TryGetValue(guid, out var why) ? why : null;

    /// <summary>
    /// M6 14 keep every great cantrip (the check after the drops): the plan's keeps fitted again to the burden and the free slots read now, in the order the plan ranked them (pyreals first, then the great-cantrip pieces, then the rest): each
    /// kept while it fits under the load line and, going to the main pack, a free slot remains; the others are withdrawn (<see cref="Withdraw"/>). Pyreals take a slot and are never withdrawn. The guids withdrawn, in that order.
    /// </summary>
    /// <param name="burden">The burden read now.</param>
    /// <param name="capacity">The capacity read now.</param>
    /// <param name="freeSlots">The main pack's free slots read now (<see cref="Quartermaster.PackView.MainPackFree"/>).</param>
    /// <param name="apply">False: only say which would be withdrawn, and withdraw none.</param>
    public List<uint> Refit(int burden, int capacity, int freeSlots, bool apply = true)
    {
        var withdrawn = new List<uint>();
        var line = LoadLinePercent;
        var limit = Math.Max((long)capacity * line, (long)Burden * 100); // M6 14 hour load: a swap planned at a burden over the line never made her heavier; the check holds it to the same bound
        var slots = freeSlots;
        var merges = new MergeLedger();
        var carried = (long)burden;
        foreach (var guid in _kept.ToArray())
        {
            var item = Items.First(i => i.Guid == guid);
            var main = JobOf(guid) == PackJob.Main;
            if (item.IsMoney || (item.Rare && (!main || slots > 0)))
            {
                carried += item.IsMoney ? 0 : item.Burden;
                if (main && !merges.Take(item))
                {
                    slots--;
                }

                continue;
            }

            var over = OverLine.FirstOrDefault(o => o.Guid == guid);
            var bound = over.Guid == guid && guid != 0 ? Math.Max((long)capacity * over.OverPercent, limit) : limit; // M6 sprint (m6-cantrip-over-line): a piece taken over the line is held to its own limit
            if (main && !merges.Fits(item) && slots <= (MageLootRules.HoldsReserve(item, _byGuid[guid] == MageLootVerdict.KitStone) ? _rules.Thresholds.SlotsKeptFree : 0))
            {
                if (apply)
                {
                    Withdraw(guid, MageLootVerdict.Slots, string.Create(CultureInfo.InvariantCulture, $"no free slot when read again ({freeSlots} free, {_rules.Thresholds.SlotsKeptFree} kept free)"));
                }

                withdrawn.Add(guid);
            }
            else if (line > 0 && (capacity <= 0 || (carried + item.Burden) * 100 > bound))
            {
                if (apply)
                {
                    Withdraw(guid, MageLootVerdict.Load, string.Create(CultureInfo.InvariantCulture, $"over the load line when read again (burden {carried} + {item.Burden} against {(bound == limit ? line : over.OverPercent)}% of {capacity})"));
                }

                withdrawn.Add(guid);
            }
            else
            {
                carried += item.Burden;
                if (main && !merges.Take(item))
                {
                    slots--;
                }
            }
        }

        return withdrawn;
    }

    /// <summary>
    /// M6 14 keep every great cantrip: one line per great-cantrip piece the plan makes room for (<c>loot: make room for '&lt;piece&gt;' ...: drop &lt;n&gt; sell loot item(s) ...</c>), with every drop it plans by name, value, burden and value per
    /// burden; and one loud line per piece it could not (<c>loot: NO ROOM for the great cantrip '&lt;piece&gt;' ...</c>).
    /// </summary>
    public IEnumerable<string> RoomLines()
    {
        var line = LoadLinePercent;
        var lineText = line <= 0 ? "no load line" : string.Create(CultureInfo.InvariantCulture, $"load line {line}% = {(long)Capacity * line / 100}");
        foreach (var piece in RoomMadeFor)
        {
            var item = Items.First(i => i.Guid == piece);
            var mine = Drops.Where(d => d.ForGuid == piece).ToList();
            var list = string.Join(", ", mine.Select(d => string.Create(CultureInfo.InvariantCulture, $"'{d.Loot.Name}' 0x{d.Loot.Guid:X8} value {d.Loot.Value} burden {d.Loot.Burden} v/b {CantripRoom.Ratio(d.Loot.ValuePerBurden)}")));
            if (mine[0].Upgrade && !mine[0].Want)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"loot: make room for the wear upgrade '{item.Name}' 0x{item.Guid:X8} (burden {item.Burden}): drop {list}");
                continue;
            }

            if (mine[0].Swap)
            {
                // M6 14 hour load (the owner, 2026-11-16): the swap, with every number (M6 14: by value where the slots bind)
                yield return string.Create(
                    CultureInfo.InvariantCulture,
                    $"loot: swap: take '{item.Name}' 0x{item.Guid:X8} (value {item.Value ?? 0}, burden {item.Burden}, v/b {CantripRoom.Ratio(item.ValuePerBurden)}): burden {Burden} of {Capacity} ({lineText}), {FreeSlots} free slot(s): drop {mine.Count} sell loot item(s) {(mine[0].BySlot ? "of a lower value (the slots bind, the burden does not: a slot is worth its item's value)" : "of a lower value per burden")}, burden {mine.Sum(d => d.Loot.Burden)}, value {mine.Sum(d => d.Loot.Value)}, the lowest first: {list}");
                continue;
            }

            var lower = mine.Count(d => d.Loot.Cantrips.Any);
            var order = lower == 0 ? "the lowest value per burden first" : string.Create(CultureInfo.InvariantCulture, $"the plain loot first, the lowest value per burden first, then {lower} cantrip piece(s) of a lower grade, the lowest first");
            yield return mine[0].ForCantrips is { } cantrips
                ? string.Create(
                    CultureInfo.InvariantCulture,
                    $"loot: make room for the cantrip piece '{item.Name}' 0x{item.Guid:X8} ({cantrips}; value {item.Value ?? 0}, burden {item.Burden}): burden {Burden} of {Capacity} ({lineText}), {FreeSlots} free slot(s): drop {mine.Count} item(s), burden {mine.Sum(d => d.Loot.Burden)}, value {mine.Sum(d => d.Loot.Value)}, {order}: {list}")
                : string.Create(
                    CultureInfo.InvariantCulture,
                    $"loot: make room for {(mine[0].Want ? "the wanted item" : "the great cantrip")} '{item.Name}' 0x{item.Guid:X8} ({item.KeepAside}; value {item.Value ?? 0}, burden {item.Burden}): burden {Burden} of {Capacity} ({lineText}), {FreeSlots} free slot(s): drop {mine.Count} sell loot item(s), burden {mine.Sum(d => d.Loot.Burden)}, value {mine.Sum(d => d.Loot.Value)}, {order}: {list}");
        }

        if (Drops.Where(d => d.Reserve).ToList() is { Count: > 0 } reserve)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"loot: the slots kept free: {FreeSlots} free slot(s) of the {_rules.Thresholds.SlotsKeptFree} kept: drop {reserve.Count} sell loot item(s), the lowest value first: {string.Join(", ", reserve.Select(d => string.Create(CultureInfo.InvariantCulture, $"'{d.Loot.Name}' 0x{d.Loot.Guid:X8} value {d.Loot.Value} burden {d.Loot.Burden}")))}");
        }

        foreach (var o in OverLine)
        {
            var item = Items.First(i => i.Guid == o.Guid);
            yield return string.Create(CultureInfo.InvariantCulture, $"loot: over the load line for {(o.Want ? "the wanted item" : "the great cantrip")} '{o.Name}' 0x{o.Guid:X8} ({item.KeepAside}; value {item.Value ?? 0}, burden {o.Burden}): {o.LineWhy}; what she may not drop already passes the line with it, so no drop is made for the line: it is taken over the line, under {o.OverPercent}% = {(long)Capacity * o.OverPercent / 100} ({o.OverWhy}); {(o.Want ? "the hunt is for it (m6-want-over-line)" : "great cantrips first (m6-cantrip-over-line)")}");
        }

        foreach (var s in Shorts)
        {
            var item = Items.First(i => i.Guid == s.Guid);
            if (item.IsWearUpgrade && !item.GreatCantrip && !s.Want)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"loot: NO ROOM for the wear upgrade '{s.Name}' 0x{s.Guid:X8} (burden {s.Burden}): {s.Why}");
                continue;
            }

            yield return s.Cantrips is { } cantrips
                ? string.Create(CultureInfo.InvariantCulture, $"loot: NO ROOM for the cantrip piece '{s.Name}' 0x{s.Guid:X8} ({cantrips}; burden {s.Burden}): {s.Why}; no plain loot and no cantrip piece of a lower grade is left to drop, so it is left on the corpse ({(s.Verdict == MageLootVerdict.Slots ? "no free slot" : "over the load line")}) and the full-pack trip is due (m6-pack-room)")
                : s.Want
                ? string.Create(CultureInfo.InvariantCulture, $"loot: NO ROOM for the wanted item '{s.Name}' 0x{s.Guid:X8} ({item.KeepAside}; burden {s.Burden}): {s.Why}; nothing droppable is left, so it is left on the corpse ({(s.Verdict == MageLootVerdict.Slots ? "no free slot" : "over the load line")}) and the full-pack trip is due (m6-want-room)")
                : string.Create(CultureInfo.InvariantCulture, $"loot: NO ROOM for the great cantrip '{s.Name}' 0x{s.Guid:X8} ({item.KeepAside}; burden {s.Burden}): {s.Why}; it is left on the corpse ({(s.Verdict == MageLootVerdict.Slots ? "no free slot" : "over the load line")}) and the full-pack trip is due (m6-pack-room)");
        }

        foreach (var s in SwapShorts)
        {
            var item = Items.First(i => i.Guid == s.Guid);
            yield return string.Create(CultureInfo.InvariantCulture, $"loot: no swap for '{s.Name}' 0x{s.Guid:X8} (value {item.Value ?? 0}, burden {s.Burden}, v/b {CantripRoom.Ratio(item.ValuePerBurden)}): {s.Why}; it is left ({(s.Verdict == MageLootVerdict.Slots ? "no free slot" : "over the load line")})");
        }
    }

    /// <summary>The rule that made the plan.</summary>
    public MageLootRules Rules => _rules;

    /// <summary>True when the corpse is the player's own: nothing is kept (the death handler's).</summary>
    public bool OwnCorpse { get; }

    /// <summary>The burden the plan started from.</summary>
    public int Burden { get; }

    /// <summary>The capacity the plan used.</summary>
    public int Capacity { get; }

    /// <summary>The main pack's free slots the plan started from.</summary>
    public int FreeSlots { get; }

    /// <summary>The corpse's items, in its order.</summary>
    public IReadOnlyList<MageLootItem> Items { get; }

    /// <summary>The verdict of each item, in the corpse's order.</summary>
    public IReadOnlyList<MageLootVerdict> Verdicts { get; }

    /// <summary>The guids to keep, in the order the rule ranked them (pyreals first).</summary>
    public IReadOnlyList<uint> Kept { get; }

    /// <summary>The sum of the kept items' Values.</summary>
    public long KeptValue { get; private set; }

    /// <summary>The sum of the kept items' burdens.</summary>
    public long KeptBurden { get; private set; }

    /// <summary>The items left for <paramref name="verdict"/>.</summary>
    public int Count(MageLootVerdict verdict) => _counts[(int)verdict];

    /// <summary>True for a verdict that takes the item.</summary>
    /// <param name="verdict">The verdict.</param>
    public static bool IsKept(MageLootVerdict verdict) => verdict is MageLootVerdict.Keep or MageLootVerdict.Pyreals or MageLootVerdict.KeepAside or MageLootVerdict.KitStone or MageLootVerdict.Rare or MageLootVerdict.Salvage;

    /// <summary>The Value the plan read for <paramref name="guid"/>, or 0 for an item it does not know or one with none.</summary>
    public long ValueOf(uint guid)
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i].Guid == guid)
            {
                return Items[i].Value ?? 0;
            }
        }

        return 0;
    }

    /// <summary>The verdict for <paramref name="guid"/>, or null when the plan does not know the item.</summary>
    public MageLootVerdict? VerdictOf(uint guid) => _byGuid.TryGetValue(guid, out var verdict) ? verdict : null;

    /// <summary>M5 7 D121: the job of the pack a kept item goes into (<see cref="PackJob.Main"/> for the main pack, and for an item the plan does not route).</summary>
    public PackJob JobOf(uint guid) => _into.TryGetValue(guid, out var to) ? to.Job : PackJob.Main;

    /// <inheritdoc/>
    public override uint DestinationOf(WorldObject item, GameState state)
    {
        ArgumentNullException.ThrowIfNull(item);
        return _into.TryGetValue(item.Guid, out var to) ? to.Container : 0;
    }

    /// <summary>M5 7 D121: the side packs the plan routes kept items into, as the log prints it (<c>; to the components pack 2, the review pack 1</c>), or empty when everything goes to the main pack.</summary>
    public string RouteSummary()
    {
        if (_into.Count == 0)
        {
            return string.Empty;
        }

        var parts = _into.Values.GroupBy(v => v.Job).OrderBy(g => g.Key).Select(g => string.Create(CultureInfo.InvariantCulture, $"the {PackLayout.Word(g.Key)} pack {g.Count()}"));
        return "; to " + string.Join(", ", parts);
    }

    /// <inheritdoc/>
    public override LootDecision Decide(WorldObject? item, in LootContext context)
    {
        if (item is null)
        {
            return LootDecision.NotResolved;
        }

        if (context.Inventory is { } inventory && inventory.Find(item.Guid).Held)
        {
            return LootDecision.AlreadyHeld;
        }

        return VerdictOf(item.Guid) switch
        {
            MageLootVerdict.Keep or MageLootVerdict.Pyreals or MageLootVerdict.KeepAside or MageLootVerdict.KitStone or MageLootVerdict.Rare or MageLootVerdict.Salvage => LootDecision.Take,
            MageLootVerdict.ValueUnknown or MageLootVerdict.ValuePerBurden or MageLootVerdict.Payout or MageLootVerdict.SmallCoinPile => LootDecision.Value,
            MageLootVerdict.NotSold => LootDecision.Type,
            MageLootVerdict.Load or MageLootVerdict.Slots or MageLootVerdict.TooHeavy or MageLootVerdict.HeavyNotUpgrade or MageLootVerdict.NextDrop => LootDecision.Burden,
            MageLootVerdict.AlreadyHeld => LootDecision.AlreadyHeld,
            MageLootVerdict.OwnCorpse => LootDecision.Type,
            MageLootVerdict.SigilReviewFull => LootDecision.Type,
            MageLootVerdict.Ditched or MageLootVerdict.PotionUnused or MageLootVerdict.DefenceSkill or MageLootVerdict.UntrainedScroll or MageLootVerdict.StoneKeepFull => LootDecision.Type, // M6 sprint (m6-loot-drinks-ditched, m6-loot-potions-unused; a defence skill, 2026-11-22): left for what it is
            _ => LootDecision.NotResolved, // an item that arrived after the plan was made
        };
    }

    /// <inheritdoc/>
    public override string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"mage rule ({_rules.Thresholds}{(LoadLinePercent != _rules.Thresholds.LoadLinePercent ? $"; the hour's load line {LoadLinePercent}%" : string.Empty)}): keeps {Kept.Count} of {Items.Count} (value {KeptValue}, burden {KeptBurden}){(OwnCorpse ? "; the corpse is the player's own: left to the death handler" : string.Empty)}");

    /// <summary>
    /// M5 7 F30: the items the plan keeps aside as worth a look: the wands and cantrip pieces the keep-aside rule matched. M6 14 (<c>m6-lore-cantrips</c>, the count kept honest): a scroll the scroll rule keeps and a quest's want are kept aside too
    /// (<see cref="KeptAsideGuids"/>) but are not worth a look.
    /// </summary>
    public int WorthALookCount => WorthALookGuids.Count();

    /// <summary>Gear to recheck after pickup, including upgrades that matched no keep-aside rule.</summary>
    internal IEnumerable<uint> WearCandidates => Kept.Where(g => Items.Any(i => i.Guid == g && (i.Look || i.IsWearUpgrade) && !MageLootRules.IsQuestWant(i)));

    // Drop protection starts only after the server put the item in her packs. A completed keep overrides the review.
    internal void ProtectUpgrades(GameState state)
    {
        foreach (var item in Items)
        {
            if (item.IsWearUpgrade && (item.ItemType & SelfEquipJudge.CasterType) == 0 && Kept.Contains(item.Guid))
            {
                SaleDesk.For(state).ReviewHeldUpgrade(item.Guid);
            }
        }
    }

    public IEnumerable<uint> WorthALookGuids => Kept.Where(g => VerdictOf(g) == MageLootVerdict.KeepAside && Items.Any(i => i.Guid == g && i.Look));

    /// <summary>Permanent sale holds. Wren-only picks compete again at sale after later finds.</summary>
    public IEnumerable<uint> KeptAsideGuids => Kept.Where(g => VerdictOf(g) == MageLootVerdict.KeepAside &&
        !Items.Any(i => i.Guid == g && i.KeepAside is MageLootRules.FireReserve or MageLootRules.BludgeonReserve));

    /// <summary>
    /// M5 7 F30: one line per item the keep-aside rule matched, whether the plan takes it or not: <c>loot: worth a look: '&lt;name&gt;' 0x&lt;guid&gt; (&lt;bonus or cantrips&gt;)</c>, with <c>; left: &lt;why&gt;</c> when a full pack or the load line stops it.
    /// M5 7 D149: a heavy find the self-equip does not rate an upgrade has its own line instead, <c>loot: worth a look but heavy and not an upgrade: left '&lt;name&gt;' 0x&lt;guid&gt; burden &lt;b&gt; (&lt;bonus or cantrips&gt;; &lt;the judge's verb&gt;: &lt;why&gt;)</c>;
    /// a heavy one it does rate an upgrade has <c>; heavy (burden &lt;b&gt; over &lt;cap&gt;) but an upgrade: &lt;verb&gt;: &lt;why&gt;</c> on its worth-a-look line.
    /// </summary>
    public IEnumerable<string> WorthALookLines()
    {
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i].KeepAside is not { } why)
            {
                continue;
            }

            var gear = Items[i].Gear is { } judged ? judged.Verb + ": " + judged.Why : "not judged: the loot step gave no self-equip judge";
            if (Verdicts[i] == MageLootVerdict.HeavyNotUpgrade)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"loot: worth a look but heavy and not an upgrade: left '{Items[i].Name}' 0x{Items[i].Guid:X8} burden {Items[i].Burden} ({why}; {gear})");
                continue;
            }

            // M6 14 keep every great cantrip (the owner, 2026-11-15, amends D149): a heavy great-cantrip piece is kept whatever the self-equip says; the line says which of the two kept it
            var heavyWhy = Items[i].IsWearUpgrade || !Items[i].GreatCantrip ? "but an upgrade" : "and not an upgrade, but kept for its great cantrip (the owner, 2026-11-15)";
            var heavy = _rules.IsHeavy(Items[i]) ? string.Create(CultureInfo.InvariantCulture, $"; heavy (burden {Items[i].Burden} over {_rules.Thresholds.MaxItemBurden}) {heavyWhy}: {gear}") : string.Empty;
            var guid = Items[i].Guid;
            var mine = Drops.Where(d => d.ForGuid == guid).ToList();
            var room = mine.Count == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"; room made: {mine.Count} sell loot item(s) dropped first (burden {mine.Sum(d => d.Loot.Burden)}, value {mine.Sum(d => d.Loot.Value)})");
            var noRoom = Shorts.Any(s => s.Guid == guid) ? $", no room could be made ({(Shorts.First(s => s.Guid == guid).Want ? "a wanted item" : "a great cantrip")}): the full-pack trip is due" : string.Empty;
            room += OverLine.Any(o => o.Guid == guid) ? (OverLine.First(o => o.Guid == guid).Want ? "; taken over the load line: no drop could meet it (m6-want-over-line)" : "; taken over the load line: no drop could meet it (m6-cantrip-over-line)") : string.Empty;
            var withdrawn = WithdrawnWhy(guid) is { } off ? "; " + off : string.Empty;
            var left = Verdicts[i] switch
            {
                MageLootVerdict.Slots => "; left: no free slot" + noRoom,
                MageLootVerdict.Load => "; left: over the load line" + noRoom,
                MageLootVerdict.AlreadyHeld => "; already held",
                _ => string.Empty,
            };
            yield return string.Create(CultureInfo.InvariantCulture, $"loot: worth a look: '{Items[i].Name}' 0x{guid:X8} ({why}){heavy}{room}{left}{withdrawn}");
        }
    }

    /// <summary>The items the plan keeps (pyreals included).</summary>
    public int KeptCount => Kept.Count;

    /// <summary>The items the plan leaves, whatever the reason.</summary>
    public int LeftCount => Items.Count - Kept.Count;

    /// <summary>
    /// The decision lines (M5 7 F28, D95), one per item in the corpse's order:
    /// <c>loot: kept|left &lt;name&gt; value &lt;v&gt; burden &lt;b&gt; v/b &lt;x&gt; (floor &lt;f&gt;[, type not sold here][, &lt;why left&gt;])</c>. The v/b is "-" for a weightless item. "type not sold here" says that no vendor of the ground buys the item's type (whatever the
    /// verdict); the why-left is named when the floor is not the reason (unknown value, the load line, no free slot, already held, the own corpse).
    /// </summary>
    public IEnumerable<string> DecisionLines()
    {
        for (var i = 0; i < Items.Count; i++)
        {
            var item = Items[i];
            var verdict = Verdicts[i];
            var kept = IsKept(verdict);
            var ratio = item.Burden <= 0 ? "-" : item.ValuePerBurden.ToString("0.##", CultureInfo.InvariantCulture);
            var why = verdict switch
            {
                MageLootVerdict.ValueUnknown => ", value unknown",
                MageLootVerdict.Load => ", over the load line",
                MageLootVerdict.Slots => ", no free slot",
                MageLootVerdict.AlreadyHeld => ", already held",
                MageLootVerdict.OwnCorpse => ", the own corpse",
                MageLootVerdict.TooHeavy => ", too heavy",
                MageLootVerdict.Payout => _rules.Thresholds.OwnerFloor is { } owner ? ", under " + owner : ", under the payout floor",
                MageLootVerdict.SmallCoinPile => _rules.Thresholds.SmallestCoinPile == MageLootThresholds.NoCoin ? ", coin is left (smallest_coin_pile = off): its pick-up earns less a second than the items her floors take" : string.Create(CultureInfo.InvariantCulture, $", a coin pile under {_rules.Thresholds.SmallestCoinPile} pyreals (smallest_coin_pile): its pick-up earns less a second than the hunt"),
                MageLootVerdict.KeepAside => ", worth a look",
                MageLootVerdict.Rare => ", a rare find",
                MageLootVerdict.KitStone => ", for the kit's mana stones",
                MageLootVerdict.Keep when item.Heals => ", to heal and drink with",
                MageLootVerdict.SigilReviewFull => ", already carrying a batch of this colour for Aetheria review",
                MageLootVerdict.Salvage => ", for salvage",
                MageLootVerdict.StoneKeepFull => string.Create(CultureInfo.InvariantCulture, $", a mana stone past the kit's keep of {ItemManaKeeper.StoneTarget}: no more are picked up (the owner, 2026-11-26)"),
                MageLootVerdict.HeavyNotUpgrade => ", worth a look but heavy and not an upgrade",
                MageLootVerdict.NextDrop => ", the swap's next drop: " + NextDropWhy(item.Guid), // M6 sprint (m6-loot-next-drop)
                MageLootVerdict.Ditched => ", a drink she uses while the stamina dance covers her mana: no drink is kept, so none is picked up (m6-loot-drinks-ditched)",
                MageLootVerdict.PotionUnused => ", a potion she does not drink: no drink is looted to sell (m6-loot-potions-unused)",
                MageLootVerdict.DefenceSkill => ", it needs " + item.DefenceSkill + ": a piece that needs a defence skill is never picked up (the owner, 2026-11-22)",
                MageLootVerdict.UntrainedScroll => ", " + item.UntrainedScroll,
                _ => string.Empty,
            };
            if (item.Salvage == SalvageMode.Report)
            {
                why += ", salvage = report: it would be picked up for salvage";
            }

            if (item.KeepAside is null && item.IsWearUpgrade)
            {
                why += ", a wear upgrade ranked first (" + item.Gear!.Verb + ")"; // M6 14 (m6-lore-cantrips)
            }

            if (item.Gear is { Location: (uint)EquipMask.MeleeWeapon or (uint)EquipMask.Shield } hands)
            {
                why += ", for the hands: " + hands.Why;
            }

            if (!item.GreatCantrip && Drops.Count(d => d.Swap && d.ForGuid == item.Guid) is > 0 and var swappedFor)
            {
                why += string.Create(CultureInfo.InvariantCulture, $", a swap: room made by dropping {swappedFor} sell loot item(s) {(Drops.First(d => d.Swap && d.ForGuid == item.Guid).BySlot ? "of a lower value (the slots bind)" : "of a lower value per burden")}"); // M6 14 hour load
            }
            else if (!item.GreatCantrip && SwapShorts.Any(s => s.Guid == item.Guid))
            {
                why += ", no swap could make room";
            }

            if (!item.GreatCantrip && OverLine.FirstOrDefault(o => o.Guid == item.Guid) is { Want: true })
            {
                why += ", a wanted item: taken over the load line, no drop could meet it (m6-want-over-line)"; // M6 sprint (m6-want-over-line, section 157)
            }

            if (item.GreatCantrip)
            {
                // M6 14 keep every great cantrip: the room made for it, or that none could be
                var guid = item.Guid;
                var dropsFor = Drops.Count(d => d.ForGuid == guid);
                why += OverLine.Any(o => o.Guid == guid) ? string.Create(CultureInfo.InvariantCulture, $", a great cantrip: taken over the load line, no drop could meet it{(dropsFor > 0 ? $" ({dropsFor} sell loot item(s) dropped for the slot or the body's limit)" : string.Empty)} (m6-cantrip-over-line)")
                    : dropsFor > 0 ? string.Create(CultureInfo.InvariantCulture, $", a great cantrip: room made by dropping {dropsFor} sell loot item(s)")
                    : Shorts.Any(s => s.Guid == guid) ? ", a great cantrip: NO ROOM could be made" : ", a great cantrip";
            }

            if (!item.GreatCantrip && !MageLootRules.IsQuestWant(item) && item.Cantrips.Any && verdict is MageLootVerdict.Keep or MageLootVerdict.KeepAside or MageLootVerdict.Load or MageLootVerdict.Slots)
            {
                // a piece with any cantrip: no floor left it; the room made for it, or that none could be
                var guid = item.Guid;
                var dropsFor = Drops.Count(d => d.ForGuid == guid);
                why += dropsFor > 0 ? string.Create(CultureInfo.InvariantCulture, $", a cantrip piece ({item.Cantrips}): room made by dropping {dropsFor} item(s)")
                    : Shorts.Any(s => s.Guid == guid) ? $", a cantrip piece ({item.Cantrips}): NO ROOM could be made"
                    : $", a cantrip piece ({item.Cantrips})";
            }

            var thresholds = _rules.Thresholds;
            var payout = thresholds.MinPayout > 0 || thresholds.Buyers.Count > 0 ? string.Create(CultureInfo.InvariantCulture, $" payout {(item.IsMoney ? item.Value ?? 0 : thresholds.PayoutOf(item.ItemType, item.Value ?? 0))}") : string.Empty;
            var limits = (thresholds.MinPayout > 0 ? string.Create(CultureInfo.InvariantCulture, $", min payout {thresholds.MinPayout}") : string.Empty) + (thresholds.MaxItemBurden > 0 ? string.Create(CultureInfo.InvariantCulture, $", max burden {thresholds.MaxItemBurden}") : string.Empty);
            var unsold = !item.IsMoney && !_rules.IsSoldHere(item) ? ", type not sold here" : string.Empty;
            yield return string.Create(
                CultureInfo.InvariantCulture,
                $"loot: {(kept ? "kept" : "left")} {item.Name} value {item.Value?.ToString(CultureInfo.InvariantCulture) ?? "unknown"} burden {item.Burden} v/b {ratio}{payout} (floor {thresholds.MinValuePerBurden:0.##}{limits}{unsold}{why})");
        }
    }

    /// <summary>The plan as the log prints it: the counts by verdict and the kept items' names in the order they are taken.</summary>
    public string Summary()
    {
        var list = new System.Text.StringBuilder();
        foreach (var guid in Kept)
        {
            for (var i = 0; i < Items.Count; i++)
            {
                if (Items[i].Guid == guid)
                {
                    list.Append(list.Length == 0 ? string.Empty : ", ").Append(CultureInfo.InvariantCulture, $"'{Items[i].Name}' (value {Items[i].Value ?? 0}, burden {Items[i].Burden})");
                }
            }
        }

        return string.Create(
            CultureInfo.InvariantCulture,
            $"keep {Kept.Count} of {Items.Count} (pyreals={Count(MageLootVerdict.Pyreals)} ranked={Count(MageLootVerdict.Keep)} value_per_burden={Count(MageLootVerdict.ValuePerBurden)} unknown_value={Count(MageLootVerdict.ValueUnknown)} not_sold={Count(MageLootVerdict.NotSold)} load={Count(MageLootVerdict.Load)} slots={Count(MageLootVerdict.Slots)} held={Count(MageLootVerdict.AlreadyHeld)} own_corpse={Count(MageLootVerdict.OwnCorpse)} too_heavy={Count(MageLootVerdict.TooHeavy)} payout_floor={Count(MageLootVerdict.Payout)} worth_a_look={WorthALookCount}{(Count(MageLootVerdict.HeavyNotUpgrade) > 0 ? $" heavy_not_upgrade={Count(MageLootVerdict.HeavyNotUpgrade)}" : string.Empty)}{(Count(MageLootVerdict.Rare) > 0 ? $" rare={Count(MageLootVerdict.Rare)}" : string.Empty)}{(Count(MageLootVerdict.KitStone) > 0 ? $" kit_stones={Count(MageLootVerdict.KitStone)} stones_past_keep={Count(MageLootVerdict.StoneKeepFull)}" : string.Empty)}{(Drops.Count > 0 ? $" room_drops={Drops.Count} room_dropped_burden={DroppedBurden}" : string.Empty)}{(Swaps.Any() ? $" swaps={Swaps.Count()} swap_dropped_value={Drops.Where(d => d.Swap).Sum(d => d.Loot.Value)}" : string.Empty)}{(SwapShorts.Count > 0 ? $" no_swap={SwapShorts.Count}" : string.Empty)}{(Shorts.Count > 0 ? $" no_room={Shorts.Count}" : string.Empty)}{(OverLine.Count > 0 ? $" over_line={OverLine.Count}" : string.Empty)}{(Count(MageLootVerdict.NextDrop) > 0 ? $" next_drop={Count(MageLootVerdict.NextDrop)}" : string.Empty)}{(Count(MageLootVerdict.Ditched) > 0 ? $" drinks_ditched={Count(MageLootVerdict.Ditched)}" : string.Empty)}{(Count(MageLootVerdict.PotionUnused) > 0 ? $" potions_unused={Count(MageLootVerdict.PotionUnused)}" : string.Empty)}{(Count(MageLootVerdict.SmallCoinPile) > 0 ? $" small_coin_piles={Count(MageLootVerdict.SmallCoinPile)}" : string.Empty)}); value {KeptValue}, burden {KeptBurden}{(list.Length == 0 ? string.Empty : ": " + list)}");
    }
}

/// <summary>
/// The room of the held stacks a plan's pick-ups merge into, used up in the plan's order: a pick-up that fits what is left of its target's room takes no slot, one that does not takes one. Coin merges into the held coin
/// (<see cref="MageLootItem.MergesIntoHeld"/>; live 2026-12-13T15:32:34Z: two pyreal pick-ups merged into 0x8000281A and took no slot).
/// </summary>
internal sealed class MergeLedger
{
    private readonly Dictionary<uint, long> _left = [];

    /// <summary>True when <paramref name="item"/> would merge into what is left of its target's room, taking none of it.</summary>
    /// <param name="item">The pick-up.</param>
    public bool Fits(in MageLootItem item) => item.MergesIntoHeld && _left.GetValueOrDefault(item.MergeInto, item.MergeRoom) >= item.StackSize;

    /// <summary>Takes the room for <paramref name="item"/>; true when it merges (no slot), false when it needs a slot.</summary>
    /// <param name="item">The pick-up.</param>
    public bool Take(in MageLootItem item)
    {
        if (!Fits(in item))
        {
            return false;
        }

        _left[item.MergeInto] = _left.GetValueOrDefault(item.MergeInto, item.MergeRoom) - item.StackSize;
        return true;
    }
}
