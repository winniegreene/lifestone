using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>What ends a hunt (<see cref="HuntUntil"/>).</summary>
public enum HuntUntilKind
{
    /// <summary>Minutes of fight time on its ground, counted from the first kill there.</summary>
    Minutes,

    /// <summary>Kills on its ground.</summary>
    Kills,

    /// <summary>Her level (PropertyInt 25).</summary>
    Level,

    /// <summary>A held count of one weenie.</summary>
    Item,

    /// <summary>Her Prismatic Tapers run low: she sets off with the full keep and the hunt ends once she holds under her settings file's <c>taper_trip_under</c> on its ground.</summary>
    Tapers,

    /// <summary>Her own switch by the rating (<see cref="Rating.RatedSwitch"/>): no count ends it; the rating's next weighing does, or the ground failing her. No chat word asks it.</summary>
    Rating,
}

/// <summary>What ends a hunt: minutes of fight time on its ground from the first kill there, kills there, her level, a held count of a weenie, or her Prismatic Tapers run low.</summary>
/// <param name="Kind">Which end.</param>
/// <param name="N">The minutes, the kills, the level or the count; a whole number from 1; 0 with <see cref="HuntUntilKind.Tapers"/>, which takes none.</param>
/// <param name="Wcid">The weenie class id with <see cref="HuntUntilKind.Item"/>, else null.</param>
public sealed record HuntUntil(HuntUntilKind Kind, int N, uint? Wcid = null)
{
    /// <summary>The chat words of each kind, in the enum's order.</summary>
    private static readonly string[] KindWords = ["minutes", "kills", "level", "item", "tapers"];

    /// <summary>The chat words (<c>&lt;kind&gt; &lt;n&gt; [wcid]</c>, or <c>tapers</c> alone) read back, or null with the refusal by name (<c>until-required: ...</c>, <c>bad-args: ...</c>).</summary>
    /// <param name="words">The words after the ground.</param>
    /// <param name="refusal">The refusal, <c>&lt;token&gt;: &lt;why&gt;</c>, or null.</param>
    public static HuntUntil? Parse(IReadOnlyList<string> words, out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(words);
        if (words.Count == 0)
        {
            refusal = "until-required: a hunt names its end: minutes <n>, kills <n>, level <n>, item <n> <wcid> or tapers";
            return null;
        }

        var at = Array.FindIndex(KindWords, w => string.Equals(w, words[0], StringComparison.OrdinalIgnoreCase));
        if (at < 0)
        {
            refusal = $"bad-args: '{words[0]}' is no end of a hunt (minutes, kills, level, item or tapers)";
            return null;
        }

        var kind = (HuntUntilKind)at;
        if (kind == HuntUntilKind.Tapers)
        {
            refusal = words.Count == 1 ? null : "bad-args: tapers takes nothing more";
            return refusal is null ? new HuntUntil(kind, 0) : null;
        }

        var most = kind == HuntUntilKind.Item ? 3 : 2;
        if (words.Count < 2 || words.Count > most)
        {
            refusal = kind == HuntUntilKind.Item ? "bad-args: item takes <n> <wcid>" : $"bad-args: {KindWords[at]} takes <n> and nothing more";
            return null;
        }

        if (!int.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out var n) || n < 1)
        {
            refusal = $"bad-args: n must be a whole number from 1 ('{words[1]}')";
            return null;
        }

        uint? wcid = null;
        if (kind == HuntUntilKind.Item)
        {
            wcid = words.Count == 3 ? InstructionKinds.WcidArg(words[2]) : null;
            if (wcid is null)
            {
                refusal = "bad-args: item takes a weenie class id (a whole number from 1) after its count";
                return null;
            }
        }

