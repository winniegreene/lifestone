using System.Globalization;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The dial's side of the HUD's plain words (docs/session.md section 212): the story it keeps across scenarios, what comes next, her supplies and how the run is going. Every number is read from what the deciding code judged
/// (the trip trigger's due trip, the reading twin's outlook of each stock line, the scenario's timers): nothing here works a threshold out again.
/// </summary>
public sealed partial class AutopilotHostLogic
{
    private readonly AutopilotStory _story = new();
    private readonly SteerHistory _history = new();
    private SteerRunTally? _runTally;
    private int _storyLevel;

    /// <summary>The run's story, kept across the scenarios the dial installs (a rung move and a hand-back build new ones).</summary>
    public AutopilotStory Story => _story;

    /// <summary>The last 15 minutes of her stats, sampled every frame the dial runs with a session (the HUD's pace and status.json's <c>recent</c> read this one).</summary>
    public SteerHistory History => _history;

    /// <summary>What this game process did since the dial's first frame with a session (the HUD's kills and deaths and status.json's <c>run_tally</c> read this one); null before that frame.</summary>
    public SteerRunTally? RunTally => _runTally;

    /// <summary>
    /// Samples the history and feeds the run tally, once a frame: the dial's own frame and the steer desk's both call it, and a second call in a frame adds nothing (the history samples every
    /// <see cref="SteerHistory.SampleSeconds"/>; the tally sums rises only).
    /// </summary>
    /// <param name="session">The session.</param>
    internal void TickPace(IGameSessionView session)
    {
        var utc = session.Clock.Time.GetUtcNow();
        _runTally ??= new SteerRunTally(utc);
        _runTally.Observe(session, this, utc);
        _history.Tick(session, this, utc);
    }

    /// <summary>Read stock once for both sections. Only a hunt can call the field trips and upkeep.</summary>
    public IReadOnlyList<string> PlainNext(out IReadOnlyList<string>? supplies)
    {
        supplies = null;
        if (_mode != AutopilotMode.Running || _scenario is not { } scenario || _session is not { } session)
        {
            return [];
        }

        if (scenario.TimeLeft is <= 0)
        {
            return [AutopilotPlain.StopsIn(0)];
        }

        if (scenario.LevelStopPending)
        {
            return ["Level goal reached. Stopping at the next safe point."];
        }

        var hunting = scenario.Hunting;
        var trip = hunting || scenario.State == AutopilotState.Travel ? FreshTrip(scenario, session.Clock.Now) : null;
        var lines = new List<string>(6);
        if (scenario.FinishHoldPlain is { } hold)
        {
            lines.Add(hold);
        }

        var reader = ReadStock(session, out var latest);
        trip = CurrentTrip(trip, latest);
        if (reader is { OutlookCounted: true })
        {
            var stock = Outlooks(reader);
            long? coin = PurseView.Coin(session.State) is >= 0 and var cash ? cash : null;
            var taper = Array.FindIndex(stock, static o => o.Line.Wcid == FociComponents.PrismaticTaperWcid);
            supplies = reader.RemedyLines is { } remedies ? RemedySupplies(remedies, coin, reader.NoteFaces)
                : taper >= 0
                ? MageSupplies(stock[taper], scenario.CombatScarab(session.State), coin, reader.NoteFaces)
                : SuppliesOf(stock, Pack(session.State, reader), coin, scenario.TownStockNow, reader.NoteFaces);
        }

        if (hunting && trip is null && latest.IsTrip)
        {
            lines.Add(AutopilotPlain.TripDue(latest, default));
        }

        if (trip is { } due)
        {
            lines.Add(AutopilotPlain.TripDue(due.Verdict, HoldOf(due, scenario)));
        }

        var after = hunting ? scenario.TripAfterKills : 0;
        var kills = after > 0 ? scenario.CycleTally.Kills + FightKills() : 0;
        if (after > 0 && kills >= after)
        {
            lines.Add(AutopilotPlain.ForcedTripAfter(after, kills));
        }

        Timers(lines, scenario, trip?.Hold ?? TripHold.None);
        if (after > 0 && kills < after)
        {
            lines.Add(AutopilotPlain.ForcedTripAfter(after, kills));
        }

        var level = LevelOf(session);
        var stop = scenario.StopLevel;
        if (hunting && scenario.Rung is { MoveOn.Level: > 0 } rung && rung.MoveOn.Level > level && (stop <= 0 || rung.MoveOn.Level < stop))
        {
            lines.Add(AutopilotPlain.LeavesAt(AutopilotPlain.Place(scenario.GroundName), rung.MoveOn.Level));
        }

        if (stop > level && scenario.FinishHoldPlain is null)
        {
            lines.Add(AutopilotPlain.StopsAtLevel(stop));
        }

        return lines;
    }

