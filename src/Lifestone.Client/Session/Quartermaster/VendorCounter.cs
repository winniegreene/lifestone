using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Data.Animation;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>What a caller asks of <see cref="VendorCounter.Buy"/>: one ware of an open shop, by weenie class.</summary>
/// <param name="Vendor">The vendor's guid; his shop is open (the caller met him and opened it).</param>
/// <param name="Wcid">The ware's weenie class.</param>
/// <param name="Count">How many.</param>
public sealed record VendorBuyRequest(uint Vendor, uint Wcid, int Count)
{
    /// <summary>The vendor's name, for the counter's lines.</summary>
    public string VendorName { get; init; } = "the vendor";

    /// <summary>The ware's name for the counter's lines; null: the shop row's name.</summary>
    public string? WareName { get; init; }

    /// <summary>True: fewer in the shop than asked buys what it holds, and a short purse buys what the coin pays (the town trip's lines). False: either is a refusal and nothing is sent.</summary>
    public bool PartialAllowed { get; init; }

    /// <summary>True (the default): when the coin is short a trade note she holds is changed at this counter first, the main pack's before a side pack's of the same face (the town trip's rule, m6-plan.md D99: <see cref="TownTripPurse.Pick"/>; M6 16 E5a2: a side pack's too).</summary>
    public bool ChangeNotes { get; init; } = true;

    /// <summary>True: the bought stack is merged into the held stacks of its weenie class after it arrives (ACE never joins a bought stack to a held one, <c>Player_Commerce.cs</c> 59-102 @95ef426d).</summary>
    public bool MergeAfter { get; init; }

    /// <summary>The catalogue's price of one, or null: a wire price that differs is named once (<see cref="VendorCounterHost.PriceDiffers"/>) and the wire's is paid.</summary>
    public int? CataloguePrice { get; init; }

    /// <summary>True when the ware takes a container slot (a side pack), not a main pack slot: the check before reads <see cref="PackLayout.ContainerRoom"/>.</summary>
    public bool ContainerSlot { get; init; }

    /// <summary>True (the default): the check after wants the coin fallen below what it was at the send, and waits for it with the ware. False: what the trade's own answer says was paid is enough (the town trip).</summary>
    public bool CoinMustFall { get; init; } = true;

    /// <summary>The seconds the ware (and the coin) have to show in the read model after the server's answer.</summary>
    public double ArrivalSeconds { get; init; } = VendorCounter.ArrivalSeconds;

    /// <summary>The trade notes read first (a ground's <see cref="GroundPurse.Notes"/>), or null: ACE's ten in their own order.</summary>
    public IReadOnlyList<PurseNote>? NotesFirst { get; init; }

    /// <summary>
    /// M7 S5 (item B6, decision E9): the coin the buy keeps: the check before refuses <see cref="CheckedBuy.PurseReserve"/> when the coin and the notes less it do not cover the cost, and nothing is sent. An order's compiled buy keeps
    /// the trip's own reserve (<see cref="Quests.QuestStep.KeepCoin"/>); 0, the default, keeps nothing, as for every caller before. A partial buy with a reserve is no rule yet and is refused by name (<c>TODO(m7-partial-keep)</c>).
    /// </summary>
    public long KeepCoin { get; init; }

    /// <summary>
    /// True: the buy goes in chunks her packs can carry (<see cref="BuyChunks"/>): the coin held pays one, or one trade note whose payout and the ware's stacks fit her free slots pays the next, and the chunks go on until the count
    /// is bought or none fits. A chunk the slots or the purse cannot carry ends the buy with what is bought, named. Each chunk is one buy of this counter, its notes changed by its own rule.
    /// </summary>
    public bool Chunked { get; init; }
}

/// <summary>
/// What <see cref="VendorCounter.Buy"/> did; the caller makes it and reads it when the coroutine ends. A refusal is one token: the check before's (<c>vendor-closed</c>, <c>not-sold</c>, <c>stock-short</c>, <c>purse-unread</c>,
/// <c>purse-short</c>, <c>pack-full</c>: <see cref="CheckedBuy.Judge"/>), <c>purse-short</c> again at the counter when a note could not be changed, <see cref="VendorCounter.Refused"/> when the server refused the buy and
/// <see cref="VendorCounter.AfterCheck"/> when the server confirmed it but the ware or the payment did not show.
/// </summary>
public sealed class VendorBuyResult
{
    /// <summary>How many the server confirmed (0 until then; kept when the check after fails).</summary>
    public int Bought { get; internal set; }

    /// <summary>The pyreals paid by the trade's own answer (the coin before the send less the coin at the answer).</summary>
    public long Paid { get; internal set; }

    /// <summary>The refusal token, or null when the buy was confirmed and the check after held.</summary>
    public string? Refusal { get; internal set; }

    /// <summary>The reason in words, with its numbers.</summary>
    public string Why { get; internal set; } = "not judged";

    /// <summary>The shop's row, or null on a refusal before it.</summary>
    public VendorStockEntry? Entry { get; internal set; }

    /// <summary>The wire price of one, or 0.</summary>
    public uint Price { get; internal set; }

    /// <summary>The wire price of the count judged, or 0.</summary>
    public long Cost { get; internal set; }

    /// <summary>The count judged, then the count sent (a partial buy's is smaller than the count asked).</summary>
    public int Count { get; internal set; }

    /// <summary>The coin at the send (after any note was changed); on a refusal before the send, the coin last read.</summary>
    public long CoinBefore { get; internal set; }

    /// <summary>The coin at the check after (the coin last read until then).</summary>
    public long CoinAfter { get; internal set; }

    /// <summary>How many of the ware she held at the send (every place a ware can be held).</summary>
    public int HeldBefore { get; internal set; }

    /// <summary>How many she held at the check after.</summary>
    public int HeldAfter { get; internal set; }

    /// <summary>True when the server confirmed the buy and the ware had not shown in the read model by the check after.</summary>
    public bool Unseen { get; internal set; }

    /// <summary>The trade notes changed to coin for this buy.</summary>
    public int NotesChanged { get; internal set; }

    /// <summary>True when the wire price differed from <see cref="VendorBuyRequest.CataloguePrice"/>.</summary>
    public bool PriceDiffers { get; internal set; }

    /// <summary>The buy's outcome in one phrase, or null when nothing was sent.</summary>
    public string? Outcome { get; internal set; }

    /// <summary>The detail of the server's answer to the buy (its refusal text), or null.</summary>
    public string? Detail { get; internal set; }

