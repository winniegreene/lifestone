using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 14 keep every great cantrip (the owner, 2026-11-15): one piece of sell loot she carries in her main pack, as the make-room rule reads it (<see cref="CantripRoom.SellLoot"/>): a piece the rule book's verdict sells and no
/// keep of the field stands on.
/// </summary>
/// <param name="Guid">The item's object id.</param>
/// <param name="Name">The item's name, for the log.</param>
/// <param name="Value">The Value of the whole stack.</param>
/// <param name="Burden">The burden of the whole stack.</param>
/// <param name="Rule">The pack rule that sells it (the verdict's row: <c>gear-loot</c>, <c>trade-goods</c>, <c>scrolls</c>, a components row and the like).</param>
/// <param name="Cantrips">The grade of the cantrips it casts (<see cref="CantripGrade"/>; none for plain loot): such a piece is dropped only for a piece of a higher grade, after all the plain loot.</param>
public readonly record struct CarriedLoot(uint Guid, string Name, long Value, long Burden, string Rule = "gear-loot", CantripGrade Cantrips = default)
{
    internal uint ItemType { get; init; }

    /// <summary>The value per burden unit: infinite for a weightless item with a value, 0 for one without.</summary>
    public double ValuePerBurden => Value <= 0 ? 0 : Burden <= 0 ? double.PositiveInfinity : (double)Value / Burden;
}

/// <summary>M6 14 keep every great cantrip: one drop the loot plan makes room with: the sell loot dropped and the great-cantrip piece it makes room for (or, M6 14 hour load, the better sell loot it is swapped for).</summary>
/// <param name="Loot">The sell loot dropped.</param>
/// <param name="ForGuid">The great-cantrip piece's guid, or the swap's find's.</param>
/// <param name="ForName">The great-cantrip piece's name, or the swap's find's.</param>
/// <param name="Swap">M6 14 hour load (the owner, 2026-11-16): true when the drop is a swap's: the find is sell loot of a higher value per burden.</param>
/// <param name="ForRatio">M6 14 hour load: the swap's find's value per burden (0 for a great cantrip's drop).</param>
/// <param name="BySlot">M6 14 (the slots): true when the swap's measure is the value (the slots bind, the burden does not).</param>
/// <param name="ForValue">M6 14 (the slots): the swap's find's value.</param>
/// <param name="Want">M6 14 want room: true when the drop makes room for the item the fight's quest wants (<see cref="MageLootRules.IsQuestWant"/>), which outranks every sell loot line.</param>
/// <param name="Reserve">True when the drop makes the slots kept free whole again (<c>pack_slots_kept_free</c>), for no find of the corpse.</param>
/// <param name="ForCantrips">The cantrips of the piece the drop makes room for when it is no useful great cantrip (<see cref="CantripGrade"/>), or null.</param>
public readonly record struct RoomDrop(CarriedLoot Loot, uint ForGuid, string ForName, bool Swap = false, double ForRatio = 0, bool BySlot = false, long ForValue = 0, bool Want = false, string? ForCantrips = null, bool Reserve = false)
{
    internal bool Upgrade { get; init; }

    /// <summary>What the dropped item is, for its line: sell loot, or a cantrip piece of a lower grade.</summary>
    private string What => Loot.Cantrips.Any ? "a cantrip piece of a lower grade: " + Loot.Cantrips : "sell loot, the lowest value per burden she carries";

    /// <summary>The line the drop logs before it is sent: what, its value, burden and value per burden, and why.</summary>
    public string Reason => Reserve
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} v/b {CantripRoom.Ratio(Loot.ValuePerBurden)} (pack rule {Loot.Rule}: sell loot, the lowest value she carries) to make the slots kept free whole again")
        : Want
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} v/b {CantripRoom.Ratio(Loot.ValuePerBurden)} (pack rule {Loot.Rule}: {What}) to make room for the wanted item '{ForName}' 0x{ForGuid:X8} (m6-want-room: a quest's want outranks every sell loot line)")
        : Upgrade
        ? string.Create(CultureInfo.InvariantCulture, $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} ({What}) to make room for the wear upgrade '{ForName}' 0x{ForGuid:X8}")
        : Swap && BySlot
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} v/b {CantripRoom.Ratio(Loot.ValuePerBurden)} (pack rule {Loot.Rule}: sell loot, the lowest value she carries, under the find's {ForValue}: the slots bind) to swap for the better sell loot '{ForName}' 0x{ForGuid:X8} (m6-hour-load)")
        : Swap
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} v/b {CantripRoom.Ratio(Loot.ValuePerBurden)} (pack rule {Loot.Rule}: sell loot, the lowest value per burden she carries, under the find's {CantripRoom.Ratio(ForRatio)}) to swap for the better sell loot '{ForName}' 0x{ForGuid:X8} (m6-hour-load)")
        : ForCantrips is not null
        ? string.Create(
            CultureInfo.InvariantCulture,
            $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} v/b {CantripRoom.Ratio(Loot.ValuePerBurden)} (pack rule {Loot.Rule}: {What}) to make room for the cantrip piece '{ForName}' 0x{ForGuid:X8} ({ForCantrips})")
        : string.Create(
            CultureInfo.InvariantCulture,
            $"'{Loot.Name}' 0x{Loot.Guid:X8} value {Loot.Value} burden {Loot.Burden} v/b {CantripRoom.Ratio(Loot.ValuePerBurden)} (pack rule {Loot.Rule}: {What}) to make room for the great cantrip '{ForName}' 0x{ForGuid:X8}");
}