    /// <summary>A held shortage is sampled less often than the HUD. Retain its hold only while the same supply still calls a trip.</summary>
    internal static TripCall? CurrentTrip(TripCall? trip, in LogisticsVerdict latest)
    {
        if (trip is not { Verdict: { Cause: LogisticsCause.StockLow, Line: { } item } } call)
        {
            return trip;
        }

        return latest is { Cause: LogisticsCause.StockLow, Line: { } line } && line.Wcid == item.Wcid
            ? call with { Verdict = latest } : null;
    }

    /// <summary>
    /// The trip the trigger found due at its latest check and did not call (<see cref="AutopilotScenario.TripNow"/>), while it stands: in the fight, while the check was at most two of the counters' checks ago (a
    /// sub-fight's own check does not clear it); on her way out, the hold the way out's check before found, which nothing asks again until the fight. Null otherwise.
    /// </summary>
    private static TripCall? FreshTrip(AutopilotScenario? scenario, double clock) => scenario is null ? null : StandingTrip(scenario.State, scenario.TripNow, clock);

    /// <summary>The rule of <see cref="FreshTrip"/> over the scenario's state and its recorded call.</summary>
    internal static TripCall? StandingTrip(AutopilotState state, TripCall? trip, double clock) => state switch
    {
        AutopilotState.Fight when trip is { } t && clock - t.At <= 2 * AutopilotScenario.CounterCheckSeconds => trip,
        AutopilotState.Travel => trip,
        _ => null,
    };

    /// <summary>What holds a due trip, with the numbers the scenario's own clock gives for it.</summary>
    private static PlainHold HoldOf(TripCall call, AutopilotScenario scenario) => call.Hold switch
    {
        TripHold.Stint => new(call.Hold, scenario.MinStintSeconds, scenario.StintLeftSeconds),
        TripHold.SaleFloor => new(call.Hold, scenario.MinSaleSeconds, scenario.SaleFloorLeftSeconds),
        TripHold.BotHour => new(call.Hold, Left: scenario.BotTripInSeconds),
        TripHold.Loop => new(call.Hold, Kills: scenario.TripLoopKillsLeft),
        TripHold.Lull => new(call.Hold, Left: scenario.TripRecallIn(call.Verdict)),
        _ => new(call.Hold),
    };

    private enum Deadline { Stop, Bot, Rebuff, Sale }

    private static void Timers(List<string> lines, AutopilotScenario scenario, TripHold held)
    {
        var hunting = scenario.Hunting;
        AddTimers(lines, scenario.TimeLeft,
            hunting && held != TripHold.BotHour ? scenario.BotTripInSeconds : null,
            hunting ? scenario.NextRebuffInSeconds : null,
            hunting ? scenario.HourTripInSeconds : null,
            hunting ? scenario.BotBuffLeft : null,
            scenario.RebuffWaits);
    }