    /// <summary>True when the buy was sent, confirmed and seen: nothing refused.</summary>
    public bool Ok => Refusal is null && Bought > 0;

    internal void Refuse(string token, string why)
    {
        Refusal = token;
        Why = why;
    }
}

/// <summary>
/// The caller's side of <see cref="VendorCounter.Buy"/>: its log, its waits (a leg's are held with the leg, <c>ScriptLeg.Until</c>), its read of the main pack's free slots, and the lines the counter says through it. The default
/// lines carry the caller's <see cref="Prefix"/>; a caller with lines of its own (the town trip) overrides them.
/// </summary>
public class VendorCounterHost
{
    private readonly Action<string> _log;
    private readonly Func<Func<bool>, double, IEnumerable<ActionHandle?>> _until;
    private readonly Func<int> _mainRoom;

    /// <summary>Creates the host.</summary>
    /// <param name="prefix">The first word of the default lines (<c>buy</c>, <c>buy-trip</c>, <c>lockpick</c>).</param>
    /// <param name="log">The caller's log.</param>
    /// <param name="until">The caller's wait: until the condition holds or the seconds passed.</param>
    /// <param name="mainRoom">The main pack's free slots now (the quartermaster's view, M6 16 E5a; until then the caller's own read).</param>
    public VendorCounterHost(string prefix, Action<string> log, Func<Func<bool>, double, IEnumerable<ActionHandle?>> until, Func<int> mainRoom)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentNullException.ThrowIfNull(until);
        ArgumentNullException.ThrowIfNull(mainRoom);
        Prefix = prefix;
        _log = log;
        _until = until;
        _mainRoom = mainRoom;
    }

    /// <summary>The first word of the default lines.</summary>
    public string Prefix { get; }

    /// <summary>Called once with the check before's answer, before anything is sent: the caller's own check-before line.</summary>
    public Action<CheckedBuy.Verdict>? CheckBefore { get; init; }

    /// <summary>The caller's line for a wire price (first) that differs from the catalogue's (second), or null for the default line.</summary>
    public Func<uint, int, string>? PriceLine { get; init; }

    /// <summary>The main pack's free slots now: the room a split-off note needs (ACE's main-pack-only <c>TryAddToInventory</c>), not a buy's.</summary>
    internal int MainRoom => _mainRoom();

    /// <summary>A wait on the session clock alone, for a caller that is no leg.</summary>
    /// <param name="session">The session.</param>
    public static Func<Func<bool>, double, IEnumerable<ActionHandle?>> ClockUntil(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Wait;

        IEnumerable<ActionHandle?> Wait(Func<bool> done, double max)
        {
            var until = session.Clock.Now + max;
            while (!done() && session.Clock.Now < until)
            {
                yield return null;
            }
        }
    }

    /// <summary>Writes a line to the caller's log.</summary>
    /// <param name="text">The line.</param>
    protected void Log(string text) => _log(text);

    internal IEnumerable<ActionHandle?> Until(Func<bool> done, double max) => _until(done, max);

    /// <summary>The check before's answer, before anything is sent.</summary>
    /// <param name="verdict">The answer.</param>
    public virtual void Judged(CheckedBuy.Verdict verdict) => CheckBefore?.Invoke(verdict);

    /// <summary>A chunk of a chunked buy is planned (<see cref="BuyChunks.Next"/>), before it is bought.</summary>
    /// <param name="n">The chunk's number, 1 the first.</param>
    /// <param name="remaining">The count still to buy.</param>
    /// <param name="chunk">The plan.</param>
    public virtual void ChunkPlanned(int n, int remaining, BuyChunk chunk) =>
        Log(Text($"{Prefix}: chunk {n}: {chunk.Token}: {chunk.Why}"));

    /// <summary>The shop the buy is for had been closed by the model's range rule since the last send; it was opened again, once, before the check before was read again.</summary>
    /// <param name="vendor">The vendor's name.</param>
    /// <param name="why">The rule's reason, with its distance.</param>
    /// <param name="opened">True when the shop shows open again.</param>
    /// <param name="answer">The server's answer to the open in one phrase.</param>
    public virtual void Reopened(string vendor, string why, bool opened, string answer) =>
        Log(Text($"{Prefix}: {vendor}'s shop had closed in the model since the last send ({why}; ACE checks no range on a buy): opened again once: {(opened ? "open" : "not open")} ({answer})"));

    /// <summary>The wire price differs from the catalogue's: said once the row and the stock are judged, whatever the purse and the pack say, before <see cref="Judged"/>.</summary>
    /// <param name="wire">The wire price of one.</param>
    /// <param name="catalogue">The catalogue's.</param>
    public virtual void PriceDiffers(uint wire, int catalogue) =>
        Log(PriceLine?.Invoke(wire, catalogue) ?? Text($"{Prefix}: the wire price {wire} differs from the catalogue's {catalogue}: the wire wins"));

    /// <summary>One note was split off its stack to be changed.</summary>
    /// <param name="note">The note.</param>
    /// <param name="one">The split note's guid.</param>
    /// <param name="stack">The stack's guid.</param>
    /// <param name="size">The stack's size before the split.</param>
    public virtual void NoteSplit(PurseNote note, uint one, uint stack, int size)
    {
        ArgumentNullException.ThrowIfNull(note);
        Log(Text($"{Prefix}: purse: split one {note.Name} 0x{one:X8} from its stack 0x{stack:X8} (x{size}) to change it"));
    }

    /// <summary>M6 16 E5a2: the note to change lies inside a side pack: said before it is split or sold there.</summary>
    /// <param name="note">The note.</param>
    /// <param name="stack">The stack's guid.</param>
    /// <param name="size">The stack's size.</param>
    /// <param name="pack">The side pack that holds it.</param>
    /// <param name="into">Where one note of a stack is split off to: 0 the main pack, else a side pack; null for a single note, sold where it lies.</param>
    public virtual void NoteInSidePack(PurseNote note, uint stack, int size, uint pack, uint? into)
    {
        ArgumentNullException.ThrowIfNull(note);
        var how = into is not { } target ? "a single note, sold where it lies"
            : target == 0 ? "one note is split off into the main pack"
            : Text($"the main pack has no free slot, so one note is split off into the side pack 0x{target:X8}");
        Log(Text($"{Prefix}: purse: {note.Name} 0x{stack:X8} (x{size}) lies in the side pack 0x{pack:X8}: {how}"));
    }

    /// <summary>A note was changed to coin at the counter.</summary>
    /// <param name="note">The note.</param>
    /// <param name="vendor">The vendor's name.</param>
    /// <param name="paid">What the vendor paid.</param>
    /// <param name="before">The coin before.</param>
    /// <param name="after">The coin after.</param>
    public virtual void NoteChanged(PurseNote note, string vendor, long paid, long before, long after)
    {
        ArgumentNullException.ThrowIfNull(note);
        Log(Text($"{Prefix}: purse: the coin was short: changed {note.Name} to coin at {vendor}: paid {paid} pyreals (the coin {before} -> {after})"));
    }

    /// <summary>A note could not be changed.</summary>
    /// <param name="kind">The refusal's kind (<c>pack</c>, <c>coin</c>, <c>unsellable</c>, <c>stock</c>, <c>other</c>: <c>ResupplyRun.Kind</c>).</param>
    /// <param name="what">The refusal in words.</param>
    public virtual void NoteRefused(string kind, string what) => Log(Text($"{Prefix}: purse: refused: {kind}: {what}"));

    /// <summary>A partial buy's purse is short after the notes: it buys what the coin pays (<paramref name="affordable"/>, which may be none).</summary>
    /// <param name="ware">The ware's name.</param>
    /// <param name="cost">The cost of <paramref name="count"/>.</param>
    /// <param name="coins">The coin.</param>
    /// <param name="count">The count wanted.</param>
    /// <param name="affordable">The count the coin pays.</param>
    /// <param name="noNote">Why no note covered the rest.</param>
    public virtual void PurseShort(string ware, long cost, long coins, int count, int affordable, string noNote) =>
        Log(Text($"{Prefix}: purse: short by {cost - coins} pyreals for {ware} (the {count} cost {cost}, the coin is {coins} and {noNote}): buys {affordable}"));

    /// <summary>The server confirmed the buy.</summary>
    /// <param name="count">How many.</param>
    /// <param name="paid">The pyreals paid by the trade's answer.</param>
    public virtual void Bought(int count, long paid)
    {
    }

    /// <summary>A stack is about to be merged into another.</summary>
    /// <param name="bought">True after a buy; false for held stacks.</param>
    /// <param name="name">The ware's name.</param>
    /// <param name="from">The source stack.</param>
    /// <param name="to">The target stack.</param>
    /// <param name="amount">How many move.</param>
    public virtual void Merging(bool bought, string name, uint from, uint to, int amount) =>
        Log(Text($"{Prefix}: merging a {(bought ? "bought" : "held")} {name} stack 0x{from:X8} into 0x{to:X8}: x{amount}"));

    /// <summary>A merge ended.</summary>
    /// <param name="confirmed">True when the server confirmed it.</param>
    /// <param name="name">The ware's name.</param>
    /// <param name="from">The source stack.</param>
    /// <param name="to">The target stack.</param>
    /// <param name="outcome">The merge's outcome in one phrase.</param>
    public virtual void Merged(bool confirmed, string name, uint from, uint to, string outcome)
    {
        if (!confirmed)
        {
            Log(Text($"{Prefix}: the merge of {name} 0x{from:X8} into 0x{to:X8} ended {outcome}; the stack stays, going on"));
        }
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}

