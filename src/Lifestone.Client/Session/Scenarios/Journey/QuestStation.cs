using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// <c>quest</c> (M6 item 5, DoD 7, D56): runs one quest file (<see cref="QuestCatalog"/>, spec argument <see cref="JourneyPlans.QuestArgument"/>) step by step over the shared step runners (<see cref="QuestStepLeg"/>), each step check, act, check (M5 D141)
/// with one named recovery and a <c>quest_step:</c> line, the quest's done check (<see cref="Quest.Done"/>) and its completion recorded and saved (<see cref="JourneyContext.CompleteQuest"/>). <see cref="JourneyPlans.FromArgument"/> says where the run
/// starts: <c>home</c> (the default) or <c>ground</c> (the climber's hunting ground: the trophy turn-in on the way home, D58). A kill or a hunt-until step runs the ground fight as a sub-run (<see cref="SubRun"/>, the factory's <c>den-fight</c> by
/// default), with the spec arguments <c>ground=</c>, <c>want=</c> and <c>until=</c> (item 5's contract between the slices). The verdict line is <c>quest: key= from= steps= done= xp=+&lt;n&gt; reward_line=&lt;n&gt; timer= ok= fail=</c>.
/// </summary>
public sealed class QuestStation : IStation
{
    /// <summary>The station's name.</summary>
    public const string StationName = "quest";

    /// <summary>The fight verdict's field when the spec's <c>until=</c> was met (<c>FightScenario</c>'s line, M6 5 Q4); <c>until=not-met</c> otherwise.</summary>
    public const string UntilMetField = "until=met";

    /// <summary>The fight verdict's field when the server refused the until's item at the pick-up (M6 5 F1, review 5-R4).</summary>
    public const string UntilRefusedField = "until=refused";

    /// <summary>The word of a hunt step cut between kills by a stop request (<see cref="FightStopReason.HuntCut"/>): its <c>fail=</c> is <c>hunt-until:cut:&lt;n&gt;/&lt;m&gt;</c> or <c>kill:cut:&lt;n&gt;/&lt;m&gt;</c>.</summary>
    public const string HuntCutWord = "cut";

    /// <summary>True when <paramref name="fail"/> (a quest station's <c>fail=</c>) names a hunt step cut between kills by a stop request.</summary>
    /// <param name="fail">The token, or null.</param>
    public static bool IsHuntCut(string? fail) =>
        fail is not null && (fail.StartsWith("hunt-until:" + HuntCutWord + ":", StringComparison.Ordinal) || fail.StartsWith("kill:" + HuntCutWord + ":", StringComparison.Ordinal));

    /// <summary>The seconds a sub-run fight is expected to take (its spec's <see cref="StationSpec.ExpectedSeconds"/>; the quest station steps it itself, so the journey's limit is the quest station's own spec).</summary>
    public const double FightExpectedSeconds = 3600;

    /// <summary>A quest station over the quest <paramref name="questKey"/>.</summary>
    /// <param name="questKey">The quest file's key.</param>
    /// <param name="from"><see cref="JourneyPlans.FromHome"/> or <see cref="JourneyPlans.FromGround"/>; anything else is refused by name.</param>
    /// <param name="subRun">The fight's sub-run (a spec and the context to a run); null: none, and a kill or hunt-until step stops by name (<c>TODO(m6-quest-no-fight)</c>).</param>
    /// <param name="steps">The spec's <see cref="JourneyPlans.StepsArgument"/> (<c>&lt;from&gt;-&lt;to&gt;</c>, 0-based, inclusive), or null for all of the file's steps; a malformed or out-of-range value is a named stop at the run's start (M6 5 F2, D62).</param>
    public QuestStation(string questKey, string? from = null, Func<StationSpec, JourneyContext, IStationRun>? subRun = null, string? steps = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(questKey);
        QuestKey = questKey;
        From = from ?? JourneyPlans.FromHome;
        if (From != JourneyPlans.FromHome && From != JourneyPlans.FromGround)
        {
            throw new ArgumentException($"journey: the quest station's {JourneyPlans.FromArgument}={from}: it is {JourneyPlans.FromHome} or {JourneyPlans.FromGround}");
        }

        SubRun = subRun;
        Steps = steps;
    }

    /// <summary>The steps range argument as given (<c>0-1</c>), or null.</summary>
    public string? Steps { get; }

    /// <summary>The quest's key.</summary>
    public string QuestKey { get; }

    /// <summary>Where the run starts (<see cref="JourneyPlans.FromHome"/> or <see cref="JourneyPlans.FromGround"/>).</summary>
    public string From { get; }

    /// <summary>The seam a kill or hunt-until step's fight runs through: the factory's station for the spec, started on the context (a test fakes it).</summary>
    public Func<StationSpec, JourneyContext, IStationRun>? SubRun { get; }

    /// <inheritdoc />
    public string Name => StationName;

    /// <inheritdoc />
    public StationNeeds Needs { get; } = new(Where: StationWhere.Here, Peace: true);

    /// <summary>
    /// The factory's quest station for <paramref name="spec"/>: <see cref="JourneyPlans.QuestArgument"/> required (refused by name), <see cref="JourneyPlans.FromArgument"/> optional, the fight's sub-run the factory's own station for the
    /// fight spec (<paramref name="create"/>), started on the step's context.
    /// </summary>
    /// <param name="spec">The quest spec.</param>
    /// <param name="create">The factory's station maker.</param>
    public static QuestStation Of(StationSpec spec, Func<StationSpec, IStation> create)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(create);
        if (!spec.Arguments.TryGetValue(JourneyPlans.QuestArgument, out var key) || string.IsNullOrEmpty(key))
        {
            throw new ArgumentException($"journey: the quest station '{spec.Name}' names no {JourneyPlans.QuestArgument}=<key>");
        }

        return new QuestStation(key, spec.Arguments.TryGetValue(JourneyPlans.FromArgument, out var from) ? from : null, (s, c) => create(s).Start(c), spec.Arguments.TryGetValue(JourneyPlans.StepsArgument, out var steps) ? steps : null);
    }

    /// <summary>
    /// The fight spec of a kill or hunt-until step (item 5's contract, the arguments <see cref="JourneyStations.GroundArgument"/>, <see cref="JourneyStations.WantArgument"/> and <see cref="JourneyStations.UntilArgument"/>): <c>ground=&lt;key&gt;</c>,
    /// <c>want=</c> and <c>until=</c> when given, and <see cref="JourneyStations.OpenEndedArgument"/> (the until is read only at the fight's safe point, so a kill cap must not end the fight first; the journey's limit on the quest station bounds it).
    /// </summary>
    /// <param name="name">The spec's name.</param>
    /// <param name="ground">The ground profile's key.</param>
    /// <param name="want">The wanted items' weenie classes, or none.</param>
    /// <param name="until">The fight's end (<c>item:&lt;wcid&gt;x&lt;n&gt;</c> or <c>chat:&lt;text&gt;</c>), or null.</param>
    /// <param name="carriers">M6 14 want loot: the creatures whose create list can hold a wanted item (<see cref="JourneyStations.CarriersArgument"/>), or none.</param>
    /// <param name="chain">M6 14 combine: the until item's no-roll combine chain (<see cref="QuestCombineChain.Of"/>), or none: <see cref="JourneyStations.CombineArgument"/> when it has a link.</param>
    public static StationSpec FightSpec(string name, string ground, IReadOnlyList<uint>? want, string? until, IReadOnlyList<WantCarrier>? carriers = null, IReadOnlyList<uint>? chain = null)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { [JourneyStations.GroundArgument] = ground, [JourneyStations.OpenEndedArgument] = "yes" };
        if (want is { Count: > 0 })
        {
            args[JourneyStations.WantArgument] = string.Join(",", want.Select(w => w.ToString(CultureInfo.InvariantCulture)));
        }

        if (until is not null)
        {
            args[JourneyStations.UntilArgument] = until;
        }

        if (carriers is { Count: > 0 })
        {
            args[JourneyStations.CarriersArgument] = WantCarrier.Format(carriers);
        }

        if (chain is { Count: > 1 })
        {
            args[JourneyStations.CombineArgument] = QuestCombineChain.Format(chain);
        }

        return new StationSpec(name, StationKinds.DenFight, null, FightExpectedSeconds, args);
    }

    /// <summary>
    /// M6 14 want loot: the hunt-until start line's grind, as data: each carrier with its create-list shade, and with the file's live kill rate the items an hour if every carrier corpse is looted (kills a minute x 60 x the shade of the
    /// carrier the rate counts) and the hours the <paramref name="short"/> still wanted take at that rate. A step with no carriers names <c>TODO(m6-create-list-general-read)</c>; one with no rate says so.
    /// </summary>
    /// <param name="step">The hunt-until step.</param>
    /// <param name="short">The items still wanted.</param>
    public static string HuntGrind(QuestStep step, int @short)
    {
        ArgumentNullException.ThrowIfNull(step);
        var c = CultureInfo.InvariantCulture;
        if (step.Carriers is not { Count: > 0 } carriers)
        {
            return "grind: TODO(m6-create-list-general-read): the step names no carriers (no create-list fact), so the fight keeps the loot radius for every corpse and no rate is known";
        }

        var list = string.Join(", ", carriers.Select(x => string.Create(c, $"{x.Name} {x.Wcid} gives it at {x.Shade:0.###} a kill (create-list row {x.Row})")));
        if (step.KillRate is not { } rate || carriers.FirstOrDefault(x => x.Wcid == rate.Wcid) is not { } counted)
        {
            return $"grind: carriers {list}; no live kill rate is recorded, so the grind's length is not known yet";
        }

        var perHour = rate.PerMinute * 60 * counted.Shade;
        var hours = perHour > 0 ? @short / perHour : double.PositiveInfinity;
        return string.Create(c, $"grind: carriers {list}; live rate {rate.Kills} {counted.Name} kills in {rate.Minutes:0.#} min ({rate.PerMinute:0.##} a minute; {rate.Source}): {perHour:0.##} {step.Item!.Name} an hour if every corpse is looted, so {@short} more take about {hours:0.#} h ({rate.PerMinute * 60 * hours:0} kills)");
    }

    /// <summary>The <c>until=</c> value of a hunt-until step: <c>item:&lt;wcid&gt;x&lt;count&gt;</c>.</summary>
    /// <param name="wcid">The item's weenie class.</param>
    /// <param name="count">The count.</param>
    public static string UntilItem(uint wcid, int count) => string.Create(CultureInfo.InvariantCulture, $"item:{wcid}x{count}");

    /// <summary>The <c>until=</c> value of a kill step: <c>chat:&lt;text&gt;</c> (the counter's complete text).</summary>
    /// <param name="text">The text.</param>
    public static string UntilChat(string text) => "chat:" + text;

    /// <inheritdoc />
    /// <remarks>
    /// M7 S5 (docs/instructions.md section 3, "How the station finds it"): the key is looked for in the journey's order quest book first (<see cref="JourneyContext.OrderQuests"/>: an order's compiled errand, put there at its take),
    /// then in the catalog. A key in neither is still the catalog's miss (<see cref="KeyNotFoundException"/>); the scenario never starts an errand whose key the book lacks (S5 risk G1).
    /// </remarks>
    public IStationRun Start(JourneyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new QuestRun(context, context.OrderQuests.Find(QuestKey) ?? QuestCatalog.Get(QuestKey), From, SubRun, Steps);
    }
}

/// <summary>
/// M6 item 5 (Q3): the checked buy's judge, pure (the buy-trip's checks, <c>BuyTripStation</c>, as one rule a station calls): the shop open and the vendor's, the row by weenie class, the stock, the wire price, the coin and a free slot.
/// <para>M6 16 E5b: the check before of the one buy (<see cref="Quartermaster.VendorCounter.Buy"/>). The purse is the coin and, when the buy may change notes, the faces of the trade notes held (M6 16 E5a2: in any pack) at a shop
/// whose mask takes a note (<see cref="VendorStock.BuysType"/> of <see cref="VendorStock.PromissoryNoteType"/>; a vendor pays a note at its face, ACE <c>Vendor.cs</c> 591-599 @95ef426d). A partial buy (the town trip's) takes what
/// the shop holds and leaves the purse to the counter, which buys what the coin pays after the notes are changed; a ware that takes a container slot (a side pack) is judged against the container slots free.</para>
/// </summary>
public static class CheckedBuy
{
    /// <summary>The refusal token of a buy the purse covers only by spending into the coin the buy keeps (<c>keep</c>, decision E9). An order's compiled buy reads it as a warning and pays (owner ruling 5: <c>QuestRun.ReserveDip</c>).</summary>
    public const string PurseReserve = "purse-reserve";

    /// <summary>The judge's answer: the row and the cost, or a refusal token (<c>vendor-closed</c>, <c>not-sold</c>, <c>stock-short</c>, <c>purse-unread</c>, <c>purse-short</c>, <see cref="PurseReserve"/>, <c>pack-full</c>) with the reason.</summary>
    /// <param name="Entry">The row, or null on a refusal before it.</param>
    /// <param name="Price">The wire price of one, or 0.</param>
    /// <param name="Cost">The wire price of <c>count</c>, or 0.</param>
    /// <param name="Refusal">The refusal token, or null when the buy may be sent.</param>
    /// <param name="Why">The numbers in words.</param>
    public sealed record Verdict(VendorStockEntry? Entry, uint Price, long Cost, string? Refusal, string Why)
    {
        /// <summary>M6 16 E5b: the count the buy may send: the count asked, or (a partial buy) what the shop holds of it; 0 on a refusal before the stock is judged.</summary>
        public int Count { get; init; }
    }