        refusal = null;
        return new HuntUntil(kind, n, wcid);
    }

    /// <summary>What the rating weighed when she switched by herself; set only with <see cref="HuntUntilKind.Rating"/>.</summary>
    public Rating.RatedSwitchFacts? Rated { get; init; }

    /// <summary>The kind's word: <c>kills</c>, <c>tapers</c>, <c>rating</c>.</summary>
    public string KindWord => Kind == HuntUntilKind.Rating ? "rating" : KindWords[(int)Kind];

    /// <summary>The chat line's tail: <c>kills 200</c>, <c>item 5 1234</c>, <c>tapers</c>.</summary>
    public string Words => Kind is HuntUntilKind.Tapers or HuntUntilKind.Rating ? KindWord : Wcid is { } w ? string.Create(CultureInfo.InvariantCulture, $"{KindWords[(int)Kind]} {N} {w}") : string.Create(CultureInfo.InvariantCulture, $"{KindWords[(int)Kind]} {N}");

    /// <summary>The dedupe key's tail: <c>kills|200|</c>, <c>item|5|1234</c>, <c>tapers||</c>.</summary>
    public string Key => Kind is HuntUntilKind.Tapers or HuntUntilKind.Rating ? KindWord + "||" : string.Create(CultureInfo.InvariantCulture, $"{KindWords[(int)Kind]}|{N}|{Wcid}");
}

/// <summary>Where a hunt lease stands.</summary>
public enum LeasePhase
{
    /// <summary>Taken: it steers her rung choice, and she has not yet fought on its ground.</summary>
    Armed,

    /// <summary>A fight frame on its ground was seen: its kills and fight time count.</summary>
    On,

    /// <summary>Its outcome is set; it steers nothing.</summary>
    Ended,
}

/// <summary>A hunt's saved progress: the order book's per-item <c>lease</c> object. Whole seconds: the book reads whole numbers only.</summary>
/// <param name="Kills">The kills on its ground.</param>
/// <param name="FightSeconds">The fight seconds on its ground since the first kill there, floored.</param>
/// <param name="FirstKillUtc">The first kill there, or null.</param>
/// <param name="ArmedUtc">When it was first armed, or null.</param>
/// <param name="EndAsked">The end asked and not yet made (<c>cancelled:at-lull</c>, <c>expired</c>), or null.</param>
/// <param name="TapersLow">A tapers hunt's Prismatic Tapers read under its end on its ground, or null: a restart after a refill keeps the end met.</param>
/// <param name="TriesFailed">The failures of its ground counted so far (<see cref="HuntLease.TryFailed"/>), or null for none: a restart keeps the count.</param>
public sealed record LeaseProgress(int Kills, long FightSeconds, DateTimeOffset? FirstKillUtc, DateTimeOffset? ArmedUtc, string? EndAsked, int? TapersLow = null, int? TriesFailed = null);

/// <summary>
/// One ordered hunt: the ground it steers her to, its end, and what it has counted there. The scenario moves it (on, kills, fight time, the end) and the runner reports it; every move raises <see cref="Revision"/>, by which the runner
/// saves its progress (docs/instructions.md section 3, the hunt row). Every line begins <c>autopilot order: &lt;id&gt; hunt &lt;ground&gt;: </c>.
/// </summary>
public sealed class HuntLease
{
    private readonly List<string> _warnings = [];
    // The count read under the taper end on its ground: once read, the end stays met, so a trip home that refills her before the end is made cannot undo it. Saved in LeaseProgress, so a restart keeps it too.
    private int? _tapersLow;