/// <summary>The answer of one sale at the counter (<see cref="VendorCounter.Sell"/>).</summary>
public sealed class VendorSaleResult
{
    /// <summary>True when the server confirmed it and the item left her.</summary>
    public bool Sold { get; set; }

    /// <summary>The coin she held before the sale.</summary>
    public long CoinBefore { get; set; }

    /// <summary>The pyreals paid: the server's figure, else the coin's rise.</summary>
    public long Payout { get; set; }

    /// <summary>The outcome's detail, for the refusal's kind, or null.</summary>
    public string? Kind { get; set; }

    /// <summary>The outcome in one phrase, for the log.</summary>
    public string Detail { get; set; } = "not sent";
}

/// <summary>What <see cref="VendorCounter.Open"/> found.</summary>
public sealed class VendorOpenResult
{
    /// <summary>The open's handle, or null before the send.</summary>
    public ActionHandle? Handle { get; internal set; }

    /// <summary>True when the server confirmed the open and the read model holds this vendor's shop open.</summary>
    public bool Opened { get; internal set; }

    /// <summary>The server's answer in one phrase, for the caller's line.</summary>
    public string Answer => Handle is { } handle ? ScriptLeg.Describe(handle) : "nothing sent";
}

/// <summary>
/// M6 item 16, slice E5b (docs/automation-engine.md section 2.5; m6-plan.md D139): the vendor counter, the one buy for every caller. A buy from a vendor was written once a caller (the town trip, the quest step, the buy-trip, the
/// lockpick buy), and only the town trip's changed a trade note when the coin was short. This is the town trip's buy, as one coroutine a caller yields from; the caller keeps what is its own: meeting the vendor, its plan,
/// its counters, its refusal names and its lines. Every vendor send of the session goes out here: the open (<see cref="Open"/>, its check after), the buy and the sale, and one send of each for a caller with its own checks
/// (<see cref="SendOpen"/>, <see cref="SendBuy"/>, <see cref="SendSell"/>).
/// <para><b>Check, act, check (M5 D141).</b></para>
/// <list type="number">
/// <item>Before (<see cref="CheckedBuy.Judge"/>, pure): the shop open and the vendor's, the row by weenie class, the stock, the purse (the coin and, when notes may be changed, the faces of every trade note she holds at a shop
/// whose mask takes one), the slot. The purse is read once, by the town trip's read (<see cref="PurseNotes.Read"/>).</item>
/// <item>The notes: while the coin is short, the note <see cref="TownTripPurse.Pick"/> names (the smallest face that covers the rest, else the largest; the main pack's before a side pack's of the same face) is changed to
/// coin at this counter: one note of a stack is split off first, for ACE sells the whole object it is handed (<c>Player_Commerce.cs</c> 232-298 @95ef426d), and a vendor pays a note at its face (<c>Vendor.GetBuyCost</c>,
/// <c>Vendor.cs</c> 591-599). M6 16 E5a2: a note inside a side pack is changed where it lies (<c>ChangeNote</c>). A refused change ends the notes.</item>
/// <item>The purse at the counter: still short, a partial buy takes what the coin pays (the price is by stack, so it is searched), any other buy is <c>purse-short</c> and nothing is sent.</item>
/// <item>The act: one <see cref="IActionApi.Buy"/>. A refusal is <see cref="Refused"/>, never retried.</item>
/// <item>After: the ware is waited for in every place a ware can be held (<see cref="GearInventory.CountOf"/>), merged when asked, and checked: held up by the count, and paid.</item>
/// </list>
/// The melee and archer paths (<c>HuntScenario.Vendor</c>) do not come here (docs/automation-engine.md section 2).
/// </summary>
public static class VendorCounter
{
    /// <summary>The refusal token of a buy the server refused.</summary>
    public const string Refused = "refused";

