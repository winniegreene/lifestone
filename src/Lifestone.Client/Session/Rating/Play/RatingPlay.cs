using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using DatReaderWriter.Enums;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Rating;

/// <summary>The dats' tables the rating reads, made once and kept apart from the game thread's own readers.</summary>
/// <param name="Tables">The SpellTable and the server's cast seconds.</param>
/// <param name="Times">The creatures' attack times.</param>
/// <param name="Paces">The creatures' paces.</param>
/// <param name="DeathAnimSeconds">A kind's death animation.</param>
/// <param name="Line">What was made, for the log.</param>
public sealed record RatingTables(HerTables Tables, CreatureAttackTimes Times, CreaturePaces Paces, Func<uint, double?> DeathAnimSeconds, string Line)
{
    /// <summary>
    /// The tables from <paramref name="dats"/>, with the cast seconds of every War Magic and Life Magic spell worked out here, so a sheet built later on the game thread only looks them up. Made for the thinking
    /// thread: it reads the SpellTable, the SkillTable and the motion tables.
    /// </summary>
    public static RatingTables FromDats(DatSet dats, string accountName, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(dats);
        var started = clock?.GetTimestamp();
        var tables = HerTables.FromDats(dats, accountName);
        var spells = SpellTableData.Load(dats).Spells;
        var (timed, untimed) = (0, 0);
        foreach (var (id, info) in spells)
        {
            if (info.School is not (MagicSchool.WarMagic or MagicSchool.LifeMagic))
            {
                continue;
            }

            try
            {
                _ = tables.CastSeconds?.Invoke(id);
                timed++;
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidDataException)
            {
                untimed++; // a spell no player casts (no gesture in the human motion table): counted in the line; a sheet that holds it would time it itself
            }
        }

        var source = new DatAnimationSource(dats);
        var skills = Lifestone.Data.CharacterCreation.SkillTableData.Load(dats);
        var times = CreatureAttackTimes.Using(new AttackTimings.Dats(source.GetMotionTable, source.GetAnimation, source.GetCombatTable)
        {
            Skill = id => skills.TryGetSkill(id, out var entry) ? entry : null,
            School = id => spells.TryGetValue(id, out var info) ? info.School : null,
        });
        var ms = started is { } s ? clock!.GetElapsedTime(s).TotalMilliseconds : 0;
        return new RatingTables(tables, times, CreaturePaces.FromDats(source), RatedSpotHer.DeathAnimations(new DatAnimationSource(dats)),
            string.Create(CultureInfo.InvariantCulture, $"the rating's tables made from the dats in {ms:0} ms: {timed} War and Life spells' cast seconds, {untimed} with no player gesture"));
    }
}

/// <summary>
/// The rating in play (<c>--rating-in-play</c>; docs/rating.md, "In play"): at the run's start and at each of her buff cycles her sheet is read from the live state on the game thread, and everything else is handed to the thinking thread in
/// small jobs: the dats' tables once, then the sums and the pick. Each ground's map (read from the user data or built from the dats) is a load of its own below-normal thread, since a first build takes seconds
/// (docs/thinking-thread.md, "The loads") and a walk's plan must not wait behind it. The pick is logged beside today's ground and written beside her sheet for the
/// MCP's <c>rate</c>. It moves her nowhere itself: with the option on, <see cref="RatedSwitch"/> reads <see cref="Last"/> and takes the pick at her next departure from town.
/// </summary>
public sealed class RatingPlay
{
    public const string LogCategory = "rating";

    /// <summary>Her sheet as last rated, in the folder the host names.</summary>
    public const string SheetFileName = "rating-sheet.json";

    /// <summary>The grounds as last rated and the pick, in the same folder.</summary>
    public const string PickFileName = "rating-pick.json";