    /// <summary>A lease armed at <paramref name="armedUtc"/>, or carried on from <paramref name="saved"/> after a restart.</summary>
    /// <param name="id">The order's id.</param>
    /// <param name="ground">The ground's key.</param>
    /// <param name="until">What ends it.</param>
    /// <param name="armedUtc">The session's UTC now.</param>
    /// <param name="saved">The progress the order book saved, or null.</param>
    /// <param name="tries">How many failures of its ground end it (<see cref="HuntLine.Tries"/>), from 1.</param>
    public HuntLease(string id, string ground, HuntUntil until, DateTimeOffset armedUtc, LeaseProgress? saved = null, int tries = DefaultTries)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(ground);
        ArgumentNullException.ThrowIfNull(until);
        ArgumentOutOfRangeException.ThrowIfLessThan(tries, 1);
        (Id, Ground, Until, Tries) = (id, ground, until, tries);
        ArmedUtc = saved?.ArmedUtc ?? armedUtc;
        if (saved is not null)
        {
            Kills = Math.Max(0, saved.Kills);
            FightSeconds = Math.Max(0, saved.FightSeconds);
            FirstKillUtc = saved.FirstKillUtc;
            EndAsked = saved.EndAsked;
            _tapersLow = saved.TapersLow;
            FailedTries = Math.Max(0, saved.TriesFailed ?? 0);
        }
    }

    /// <summary>The order's id.</summary>
    public string Id { get; }

    /// <summary>The ground's key.</summary>
    public string Ground { get; }

    /// <summary>What ends it.</summary>
    public HuntUntil Until { get; }

    /// <summary>The tries an order has when it names none: one failure of its ground ends it.</summary>
    public const int DefaultTries = 1;

    /// <summary>How many failures of its ground end it: the order's <c>tries</c>, 1 when it names none. The count is the lease's own, so it is no session-wide store.</summary>
    public int Tries { get; }

    /// <summary>The failures of its ground counted so far (<see cref="TryFailed"/>), never over <see cref="Tries"/>.</summary>
    public int FailedTries { get; private set; }

    /// <summary>The order's words after its ground, as its line says them: <c>kills 200</c>, <c>kills 200 tries 3</c>.</summary>
    public string Words => new HuntLine(Until, Tries).Words;

    /// <summary>The tries in a report's words once an order asked for more than one: <c> (try 3 of 3)</c>; empty for the one try every order has.</summary>
    public string TriesNote => Tries > 1 ? string.Create(CultureInfo.InvariantCulture, $" (try {FailedTries} of {Tries})") : string.Empty;

    /// <summary>The failures of its ground it may still take before it ends failed.</summary>
    public int TriesLeft => Math.Max(0, Tries - FailedTries);

    /// <summary>True after a failed try with tries left: it steers, no end is asked and she goes back to its ground.</summary>
    public bool Retrying => Steers && EndAsked is null && FailedTries > 0 && TriesLeft > 0;

    /// <summary>When it was first armed (a restart keeps the first).</summary>
    public DateTimeOffset ArmedUtc { get; }

    /// <summary>Where it stands.</summary>
    public LeasePhase Phase { get; private set; }

    /// <summary>The kills on its ground.</summary>
    public int Kills { get; private set; }

    /// <summary>The fight seconds on its ground since the first kill there.</summary>
    public double FightSeconds { get; private set; }

    /// <summary>The first kill there (the session's UTC), or null.</summary>
    public DateTimeOffset? FirstKillUtc { get; private set; }

    /// <summary>The end asked (<c>cancelled:at-lull</c>, <c>expired</c>), made at the next lull; null when none was.</summary>
    public string? EndAsked { get; private set; }

    /// <summary>Why the end was asked, or null.</summary>
    public string? EndAskedWhy { get; private set; }

    /// <summary>The end's name once it ended, or null.</summary>
    public string? Outcome { get; private set; }

    /// <summary>The end in words, or null.</summary>
    public string? OutcomeDetail { get; private set; }

    /// <summary>The risks it runs past, each <c>&lt;token&gt;: &lt;detail&gt;</c>, one per token with its latest detail.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>Rises at each kill, each <see cref="InstructionLimits.LeaseProgressStep"/> of fight time, each phase change, each new or changed warning and the end asked.</summary>
    public int Revision { get; private set; }

    /// <summary>True while it steers: armed or on.</summary>
    public bool Steers => Phase != LeasePhase.Ended;

    /// <summary>True once she has fought on its ground: it is on, or the saved progress holds a kill there.</summary>
    public bool FoughtThere => Phase == LeasePhase.On || FirstKillUtc is not null;

    /// <summary>True once the full kit of Prismatic Tapers was served (<see cref="TapersFilled"/>): the visit bought it, or a trip ended since it was asked.</summary>
    public bool TapersServed { get; private set; }

    /// <summary>
    /// True while a <see cref="HuntUntilKind.Tapers"/> hunt wants her to set off with the full keep of Prismatic Tapers: it steers, she has not fought on its ground, and the fill was not served yet (docs/instructions.md section 16,
    /// "2026-11-28, a hunt until her tapers run low").
    /// </summary>
    public bool WantsFullTapers => Steers && Until.Kind == HuntUntilKind.Tapers && !FoughtThere && !TapersServed;

    /// <summary>The fill of Prismatic Tapers is served: from now on her taper line is the ruled one again.</summary>
    public void TapersFilled() => TapersServed = true;

    /// <summary>True when the order was taken on its own ground, where she stood (<see cref="StartInPlaceRule"/>). It is not saved: a restart on the ground takes the order there again.</summary>
    public bool TakenInPlace { get; private set; }

    /// <summary>The order was taken where she stands, on its ground.</summary>
    public void TookInPlace() => TakenInPlace = true;

    /// <summary>What the order book saves.</summary>
    public LeaseProgress Progress => new(Kills, (long)Math.Floor(FightSeconds), FirstKillUtc, ArmedUtc, EndAsked, _tapersLow, FailedTries > 0 ? FailedTries : null);

    private string Prefix => $"autopilot order: {Id} hunt {Ground}: ";

    /// <summary>The first fight frame on its ground: armed becomes on (logged once).</summary>
    public void Reached(ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (Phase != LeasePhase.Armed)
        {
            return;
        }

        Phase = LeasePhase.On;
        Revision++;
        log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"{Prefix}lease on: she fights on its ground until {Words} (kills={Kills}, fight_s={FightSeconds:0})"));
    }

    /// <summary>The fight on its ground made <paramref name="kills"/> kills since it was last read; the first stamps <see cref="FirstKillUtc"/> (logged once). Counted only while on.</summary>
    /// <param name="kills">The kills the fight's own count gained.</param>
    /// <param name="utc">The session's UTC now.</param>
    /// <param name="log">The log.</param>
    public void Kill(int kills, DateTimeOffset utc, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(log);
        if (Phase != LeasePhase.On || kills <= 0)
        {
            return;
        }

        Kills += kills;
        Revision++;
        if (FirstKillUtc is null)
        {
            FirstKillUtc = utc;
            log.Info(AutopilotScenario.LogCategory, $"{Prefix}first kill there: its fight time runs from now");
        }
    }

    /// <summary>Adds <paramref name="seconds"/> of fight on its ground, while on and after the first kill there; finite and positive only.</summary>
    public void Fought(double seconds)
    {
        if (Phase != LeasePhase.On || FirstKillUtc is null || !double.IsFinite(seconds) || seconds <= 0)
        {
            return;
        }

        var step = InstructionLimits.LeaseProgressStep.TotalSeconds;
        var before = Math.Floor(FightSeconds / step);
        FightSeconds += seconds;
        if (Math.Floor(FightSeconds / step) > before)
        {
            Revision++;
        }
    }

    /// <summary>True when its end is met; <paramref name="evidence"/> says what was read either way (the running detail and the end's).</summary>
    /// <param name="level">Her level (PropertyInt 25).</param>
    /// <param name="held">How many of a weenie she holds.</param>
    /// <param name="evidence">The read, in words.</param>
    /// <param name="tapersUnder">Her settings file's <c>taper_trip_under</c> (<see cref="Contracts.TaperFigures.TripUnder"/>); the file's default when null.</param>
    public bool Met(int level, Func<uint, int> held, out string evidence, int? tapersUnder = null)
    {
        ArgumentNullException.ThrowIfNull(held);
        var c = CultureInfo.InvariantCulture;
        var tripUnder = tapersUnder ?? AutopilotSettings.DefaultTaperTripUnder;
        switch (Until.Kind)
        {
            case HuntUntilKind.Kills:
                evidence = string.Create(c, $"kills {Kills} of {Until.N}");
                return Kills >= Until.N;
            case HuntUntilKind.Minutes:
                var of = (long)Until.N * 60;
                evidence = string.Create(c, $"fight {Math.Floor(FightSeconds):0} s of {of} s from the first kill");
                return FirstKillUtc is not null && FightSeconds >= of;
            case HuntUntilKind.Level:
                evidence = string.Create(c, $"level {level} of {Until.N} (PropertyInt 25)");
                return level >= Until.N;
            case HuntUntilKind.Item when Until.Wcid is { } wcid:
                var count = held(wcid);
                evidence = string.Create(c, $"held {count} of {Until.N} of {wcid}");
                return count >= Until.N;
            case HuntUntilKind.Tapers:
                var tapers = held(FociComponents.PrismaticTaperWcid);
                if (_tapersLow is null && FoughtThere && tapers < tripUnder)
                {
                    _tapersLow = tapers;
                    Revision++;
                }

                evidence = _tapersLow is not { } low
                    ? string.Create(c, $"held {tapers} Prismatic Tapers (the end: under {tripUnder} once she has fought there)")
                    : low == tapers
                        ? string.Create(c, $"held {tapers} Prismatic Tapers, under {tripUnder}")
                        : string.Create(c, $"held {low} Prismatic Tapers on its ground, under {tripUnder} (now {tapers})");
                return _tapersLow is not null;
            case HuntUntilKind.Rating:
                evidence = "her own switch: it lasts while the rating picks this ground by its margin, weighed again at each buff cycle";
                return false;
            default:
                evidence = $"TODO(m7-s6-hunt-until): the end {Until.Kind} has no read";
                return false;
        }
    }

    /// <summary>
    /// Its ground failed her by <paramref name="kind"/> (<see cref="GroundFailure"/>), or she died: counts one try, logged once. True when no try is left (the failure was the <see cref="Tries"/>th, or an end is asked already), so the caller
    /// asks its end by name; false when tries remain, and the lease goes on: she goes home alive and back to its ground. A failure after the last try, or once it ended, is not counted.
    /// </summary>
    /// <param name="kind">The failure's token (<see cref="GroundFailures.Token"/>).</param>
    /// <param name="log">The log.</param>
    public bool TryFailed(string kind, ILogSink log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        ArgumentNullException.ThrowIfNull(log);
        if (Phase == LeasePhase.Ended || EndAsked is not null || TriesLeft == 0)
        {
            return true;
        }

        FailedTries++;
        Revision++;
        log.Warn(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"{Prefix}try {FailedTries} of {Tries} failed ({kind})"));
        return TriesLeft == 0;
    }

    /// <summary>Notes a risk it runs past (<c>&lt;token&gt;: &lt;detail&gt;</c>); true when the token is new or its detail changed, so the caller logs it. Ignored once it ended.</summary>
    public bool Warn(string warning)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(warning);
        if (Phase == LeasePhase.Ended)
        {
            return false;
        }

        var token = TokenOf(warning);
        var at = _warnings.FindIndex(w => TokenOf(w) == token);
        if (at >= 0 && _warnings[at] == warning)
        {
            return false;
        }

        if (at >= 0)
        {
            _warnings[at] = warning;
        }
        else
        {
            _warnings.Add(warning);
        }

        Revision++;
        return true;
    }

    /// <summary>Asks its end by <paramref name="name"/>, made at the next lull; the first ask is kept. Ignored once it ended.</summary>
    /// <param name="name">The end's name (<c>cancelled:at-lull</c>, <c>expired</c>).</param>
    /// <param name="why">Why, in words.</param>
    public void AskEnd(string name, string why)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (Phase == LeasePhase.Ended || EndAsked is not null)
        {
            return;
        }

        (EndAsked, EndAskedWhy) = (name, why);
        Revision++;
    }

    /// <summary>Ends it by <paramref name="outcome"/> (logged); the first end is kept.</summary>
    /// <param name="outcome">The end's name.</param>
    /// <param name="detail">The end in words.</param>
    /// <param name="log">The log.</param>
    public void End(string outcome, string detail, ILogSink log)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        ArgumentNullException.ThrowIfNull(log);
        if (Phase == LeasePhase.Ended)
        {
            return;
        }

        (Phase, Outcome, OutcomeDetail) = (LeasePhase.Ended, outcome, detail);
        Revision++;
        log.Info(AutopilotScenario.LogCategory, string.Create(CultureInfo.InvariantCulture, $"{Prefix}lease end: {outcome}: {detail} (kills={Kills}, fight_s={FightSeconds:0}); her own rung next, through a normal rung change"));
    }

    private static string TokenOf(string warning)
    {
        var at = warning.IndexOf(": ", StringComparison.Ordinal);
        return at < 0 ? warning : warning[..at];
    }
}