    /// <summary>The checks before a buy of <paramref name="count"/> of <paramref name="wcid"/> from <paramref name="vendor"/>.</summary>
    /// <param name="stock">The open shop (<see cref="GameState.Vendor"/>), or null.</param>
    /// <param name="vendor">The vendor's guid.</param>
    /// <param name="wcid">The item's weenie class.</param>
    /// <param name="count">How many.</param>
    /// <param name="coins">The coin held (-1 unread).</param>
    /// <param name="freeSlots">The free slots the buy has in every pack, as ACE counts them (<see cref="PackView.ReceiveRoom"/>).</param>
    /// <param name="notesWorth">M6 16 E5b: the faces of the trade notes the buy may change (0: none held, or the buy changes none); counted only at a shop whose mask takes a note.</param>
    /// <param name="partial">M6 16 E5b: true for a partial buy: fewer in the shop than asked buys what it holds (none is still <c>stock-short</c>), and the purse is not judged here.</param>
    /// <param name="containerRoom">M6 16 E5b: the container slots free when the ware takes one (a side pack), else null: the packs' <paramref name="freeSlots"/> are judged.</param>
    /// <param name="keep">
    /// M7 S5 (item B6, decision E9): the coin the buy keeps (an order's errand keeps the trip's own reserve, <see cref="QuestStep.KeepCoin"/>): the coin and the notes less it must cover the cost, else <c>purse-reserve</c> (a purse that does
    /// not cover the cost at all is still <c>purse-short</c>, named first). 0, the default: every coin and note may be spent, as for every caller before. Not read for a partial buy, whose purse is the counter's.
    /// </param>
    public static Verdict Judge(VendorStock? stock, uint vendor, uint wcid, int count, long coins, int freeSlots, long notesWorth = 0, bool partial = false, int? containerRoom = null, long keep = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(keep);
        var c = CultureInfo.InvariantCulture;
        if (stock is null || stock.Vendor != vendor)
        {
            return new(null, 0, 0, "vendor-closed", string.Create(c, $"the shop of 0x{vendor:X8} is not open ({(stock is null ? "no shop" : $"the open shop is 0x{stock.Vendor:X8}'s")})"));
        }

        var entry = stock.Entries.FirstOrDefault(e => e.WeenieClassId == wcid);
        if (entry is null)
        {
            return new(null, 0, 0, "not-sold", string.Create(c, $"the weenie {wcid} is not in the shop ({stock.Entries.Length} rows)"));
        }

        if (!entry.IsUnlimited && (entry.Stack < count || (partial && entry.Stack <= 0)))
        {
            if (!partial || entry.Stack <= 0)
            {
                return new(entry, 0, 0, "stock-short", string.Create(c, $"the shop holds {entry.Stack} {entry.Name}, fewer than {count}"));
            }

            count = entry.Stack;
        }

        var price = stock.PriceToBuy(entry, 1);
        var cost = (long)stock.PriceToBuy(entry, (uint)count);
        var takesNotes = stock.BuysType(VendorStock.PromissoryNoteType);
        var notes = takesNotes ? Math.Max(0, notesWorth) : 0;
        if (!partial)
        {
            if (coins < 0)
            {
                return new(entry, price, cost, "purse-unread", "the coin (CoinValue) is not read") { Count = count };
            }

            if (coins + notes < cost)
            {
                var why = notes > 0
                    ? string.Create(c, $"the coin {coins} and the trade notes held ({notes}) do not cover {count} {entry.Name} at {price} each ({cost})")
                    : string.Create(c, $"the coin {coins} does not cover {count} {entry.Name} at {price} each ({cost})") + (notesWorth > 0 && !takesNotes ? string.Create(c, $"; the shop's mask takes no trade note (the {notesWorth} held in notes are not changed here)") : string.Empty);
                return new(entry, price, cost, "purse-short", why) { Count = count };
            }

            if (coins + notes - keep < cost)
            {
                var left = coins + notes - keep;
                var why = notes > 0
                    ? string.Create(c, $"the coin {coins} and the trade notes held ({notes}) less the reserve the buy keeps ({keep}) leave {left}, short of {count} {entry.Name} at {price} each ({cost})")
                    : string.Create(c, $"the coin {coins} less the reserve the buy keeps ({keep}) leaves {left}, short of {count} {entry.Name} at {price} each ({cost})");
                return new(entry, price, cost, PurseReserve, why) { Count = count };
            }
        }

        if (containerRoom is { } room)
        {
            if (room < count)
            {
                return new(entry, price, cost, "pack-full", string.Create(c, $"{room} container slots are free for the {count} {entry.Name}")) { Count = count };
            }
        }
        else if (freeSlots <= 0)
        {
            return new(entry, price, cost, "pack-full", "no pack has a free slot (the main pack and every side pack, as ACE counts: Vendor.BuyItems_ValidateTransaction, ItemsToReceive.cs 41)") { Count = count };
        }

        var purse = partial ? string.Create(c, $", the coin {coins}")
            : coins >= cost ? string.Create(c, $" within the coin {coins}")
            : string.Create(c, $": the coin {coins} is short by {cost - coins} and the trade notes held ({notes}) cover it, so a note is changed at the counter");
        return new(entry, price, cost, null, string.Create(c, $"{entry.Name} listed at {price}, {count} cost {cost}{purse}; {freeSlots} free slots")) { Count = count };
    }
}

/// <summary>
/// The guard of an order's wear, pure: one rule for the equip order's check before (<c>Kinds.Equip</c>) and the quest station's re-read at a compiled wear step. The take-offs are the wear's own plan (<see cref="PathwardenWear.Plan"/>
/// over <see cref="PathwardenWear.WornOf"/>: what <see cref="QuestStepLeg.Wear"/> takes off); each is asked of the session's one wear judge (<c>Wardrobe.For(state).JudgeOn(ground, spells)</c>, its context on her live numbers:
/// <see cref="GearContext.GreatOn"/>) with the guards' rule (<see cref="GreatOnBody.KeepsOn"/>, the autopilot's own wear choices' rule, docs/autopilot-rules.md "Gear and supplies").
/// <para>The owner's ruling 5: a model's order may order anything. A take-off that rule would keep on is a risk the order runs past, never a refusal: it is named with its cantrips (<see cref="Verdict.KeptWarnings"/>), and every
/// piece taken off is named (<see cref="TookOff"/>). The room is a fact: the take-offs go to the main pack (an unwield), so fewer free main-pack slots (<see cref="PackView.MainPackFree"/>) than take-offs is <see cref="PackFull"/>.</para>
/// </summary>
public static class CompiledWearGuard
{
    /// <summary>The warning's word for a take-off the great-cantrip rule would keep on: <c>keeps-great-cantrip:0x&lt;guid&gt;: &lt;the piece and the rule's words&gt;</c>.</summary>
    public const string KeepsGreatCantrip = "keeps-great-cantrip";

    /// <summary>The warning's word for a piece a wear took off: <c>took-off: &lt;the piece and its cantrips&gt;</c>.</summary>
    public const string TookOff = "took-off";

    /// <summary>The refusal token when the main pack has fewer free slots than the take-offs.</summary>
    public const string PackFull = "pack-full";

    /// <summary>The refusal token of a model's wear that would take off a pinned piece (docs/instructions.md section 4, "Pins and keeps"): a fact; a person's own wear takes it off with a warning.</summary>
    public const string SlotPinned = "slot-pinned";

    /// <summary>The named TODO of a take-off with no appraisal held: its cantrips are not read, and the judge's rule says it casts none; it comes off, named.</summary>
    public const string UnappraisedTodo = "TODO(m7-equip-takeoff-unappraised)";

    /// <summary>One take-off, named: its cantrips by name (each spell of its appraisal that the spell table's cantrip extract holds, <see cref="AceCantripStatMods"/>) and the great-cantrip rule's words when it would keep it on.</summary>
    /// <param name="Guid">The worn piece.</param>
    /// <param name="Name">Its name.</param>
    /// <param name="Cantrips">Its cantrips by name, in its appraisal's order.</param>
    /// <param name="Appraised">False when no appraisal of it is held (<see cref="UnappraisedTodo"/>).</param>
    /// <param name="Kept">The rule's words when it would keep the piece on, else null.</param>
    public sealed record TakeOffNote(uint Guid, string Name, IReadOnlyList<string> Cantrips, bool Appraised, string? Kept)
    {
        /// <summary>The piece in words: <c>'Keeper Hat' 0x80000601 (cantrips: Major Strength; the worn ... casts a great cantrip ...)</c>.</summary>
        public string Line
        {
            get
            {
                var cantrips = !Appraised ? $"no appraisal held: its cantrips are unread ({UnappraisedTodo})" : Cantrips.Count == 0 ? "no cantrip" : "cantrips: " + string.Join(", ", Cantrips);
                return string.Create(CultureInfo.InvariantCulture, $"'{Name}' 0x{Guid:X8} ({cantrips}{(Kept is null ? string.Empty : "; " + Kept)})");
            }
        }
    }

    /// <summary>The guard's answer.</summary>
    /// <param name="Guid">The piece to wear.</param>
    /// <param name="TakeOff">The worn pieces in its way that the wear would take off, in the plan's order.</param>
    /// <param name="Kept">The take-offs the great-cantrip rule would keep on, each with the judge's words.</param>
    /// <param name="Unappraised">The take-offs with no appraisal held (<see cref="UnappraisedTodo"/>).</param>
    /// <param name="Room">The main pack's free slots.</param>
    /// <param name="Refusal">The refusal token (<see cref="PackFull"/>), or null.</param>
    /// <param name="Why">The answer in words, every take-off named by name and guid.</param>
    public sealed record Verdict(uint Guid, IReadOnlyList<PathwardenWear.WornPiece> TakeOff, IReadOnlyList<(uint Guid, string Why)> Kept, IReadOnlyList<uint> Unappraised, int Room, string? Refusal, string Why)
    {
        /// <summary>Each take-off named, in the plan's order.</summary>
        public IReadOnlyList<TakeOffNote> Notes { get; init; } = [];

        /// <summary>A person's wear only: one warning for each pinned take-off, <c>slot-pinned:0x&lt;guid&gt;: '&lt;name&gt;' is pinned; a person's wear wins: ...</c>. A model's order is refused <see cref="SlotPinned"/> instead.</summary>
        public IReadOnlyList<string> PinWarnings { get; init; } = [];

        /// <summary>One warning for each take-off the great-cantrip rule would keep on: <c>keeps-great-cantrip:0x&lt;guid&gt;: &lt;its line&gt;, for &lt;the piece worn&gt;</c>.</summary>
        public IReadOnlyList<string> KeptWarnings() =>
            [.. Notes.Where(n => n.Kept is not null).Select(n => string.Create(CultureInfo.InvariantCulture, $"{KeepsGreatCantrip}:0x{n.Guid:X8}: {n.Line}; it comes off for 0x{Guid:X8} as the order asks"))];
    }

    /// <summary>
    /// The wield requirements of wearing <paramref name="guid"/>, read from its held appraisal (<see cref="SelfEquipJudge.WieldUnmetNamed"/>), one rule for the equip order's take and the wear step. An unmet requirement ACE refuses
    /// (CheckWieldRequirement) is a fact: <c>cant-wield:&lt;token&gt;</c> and its words. No appraisal held (<c>cant-wield:unappraised</c>) or a requirement this code cannot read (<c>cant-wield:unread</c>) is a risk the order runs
    /// past (the owner's ruling 5): a warning, and the server's answer to the wield decides. All met: all null.
    /// </summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="guid">The copy to wear.</param>
    /// <param name="name">The copy in words: <c>'Cap' 0x80001234</c>.</param>
    public static (string? Refusal, string? Detail, string? Warning) WieldOf(GameState state, uint guid, string name)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(name);
        if (!state.Appraisals.TryGet(guid, out var appraisal) || appraisal.IsNotFound)
        {
            return (null, null, $"cant-wield:unappraised: {name} has no appraisal held: its wield requirements are unread; it is worn as the order asks, and the server's answer to the wield decides (wear:not-worn when it refuses)");
        }

        if (SelfEquipJudge.WieldUnmetNamed(appraisal, new QualitiesSkills(state.Self.Qualities), out var token) is not { } unmet)
        {
            return (null, null, null);
        }

        return token != SelfEquipJudge.WieldUnread
            ? ("cant-wield:" + token, $"{name}: {unmet}", null)
            : (null, null, $"cant-wield:{token}: {name}: {unmet}; it is worn as the order asks, and the server's answer to the wield decides (wear:not-worn when it refuses)");
    }

    /// <summary>The guard of wearing <paramref name="guid"/> now (see the class). A guid the object table does not know, or that is no piece to wear (valid locations 0), has no take-offs and no refusal: the wear names it.</summary>
    /// <param name="state">The session's read model.</param>
    /// <param name="ground">The ground the session's wear judge reads (its keep-aside block, its plan).</param>
    /// <param name="spells">The SpellTable's spells (the cantrips' names).</param>
    /// <param name="guid">The held piece to wear.</param>
    /// <param name="own">The station's own pieces (a blocker, never taken off: <see cref="PathwardenWear.Plan"/>), or null: none.</param>
    /// <param name="personWear">True for a person's own wear: a pinned take-off comes off with a warning (<see cref="Verdict.PinWarnings"/>); false, a model's order: it is <see cref="SlotPinned"/>, a fact.</param>
    public static Verdict Judge(GameState state, HuntingGround ground, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells, uint guid, ISet<uint>? own = null, bool personWear = false)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(spells);
        var c = CultureInfo.InvariantCulture;
        var room = PackView.MainPackFree(state);
        if (guid == 0 || !state.Objects.TryGet(guid, out var held) || held.Weenie.ValidLocations is not (> 0 and var valid))
        {
            return new(guid, [], [], [], room, null, string.Create(c, $"0x{guid:X8} is no piece to wear the guard can read: nothing to take off"));
        }

        var wardrobe = Wardrobe.For(state);
        var plan = PathwardenWear.Plan(guid, PathwardenWear.WornOf(state), PathwardenWear.CoverageOf(state, guid), valid, own ?? new HashSet<uint>(), wardrobe.IsPinned);
        var name = held.Name ?? "?";

        // a pin is the owner's standing order (docs/instructions.md section 4, "Pins and keeps"): a model's order never takes the piece off (a fact, before the room and the great-cantrip risks); a person's own wear always wins, warned
        if (plan.Pinned.Count > 0 && !personWear)
        {
            var p = plan.Pinned[0];
            return new(guid, [], [], [], room, SlotPinned, string.Create(c, $"0x{p.Guid:X8} '{p.Name}' is pinned: wearing '{name}' 0x{guid:X8} would take it off; send policy unpin 0x{p.Guid:X8} (the owner) or /unpin 0x{p.Guid:X8}"));
        }

        var pinWarnings = plan.Pinned.Select(p => string.Create(c, $"{SlotPinned}:0x{p.Guid:X8}: '{p.Name}' is pinned; a person's wear wins: it comes off and stays pinned, not worn")).ToList();
        if (plan.Pinned.Count > 0)
        {
            plan = plan with { TakeOff = [.. plan.TakeOff.Concat(plan.Pinned)], Blocker = plan.Blocker is { } b && plan.Pinned.Contains(b) ? null : plan.Blocker, Pinned = [] };
        }

        if (plan.TakeOff.Count == 0)
        {
            return new(guid, [], [], [], room, null, string.Create(c, $"'{name}' 0x{guid:X8} takes nothing off"));
        }

        var takeOffs = string.Join(", ", plan.TakeOff.Select(d => string.Create(c, $"'{d.Name}' 0x{d.Guid:X8}")));
        var judge = Wardrobe.For(state).JudgeOn(ground, spells).Context(new QualitiesSkills(state.Self.Qualities)); // the session's one judge, on her live numbers
        var candidate = judge.GreatOn(guid, AppraisalOf(state, guid));
        var kept = new List<(uint Guid, string Why)>();
        var unappraised = new List<uint>();
        var notes = new List<TakeOffNote>(plan.TakeOff.Count);
        foreach (var d in plan.TakeOff)
        {
            var appraisal = AppraisalOf(state, d.Guid);
            if (appraisal is null)
            {
                unappraised.Add(d.Guid);
            }

            var piece = new Mage.WornPiece(d.Guid, d.Name, state.Objects.TryGet(d.Guid, out var o) ? o.ItemType : 0, d.Location, d.Coverage, appraisal);
            var why = GreatOnBody.KeepsOn(piece, judge.GreatOn(d.Guid, appraisal), candidate);
            if (why is not null)
            {
                kept.Add((d.Guid, why));
            }

            notes.Add(new TakeOffNote(d.Guid, d.Name, CantripsOf(appraisal, spells), appraisal is not null, why));
        }

        var lines = string.Join(", ", notes.Select(n => n.Line));
        if (room < plan.TakeOff.Count)
        {
            return new(guid, plan.TakeOff, kept, unappraised, room, PackFull, string.Create(c, $"wearing '{name}' 0x{guid:X8} takes off {plan.TakeOff.Count} worn piece(s) into the main pack, the take-offs: {takeOffs}; it has {room} free slot(s)")) { Notes = notes, PinWarnings = pinWarnings };
        }

        var risk = kept.Count == 0 ? "none keeps a great cantrip useful to her against it" : $"{kept.Count} the great-cantrip rule would keep on (owner ruling 5: an order runs past it, named)";
        return new(guid, plan.TakeOff, kept, unappraised, room, null, string.Create(c, $"'{name}' 0x{guid:X8} takes off {plan.TakeOff.Count} worn piece(s), the take-offs: {takeOffs}; {risk}: {lines}; the main pack has {room} free slot(s)")) { Notes = notes, PinWarnings = pinWarnings };
    }

    /// <summary>The cantrips <paramref name="appraisal"/> casts, by name: each spell the cantrip extract holds, named by the SpellTable, else by the extract.</summary>
    private static List<string> CantripsOf(Appraisal? appraisal, IReadOnlyDictionary<uint, Lifestone.Data.Magic.SpellInfo> spells)
    {
        var names = new List<string>();
        if (appraisal is null)
        {
            return names;
        }

        foreach (var id in appraisal.Spells)
        {
            if (AceCantripStatMods.Of(id) is { } row)
            {
                names.Add(spells.TryGetValue(id, out var info) && !string.IsNullOrEmpty(info.Name) ? info.Name : row.Name);
            }
        }

        return names;
    }

    private static Appraisal? AppraisalOf(GameState state, uint guid) => state.Appraisals.TryGet(guid, out var a) ? a : null;
}

/// <summary>The quest station's run (see <see cref="QuestStation"/>).</summary>
public sealed partial class QuestRun : QuestStepLeg, IStationSubFight
{
    /// <summary>The seconds a reward line has to show after a talk or a give (ACE sends it in the emote chain, after the Tell).</summary>
    public const double RewardSeconds = 2;

    /// <summary>The seconds of silence in the chat that end the wait after the NPC's busy refusal (<c>recovery=give-after-busy</c>; ACE's <c>AiRefuseItemDuringEmote</c>, @95ef426d <c>WorldObjects/Player_Inventory.cs:3405-3409</c>). The refusal lasts as long as the NPC's speech, whose lines came about a second apart in M6 item 8's long round: Lubziklan's ran past a flat 2 s wait.</summary>
    public const double BusyQuietSeconds = 2.5;

    /// <summary>The most seconds one wait after a busy refusal lasts, however long the chat keeps talking.</summary>
    public const double BusyMaxSeconds = 20;

    /// <summary>The gives a step makes at most while the NPC answers busy; the last refusal stops the step by name (<c>give:refused:busy</c>).</summary>
    public const int BusyGives = 3;

    /// <summary>The verdict line's prefix.</summary>
    public const string LinePrefix = "quest:";

    private readonly Quest _quest;
    private readonly string _from;
    private readonly Func<StationSpec, JourneyContext, IStationRun>? _subRun;
    private long _xpStart;
    private long _rewardXp;
    private int _rewardLines;
    private int _stepsDone;
    private int _lastTalk = -1;
    private string _timer = "none";
    private string? _failName;
    private bool _doneReply;
    private bool _doneItem;
    private bool _heldDone; // an errand that fetches what is missing began with its done item in the pack (Quest.FetchesWhatIsMissing)
    private bool _doneReward;
    private long _lastStepMark;
    private bool _lined;
    private string _read = string.Empty;
    private bool _turnedInAtArm; // M6 14 guard task: the arming talk was the turn-in (the counter was complete before it)

    /// <inheritdoc />
    /// <remarks>M6 8 G: the climber walks a quest's roads at low level (478 m to the Redoubt, 503 m across Shoushi), so every walk of the station answers an attacker.</remarks>
    protected override bool WalksFightBack => true;
    private bool _rangeRan;
    private readonly string? _stepsArgument;
    private int _first;
    private int _last;

    /// <summary>A resume's walk first (<see cref="QuestResumePoint.WalkFirst"/>): after the go step <c>Last</c> the run goes on at <c>Resume</c>, the steps between made by an earlier run.</summary>
    private (int Last, int Resume)? _skip;

    /// <summary>True when the run's range ends at the file's last step (the done check and the completion run only then).</summary>
    private bool RangeIsWhole => _last == _quest.Steps.Count - 1;

    /// <summary>True when a range was given (the verdict names it).</summary>
    private bool Ranged => _stepsArgument is not null;

    /// <summary>The step range's text, <c>from-to</c> (M6 5 F2).</summary>
    public string RangeText => string.Create(CultureInfo.InvariantCulture, $"{_first}-{_last}");

    internal QuestRun(JourneyContext context, Quest quest, string from, Func<StationSpec, JourneyContext, IStationRun>? subRun, string? steps = null)
        : base("quest-" + quest.Key, context)
    {
        _stepsArgument = steps;
        _first = 0;
        _last = quest.Steps.Count - 1;
        _quest = quest;
        _from = from;
        _subRun = subRun;
        HuntIn = quest.Hunt;
    }

    /// <summary>
    /// True when the quest's done evidence held (the reply, the item, the stamp it names) and the completion was recorded: by the done check, or before a later step failed (<see cref="DoneBeforeTheFailure"/>), when the
    /// verdict reads <c>done=yes ok=no</c>.
    /// </summary>
    public bool QuestDone { get; private set; }

    /// <summary>The steps played to their check.</summary>
    public int StepsDone => _stepsDone;

    /// <summary>
    /// M7 S5 (item B3): the index of the step running (the file's 0-based index, as <see cref="ScriptLeg.Stage"/>'s <c>&lt;i&gt;:&lt;word&gt;</c> names it), null before the first step, between steps and after the last; an errand
    /// order's live "step n of m". Set where the stage is set; every quest's run sets it.
    /// </summary>
    public int? CurrentStep { get; private set; }

    /// <summary>The experience the reward lines named over the run (<see cref="QuestReads.Reward"/>), summed.</summary>
    public long RewardExperience => _rewardXp;

    /// <summary>The failure's name (<c>kill:not-complete:3/10</c>), or null.</summary>
    public string? FailName => _failName;

    /// <summary>The give's check-after line (M6 5 F1, review 5-R1; the live tests assert it): <c>give: Aphus Lassel Portal Gem arrived: held 0 -> 1</c>.</summary>
    /// <param name="name">The gift's name.</param>
    /// <param name="before">The count held before the give.</param>
    /// <param name="after">The count held after.</param>
    public static string GiftArrivedLine(string name, int before, int after) => string.Create(CultureInfo.InvariantCulture, $"give: {name} arrived: held {before} -> {after}");

    /// <summary>The contract's "arrives" (item 5): a gift shows when its count rose over the act, never when it is merely held (review 5-R6).</summary>
    protected override bool GiftArrived(uint wcid, int before) => CountHeld(wcid) > before;

    /// <summary>
    /// M6 sprint (<c>m6-villa-held-stone</c>, docs/session.md section 148): the quest's own done item is never held enough: the done check reads it arrived (its count risen over the run, item 5's contract), so its go walks and
    /// its floor pick-up picks up one more. An item a later step uses (the Atlan wand's stone, applied after it) is held enough, as before (M6 14).
    /// </summary>
    protected override bool HeldEnough(uint wcid) => _quest.Done.Item?.Wcid != wcid && base.HeldEnough(wcid);

    /// <inheritdoc />
    public override string VerdictFields() => Fields() + WarningsFieldOf(_warnings) + (Failure is null ? string.Empty : " why=" + Failure.Replace(' ', '_'));

    /// <summary>The verdict's field of the warnings an order's compiled steps ran past (<see cref="Warnings"/>): <c>warnings=&lt;step&gt;:&lt;text&gt;,...</c>, each text escaped (<see cref="Uri.EscapeDataString(string)"/>), so no space or comma is in it.</summary>
    public const string WarningsField = "warnings";

    private readonly List<(int Step, string Warning)> _warnings = [];

    /// <summary>
    /// The risks an order's compiled steps ran past (the owner's ruling 5: a check that refuses only for risk warns an order and runs), each with its step's index: <c>took-off: ...</c> for every piece a wear took off,
    /// <c>purse-reserve: ...</c> for a buy paid into the trip's reserve. Each is a Warn line when it is named, and travels in the verdict (<see cref="WarningsField"/>, read by <see cref="WarningsOf"/>). Empty for a file quest.
    /// </summary>
    public IReadOnlyList<(int Step, string Warning)> Warnings => _warnings;