    internal static void AddTimers(List<string> lines, double? limit, double? visit, double? refresh, double? sale, double? buffLeft, bool refreshWaits = false)
    {
        var stop = limit ?? double.PositiveInfinity;
        Span<(double At, Deadline Kind)> due = stackalloc (double, Deadline)[4];
        var n = 0;
        if (double.IsFinite(stop))
        {
            due[n++] = (stop, Deadline.Stop);
        }

        if (visit is { } bot && bot < stop)
        {
            due[n++] = (bot, Deadline.Bot);
        }

        if (refresh is { } rebuff && rebuff < stop)
        {
            due[n++] = (rebuff, Deadline.Rebuff);
        }

        if (sale is { } hour && hour < stop)
        {
            due[n++] = (hour, Deadline.Sale);
        }

        due[..n].Sort();
        foreach (var (at, kind) in due[..n])
        {
            lines.Add(kind switch
            {
                Deadline.Stop => AutopilotPlain.StopsIn(at),
                Deadline.Bot => AutopilotPlain.BotVisitIn(at, buffLeft),
                Deadline.Rebuff => AutopilotPlain.RebuffIn(at, refreshWaits),
                _ => AutopilotPlain.SaleTripIn(at),
            });
        }
    }

    /// <summary>What a character that heals with kits and drinks watches on the hunt: those and the purse.</summary>
    internal static IReadOnlyList<string> RemedySupplies(RemedyLines remedies, long? coin, long notes)
    {
        ArgumentNullException.ThrowIfNull(remedies);
        var lines = RemedyLines.Kinds.Select(k => AutopilotPlain.RemedyHeld(k, remedies.Amount(k), k == RemedyKind.Kit && remedies.Choice(k) is { TripUnder: > 0 } kit ? RemedyPick.KeptForFights(kit.Ware.Uses) : 0)).ToList();
        if (coin is { } cash)
        {
            lines.Add(AutopilotPlain.Pyreals(cash, notes));
        }

        return lines;
    }

    /// <summary>Only the three resources a mage watches on the hunt. Up next and the stock report still read every line.</summary>
    internal static IReadOnlyList<string> MageSupplies(StockOutlook taper, (string Name, int Held)? combat, long? coin, long notes)
    {
        var lines = new List<string>(3) { AutopilotPlain.StockHeld(taper) };
        if (combat is { } scarab)
        {
            var name = scarab.Held == 1 ? scarab.Name : AutopilotPlain.Plural(scarab.Name);
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{scarab.Held:N0} {name}."));
        }

        if (coin is { } cash)
        {
            lines.Add(AutopilotPlain.Pyreals(cash, notes));
        }

        return lines;
    }

    /// <summary>Keep the named supply and pack visible first. Put a blocked purchase beside the funds that can pay for it.</summary>
    internal static IReadOnlyList<string> SuppliesOf(IReadOnlyList<StockOutlook> stock, string? pack, long? coin, IReadOnlyList<TownStockVerdict>? town = null, long notes = 0)
    {
        ArgumentNullException.ThrowIfNull(stock);
        var lines = new List<string>(stock.Count + 3);
        var named = NamedLine(stock);
        var purse = coin is { } cash ? AutopilotPlain.Pyreals(cash, notes) : null;
        if (named >= 0)
        {
            lines.Add(AutopilotPlain.StockHeld(stock[named]));
            if (stock[named].Call == StockCall.HeldBack && purse is not null)
            {
                lines.Add(purse);
                purse = null;
            }
        }

        if (pack is not null)
        {
            lines.Add(pack);
        }

        var rest = new List<int>(stock.Count);
        for (var i = 0; i < stock.Count; i++)
        {
            var line = stock[i];
            if (i != named && line.Rule != StockRule.AccountOnly &&
                (line.Held > 0 || line.Under > 0 || line.Call != StockCall.None))
            {
                rest.Add(i);
            }
        }

        rest.Sort((a, b) => Used(stock[b]).CompareTo(Used(stock[a])) is var by and not 0 ? by : a.CompareTo(b));
        foreach (var i in rest)
        {
            if (stock[i].Call != StockCall.None)
            {
                lines.Add(AutopilotPlain.StockHeld(stock[i]));
            }
        }

        if (town is not null)
        {
            foreach (var v in town)
            {
                if (TownLow(v) && !InStock(stock, v.Line.Wcid) && AutopilotPlain.TownStockHeld(v) is { } line)
                {
                    lines.Add(line);
                }
            }
        }

        if (purse is not null)
        {
            lines.Add(purse);
        }

        foreach (var i in rest)
        {
            if (stock[i].Call == StockCall.None)
            {
                lines.Add(AutopilotPlain.StockHeld(stock[i]));
            }
        }

        if (town is not null)
        {
            foreach (var v in town)
            {
                if (!TownLow(v) && !InStock(stock, v.Line.Wcid) && AutopilotPlain.TownStockHeld(v) is { } line)
                {
                    lines.Add(line);
                }
            }
        }

        return lines;
    }