    /// <summary>The refusal token of a buy the server confirmed whose ware or payment did not show.</summary>
    public const string AfterCheck = "after-check";

    /// <summary>How long a paid ware may take to reach the read model (M6 7 AX: ACE's answer and the ware's F745 and 0022 are separate sends; the town trip's 10 s).</summary>
    public const double ArrivalSeconds = 10;

    /// <summary>The seconds a note's split, and its payout, have to show after the server's answer (the town trip's 2 s).</summary>
    public const double NoteSeconds = 2;

    /// <summary>The most merges after one buy.</summary>
    public const int MergeRounds = 12;

    /// <summary>
    /// How recent the model's close of a shop must be for a buy to open it again: a close this fresh is the range rule firing between two sends of one visit. An older one is the caller's own walk away, which a buy does not
    /// undo. A named recovery window, not a game number.
    /// </summary>
    public const double ReopenWithinSeconds = 10;

    /// <summary>How long a re-opened shop may take to show after the server's answer (0062 follows the UseDone by up to about a second, <c>GameStateReducer.Vendor.cs</c>).</summary>
    public const double ReopenSeconds = 3;

    /// <summary>Turn once in place after settling, releasing the key on reaching or crossing the bearing. Never chase the last few degrees back and forth.</summary>
    internal static IEnumerable<ActionHandle?> Face(IGameSessionView session, uint vendor)
    {
        var move = session.Actions.Move;
        if (move.SeesVendor(session.State.Objects, vendor) != true || Error() is not { } first || Math.Abs(first) <= BuffBotStation.FaceToleranceDegrees)
        {
            yield break;
        }

        var key = first > 0 ? MotionCommands.TurnRight : MotionCommands.TurnLeft;
        var until = session.Clock.Now + BuffBotStation.FaceSeconds;
        try
        {
            yield return move.Command(key, true, ActionSource.Automation);
            while (session.Clock.Now < until && Error() is { } error && Math.Sign(first) == Math.Sign(error) && Math.Abs(error) > BuffBotStation.FaceToleranceDegrees)
            {
                yield return null;
            }
        }
        finally
        {
            _ = move.Command(key, false, ActionSource.Automation);
        }

        double? Error()
        {
            if (move.BodyPosition is not { } me || !session.State.Objects.TryGet(vendor, out var seller) || seller.Position is not { } at)
            {
                return null;
            }

            return VendorSight.BearingError(me, at);
        }
    }

    /// <summary>
    /// Opens <paramref name="vendor"/>'s shop: the one open send, its answer, then the check that the read model holds this vendor's shop open, waited for up to <paramref name="seconds"/> through
    /// <paramref name="until"/> (none when 0). <paramref name="result"/> holds the handle and the check after.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The vendor's id.</param>
    /// <param name="result">Filled with the handle and whether the shop is open.</param>
    /// <param name="until">The caller's wait, or null.</param>
    /// <param name="seconds">How long the open shop may take to show after the server's answer.</param>
    public static IEnumerable<ActionHandle?> Open(IGameSessionView session, uint vendor, VendorOpenResult result, Func<Func<bool>, double, IEnumerable<ActionHandle?>>? until = null, double seconds = 0)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(result);
        foreach (var h in Face(session, vendor)) { yield return h; }

        var handle = SendOpen(session, vendor);
        result.Handle = handle;
        yield return handle;
        if (until is not null && seconds > 0)
        {
            foreach (var h in until(() => IsOpen(session, vendor), seconds)) { yield return h; }
        }