/// <summary>M6 14 keep every great cantrip: a great-cantrip piece the plan could not make room for, with the reason (the loud line's).</summary>
/// <param name="Guid">The piece's guid.</param>
/// <param name="Name">The piece's name.</param>
/// <param name="Burden">The piece's burden.</param>
/// <param name="Verdict">What left it: <see cref="MageLootVerdict.Load"/> or <see cref="MageLootVerdict.Slots"/>.</param>
/// <param name="Why">Why no room could be made.</param>
/// <param name="Want">M6 14 want room: true for the item the fight's quest wants (its line is an error).</param>
/// <param name="Cantrips">The cantrips of a piece that is no useful great cantrip (<see cref="CantripGrade"/>), or null.</param>
public readonly record struct RoomShort(uint Guid, string Name, long Burden, MageLootVerdict Verdict, string Why, bool Want = false, string? Cantrips = null);

/// <summary>
/// M6 sprint (<c>m6-cantrip-over-line</c>): a great-cantrip piece the plan takes over the load line because no drop of sell loot could bring her under it (what she may not drop already passes it with the piece).
/// </summary>
/// <param name="Guid">The piece's guid.</param>
/// <param name="Name">The piece's name.</param>
/// <param name="Burden">The piece's burden.</param>
/// <param name="LineWhy">Why no drop could meet the load line (the make-room rule's own words and numbers).</param>
/// <param name="OverPercent">The line it is taken under instead, in percent of the capacity (<see cref="CantripOverLine"/>).</param>
/// <param name="OverWhy">What that line is.</param>
/// <param name="Want">M6 sprint (<c>m6-want-over-line</c>, section 157): a quest's wanted item taken over the line (<see cref="CantripOverLine.ForWant"/>), not a great cantrip.</param>
public readonly record struct RoomOver(uint Guid, string Name, long Burden, string LineWhy, int OverPercent, string OverWhy, bool Want = false);

