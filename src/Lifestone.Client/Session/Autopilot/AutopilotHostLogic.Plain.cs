using System.Globalization;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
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

    /// <summary>
    /// What comes next, in a player's words, nearest first: the trip line (a due trip the trigger holds, and what holds it; else the stock line <see cref="NamedLine"/> names), the timers soonest first and the forced trip, the
    /// level she leaves this ground at, and the stop rules. It reads the trip desk's reading twin, which moves nothing the trigger reads; it allocates, so the HUD asks it at most once a second.
    /// </summary>
    /// <param name="supplies">What she carries and by what rule (<see cref="SuppliesOf"/>), or null while her pack is not counted or no stock is read.</param>
    public IReadOnlyList<string> PlainNext(out IReadOnlyList<string>? supplies)
    {
        var lines = new List<string>(6);
        supplies = null;
        var scenario = _scenario;
        var session = _session;
        var trip = session is null ? null : FreshTrip(scenario, session.Clock.Now);
        StockOutlook[]? stock = null;
        IReadOnlyList<TownStockVerdict>? town = null;
        if (session is not null && StockReader(session) is { } reader)
        {
            if (reader.OutlookCounted)
            {
                stock = Outlooks(reader);
                town = scenario?.TownStockNow;
                supplies = SuppliesOf(stock, Pack(session.State, reader), PurseView.Coin(session.State) is >= 0 and var coin ? coin : null, town);
            }
            else if (trip is null)
            {
                lines.Add(AutopilotPlain.Counting);
            }
        }

        if (trip is { } due)
        {
            lines.Add(AutopilotPlain.TripDue(due.Verdict, HoldOf(due.Hold, scenario!)));
        }
        else if (stock is not null)
        {
            lines.Add(NamedLine(stock) is >= 0 and var named ? AutopilotPlain.StockNext(stock[named]) : AutopilotPlain.Stocked);
        }

        if (town is not null && stock is not null)
        {
            foreach (var v in town)
            {
                if (TownLow(v) && !InStock(stock, v.Line.Wcid))
                {
                    lines.Add(AutopilotPlain.TownStockNext(v)); // the first low one: the supplies list the rest
                    break;
                }
            }
        }

        Timers(lines, scenario, trip?.Hold ?? TripHold.None);
        if (_options.TripAfterKills > 0 && !_forcedTripDone)
        {
            lines.Add(AutopilotPlain.ForcedTripAfter(_options.TripAfterKills, (scenario?.CycleTally.Kills ?? 0) + FightKills()));
        }

        var level = session is null ? 0 : LevelOf(session);
        if (scenario?.Rung is { MoveOn.Level: > 0 } rung && rung.MoveOn.Level > level && (_options.Level <= 0 || rung.MoveOn.Level < _options.Level))
        {
            lines.Add(AutopilotPlain.LeavesAt(AutopilotPlain.Place(scenario.GroundName), rung.MoveOn.Level)); // where she goes then is picked again when she moves
        }

        if (scenario?.FinishHoldPlain is { } hold)
        {
            lines.Add(hold);
        }
        else if (_options.Level > 0)
        {
            lines.Add(AutopilotPlain.StopsAtLevel(_options.Level));
        }

        if (_options.Minutes > 0)
        {
            lines.Add(AutopilotPlain.StopsIn(Math.Max(0, (_options.Minutes * 60) - (scenario?.SecondsUsed ?? 0))));
        }

        return lines;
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
    private static PlainHold HoldOf(TripHold hold, AutopilotScenario scenario) => hold switch
    {
        TripHold.Stint => new PlainHold(hold, scenario.MinStintSeconds, scenario.StintLeftSeconds),
        TripHold.SaleFloor => new PlainHold(hold, scenario.MinSaleSeconds, scenario.SaleFloorLeftSeconds),
        TripHold.BotHour => new PlainHold(hold, Left: scenario.BotTripInSeconds),
        TripHold.Loop => new PlainHold(hold, Kills: scenario.TripLoopKillsLeft),
        _ => new PlainHold(hold),
    };

    /// <summary>Adds the timers that apply, soonest first: the buff bot's visit (unless it is what holds the due trip), the rebuff (unless she is casting her buffs now), the hour's trip to sell.</summary>
    private static void Timers(List<string> lines, AutopilotScenario? scenario, TripHold held)
    {
        if (scenario is null)
        {
            return;
        }

        Span<(double At, int Kind)> due = stackalloc (double, int)[3];
        var n = 0;
        if (held != TripHold.BotHour && scenario.BotTripInSeconds is { } bot)
        {
            due[n++] = (bot, 0);
        }

        if (scenario.State is not (AutopilotState.Buff or AutopilotState.Upkeep) && scenario.NextRebuffInSeconds is { } rebuff) // she is casting them now
        {
            due[n++] = (rebuff, 1);
        }

        if (scenario.HourTripInSeconds is { } hour)
        {
            due[n++] = (hour, 2);
        }

        due[..n].Sort(static (a, b) => a.At.CompareTo(b.At));
        foreach (var (at, kind) in due[..n])
        {
            lines.Add(kind switch
            {
                0 => AutopilotPlain.BotVisitIn(at),
                1 => AutopilotPlain.RebuffIn(at),
                _ => AutopilotPlain.SaleTripIn(at),
            });
        }
    }

    /// <summary>
    /// What she carries and by what rule, the line to keep longest first: the line up next names, the pack, every other line that matters nearest its line first, the purse, and one line for the potions the stamina dance
    /// covers. The account formula's lines are left out (never bought, judged by nothing).
    /// </summary>
    /// <param name="stock">The stock lines as the trigger judged them, in the profile's order.</param>
    /// <param name="pack">The pack line, or null when the pack is not read.</param>
    /// <param name="coin">The pyreals she carries, or null when not read.</param>
    /// <param name="town">The supplies bought in another town on her way out, as the stop's rule judges them now (<see cref="TownStock.Outlook"/>); the low ones come first. A ware that is also a stock line is told there.</param>
    internal static IReadOnlyList<string> SuppliesOf(IReadOnlyList<StockOutlook> stock, string? pack, long? coin, IReadOnlyList<TownStockVerdict>? town = null)
    {
        ArgumentNullException.ThrowIfNull(stock);
        var lines = new List<string>(stock.Count + 3);
        var named = NamedLine(stock);
        if (named >= 0)
        {
            lines.Add(AutopilotPlain.StockHeld(stock[named]));
        }

        if (pack is not null)
        {
            lines.Add(pack);
        }

        var rest = new List<int>(stock.Count);
        var covered = false;
        var kept = false;
        for (var i = 0; i < stock.Count; i++)
        {
            covered |= stock[i].Rule == StockRule.DrinksCovered;
            kept |= stock[i].Rule == StockRule.KeptForRecall;
            if (i != named && stock[i].Rule is not (StockRule.AccountOnly or StockRule.DrinksCovered))
            {
                rest.Add(i);
            }
        }

        rest.Sort((a, b) => Used(stock[b]).CompareTo(Used(stock[a])) is var by and not 0 ? by : a.CompareTo(b));
        foreach (var i in rest)
        {
            lines.Add(AutopilotPlain.StockHeld(stock[i]));
        }

        if (town is not null)
        {
            for (var low = 1; low >= 0; low--)
            {
                foreach (var v in town)
                {
                    if (TownLow(v) == (low == 1) && !InStock(stock, v.Line.Wcid) && AutopilotPlain.TownStockHeld(v) is { } line)
                    {
                        lines.Add(line);
                    }
                }
            }
        }

        if (coin is { } pyreals)
        {
            lines.Add(AutopilotPlain.Pyreals(pyreals));
        }

        if (covered)
        {
            lines.Add(AutopilotPlain.DrinksCovered(kept));
        }

        return lines;
    }

    /// <summary>True for a supply of another town the stop's rule finds under its trip line: bought at the next stop, or waiting for the purse, the load or a stop that failed.</summary>
    internal static bool TownLow(TownStockVerdict v) => v.Kind is TownStockKind.HeldBack or TownStockKind.Failed || (v.Kind == TownStockKind.Due && v.Token == "due");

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
    internal LogisticsCounters? StockReader(IGameSessionView session)
    {
        if ((_scenario?.TripReader ?? (_stockGround is { } stockGround ? TripDesk.For(session.State).Reading(stockGround) : null)) is not { Active: true } reader)
        {
            return null;
        }

        reader.Check(session.State);
        return reader;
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
    /// The stock line "up next" names, or -1 for "Her supplies are stocked." First a line the trigger judged short: a due one (the first in the profile's order, as the trip names it), else one whose trip waits for the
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
    private static bool Calls(in StockOutlook o) => o.Under > 0 && o.Rule is StockRule.Normal or StockRule.Fills or StockRule.KeptForRecall;

    /// <summary>A supply line is named in "up next" once this share of its room is used, when her stock has no taper line that calls a trip.</summary>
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

        var keep = o.Rule == StockRule.KeptForRecall ? o.Under : o.Keep; // the visit buys the kept potion up to the kept count, never the profile's keep
        var room = keep - o.Under;
        return room <= 0 ? (o.Held < o.Under ? 1 : 0) : (double)(keep - o.Held) / room;
    }
}