/// <summary>
/// The process's ordered hunt, one at a time. One object a process, as <see cref="ApproachHolds"/>: every run's options are copies of the parsed ones, so the lease outlives the rung moves and the host's restarts it causes. The
/// scenario's take arms it, the rung asks read <see cref="Steering"/>, and the runner reads its end and clears it.
/// </summary>
public sealed class OrderLeases
{
    private OrderedHunt? _steering;
    private string? _clearedGround; // the cleared lease's ground, until she leaves it or another is armed
    private HuntLease? _left; // the ended lease whose ground she has left

    /// <summary>The lease: armed, on, or ended and not yet cleared; null when none.</summary>
    public HuntLease? Current { get; private set; }

    /// <summary>What the rung asks carry while <see cref="Current"/> steers; null once it ended.</summary>
    public OrderedHunt? Steering => Current is { Steers: true } ? _steering : null;

    /// <summary>
    /// The ground of the last lease that ended, until she leaves it (<see cref="Left"/>) or another is armed; null when none. A run on it after the end moves from it by the lease's rung change back, a hand-back after a stop among
    /// them: <see cref="Clear"/> keeps it, since a new run's scenario knows nothing of an end the run before it saw.
    /// </summary>
    public string? EndedGround => Current is { Steers: false } ended ? (ReferenceEquals(ended, _left) ? null : ended.Ground) : _clearedGround;