    /// <summary>The verdict field of <paramref name="warnings"/> with its leading space, or empty for none.</summary>
    /// <param name="warnings">The warnings by step.</param>
    public static string WarningsFieldOf(IReadOnlyList<(int Step, string Warning)> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);
        return warnings.Count == 0 ? string.Empty : " " + WarningsField + "=" + string.Join(',', warnings.Select(w => w.Step.ToString(CultureInfo.InvariantCulture) + ":" + Uri.EscapeDataString(w.Warning)));
    }

    /// <summary>The warnings a quest station's end fields carry (<see cref="WarningsField"/>), in order; empty when the field is absent.</summary>
    /// <param name="fields">The station's verdict fields.</param>
    /// <exception cref="FormatException">The field is there and an entry is not <c>&lt;step&gt;:&lt;escaped text&gt;</c>.</exception>
    public static IReadOnlyList<(int Step, string Warning)> WarningsOf(string fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var read = new List<(int, string)>();
        foreach (var part in fields.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (!part.StartsWith(WarningsField + "=", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var entry in part[(WarningsField.Length + 1)..].Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var colon = entry.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0 || !int.TryParse(entry.AsSpan(0, colon), NumberStyles.None, CultureInfo.InvariantCulture, out var step))
                {
                    throw new FormatException($"the {WarningsField} field's entry '{entry}' is not <step>:<escaped text>");
                }

                read.Add((step, Uri.UnescapeDataString(entry[(colon + 1)..])));
            }
        }

        return read;
    }

    /// <summary>An order's compiled step runs past a risk: kept for the verdict (<see cref="Warnings"/>) and a Warn line naming the quest key and the step.</summary>
    /// <param name="warning">The warning, <c>&lt;token&gt;: &lt;detail&gt;</c>.</param>
    private void OrderWarn(string warning)
    {
        var step = CurrentStep ?? -1;
        _warnings.Add((step, warning));
        Context.Log.Warn("station", string.Create(CultureInfo.InvariantCulture, $"[live {Name} t={S.Clock.Now:0.0}] order warning: step {step} ({Stage}) of {_quest.Key}: {warning}"));
    }

    private long XpGained => S is null ? 0 : S.State.Self.Qualities.TotalExperience - _xpStart;

    private string Fields() => string.Create(
        CultureInfo.InvariantCulture,
        $"key={_quest.Key} from={_from} steps={_stepsDone}/{_quest.Steps.Count} done={DoneWord} xp=+{XpGained} reward_line={_rewardXp} timer={_timer} ok={Yes(Failure is null && (QuestDone || Partial))} fail={_failName ?? (Failure is null ? "none" : "failed")}{(Ranged ? " steps=" + RangeText : string.Empty)} {ShotFields}");

    /// <summary>True when a partial range (one that stops before the file's last step) ran to its end without a failure.</summary>
    private bool Partial => Ranged && !RangeIsWhole && _rangeRan && Failure is null;

    private string DoneWord => Partial ? "partial" : Yes(QuestDone);

    /// <inheritdoc />
    protected override IEnumerable<ActionHandle?> Script()
    {
        Watch();
        try
        {
            foreach (var h in Guarded(Start()))
            {
                yield return h;
            }

            foreach (var h in Guarded(SkillNeedReady())) { yield return h; } // the file's needs_skill, before any walk (QuestRun.Lock.cs)
            foreach (var h in Guarded(DowngradeReady())) { yield return h; } // a downgrade quest's checks, before any walk (QuestRun.Downgrade.cs)
            foreach (var h in Guarded(SpecializeReady())) { yield return h; } // a specialize quest's (QuestRun.Specialize.cs)

            for (var i = _heldDone ? _last + 1 : _first; i <= _last && Failure is null && !_turnedInAtArm; i++)
            {
                var step = _quest.Steps[i];
                var word = QuestStepKinds.Word(step.Kind);
                Stage = string.Create(CultureInfo.InvariantCulture, $"{i}:{word}");
                CurrentStep = i;
                var started = S.Clock.Now;
                var mark = S.State.Chat.Total;
                _lastStepMark = mark;
                var doneItemBefore = _quest.Done.Item?.Wcid is { } di ? CountHeld(di) : 0;
                _read = string.Empty;
                OpenTimedPart(i);
                foreach (var h in Guarded(DefendIfAttacked())) { yield return h; } // M5 D88: an attacker is fought before the next step

                if (Failure is null && _quest.Hunt?.HoldBeforeStep == i)
                {
                    Stage = string.Create(CultureInfo.InvariantCulture, $"{i}:hold");
                    foreach (var h in Guarded(Hold())) { yield return h; } // the quest's hunt: she hunts its dungeon before its way out (QuestRun.Hold.cs)

                    Stage = string.Create(CultureInfo.InvariantCulture, $"{i}:{word}");
                }

                if (step.Todo is { } todo)
                {
                    Log($"step {i} ({word}: {step.What}) carries {todo}");
                }

                if (Failure is null)
                {
                    BeginTraps(step);
                    foreach (var h in Guarded(StepOf(step, i, mark))) { yield return h; }

                    foreach (var h in Guarded(EndTraps(step))) { yield return h; } // a plate's stop the walk's end left due (QuestRun.Traps.cs)
                }

                if (Failure is null)
                {
                    EndDeadlines(i);
                }

                var ok = Failure is null;
                if (ok)
                {
                    _stepsDone++;
                    if (step.Kind is QuestStepKind.Talk)
                    {
                        _lastTalk = i;
                    }
                }

                if (!_quest.Compiled)
                {
                    // M7 S5: a compiled errand's done is the sentinel (ErrandCompiler.DoneSentinel), never read: it is done when every step's check passed
                    _doneReply |= DoneReply is { } reply && QuestReads.Replied(S.State.Chat, mark, reply);
                    _doneItem |= _quest.Done.Item?.Wcid is { } item && CountHeld(item) > doneItemBefore;
                    _doneReward |= RewardLineSeen(mark);
                }

                Log(string.Create(CultureInfo.InvariantCulture, $"quest_step: n={i} kind={word} what={Word(step.What)} ok={Yes(ok)} ms={(S.Clock.Now - started) * 1000:0} {(_read.Length == 0 ? "read=none" : _read)}{(ok ? string.Empty : " fail=" + (_failName ?? "failed"))}"));
                CurrentStep = null; // between steps
                if (_skip is { } skip && i == skip.Last)
                {
                    i = skip.Resume - 1; // the resume's walk first is done: on at the resume step
                }

                if (_exitRecallResume is { } recalled)
                {
                    _exitRecallResume = null;
                    i = recalled - 1; // the recall took her out: the portal's use is not made, on at the next place
                }
            }

            CurrentStep = null;
            SayWardenWaits();
            if (Failure is null && (RangeIsWhole || _turnedInAtArm))
            {
                Stage = "done-check";
                foreach (var h in Guarded(_quest.Downgrades is not null ? DowngradeDone() : _quest.Specializes is not null ? SpecializeDone() : DoneCheck())) { yield return h; }
                if (QuestDone && Failure is null && _quest.Key == CrystallineCrag.Quest)
                {
                    foreach (var h in Guarded(RedeemCrystallineShards())) { yield return h; }
                }
                if (QuestDone && Failure is null && _quest.Key == MonroeStipend.Key && !Ranged)
                {
                    Stage = "stipend-home";
                    foreach (var h in Guarded(RecallHomeByCommand("stipend"))) { yield return h; }
                }
                if (QuestDone && Failure is null && _quest.Key == Menhir && !Ranged)
                {
                    Stage = "golden-chest";
                    foreach (var h in Guarded(CollectMenhirReward())) { yield return h; }
                }
            }
            else if (Failure is not null && RangeIsWhole)
            {
                DoneBeforeTheFailure();
            }
            else if (Failure is null)
            {
                _rangeRan = true;
                Stage = "partial";
                Log($"quest: the steps {RangeText} of {_quest.Steps.Count} ran; the done check and the completion wait for the range that ends at the last step (done=partial)");
            }
        }
        finally
        {
            if (_caveStated)
            {
                Fighter.WeaponWorth.For(S.State).Back(); // the sale after the run keeps what is best on his ground
            }

            CurrentStep = null; // a run cut in a step (disposed) names no step after it
            Emit();
        }
    }

    // ---------------------------------------------------------------------------------------------- the run

    private IEnumerable<ActionHandle?> Start()
    {
        Stage = "start";
        _xpStart = S.State.Self.Qualities.TotalExperience;
        var here = S.State.Self.Position;
        var ground = here is { } at ? BodyGround(at.CellId) : null;
        var now = S.Clock.Time.GetUtcNow();
        Log(string.Create(CultureInfo.InvariantCulture, $"quest start: {_quest} from={_from}; level {S.State.Self.Qualities.Level}, experience {_xpStart}; cell 0x{here?.CellId ?? 0:X8} ({(ground is null ? "no ground" : "on the ground " + ground.Key)}); {_quest.Steps.Count} steps: {string.Join(", ", _quest.Steps.Select(s => QuestStepKinds.Word(s.Kind)))}"));
        if (_quest.Compiled)
        {
            // M7 S5 (docs/instructions.md section 3): an order's compiled errand carries no timer (its key is its order's alone), so none is read and none can stop it
            Log($"quest start: {_quest.Key}: a compiled order errand: no timer is read");
        }
        else
        {
            Log(Context.QuestTimersInUse.Line(_quest, now));
        }

        if (_stepsArgument is not null)
        {
            ParseRange();
        }
        else if (_quest.Steps.Any(st => st.Kind is QuestStepKind.Combine or QuestStepKind.Apply))
        {
            Resume(); // M6 14 the Atlan wand: a crafted chain starts after what she holds of it
        }
        else if (_quest.FetchesWhatIsMissing)
        {
            _heldDone = _doneItem = _quest.Done.Item?.Wcid is { } sought && CountHeld(sought) > 0;
            if (_heldDone)
            {
                Log($"quest: resume: {_quest.Done.Item!.Name} is held: nothing is fetched any more, the done check follows");
                foreach (var h in HandsFor(_quest.Done.Item)) { yield return h; } // the stop may have come between the pick-up and the hands
            }
            else
            {
                var things = _quest.Steps.Where(s => s.Kind == QuestStepKind.PickUp).Select(s => s.Item!).ToLookup(t => CountHeld(t.Wcid!.Value) > 0);
                Log($"quest: resume: held: {string.Join(", ", things[true].Select(t => t.Name).DefaultIfEmpty("nothing"))}; to fetch: {string.Join(", ", things[false].Select(t => t.Name).DefaultIfEmpty("nothing"))}");
            }
        }

        if (!_quest.Compiled && _quest.Key is not (MageMilestones.Bellas or MageMilestones.Oswald)
            && !Context.QuestTimersInUse.IsDue(_quest, now))
        {
            // M6 5 F1 (review 5-R7): the client's own timer says not yet; named, before any walk (the server still gates the quest itself).
            Stop("start:not-due", $"the quest's timer says it is not due ({Context.QuestTimersInUse.Line(_quest, now)})");
        }

        if (_quest.Key == MonroeStipend.Key && Context.Facts.BoundAt is { } bound &&
            bound.CellId >> 16 != Context.Dungeon.Home.LifestoneCell >> 16)
        {
            Stop("stipend:binding", "The character is bound away from the home lifestone.");
        }

        if (_from == JourneyPlans.FromGround && ground is null)
        {
            Stop("start:not-on-ground", $"from={_from} but the body stands in cell 0x{here?.CellId ?? 0:X8}, in no ground of the catalog");
        }

        // A range that starts past the arming talk: the arm is the earlier journey's (D62), so the kill step reads the last talk before the range.
        _lastTalk = _quest.Steps.Select((s, i) => (s, i)).LastOrDefault(t => t.s.Kind == QuestStepKind.Talk && (t.i < _first || (_skip is { } skip && t.i > skip.Last && t.i < skip.Resume))) is { s: not null } armed ? armed.i : -1;

        // The kill step's arm (QuestManager.HandleKillTask counts only for a player who holds the task, @95ef426d Managers/QuestManager.cs:605): a talk before it in the file's order.
        for (var i = 0; i < _quest.Steps.Count; i++)
        {
            if (_quest.Steps[i].Kind == QuestStepKind.Kill && !_quest.Steps.Take(i).Any(s => s.Kind == QuestStepKind.Talk))
            {
                Stop("kill:unarmed", $"the kill step {i} has no talk before it in the file (the talk is the task's arm)");
            }
        }

        yield break;
    }

    /// <summary>Reads <c>&lt;from&gt;-&lt;to&gt;</c> (0-based, inclusive, both within the file's steps); anything else is a named stop at the start.</summary>
    private void ParseRange()
    {
        var parts = _stepsArgument!.Split('-');
        if (parts.Length != 2 || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var from) || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var to))
        {
            Stop("steps:malformed", $"{JourneyPlans.StepsArgument}={_stepsArgument} is not <from>-<to> (two whole numbers)");
        }
        else if (from > to || to >= _quest.Steps.Count)
        {
            Stop("steps:out-of-range", $"{JourneyPlans.StepsArgument}={_stepsArgument}: the file has steps 0-{_quest.Steps.Count - 1} and the range must run forward within them");
        }
        else
        {
            _first = from;
            _last = to;
            Log($"quest: the range {RangeText} of the file's steps 0-{_quest.Steps.Count - 1}");
        }
    }

    /// <summary>
    /// M6 14 the Atlan wand: a crafted chain (a file with a combine or an apply) cut after its hunt or its combines starts after the latest step whose product she holds with every input the later steps need (<see cref="QuestResume.From"/>), one
    /// line; a chain whose done item she holds already took it (the item decides the done check). A start at a step that needs her where the go steps before it lead walks those go steps first when she is not within
    /// <see cref="QuestStepLeg.UseReachMetres"/> of the last one's point (<see cref="AtPlace"/>): without them a give resumed in another town finds no one in view.
    /// </summary>
    private void Resume()
    {
        var point = QuestResume.From(_quest, ReadyCount, S.State.Self.Position?.CellId >> 16, AtPlace);
        if (point.Step == 0)
        {
            return;
        }

        _first = point.Step;
        if (point.WalkFirst is { } walk)
        {
            _first = walk.First;
            _skip = (walk.Last, point.Step);
        }

        if (_quest.Done.Item?.Wcid is { } doneItem && CountHeld(doneItem) > 0 && _quest.Steps.Take(point.Step).Any(st => QuestResume.ProductOf(st)?.Wcid == doneItem))
        {
            _doneItem = true; // the step that makes the done item is behind the start, and the item is held
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"quest: resume: the run starts at step {point.Step} of 0-{_quest.Steps.Count - 1} ({QuestStepKinds.Word(_quest.Steps[point.Step].Kind)}: {_quest.Steps[point.Step].What}): {point.Why}"));
    }

    /// <summary>Whether she stands within <see cref="QuestStepLeg.UseReachMetres"/> of <paramref name="place"/>'s point in its landblock (a place with no point: anywhere in its landblock).</summary>
    private bool AtPlace(QuestPlace place)
    {
        if (S.State.Self.Position is not { } here || here.CellId >> 16 != place.Cell >> 16)
        {
            return false;
        }

        return place.Point is not { } point || Vector3.Distance(here.Origin, point) <= UseReachMetres;
    }

    private IEnumerable<ActionHandle?> StepOf(QuestStep step, int index, long mark) => step.Kind switch
    {
        _ when _quest.Key == WhisperingBlade.Key => BladeJourney(),
        _ when _quest.Key == MageMilestones.Blue => BlueJourney(),
        _ when _quest.Key == MageMilestones.Yellow => YellowJourney(),
        _ when _quest.Key == MageMilestones.Oswald => OswaldJourney(),
        _ when _quest.Key == MageMilestones.Bellas => BellasJourney(),
        _ when _quest.Key == "golden-chest" => GoldenChestStep(step),
        _ when _quest.Key == Menhir => ResearchStep(step, index, mark),
        QuestStepKind.Go when HerbGoNotNeeded(step) => HerbGoSkipped(step),
        QuestStepKind.Go => GoOrRecall(step, index),
        QuestStepKind.Talk when _quest.Downgrades?.Way.Guardian.Wcid == step.Target?.Wcid => GuardianTalk(step, mark),
        QuestStepKind.Talk when _quest.Key == MonroeStipend.Key => CollectStipend(step),
        QuestStepKind.Talk => TalkStep(step, index, mark),
        QuestStepKind.Give when _quest.Downgrades is not null && step.Item is null => HerbGive(step),
        QuestStepKind.Give => GiveStep(step),
        QuestStepKind.Use when step.Opens is not null => LeverStep(step, mark),
        QuestStepKind.Use when _quest.SkillGem is { } change && change.Gem.Wcid == step.Target?.Wcid => GemUse(change, mark),
        QuestStepKind.Use => UseStep(step, mark),
        QuestStepKind.Unlock => UnlockStep(step),
        QuestStepKind.PickUp => PickUpStep(step),
        QuestStepKind.Wear => WearStep(step),
        QuestStepKind.Buy when HerbHeld(step) => HerbNotBought(step),
        QuestStepKind.Buy when !_quest.Compiled && step.Item?.Wcid is { } bought && ReadyCount(bought) >= step.Count => HeldNotBought(step),
        QuestStepKind.Buy => BuyStep(step),
        QuestStepKind.Recall => RecallStep(step),
        QuestStepKind.Confirm => ConfirmStep(step),
        QuestStepKind.Kill => KillStep(step, mark),
        QuestStepKind.HuntUntil => HuntStep(step),
        QuestStepKind.Combine or QuestStepKind.Apply => RecipeStep(step),
        _ => StopSteps($"step:{QuestStepKinds.Word(step.Kind)}", $"TODO(m6-quest-step-{QuestStepKinds.Word(step.Kind)}): the quest station has no act for this kind"),
    };

    /// <summary>
    /// M6 8 (live 2026-11-11 08:48 UTC, m6-quest-done-before-fail): a step failed after the quest's own done evidence was seen (the reward's reply, the reward's item): the stolen goods paid +66,725 at the
    /// give, then the walk home failed at Yaraq's portal, the station ended failed with nothing recorded, and the next run of the ladder (the rung move) called the whole errand again. The completion is the
    /// server's, so it is recorded and saved as <see cref="DoneCheck"/> does, and <see cref="QuestDone"/> says so; the station still ends failed by its own step, so its verdict reads <c>done=yes ok=no</c>.
    /// The stamp is not asked here (a failed station sends nothing more): the reply and the item decide.
    /// </summary>
    private void DoneBeforeTheFailure()
    {
        if (_quest.Key is MageMilestones.Bellas or MageMilestones.Oswald or MageMilestones.Blue or MageMilestones.Yellow) return;
        if (_quest.Compiled)
        {
            return; // M7 S5: a compiled errand has no done evidence of its own and records nothing; its order reads which steps passed (steps= and fail=)
        }

        var done = _quest.Done;
        var replyOk = done.Reply is null || _doneReply;
        var itemOk = done.Item is null || _doneItem;
        if (!replyOk || !itemOk || (done.RewardLine && !_doneReward) || (done.Reply is null && done.Item is null))
        {
            return;
        }

        var how = _doneReply ? QuestTimers.HowReply : QuestTimers.HowItem;
        var entry = Context.CompleteQuest(_quest, S.Clock.Time.GetUtcNow(), how);
        _timer = Context.QuestStore is null ? "memory" : "saved";
        QuestDone = true;
        Log(string.Create(CultureInfo.InvariantCulture, $"done: check after the failure ({_failName ?? "failed"}): the quest's done evidence was seen before it (reply={(done.Reply is null ? "-" : Yes(_doneReply))} item={(done.Item is null ? "-" : Yes(_doneItem))}): recorded by {how}: completions {entry.Completions}, next due {(entry.NextDue is { } n ? n.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) : "never (once)")}; timers {_timer}; the station still ends failed (m6-quest-done-before-fail)"));
    }

    private IEnumerable<ActionHandle?> DoneCheck()
    {
        // These two routes verify payment and write their own receipt before recalling.
        if (_quest.Key is MageMilestones.Bellas or MageMilestones.Oswald)
        {
            if (!QuestDone) Stop("done:unconfirmed", $"No verified reward for {_quest.Key}");
            yield break;
        }
        if (_quest.Key == WhisperingBlade.Key)
        {
            // Each completed milestone is already committed separately, including a final turn-in before a lost connection.
            QuestDone = _stepsDone == 1 && Failure is null;
            _timer = Context.QuestStore is null ? "memory" : "saved";
            yield break;
        }

        if (_quest.Compiled)
        {
            // M7 S5 (docs/instructions.md section 3, "Compiled"): done when every step's check passed; no stamp is asked, no trophy pickup read and nothing recorded (no timer). Each item's own proof is its order's.
            var count = _last - _first + 1 - (_skip is { } skip ? skip.Resume - skip.Last - 1 : 0); // the steps a resume's walk first passed over are not run
            QuestDone = Failure is null && _stepsDone == count;
            _timer = "none";
            Log(string.Create(CultureInfo.InvariantCulture, $"done: compiled: {(QuestDone ? "every step's check passed" : "not every step's check passed")} ({_stepsDone} of {count}, the range {RangeText}): done={Yes(QuestDone)}; no timer"));
            if (!QuestDone)
            {
                Stop("done:steps-short", string.Create(CultureInfo.InvariantCulture, $"the compiled errand's steps passed {_stepsDone} of {count} with no failure named"));
            }

            yield break;
        }

        var done = _quest.Done;
        if (DoneReply is { } doneReply && !_doneReply)
        {
            // The done line may follow the last step's reply by a moment (San Ming's "Congratulations!" is the emote chain's last Tell, at a delay of 1 s: facts.md section 3).
            foreach (var h in Until(() => QuestReads.Replied(S.State.Chat, _lastStepMark, doneReply), AfterSeconds)) { yield return h; }

            _doneReply = QuestReads.Replied(S.State.Chat, _lastStepMark, doneReply);
        }

        if (done.RewardLine && !_doneReward)
        {
            foreach (var h in Until(() => RewardLineSeen(_lastStepMark), AfterSeconds)) { yield return h; }

            _doneReward = RewardLineSeen(_lastStepMark);
        }

        var stampHeld = false;
        var stampRead = false;
        if (done.Stamp is { } stamp)
        {
            var has = S.Tools.HasQuest(stamp, ActionSource.Host);
            yield return has;
            stampRead = has.Outcome is { Kind: ActionOutcomeKind.Confirmed } && has.Result is not null;
            stampHeld = has.Result is { Held: true };
            Log($"done: the quest stamp {stamp} asked: {(stampRead ? "held=" + Yes(stampHeld) : "unread (" + Describe(has) + "): the reply and the item decide")}");
        }

        var replyOk = done.Reply is null || _doneReply;
        var itemOk = done.Item is null || _doneItem;
        var stampOk = done.Stamp is null || stampHeld || !stampRead;
        var rewardOk = !done.RewardLine || _doneReward;
        QuestDone = replyOk && itemOk && stampOk && rewardOk && (done.Reply is not null || done.Item is not null || stampHeld);
        Log($"done: {done}: reply={(done.Reply is null ? "-" : Yes(_doneReply))} item={(done.Item is null ? "-" : Yes(_doneItem))} stamp={(done.Stamp is null ? "-" : stampRead ? Yes(stampHeld) : "unread")}{(done.RewardLine ? " reward_line=" + Yes(_doneReward) : string.Empty)}: done={Yes(QuestDone)}");
        if (!QuestDone)
        {
            Stop("done:not-seen", $"the quest's done check did not hold ({done}{(DoneReply != done.Reply ? $"; the reply read as \"{DoneReply}\"" : string.Empty)})");
        }

        foreach (var h in KeepsUntilLore()) { yield return h; }

        var how = stampHeld ? QuestTimers.HowServerStamp : _doneReply ? QuestTimers.HowReply : QuestTimers.HowItem;
        var pickups = TrophyPickups.For(S.State);
        var at = pickups.StartOf(_quest, S.Clock.Time.GetUtcNow(), out var timerFrom); // M6 audit: a tusk's timer runs from its pickup, which the server stamps (timer_from pickup)
        var entry = Context.CompleteQuest(_quest, at, how); // M6 5 Q2: record, save through the host's store, log the line
        if (TrophyPickups.PickupItem(_quest) is { Wcid: { } given })
        {
            pickups.Forget(given); // given away: the next one is a new pickup
        }

        _timer = Context.QuestStore is null ? "memory" : "saved";
        Log(string.Create(CultureInfo.InvariantCulture, $"done: recorded by {how}: completions {entry.Completions}, next due {(entry.NextDue is { } n ? n.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture) : "never (once)")}; the timer from {timerFrom}; timers {_timer}"));
    }

    // ---------------------------------------------------------------------------------------------- the steps

    /// <summary>
    /// A go: check (where the body stands), act, check (the place's landblock, then the target in view). In the place's travel place: the walk for the step's purpose (<see cref="QuestStepLeg.WalkWithRecovery"/>). From a ground: with
    /// <c>from=ground</c> and the ground's exit leading to the place's travel place, <see cref="RungRoute.Decide"/>'s first home leg (the exit hop) only; else the rung change home (<see cref="RungChangeStation"/>). From a town to another: the
    /// Town Network trip (<see cref="TownNetworkTrip"/>, each hop a <see cref="PortalHopLeg"/>) as the buy-trip's hops.
    /// </summary>
    private IEnumerable<ActionHandle?> Go(QuestStep step)
    {
        if (step.Place is not { } place)
        {
            uint guid = 0;
            foreach (var h in Approach(step.Target!.Wcid!.Value, step.Target.Name, g => guid = g, serverWalks: false)) { yield return h; }

            _read = string.Create(CultureInfo.InvariantCulture, $"via=walk at=0x{S.State.Self.Position?.CellId ?? 0:X8} target=0x{guid:X8}");
            yield break;
        }

        if (_quest.FetchedAlready(step, CountHeld) is { } thing)
        {
            Log($"go: {step.What}: {thing.Name} ({thing.Wcid}) is held already and the next step picks it up: no walk");
            _read = "via=none held=yes";
            yield break;
        }

        if (step.Target?.Wcid is { } sought && NextPicksUp(step, sought) && CountHeld(sought) > 0)
        {
            if (HeldEnough(sought))
            {
                // M6 14 the Atlan wand: the stone held already (the stone's own errand, an earlier run): the walk to it is not made; the pick-up step says held
                Log($"go: {step.What}: {step.Target.Name} ({sought}) is held already and the next step picks it up: no walk");
                _read = "via=none held=yes";
                yield break;
            }

            // M6 sprint (m6-villa-held-stone, docs/session.md section 148): the file's own done item is what the run fetches; one held does not end it (runs 9 to 11: the stone fetch said held, then failed done:not-seen)
            Log(string.Create(CultureInfo.InvariantCulture, $"go: {step.What}: {step.Target.Name} ({sought}) is held ({CountHeld(sought)}), and it is the quest's done item: the run fetches one more, so the walk is made (m6-villa-held-stone)"));
        }

        RoundForTheWalk(step, place);
        foreach (var h in HandsForCave(step)) { yield return h; }

        LastPlace = place;
        var via = new List<string>();
        var foughtBefore = WalkFightBacks;
        var here = Here();
        var goal = place.Cell >> 16;
        Log(string.Create(CultureInfo.InvariantCulture, $"go: {step.What}: from cell 0x{here.CellId:X8} ({PlaceKey(here.CellId >> 16) ?? "no place"}) to {place} ({PlaceKey(goal) ?? "no place"})"));
        if (_quest.Key == CrystallineCrag.Quest && step.Target?.Wcid == 40103)
        {
            foreach (var h in ApproachCragGiver(via)) { yield return h; }
            here = Here();
        }

        if (!SamePlace(here.CellId >> 16, goal) && BodyGround(here.CellId) is { } ground)
        {
            var exit = _from == JourneyPlans.FromGround ? ExitHopTo(ground, goal) : null;
            if (exit is not null)
            {
                via.Add("exit-hop");
                foreach (var h in Hop(exit, $"the quest {_quest.Key}: {ground.Key}'s exit toward {place.Name} (from=ground, D58)", "go:exit-hop")) { yield return h; }
            }
            else
            {
                via.Add("rung-change-home");
                Log($"walking: purpose=quest (the quest {_quest.Key}: home from {ground.Key} by the rung change, then to {place.Name})");
                var run = new RungChangeStation(RungDirection.Home).Start(Context.WithDungeon(ground));
                foreach (var h in SubRunOf(run)) { yield return h; }

                Log($"go: the way home from {ground.Key}: {run.VerdictFields()}");
                Require(Verify(run.Ok, $"go: the rung change home from {ground.Key} failed: {run.VerdictFields()}"), "go: rung-change home failed");
            }
        }

        here = Here();
        if (!SamePlace(here.CellId >> 16, goal))
        {
            via.Add(TownNetworkTrip.TravelWord);
            foreach (var h in TownTrip(step, place)) { yield return h; }
        }

        here = Here();
        Require(Verify(SamePlace(here.CellId >> 16, goal), $"go: after the travel the body stands in cell 0x{here.CellId:X8}, not in {place}'s place"), "go: off-place");
        var target = step.Target?.Wcid;
        if (place.Point is { } point)
        {
            var cell = Cell(place.Cell);
            var guid = target is { } w ? WorldObjectNear(w, cell, point, SearchMetres) : 0;
            if (guid != 0 && Distance(guid) <= UseRange + 1)
            {
                Log($"go: {step.What}: {step.Target!.Name} (0x{guid:X8}) is in reach already ({Distance(guid):0.0} m)");
            }
            else
            {
                via.Add("walk");
                Log($"walking: purpose=quest ({step.What}: the quest {_quest.Key}'s step to {place.Name})");
                Func<double?>? person = target is { } wcid ? () => NearestOfWcid(wcid) is var seen and not 0 ? Distance(seen) : null : null;
                var seek = PersonOf(step, guid, cell, point);
                var walk = new TravelRequest(Destination(place.Name, cell, point), TravelPurpose.Cell, guid, guid == 0 ? 0 : UseRange, Way: WayOf(step), Person: seek, UseReach: guid == 0 ? 0 : UseReachMetres)
                {
                    InteractionTarget = target is { } id ? (id, step.Target!.Guid) : null
                };
                foreach (var h in WalkWithRecovery(walk, step.What, person)) { yield return h; }
            }
        }

        if (target is { } t && !(Next(step) is { RespawnSeconds: not null, Target.Wcid: { } taken } && taken == t)) // the pick-up reads whether its creature stands, lies dead or is gone
        {
            foreach (var h in Until(() => NearestOfWcid(t) != 0, NpcSeconds)) { yield return h; }

            Require(Verify(NearestOfWcid(t) != 0, $"go: {step.Target!.Name} ({t}) is not in the object table after the walk to {place}"), "go: target not in view");
        }

        var fought = WalkFightBacks - foughtBefore;
        _read = string.Create(CultureInfo.InvariantCulture, $"via={(via.Count == 0 ? "none" : string.Join("+", via))} at=0x{S.State.Self.Position?.CellId ?? 0:X8}{(fought > 0 ? " fought_back=" + fought : string.Empty)}");
    }

    /// <summary>
    /// M6 sprint (<c>m6-quest-person-reach</c>; run 11 2026-11-21 14:44:05 UTC: the walk to Shoichi began at Lin's arrival 0xDC3C0011, two landblocks from him, so <c>guid</c> was 0 and the walk a point walk, <c>object=null</c>): the
    /// go step's person, by the weenie class the step names, for a walk that begins with him out of view; the walk makes him its goal once the station's own lookup finds him (<see cref="QuestStepLeg.WorldObjectNear"/>: of his weenie
    /// class, within <see cref="QuestStepLeg.SearchMetres"/> of his standing point in its landblock) and ends as arrived on a contact with him (<see cref="TravelPerson"/>). Null: he is in view already (the walk's goal is him from the
    /// start), or the step names no weenie class. The log line says which.
    /// </summary>
    private TravelPerson? PersonOf(QuestStep step, uint guid, uint cell, Vector3 point)
    {
        if (guid != 0 || step.Target?.Wcid is not { } wcid)
        {
            return null;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"go: {step.What}: {step.Target.Name} ({wcid}) is not in view yet: the walk goes to his point in 0x{cell:X8}, and its goal becomes him once he is in view (within {SearchMetres:0} m of it) or ends on a contact with him (m6-quest-person-reach)"));
        return new TravelPerson(step.Target.Name, wcid, () => WorldObjectNear(wcid, cell, point, SearchMetres), UseRange);
    }

    /// <summary>
    /// The walk to a stone in a cave is made with the weapon and the shield his hands choose for the creatures there, taken before he sets out: one that nothing in his hand hurts is a wall to the walk's plan. They count until the run
    /// ends, so no fight on the way puts the other weapon back. Nothing for any other walk, and nothing for a role that casts.
    /// </summary>
    private IEnumerable<ActionHandle?> HandsForCave(QuestStep step)
    {
        if (S.State.Policy.Role.Attack != RoleAttack.Swing || Housing.WritFacts.Caves.FirstOrDefault(c => c.StoneWcid == step.Target?.Wcid) is not { Guards.Count: > 0 } cave)
        {
            yield break;
        }

        Fighter.WeaponWorth.For(S.State).OnCreatures(cave.Guards, S.Dats, S.SkillTable);
        _caveStated = true;
        if (RoleHands.BetterInPack(S.State) is not { } better)
        {
            yield break;
        }

        foreach (var h in DefendIfAttacked()) { yield return h; }

        var exchange = new WeaponExchange(Log, text => Warn(Stage, text));
        _ = exchange.Begin(S.State, better, "hands", $"for the creatures of the cave of the {cave.StoneName}", Autopilot.AutopilotPlain.WeaponForGround(better.Name, $"the cave of the {cave.StoneName}"));
        while (exchange.Step(S, S.Clock.Now)) { yield return null; } // bounds itself (HandsRun.MaxSeconds)
    }

    private bool _caveStated; // the hands are judged on a cave's creatures until the run ends

    /// <summary>M6 14: the step after <paramref name="step"/> is a pick-up of <paramref name="wcid"/>.</summary>
    private bool NextPicksUp(QuestStep step, uint wcid) => Next(step) is { Kind: QuestStepKind.PickUp, Item.Wcid: { } item } && item == wcid;

    private QuestStep? Next(QuestStep step) => step.Index + 1 < _quest.Steps.Count ? _quest.Steps[step.Index + 1] : null;

    /// <summary>M6 8 B2c: a go step's authored way as the frames the walk follows (the points of the file, in their cells), or null.</summary>
    private IReadOnlyList<CellFrame>? WayOf(QuestStep step) => step.Way?.Select(p => new CellFrame(Cell(p.Cell), new AcFrame(p.Point!.Value, Quaternion.Identity))).ToList();

    private IEnumerable<ActionHandle?> TalkStep(QuestStep step, int index, long mark)
    {
        var arms = _quest.Steps.Skip(index + 1).TakeWhile(s => s.Kind != QuestStepKind.Talk).Any(s => s.Kind == QuestStepKind.Kill);
        Func<long, bool>? turnedIn = arms && _quest.Done.Reply is { } doneReply ? m => QuestReads.Replied(S.State.Chat, m, doneReply) : null; // M6 14 guard task: an arming talk whose counter was already complete is the turn-in
        foreach (var h in Talk(step, turnedIn)) { yield return h; }

        foreach (var h in Reward(mark)) { yield return h; }

        if (turnedIn is not null && turnedIn(mark) && Failure is null)
        {
            // M6 14 guard task: the server's counter was complete before this talk (a new process reads it here first): the giver took the turn-in at once; the rest of the file is done by it, and the done check runs now
            _turnedInAtArm = true;
            Log($"talk: {step.Target!.Name} answered the arming talk with the quest's done reply ('{_quest.Done.Reply}'): the counter was complete, so this talk was the turn-in; the steps after it are done by it, and the done check follows");
        }
        else if (arms)
        {
            Log($"talk: {step.Target!.Name}'s talk is the kill task's arm (the next kill step counts from here; an unarmed kill counts nothing, @95ef426d Managers/QuestManager.cs:605)");
        }

        _read = string.Create(CultureInfo.InvariantCulture, $"replied=yes reward_line={QuestReads.Reward(S.State.Chat, mark)?.Experience ?? 0}{(arms ? " armed=yes" : string.Empty)}");
    }

    /// <summary>Waits until no chat line has arrived for <paramref name="quiet"/> seconds, or <paramref name="max"/> seconds passed.</summary>
    private IEnumerable<ActionHandle?> ChatQuiet(double quiet, double max)
    {
        var total = S.State.Chat.Total;
        var since = S.Clock.Now;
        bool Quiet()
        {
            if (S.State.Chat.Total != total)
            {
                total = S.State.Chat.Total;
                since = S.Clock.Now;
            }

            return S.Clock.Now - since >= quiet;
        }

        foreach (var h in Until(Quiet, max)) { yield return h; }
    }

    /// <summary>
    /// A give, check, act, check: before, the item held and the NPC in reach; act, one Give; after, the server's give line (<see cref="QuestReads.Give"/>), the item gone, the reply, the stamp, the reward line and the experience property, and
    /// the expected item arriving. The NPC's busy refusal (0x04CE, <c>AiRefuseItemDuringEmote</c>) waits for the chat to go quiet (<see cref="ChatQuiet"/>) and gives again, <see cref="BusyGives"/> gives at most (<c>recovery=give-after-busy</c>); any other refusal stops by name (<c>give:refused:&lt;outcome&gt;</c>).
    /// </summary>
    private IEnumerable<ActionHandle?> GiveStep(QuestStep step)
    {
        var npcWcid = step.Target!.Wcid!.Value;
        var item = step.Item!.Wcid!.Value;
        var copyGuid = NamedOf(step); // an order's compiled step gives the copy named at the take
        if (copyGuid != 0 && !InPack(item).Contains(copyGuid))
        {
            Stop("give:not-held", $"the named copy 0x{copyGuid:X8} of {step.Item} is not held (the order's take named it)");
        }

        var itemGuid = copyGuid != 0 ? copyGuid : InPack(item).FirstOrDefault();
        Require(Verify(itemGuid != 0, $"give: the pack holds no {step.Item.Name} ({item})"), "give: no item");
        uint npc = 0;
        foreach (var h in Approach(npcWcid, step.Target.Name, g => npc = g)) { yield return h; }

        var npcName = NameOf(npc);
        var xpBefore = S.State.Self.Qualities.TotalExperience;
        var giftBefore = step.Expect.Item?.Wcid is { } gw ? CountHeld(gw) : 0;
        var heldBefore = CountHeld(item);
        long mark = 0;
        QuestGive? line = null;
        for (var attempt = 0; attempt < BusyGives; attempt++)
        {
            mark = S.State.Chat.Total;
            var give = S.Actions.Give(npc, itemGuid, 1, ActSource);
            yield return give;
            Log($"give: {step.Item.Name} (0x{itemGuid:X8}) to {npcName} (0x{npc:X8}): {Describe(give)}");
            var m = mark;
            foreach (var h in Until(() => QuestReads.Give(S.State.Chat, m, npcName) is not null || !InPack(item).Contains(itemGuid) || (step.Expect.Reply is not null && Replied(step.Expect, m)), AfterSeconds)) { yield return h; }

            line = QuestReads.Give(S.State.Chat, mark, npcName);
            if (line is { Outcome: QuestGiveOutcome.Busy } && attempt < BusyGives - 1)
            {
                Recoveries++;
                Log(string.Create(CultureInfo.InvariantCulture, $"recovery=give-after-busy: {npcName} refused {step.Item.Name} while its emote runs (0x{QuestReads.BusyCode:X4}); waiting for {BusyQuietSeconds:0.#} s of quiet in the chat, {BusyMaxSeconds:0} s at most, then give {attempt + 2} of {BusyGives}"));
                foreach (var h in ChatQuiet(BusyQuietSeconds, BusyMaxSeconds)) { yield return h; }

                continue;
            }

            break;
        }

        var taken = !InPack(item).Contains(itemGuid) || CountHeld(item) < heldBefore;
        if (line is { Accepted: false } refusal)
        {
            Stop("give:refused:" + KebabCase(refusal.Outcome.ToString()), $"{npcName} refused {step.Item.Name}: {refusal.Outcome} \"{refusal.Text}\"{Said(mark)}");
        }

        if (!taken && line is null && !Replied(step.Expect, mark))
        {
            Stop("give:no-answer", $"{npcName} took nothing and the server said nothing {AfterSeconds:0} s after the Give{Said(mark)}");
        }

        if (step.Expect.Reply is not null && !Replied(step.Expect, mark))
        {
            foreach (var h in Until(() => Replied(step.Expect, mark), AfterSeconds)) { yield return h; }
        }

        var replied = Replied(step.Expect, mark);
        Log($"give: taken={Yes(taken)} give_line={(line is null ? "none" : line.Outcome.ToString().ToLowerInvariant())} replied={Yes(replied)}{Said(mark)}");
        Require(Verify(taken, $"give: {step.Item.Name} is still in the pack after the Give", itemGuid, mark), "give: not taken");
        Require(Verify(replied, $"give: {npcName} took {step.Item.Name} but did not reply '{step.Expect.Reply}'", 0, mark), "give: no reply");
        foreach (var h in StampCheck(step)) { yield return h; }

        foreach (var h in Reward(mark)) { yield return h; }

        if (step.Expect.Item?.Wcid is { } gift)
        {
            foreach (var h in Until(() => CountHeld(gift) > giftBefore, AfterSeconds)) { yield return h; }

            Require(Verify(CountHeld(gift) > giftBefore, $"give: {npcName} gave no {step.Expect.Item.Name} ({gift}) after {step.Item.Name} (held {giftBefore} before, {CountHeld(gift)} now)", 0, mark), "give: no gift");
            Log(GiftArrivedLine(step.Expect.Item.Name, giftBefore, CountHeld(gift)));
        }

        var reward = QuestReads.Reward(S.State.Chat, mark);
        var xp = S.State.Self.Qualities.TotalExperience - xpBefore;
        Log(string.Create(CultureInfo.InvariantCulture, $"give: experience {xpBefore} -> {S.State.Self.Qualities.TotalExperience} (+{xp}); the reward line {(reward is null ? "none" : $"{reward.Experience} ({reward.Lines} line(s))")}"));
        _read = string.Create(CultureInfo.InvariantCulture, $"taken=yes give_line={(line is null ? "none" : "given")} replied={Yes(replied)} reward_line={reward?.Experience ?? 0} xp=+{xp}");
    }

    private IEnumerable<ActionHandle?> UseStep(QuestStep step, long stepMark)
    {
        _ = step.Target ?? throw new InvalidOperationException($"use: step {step.Index} names no target (the loader requires one)");
        // The approach can take the Sanctum on contact. Its near-side object
        // remains visible across the transfer because both rooms share a landblock.
        if (_quest.Downgrades is { Way: var way } && step.Target.Wcid == way.Sanctum.Wcid && step.Place == way.SanctumDrop)
        {
            foreach (var h in Until(() => S.State.Self.Travel == SelfTravel.Present, PortalSeconds)) { yield return h; }
            if (S.State.Self.Travel == SelfTravel.Present && AtPortalDrop(way.SanctumDrop))
            {
                _read = string.Create(CultureInfo.InvariantCulture, $"taken=on-arrival at=0x{S.State.Self.Position?.CellId ?? 0:X8}");
                Log($"use: already at the drop of {step.Target.Name}, continuing to the warden");
                yield break;
            }
        }

        if (step.Chest is not null)
        {
            PlanChest(step); // check before: what she takes from the chest is decided before its one key is used (QuestRun.Chest.cs)
        }

        var copyGuid = step.Item is null ? 0 : NamedOf(step); // an order's compiled step uses the copy named at the take
        if (copyGuid != 0 && !InPack(step.Item!.Wcid!.Value).Contains(copyGuid))
        {
            Stop("use:not-held", $"the named copy 0x{copyGuid:X8} of {step.Item} is not held (the order's take named it)");
        }

        uint target = 0;
        foreach (var h in ApproachToUse(step.Target, g => target = g, movesHer: step.Place is not null)) { yield return h; }

        var keyGuid = copyGuid != 0 ? (InPack(step.Item!.Wcid!.Value).Contains(copyGuid) ? copyGuid : 0) : step.Item?.Wcid is { } key ? InPack(key).FirstOrDefault() : 0;
        if (copyGuid != 0 && keyGuid == 0)
        {
            Stop("use:not-held", $"the named copy 0x{copyGuid:X8} of {step.Item} left the packs on the way to {step.Target.Name}");
        }

        Require(Verify(step.Item is null || keyGuid != 0, $"use: the pack holds no {step.Item?.Name}"), "use: no item");
        var giftBefore = step.Expect.Item?.Wcid is { } gw ? CountHeld(gw) : 0;
        var landblock = S.State.Self.Position?.CellId >> 16 ?? 0;
        var cellBefore = S.State.Self.Position?.CellId ?? 0;
        bool Seen(long m) =>
            (step.Expect.Reply is not null && Replied(step.Expect, m))
            || (step.Expect.Item?.Wcid is { } g && CountHeld(g) > giftBefore)
            || (step.Place is { } p && S.State.Self.Position is { } now && S.State.Self.Travel == SelfTravel.Present
                && (p.Cell >> 16 != landblock ? now.CellId >> 16 == p.Cell >> 16 : ArrivedWithin(p, cellBefore))); // a portal inside one landblock (the temple's Inner Sanctum): its drop's cell
        var named = step.Expect.Reply is not null || step.Expect.Item is not null || step.Place is not null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            if (attempt == 1)
            {
                Recoveries++;
                Log($"recovery=use-again: nothing showed {AfterSeconds:0} s after the use of {step.Target.Name}; walking up again and using once more");
                foreach (var h in ApproachToUse(step.Target, g => target = g, movesHer: step.Place is not null)) { yield return h; }
            }

            var mark = S.State.Chat.Total;
            var use = keyGuid != 0 ? S.Actions.UseWithTarget(keyGuid, target, ActSource) : S.Actions.Use(target, ActSource);
            yield return use;
            Log($"use: {step.Target.Name} (0x{target:X8}){(keyGuid == 0 ? string.Empty : $" with {step.Item!.Name} (0x{keyGuid:X8})")}: {Describe(use)}");
            if (!named)
            {
                _read = "used=yes";
                yield break;
            }

            foreach (var h in Until(() => Seen(mark), step.Place is not null ? PortalSeconds : AfterSeconds)) { yield return h; }

            if (Seen(mark))
            {
                foreach (var h in StampCheck(step)) { yield return h; }

                if (step.Chest is not null && step.Item?.Wcid is { } usedKey)
                {
                    Log($"use: {step.Item.Name} after the unlock: {CountHeld(usedKey)} held (ACE UnlockerHelper.ConsumeUnlocker takes a key of Structure 1 from the pack)");
                }

                _read = string.Create(CultureInfo.InvariantCulture, $"used=yes at=0x{S.State.Self.Position?.CellId ?? 0:X8}");
                yield break;
            }

            Warn(Stage, $"use: nothing showed after the use of {step.Target.Name} (attempt {attempt + 1}; expect {step.Expect}{(step.Place is null ? string.Empty : ", the arrival in " + step.Place)})", target, mark);
        }

        Stop("use:nothing-seen", $"nothing showed after the use of {step.Target.Name} and the recovery{Said(stepMark)}");
    }

    private IEnumerable<ActionHandle?> PickUpStep(QuestStep step)
    {
        if (step.Target is null)
        {
            foreach (var h in PickUpFloor(step)) { yield return h; }
        }
        else if (step.RespawnSeconds is { } respawn)
        {
            foreach (var h in PickUpFromCreature(step, respawn)) { yield return h; }
        }
        else if (step.Target.Wcid is { } holder && NearestOfWcid(holder) is var guid && guid != 0 && IsCreature(guid))
        {
            foreach (var h in KillAndLoot(step)) { yield return h; }
        }
        else
        {
            foreach (var h in PickUpFromContainer(step)) { yield return h; }
        }

        foreach (var h in HandsFor(step.Item!)) { yield return h; }

        var item = step.Item!.Wcid!.Value;
        _read = string.Create(CultureInfo.InvariantCulture, $"held={CountHeld(item)} worn={Yes(WornWcid(item))}");
    }

    /// <summary>
    /// A pick-up from a container in reach (M6 item 8), check, act, check: before, held already is done at once, else the chest is walked to; act, one open (a locked chest stops <c>pick-up:locked</c>: ACE sends only the sound 0x94, <see cref="ActionReason.Locked"/>, @95ef426d
    /// <c>WorldObjects/Chest.cs:105-112</c>; an empty one <c>pick-up:empty</c>), the wanted weenie class among its contents, one PickUp; after, the held count risen, and the chest closed on every way out.
    /// </summary>
    private IEnumerable<ActionHandle?> PickUpFromContainer(QuestStep step)
    {
        var item = step.Item!.Wcid!.Value;
        if (InPack(item).Count > 0 || WornWcid(item))
        {
            Log($"pick-up: {step.Item.Name} ({item}) is held already: the chest is left shut");
            yield break;
        }

        if (InChestRun(step))
        {
            foreach (var h in ChestPickUp(step)) { yield return h; }

            yield break;
        }

        if (step.Target!.Wcid is not { } holder)
        {
            Stop("pick-up:container-unknown", $"the container of {step.Item} has no weenie class ({step.Todo ?? "no todo"})");
            yield break;
        }

        uint chest = 0;
        foreach (var h in Approach(holder, step.Target.Name, g => chest = g)) { yield return h; }

        if (IsCreature(chest))
        {
            foreach (var h in KillAndLoot(step)) { yield return h; } // it came into view only now: the second arm's shape

            yield break;
        }

        var mark = S.State.Chat.Total;
        var open = S.Actions.OpenContainer(chest, ActionSource.Host);
        yield return open;
        Log($"pick-up: open {step.Target.Name} (0x{chest:X8}) at {Distance(chest):0.0} m: {Describe(open)}");
        if (open.Outcome is { Reason: ActionReason.Locked })
        {
            Stop("pick-up:locked", $"{step.Target.Name} (0x{chest:X8}) is locked (its sound 0x94): TODO(m6-quest-chest-key): the station does not guess a key; a use step with the key comes before this pick-up{Said(mark)}");
        }

        if (open.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
        {
            Stop("pick-up:not-opened", $"{step.Target.Name} (0x{chest:X8}) did not open: {Describe(open)}{Said(mark)}");
        }

        foreach (var h in Until(() => S.State.Containers.ViewedGuid == chest, AfterSeconds)) { yield return h; }

        if (S.State.Containers.ViewedGuid != chest)
        {
            Stop("pick-up:not-open", $"{step.Target.Name} (0x{chest:X8}) is not the open container {AfterSeconds:0} s after the open (open: 0x{S.State.Containers.ViewedGuid:X8}){Said(mark)}");
        }

        var empty = S.State.Containers.Viewed!.Entries.Count == 0;
        var wanted = empty ? 0 : InContainer(item, chest);
        Log($"pick-up: {step.Target.Name} holds {S.State.Containers.Viewed!.Entries.Count} entries ({Contents(chest)}); {step.Item.Name} ({item}): {(wanted == 0 ? "none" : $"0x{wanted:X8}")}");
        var heldBefore = CountHeld(item);
        ActionHandle? take = null;
        var left = false;
        if (wanted != 0)
        {
            foreach (var h in CarryGate(step, wanted, l => left = l)) { yield return h; }
        }

        if (wanted != 0 && !left)
        {
            take = S.Actions.PickUp(wanted, 0, 0, ActionSource.Host);
            yield return take;
            Log($"pick-up: {step.Item.Name} (0x{wanted:X8}) from {step.Target.Name}: {Describe(take)}");
            foreach (var h in Until(() => CountHeld(item) > heldBefore, AfterSeconds)) { yield return h; }

            if (CountHeld(item) <= heldBefore)
            {
                var again = false;
                foreach (var h in FreeRoomForPickUp(step.Item.Name, wanted, mark, take, d => again = d)) { yield return h; }

                if (again && S.State.Containers.ViewedGuid == chest)
                {
                    Recoveries++;
                    Log($"recovery=pick-up-again: {step.Item.Name} is refused for room; room is made, one more PickUp from {step.Target.Name}");
                    take = S.Actions.PickUp(wanted, 0, 0, ActionSource.Host);
                    yield return take;
                    Log($"pick-up: {step.Item.Name} (0x{wanted:X8}) from {step.Target.Name}: {Describe(take)}");
                    foreach (var h in Until(() => CountHeld(item) > heldBefore, AfterSeconds)) { yield return h; }
                }
            }
        }

        var held = CountHeld(item);
        var close = S.Actions.CloseContainer(chest, ActionSource.Host);
        yield return close;
        foreach (var h in Until(() => S.State.Containers.ViewedGuid != chest, AfterSeconds)) { yield return h; }

        Log($"pick-up: close {step.Target.Name} (0x{chest:X8}): {Describe(close)}; open now: {Yes(S.State.Containers.ViewedGuid == chest)}");
        Verify(S.State.Containers.ViewedGuid != chest, $"pick-up: {step.Target.Name} is still open after the close ({Describe(close)})", chest, mark);
        if (empty)
        {
            Stop("pick-up:empty", $"{step.Target.Name} (0x{chest:X8}) holds nothing{Said(mark)}");
        }

        if (wanted == 0)
        {
            Stop("pick-up:not-in-container", $"{step.Target.Name} (0x{chest:X8}) holds no {step.Item}");
        }

        if (left)
        {
            Say(Autopilot.AutopilotPlain.LeavesInChest(step.Item.Name, step.Target.Name));
            yield break;
        }

        if (held <= heldBefore)
        {
            PickUpRefusedCheck(step, mark);
            Stop("pick-up:not-taken", $"{step.Item.Name} is not in the pack after the PickUp (held {heldBefore} -> {held}; {Describe(take!)}){Said(mark)}");
        }

        Log($"pick-up: {step.Item.Name} arrived: held {heldBefore} -> {held}");
    }

    /// <summary>
    /// M6 8 B2a (D118): an item's own 20-hour pick-up quest said no: the server's line "You have solved this quest too recently!" (or "too many times!", <see cref="FightScenario.QuestSolvedTooText"/>; ACE @95ef426d <c>Player_Inventory.cs:1249-1262</c>, <c>QuestManager.cs:558-578</c>) is the named stop <c>pick-up:too-recent</c>; a second try would only be refused again.
    /// </summary>
    /// <inheritdoc />
    protected override void PickUpRefusedCheck(QuestStep step, long mark)
    {
        if (QuestReads.Replied(S.State.Chat, mark, FightScenario.QuestSolvedTooText))
        {
            Stop("pick-up:too-recent", $"the server refused {step.Item!.Name} on its pick-up quest's timer (min_Delta of the item's quest row){Said(mark)}");
        }
    }

    private bool _waitsForSkill; // the wear step left the made thing in the pack

    /// <summary>
    /// A wear, check, act, check (<see cref="QuestStepLeg.Wear"/>). An order's compiled step (<see cref="Quest.Compiled"/>) wears the copy named at the take (<see cref="QuestStep.ItemGuid"/>; one no longer held stops
    /// <c>wear:not-held</c>), or with no pin the first held unworn copy of its weenie (none held stops <c>wear:not-held</c>: the take left it to this step, for an earlier item of the order was to bring it). It reads the one guard
    /// before anything is sent (<see cref="GuardOrderWear"/>) and names every piece it took off (<see cref="CompiledWearGuard.TookOff"/>). A file quest's wear is unchanged: the first held copy, its take-offs unguarded (the file's
    /// pieces are the quest's own). What the quest makes for a hand that has not the skill yet stays in the pack, and the step is done (<see cref="RoleHands.ShortOf"/>).
    /// </summary>
    private IEnumerable<ActionHandle?> WearStep(QuestStep step)
    {
        var item = step.Item!.Wcid!.Value;
        var copyGuid = NamedOf(step);
        if (copyGuid != 0 && !InPack(item).Contains(copyGuid))
        {
            Stop("wear:not-held", $"the named copy 0x{copyGuid:X8} of {step.Item} is not held (the order's take named it)");
        }

        if (_quest.Compiled && copyGuid == 0 && !WornWcid(item) && InPack(item).Count == 0)
        {
            Stop("wear:not-held", $"no copy of {step.Item} is held at the step (the order's take left it to this step: an earlier item of the order was to bring one)");
        }

        if (_quest.Ladder?.Wield is { } asks && asks.Wcid == item && !WornWcid(item) && RoleHands.ShortOf(S.State, asks) is { } held)
        {
            // the made thing waits for the skill, so the quest is done: his hands take it later, and no sale has a quest's done item (ResupplyRun.QuestItemWcids)
            var skill = MageTemplate.SkillName(asks.Skill);
            Say(Autopilot.AutopilotPlain.KeepsUntilSkill(step.Item.Name, skill, (int)asks.Base, held));
            Log(string.Create(CultureInfo.InvariantCulture, $"wear: {step.Item} waits in the pack: base {skill} {held} is under the {asks.Base} it asks to be wielded"));
            (_waitsForSkill, _read) = (true, string.Create(CultureInfo.InvariantCulture, $"worn=waits base={held}/{asks.Base}"));
            yield break;
        }

        var guard = _quest.Compiled ? GuardOrderWear(step, copyGuid) : null;
        foreach (var h in Wear(step.Item, copyGuid, ActSource, step.PersonWear)) { yield return h; }

        foreach (var off in (guard?.Notes ?? []).Where(n => !WornGuid(n.Guid)))
        {
            OrderWarn(string.Create(CultureInfo.InvariantCulture, $"{CompiledWearGuard.TookOff}: {off.Line}, for {step.Item.Name} 0x{guard!.Guid:X8}")); // owner ruling 5: every piece an order's wear took off is named with its cantrips
        }

        if (!(copyGuid != 0 ? WornGuid(copyGuid) : WornWcid(item)))
        {
            Stop("wear:not-worn", $"{step.Item}{(copyGuid != 0 ? $" (the named copy 0x{copyGuid:X8})" : string.Empty)} is not worn after the wear");
        }

        _read = copyGuid != 0 ? string.Create(CultureInfo.InvariantCulture, $"worn=yes guid=0x{copyGuid:X8}") : "worn=yes";
    }

    /// <summary>M7 S5 (item B4): the held copy a compiled step acts on (<see cref="QuestStep.ItemGuid"/>), or 0: a file quest's step, or a compiled one that pins none, acts on the first held copy of its weenie class.</summary>
    /// <param name="step">The step.</param>
    private uint NamedOf(QuestStep step) => _quest.Compiled ? step.ItemGuid ?? 0 : 0;

    /// <summary>
    /// Who sends a step's wear, give and use: an order's compiled step is the automation's, so the kill switch, the loopback gate and dry run stop it as they stop every other automated act (<c>ActionApi.Accept</c>); a file
    /// quest's step keeps the host's.
    /// </summary>
    private ActionSource ActSource => _quest.Compiled ? ActionSource.Automation : ActionSource.Host;

    /// <summary>
    /// An order's compiled wear reads the one guard before anything is sent (<see cref="CompiledWearGuard.Judge"/>, the equip order's check before re-read here at the step), on the copy the wear sends: fewer main-pack slots than
    /// take-offs stops <c>wear:pack-full</c> (a fact), and a pinned take-off stops <c>wear:slot-pinned</c> for a model's order (a person's own wear takes it off, warned: <see cref="QuestStep.PersonWear"/>). A take-off the great-cantrip rule would keep on is a risk the order runs past (owner ruling 5): it comes off, named in the line and by the step's warnings after the wear. Worn
    /// already, or not a piece to wear, is left to the wear itself (it names it): null. The judge's ground is the journey's (<see cref="JourneyContext.Dungeon"/>), its spells the journey's.
    /// </summary>
    /// <param name="step">The wear step.</param>
    /// <param name="copyGuid">The named copy, or 0.</param>
    private CompiledWearGuard.Verdict? GuardOrderWear(QuestStep step, uint copyGuid)
    {
        var item = step.Item!.Wcid!.Value;
        if (copyGuid != 0 ? WornGuid(copyGuid) : WornWcid(item))
        {
            return null;
        }

        var guid = copyGuid != 0 ? copyGuid : InPack(item).FirstOrDefault(); // the copy Wear sends: the first held copy, none of them worn here
        var wield = CompiledWearGuard.WieldOf(S.State, guid, string.Create(CultureInfo.InvariantCulture, $"'{(S.State.Objects.TryGet(guid, out var copy) ? copy.Name : step.Item.Name)}' 0x{guid:X8}"));
        if (wield.Refusal is { } cant)
        {
            Stop("wear:" + cant, wield.Detail!); // a wield ACE refuses: a fact, before any piece comes off
        }

        if (copyGuid == 0 && wield.Warning is { } unread)
        {
            OrderWarn(unread); // the take read a named copy's requirements; a copy no item named (an earlier item brought it) is first read here
        }

        var guard = CompiledWearGuard.Judge(S.State, Context.Dungeon, Context.Spells, guid, OwnPieces, step.PersonWear); // OwnPieces: none on the quest station, so the plan is the take-offs the wear sends
        foreach (var pin in guard.PinWarnings)
        {
            OrderWarn(pin); // a person's own wear takes a pinned piece off: named, and the pin stays
        }

        foreach (var d in guard.Unappraised)
        {
            Warn(Stage, string.Create(CultureInfo.InvariantCulture, $"wear: {CompiledWearGuard.UnappraisedTodo}: the take-off 0x{d:X8} has no appraisal held, so its cantrips are not read (the wear judge's rule: it casts none); it comes off for {step.Item.Name} 0x{guid:X8}"), d);
        }

        if (guard.Refusal is { } refusal)
        {
            Stop("wear:" + refusal, guard.Why);
        }

        if (guard.TakeOff.Count > 0)
        {
            Log("wear: check before: " + guard.Why);
        }

        return guard;
    }

    /// <summary>
    /// A buy, check, act, check: the vendor met, the shop opened, then the vendor counter's buy (M6 16 E5b: <see cref="VendorCounter.Buy"/>: <see cref="CheckedBuy.Judge"/> before, a trade note she holds changed at this
    /// counter when the coin is short and the shop takes notes (M6 16 E5a2: a side pack's too), one Buy), after the count risen by the step's count and the coin down; a refusal is by name, never retried.
    /// </summary>
    /// <summary>
    /// The file's burden gate (<see cref="Quest.Carry"/>) on a piece in an open container: check (her burden and capacity, <see cref="Fighter.LootContext"/>; the piece's burden from the object, else from one appraisal), then <paramref name="left"/> true
    /// when it does not fit and is not one the file always takes. A burden that is not read leaves the piece by name: the gate does not guess. No carry, or a piece always taken: never left.
    /// </summary>
    private IEnumerable<ActionHandle?> CarryGate(QuestStep step, uint piece, Action<bool> left)
    {
        var wcid = step.Item!.Wcid!.Value;
        if (_quest.Carry is not { } carry || carry.TakesAlways(wcid))
        {
            left(false);
            yield break;
        }

        int? own = S.State.Objects.TryGet(piece, out var o) && o.Weenie.Burden is { } b ? b : null;
        if (own is null)
        {
            var ask = S.Actions.Identify(piece, ActionSource.Host);
            yield return ask;
            foreach (var h in Until(() => S.TryGetAppraisal(piece, out var seen) && seen.Burden is not null, AfterSeconds)) { yield return h; }

            own = S.TryGetAppraisal(piece, out var appraisal) ? appraisal.Burden : null;
        }

        var load = Fighter.LootContext.Of(S.State);
        if (own is null)
        {
            Log($"pick-up: {step.Item.Name} ({wcid}) left in {step.Target!.Name}: its burden is not read from the object or its appraisal; the burden gate does not guess");
            left(true);
            yield break;
        }

        var fits = carry.Fits(load.Burden, load.Capacity, own.Value);
        Log(string.Create(CultureInfo.InvariantCulture, $"pick-up: {step.Item.Name} ({wcid}): burden {load.Burden} + {own} + the reserve {carry.ReserveBurden} against {carry.LinePercent}% of the capacity {load.Capacity}: {(fits ? "fits" : "left in " + step.Target!.Name)}"));
        left(!fits);
    }

    /// <summary>A buy whose count she already holds (a Trade Note kept from an earlier run): not bought.</summary>
    private IEnumerable<ActionHandle?> HeldNotBought(QuestStep step)
    {
        Log(string.Create(CultureInfo.InvariantCulture, $"buy: {step.Item!.Name} ({step.Item.Wcid}): {ReadyCount(step.Item.Wcid!.Value)} held of the {step.Count} the step buys: not bought"));
        _read = "bought=0 held=yes";
        yield break;
    }

    private IEnumerable<ActionHandle?> BuyStep(QuestStep step, uint currency = 0)
    {
        var vendorWcid = step.Target!.Wcid!.Value;
        var item = step.Item!.Wcid!.Value;
        var count = step.Count!.Value;
        if (!_quest.Compiled && Lockpicks.Of(item) is not null)
        {
            count -= ReadyCount(item);
        }

        uint vendor = 0;
        foreach (var h in Until(() => NearestOfWcid(vendorWcid) != 0, NpcSeconds)) { yield return h; }

        var guid = NearestOfWcid(vendorWcid);
        if (S.State.Objects.TryGet(guid, out var seller) && seller.Position is { } at)
        {
            var shop = new GroundVendor(step.Target.Name, vendorWcid, guid, at.CellId, at.Origin, at.CellId, null, 0, []);
            foreach (var h in MeetShop(shop, g => vendor = g)) { yield return h; }
        }

        if (vendor == 0)
        {
            Stop("buy:vendor", $"{step.Target.Name} could not be seen in reach");
            yield break;
        }

        var open = new VendorOpenResult();
        foreach (var h in VendorCounter.Open(S, vendor, open, Until, AfterSeconds)) { yield return h; }

        var before = CountHeld(item);
        var counter = new VendorBuyResult();
        var host = new VendorCounterHost("buy", Log, Until, () => PackView.MainPackFree(S.State)) { CheckBefore = judge => Log($"buy: check before: {step.Target.Name} (0x{vendor:X8}) open {open.Answer}: {judge.Why}") };
        if (currency != 0)
        {
            foreach (var h in VendorCounter.BuyWithToken(S, new VendorBuyRequest(vendor, item, count), counter, host, currency)) yield return h;
            if (!counter.Ok) Stop("buy:token", counter.Why);
            _read = $"bought={counter.Bought} paid={currency}";
            yield break;
        }

        var reserve = _quest.Compiled ? ReserveDip(step, vendor, item, count) : null; // a file quest's buy reads no reserve
        foreach (var h in VendorCounter.Buy(S, new VendorBuyRequest(vendor, item, count) { VendorName = step.Target.Name, WareName = step.Item.Name, ArrivalSeconds = AfterSeconds }, counter, host)) { yield return h; }

        if (counter.Refusal == VendorCounter.Refused)
        {
            Stop("buy:refused", $"{step.Target.Name} refused {count} {step.Item.Name}: {counter.Outcome}; never retried");
        }
        else if (counter.Refusal is { } refused && refused != VendorCounter.AfterCheck)
        {
            Stop("buy:" + refused, counter.Why);
        }

        if (reserve is not null)
        {
            OrderWarn(reserve); // owner ruling 5: an order's buy that dips into the trip's reserve is paid, and named
        }

        var coins = counter.CoinBefore; // the coin at the send, after any note was changed
        var after = CountHeld(item);
        var paid = coins - Coins();
        if (after < before + count || paid <= 0)
        {
            Stop("buy:after-check", string.Create(CultureInfo.InvariantCulture, $"after the buy the pack holds {after} {step.Item.Name} (was {before}, want +{count}) and the coin is {Coins()} (was {coins})"));
        }

        if (counter.NotesChanged > 0)
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"buy: paid from the purse: {counter.NotesChanged} trade note(s) changed to coin at {step.Target.Name} before the buy (the coin was short of {counter.Cost})"));
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"buy: check after: {after} {step.Item.Name} (+{after - before}), paid {paid}"));
        _read = string.Create(CultureInfo.InvariantCulture, $"bought={after - before} paid={paid}");
    }

    /// <summary>
    /// The warning of an order's compiled buy that spends into the coin its step keeps (<see cref="QuestStep.KeepCoin"/>, the trip's reserve read at the take: decision E9), or null. The counter's own judge with the keep
    /// (<see cref="CheckedBuy.Judge"/> over the counter's purse read, <see cref="PurseNotes.Read"/>) names <see cref="CheckedBuy.PurseReserve"/>; under the owner's ruling 5 that is a risk, not a refusal, so the counter is asked with no
    /// keep and the dip is warned once the buy is sent. A purse that cannot pay at all stays the counter's <c>purse-short</c>.
    /// </summary>
    private string? ReserveDip(QuestStep step, uint vendor, uint item, int count)
    {
        if (step.KeepCoin <= 0)
        {
            return null;
        }

        var purse = PurseNotes.Read(S.State);
        var judged = CheckedBuy.Judge(S.State.Vendor, vendor, item, count, purse.Coin, PackView.ReceiveRoom(S.State), purse.NotesWorth, keep: step.KeepCoin);
        Log(string.Create(CultureInfo.InvariantCulture, $"buy: the order's errand keeps {step.KeepCoin} coin (the trip's reserve, read at the take): {(judged.Refusal == CheckedBuy.PurseReserve ? "this buy dips into it: it is paid and warned (owner ruling 5)" : "the judge with the reserve says " + (judged.Refusal ?? "it fits"))}"));
        return judged.Refusal == CheckedBuy.PurseReserve
            ? string.Create(CultureInfo.InvariantCulture, $"{CheckedBuy.PurseReserve}: the coin before {purse.Coin}{(purse.NotesWorth > 0 ? $" and the trade notes held ({purse.NotesWorth})" : string.Empty)}, the cost {judged.Cost} ({count} {step.Item!.Name}), the reserve {step.KeepCoin}: {judged.Why}")
            : null;
    }

    private IEnumerable<ActionHandle?> RecallStep(QuestStep step)
    {
        var spell = step.Spell!.Value;
        var place = step.Place!;
        if (!step.GoesByCommand(S.State.Policy.Role) && !S.State.Self.Spellbook.Knows(spell))
        {
            Stop("recall:not-known", $"the spellbook lacks the spell {spell} ({step.What})");
        }

        var leg = new QuestRecallLeg(Context, spell, place.Cell >> 16, step.What);
        foreach (var h in SubRunOf(leg)) { yield return h; }

        var at = S.State.Self.Position?.CellId ?? 0;
        if (leg.Failure is not null || at >> 16 != place.Cell >> 16)
        {
            Stop("recall:not-arrived", string.Create(CultureInfo.InvariantCulture, $"the recall {spell} to {place}: {leg.Failure ?? "the body is in cell 0x" + at.ToString("X8", CultureInfo.InvariantCulture)}"));
        }

        _read = string.Create(CultureInfo.InvariantCulture, $"arrived=0x{at:X8}");
    }

    /// <summary>
    /// A confirm (the confirm half of <c>m5-6-headless-confirm-reply</c>): check (the step's question open, waited <see cref="QuestStepLeg.AfterSeconds"/>), act (<see cref="QuestConfirmRule.Decide"/> over the open questions, each answer sent with
    /// <see cref="IActionApi.RespondToConfirmation"/>, one <c>confirm:</c> line each), check (the step's question closed).
    /// </summary>
    private IEnumerable<ActionHandle?> ConfirmStep(QuestStep step)
    {
        bool Asked() => S.State.PendingConfirmations.Any(q => q.Text.Contains(step.Expect.Reply!, StringComparison.Ordinal));
        foreach (var h in Until(Asked, AfterSeconds)) { yield return h; }

        if (!Asked())
        {
            Stop("confirm:no-question", $"no open question holds \"{step.Expect.Reply}\" {AfterSeconds:0} s into the step ({S.State.PendingConfirmations.Count} open)");
        }

        var answered = "none";
        foreach (var d in QuestConfirmRule.Decide([.. S.State.PendingConfirmations], step))
        {
            Log(d.Line);
            if (!d.Answers)
            {
                continue;
            }

            var reply = S.Actions.RespondToConfirmation(d.Question.Type, d.Question.Context, d.Accepted, ActionSource.Automation);
            yield return reply;
            Log($"confirm: answered type {d.Question.Type} {(d.Accepted ? "yes" : "no")}: {Describe(reply)}");
            if (d.Question.Text.Contains(step.Expect.Reply!, StringComparison.Ordinal))
            {
                answered = d.Accepted ? "yes" : "no";
            }
        }

        foreach (var h in Until(() => !Asked(), AfterSeconds)) { yield return h; }

        if (Asked() || answered == "none")
        {
            Stop("confirm:still-open", $"the question \"{step.Expect.Reply}\" is still open after the answer (answered {answered})");
        }

        _read = "answered=" + answered;
    }

    /// <summary>
    /// A kill (the kill task's shape, D54): check before (the talk before it armed the task, the body on the step's ground, else the rung change out), act (the ground fight as a sub-run, <c>until=chat:</c> the counter's complete text), check
    /// after (the counter lines since the step's mark, <see cref="QuestReads.KillCounters"/>: the last n and the complete line); a fight that ends without it is <c>kill:not-complete:&lt;n&gt;/&lt;count&gt;</c>.
    /// </summary>
    private IEnumerable<ActionHandle?> KillStep(QuestStep step, long mark)
    {
        var count = step.Count!.Value;
        Require(Verify(_lastTalk >= 0, $"kill: {step.Target} has no talk run before it (the arm)"), "kill: unarmed");
        Require(Verify(step.Ground is not null, $"kill: {step.Target} has no ground to hunt: {step.Todo}"), "kill:no-ground");
        Log($"kill: {count} {step.Target!.Name} on {step.Ground}; the task armed by the talk at step {_lastTalk}");
        var known = GroundCatalog.TryGet(step.Ground!);
        var unusable = Autopilot.RungOwner.UnusableGround(step.Ground!);
        Require(Verify(unusable is null, $"kill: {step.Ground} may not be hunted by this run: {unusable}"), "kill:ground-unknown");
        var ground = known!;
        foreach (var h in ToGround(ground, "kill", beforeFight: true)) { yield return h; }

        var spec = QuestStation.FightSpec($"quest-{_quest.Key}-kill-{step.Index}", ground.Key, null, QuestStation.UntilChat(step.Expect.Reply ?? QuestReads.TaskComplete));
        List<QuestKillCounter> Counters() => [.. QuestReads.KillCounters(S.State.Chat, mark).Where(c => step.CountedNames.Any(n => c.Plural.StartsWith(n, StringComparison.Ordinal)))];
        foreach (var h in Fight(spec, ground, () => Counters().Any(c => c.Complete))) { yield return h; }

        var lost = S.State.Chat.Total - mark > S.State.Chat.Count;
        var counters = Counters();
        var last = counters.Count == 0 ? null : counters[^1];
        var server = last ?? QuestReads.KillCounters(S.State.Chat, 0).LastOrDefault(c => step.CountedNames.Any(n => c.Plural.StartsWith(n, StringComparison.Ordinal))); // the server's own count: a round begun before this step keeps its kills
        var killed = server is { } read ? read.Killed.ToString(CultureInfo.InvariantCulture) : "?";
        var complete = counters.Any(c => c.Complete) || (step.Expect.Reply is { } text && Replied(step.Expect, mark) && text == QuestReads.TaskComplete);
        if (UntilMet != complete)
        {
            Warn(Stage, $"kill: the fight's until={(UntilMet ? "met" : "not-met")} and the counter lines' complete={Yes(complete)} disagree (the counter lines decide)");
        }
        Log(string.Create(CultureInfo.InvariantCulture, $"kill: counter lines {counters.Count}{(lost ? " (older lines past the chat's keep)" : string.Empty)}; the last: {(last is null ? "none" : $"\"{last.Text}\" (n={last.Killed}, complete={Yes(last.Complete)})")}; the server's count {killed}/{count}{(last is null && server is not null ? " (read before this step)" : string.Empty)}; complete={Yes(complete)}"));
        foreach (var h in PeaceMode()) { yield return h; }

        if (!complete && CutBetweenKills)
        {
            Stop(string.Create(CultureInfo.InvariantCulture, $"kill:{QuestStation.HuntCutWord}:{killed}/{count}"), $"a stop request cut the fight between kills with {killed} of {count} killed: the server's counter keeps them");
        }

        if (!complete && NoCastable is { } nothing)
        {
            Stop("kill:" + FightScenario.NoCastableName, $"{killed} of {count} killed: {nothing}"); // M6 7 K: the kit's or the trip's, by name
        }

        if (!complete)
        {
            Stop(string.Create(CultureInfo.InvariantCulture, $"kill:not-complete:{killed}/{count}"), $"the fight ended without \"{step.Expect.Reply}\" ({counters.Count} counter lines)");
        }

        if (last is { } l && l.Killed < count)
        {
            Warn(Stage, $"kill: the complete line counts {l.Killed}, the file says {count}", 0, -1);
        }

        _read = string.Create(CultureInfo.InvariantCulture, $"counter={last?.Killed ?? count}/{count} complete=yes lines={counters.Count} until={(UntilMet ? "met" : "not-met")}");
    }

    /// <summary>
    /// A hunt-until (D58): check before (the count already held: done at once, logged; the autopilot's errand runs the same file), act (the ground fight as a sub-run, <c>want=</c> the item, <c>until=item:</c> the count), check after (the
    /// count held reached, and it arrived: it rose over the step).
    /// </summary>
    private IEnumerable<ActionHandle?> HuntStep(QuestStep step)
    {
        var item = step.Item!.Wcid!.Value;
        var count = step.Count!.Value;
        var chain = QuestCombineChain.Of(_quest, item); // M6 14 combine: the item's no-roll chain from the file's combine steps; its count is the item's equivalents
        int Held() => (int)QuestCombineChain.Units(chain, CountHeld);
        string Along() => chain.Count < 2 ? string.Empty : " (" + QuestCombineChain.Describe(chain, CountHeld) + ": the no-roll combine chain counted in " + step.Item!.Name + " equivalents)";
        var held = Held();
        if (held >= count)
        {
            Log($"hunt-until: {held} of {count} {step.Item.Name} ({item}) held already{Along()}: done at once, no hunt");
            _read = string.Create(CultureInfo.InvariantCulture, $"held={held}/{count} hunted=no");
            yield break;
        }

        var known = GroundCatalog.TryGet(step.Ground!);
        var unusable = Autopilot.RungOwner.UnusableGround(step.Ground!);
        Require(Verify(unusable is null, $"hunt-until: {step.Ground} may not be hunted by this run: {unusable}"), "hunt-until:ground-unknown");
        var ground = known!;
        Log($"hunt-until: {held} of {count} {step.Item.Name} ({item}) held{Along()}; hunting {ground.Key}{(step.Target is null ? string.Empty : " (the carrier " + step.Target + ")")}; {(S.State.Policy.Role.Attack == RoleAttack.Swing ? Fighter.SwingHunt.Line(S, ground, step, count - held) : QuestStation.HuntGrind(step, count - held))}");
        var unhurt = Fighter.SwingHunt.Unhurt(S, step);
        Require(Verify(unhurt is null, $"hunt-until: no weapon he holds hurts the {unhurt} that carries it"), "hunt-until:no-weapon-hurts");
        foreach (var h in ToGround(ground, "hunt-until", beforeFight: true)) { yield return h; }

        var carriers = step.Carriers?.Select(c => new WantCarrier(c.Wcid, item, c.Shade, step.Item.Name)).ToList(); // M6 14 want loot: their corpses are walked to whatever the distance
        var spec = QuestStation.FightSpec($"quest-{_quest.Key}-hunt-{step.Index}", ground.Key, [item], QuestStation.UntilItem(item, count), carriers, chain);
        foreach (var h in Fight(spec, ground, () => Held() >= count)) { yield return h; }

        var after = Held();
        if (chain.Count > 1)
        {
            Log($"hunt-until: {after} of {count} {step.Item.Name} ({item}) held after the fight{Along()}");
        }

        foreach (var h in PeaceMode()) { yield return h; }

        if (CutBetweenKills && after < count)
        {
            Stop(string.Create(CultureInfo.InvariantCulture, $"hunt-until:{QuestStation.HuntCutWord}:{after}/{count}"), $"a stop request cut the fight between kills with {after} of {count} {step.Item.Name} held (was {held}): they stay in her packs");
        }

        if (UntilRefused && after < count)
        {
            Stop(string.Create(CultureInfo.InvariantCulture, $"hunt-until:refused:{item}"), $"the server refused {step.Item.Name} ({item}) at the pick-up (the fight ended with until=refused); nothing is recorded: the quest is not due");
        }

        if ((after < count || after <= held) && NoCastable is { } nothing)
        {
            Stop("hunt-until:" + FightScenario.NoCastableName, $"{after} of {count} held: {nothing}"); // M6 7 K
        }

        if (after < count || after <= held)
        {
            Stop(string.Create(CultureInfo.InvariantCulture, $"hunt-until:short:{after}/{count}"), $"the fight ended with {after} {step.Item.Name} held (was {held})");
        }

        if (!UntilMet)
        {
            Warn(Stage, $"hunt-until: {after} of {count} held, but the fight's verdict did not say until=met");
        }

        _read = string.Create(CultureInfo.InvariantCulture, $"held={after}/{count} hunted=yes arrived={after - held} until={(UntilMet ? "met" : "not-met")}");
    }

    // ---------------------------------------------------------------------------------------------- the recipes

    /// <summary>
    /// A <c>combine</c> or an <c>apply</c> (M6 item 8), one runner over one reader (<see cref="RecipeOutcomes"/>): the file's count of uses, each check, act, check (<see cref="RecipeUse"/>). Two of the same weenie class are two different objects, so a step of one weenie class needs twice its count before the first use (ACE refuses an item on itself; nothing is spent on
    /// a chain that cannot finish). A failed roll stops and says what was lost, never a silent continue.
    /// </summary>
    private IEnumerable<ActionHandle?> RecipeStep(QuestStep step)
    {
        var word = QuestStepKinds.Word(step.Kind);
        if (step.Item!.Wcid is not { } sourceWcid || step.Target!.Wcid is not { } targetWcid || step.Expect.Item!.Wcid is not { } resultWcid)
        {
            Stop($"{word}:unresolved", $"the step's weenie classes are not established ({step.Todo ?? "no todo"})");
            yield break;
        }

        var times = step.Count ?? 1;
        if (QuestCombineChain.IsNoRollLink(step) && NoRollUsesLeft(step, sourceWcid, resultWcid, times) is var left && left < times)
        {
            // M6 14 combine: the hunt combined as it went; the state this step reaches is partly or wholly held already (its result counted with everything above it on the chain, in the result's units)
            if (left <= 0)
            {
                _read = string.Create(CultureInfo.InvariantCulture, $"outcome=done-already uses=0/{times}");
                yield break;
            }

            times = left;
        }

        var tally = new RecipeTally(times);
        var expect = new RecipeExpectation(resultWcid, step.Expect.Reply!, step.FailItem?.Wcid, step.FailReply);
        var objects = HeldItems().Count(i => i.Wcid == sourceWcid);
        if (sourceWcid == targetWcid && objects < times * 2)
        {
            Stop($"{word}:short", string.Create(CultureInfo.InvariantCulture, $"{times} use(s) of {step.Item.Name} ({sourceWcid}) on itself need {times * 2} different objects; {objects} held"));
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"{word}: {step.What}: {times} use(s) of {step.Item} on {step.Target}; result {step.Expect.Item}; fail result {(object?)step.FailItem ?? "none"}"));
        if (step.RecipeSkill is not null)
        {
            foreach (var h in RecipeSkillReady(step, word)) { yield return h; } // M6 14 (D136): the roll's skill trained and raised before the first use
        }

        for (var n = 1; n <= times; n++)
        {
            foreach (var h in DefendIfAttacked()) { yield return h; } // M5 D88: an attacker is fought before the next use

            foreach (var h in RecipeUse(step, word, sourceWcid, targetWcid, expect, n, tally)) { yield return h; }
        }

        _read = tally.Read(RecipeOutcomes.Success);
    }

    /// <summary>
    /// M6 14 combine: the uses a no-roll link step still needs: its count less what is held of its result and everything above it on the quest's chain from the result, in the result's units (<see cref="QuestCombineChain.Units"/>). The hunt combined
    /// as it went, so a step whose result is held at its count passes as done, logged; one partly done runs the uses left. 0 or less: done.
    /// </summary>
    private int NoRollUsesLeft(QuestStep step, uint sourceWcid, uint resultWcid, int times)
    {
        var up = QuestCombineChain.Of(_quest, resultWcid);
        var units = QuestCombineChain.Units(up, CountHeld);
        var left = QuestCombineChain.LinkUsesLeft(_quest, step, CountHeld);
        var word = QuestStepKinds.Word(step.Kind);
        if (left < times)
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"{word}: {step.What}: check before: {QuestCombineChain.Describe(up, CountHeld)} is {units} {step.Expect.Item!.Name} or their worth, of the {times} the step makes; {(left == 0 ? "done already (the hunt combined as it went): no use" : $"{left} use(s) left of {CountHeld(sourceWcid)} {step.Item!.Name} held")}"));
        }

        return left;
    }

    /// <summary>
    /// One use, check, act, check, each one line. Before: peace mode (<c>allow_combat_mode_crafting</c> is false here: @95ef426d <c>Managers/RecipeManager.cs:51-57</c>), not busy, both items held and two objects where the classes match. Act: one <see cref="IActionApi.UseRecipe"/>. After: the reader's verdict and the counts.
    /// <para>The crafting chance dialog (<c>RecipeManager.cs:94</c>, <c>:322-352</c>): a recipe with a difficulty asks first when the character has the option on. The option is off on a new character (<c>CharacterOptions1.Default</c> lacks <c>UseCraftSuccessDialog</c> 0x80000000, @95ef426d <c>ACE.Entity/Enum/CharacterOptions1.cs:45-47</c>, set by
    /// <c>Factories/PlayerFactory.cs:656</c>) and the automation never sets it, but the options panel can, and the character keeps it, so the question is answered Yes by <see cref="IActionApi.RespondToConfirmation"/> and its percent logged. ACE's UseDone 0 then comes before the recipe (:351) and none after it (:137-143), so the read waits on the items.</para>
    /// </summary>
    private IEnumerable<ActionHandle?> RecipeUse(QuestStep step, string word, uint sourceWcid, uint targetWcid, RecipeExpectation expect, int n, RecipeTally tally)
    {
        foreach (var h in PeaceMode()) { yield return h; }

        var mode = S.State.Self.Qualities.CombatMode;
        if (mode != CombatModes.NonCombat)
        {
            _read = tally.Read(RecipeOutcomes.CombatMode);
            Stop($"{word}:{RecipeOutcomes.CombatMode}", $"the combat mode is {mode} after asking for peace; ACE refuses a craft out of peace mode");
        }

        foreach (var h in Until(() => S.Actions.BusyReason is null, AfterSeconds)) { yield return h; }

        if (S.Actions.BusyReason is { } busy)
        {
            _read = tally.Read(RecipeOutcomes.Busy);
            Stop($"{word}:{RecipeOutcomes.Busy}", $"still busy {AfterSeconds:0} s before use {n}: {busy}");
        }

        var before = HeldItems();
        var source = before.FirstOrDefault(i => i.Wcid == sourceWcid);
        var target = before.FirstOrDefault(i => i.Wcid == targetWcid && i.Guid != source?.Guid);
        if (source is null || target is null)
        {
            _read = tally.Read("not-held");
            Stop($"{word}:not-held", string.Create(CultureInfo.InvariantCulture, $"use {n}: the pack holds {before.Count(i => i.Wcid == sourceWcid)} {step.Item!.Name} and {before.Count(i => i.Wcid == targetWcid)} {step.Target!.Name}: not two objects to use"));
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"{word}: check before: use {n}/{tally.Times} {source!.Name} 0x{source.Guid:X8} on {target!.Name} 0x{target.Guid:X8}; held source {Held(before, sourceWcid)} target {Held(before, targetWcid)} result {Held(before, expect.ResultWcid)}; peace=yes busy=no"));
        var mark = S.State.Chat.Total;
        var use = S.Actions.UseRecipe(source.Guid, target.Guid, ActionSource.Host);
        yield return use;
        Log($"{word}: act: use {n}/{tally.Times} UseWithTarget 0x{source.Guid:X8} on 0x{target.Guid:X8}: {Describe(use)}");
        uint? Code() => use.Outcome is { Kind: ActionOutcomeKind.Confirmed or ActionOutcomeKind.ServerError } o ? o.Code : null;
        RecipeOutcome Read(bool ended) => RecipeOutcomes.Read(expect, new RecipeEvidence(before, HeldItems(), LinesSince(mark), Code(), ended));
        var question = S.State.PendingConfirmations.FirstOrDefault(q => q.Type == RecipeOutcomes.CraftDialogType);
        if (question is not null)
        {
            var percent = RecipeOutcomes.ChancePercent(question.Text);
            var yes = S.Actions.RespondToConfirmation(question.Type, question.Context, true, ActionSource.Host);
            yield return yes;
            Log(string.Create(CultureInfo.InvariantCulture, $"{word}: the crafting dialog: percent={(percent is { } p ? p.ToString("0.##", CultureInfo.InvariantCulture) : "unread")} text=\"{question.Text}\" decision=yes: {Describe(yes)}"));
            foreach (var h in Until(() => Read(ended: false).Settled, AfterSeconds)) { yield return h; }
        }

        var outcome = Read(ended: true);
        if (outcome.Name == RecipeOutcomes.NoResult)
        {
            var waitFrom = S.Clock.Now;
            foreach (var h in Until(() => Read(ended: true).Name != RecipeOutcomes.NoResult, RecipeOutcomes.ResultWaitSeconds)) { yield return h; }

            outcome = Read(ended: true);
            Log(string.Create(CultureInfo.InvariantCulture, $"{word}: check after: the recipe's line came with no result: waited {(S.Clock.Now - waitFrom) * 1000:0} ms (bound {RecipeOutcomes.ResultWaitSeconds:0.#} s) for the created item: {(outcome.Name == RecipeOutcomes.NoResult ? "it did not arrive" : "it arrived")}"));
        }

        var after = HeldItems();
        tally.Add(outcome);
        _read = tally.Read(outcome.Name);
        Log(string.Create(CultureInfo.InvariantCulture, $"{word}: check after: use {n}/{tally.Times} outcome={outcome.Name} consumed=[{outcome.ConsumedText}] created=[{outcome.CreatedText}] line={Yes(outcome.Line is not null)}; held source {Held(before, sourceWcid)} -> {Held(after, sourceWcid)} target {Held(before, targetWcid)} -> {Held(after, targetWcid)} result {Held(before, expect.ResultWcid)} -> {Held(after, expect.ResultWcid)}; {outcome.Why}{Said(mark)}"));
        if (outcome.Verdict == RecipeVerdict.FailedRoll)
        {
            Stop($"{word}:{RecipeOutcomes.FailedRoll}", $"use {n}/{tally.Times} lost its roll: {outcome.Why}; lost {outcome.ConsumedText}; arrived {outcome.CreatedText}");
        }

        if (outcome.Verdict != RecipeVerdict.Success)
        {
            Stop($"{word}:{outcome.Name}", $"use {n}/{tally.Times}: {outcome.Why}; consumed {outcome.ConsumedText}");
        }
    }

    /// <summary>Every held object the recipe can touch: the main pack, the side packs' contents and what is worn (the side packs themselves are not items here).</summary>
    private List<RecipeHeldItem> HeldItems()
    {
        var inventory = S.State.Self.Inventory;
        var list = new List<RecipeHeldItem>();
        void Add(uint guid)
        {
            if (S.State.Objects.TryGet(guid, out var o))
            {
                list.Add(new RecipeHeldItem(guid, o.Weenie.WeenieClassId, o.Name ?? "?", Math.Max(1, StackOf(guid))));
            }
        }

        foreach (var e in inventory.Pack)
        {
            Add(e.Guid);
        }

        foreach (var pack in inventory.SidePacks)
        {
            foreach (var e in inventory.ItemsIn(pack.Guid))
            {
                Add(e.Guid);
            }
        }

        foreach (var e in inventory.Equipped)
        {
            Add(e.Guid);
        }

        return list;
    }

    private static int Held(List<RecipeHeldItem> items, uint wcid) => items.Where(i => i.Wcid == wcid).Sum(i => i.Stack);

    private List<ChatLine> LinesSince(long mark)
    {
        var chat = S.State.Chat;
        var fresh = (int)Math.Min(chat.Count, chat.Total - mark);
        var lines = new List<ChatLine>(fresh);
        for (var i = chat.Count - fresh; i < chat.Count; i++)
        {
            lines.Add(chat[i]);
        }

        return lines;
    }

    /// <summary>What a recipe step has done over its uses, for its <c>read</c> field.</summary>
    private sealed class RecipeTally(int times)
    {
        public int Times => times;

        private int _uses;
        private int _consumed;
        private int _created;

        public void Add(RecipeOutcome outcome)
        {
            _uses += outcome.Verdict == RecipeVerdict.Success ? 1 : 0;
            _consumed += outcome.Consumed.Sum(c => c.Amount);
            _created += outcome.Created.Sum(c => c.Amount);
        }

        public string Read(string outcome) => string.Create(CultureInfo.InvariantCulture, $"outcome={outcome} uses={_uses}/{times} consumed={_consumed} created={_created}");
    }

    // ---------------------------------------------------------------------------------------------- the sub-runs

    /// <summary>The body on <paramref name="ground"/>: nothing when it stands there; else the rung change out to it (item 4's station, D50) as a sub-run, checked after.</summary>
    private IEnumerable<ActionHandle?> ToGround(HuntingGround ground, string kind, bool beforeFight = false)
    {
        if (ground.InLandblocks(Here().CellId))
        {
            Log($"{kind}: the body stands on {ground.Key} already");
            yield break;
        }

        Log($"walking: purpose=quest ({kind}: the quest {_quest.Key}'s ground {ground.Key} by the rung change out)");
        var run = new RungChangeStation(RungDirection.Out) { BeforeQuestFight = beforeFight }.Start(Context.WithDungeon(ground));
        foreach (var h in SubRunOf(run)) { yield return h; }

        Log($"{kind}: the way to {ground.Key}: {run.VerdictFields()}");
        if (!run.Ok || !ground.InLandblocks(Here().CellId))
        {
            Stop($"{kind}:no-ground", $"the rung change out to {ground.Key} ended at cell 0x{Here().CellId:X8}: {run.VerdictFields()}");
        }
    }

    /// <summary>
    /// The ground fight as a sub-run through the station's seam, its verdict logged; <see cref="UntilMet"/> reads its <c>until=</c> field. While it runs it is shown (<see cref="SubFight"/>). A fight that was
    /// paused (<see cref="PauseFight"/>) goes on after the station it was paused for, unless <paramref name="complete"/> says the step has what it fights for.
    /// </summary>
    private IEnumerable<ActionHandle?> Fight(StationSpec spec, HuntingGround ground, Func<bool> complete)
    {
        if (_subRun is null)
        {
            Stop("fight:no-factory", "TODO(m6-quest-no-fight): the station was made without the fight's sub-run (a host with no factory)");
        }

        Log($"fight: {spec.Name} kind={spec.Kind} {string.Join(" ", spec.Arguments.Select(a => a.Key + "=" + a.Value))}");
        IStationRun run;
        StationSpec? between;
        do
        {
            run = _subRun!(spec, Context.WithDungeon(ground));
            (_subFightRun, _pause) = (run, null);
            CutBetweenKills = false;
            try
            {
                foreach (var h in SubRunOf(run)) { yield return h; }

                var ended = SubFight?.StopReason;
                CutBetweenKills = ended == FightStopReason.HuntCut;
                between = run.Ok && _pause is { } pause && pause.Reason == ended ? pause.Between : null;
            }
            finally
            {
                _subFightRun = null;
            }

            if (between is not null)
            {
                Log($"fight: {spec.Name} stands still for the {between.Name} station: {run.VerdictFields()}");
                var pass = _subRun(between, Context.WithDungeon(ground));
                foreach (var h in SubRunOf(pass)) { yield return h; }

                Log($"fight: the {between.Name} station ended ok={Yes(pass.Ok)}: {pass.VerdictFields()}{(complete() ? "; the step has what it fights for" : "; the fight goes on")}");
            }
        }
        while (between is not null && !complete());

        var fields = run.VerdictFields();
        UntilMet = (" " + fields + " ").Contains(" " + QuestStation.UntilMetField + " ", StringComparison.Ordinal);
        UntilRefused = (" " + fields + " ").Contains(" " + QuestStation.UntilRefusedField + " ", StringComparison.Ordinal);
        NoCastable = run.Failure is { } failure && failure.StartsWith(FightScenario.NoCastableFailure, StringComparison.Ordinal) ? failure : null;
        Log($"fight: {spec.Name} ended ok={Yes(run.Ok)} until_met={Yes(UntilMet)}: {fields}");
    }

    private IStationRun? _subFightRun;
    private (FightStopReason Reason, StationSpec Between)? _pause;

    /// <inheritdoc />
    public void PauseFight(FightStopReason reason, StationSpec between)
    {
        _pause = (reason, between);
        SubFight?.RequestStop(reason);
    }

    /// <inheritdoc />
    /// <remarks>The hunt-until's and the kill's fight while it runs (the factory's den fight wraps a <see cref="FightScenario"/>).</remarks>
    public IStoppableFight? SubFight => _subFightRun is { } run ? (run as IStationInner)?.Scenario as IStoppableFight ?? run as IStoppableFight : null;

    /// <summary>True when the last sub-run fight's verdict said <c>until=met</c>.</summary>
    private bool UntilMet { get; set; }

    /// <summary>True when the last sub-run fight ended on <see cref="FightStopReason.HuntCut"/>: a stop request cut it between kills, and its step ends by the name <c>&lt;kind&gt;:cut:&lt;n&gt;/&lt;m&gt;</c>.</summary>
    private bool CutBetweenKills { get; set; }

    /// <summary>True when the last sub-run fight's verdict said <c>until=refused</c> (the server refused the item: M6 5 F1, review 5-R4).</summary>
    private bool UntilRefused { get; set; }

    /// <summary>M6 7 K: the last sub-run fight's failure when it ended with no war spell it could cast (<see cref="FightScenario.NoCastableFailure"/>), else null: the step ends by that name.</summary>
    private string? NoCastable { get; set; }

    /// <inheritdoc />
    /// <remarks>A fight under way ends with its quest for a role that swings: the server swings on until it is asked to stop (<see cref="Skirmish.Drop"/>).</remarks>
    protected override void Dispose(bool disposing)
    {
        if (_subFightRun is IDisposable fight && S.State.Policy.Role.Attack == Mage.RoleAttack.Swing)
        {
            fight.Dispose();
        }

        base.Dispose(disposing);
    }

    /// <summary>Steps a sub-run until it ends (its own check, act, check lines), then disposes it.</summary>
    private IEnumerable<ActionHandle?> SubRunOf(IStationRun run)
    {
        try
        {
            while (run.Step(S, S.Clock.Now) == ScenarioStatus.Running)
            {
                yield return null;
            }
        }
        finally
        {
            (run as IDisposable)?.Dispose();
        }
    }

    /// <summary>The town trip by the Town Network to the step's place (<see cref="TownNetworkTrip.Choose"/> over one candidate, the step's NPC at its place), each hop a <see cref="PortalHopLeg"/>.</summary>
    private IEnumerable<ActionHandle?> TownTrip(QuestStep step, QuestPlace place)
    {
        var candidate = TripCandidate(_quest, step, place, Context.Routes);
        var town = candidate.Town;
        var here = Here();
        var input = TownNetworkTrip.InputOf(S.State, Context) with { ReturnByCommand = _quest.Key == MonroeStipend.Key };
        var choice = TownNetworkTrip.Choose([candidate], input, Context.Routes, LeverDoors.Default);
        while (choice.Chosen is null && TownNetworkTrip.QuestGate(choice.Verdicts[0], Context.Routes) is { } gate && !input.QuestsHeld.Contains(gate.Quest))
        {
            // Check before any walk: the portal's quest is asked of the server's registry, read only; ACE refuses the Use without it (WeenieError 0x0474, Portal.cs:246-257)
            var has = S.Tools.HasQuest(gate.Quest, ActionSource.Host);
            yield return has;
            var read = has.Outcome is { Kind: ActionOutcomeKind.Confirmed } && has.Result is not null;
            var held = has.Result is { Held: true };
            Log($"go: check before the trip: {gate.Edge.Name} ({gate.Edge.Key}) asks the quest {gate.Quest}: `quest has` {(read ? "held=" + Yes(held) : "unread (" + Describe(has) + ")")}");
            if (!held)
            {
                Stop("go:" + TownNetworkTrip.QuestGatePrefix + gate.Edge.Key, $"{gate.Edge.Name} lets through only a character who holds the quest {gate.Quest} (ACE Portal.CheckUseRequirements, WorldObjects/Portal.cs:246-257; WeenieError 0x0474 otherwise), and {(read ? "the registry says she does not" : "the registry was not read")}: nothing was walked");
            }

            input = input with { QuestsHeld = new HashSet<string>(input.QuestsHeld.Append(gate.Quest), StringComparer.Ordinal) };
            choice = TownNetworkTrip.Choose([candidate], input, Context.Routes, LeverDoors.Default);
        }

        Log($"go: by the Town Network to {town}: {choice.Why}");
        if (choice.Chosen is not { } trip)
        {
            Stop("go:town-network", $"{choice.Stop}: {town} is not reached by the Town Network ({choice.Why})");
            yield break;
        }

        if (trip.Hops.Count > 0 && trip.Hops[0].FromLandblocks.Count > 0 && !trip.Hops[0].FromLandblocks.Contains((ushort)(here.CellId >> 16)))
        {
            var home = Context.Dungeon.Home;
            Log($"walking: purpose=town-trip (the quest {_quest.Key}: to {home.Town}'s lifestone point, in the place of {trip.Hops[0].Name}, the first portal to {town})");
            foreach (var h in TravelFightingBack(new TravelRequest(Destination("home-lifestone-point", home.LifestoneCell, home.LifestonePoint), TravelPurpose.Bind), "the trip's start", optional: true)) { yield return h; }

            if (LastTravelFailure is not null || !trip.Hops[0].FromLandblocks.Contains((ushort)(Here().CellId >> 16)))
            {
                Stop("go:trip-start", $"the walk to the trip's start ended at cell 0x{Here().CellId:X8}, not in {trip.Hops[0].Name}'s place: {LastTravelFailure ?? "the check after"}");
            }
        }

        Log($"go: by the Town Network to {town}: hops {trip.HopKeys}, the drop 0x{trip.DropCell:X8}");
        for (var n = 0; n < trip.Hops.Count; n++)
        {
            foreach (var h in Hop(trip.Hops[n], $"the quest {_quest.Key} to {town}, hop {n + 1} of {trip.Hops.Count}", "go:hop")) { yield return h; }
        }

        if (!trip.Place.Landblocks.Contains((ushort)(Here().CellId >> 16)))
        {
            Stop("go:off-town", $"after the hops the body stands in cell 0x{Here().CellId:X8}, not in {town}'s place ({trip.Place.Key})");
        }
    }

    /// <summary>
    /// The town trip's one candidate for a go step: the step's NPC at its place. A compiled errand's go to a catalog vendor's stand carries his world guid, read from the catalog vendor of the step's weenie and cell
    /// (<see cref="Autopilot.Instructions.PlaceStands.Vendors"/>), so the trip's lever-door check (<see cref="TownNetworkTrip.Judge"/>) sees him as the take's did; every other go carries 0 and the check reads its portals alone.
    /// </summary>
    /// <param name="quest">The quest the step is in.</param>
    /// <param name="step">The go step.</param>
    /// <param name="place">The step's place.</param>
    /// <param name="routes">The travel file.</param>
    internal static TownTripCandidate TripCandidate(Quest quest, QuestStep step, QuestPlace place, Travel.TravelRoutes routes)
    {
        ArgumentNullException.ThrowIfNull(quest);
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(place);
        ArgumentNullException.ThrowIfNull(routes);
        var town = routes.PlaceOf(RungRoute.Hex(place.Cell >> 16))?.Name ?? place.Name;
        var guid = quest.Compiled && step.Target?.Wcid is { } wcid
            ? Autopilot.Instructions.PlaceStands.Vendors.FirstOrDefault(v => v.Wcid == wcid && v.Cell == place.Cell && v.Guid != 0)?.Guid ?? 0
            : 0;
        return new TownTripCandidate(town, step.Target?.Name ?? place.Name, step.Target?.Wcid ?? 0, new ScrivenerPlace(town, guid, place.Cell, place.Cell, place.Point ?? Vector3.Zero));
    }

    /// <summary>One portal hop (<see cref="PortalHopLeg"/>) as a sub-run, its <c>quest_hop:</c> line; a failure stops by name (<c>&lt;prefix&gt;:&lt;the hop's name&gt;</c>).</summary>
    private IEnumerable<ActionHandle?> Hop(RungPortal portal, string why, string prefix)
    {
        var leg = new PortalHopLeg(Context, portal, why);
        while (leg.Step(S, S.Clock.Now) == ScenarioStatus.Running)
        {
            yield return null;
        }

        var seen = leg.Outcome;
        Log(string.Create(CultureInfo.InvariantCulture, $"quest_hop: edge={portal.Key} to={RungRoute.Hex(Here().CellId >> 16)} walk_m={seen.WalkMetres:0} taken={Yes(seen.Taken)} recoveries={seen.Recoveries} ok={Yes(leg.Failure is null)}"));
        if (leg.Failure is not null)
        {
            Stop(prefix + ":" + (leg.FailureName ?? portal.Key), $"the hop {portal.Key} failed: {leg.Failure}");
        }
    }

    /// <summary>The exit hop of <paramref name="ground"/> when <see cref="RungRoute.Decide"/>'s home plan from it starts with the exit portal and that portal leads into <paramref name="goal"/>'s travel place (the island's Refuge, D58); else null.</summary>
    private RungPortal? ExitHopTo(HuntingGround ground, uint goal)
    {
        var here = Here();
        var landblock = here.CellId >> 16;
        var input = new RungRouteInput(
            ground,
            RungDirection.Home,
            RungWhere.AtGround,
            PlaceKey(landblock) ?? RungRoute.Hex(landblock),
            S.State.Self.Qualities.Level,
            RecallReadiness.Of(S.State, Context.Facts, Context.Spells).Castable,
            KnowsPortalRecall: false,
            KnowsPortalTie: false,
            PortalTie.Unknown,
            HoldsGem: false);
        var plan = RungRoute.Decide(input, Context.Routes);
        var first = plan.Legs.Count == 0 ? null : plan.Legs[0];
        var leads = first is { Kind: RungLegKind.Hop, Portal: { } p } && first.Label.StartsWith("exit:", StringComparison.Ordinal) && SamePlace(p.DestLandblock, goal);
        Log($"go: the home plan from {ground.Key}: route={plan.RouteKey} legs=[{string.Join(",", plan.Legs.Select(l => l.KindName + ":" + l.Label))}]; {(leads ? "its first leg, the exit, leads to the place: the exit hop only" : "its first leg does not lead to the place: the rung change home")}");
        return leads ? first!.Portal : null;
    }

    // ---------------------------------------------------------------------------------------------- the reads

    private IEnumerable<ActionHandle?> Reward(long mark)
    {
        foreach (var h in Until(() => QuestReads.Reward(S.State.Chat, mark) is not null, RewardSeconds)) { yield return h; }

        if (QuestReads.Reward(S.State.Chat, mark) is { } reward)
        {
            _rewardXp += reward.Experience;
            _rewardLines += reward.Lines;
            Log(string.Create(CultureInfo.InvariantCulture, $"reward: \"You've earned {reward.Experience:N0} experience.\" ({reward.Lines} line(s)); the property {S.State.Self.Qualities.TotalExperience} (+{XpGained} this run); reward lines {_rewardLines} this run"));
        }
    }

    private CellFrame Here() => S.State.Self.Position ?? throw new InvalidOperationException("the body's position is unknown");

    private HuntingGround? BodyGround(uint cell) => Context.Grounds.FirstOrDefault(g => g.InLandblocks(cell));

    private string? PlaceKey(uint landblock) => TownNetworkTrip.PlaceKeyOf(landblock, Context.Routes);

    private bool SamePlace(uint landblock, uint goal) => InQuestPlace(landblock, goal, Context.Routes);

    // A portal drop can serve more than one place. Check membership in the destination the trip chose.
    internal static bool InQuestPlace(uint landblock, uint goal, Travel.TravelRoutes routes) =>
        landblock == goal || (landblock <= ushort.MaxValue && routes.PlaceOf(RungRoute.Hex(goal))?.Landblocks.Contains((ushort)landblock) == true);

    /// <summary>The done reply with her name in place of <see cref="QuestDone.Her"/> (a world broadcast names its killer).</summary>
    private string? DoneReply => _quest.Done.ReplyFor(S.State.Self.Name);

    /// <summary>True when the done needs a reward line and one of at least the file's fixed experience has arrived since <paramref name="mark"/> (ACE prints the amount after the server's modifiers, 1 or more here).</summary>
    private bool RewardLineSeen(long mark) =>
        _quest.Done.RewardLine && _quest.Experience is { Kind: QuestExperienceKind.Fixed, Amount: { } amount } && QuestReads.Reward(S.State.Chat, mark) is { } reward && reward.Experience >= amount;

    /// <summary>
    /// After the done: a done item she holds unworn whose spells need more Arcane Lore than hers (its ItemDifficulty, PropertyInt 109, against her current Arcane Lore) is kept for later, and the HUD says why. The wardrobe
    /// wears it once her lore reaches it. Check (the appraisal: one Identify when none is held), then the sentence; an item with no ItemDifficulty says nothing.
    /// </summary>
    private IEnumerable<ActionHandle?> KeepsUntilLore()
    {
        if (_waitsForSkill || _quest.Done.Item is not { Wcid: { } wcid } item || WornWcid(wcid) || InPack(wcid).FirstOrDefault() is not (var guid and not 0))
        {
            yield break;
        }

        if (!S.State.Appraisals.TryGet(guid, out _))
        {
            var ask = S.Actions.Identify(guid, ActionSource.Host);
            yield return ask;
            foreach (var h in Until(() => S.State.Appraisals.TryGet(guid, out _), AfterSeconds)) { yield return h; }
        }

        if (!S.State.Appraisals.TryGet(guid, out var appraisal))
        {
            Log($"done: {item} (0x{guid:X8}): no appraisal {AfterSeconds:0} s after the Identify: whether her Arcane Lore lights it is not read");
            yield break;
        }

        var need = appraisal.Int(AppraisalIds.ArcaneLore) ?? 0;
        if (need <= 0 || S.SkillTable is not { } skills || !skills.TryGetSkill(Fighter.FighterTemplate.ArcaneLore, out var entry)
            || !SkillRules.TryCurrent(S.State.Self.Qualities, Fighter.FighterTemplate.ArcaneLore, entry!.Formula, entry.MinLevel, out var lore) || lore >= need)
        {
            Log(string.Create(CultureInfo.InvariantCulture, $"done: {item} (0x{guid:X8}): ItemDifficulty {need}: kept for the wardrobe to judge"));
            yield break;
        }

        Say(Autopilot.AutopilotPlain.KeepsUntilLore(item.Name, need, (int)lore));
        Log(string.Create(CultureInfo.InvariantCulture, $"done: {item} (0x{guid:X8}) kept unworn: its ItemDifficulty {need} is above her current Arcane Lore {lore}, so its spells would not activate (ACE CheckUseRequirements); a quest's done item is never sold (ResupplyRun.QuestItemWcids)"));
    }

    /// <summary>Stops the run by name: the failed check is logged, the name kept for <c>fail=</c>, and the step ends (the guard turns the throw into the failure).</summary>
    private void Stop(string name, string why)
    {
        _failName ??= name;
        throw new InvalidOperationException(name + ": " + why);
    }

    private IEnumerable<ActionHandle?> StopSteps(string name, string why)
    {
        Stop(name, why);
        yield break;
    }

    /// <summary>Runs <paramref name="inner"/>, turning a throw (a <c>Require</c>, a <see cref="Stop"/>) into the run's failure by name, so the step's line and the verdict are written.</summary>
    private IEnumerable<ActionHandle?> Guarded(IEnumerable<ActionHandle?> inner)
    {
        using var e = inner.GetEnumerator();
        for (;;)
        {
            var more = false;
            if (_deadlines.Passed(S.Clock.Now) is { } late)
            {
                DeadlinePassed(late); // the file's timed part or a lever's window ran out in the middle of a step
                yield break;
            }

            try
            {
                more = e.MoveNext();
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or ArgumentException)
            {
                _failName ??= Kebab(ex.Message.Split(';')[0]);
                Failure ??= Stage + ": " + ex.Message;
                Check(false, "the step failed: " + Failure);
                Warn(Stage, ex.Message);
            }

            if (!more)
            {
                yield break;
            }

            yield return e.Current;
        }
    }

    private void Emit()
    {
        if (_lined || S is null)
        {
            return;
        }

        _lined = true;
        Log(LinePrefix + " " + Fields());
    }

    private static string Kebab(string text)
    {
        var chars = text.Trim().Replace(": ", ":", StringComparison.Ordinal).Select(c => char.IsWhiteSpace(c) ? '-' : char.ToLowerInvariant(c));
        var s = new string(chars.ToArray());
        return s.Length > 80 ? s[..80] : s;
    }

    /// <summary><c>NotWanted</c> as <c>not-wanted</c>.</summary>
    private static string KebabCase(string name) => string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "-" + char.ToLowerInvariant(c) : char.ToLowerInvariant(c).ToString()));

    private static string Word(string text) => text.Replace(' ', '_');
}

