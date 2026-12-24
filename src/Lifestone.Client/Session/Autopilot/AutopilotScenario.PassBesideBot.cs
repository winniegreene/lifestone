using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The owner's ruling that she casts her own buffs while the bot casts (docs/autopilot-rules.md): the autopilot is the one owner of her pass, and the buff bot's stop asks it
/// for the pass to run during the round (<see cref="IPassBesideBot"/>, <see cref="JourneyFacts.PassBesideBot"/>), wherever the stop runs. Check, act, check:
/// <list type="bullet">
/// <item><b>Check before</b>: the lines a home pass begun now would cast, by its own choice and start margin (<see cref="BuffCycle.PassCastsNow(double, List{string}, double)"/>), less the round's lines. None: no pass, by name.
/// A count in doubt runs the pass, which reads its own lines.</item>
/// <item><b>Act</b>: the home pass (<see cref="BuffSpec"/>) with <see cref="StationSpec.BesideBot"/> set to the word, so the round's lines are neither cast nor read by it; the stop steps it each frame of the round.</item>
/// <item><b>Check after</b>: the pass's verdict and the round's; with both ok, the pass is the trip's whole pass, recorded as the home pass's end records it.</item>
/// </list>
/// Sprint 15 (cache/m6/sprint/run15/step3-levelup.log): the round stood her 99 s (06:49:50.087 told, 06:51:28.970 the 28th line), and her pass after it took 60 s (12:09:58.351 to 12:10:57.995).
/// </summary>
public sealed partial class AutopilotScenario
{
    private readonly List<string> _besideCasts = [];

    /// <summary>The owner of her pass as the bot's stop asks it (a private seam: the autopilot's own members stay private).</summary>
    private sealed class BesideBot(AutopilotScenario autopilot) : IPassBesideBot
    {
        public double LimitSeconds => BuffSpec.ExpectedSeconds;

        public IStationRun? Begin(IGameSessionView session, BuffBotProfile profile) => autopilot.PassBesideBotBegin(session, profile);

        public void Ended(IGameSessionView session, bool passOk, bool roundLanded, string fields) => autopilot.PassBesideBotEnded(session, passOk, roundLanded, fields);
    }

    private IStationRun? PassBesideBotBegin(IGameSessionView session, BuffBotProfile profile)
    {
        var c = CultureInfo.InvariantCulture;
        var casts = BesideCasts(session, profile);
        var read = casts < 0
            ? "the lines a pass begun now would cast cannot be read (a school's skill unread, or the armour memory not seeded): the pass reads them itself"
            : string.Create(c, $"a pass begun now would cast {casts} line(s) outside the round{(casts > 0 ? " (" + string.Join(", ", _besideCasts) + ")" : string.Empty)}");
        _log.Info(LogCategory, string.Create(c, $"pass beside the bot: check before (m6-pass-beside-bot): {read}; the round casts the {profile.Lines.Count} lines of '{profile.Key}'; {ManaWords(session)}"));
        if (casts == 0)
        {
            var reads = BuffReads(session);
            var why = NoCastWhy(reads, LeaveRound([.. reads.DueNames], profile) > 0, "nothing of hers outside the round is due");
            _log.Info(LogCategory, $"pass beside the bot: act: none: {why}, so she waits for the round");
            return null;
        }

        var spec = BuffSpec with { BesideBot = profile.Key };
        var run = _factory.Create(spec).Start(_context);
        _log.Info(LogCategory, "pass beside the bot: act: her home pass runs during the round, where she stands; the round's lines are left to it");
        return run;
    }

    /// <summary>The lines a home pass begun now would cast, less the round's (into <see cref="_besideCasts"/>); -1 when the count is in doubt.</summary>
    private int BesideCasts(IGameSessionView session, BuffBotProfile profile)
    {
        _buffOptions ??= _options.Buff ?? new BuffOptions();
        var margin = _buffOptions.StartPassMarginSeconds; // the home station's start pass margin, as JourneyStations sets it for StartPassArgument
        if (BuffReads(session).PassCastsNow(_clock, _besideCasts, margin) < 0)
        {
            return -1;
        }

        return LeaveRound(_besideCasts, profile);
    }

    /// <summary>Takes the round's lines out of <paramref name="casts"/> (a pass's line names) and returns how many are left: hers to cast beside the round.</summary>
    /// <param name="casts">The line names a pass would cast.</param>
    /// <param name="profile">The profile the bot was told.</param>
    internal static int LeaveRound(List<string> casts, BuffBotProfile profile)
    {
        casts.RemoveAll(name => profile.Lines.Any(l => string.Equals(l.Line, name, StringComparison.Ordinal)));
        return casts.Count;
    }

    private void PassBesideBotEnded(IGameSessionView session, bool passOk, bool roundLanded, string fields)
    {
        var c = CultureInfo.InvariantCulture;
        var line = string.Create(c, $"pass beside the bot: check after (m6-pass-beside-bot): the pass ended ok={(passOk ? "yes" : "no")}, the round landed={(roundLanded ? "yes" : "no")}; {ManaWords(session)} ({fields})");
        if (!passOk || !roundLanded)
        {
            _log.Warn(LogCategory, line + ": not the trip's whole pass; the pass after the stop casts what is due");
            return;
        }

        _log.Info(LogCategory, line);
        _passEndedAt = _clock; // as the home pass's end: the hand-over's pass
        _passBookAny = session.State.Self.Spellbook.Count;
        CasterAuraMemory.Shared.Clear(); // M6 14 (m6-caster): a pass ended: a swap's owed aura lines stood on it
        if (_rung is not null)
        {
            _passBook = session.State.Self.Spellbook.Count; // M6 7 AO: the book this pass stood on
            _log.Info(LogCategory, string.Create(c, $"ladder: pass: check after: a whole pass ended beside the bot on a book of {_passBook} spells"));
        }
    }
}
