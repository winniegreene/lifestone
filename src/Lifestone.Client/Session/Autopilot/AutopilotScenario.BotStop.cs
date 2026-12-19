using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The autopilot's part in the stop at the buff bot (<see cref="IBotStopOwner"/>, <see cref="JourneyFacts.BotStopOwner"/>; docs/session.md sections 69 and 201): her own pass after a failed stop, the bot's lines as her pass knows
/// them, and the stop for the fee's scarabs (<see cref="BuffBotFee"/>), made through the autopilot's station factory and shown on the HUD. The home arrow's pass after a failed stop reads the same lines as its check after.
/// </summary>
public sealed partial class AutopilotScenario
{
    /// <summary>The stop for the buff bot's fee: the buy-trip in its fee mode (<see cref="BuyTripStation.FeeArgument"/>), the buy-trip's own limit.</summary>
    public static StationSpec FeeTripSpec { get; } = new(BuyTripStation.StationName, StationKinds.BuyTrip, null, 900, new Dictionary<string, string>(StringComparer.Ordinal) { [BuyTripStation.FeeArgument] = "on" });

    private readonly List<BuffCycle.LineState> _botLineStates = [];
    private readonly List<string> _botLineCasts = [];
    private int _botFallbackPass; // the home arrow's passes after a failed stop: 0 none, 1 the pass, 2 its recovery

    /// <summary>The owner as the bot's stop asks it (a private seam: the autopilot's own members stay private).</summary>
    private sealed class BotStop(AutopilotScenario autopilot) : IBotStopOwner
    {
        /// <summary>The home arrow's own bounds: the keeper's vitals pass (<see cref="JourneyScenario.VitalsTimeoutSeconds"/>), then a climber's pass, which waits for mana up to the ladder's named limit (<see cref="AutopilotWatchdogs.ClimberPassSeconds"/>).</summary>
        public double LimitSeconds => JourneyScenario.VitalsTimeoutSeconds + AutopilotWatchdogs.ClimberPassSeconds(LadderLoader.WarMage.Vitals);

        public void ReportAttempt(IGameSessionView session, bool landed, bool retrying) =>
            autopilot.RecordBotAttempt(session, landed, retrying);

        public IStationRun? OwnPass(IGameSessionView session, BuffBotProfile profile) => autopilot.OwnPassAfterFailedStop(session, profile);

        public BotLinesRead ReadBotLines(IGameSessionView session, BuffBotProfile profile) => autopilot.ReadBotLines(session, profile);

        public BotLinesRead ReadOwnLines(IGameSessionView session) => autopilot.ReadPassLines(session, static _ => true, 0);

        public IStationRun? OwnPassBeforeOutfit(IGameSessionView session) => autopilot.OwnPassHere(session, "before her outfit is judged", autopilot.ReadPassLines(session, static _ => true, 0).Down);

        public IStationRun? FeeStop(IGameSessionView session, FeeStopAsk ask) => autopilot.FeeStopBegin(ask);

        public void FeeStopEnded(IGameSessionView session, bool ok, string fields) => autopilot.FeeStopEnd(ok, fields);
    }

    /// <summary>
    /// Her whole home pass (<see cref="BuffSpec"/>) after a failed stop, the bot's lines she knows among its own, as the home arrow runs it: the keeper's vitals pass to the station's needs first (its mana rule,
    /// <c>HomePassManaNeed</c>), then the pass; null when the read says nothing of hers is due.
    /// </summary>
    private IStationRun? OwnPassAfterFailedStop(IGameSessionView session, BuffBotProfile profile) => OwnPassHere(session, "after the failed stop", null, ReadBotLines(session, profile).Words() + ") (m6-bot-fail-own-pass");

