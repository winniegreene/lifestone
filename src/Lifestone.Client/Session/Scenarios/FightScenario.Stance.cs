using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// M6 sprint (run 6, 2026-11-19 21:14:45 to 21:19 UTC): an on-the-spot scroll read (<see cref="ReadStep"/>) left her in peace: ACE puts a reader in NonCombat before the read (<c>Scroll.ActOnUse</c>, Scroll.cs 66-72 @95ef426d), and
/// nothing asked the magic stance again. Every bolt after it was refused by the stance guard (<see cref="ActionReason.NotInMagicStance"/>) and the fight decided again in the next frame: 5,016 refusals in four minutes, about 80 a
/// second, while a Drudge Skulker hit her. Now one rule owns the stance in a fight: a read's end, and a cast refused for the stance, ask the magic stance (check before: not in it already; act: <c>SetCombatMode</c> Magic; check after:
/// the mode the server answered); while that ask is in flight, and for <see cref="StanceGapSeconds"/> after it, the fight casts nothing (<see cref="StanceHold"/>), so a stance that does not land is asked again at that pace, never every frame.
/// </summary>
public sealed partial class FightScenario
{
    /// <summary>The longest wait for the stance's answer before the hold lets the fight go on (Lifestone's own: ACE answers a mode change in tens of milliseconds live).</summary>
    private const double StanceAskSeconds = 5;

    /// <summary>The least time between two asks of the stance (Lifestone's own): the bound on how often a stance that does not land is asked.</summary>
    private const double StanceGapSeconds = 2;

    private ActionHandle? _stanceAsk;
    private double _stanceAskAt = double.NegativeInfinity;

    /// <summary>The stance asks this fight made (a read's end, or a cast refused for the stance).</summary>
    public int StanceAsks { get; private set; }

    /// <summary>The stance the character fights in, by its role (<see cref="RoleHands.FightMode"/>).</summary>
    private static CombatMode FightStance(IGameSessionView session) => RoleHands.FightMode(session.State.Policy.Role);

    /// <summary>True while the character stands in <see cref="FightStance"/>.</summary>
    private static bool InFightStance(IGameSessionView session) => session.State.Self.Qualities.CombatMode == (int)FightStance(session);

    private static string StanceWord(IGameSessionView session) => FightStance(session) == CombatMode.Melee ? "melee" : "magic";

    /// <summary>Asks <see cref="FightStance"/> when the character is not in it and no ask is in flight; <paramref name="why"/> names the cause in the line.</summary>
    private void AskFightStance(IGameSessionView session, double clock, string why)
    {
        var mode = session.State.Self.Qualities.CombatMode;
        if (_stanceAsk is not null || InFightStance(session) || clock - _stanceAskAt < StanceGapSeconds)
        {
            return;
        }

        StanceAsks++;
        _stanceAskAt = clock;
        _stanceAsk = session.Actions.SetCombatMode(FightStance(session), ActionSource.Automation);
        var stance = StanceWord(session);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"stance: check before: the mode is {mode}, not {stance} ({why}); act: the {stance} stance is asked (ask {StanceAsks} of this fight); the {(Swings(session) ? "swings" : "casts")} wait for its answer (m6-stance-after-read)"));
    }

    /// <summary>The casts of every path that ended refused for the stance and asked it again (<see cref="StanceRefused"/>), and the buff lines whose recast asked it first (<see cref="RefreshNeedsStance"/>).</summary>
    public int StanceRefusals { get; private set; }

    /// <summary>
    /// M6 sprint (<c>m6-stance-every-cast</c>, <c>docs/session.md</c> section 152): true when the cast that just ended was refused by the stance guard (<see cref="CastEnd.Refused"/> with <see cref="ActionReason.NotInMagicStance"/>:
    /// nothing was sent and nothing was spent). Check before: that refusal, named with the path's cast (<paramref name="what"/>). Act: the magic stance is asked (<see cref="AskFightStance"/>; an ask in flight is not sent twice). The
    /// caller then counts no miss, no refusal, no set-aside and no try, and goes back to the choice, where <see cref="StanceHold"/> holds every cast until the answer and writes the check after. Every cast path of the fight asks it:
    /// the bolt, the dance, the refill, the drains and heals, the stamina drain and the opener.
    /// </summary>
    private bool StanceRefused(IGameSessionView session, double clock, CastEnd end, ActionOutcome? last, string what)
    {
        if (end != CastEnd.Refused || last is not { Reason: ActionReason.NotInMagicStance })
        {
            return false;
        }

        StanceRefusals++;
        AskFightStance(session, clock, what + " was refused for the stance; no refusal is counted for it");
        _phase = Phase.Choose;
        return true;
    }

    /// <summary>
    /// M6 sprint (<c>m6-stance-every-cast</c>; run 6, <c>cache/m6/sprint/run6/one-window.log</c>, 2026-11-19 23:43:57 UTC: a scroll read at 23:43:55 put her in peace, the refresh's pass for Spirit Drinker, 28 s left, did not
    /// start ("the player is not in the magic combat mode"), the line was blocked <see cref="RefreshRetrySeconds"/> as a try, and it ran out at 23:44:24: a 182 s forced trip). Check before a line's pass: the mode. Not magic: the
    /// stance is asked (act, <see cref="AskFightStance"/>), the line is held for it by name (no try counted, no block), and true is returned; the decision after the stance's answer starts the pass (the check after:
    /// <see cref="StanceHold"/>'s line, then the pass's start line says the stance came back).
    /// </summary>
    private bool RefreshNeedsStance(IGameSessionView session, double clock, string name)
    {
        var mode = session.State.Self.Qualities.CombatMode;
        if (mode == CombatModes.Magic)
        {
            return false;
        }

        if (_refreshStanceFor is null)
        {
            StanceRefusals++;
        }

        _refreshStanceFor = name;
        Hold(clock, name, "stance", string.Create(CultureInfo.InvariantCulture, $"{name} waits for the magic stance: check before its pass: the mode is {mode}, not magic (a scroll read or a peace order put her out of it); act: the stance is asked; no try is counted and the line is not blocked: the pass starts at the decision after the stance's answer (m6-stance-every-cast)"));
        AskFightStance(session, clock, "the refresh of " + name + " needs it: a pass cast out of the magic stance is refused");
        return true;
    }

    private string? _refreshStanceFor; // the line whose pass waits for the stance (the start line's check after names it)

    /// <summary>
    /// True while a stance ask is in flight, or under <see cref="StanceGapSeconds"/> since it: the fight casts nothing. The ask's end is logged once (check after), when the fight next chooses a cast: run 6's first
    /// line read "15.5 s after the ask" for an answer the server gave in 0.8 s (2026-11-19 21:54:19 to 21:54:34 UTC, a 17 s walk between), so the line says what its number measures.
    /// </summary>
    private bool StanceHold(IGameSessionView session, double clock)
    {
        if (_stanceAsk is { } ask)
        {
            if (ask.Outcome is null && clock - _stanceAskAt < StanceAskSeconds)
            {
                return true;
            }

            _stanceAsk = null;
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"stance: check after: {(ask.Outcome is { } outcome ? outcome.Kind.ToString() : "no answer in " + StanceAskSeconds.ToString("0", CultureInfo.InvariantCulture) + " s")}; the mode is {session.State.Self.Qualities.CombatMode}, read when the fight next chose a cast, {clock - _stanceAskAt:0.0} s after the ask (a walk or a loot between them counts; the server's answer time is the SetCombatMode action line's ms) (m6-stance-after-read)"));
        }

        return clock - _stanceAskAt < StanceGapSeconds && !InFightStance(session);
    }
}
