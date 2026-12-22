using System.Globalization;
namespace Lifestone.Client.Session.BuffBot;

/// <summary>What a tell or a give asked the bot.</summary>
public enum BuffBotHookKind
{
    /// <summary>A profile's word: a round.</summary>
    Word,

    /// <summary>The credit word: the teller's count.</summary>
    Credits,

    /// <summary>A Platinum Scarab given: a credit.</summary>
    Give,

    /// <summary>M6 item 17: a bank word (<see cref="BuffBotBankWire"/>): <c>held</c> or <c>giveback</c>, in <see cref="BuffBotHook.Bank"/>.</summary>
    Bank,

    /// <summary>M6 item 17: an item given that is not the fee's ware: the real bot banks it (or hands it back), <see cref="BuffBotHook.Item"/>.</summary>
    Deposit,

    /// <summary>A portal asked of the real bot (<see cref="BuffBotPortalWire"/>): the words after <c>portal</c> in <see cref="BuffBotHook.Portal"/>.</summary>
    Portal,
}

/// <summary>One hook: what was asked, and the profile of a word, the bank word's command or the item given.</summary>
/// <param name="Kind">What was asked.</param>
/// <param name="Profile">The word's profile (a <see cref="BuffBotHookKind.Word"/>).</param>
/// <param name="Bank">The bank word's command (a <see cref="BuffBotHookKind.Bank"/>; null with <see cref="Usage"/> for a give-back it could not read).</param>
/// <param name="Item">The item given (a <see cref="BuffBotHookKind.Deposit"/>), its object id.</param>
/// <param name="Usage">The answer to a bank word that could not be read (<see cref="BuffBotBankWire.Usage"/>), else null.</param>
/// <param name="Portal">The words after <c>portal</c> (a <see cref="BuffBotHookKind.Portal"/>): a side word, a portal's name, or empty for the list.</param>
public readonly record struct BuffBotHook(BuffBotHookKind Kind, BuffBotProfile? Profile = null, BuffBotBankCommand? Bank = null, uint Item = 0, string? Usage = null, string? Portal = null);

/// <summary>The character that told or gave: its object id, name and level (ACE's, read when it asked), and whether it stands in reach of a tell's answer.</summary>
/// <param name="Guid">The character's object id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Level">Its level.</param>
public readonly record struct BuffBotCaller(uint Guid, string Name, int Level);

/// <summary>Where the bot is in its day.</summary>
public enum BuffBotPhase
{
    /// <summary>At its post, free.</summary>
    Idle,

    /// <summary>Casting a round.</summary>
    Round,

    /// <summary>The quiet seconds before it leaves for tapers (<see cref="BuffBotWire.LeaveDelaySeconds"/>).</summary>
    Leaving,

    /// <summary>On the way to the shop, at it or on the way back.</summary>
    Away,

    /// <summary>The real bot opening a portal: turned to its side, casting the summon, turning back (<see cref="BuffBotDesk.PortalEnded"/> ends it).</summary>
    Portal,
}

/// <summary>What the ACE side does for one step of the desk.</summary>
public enum BuffBotActKind
{
    /// <summary>Turn to <see cref="BuffBotAct.Player"/>.</summary>
    Turn,

    /// <summary>Tell <see cref="BuffBotAct.Player"/> <see cref="BuffBotAct.Text"/>.</summary>
    Tell,

    /// <summary>Say <see cref="BuffBotAct.Text"/> in local chat.</summary>
    Say,

    /// <summary>Cast the round of <see cref="BuffBotAct.Profile"/> on <see cref="BuffBotAct.Player"/>.</summary>
    Round,

    /// <summary>Walk to the shop.</summary>
    Leave,

    /// <summary>Write <see cref="BuffBotAct.Text"/> to the server log.</summary>
    Log,

    /// <summary>Save the ledger to the state file.</summary>
    Save,