    internal static bool TownLow(TownStockVerdict v) => v.Held < v.Line.TripUnder && v.Kind is TownStockKind.HeldBack or TownStockKind.Failed or TownStockKind.Due;

    private static bool InStock(IReadOnlyList<StockOutlook> stock, uint wcid)
    {
        for (var i = 0; i < stock.Count; i++)
        {
            if (stock[i].Line.Wcid == wcid)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The supplies' pack line from the load and the lines the counters judge it by (<see cref="LootContext.Of"/>, <see cref="PackView.MainPackFree"/>), or null while her inventory is not known.</summary>
    private static string? Pack(GameState state, LogisticsCounters reader)
    {
        if (!state.Self.Inventory.IsKnown)
        {
            return null;
        }

        var load = LootContext.Of(state);
        return AutopilotPlain.PackLine(load.Burden, load.Capacity, reader.BurdenTripPercent, PackView.MainPackFree(state), reader.MinFreeSlots);
    }

    /// <summary>How the run is going, for the HUD's progress section: null before the dial's first frame with a session.</summary>
    /// <param name="session">The session.</param>
    internal HudProgress? PlainProgress(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_runTally is not { } tally)
        {
            return null;
        }

        var q = session.State.Self.Qualities;
        var level = LevelOf(session);
        var rates = _history.Rates();
        int? vitaePercent = null;
        long? vitaeOwed = null;
        if (q.TryGetVitae(out var vitae) && vitae.Enchantment.StatModValue is var value && EffectRules.VitaePercentage(value) is > 0 and var percent)
        {
            // gmVitaeUI::Update's percent; ACE's UpdateXpVitae for the experience that clears it, at the level 0x8B names (DeathLevel), else hers, less the pool 0x81
            vitaePercent = (int)percent;
            vitaeOwed = EffectRules.VitaeExperienceToClear(value, q.TryGetInt(EffectRules.VitaeLevelProperty, out var deathLevel) ? deathLevel : level, q.TryGetInt(EffectRules.VitaeCpPoolProperty, out var pool) ? pool : 0);
        }

        return new HudProgress(
            SteerPicture.LevelShare(session.XpTable?.CharacterLevelXpList, level, q.TotalExperience),
            rates?.XpPerHour,
            rates?.KillsPerHour,
            tally.Kills,
            tally.Deaths,
            vitaePercent,
            vitaeOwed,
            _scenario?.SecondsUsed ?? 0);
    }

    /// <summary>Adds a story line when her level rose since the last frame that read it.</summary>
    private void NoteLevel(IGameSessionView session, double clock)
    {
        if (!session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level))
        {
            return;
        }

        if (_storyLevel > 0 && level > _storyLevel)
        {
            _story.Add(clock, string.Create(CultureInfo.InvariantCulture, $"Reached level {level}."));
        }

        _storyLevel = level;
    }