    /// <summary>Arms <paramref name="lease"/>; an <see cref="InvalidOperationException"/> while another still steers.</summary>
    public void Arm(HuntLease lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        if (Current is { Steers: true } live)
        {
            throw new InvalidOperationException($"the hunt {live.Id} on {live.Ground} still steers; one lease at a time");
        }

        (Current, _steering, _clearedGround, _left) = (lease, new OrderedHunt(lease.Id, lease.Ground, lease.Until.Kind == HuntUntilKind.Rating), null, null);
    }

    /// <summary>Her rung change back from <paramref name="ground"/> is made: from now on it is no ended lease's ground.</summary>
    public void Left(string ground)
    {
        if (Current is { Steers: false } ended && string.Equals(ended.Ground, ground, StringComparison.Ordinal))
        {
            _left = ended;
        }

        if (string.Equals(_clearedGround, ground, StringComparison.Ordinal))
        {
            _clearedGround = null;
        }
    }

    /// <summary>A stop: ends the lease that steers now by <paramref name="outcome"/> and returns it; null when none steers.</summary>
    /// <param name="outcome">The end's name.</param>
    /// <param name="why">Why, in words.</param>
    /// <param name="log">The log.</param>
    public HuntLease? Drop(string outcome, string why, ILogSink log)
    {
        if (Current is not { Steers: true } lease)
        {
            return null;
        }

        lease.End(outcome, why, log);
        return lease;
    }