    /// <summary>Her whole home pass where she stands, as <see cref="OwnPassAfterFailedStop"/> runs it, for <paramref name="when"/> (the log's words); null when nothing of hers is due.</summary>
    private IStationRun? OwnPassHere(IGameSessionView session, string when, IReadOnlyList<string>? down, string? read = null)
    {
        read ??= down is { Count: > 0 } ? "down: " + string.Join(", ", down) : "no line of hers is down";
        _buffOptions ??= _options.Buff ?? new BuffOptions();
        var casts = BuffReads(session).PassCastsNow(_clock, _botLineCasts, _buffOptions.StartPassMarginSeconds);
        if (casts == 0)
        {
            _log.Info(LogCategory, $"buff bot: her own pass {when}: none: nothing of hers is due ({read})");
            return null;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"buff bot: her own pass {when}: act: the keeper's vitals pass, then her home pass, where she stands ({(casts < 0 ? "the lines it casts are read by the pass itself" : casts.ToString(CultureInfo.InvariantCulture) + " line(s): " + string.Join(", ", _botLineCasts))}) (m6-bot-fail-own-pass)"));
        var station = _factory.Create(BuffSpec);
        var needs = HomePassManaNeed(AutopilotState.Buff, BuffSpec, BuffSpec.NeedsOverride ?? station.Needs);
        return new KeeperThenPass(_context.Keeper, new VitalsNeeds((int)Math.Ceiling(needs.MinHealthPercent), (int)Math.Ceiling(needs.MinStaminaPercent), (int)Math.Ceiling(needs.MinManaPercent)), () => station.Start(_context));
    }

    /// <summary>The keeper's vitals pass to <paramref name="needs"/> (bounded by <see cref="JourneyScenario.VitalsTimeoutSeconds"/>; blocked or past it fails by name), then the pass <paramref name="pass"/> makes.</summary>
    private sealed class KeeperThenPass(VitalsKeeper? keeper, VitalsNeeds needs, Func<IStationRun> pass) : IStationRun, IDisposable
    {
        private IStationRun? _pass;
        private double _vitalsFrom = double.NaN;
        private string? _failure;
        private string _vitals = "none";

        public string Name => "buff";

        public string Stage => _pass?.Stage ?? "vitals";

        public string? Failure => _failure ?? _pass?.Failure;

        public double? WhereMaxMetres => _pass?.WhereMaxMetres;

        public long Unmatched => _pass?.Unmatched ?? 0;

        public bool Ok => _failure is null && _pass is { Ok: true };

        public ScenarioStatus Step(IGameSessionView session, double now)
        {
            if (_pass is null)
            {
                if (_failure is not null)
                {
                    return ScenarioStatus.Failed;
                }

                if (keeper is not null && _vitals != "ready")
                {
                    if (double.IsNaN(_vitalsFrom))
                    {
                        _vitalsFrom = session.Clock.Now;
                        _vitals = keeper.NeedsFor(needs) ? "ready" : "working";
                    }

                    if (_vitals != "ready")
                    {
                        switch (keeper.Step(now))
                        {
                            case VitalsKeeperState.Ready:
                                _vitals = "ready";
                                break;
                            case VitalsKeeperState.Blocked:
                                _failure = "vitals: the keeper is blocked before her pass: " + (keeper.Why ?? "blocked");
                                return ScenarioStatus.Failed;
                            default:
                                if (session.Clock.Now - _vitalsFrom > JourneyScenario.VitalsTimeoutSeconds)
                                {
                                    _failure = string.Create(CultureInfo.InvariantCulture, $"vitals: the keeper's pass before her pass took over {JourneyScenario.VitalsTimeoutSeconds:0} s");
                                    return ScenarioStatus.Failed;
                                }

                                return ScenarioStatus.Running;
                        }
                    }
                }

                _pass = pass();
            }

            return _pass.Step(session, now);
        }

        public string VerdictFields() => "vitals=" + _vitals + (_pass is null ? string.Empty : " " + _pass.VerdictFields());

        public void Dispose() => (_pass as IDisposable)?.Dispose();
    }

    /// <summary>
    /// The bot's lines as her own pass knows them: each line of <paramref name="profile"/> her pass wants (her book holds a level, its school trained) is up while a buff of the line stands (<see cref="BuffCycle.ReadLines"/>), down
    /// when the pass would cast it now (<see cref="BuffCycle.PassCastsNow(double, List{string}, double)"/>), and known with no level otherwise. Unread when the pass's own read is in doubt.
    /// </summary>
    private BotLinesRead ReadBotLines(IGameSessionView session, BuffBotProfile profile) => ReadPassLines(session, name => BuffBotCover.Covers(profile, name), profile.Lines.Count);

    /// <summary>The lines of her pass that <paramref name="covers"/> takes, as <see cref="ReadBotLines"/> splits them; <paramref name="of"/> is the count they are lines of (0: her own, none of them another's).</summary>
    private BotLinesRead ReadPassLines(IGameSessionView session, Func<string, bool> covers, int of)
    {
        _buffOptions ??= _options.Buff ?? new BuffOptions();
        var cycle = BuffReads(session);
        var now = session.Clock.Now;
        if (cycle.PassCastsNow(now, _botLineCasts, _buffOptions.StartPassMarginSeconds) < 0)
        {
            return BotLinesRead.None;
        }

        cycle.ReadLines(now, _botLineStates);
        var ledger = ArmourBuffLedger.For(session.State);
        List<string> up = [], down = [], none = [], left = [];
        foreach (var line in _botLineStates)
        {
            if (!covers(line.Line.Name))
            {
                continue;
            }

            var waits = ledger.LeftAtLimit(line.Line.Name, now); // as PassLinesDown counts them: a line the last pass left at its mana limit is never a stop (M6 7 AN)
            (line.Active ? up : waits ? left : _botLineCasts.Contains(line.Line.Name) ? down : none).Add(line.Line.Name);
        }

        return new BotLinesRead(up, down, none, Math.Max(0, of - up.Count - down.Count - none.Count - left.Count), LeftAtLimit: left);
    }

    /// <summary>The fee's stop begins: the HUD says so, then the factory makes the buy-trip in its fee mode; null, by name, when the factory makes none.</summary>
    private IStationRun? FeeStopBegin(FeeStopAsk ask)
    {
        IStation station;
        try
        {
            station = _factory.Create(FeeTripSpec);
        }
        catch (Exception e) when (e is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            _log.Warn(LogCategory, $"buff bot: the stop for the fee's {ask.Ware}: the host's station catalog makes no {FeeTripSpec.Name} station ({e.Message}): none is made");
            return null;
        }

        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"buff bot: the stop for the fee's {ask.Ware}: {ask.Held} held, the trip line {ask.TripUnder}: the buy-trip to {ask.Town} (the owner's ruling of 2026-11-23)"));
        NotePlain(_state, _state, "the stop for the fee's scarabs", ask);
        return station.Start(_context);
    }

    /// <summary>The fee's stop ended: logged, and the HUD goes back to the station's own words.</summary>
    private void FeeStopEnd(bool ok, string fields)
    {
        _log.Info(LogCategory, $"buff bot: the stop for the fee's scarabs ended ok={(ok ? "yes" : "no")}: {fields}");
        _tally.Bought += Int(fields, "bought");
        NotePlain(_state, _state, "the stop for the fee's scarabs ended", story: false);
    }

    /// <summary>Begins her own whole pass after a failed bot stop. The count is set after the run begins, because a run of another state clears it.</summary>
    private ScenarioStatus BotFallbackPass(int pass, string why)
    {
        var run = BeginRun(AutopilotState.Buff, BuffSpec, why);
        _botFallbackPass = pass; // the pass's end reads the bot's lines she knows (BotFallbackCheckAfter)
        return run;
    }

    /// <summary>
    /// The home arrow's check after her pass that followed a failed stop: the bot's lines as her pass knows them. A line she knows still down gets one named recovery (the pass again); still down after it, she goes on
    /// without them, warned by name (<see cref="BotFallbackShort"/>) with the story's sentence. Null: the pass's end goes on.
    /// </summary>
    /// <param name="pass">The pass that ended: 1 the pass after the failed stop, 2 its recovery, 0 none (the flag is taken and cleared at every end of a buff station, so it never reaches a later pass).</param>
    private ScenarioStatus? BotFallbackCheckAfter(int pass)
    {
        if (pass == 0 || _session is not { } session)
        {
            return null;
        }

        var read = ReadBotLines(session, BotProfile);
        _log.Info(LogCategory, $"buff bot: her own pass after the failed stop: check after: {read.Words()} (m6-bot-fail-own-pass)");
        if (read.Unread || read.Down.Count == 0)
        {
            return null;
        }

        if (pass == 1)
        {
            _log.Warn(LogCategory, $"buff bot: her own pass after the failed stop: recovery=pass-again: still down: {string.Join(", ", read.Down)} (m6-bot-fail-own-pass)");
            return BotFallbackPass(2, "home: recovery=pass-again: a line of the bot's she knows is still down after her own pass");
        }

        // docs/autopilot-rules.md, "A run never ends for doing badly": she goes on without them, by name; the bot's stop is asked again at her next time home and her own pass recasts each line by its own rules.
        _log.Warn(LogCategory, $"buff bot: her own pass after the failed stop: {BotFallbackShort}: the buff bot's stop failed and her own pass, run twice, left the lines she knows down: {string.Join(", ", read.Down)}: no stop, she goes on without them; the bot's stop is tried again at her next time home and her pass recasts them by its own rules (m6-bot-fail-own-pass)");
        _story.Add(_clock, AutopilotPlain.GoesOnWithout(read.Down));
        return null;
    }

    /// <summary>The name of her going on with lines of the bot's she knows still down after her own pass ran twice.</summary>
    public const string BotFallbackShort = "bot-fallback-short";
}