/// <summary>
/// M6 sprint (<c>m6-cantrip-over-line</c>): how far past the load line a great-cantrip piece may be taken when no drop can meet the line: the lowest of three limits, each read live, never a hand-set number.
/// </summary>
/// <param name="Percent">The limit, in percent of the capacity now.</param>
/// <param name="Why">The three limits read and the one that sets it, for the log.</param>
/// <param name="SetBy">The limit that sets it: 'a' the hour load's top, 'b' the jump's cap, 'c' strictly under 200% of her unbuffed capacity.</param>
public readonly record struct CantripOverLine(int Percent, string Why, char SetBy)
{
    /// <summary>
    /// The load at which ACE's load modifier reaches 0 (<c>EncumbranceSystem.GetBurdenMod</c>: 1 under 100%, 2 - burden from 100% to 200%, 0 from 200%; Physics/Common/EncumbranceSystem.cs 32-40 @95ef426d). It scales her run skill in
    /// <c>MovementSystem.GetRunRate</c> and her jump in <c>GetJumpHeight</c> (Physics/Animation/MovementSystem.cs 12 and 22): at 200% her Run skill counts for nothing and her jump falls to its floor. A take never reaches it.
    /// </summary>
    public const int BurdenModZeroPercent = 200;

    /// <summary>
    /// The limit now, the lowest of:
    /// <list type="bullet">
    /// <item>(a) the highest load line the owner allows on this job and ground now: the hour load's top (<see cref="CycleLoad.TopPercent"/>: 150% on the level-up job in a known dungeon, m6/safe-load), or the line itself where no hour
    /// load applies (null here: then nothing goes over the line);</item>
    /// <item>(b) on a ground with jumps, the highest load her flight clears the longest jump at (<see cref="JumpLoadCap"/>, read live by the comfort rule, <see cref="CycleLoad.JumpCapPercent"/>); not read, nothing goes over the line
    /// (the pit-hold);</item>
    /// <item>(c) strictly under <see cref="BurdenModZeroPercent"/> of the capacity her base Strength gives (<see cref="Fighter.LootContext.CapacityOf"/>): the margin is the share of the capacity her Strength lines give, which a lapse
    /// takes away without a pick-up (ACE reads the current Strength, Player_Inventory.cs 46-51 @95ef426d), and one burden unit for the strict bound.</item>
    /// </list>
    /// </summary>
    /// <param name="hourTopPercent">(a): the hour load's top, or null where no hour load applies.</param>
    /// <param name="hasJumps">True when the ground's walk takes a running jump.</param>
    /// <param name="jumpCapPercent">(b): the jump's cap read live, or null.</param>
    /// <param name="capacity">The capacity now (Strength with the registry applied).</param>
    /// <param name="baseCapacity">The capacity at her base Strength.</param>
    public static CantripOverLine? For(int? hourTopPercent, bool hasJumps, int? jumpCapPercent, int capacity, int baseCapacity)
    {
        if (hourTopPercent is not { } top || capacity <= 0 || (hasJumps && jumpCapPercent is null))
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var floor = Math.Min(capacity, baseCapacity > 0 ? baseCapacity : capacity);
        var stop = (int)((((2L * floor) - 1) * 100) / capacity); // the largest whole percent of the capacity now whose burden stays at most 2 x the unbuffed capacity - 1
        var (percent, setBy) = (top, 'a');
        if (hasJumps && jumpCapPercent is { } jump && jump < percent)
        {
            (percent, setBy) = (jump, 'b');
        }

        if (stop < percent)
        {
            (percent, setBy) = (stop, 'c');
        }

        var jumps = hasJumps ? string.Create(c, $"(b) the jump's cap {jumpCapPercent}% (read live)") : "(b) no jump on this ground";
        var why = string.Create(
            c,
            $"the lowest of (a) the hour load's top {top}% (the highest line the owner allows on this job and ground now), {jumps}, (c) {stop}%: strictly under {BurdenModZeroPercent}% of {floor}, the capacity her base Strength gives (2 x {floor} - 1 = {(2L * floor) - 1} burden; ACE's load modifier is 0 from {BurdenModZeroPercent}%, EncumbranceSystem.cs 32-40 @95ef426d): ({setBy}) sets it");
        return new(percent, why, setBy);
    }

    /// <summary>
    /// M6 sprint (<c>m6-want-over-line</c>, docs/session.md section 157; run 13, 2026-11-22 03:03:46 UTC: a Pyreal Mote of burden 1, the item the Atlan wand's hunt was for, was left "over the load line" at 29,140 of 22,800 while
    /// what she may not drop already weighed 26,925 and she carried 53 burden of sell loot): how far past the load line a quest's wanted item may be taken when no drop can meet the line. The limits are <see cref="For"/>'s, with
    /// one change: where no hour load runs (an errand's hunt), (a) is no limit, because the hunt exists for the item and a sale trip cannot take her under the line (it sells no kit, no worn piece and no kept-aside piece); (b)
    /// and (c), the body's own limits, hold as they do for a great cantrip. With an hour load running, <see cref="For"/> answers.
    /// </summary>
    /// <param name="hourTopPercent">(a): the hour load's top, or null where no hour load applies.</param>
    /// <param name="hasJumps">True when the ground's walk takes a running jump.</param>
    /// <param name="jumpCapPercent">(b): the jump's cap read live, or null.</param>
    /// <param name="capacity">The capacity now (Strength with the registry applied).</param>
    /// <param name="baseCapacity">The capacity at her base Strength.</param>
    public static CantripOverLine? ForWant(int? hourTopPercent, bool hasJumps, int? jumpCapPercent, int capacity, int baseCapacity)
    {
        if (hourTopPercent is not null)
        {
            return For(hourTopPercent, hasJumps, jumpCapPercent, capacity, baseCapacity);
        }

        if (capacity <= 0 || (hasJumps && jumpCapPercent is null))
        {
            return null;
        }

        var c = CultureInfo.InvariantCulture;
        var floor = Math.Min(capacity, baseCapacity > 0 ? baseCapacity : capacity);
        var stop = (int)((((2L * floor) - 1) * 100) / capacity); // as For's (c)
        var (percent, setBy) = (stop, 'c');
        if (hasJumps && jumpCapPercent is { } jump && jump < percent)
        {
            (percent, setBy) = (jump, 'b');
        }

        var jumps = hasJumps ? string.Create(c, $"(b) the jump's cap {jumpCapPercent}% (read live)") : "(b) no jump on this ground";
        var why = string.Create(
            c,
            $"a quest's wanted item with no hour load running: (a) no limit (the hunt is for the item; a sale trip sells no kit, worn or kept-aside piece), the lower of {jumps}, (c) {stop}%: strictly under {BurdenModZeroPercent}% of {floor}, the capacity her base Strength gives (2 x {floor} - 1 = {(2L * floor) - 1} burden; ACE's load modifier is 0 from {BurdenModZeroPercent}%, EncumbranceSystem.cs 32-40 @95ef426d): ({setBy}) sets it");
        return new(percent, why, setBy);
    }
}