    /// <summary>
    /// True when the lease that steers is her own switch by the rating and a hunt with the end <paramref name="until"/> is an order's: her switch ends here (<c>cancelled:hunt-order</c>) and is forgotten, so the order's
    /// lease is armed in its place. An order outranks her own pick.
    /// </summary>
    public bool YieldsTo(HuntUntil until, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(until);
        if (Current is not { Steers: true, Until.Kind: HuntUntilKind.Rating } || until.Kind == HuntUntilKind.Rating)
        {
            return false;
        }

        Drop("cancelled:hunt-order", "an ordered hunt takes the place of her own switch", log);
        Clear();
        return true;
    }

    /// <summary>Forgets the lease, once the runner has read its end; its ground stays <see cref="EndedGround"/>.</summary>
    public void Clear() => (_clearedGround, Current, _steering, _left) = (EndedGround, null, null, null);
}

/// <summary>The ordered hunt a rung ask carries (<see cref="RungAsk.Ordered"/>).</summary>
/// <param name="Id">The order's id.</param>
/// <param name="Ground">The ground's key.</param>
/// <param name="Self">True for her own switch by the rating: the holds that bind her own rung bind it (<see cref="RungOwner.SelfSwitchHeldBy"/>). An order runs past them.</param>
public sealed record OrderedHunt(string Id, string Ground, bool Self = false);