        result.Opened = handle.Outcome is { Kind: ActionOutcomeKind.Confirmed } && IsOpen(session, vendor);
    }

    /// <summary>
    /// The one recovery for a shop the model closed between two sends of one visit: when <paramref name="vendor"/>'s shop is not open and the model's own range rule closed it within <see cref="ReopenWithinSeconds"/>
    /// (<see cref="GameState.LastVendorClose"/>), the shop is opened again, once, and the host says so (<see cref="VendorCounterHost.Reopened"/>). An open shop is left alone; a shop never opened, or closed by anything
    /// but the range rule, is not opened here. ACE checks no range on a buy or a sale (<c>Player_Commerce.HandleActionBuyItem</c> needs only the vendor in her landblock), so the close was the client's alone.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The vendor's id.</param>
    /// <param name="name">The vendor's name for the line, or null.</param>
    /// <param name="host">The caller's waits and lines.</param>
    /// <param name="result"><see cref="VendorOpenResult.Opened"/>: the shop shows open now.</param>
    public static IEnumerable<ActionHandle?> EnsureOpen(IGameSessionView session, uint vendor, string? name, VendorCounterHost host, VendorOpenResult result)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(result);
        if (IsOpen(session, vendor))
        {
            result.Opened = true;
            yield break;
        }

        if (session.State.LastVendorClose is not { ByRange: true } closed || closed.Vendor != vendor || session.Clock.Now - closed.At > ReopenWithinSeconds)
        {
            yield break;
        }

        foreach (var h in Open(session, vendor, result, host.Until, ReopenSeconds)) { yield return h; }

        host.Reopened(name ?? string.Create(CultureInfo.InvariantCulture, $"0x{vendor:X8}"), closed.Why, result.Opened, result.Answer);
    }

    /// <summary>True when the read model holds <paramref name="vendor"/>'s shop open.</summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The vendor's id.</param>
    public static bool IsOpen(IGameSessionView session, uint vendor)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.State.Vendor is { } open && open.Vendor == vendor;
    }

    /// <summary>The one open send. A tick-driven caller that cannot yield sends it here, waits for the handle and reads the open shop itself; a coroutine takes <see cref="Open"/>.</summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The vendor's id.</param>
    /// <param name="source">Who asks.</param>
    public static ActionHandle SendOpen(IGameSessionView session, uint vendor, ActionSource source = ActionSource.Automation)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Actions.OpenVendor(vendor, source);
    }

    /// <summary>The one buy send. <see cref="Buy"/> sends through it; a caller with its own checks before and after (the purse's note buy, the tick-driven shop stations) sends here.</summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The open vendor's id.</param>
    /// <param name="items">The shop rows and counts.</param>
    /// <param name="source">Who asks.</param>
    public static VendorTradeHandle SendBuy(IGameSessionView session, uint vendor, IReadOnlyList<(uint item, uint amount)> items, ActionSource source = ActionSource.Automation)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Actions.Buy(vendor, items, source);
    }

    /// <summary>The one sale send. <see cref="Sell"/> sends through it; a caller with its own checks before and after (the town trip's batches, the tick-driven shop stations) sends here.</summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The open vendor's id.</param>
    /// <param name="items">The pieces sold.</param>
    /// <param name="source">Who asks.</param>
    public static VendorTradeHandle SendSell(IGameSessionView session, uint vendor, IReadOnlyList<uint> items, ActionSource source = ActionSource.Automation)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Actions.Sell(vendor, items, source);
    }

    /// <summary>Buys <paramref name="request"/> at the open shop (see the class): yields the handle to wait for, or null to wait a frame; <paramref name="result"/> holds the answer when it ends.</summary>
    /// <param name="session">The session.</param>
    /// <param name="request">What to buy.</param>
    /// <param name="result">Filled as the buy goes.</param>
    /// <param name="host">The caller's log, waits and lines.</param>
    public static IEnumerable<ActionHandle?> Buy(IGameSessionView session, VendorBuyRequest request, VendorBuyResult result, VendorCounterHost host)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentOutOfRangeException.ThrowIfNegative(request.KeepCoin);
        if (request.PartialAllowed && request.KeepCoin > 0)
        {
            // M7 S5: a partial buy's purse is judged at the counter after the notes, where no reserve is read; no caller asks both, so the pair is refused by name before anything is sent, never ignored
            throw new ArgumentException(Text($"TODO(m7-partial-keep): a partial buy of {request.Wcid} at {request.VendorName} (0x{request.Vendor:X8}) asks to keep {request.KeepCoin} coin, and the counter keeps no reserve on a partial buy"), nameof(request));
        }

        return request.Chunked ? RunChunked(session, request, result, host) : Run(session, request, result, host);
    }

    internal static bool TokenReceipt(int held, int after, long tokens, long left) =>
        after == held + 1 && tokens - left == 1;

    internal static bool OffersForToken(VendorStock? stock, uint vendor, uint item, uint currency, out VendorStockEntry? entry)
    {
        entry = stock?.Entries.FirstOrDefault(e => e.WeenieClassId == item && e.Stack != 0);
        return currency != 0 && stock is not null && stock.Vendor == vendor &&
            stock.AlternateCurrencyWcid == currency && entry is not null && stock.PriceToBuy(entry, 1) == 1;
    }

    // Only an explicit token purchase may spend an alternate currency. No purse or note exchange.
    internal static IEnumerable<ActionHandle?> BuyWithToken(IGameSessionView session, VendorBuyRequest request,
        VendorBuyResult result, VendorCounterHost host, uint currency)
    {
        if (request.Count != 1 || host.MainRoom < 1 ||
            !OffersForToken(session.State.Vendor, request.Vendor, request.Wcid, currency, out var entry) || entry is null)
        {
            result.Refuse(Refused, "Expected one available item for one token and a free pack slot");
            yield break;
        }
        var scratch = new List<uint>();
        int Held() => GearInventory.CountOf(session.State, scratch, request.Wcid);
        long Tokens() => VendorStock.HeldCurrency(session.State, currency);
        var before = Tokens();
        if (before < 1 || Held() != 0)
        {
            result.Refuse(Refused, "Missing token or item already present");
            yield break;
        }

        result.Entry = entry;
        result.Count = 1;
        result.Cost = 1;
        result.HeldBefore = Held();
        var buy = SendBuy(session, request.Vendor, [(entry.Guid, 1u)]);
        yield return buy;
        result.Outcome = ScriptLeg.Describe(buy);
        bool Received() => TokenReceipt(result.HeldBefore, Held(), before, Tokens());
        foreach (var h in host.Until(Received, request.ArrivalSeconds)) yield return h;
        result.HeldAfter = Held();
        if (!Received())
        {
            result.Refuse(AfterCheck, $"Expected one {request.Wcid} and one fewer {currency}: {result.Outcome}");
            yield break;
        }
        result.Bought = 1;
        result.Paid = 1;
    }

    /// <summary>The buy in chunks (<see cref="VendorBuyRequest.Chunked"/>): each chunk planned on the live coin, notes and free slots, bought by <see cref="Run"/>, and folded into <paramref name="result"/>.</summary>
    private static IEnumerable<ActionHandle?> RunChunked(IGameSessionView session, VendorBuyRequest request, VendorBuyResult result, VendorCounterHost host)
    {
        var remaining = request.Count;
        var chunks = 0;
        while (remaining > 0)
        {
            if (session.State.Vendor is not { } stock || stock.Vendor != request.Vendor || stock.Entries.FirstOrDefault(e => e.WeenieClassId == request.Wcid) is not { } entry)
            {
                if (chunks == 0)
                {
                    foreach (var h in Run(session, request with { Chunked = false }, result, host)) { yield return h; } // the one buy's check before names it (vendor-closed, not-sold)
                }

                yield break;
            }

            var coin = Coins(session);
            List<long> faces = request.ChangeNotes && stock.BuysType(VendorStock.PromissoryNoteType) ? [.. PurseNotes.Read(session.State, request.NotesFirst).Notes.Select(n => (long)n.Note.Value)] : [];
            var free = PackView.AllPacksLessFociFree(session.State) ?? host.MainRoom;
            var chunk = BuyChunks.Next(remaining, n => stock.PriceToBuy(entry, n), coin, faces, free, entry.MaxStackSize);
            host.ChunkPlanned(chunks + 1, remaining, chunk);
            if (chunk.Count == 0)
            {
                if (chunks == 0)
                {
                    result.Entry = entry;
                    result.CoinBefore = result.CoinAfter = coin;
                    result.Refuse(chunk.Token, chunk.Why);
                }
                else
                {
                    result.Why += Text($"; the chunks stop with {remaining} left: {chunk.Why}");
                }

                yield break;
            }

            var one = new VendorBuyResult();
            foreach (var h in Run(session, request with { Count = chunk.Count, PartialAllowed = false, Chunked = false }, one, host)) { yield return h; }

            chunks++;
            result.Entry ??= one.Entry;
            result.Price = one.Price;
            result.Cost += one.Cost;
            result.Count += one.Bought;
            result.Bought += one.Bought;
            result.Paid += one.Paid;
            result.NotesChanged += one.NotesChanged;
            result.PriceDiffers |= one.PriceDiffers;
            if (chunks == 1)
            {
                result.CoinBefore = one.CoinBefore;
                result.HeldBefore = one.HeldBefore;
            }

            result.CoinAfter = one.CoinAfter;
            result.HeldAfter = one.HeldAfter;
            result.Unseen = one.Unseen;
            result.Outcome = one.Outcome;
            result.Detail = one.Detail;
            if (one.Refusal is { } refusal)
            {
                if (result.Bought == 0)
                {
                    result.Count = 0;
                    result.Refuse(refusal, one.Why);
                }
                else
                {
                    result.Why = Text($"bought {result.Bought} {request.WareName ?? entry.Name} in {chunks - 1} chunk(s) for {result.Paid}; chunk {chunks} stopped: {refusal}: {one.Why}");
                    if (refusal == AfterCheck)
                    {
                        result.Refuse(refusal, result.Why); // a ware paid for and not seen is never a quiet partial
                    }
                }

                yield break;
            }

            remaining -= one.Bought;
            result.Why = Text($"bought {result.Bought} {request.WareName ?? entry.Name} in {chunks} chunk(s) for {result.Paid}: held {result.HeldBefore} -> {result.HeldAfter}, {result.NotesChanged} trade note(s) changed");
        }
    }

    private static (PurseNotes.Purse Purse, CheckedBuy.Verdict Verdict) CheckBefore(IGameSessionView session, VendorBuyRequest request, VendorCounterHost host)
    {
        var purse = PurseNotes.Read(session.State, request.NotesFirst);
        var verdict = CheckedBuy.Judge(
            session.State.Vendor,
            request.Vendor,
            request.Wcid,
            request.Count,
            purse.Coin,
            PackView.AllPacksLessFociFree(session.State) ?? host.MainRoom, // a buy's room is every pack's (PackView.ReceiveRoom), the host's main-pack read when a side pack's size is unknown
            request.ChangeNotes ? purse.NotesWorth : 0,
            request.PartialAllowed,
            request.ContainerSlot ? PackLayout.ContainerRoom(session.State) : null,
            request.KeepCoin);
        return (purse, verdict);
    }

    private static IEnumerable<ActionHandle?> Run(IGameSessionView session, VendorBuyRequest request, VendorBuyResult result, VendorCounterHost host)
    {
        // Check before: the one read of the purse, the pure judge.
        var (purse, verdict) = CheckBefore(session, request, host);
        if (verdict.Refusal == "vendor-closed")
        {
            var again = new VendorOpenResult();
            foreach (var h in EnsureOpen(session, request.Vendor, request.VendorName, host, again)) { yield return h; }

            if (again.Opened)
            {
                (purse, verdict) = CheckBefore(session, request, host);
            }
        }

        result.Entry = verdict.Entry;
        result.Price = verdict.Price;
        result.Cost = verdict.Cost;
        result.Count = verdict.Count;
        result.CoinBefore = purse.Coin;
        result.CoinAfter = purse.Coin;
        if (request.CataloguePrice is { } catalogue && verdict.Price != 0 && verdict.Price != (uint)catalogue)
        {
            result.PriceDiffers = true;
            host.PriceDiffers(verdict.Price, catalogue);
        }

        host.Judged(verdict);

        if (verdict.Refusal is { } refusal)
        {
            result.Refuse(refusal, verdict.Why);
            yield break;
        }

        var entry = verdict.Entry!;
        var name = request.WareName ?? entry.Name;
        var stock = session.State.Vendor!;
        var count = verdict.Count;
        var cost = verdict.Cost;

        // The notes: one at a time while the coin is short and the shop takes a note.
        if (request.ChangeNotes)
        {
            while (cost > Coins(session) && stock.BuysType(VendorStock.PromissoryNoteType) && NextNote(session, request, cost - Coins(session)) is { } held)
            {
                var changed = false;
                foreach (var h in ChangeNote(session, request, host, held, ok => changed = ok)) { yield return h; }

                if (changed)
                {
                    result.NotesChanged++;
                }

                if (!changed || session.State.Vendor is not { } refreshed || refreshed.Vendor != request.Vendor)
                {
                    break;
                }

                stock = refreshed;
            }
        }

        // The purse at the counter.
        var coins = Coins(session);
        result.CoinBefore = coins;
        result.CoinAfter = coins;
        if (cost > coins)
        {
            var noNote = !request.ChangeNotes ? "no trade note is changed for this buy"
                : session.State.Vendor is { } now && now.Vendor == request.Vendor && !now.BuysType(VendorStock.PromissoryNoteType) ? Text($"{request.VendorName}'s mask takes no trade note") // M6 item 14 (m6-purse): the counter's own reason, by name: a vendor that buys no note changes none
                : PurseNotes.Read(session.State, request.NotesFirst).Notes.Count > 0 ? "a held note was not changed (its refusal is named above)"
                : "no note is left";
            var affordable = request.PartialAllowed ? Affordable(stock, entry, count, coins) : 0;
            if (request.PartialAllowed)
            {
                host.PurseShort(name, cost, coins, count, affordable, noNote);
            }

            if (affordable == 0)
            {
                result.Count = 0;
                result.Refuse("purse-short", Text($"the coin {coins} does not cover {count} {name} at {verdict.Price} each ({cost}): {noNote}"));
                yield break;
            }

            count = affordable;
        }

        // The act.
        var before = Coins(session);
        var scratch = new List<uint>();
        var heldBefore = GearInventory.CountOf(session.State, scratch, request.Wcid);
        result.Count = count;
        result.CoinBefore = before;
        result.CoinAfter = before;
        result.HeldBefore = heldBefore;
        result.HeldAfter = heldBefore;
        var handle = SendBuy(session, request.Vendor, [(entry.Guid, (uint)count)]);
        yield return handle;
        result.Outcome = ScriptLeg.Describe(handle);
        result.Detail = handle.Outcome?.Detail;
        if (handle.Outcome is not { Kind: ActionOutcomeKind.Confirmed })
        {
            result.Refuse(Refused, result.Outcome);
            yield break;
        }

        var paid = handle.Result is { CurrencyWcid: 0 } trade ? trade.Actual : Math.Max(0, before - Coins(session)); // an alternate-currency result counts its currency, not pyreals
        result.Bought = count;
        result.Paid = paid;
        host.Bought(count, paid);

        // The ware: waited for, merged when asked.
        var expected = heldBefore + count;
        if (request.MergeAfter)
        {
            foreach (var h in Merge(session, host, request.Wcid, expected, name, request.ArrivalSeconds)) { yield return h; }

            if (request.CoinMustFall)
            {
                foreach (var h in host.Until(() => Coins(session) < before, request.ArrivalSeconds)) { yield return h; }
            }
        }
        else
        {
            foreach (var h in host.Until(() => GearInventory.CountOf(session.State, scratch, request.Wcid) >= expected && (!request.CoinMustFall || Coins(session) < before), request.ArrivalSeconds)) { yield return h; }
        }

        // Check after: every place a ware can be held (a focus comes as ContainerType 2, beside the side packs: M6 7 AX), and the payment.
        var heldAfter = GearInventory.CountOf(session.State, scratch, request.Wcid);
        var after = Coins(session);
        result.HeldAfter = heldAfter;
        result.CoinAfter = after;
        result.Unseen = heldAfter < expected;
        var unpaid = request.CoinMustFall ? after >= before : paid <= 0;
        if (result.Unseen || unpaid)
        {
            result.Refuse(AfterCheck, Text($"after the buy she holds {heldAfter} {name} (was {heldBefore}, want +{count}) and the coin is {after} (was {before}; the trade's answer says {paid} paid)"));
            yield break;
        }

        result.Why = Text($"bought {count} {name} for {paid}: held {heldBefore} -> {heldAfter}, the coin {before} -> {after}{(result.NotesChanged > 0 ? Text($", {result.NotesChanged} trade note(s) changed first") : string.Empty)}");
    }

    /// <summary>
    /// M5 7: ACE never merges a bought stack into a held one (<c>Player_Commerce.cs</c> 59-102 <c>FinalizeBuyTransaction</c> creates each ware as a new object), so every purchase of a stackable would take new pack slots. Waits up to
    /// <paramref name="arrivalSeconds"/> for <paramref name="expectedTotal"/> of the weenie to be held, then merges the smallest held stack into the fullest other one with room (<see cref="StackMerge"/>, GameAction 0x0054) until none
    /// is left to merge, at most <see cref="MergeRounds"/> times; a refused merge leaves that stack. A ware that does not stack does nothing. M5 7 D136: with <paramref name="mainPackTarget"/> (loose coin) a stack joins
    /// only a stack in the main pack (D121).
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="host">The caller's waits and lines.</param>
    /// <param name="wcid">The ware's weenie class.</param>
    /// <param name="expectedTotal">How many are held once the bought ones arrived; 0 for held stacks alone.</param>
    /// <param name="name">The ware's name.</param>
    /// <param name="arrivalSeconds">The seconds the ware has to arrive.</param>
    /// <param name="mainPackTarget">True when a merge's target must be in the main pack.</param>
    public static IEnumerable<ActionHandle?> Merge(IGameSessionView session, VendorCounterHost host, uint wcid, int expectedTotal, string name, double arrivalSeconds = ArrivalSeconds, bool mainPackTarget = false)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        return Merging(session, host, wcid, expectedTotal, name, arrivalSeconds, mainPackTarget);
    }

    private static IEnumerable<ActionHandle?> Merging(IGameSessionView session, VendorCounterHost host, uint wcid, int expectedTotal, string name, double arrivalSeconds, bool mainPackTarget)
    {
        var scratch = new List<uint>();
        foreach (var h in host.Until(() => GearInventory.CountOf(session.State, scratch, wcid) >= expectedTotal, arrivalSeconds)) { yield return h; }

        var skip = new HashSet<uint>();
        for (var round = 0; round < MergeRounds && StackMerge.TryPlanFor(session.State, wcid, scratch, skip, out var from, out var to, out var amount, mainPackTarget); round++)
        {
            host.Merging(expectedTotal > 0, name, from, to, amount);
            var merge = session.Actions.MergeStack(from, to, amount, ActionSource.Automation);
            yield return merge;
            var confirmed = merge.Outcome is { Kind: ActionOutcomeKind.Confirmed };
            if (!confirmed)
            {
                skip.Add(from);
            }

            host.Merged(confirmed, name, from, to, ScriptLeg.Describe(merge));
        }
    }

    /// <summary>
    /// Changes one trade note to coin at the open vendor (D49: a vendor pays a promissory note at 1.0). ACE's <c>Vendor.GetBuyCost</c> (<c>Vendor.cs</c> 591-599 @95ef426d) pays <c>max(1, floor(rate x Value + 0.1))</c> with the rate
    /// the vendor's BuyPrice (1 when absent) and exactly 1.0 for a promissory note (593-595), so a note's face value is its payout whatever the vendor's own rate.
    /// <para>M5 7 D136: ACE sells the whole object it is handed, whatever the amount (<c>Player_Commerce.cs</c> 232-298 <c>VerifySellItems</c> only checks the amount against the stack; 199-205 removes the item; <c>Vendor.cs</c>
    /// 586-609 pays the stack's whole Value), so a note from a stack of several is first split off into the main pack with GameAction 0x0055 (<see cref="IActionApi.SplitToContainer"/>; ACE <c>Player_Inventory.cs</c> 2243
    /// <c>HandleActionStackableSplitToContainer</c>) and that one note is sold; the rest of the stack stays.</para>
    /// <para>M6 16 E5a2: a note inside a side pack. The sale takes it where it lies: <c>VerifySellItems</c> looks the guid up in <c>GetAllPossessions()</c> (<c>Player_Commerce.cs</c> 234, 242), which holds the contents of every
    /// side pack (<c>Player_Inventory.cs</c> 29-44), and the removal searches the side packs (<c>Container.TryRemoveFromInventory</c>, <c>Container.cs</c> 644-684). The split of one note off a side pack's stack: ACE finds the
    /// stack wherever she holds it (<c>Player_Inventory.cs</c> 2255; <c>FindObject</c> 514-536), makes the split a new object in the container the action names (2256, 2424-2436) and adds it to that container alone, never
    /// spilling to another (2445: <c>TryAddToInventory</c> with the main-pack-only flag; <c>Container.cs</c> 499-549), so the free slot it needs is in the container named. The main pack is named when it has a free slot (the
    /// send of every split before this slice); else the stack's own side pack, else the first other side pack with a free slot; with none the refusal names it and no split is sent. A stack in the main pack keeps its one
    /// rule: the main pack's slot.</para>
    /// </summary>
    private static IEnumerable<ActionHandle?> ChangeNote(IGameSessionView session, VendorBuyRequest request, VendorCounterHost host, PurseNotes.HeldNote held, Action<bool> done)
    {
        var one = held.Guid;
        var size = held.Stack;
        uint into = 0; // where one note of a stack is split off to: 0 is the main pack
        if (held.InSidePack)
        {
            if (size > 1 && host.MainRoom <= 0)
            {
                if (SidePackWithRoom(session, held.Container) is not { } side)
                {
                    host.NoteRefused("pack", Text($"the trade note {held.Note.Name}: one note of the stack 0x{held.Guid:X8} (x{size}) in the side pack 0x{held.Container:X8} cannot be split off: neither the main pack nor a side pack has a free slot"));
                    done(false);
                    yield break;
                }

                into = side;
            }

            host.NoteInSidePack(held.Note, held.Guid, size, held.Container, size > 1 ? into : null);
        }

        if (size > 1)
        {
            if (into == 0 && host.MainRoom <= 0)
            {
                host.NoteRefused("pack", Text($"the trade note {held.Note.Name}: one note of the stack 0x{held.Guid:X8} (x{size}) cannot be split off: the main pack has no free slot"));
                done(false);
                yield break;
            }

            var others = NotesIn(session, into, held.Note.Wcid);
            var split = session.Actions.SplitToContainer(held.Guid, into, 0, 1, ActionSource.Automation);
            yield return split;
            foreach (var h in host.Until(() => NotesIn(session, into, held.Note.Wcid).Except(others).Any(), NoteSeconds)) { yield return h; } // ACE's 0022 confirms the split; the new stack's F745 follows it (the tracker's note)

            one = NotesIn(session, into, held.Note.Wcid).Except(others).FirstOrDefault();
            if (split.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || one == 0)
            {
                host.NoteRefused(ResupplyRun.Kind(split.Outcome?.Detail, "other"), Text($"the trade note {held.Note.Name}: the split of one from 0x{held.Guid:X8} (x{size}) {ScriptLeg.Describe(split)}"));
                done(false);
                yield break;
            }

            host.NoteSplit(held.Note, one, held.Guid, size);
        }

        var sale = new VendorSaleResult();
        foreach (var h in Sell(session, request.Vendor, one, host, sale)) { yield return h; }

        if (!sale.Sold)
        {
            host.NoteRefused(ResupplyRun.Kind(sale.Kind, "other"), Text($"the trade note {held.Note.Name} at {request.VendorName}: {sale.Detail}"));
            done(false);
            yield break;
        }

        host.NoteChanged(held.Note, request.VendorName, sale.Payout, sale.CoinBefore, Coins(session));
        done(true);
    }

    /// <summary>
    /// Sells one held item at the open vendor <paramref name="vendor"/>, the counter's one sale (the note's change, and the empty Sack the side column's swap parts with). The act is one <see cref="IActionApi.Sell"/>; the
    /// check after waits for the payout's coin (<see cref="NoteSeconds"/>) and reads the item gone. ACE refuses a container that is not empty (<c>Player_Commerce.cs</c> 285-290 @95ef426d) and a payout with no free slot
    /// for its coin (176-191); the caller checks those before. A refusal is not retried.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="vendor">The open vendor's id.</param>
    /// <param name="item">The item.</param>
    /// <param name="host">The caller's waits.</param>
    /// <param name="result">Filled as the sale goes.</param>
    public static IEnumerable<ActionHandle?> Sell(IGameSessionView session, uint vendor, uint item, VendorCounterHost host, VendorSaleResult result)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(result);
        result.CoinBefore = Coins(session);
        var sell = SendSell(session, vendor, [item]);
        yield return sell;
        foreach (var h in host.Until(() => Coins(session) > result.CoinBefore, NoteSeconds)) { yield return h; }

        result.Sold = sell.Outcome is { Kind: ActionOutcomeKind.Confirmed } && !session.State.Self.Inventory.Contains(item);
        result.Kind = sell.Outcome?.Detail;
        result.Detail = ScriptLeg.Describe(sell);
        result.Payout = sell.Result?.Actual ?? Math.Max(0, Coins(session) - result.CoinBefore);
    }

    /// <summary>The guids of the items of that weenie class in <paramref name="container"/> (0: the main pack, the stations' read; else a side pack), in its order.</summary>
    private static List<uint> NotesIn(IGameSessionView session, uint container, uint wcid)
    {
        if (container == 0)
        {
            return StationItems.InPackOf(session.State, wcid);
        }

        var list = new List<uint>();
        foreach (var entry in session.State.Self.Inventory.ItemsIn(container))
        {
            if (session.State.Objects.TryGet(entry.Guid, out var o) && o.Weenie.WeenieClassId == wcid)
            {
                list.Add(entry.Guid);
            }
        }

        return list;
    }

    /// <summary>M6 16 E5a2: a side pack with a free slot for one note split off a stack that lies in <paramref name="own"/>: the stack's own pack first, else the first other in slot order; null with none.</summary>
    private static uint? SidePackWithRoom(IGameSessionView session, uint own)
    {
        var packs = PackLayout.SidePacks(session.State);
        foreach (var pack in packs)
        {
            if (pack.Guid == own && pack.Free > 0)
            {
                return pack.Guid;
            }
        }

        foreach (var pack in packs)
        {
            if (pack.Free > 0)
            {
                return pack.Guid;
            }
        }

        return null;
    }

    /// <summary>The held trade note to change for <paramref name="shortfall"/> pyreals: the smallest whose face covers it, else the largest (<see cref="TownTripPurse.Pick"/>, the one rule; among stacks of one face the first read, so the main pack's before a side pack's); null when she holds none.</summary>
    private static PurseNotes.HeldNote? NextNote(IGameSessionView session, VendorBuyRequest request, long shortfall)
    {
        var held = PurseNotes.Read(session.State, request.NotesFirst).Notes;
        return TownTripPurse.Pick([.. held.Select(h => h.Note.Value)], shortfall) is >= 0 and var k ? held[k] : null;
    }

    /// <summary>The most of the row the coin pays for (the price is chunked by stack, so it is searched, not divided).</summary>
    private static int Affordable(VendorStock stock, VendorStockEntry entry, int count, long coins)
    {
        int lo = 0, hi = count;
        while (lo < hi)
        {
            var mid = (lo + hi + 1) / 2;
            if (stock.PriceToBuy(entry, (uint)mid) <= coins)
            {
                lo = mid;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return lo;
    }

    /// <summary>The coin held, or -1 unread: the stations' one coin read.</summary>
    private static long Coins(IGameSessionView session) => PurseView.Coin(session.State);

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