    private readonly RatingPlayMode _mode;
    private readonly DatSet _dats;
    private readonly IRatingStore? _desk;
    private readonly string _account;
    private readonly ILogSink _log;
    private readonly Func<string, Action, Task> _run;
    private readonly Func<string, Action, Task> _load;
    private readonly Func<bool> _busy;
    private readonly TimeProvider _clock;
    private readonly Func<IReadOnlyList<HuntingGround>> _grounds;
    private readonly RatedGroundMaps _maps;
    private readonly IReadOnlySet<string> _embedded;
    private volatile RatingTables? _tables;
    private Task? _job;
    private Pass? _pass;
    private int _ratedCycle;
    private bool _toldWait;
    private bool _startAsked;
    private Queue<HuntingGround>? _ahead; // with on, the maps read or built before the start pick is asked, so that its wait is the sums'

    /// <summary>The last pick made, or null before the first. Set on the thinking thread.</summary>
    public GroundPick? Last { get; private set; }

    /// <summary>How many maps this run built from the dats, and their summed time.</summary>
    public (int Maps, double Milliseconds) Built { get; private set; }

    /// <summary>True when the run was given a grounds folder (<see cref="GeneratedGrounds.Option"/>): without one only hand-written grounds are candidates.</summary>
    public bool GeneratedGiven { get; init; }

    /// <summary>Why a ground may not be picked now, by its key and her level (<see cref="GroundPickRule.Decide"/>'s <c>held</c>), read on the game thread when a pass starts; null: none is held.</summary>
    public Func<string, int, string?>? Held { get; init; }

    /// <summary>Her settings file's <c>gates = ignore</c> (<see cref="GroundPickRule.Decide"/>'s <c>gatesIgnored</c>): no survive verdict and no portal limit passes a ground over.</summary>
    public bool GatesIgnored { get; init; }

    private int _passes;
    private bool _again;

    /// <summary>Asks one more pass on her live sheet inside this buff cycle: her sheet changed since the last sums (a level), and a pick is not carried stale.</summary>
    public void RateAgain() => _again = true;

    /// <summary>A pass made before the run's first buff cycle: at the run's start with report, at her first departure from town with on (<see cref="FirstPickGate"/>).</summary>
    public const string AtRunStart = "run-start";

    /// <summary>A pass made because her buff cycles rose.</summary>
    public const string AtBuffCycle = "buff-cycle";

    /// <summary>A pass asked inside a buff cycle (<see cref="RateAgain"/>).</summary>
    public const string AtAskedAgain = "asked-again";

    /// <summary>
    /// Asks the start pick now: her first departure from town, where she stands still with her pass cast (<see cref="FirstPickGate"/>). With report the start pick is made at the run's first frames and nothing asks it.
    /// A run that has made a pass already makes none for this.
    /// </summary>
    public void AskStart() => _startAsked = true;

    private sealed record Pass(int Cycle, int Number, string At, HerSheet Sheet, RatedBody Body, string Today, bool SettingOff, bool ToldToSwitch, IReadOnlyDictionary<string, string> Held, double SheetMilliseconds, Queue<HuntingGround> Waiting, List<(HuntingGround Ground, GroundMapRead Map)> Maps);

    /// <summary>Creates it.</summary>
    /// <param name="mode">The option's mode.</param>
    /// <param name="dats">The player's dats.</param>
    /// <param name="mapStore">Where the maps are kept (the app's user data), or null to keep none.</param>
    /// <param name="desk">Where her sheet and the pick are written for the MCP (the run's steer folder), or null to write none.</param>
    /// <param name="accountName">Her account, for her formulas' tapers.</param>
    /// <param name="log">The log.</param>
    /// <param name="run">Hands a job to the thinking thread (<c>ThinkingThread.Run</c>): it holds no decision.</param>
    /// <param name="load">Runs a long load on a below-normal thread of its own (<c>LowPriorityWork.Run</c>): a map's first build.</param>
    /// <param name="busy">True while the thinking thread has work: the sums wait for it to be free.</param>
    /// <param name="clock">Times the jobs for their log lines.</param>
    /// <param name="grounds">The grounds to rate; null: every ground the game knows (<see cref="GroundCatalog.All"/>).</param>
    public RatingPlay(RatingPlayMode mode, DatSet dats, IRatingStore? mapStore, IRatingStore? desk, string accountName, ILogSink log, Func<string, Action, Task> run, Func<string, Action, Task> load, Func<bool> busy, TimeProvider clock, Func<IReadOnlyList<HuntingGround>>? grounds = null)
    {
        (_load, _mode, _dats, _desk, _account, _log, _run, _busy, _clock) = (load ?? throw new ArgumentNullException(nameof(load)), mode, dats ?? throw new ArgumentNullException(nameof(dats)), desk, accountName, log ?? throw new ArgumentNullException(nameof(log)), run ?? throw new ArgumentNullException(nameof(run)), busy ?? throw new ArgumentNullException(nameof(busy)), clock ?? throw new ArgumentNullException(nameof(clock)));
        _grounds = grounds ?? (() => GroundCatalog.All);
        _maps = new RatedGroundMaps(dats, mapStore, clock);
        _embedded = GroundCatalog.EmbeddedKeys();
    }