    /// <summary>
    /// The trip desk's reading twin over the run's ground (or the ground named for the panel with no run on), after a check that judges every stock line; null when there is no stock to read. A check through the twin moves
    /// nothing the trigger reads.
    /// </summary>
    /// <param name="session">The session.</param>
    internal LogisticsCounters? StockReader(IGameSessionView session) => ReadStock(session, out _);

    private LogisticsCounters? ReadStock(IGameSessionView session, out LogisticsVerdict latest)
    {
        latest = LogisticsVerdict.AllWell;
        if ((_scenario?.TripReader ?? (_stockGround is { } stockGround ? TripDesk.For(session.State).Reading(stockGround) : null)) is not { Active: true } reader)
        {
            return null;
        }

        // OutlookCounted stays true after a successful read even if a later inventory update is incomplete.
        latest = reader.CheckStock(session.State);
        return latest.Kind == LogisticsKind.Unread ? null : reader;
    }

    private static StockOutlook[] Outlooks(LogisticsCounters reader)
    {
        var lines = new StockOutlook[reader.LineCount];
        for (var i = 0; i < lines.Length; i++)
        {
            lines[i] = reader.OutlookOf(i);
        }

        return lines;
    }

    /// <summary>
    /// The first line in Supplies, or -1 if no line takes priority. First a line the trigger judged short: a due one (the first in the profile's order, as the trip names it), else one whose trip waits for the
    /// purse, else one whose buffs wait for the next trip. Else, while a Prismatic Taper line calls a trip it is named whatever share of its room is used, since tapers are almost always her shortage (docs/session.md section
    /// 212); another line takes its place only when it is at or past its line and the tapers are not: of those, the one that has used the most of its room, the first on a tie. With no taper line, the line that has used the most
    /// of its room is named once that share reaches <see cref="ShownFrom"/>, so a line with a small keep never reads as short while it is full. A carried, floor-only, account or covered-potion line is never named.
    /// </summary>
    /// <param name="lines">The stock lines as the trigger judged them, in the profile's order.</param>
    internal static int NamedLine(IReadOnlyList<StockOutlook> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        foreach (var call in (ReadOnlySpan<StockCall>)[StockCall.Due, StockCall.HeldBack, StockCall.WaitsForTrip])
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (lines[i].Call == call)
                {
                    return i;
                }
            }
        }

        var taper = -1;
        for (var i = 0; i < lines.Count && taper < 0; i++)
        {
            if (lines[i].Line.Wcid == FociComponents.PrismaticTaperWcid && Calls(lines[i]))
            {
                taper = i;
            }
        }

        var best = -1;
        var share = taper >= 0 ? 1.0 : ShownFrom;
        if (taper >= 0 && Used(lines[taper]) >= share)
        {
            return taper;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var used = i == taper || !Calls(lines[i]) ? 0 : Used(lines[i]);
            if (used > share || (best < 0 && used >= share))
            {
                (best, share) = (i, used);
            }
        }

        return best >= 0 ? best : taper;
    }

    /// <summary>True for a line that calls a trip under the count it is judged against.</summary>
    private static bool Calls(in StockOutlook o) => o.Under > 0 && o.Rule is StockRule.Normal or StockRule.Fills;

    /// <summary>A supply line takes priority once this share of its room is used, when her stock has no taper line that calls a trip.</summary>
    internal const double ShownFrom = 0.5;

    /// <summary>
    /// The share of a line's room used: 0 at its keep, 1 at the count it is judged against (<see cref="StockOutlook.Under"/>), above 1 past it. A line with no room (a keep at or under that count, the kept potion whose buy is
    /// the kept count) reads 0 until it is held under it, then 1. A line judged against nothing reads 0.
    /// </summary>
    /// <param name="o">The line as the trigger judged it.</param>
    internal static double Used(in StockOutlook o)
    {
        if (o.Under <= 0)
        {
            return 0;
        }

        var keep = o.Keep;
        var room = keep - o.Under;
        return room <= 0 ? (o.Held < o.Under ? 1 : 0) : (double)(keep - o.Held) / room;
    }
}