/// <summary>
/// M6 14 keep every great cantrip (the owner's ruling, 2026-11-15: asked whether she was looting and saving all major cantrips then a ruling that these must be kept; live ladder27-29: of 14 Major-cantrip pieces seen from 01:46 UTC she took 2, the other 12 were left on the
/// corpse over the load line while her pack held 17,664 of 17,850 in ordinary sell loot). A great-cantrip piece (<see cref="MageLootItem.GreatCantrip"/>) outranks every piece of sell loot: when the load line or the slots would refuse it, she
/// makes room by dropping, from her main pack, the sell loot with the lowest value per burden first, until the piece fits under the line and a slot is free (<see cref="MageLootRules.Plan"/> plans it; the fight's loot step drops, checks and
/// takes). This class reads what she carries that may be dropped (<see cref="SellLoot"/>) and says what fills the pack when nothing may (<see cref="PackFill"/>).
/// </summary>
/// <remarks>
/// <para><b>What may be dropped</b> (M6 16 E5c2). Only a main-pack item, not worn, that the rule book's verdict sells (<see cref="SaleVerdict.Of"/>: the one answer the town trip's sale gives, docs/pack-rules.md), and on which
/// none of the field's own keeps stands (<see cref="FieldKeep"/>, the one place they are named, each with its reason). Before this slice the rule had a list of its own (<c>WhyKept</c>) and then asked the table's middle part.
/// What changed with the move, by name: a scroll the every-spell rule keeps is no longer sell loot here; a component the rule book sells (a pea, a scarab of a level her book does not hold, an account-formula component while
/// every focus is held) may be dropped for room, where every component was kept; a piece of the leather set is kept only while the swap is still to come, as the sale keeps it; an item whose drop was tried before is not sell
/// loot again; a Bread or an Arrow (a class ACE refuses to buy) is no sell loot; a caller that gave no caster, stone or scroll rule now reads the session's (it kept every caster, stone and scroll before).</para>
/// <para><b>The drop.</b> A player's own drop from the pack (GameAction 0x001B, the pack rules' junk drop, <c>ResupplyRun.DropJunk</c>): ACE puts it on the ground at her feet, where it rots in 5 minutes (WorldObject_Decay.cs:18 @95ef426d).</para>
/// </remarks>
public static class CantripRoom
{
    /// <summary>The heaviest pieces <see cref="PackFill"/> names.</summary>
    public const int HeaviestNamed = 5;

    /// <summary>A value per burden as the log prints it ("-" for a weightless item).</summary>
    /// <param name="ratio">The ratio.</param>
    public static string Ratio(double ratio) => double.IsPositiveInfinity(ratio) ? "-" : ratio.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    /// M6 14 useful cantrips (the owner's ruling, 2026-11-16: keep only the useful cantrips, meaning basic attributes or skills she has trained, specialized or plans to train; earlier: she only keeps amazing items or major cantrips): THE predicate
    /// of a great piece, used everywhere one is decided: true when the item's appraisal casts a Major, Epic or Legendary cantrip (<see cref="KeepAsideRule.IsGreat"/>) of any family that <see cref="CantripJudge"/> calls useful: it raises a
    /// basic attribute, or a skill she holds trained or specialised now (read live from <paramref name="state"/>), or a skill <paramref name="plan"/> trains; a cantrip whose target cannot be read is kept, loudly
    /// (<see cref="CantripJudge.UnreadTodo"/>). False with no appraisal, or when every great cantrip is not useful: the piece is then ordinary sell loot, judged by its value per burden like any other item. Only these pieces go to the review
    /// pack (<see cref="PackJob.Review"/>; the owner's ruling, 2026-11-16: only what she judges the owner will want to see goes in that side pack), outrank sell loot at the corpse (<see cref="MageLootItem.GreatCantrip"/>) and are never dropped
    /// (<see cref="FieldKeep"/>).
    /// </summary>
    /// <param name="state">The session's read model (its appraisals, her skills, the item's name for the log).</param>
    /// <param name="guid">The item.</param>
    /// <param name="spellName">The name of a spell id (the SpellTable's), or null for an id it does not know.</param>
    /// <param name="plan">The skills her plan trains; null: her role's (<see cref="CantripPlan.Of"/>).</param>
    /// <param name="log">Writes the decision line (<see cref="CantripVerdictLog.Once"/>: each piece's verdicts once), or null for none.</param>
    /// <param name="where">Where the decision is made, for the line.</param>
    public static bool IsUsefulGreatPiece(GameState state, uint guid, Func<uint, string?> spellName, CantripPlan? plan = null, Action<string>? log = null, string where = "the packs")
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(spellName);
        if (!state.Appraisals.TryGet(guid, out var appraisal))
        {
            return false;
        }