    /// <summary>True while a pass waits for its maps or its sums.</summary>
    public bool Rating => _pass is not null;

    /// <summary>
    /// One step, on the game thread, each frame of the autopilot. It reads the state only at a new buff cycle (her sheet), and otherwise only hands the next job over.
    /// </summary>
    /// <param name="state">The live state.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="buffCycles">How many buff cycles the run has made (<c>AutopilotScenario.BuffCycles</c>).</param>
    /// <param name="today">Today's ground: the ladder's rung's or the ordered hunt's.</param>
    /// <param name="settingOff">True when she is in town.</param>
    /// <param name="toldToSwitch">True when an order steers her ground.</param>
    public void Tick(GameState state, double now, int buffCycles, string today, bool settingOff, bool toldToSwitch)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_mode == RatingPlayMode.Off)
        {
            return;
        }

        if (_job is { IsCompleted: false })
        {
            return;
        }

        if (_job is { IsFaulted: true } failed)
        {
            _log.Error(LogCategory, $"rating-pick: TODO(rating-play-job): a job failed on the thinking thread, and this buff cycle's pick is given up: {failed.Exception?.GetBaseException().GetType().Name}: {failed.Exception?.GetBaseException().Message}");
            (_job, _pass) = (null, null);
            return;
        }

        _job = null;
        if (_tables is null)
        {
            if (!_busy())
            {
                _log.Info(LogCategory, "rating-pick: the rating's tables are being made on the thinking thread");
                _job = _run("rating tables", () =>
                {
                    var made = RatingTables.FromDats(_dats, _account, _clock);
                    _log.Info(LogCategory, "rating-pick: " + made.Line);
                    _tables = made;
                });
            }

            return;
        }

        if (buffCycles < _ratedCycle)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: a new run counts her buff cycles from {buffCycles} (the run before it was rated at {_ratedCycle}): the next pass is at its next buff cycle"));
            _ratedCycle = buffCycles;
        }

        var start = _passes == 0 && (_mode == RatingPlayMode.Report || _startAsked);
        if (_pass is null && (start || buffCycles > _ratedCycle || _again) && state.Self.Qualities.IsKnown)
        {
            var at = buffCycles > _ratedCycle ? AtBuffCycle : start ? AtRunStart : AtAskedAgain;
            (_again, _ahead) = (false, null);
            var started = _clock.GetTimestamp();
            var sheet = HerSheetLive.FromState(state, _tables.Tables, now);
            var grounds = _grounds();
            var held = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var g in grounds)
            {
                if (Held?.Invoke(g.Key, sheet.Level) is { } why)
                {
                    held[g.Key] = why;
                }
            }

            _pass = new Pass(buffCycles, ++_passes, at, sheet, BodyOf(state, sheet), today, settingOff, toldToSwitch, held, _clock.GetElapsedTime(started).TotalMilliseconds, new Queue<HuntingGround>(grounds), []);
            (_ratedCycle, _toldWait) = (buffCycles, false);
        }

        if (_pass is not { } pass)
        {
            if (_mode == RatingPlayMode.On && _passes == 0)
            {
                if (_ahead is null)
                {
                    _ahead = new Queue<HuntingGround>(_grounds());
                    _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: maps: the maps of {_ahead.Count} grounds are read or built now, ahead of the start pick her first departure from town asks"));
                }

                if (_ahead.TryDequeue(out var early))
                {
                    _job = _load("rating map " + early.Key, () => Map(early));
                }
            }

            return;
        }

        if (pass.Waiting.TryDequeue(out var ground))
        {
            if (!_toldWait)
            {
                _toldWait = true;
                _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: waits: buff_cycle={pass.Cycle} at={pass.At} the pick waits for the maps of {pass.Waiting.Count + 1} grounds (each read from the user data or built from the dats on a below-normal thread); today's ground {pass.Today} stands meanwhile"));
            }

            _job = _load("rating map " + ground.Key, () => pass.Maps.Add((ground, Map(ground))));
            return;
        }

        if (_busy())
        {
            return;
        }

        var tables = _tables;
        _pass = null;
        _job = _run("rating pick", () => Finish(pass, tables));
    }

    /// <summary>One ground's map, on its own thread: read from the user data or this run's memory, or built.</summary>
    private GroundMapRead Map(HuntingGround ground)
    {
        var map = _maps.For(ground);
        if (map.Built)
        {
            Built = (Built.Maps + 1, Built.Milliseconds + map.Milliseconds);
        }

        if (map.Built || map.Map is null || map.Milliseconds > 0)
        {
            _log.Info(LogCategory, "rating-pick: map: " + map.Line);
        }

        return map;
    }

    /// <summary>The sums and the pick, on the thinking thread.</summary>
    private void Finish(Pass pass, RatingTables tables)
    {
        var started = _clock.GetTimestamp();
        var (pick, rated, her) = Compute(_mode, pass.Sheet, pass.Body, pass.Today, pass.SettingOff, pass.ToldToSwitch, pass.Maps, tables, _embedded, GeneratedGiven, pass.Held, GatesIgnored);
        pick = pick with { Cycle = pass.Cycle, Pass = pass.Number, Level = pass.Sheet.Level };
        var ms = _clock.GetElapsedTime(started).TotalMilliseconds;
        Last = pick;
        _log.Info(LogCategory, pick.Line(pass.Cycle) + string.Create(CultureInfo.InvariantCulture, $" at={pass.At} sums_ms={ms:0} sheet_ms={pass.SheetMilliseconds:0.0} grounds={rated.Count} rated_grounds={rated.Count(r => r.XpPerHour is not null)} kinds={her.Kills.Count} maps_built={Built.Maps} maps_built_ms={Built.Milliseconds:0}"));
        foreach (var row in rated.OrderByDescending(r => r.XpPerHour ?? -1).ThenBy(r => r.Key, StringComparer.Ordinal))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: ground={row.Key} xp_h={(row.XpPerHour is { } xp ? xp.ToString("0", CultureInfo.InvariantCulture) : "unrated")} open={(row.Open ? "yes" : "no")} generated={(row.Generated ? "yes" : "no")} why={row.Why}"));
        }

        var generated = rated.Count(r => r.Generated);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: candidates: buff_cycle={pass.Cycle} at={pass.At} level={pass.Sheet.Level} hand_written={rated.Count - generated} generated={generated} ({(GeneratedGiven ? "from the run's grounds folder, " + GeneratedGrounds.Option : "no " + GeneratedGrounds.Option + " was given: only hand-written grounds are candidates")}); passed over: {(pick.PassedOver.Count == 0 ? "none" : string.Join("; ", pick.PassedOver))}"));
        foreach (var todo in pass.Sheet.Todos.Append(GroundPickRule.QuestsTodo).Append(GroundPickRule.JumpTodo))
        {
            _log.Info(LogCategory, "rating-pick: " + todo);
        }

        _desk?.Write(SheetFileName, HerSheetJson.Write(pass.Sheet));
        _desk?.Write(PickFileName, PickJson(pick, rated, pass, _clock.GetUtcNow()).ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Her numbers on every kind the maps place, each ground rated, and the pick. Reads nothing live.</summary>
    public static (GroundPick Pick, IReadOnlyList<RatedGround> Rated, SpotHer Her) Compute(RatingPlayMode mode, HerSheet sheet, RatedBody body, string today, bool settingOff, bool toldToSwitch, IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)> maps, RatingTables tables, IReadOnlySet<string> embedded, bool generatedGiven = true, IReadOnlyDictionary<string, string>? held = null, bool gatesIgnored = false)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(embedded);
        var wcids = maps.Where(m => m.Map.Map is not null).SelectMany(m => m.Map.Map!.Slots.Select(s => s.Wcid)).Distinct().Order().ToArray();
        var her = RatedSpotHer.Of(sheet, body, wcids, tables.Times, tables.Paces, tables.Tables, gatesIgnored ? GroundPickRule.IgnoredDeathBar : GroundPickRule.DeathBar, new RatedSpotOptions { DeathAnimSeconds = tables.DeathAnimSeconds }) with { Pace = SpotPace.MeasuredLive };
        var rated = maps.Select(m => GroundPickRule.Rate(m.Ground, m.Map, her, !embedded.Contains(m.Ground.Key))).ToArray();
        return (GroundPickRule.Decide(mode, today, rated, settingOff, toldToSwitch, generatedGiven, held is null ? null : key => held.GetValueOrDefault(key), gatesIgnored), rated, her);
    }

    /// <summary>Who she is beside her fight numbers, from the live state: her level, her Run and her War Magic's start level plus ranks (ACE's cast range reads it, <see cref="Scenarios.FightScenario.CastRange"/>).</summary>
    public static RatedBody BodyOf(GameState state, HerSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sheet);
        var q = state.Self.Qualities;
        return new RatedBody(sheet.Name, sheet.Level)
        {
            RunSkill = SkillRules.TryCurrent(q, MageTemplate.Run, CreaturePace.RunFormula, SkillRules.TrainedClass, out var run) ? (int)run : null,
            WarInitPlusRanks = q.TryGetSkill(MageTemplate.WarMagic, out var war) ? war.Init + war.Ranks : null,
        };
    }

    private static JsonObject PickJson(GroundPick pick, IReadOnlyList<RatedGround> rated, Pass pass, DateTimeOffset utc) => new()
    {
        ["character"] = pass.Sheet.Name,
        ["level"] = pass.Sheet.Level,
        ["utc"] = utc.ToString("O", CultureInfo.InvariantCulture),
        ["buff_cycle"] = pass.Cycle,
        ["at"] = pass.At,
        ["source"] = "the rating (KindRating, Incoming, GroupRating through RatedSpotHer and SpotRanking) on her live sheet at this pass (the run's start or a buff cycle: the at field), on maps built from the player's dats and the grounds' profiles; no simulator file",
        ["death_bar"] = GroundPickRule.DeathBar,
        ["leave_gain"] = GroundPickRule.LeaveGain,
        ["pick"] = new JsonObject
        {
            ["mode"] = pick.Mode.ToString().ToLowerInvariant(),
            ["today"] = pick.Today,
            ["today_xp_per_hour"] = pick.TodayRated?.XpPerHour,
            ["rated"] = pick.Best?.Key,
            ["rated_xp_per_hour"] = pick.Best?.XpPerHour,
            ["gain"] = pick.Gain,
            ["would"] = pick.Leaves ? "leave" : "stay",
            ["acts"] = pick.Acts,
            ["why"] = pick.Why,
            ["survives"] = pick.Best?.Survives,
            ["passed_over"] = new JsonArray([.. pick.PassedOver.Select(t => (JsonNode)t)]),
            ["order"] = pick.Leaves && pick.Best is { } best ? new JsonObject { ["do"] = "hunt", ["ground"] = best.Key } : null,
        },
        ["grounds"] = new JsonArray([.. rated.OrderByDescending(r => r.XpPerHour ?? -1).ThenBy(r => r.Key, StringComparer.Ordinal).Select(r => (JsonNode)new JsonObject
        {
            ["key"] = r.Key,
            ["name"] = r.Name,
            ["xp_per_hour"] = r.XpPerHour,
            ["kills_per_hour"] = r.KillsPerHour,
            ["open"] = r.Open,
            ["generated"] = r.Generated,
            ["why"] = r.Why,
        })]),
        ["todos"] = new JsonArray([.. pass.Sheet.Todos.Append(GroundPickRule.QuestsTodo).Append(GroundPickRule.JumpTodo).Append(RatedGroundMaps.SlotPointTodo).Append(RatedGroundMaps.ObjectsTodo).Select(t => (JsonNode)t)]),
    };
}