    /// <summary>M6 item 17: answer <see cref="BuffBotAct.Bank"/> for <see cref="BuffBotAct.Player"/> from the bank's notebook (the real bot's client: <c>BotBank</c>).</summary>
    Bank,

    /// <summary>M6 item 17: bank <see cref="BuffBotAct.Item"/>, given by <see cref="BuffBotAct.Player"/> (or hand it straight back: <c>BotBank.Intake</c>).</summary>
    Deposit,

    /// <summary>Open the portal <see cref="BuffBotAct.Text"/> names (a side word or a name; empty: list them) for <see cref="BuffBotAct.Player"/>: the real bot's client only.</summary>
    Portal,
}

/// <summary>One step for the ACE side.</summary>
/// <param name="Kind">What to do.</param>
/// <param name="Player">The character it is for.</param>
/// <param name="Text">The line told, said or logged.</param>
/// <param name="Profile">The round's profile.</param>
/// <param name="Bank">The bank command (a <see cref="BuffBotActKind.Bank"/>).</param>
/// <param name="Item">The item given (a <see cref="BuffBotActKind.Deposit"/>).</param>
public readonly record struct BuffBotAct(BuffBotActKind Kind, uint Player = 0, string? Text = null, BuffBotProfile? Profile = null, BuffBotBankCommand? Bank = null, uint Item = 0);

/// <summary>How a round ended.</summary>
public enum BuffBotRoundEnd
{
    /// <summary>Every line cast.</summary>
    Completed,

    /// <summary>The pack lacked a component of the next cast (<see cref="BuffBotWire.OutOf"/>).</summary>
    OutOfComponents,

    /// <summary>The teller stood past the spell's reach (<see cref="BuffBotWire.OutOfReach"/>).</summary>
    OutOfReach,

    /// <summary>The teller left the world or the landblock.</summary>
    Gone,
}

/// <summary>The round in hand: who, which profile, and whether a credit paid for it.</summary>
/// <param name="Caller">The payer.</param>
/// <param name="Profile">The profile.</param>
/// <param name="Charged">True when a credit was taken.</param>
public sealed record BuffBotRound(BuffBotCaller Caller, BuffBotProfile Profile, bool Charged);

/// <summary>
/// The bot's day, the one owner of it. Its caller feeds it what was asked (<see cref="Hear"/>), how a round ended
/// (<see cref="RoundEnded"/>), the clock (<see cref="Tick"/>) and the trip's end (<see cref="TripEnded"/>), and does the steps it answers with (<see cref="BuffBotAct"/>), in their order.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><b>The fee.</b> A word from a teller of <see cref="BuffBotWire.FeeLevel"/> or more takes one credit (<see cref="BuffBotWire.Spent"/>) or, with none, is answered <see cref="BuffBotWire.NeedCredit"/> and casts nothing; under it a round is free.</item>
/// <item><b>Credits.</b> A Platinum Scarab given is one credit and one scarab in the pack, in any phase (ACE has taken it). The credit word is answered with the count.</item>
/// <item><b>The bank.</b> An item given that is not the fee's ware is banked at once, in any phase (ACE has moved it into the bot's pack). A bank word is answered at once when the bot is free;
/// in a round it is answered <see cref="BuffBotWire.Busy"/> and kept for the round's end, and while the bot is away <see cref="BuffBotWire.AwayTell"/> and kept for its return (a give-back walks, so it never
/// cuts a round or a trip). A give-back it could not read is answered with <see cref="BuffBotBankWire.Usage"/> at once.</item>
/// <item><b>A round stopped short</b> (no components, the teller out of reach or gone) gives its credit back.</item>
/// <item><b>Restocking (the owner, 2026-11-14).</b> With fewer than <see cref="BuffBotWire.RestockUnder"/> tapers and no round in hand, the bot waits <see cref="BuffBotWire.LeaveDelaySeconds"/> quiet seconds, then says
/// <see cref="BuffBotWire.AwayAnnouncement"/> and leaves; a round in hand always finishes first, so it never leaves in the middle of one. Until it leaves, anything a customer says or gives is served as at any other time,
/// and the quiet is counted again. A word or a credit ask while it is away is answered <see cref="BuffBotWire.AwayTell"/> and kept for its return, when <see cref="BuffBotWire.BackAnnouncement"/> is said and the kept
/// asks are answered in their order. A trip that failed is not tried again for <see cref="BuffBotWire.RetryTripSeconds"/>.</item>
/// <item><b>Portals.</b> A portal ask is served as a bank word is: at once when the bot is free (<see cref="BuffBotPhase.Portal"/> until <see cref="PortalEnded"/>), kept and
/// answered <see cref="BuffBotWire.Busy"/> during a round or another portal, and kept for the return while it is away. A word or a bank ask during a portal is kept the same way.</item>
/// </list>
/// </remarks>
/// <param name="ledger">The pack, the purse and the credits.</param>
public sealed class BuffBotDesk(BuffBotLedger ledger)
{
    private readonly List<(BuffBotCaller Caller, BuffBotHook Hook)> _waiting = [];