        return IsUsefulGreatPiece(state, guid, appraisal, spellName, plan, log, where);
    }

    /// <summary>
    /// <see cref="IsUsefulGreatPiece(GameState, uint, Func{uint, string}, CantripPlan, Action{string}, string)"/> for a piece whose appraisal the caller holds: one in the buff bot's bank or the villa's chests, which her state no longer
    /// carries.
    /// </summary>
    /// <param name="state">The session's read model (her skills, the item's name for the log).</param>
    /// <param name="guid">The item.</param>
    /// <param name="appraisal">The item's appraisal.</param>
    /// <param name="spellName">The name of a spell id (the SpellTable's), or null for an id it does not know.</param>
    /// <param name="plan">The skills her plan trains; null: her role's (<see cref="CantripPlan.Of"/>).</param>
    /// <param name="log">Writes the decision line, or null for none.</param>
    /// <param name="where">Where the decision is made, for the line.</param>
    public static bool IsUsefulGreatPiece(GameState state, uint guid, Appraisal appraisal, Func<uint, string?> spellName, CantripPlan? plan = null, Action<string>? log = null, string where = "the packs")
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(appraisal);
        ArgumentNullException.ThrowIfNull(spellName);

        // The owner, 2026-11-22: a piece that needs a defence skill is never picked up, so it is no keeper either: the sale reads it as loot (SaleVerdict's M6 safe load row) and the pack layout no longer holds it in the
        // review pack (live, sprint 15: 23 such pieces there, 12,427 burden).
        if (KeepAsideRule.DefenceSkillNeeded(appraisal, plan ?? CantripPlan.Of(state.Policy.Role)) is not null)
        {
            return false;
        }

        var verdicts = CantripJudge.Of(state, plan).GreatOf(appraisal, spellName);
        if (log is not null && (!state.Objects.TryGet(guid, out var o) || !Scenarios.WrenArmor.Wanted(state, o, appraisal)) &&
            CantripVerdictLog.Once(guid, o?.Name ?? "?", verdicts, where) is { } line)
        {
            log(line);
        }

        return verdicts.Exists(v => v.Keeps);
    }

    /// <summary>The same predicate with the spell names from the SpellTable's <paramref name="spells"/>.</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="guid">The item.</param>
    /// <param name="spells">The SpellTable's spells (their names).</param>
    /// <param name="plan">The skills her plan trains; null: her role's (<see cref="CantripPlan.Of"/>).</param>
    /// <param name="log">Writes the decision line, or null for none.</param>
    /// <param name="where">Where the decision is made, for the line.</param>
    public static bool IsUsefulGreatPiece(GameState state, uint guid, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells, CantripPlan? plan = null, Action<string>? log = null, string where = "the packs")
    {
        ArgumentNullException.ThrowIfNull(spells);
        return IsUsefulGreatPiece(state, guid, id => spells.TryGetValue(id, out var info) ? info.Name : null, plan, log, where);
    }

    /// <summary>The old name of <see cref="IsUsefulGreatPiece(GameState, uint, IReadOnlyDictionary{uint, Lifestone.Data.Magic.SpellInfo}, CantripPlan, Action{string}, string)"/>, a thin call to it (M6 14 useful cantrips).</summary>
    /// <param name="state">The session's read model (its appraisals).</param>
    /// <param name="guid">The item.</param>
    /// <param name="spells">The SpellTable's spells (their names).</param>
    public static bool IsGreatPiece(GameState state, uint guid, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells) => IsUsefulGreatPiece(state, guid, spells);

    /// <summary>The old name of <see cref="IsUsefulGreatPiece(GameState, uint, Func{uint, string}, CantripPlan, Action{string}, string)"/>, a thin call to it (M6 14 useful cantrips).</summary>
    /// <param name="state">The session's read model (its appraisals).</param>
    /// <param name="guid">The item.</param>
    /// <param name="spellName">The name of a spell id, or null for an id it does not know.</param>
    public static bool IsGreatPiece(GameState state, uint guid, Func<uint, string?> spellName) => IsUsefulGreatPiece(state, guid, spellName);

    /// <summary>The first of the field's keeps: a wearable or a caster she has not appraised.</summary>
    public const string KeepUnappraised = "not appraised: never dropped blind";

    /// <summary>The second: a piece that casts a useful great cantrip of any family.</summary>
    public const string KeepGreatCantrip = "a useful great cantrip (any family)";

    /// <summary>The third: a drink she uses.</summary>
    public const string KeepDrink = "a drink she uses: never dropped in the field";

    /// <summary>The field's keep for a kit or a drink of the role's own lines (<see cref="RemedyLines"/>).</summary>
    public const string KeepRemedy = "a healing kit or a drink the character carries for itself: never dropped in the field";

    /// <summary>
    /// M6 16 E5c2: the field's own keeps, in one place: why the make-room rule never drops an item the rule book's verdict sells, or null when it may. They are the deliberate differences between what the town sells and what
    /// she may leave on the ground between two visits; everything else is the verdict's.
    /// <list type="number">
    /// <item><see cref="KeepUnappraised"/>: a caster or a wearable (<see cref="KeepAsideRule.NeedsAppraisal"/>) the session holds no appraisal of. The owner's cantrip rule: it may cast a great cantrip, and a drop cannot be
    /// taken back. The rule book says sell (<c>gear-loot</c>) because the town trip appraises every such piece before its sale; the field has no such step.</item>
    /// <item><see cref="KeepGreatCantrip"/>: an appraised caster or wearable that casts a Major, Epic or Legendary cantrip <see cref="CantripJudge"/> calls useful, of any family, whatever keep-aside rule is in force on the
    /// ground. The owner's standing rule: such a piece is never sold or dropped. The verdict keeps it by its keep-aside row only where the ground's rule names the family (and never asks that row of a caster). This is the
    /// keeper question, the predicate of <see cref="IsUsefulGreatPiece(GameState, uint, Func{uint, string}, CantripPlan, Action{string}, string)"/> (the judge's <c>Keeps</c>), never the wear pick's question of whether the
    /// cantrip would light on her body (<c>GearScore.GreatOn</c>, M6 16 E5e5): a keeper that cannot light for her yet is still never dropped.</item>
    /// <item><see cref="KeepDrink"/>: a drink the vitals rules drink (<c>ResupplyRun.DrinkInUse</c>), even a stack the pack budget would sell (<c>drinks-surplus</c>). The budget outside a trip is measured to now, part of
    /// the way between two visits: it under-reads what she drinks before the next one, and a drink is what keeps her alive on the way to it. The town sells the surplus; the field drops none.</item>
    /// </list>
    /// </summary>
    /// <param name="guid">The item's guid.</param>
    /// <param name="item">The item.</param>
    /// <param name="book">The verdict's context (its appraisals, its cantrip judge, its spell names).</param>
    public static string? FieldKeep(uint guid, WorldObject item, SaleContext book)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(book);
        if (KeepAsideRule.NeedsAppraisal(item.ItemType))
        {
            if (book.Appraisal(guid) is not { IsNotFound: false } appraisal)
            {
                return KeepUnappraised;
            }

            if (book.Cantrips.GreatOf(appraisal, book.SpellName).Exists(v => v.Keeps))
            {
                return KeepGreatCantrip;
            }
        }

        return ResupplyRun.DrinkInUse(item.Weenie.WeenieClassId) ? KeepDrink : book.Remedy(guid, item) is not null ? KeepRemedy : null;
    }

    /// <summary>
    /// The grade of the cantrips a held caster or wearable casts, by the verdict's cantrip judge (<see cref="CantripJudge.AllOf"/>); none for another item, one not appraised, or one that needs a defence skill (never kept, so plain
    /// loot to the field).
    /// </summary>
    /// <param name="guid">The item's guid.</param>
    /// <param name="item">The item.</param>
    /// <param name="book">The verdict's context.</param>
    public static CantripGrade GradeOf(uint guid, WorldObject item, SaleContext book)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(book);
        return KeepAsideRule.NeedsAppraisal(item.ItemType) && book.Appraisal(guid) is { IsNotFound: false } appraisal && KeepAsideRule.DefenceSkillNeeded(appraisal, book.Cantrips.Plan) is null
            ? CantripGrade.KeptOf(book.Cantrips.AllOf(appraisal, book.SpellName))
            : default;
    }

    /// <summary>The rule a <see cref="CarriedLoot"/> of <see cref="SellLoot"/> carries when only the wait for the next outfit search holds the piece.</summary>
    public const string UnweighedRule = "outfit-unweighed";

    /// <summary>
    /// The sell loot she carries in her main pack that the make-room rule may drop (see the class remarks), in the main pack's order: every item, not worn, that <paramref name="book"/>'s verdict sells and no keep of the field
    /// stands on (<see cref="FieldKeep"/>). A piece held only for the next outfit search (looted since the last one, in no planned outfit: <see cref="SaleContext.OutfitUnweighed"/>, no <see cref="SaleContext.OutfitHolds"/>)
    /// is sell loot here too, the lowest value first like any other: the hold ends at the next town visit, so left alone it fills the pack for as long as a hunt runs without one (live run-fresh-m6r16, 2026-12-13: 62 pieces
    /// looted between 11:28Z and 13:54Z held under outfit-held, none droppable, the reserve never whole). Allocates one list.
    /// </summary>
    /// <param name="state">The session's read model (the inventory and the objects).</param>
    /// <param name="book">The verdict's context: the session's (<see cref="SaleContext.For"/>), or a fight's over it (<see cref="FieldBook"/>).</param>
    /// <param name="census">M6 14 (the slots): when given, every main-pack item is counted by why it is or is not sell loot (the field's keep, or the pack rule and its action), for the log.</param>
    public static List<CarriedLoot> SellLoot(GameState state, SaleContext book, Dictionary<string, int>? census = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(book);
        var list = new List<CarriedLoot>();
        foreach (var entry in state.Self.Inventory.Pack)
        {
            if (entry.ContainerType != 0 || !state.Objects.TryGet(entry.Guid, out var o) || o.Weenie.WielderId is { } wielder && wielder != 0)
            {
                continue;
            }

            // Reviewed Aetheria goes to a buyer first, never a field space swap.
            if (GrowingEquipment.SigilSlotFor(o.Weenie.WeenieClassId) != 0)
            {
                if (census is not null) Count(census, "Aetheria");
                continue;
            }

            // A wanted material is protected from drops even when gear review or a
            // missing Ust prevents a press. Count the actual hold in the pack log.
            if (SalvageGoals.For(state).Protects(state, o))
            {
                if (census is not null)
                {
                    var held = SaleVerdict.Of(entry.Guid, o, false, book);
                    Count(census, held.Rule switch
                    {
                        "salvage-ust" => "salvage tool",
                        "salvage-bag" => "salvage bags",
                        SalvageGoals.HeldRow => "ready for salvage",
                        _ when held.Action == PackAction.Sell => "waiting for salvage tool",
                        _ => "pack rule " + held.Rule + " (keep)",
                    });
                }

                continue;
            }

            var answer = SaleVerdict.Of(entry.Guid, o, false, book);
            var unweighed = answer.Action == PackAction.Keep && answer.Rule == SaleVerdict.OutfitHeldRule && book.OutfitHolds(entry.Guid) is null;
            if (answer.Action != PackAction.Sell && !unweighed)
            {
                Count(census, "pack rule " + answer.Rule + " (" + answer.Action.ToString().ToLowerInvariant() + ")");
                continue;
            }

            if (FieldKeep(entry.Guid, o, book) is { } kept)
            {
                Count(census, kept);
                continue;
            }

            // M6 14 (live ladder42 19:51:19 UTC): every item the pack rules sell is sell loot (gear, trade goods, scrolls the scroll rule leaves, essences, healing kits, salvage), not gear and trade goods alone
            var grade = GradeOf(entry.Guid, o, book);
            list.Add(new CarriedLoot(entry.Guid, o.Name, o.Weenie.Value ?? 0, o.Weenie.Burden ?? 0, unweighed ? UnweighedRule : answer.Rule, grade) { ItemType = o.ItemType });
            Count(census, unweighed ? "sell loot, an outfit piece no search has weighed" : grade.Any ? "sell loot with a cantrip" : "sell loot");
        }

        return list;
    }

    /// <summary>
    /// M6 16 E5c2: the verdict's context for a fight's make-room rule: the session's (<see cref="SaleContext.For"/>) with what the fight itself decides by named over it, so each stays the answer the fight gave before: its
    /// keep-aside rule and spell names (its loot thresholds'), its scroll hook asked first (the scroll rule and the fight's quest wants), and, when given, the gear keeps it worked out and logged for this corpse (the casters
    /// her gear rules need, the stones the kit keeps).
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="rules">The fight's loot rules (their thresholds' keep-aside rule and scroll hook, their spell names).</param>
    /// <param name="keeps">The gear keeps the fight worked out (<see cref="GearKeeps"/>), or null: the session's own, worked out when first asked.</param>
    public static SaleContext FieldBook(GameState state, HuntingGround ground, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells, MageLootRules rules, (Func<uint, string?> Casters, Func<uint, bool> Stones, List<CasterKeepVerdict> Verdicts)? keeps = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(rules);
        var session = SaleContext.For(state, ground, state.Self.Name, spells);
        var book = session with
        {
            KeepAside = rules.Thresholds.KeepAside,
            SpellName = rules.SpellName,
            ScrollKeep = rules.Thresholds.KeepScroll is { } fights ? item => fights(item) ?? session.ScrollKeep(item) : session.ScrollKeep,
        };
        if (keeps is not { } made)
        {
            return book;
        }

        var kept = new HashSet<uint>(made.Verdicts.Where(v => v.KeptFor is not null).Select(v => v.Guid));
        return book with { CasterNeed = made.Casters, StoneKept = made.Stones, FloorCaster = kept.Contains };
    }

    private static void Count(Dictionary<string, int>? census, string why)
    {
        if (census is not null)
        {
            census[why] = census.TryGetValue(why, out var n) ? n + 1 : 1;
        }
    }

    /// <summary>
    /// M6 14 (the owner, 2026-11-16): the gear rules' keeps over what she carries now: the casters her gear rules need (<see cref="CasterKeep.Decide"/>, each with its reason) and the mana stones the kit keeps (<see cref="ItemManaKeeper.Kept"/>;
    /// a stone not appraised is kept). The judges are the session's for each element (<see cref="Quartermaster.Wardrobe.KeepJudges"/>: the useful cantrips in force for her, the ground's damage types, the ladder's caster terms of that element).
    /// </summary>
    /// <param name="state">The read model.</param>
    /// <param name="ground">The ground (the plan's element, its damage types).</param>
    /// <param name="spells">The SpellTable's spells.</param>
    /// <param name="castChance">The cast chance a bolt level must reach to count as cast (the fight's).</param>
    public static (Func<uint, string?> Casters, Func<uint, bool> Stones, List<CasterKeepVerdict> Verdicts) GearKeeps(GameState state, HuntingGround ground, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells, double castChance)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(spells);
        string? Name(uint id) => spells.TryGetValue(id, out var info) ? info.Name : null;
        var plan = Quartermaster.Wardrobe.For(state).ElementOn(ground, spells, out _, castChance); // M6 16 E5e3: the one element every judge reads, the fight's own choice on the ground, at the chance this keep was asked with
        var verdicts = CasterKeep.Decide(state, spells, Quartermaster.Wardrobe.For(state).KeepJudges(ground, spells), plan, castChance, g => IsUsefulGreatPiece(state, g, Name), ElementsUsed.For(state).Used); // M6 16 E5e1, E5e2: the session's one wear judge, the element the keep's own question
        var byGuid = verdicts.ToDictionary(v => v.Guid, v => v.KeptFor);
        var stones = WornManaRefill.StonesOf(state);
        var kept = ItemManaKeeper.Kept(stones, _ => false);
        var read = stones.Where(s => !s.Charged).Select(s => s.Guid).ToHashSet(); // a charged surplus must be spent before it can be sold
        return (g => byGuid.TryGetValue(g, out var why) ? why : "not read when the keeps were worked out: kept", g => !read.Contains(g) || kept.Contains(g), verdicts);
    }

    /// <summary>M6 14 (the slots): the census as the log prints it: the counts by reason, the most first.</summary>
    /// <param name="census">The census <see cref="SellLoot"/> filled.</param>
    public static string CensusLine(IReadOnlyDictionary<string, int> census)
    {
        ArgumentNullException.ThrowIfNull(census);
        return string.Join(", ", census.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => string.Create(CultureInfo.InvariantCulture, $"{kv.Key} {kv.Value}")));
    }

    /// <summary>
    /// M6 14 hour load: the burden of the sell loot she carries (<see cref="SellLoot"/> over the session's context on <paramref name="ground"/> for <paramref name="character"/>): the Strength floor leaves it out (the trip
    /// sells it). M6 16 E5c2: a caster her gear rules do not need, a scroll no rule keeps and a mana stone beyond the kit's keep are in it now (with no rule to ask, this read kept every caster, scroll and stone).
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="character">The character's name, or null.</param>
    /// <param name="spells">The SpellTable's spells (their names).</param>
    public static long SellLootBurden(GameState state, HuntingGround ground, string? character, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells)
    {
        ArgumentNullException.ThrowIfNull(spells);
        return SellLoot(state, SaleContext.For(state, ground, character, spells)).Sum(c => c.Burden);
    }

    /// <summary>
    /// What fills the pack, for the loud line when no room can be made: the burden and the capacity, then the worn pieces, the sell loot the rule may drop, the kept-aside pieces and the rest (supplies, kit, components and the other keeps),
    /// each as a count and a burden, and the <see cref="HeaviestNamed"/> heaviest held items that may not be dropped, by name and burden.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="sellLoot">The sell loot the rule may drop (<see cref="SellLoot"/>).</param>
    public static string PackFill(GameState state, IReadOnlyCollection<CarriedLoot> sellLoot)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sellLoot);
        var load = Fighter.LootContext.Of(state);
        var droppable = new HashSet<uint>(sellLoot.Select(s => s.Guid));
        var keptAside = SaleDesk.For(state).Memory.KeptAside;
        int worn = 0, aside = 0, rest = 0;
        long wornBurden = 0, asideBurden = 0, restBurden = 0;
        var heavy = new List<(string Name, long Burden)>();
        foreach (var e in state.Self.Inventory.Equipped)
        {
            if (state.Objects.TryGet(e.Guid, out var o))
            {
                worn++;
                wornBurden += o.Weenie.Burden ?? 0;
            }
        }

        foreach (var item in PackLayout.Items(state))
        {
            if (droppable.Contains(item.Guid) || !state.Objects.TryGet(item.Guid, out var o))
            {
                continue;
            }

            long burden = o.Weenie.Burden ?? 0;
            if (keptAside.Contains(item.Guid))
            {
                aside++;
                asideBurden += burden;
            }
            else
            {
                rest++;
                restBurden += burden;
            }

            heavy.Add((o.Name, burden));
        }

        var named = string.Join(", ", heavy.OrderByDescending(h => h.Burden).ThenBy(h => h.Name, StringComparer.Ordinal).Take(HeaviestNamed).Select(h => string.Create(CultureInfo.InvariantCulture, $"'{h.Name}' {h.Burden}")));
        return string.Create(
            CultureInfo.InvariantCulture,
            $"burden {load.Burden} of {load.Capacity}; worn {worn} piece(s) burden {wornBurden}; sell loot she may drop {sellLoot.Count} item(s) burden {sellLoot.Sum(s => s.Burden)}; kept aside {aside} piece(s) burden {asideBurden}; supplies, kit and the other keeps {rest} item(s) burden {restBurden}{(named.Length == 0 ? string.Empty : "; the heaviest she may not drop: " + named)}");
    }
}