/// <summary>
/// A recall step's leg (M6 item 5): the magic mode, the cast (<see cref="TravelLeg.Cast"/>: the travel cast rules, fizzles retried), the arrival in the landblock (<see cref="TravelLeg.ArriveIn"/>), peace. The way home of a role that
/// takes /lifestone needs no magic mode.
/// </summary>
internal sealed class QuestRecallLeg(JourneyContext context, uint spell, uint landblock, string what) : TravelLeg("quest-recall", context)
{
    /// <inheritdoc />
    protected override IEnumerable<ActionHandle?> Body()
    {
        Stage = "recall";
        foreach (var h in RecallStance(spell))
        {
            yield return h;
        }

        var cast = new CastResult();
        foreach (var h in Cast(spell, 0, cast))
        {
            yield return h;
        }

        Log($"recall: {(ByCommand(spell) ? "/lifestone" : "cast " + spell.ToString(CultureInfo.InvariantCulture))} for {what}: {Describe(cast.Handle!)}");
        foreach (var h in ArriveIn(landblock, cast.TravelMark, "recall " + spell.ToString(CultureInfo.InvariantCulture)))
        {
            yield return h;
        }

        foreach (var h in PeaceNow())
        {
            yield return h;
        }

        Log(string.Create(CultureInfo.InvariantCulture, $"recall: arrived in cell 0x{S.State.Self.Position?.CellId ?? 0:X8}"));
    }
}