    /// <summary>The pack, the purse and the credits.</summary>
    public BuffBotLedger Ledger => ledger;

    /// <summary>The phase.</summary>
    public BuffBotPhase Phase { get; private set; }

    // ACE refuses gifts while he casts. Allow time for the give and the customer's
    // short busy retries after reporting a zero balance. Service can start at once.
    private const double PaymentSeconds = 8;
    private double _paymentUntil;

    /// <summary>Whether he can start a spell on himself without interrupting service or a payment.</summary>
    public bool CanStartUpkeep(double now) => Phase == BuffBotPhase.Idle && now >= _paymentUntil;

    /// <summary>The round in hand, or null.</summary>
    public BuffBotRound? Round { get; private set; }

    /// <summary>When the bot leaves (in <see cref="BuffBotPhase.Leaving"/>).</summary>
    public double LeaveAt { get; private set; } = double.NaN;

    /// <summary>No trip starts before this (after a failed one).</summary>
    public double NextTripAt { get; private set; } = double.NegativeInfinity;

    /// <summary>The asks kept for the bot's return, in their order.</summary>
    public IReadOnlyList<(BuffBotCaller Caller, BuffBotHook Hook)> Waiting => _waiting;

    /// <summary>A talk or a give: the steps that answer it.</summary>
    /// <param name="caller">The teller or giver.</param>
    /// <param name="hook">What was asked.</param>
    /// <param name="now">The clock, in seconds.</param>
    public List<BuffBotAct> Hear(BuffBotCaller caller, BuffBotHook hook, double now)
    {
        var acts = new List<BuffBotAct>();
        var c = CultureInfo.InvariantCulture;

        // A customer while it waits to leave: served as at any other time; the next tick starts the quiet again.
        if (Phase == BuffBotPhase.Leaving)
        {
            Phase = BuffBotPhase.Idle;
            LeaveAt = double.NaN;
        }

        if (hook.Kind == BuffBotHookKind.Give)
        {
            var credits = ledger.AddCredit(caller.Guid, caller.Name);
            ledger.Scarabs++;
            acts.Add(Log(string.Create(c, $"credit: {caller.Name} (0x{caller.Guid:X8}, level {caller.Level}) gave one {BuffBotWire.FeeName}: {credits} credit(s); the pack {ledger.Summary()}")));
            acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.Credits(credits)));
            acts.Add(new(BuffBotActKind.Save));
            return acts;
        }

        if (hook.Kind == BuffBotHookKind.Deposit)
        {
            acts.Add(Log(string.Create(c, $"bank: {caller.Name} (0x{caller.Guid:X8}) gave item 0x{hook.Item:X8} ({Phase})")));
            acts.Add(new(BuffBotActKind.Deposit, caller.Guid, Item: hook.Item));
            return acts;
        }

        if (hook.Kind == BuffBotHookKind.Bank && hook.Usage is { } usage)
        {
            acts.Add(new(BuffBotActKind.Tell, caller.Guid, usage));
            return acts;
        }

        if (Phase == BuffBotPhase.Away)
        {
            _waiting.RemoveAll(w => w.Caller.Guid == caller.Guid && w.Hook.Kind == hook.Kind && w.Hook.Bank == hook.Bank);
            _waiting.Add((caller, hook));
            acts.Add(Log(string.Create(c, $"away ({Phase}): {caller.Name} asked {Asked(hook)}; kept for the return ({_waiting.Count} waiting)")));
            acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.AwayTell));
            return acts;
        }

        if (hook.Kind == BuffBotHookKind.Credits)
        {
            acts.Add(new(BuffBotActKind.Turn, caller.Guid));
            AnswerCredits(acts, caller, now);
            return acts;
        }

        if (hook.Kind is BuffBotHookKind.Bank or BuffBotHookKind.Portal)
        {
            if (Phase is BuffBotPhase.Round or BuffBotPhase.Portal)
            {
                if (!_waiting.Any(w => w.Caller.Guid == caller.Guid && w.Hook.Kind == hook.Kind && w.Hook.Bank == hook.Bank && string.Equals(w.Hook.Portal, hook.Portal, StringComparison.OrdinalIgnoreCase)))
                {
                    _waiting.Add((caller, hook)); // the same ask again keeps its first place
                }

                acts.Add(Log(string.Create(c, $"busy: {caller.Name} asked {Asked(hook)} while {InHand()}; kept for its end ({_waiting.Count} waiting)")));
                acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.Busy));
                return acts;
            }

            if (hook.Kind == BuffBotHookKind.Portal)
            {
                StartPortal(caller, hook, acts);
                return acts;
            }

            acts.Add(new(BuffBotActKind.Turn, caller.Guid));
            acts.Add(new(BuffBotActKind.Bank, caller.Guid, Bank: hook.Bank));
            return acts;
        }

        if (Phase is BuffBotPhase.Round or BuffBotPhase.Portal)
        {
            if (Round?.Caller.Guid != caller.Guid && !_waiting.Any(w => w.Caller.Guid == caller.Guid && w.Hook.Kind == BuffBotHookKind.Word))
            {
                _waiting.Add((caller, hook));
            }

            acts.Add(Log(string.Create(c, $"busy: {caller.Name} told '{hook.Profile?.Key}' while {InHand()}")));
            acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.Busy));
            return acts;
        }

        Start(caller, hook.Profile ?? BuffBotWire.Default, acts);
        return acts;
    }

    /// <summary>The round in hand ended: its last line, a credit given back when it stopped short, then the bot is free (<see cref="Tick"/> decides a trip; a kept ask is answered first).</summary>
    /// <param name="end">How it ended.</param>
    /// <param name="detail">The component's name (<see cref="BuffBotRoundEnd.OutOfComponents"/>) or the reason, for the log.</param>
    /// <param name="now">The clock.</param>
    public List<BuffBotAct> RoundEnded(BuffBotRoundEnd end, string? detail, double now)
    {
        var acts = new List<BuffBotAct>();
        if (Round is not { } round)
        {
            return acts;
        }

        var c = CultureInfo.InvariantCulture;
        var who = round.Caller;
        switch (end)
        {
            case BuffBotRoundEnd.Completed:
                acts.Add(new(BuffBotActKind.Tell, who.Guid, BuffBotWire.Done(round.Profile)));
                break;
            case BuffBotRoundEnd.OutOfComponents:
                acts.Add(new(BuffBotActKind.Tell, who.Guid, BuffBotWire.OutOf(detail ?? "components")));
                break;
            case BuffBotRoundEnd.OutOfReach:
                acts.Add(new(BuffBotActKind.Tell, who.Guid, BuffBotWire.OutOfReach));
                break;
        }

        var returned = end != BuffBotRoundEnd.Completed && round.Charged;
        if (returned)
        {
            ledger.AddCredit(who.Guid, who.Name);
        }

        acts.Add(Log(string.Create(c, $"round ended ({end}{(detail is null ? string.Empty : ": " + detail)}): '{round.Profile.Key}' for {who.Name}{(round.Charged ? returned ? ", the credit given back" : ", paid by a credit" : ", free")}; the pack {ledger.Summary()}")));
        acts.Add(new(BuffBotActKind.Save));
        Round = null;
        Phase = BuffBotPhase.Idle;
        Serve(acts, now);
        acts.AddRange(Tick(now));
        return acts;
    }

    /// <summary>The portal in hand ended (opened or refused; the real bot's client told the asker): the bot is free, and a kept ask is answered first.</summary>
    /// <param name="now">The clock.</param>
    public List<BuffBotAct> PortalEnded(double now)
    {
        var acts = new List<BuffBotAct>();
        if (Phase != BuffBotPhase.Portal)
        {
            return acts;
        }

        Phase = BuffBotPhase.Idle;
        acts.Add(Log("portal: done; the bot is free"));
        Serve(acts, now);
        acts.AddRange(Tick(now));
        return acts;
    }

    /// <summary>The clock: a free bot under the restock line starts its quiet seconds; at their end it says it is away and leaves. Never while a round is in hand.</summary>
    /// <param name="now">The clock.</param>
    public List<BuffBotAct> Tick(double now)
    {
        var acts = new List<BuffBotAct>();
        if (Phase == BuffBotPhase.Idle && ledger.Tapers < BuffBotWire.RestockUnder && now >= NextTripAt)
        {
            Phase = BuffBotPhase.Leaving;
            LeaveAt = now + BuffBotWire.LeaveDelaySeconds;
            acts.Add(Log(string.Create(CultureInfo.InvariantCulture, $"restock: {ledger.Tapers} tapers, under {BuffBotWire.RestockUnder}: no round in hand, it leaves for the shop in {BuffBotWire.LeaveDelaySeconds:0} s")));
        }
        else if (Phase == BuffBotPhase.Leaving && now >= LeaveAt)
        {
            Phase = BuffBotPhase.Away;
            LeaveAt = double.NaN;
            acts.Add(new(BuffBotActKind.Say, Text: BuffBotWire.AwayAnnouncement));
            acts.Add(new(BuffBotActKind.Leave));
        }

        return acts;
    }

    /// <summary>The trip ended with the bot at its post (or recalled to it): it says it is back and answers the kept asks.</summary>
    /// <param name="ok">True when the shop was reached and the trade done.</param>
    /// <param name="why">The trip's line for the log.</param>
    /// <param name="now">The clock.</param>
    public List<BuffBotAct> TripEnded(bool ok, string why, double now)
    {
        var acts = new List<BuffBotAct>();
        if (Phase != BuffBotPhase.Away)
        {
            return acts;
        }

        Phase = BuffBotPhase.Idle;
        if (!ok)
        {
            NextTripAt = now + BuffBotWire.RetryTripSeconds;
        }

        acts.Add(Log(string.Create(CultureInfo.InvariantCulture, $"restock: back ({(ok ? "ok" : "failed")}: {why}); the pack {ledger.Summary()}{(ok ? string.Empty : $"; no trip for {BuffBotWire.RetryTripSeconds:0} s")}")));
        acts.Add(new(BuffBotActKind.Save));
        acts.Add(new(BuffBotActKind.Say, Text: BuffBotWire.BackAnnouncement));
        Serve(acts, now);
        return acts;
    }

    /// <summary>The bot was placed again (its landblock unloaded and loaded): any round or trip is forgotten, the kept asks with it; the ledger stays.</summary>
    public void Reset()
    {
        Phase = BuffBotPhase.Idle;
        Round = null;
        LeaveAt = double.NaN;
        _paymentUntil = 0;
        _waiting.Clear();
    }

    private void AnswerCredits(List<BuffBotAct> acts, BuffBotCaller caller, double now)
    {
        var credits = ledger.CreditsOf(caller.Guid);
        if (credits == 0)
        {
            _paymentUntil = now + PaymentSeconds;
        }

        acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.Credits(credits)));
    }

    private void Serve(List<BuffBotAct> acts, double now)
    {
        while (Phase == BuffBotPhase.Idle && _waiting.Count > 0)
        {
            var (caller, hook) = _waiting[0];
            _waiting.RemoveAt(0);
            if (hook.Kind == BuffBotHookKind.Credits)
            {
                AnswerCredits(acts, caller, now);
                continue;
            }

            if (hook.Kind == BuffBotHookKind.Bank)
            {
                acts.Add(new(BuffBotActKind.Turn, caller.Guid));
                acts.Add(new(BuffBotActKind.Bank, caller.Guid, Bank: hook.Bank));
                continue;
            }

            if (hook.Kind == BuffBotHookKind.Portal)
            {
                StartPortal(caller, hook, acts);
                continue;
            }

            Start(caller, hook.Profile ?? BuffBotWire.Default, acts);
        }
    }

    private void Start(BuffBotCaller caller, BuffBotProfile profile, List<BuffBotAct> acts)
    {
        var c = CultureInfo.InvariantCulture;
        acts.Add(new(BuffBotActKind.Turn, caller.Guid));
        var charged = false;
        var workshop = caller.Name == Credentials.TestAccounts.WrenCharacter &&
            BuffBotWire.WorkshopProfiles.Contains(profile);
        if (!workshop && caller.Level >= BuffBotWire.FeeLevel)
        {
            if (!ledger.TakeCredit(caller.Guid, caller.Name, out var left))
            {
                acts.Add(Log(string.Create(c, $"no credit: {caller.Name} (level {caller.Level}, the fee from {BuffBotWire.FeeLevel}) told '{profile.Key}' and holds none: nothing is cast")));
                acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.NeedCredit));
                return;
            }

            charged = true;
            acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.Spent(left)));
            acts.Add(new(BuffBotActKind.Save));
        }

        profile = BuffBotWire.ForRecipient(profile, caller.Name);
        Round = new BuffBotRound(caller, profile, charged);
        Phase = BuffBotPhase.Round;
        acts.Add(Log(string.Create(c, $"round: '{profile.Key}' ({profile.Lines.Count} lines) for {caller.Name} (level {caller.Level}): {(charged ? $"one credit, {ledger.CreditsOf(caller.Guid)} left" : workshop ? "Wren workshop" : $"free under level {BuffBotWire.FeeLevel}")}")));
        acts.Add(new(BuffBotActKind.Tell, caller.Guid, BuffBotWire.Begins(profile)));
        acts.Add(new(BuffBotActKind.Round, caller.Guid, Profile: profile));
    }

    private void StartPortal(BuffBotCaller caller, BuffBotHook hook, List<BuffBotAct> acts)
    {
        Phase = BuffBotPhase.Portal;
        acts.Add(Log($"portal: {caller.Name} (0x{caller.Guid:X8}) asked {Asked(hook)}"));
        acts.Add(new(BuffBotActKind.Portal, caller.Guid, hook.Portal ?? string.Empty));
    }

    private string InHand() => Phase == BuffBotPhase.Portal ? "a portal is being opened" : $"the round of {Round!.Caller.Name} runs";

    private static string Asked(BuffBotHook hook) => hook.Kind switch
    {
        BuffBotHookKind.Word => "'" + hook.Profile?.Key + "'",
        BuffBotHookKind.Portal => "'" + BuffBotPortalWire.Word + (string.IsNullOrEmpty(hook.Portal) ? string.Empty : " " + hook.Portal) + "'",
        BuffBotHookKind.Bank when hook.Bank is { } bank => "'" + BuffBotBankWire.Say(bank) + "'",
        _ => "the credit count",
    };

    private static BuffBotAct Log(string text) => new(BuffBotActKind.Log, Text: text);
}
