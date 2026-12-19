using System.Collections.Immutable;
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
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Rating;

/// <summary>The dats' tables the rating reads, made once and kept apart from the game thread's own readers.</summary>
/// <param name="Tables">The SpellTable and the server's cast seconds.</param>
/// <param name="Times">The creatures' attack times.</param>
/// <param name="Paces">The creatures' paces.</param>
/// <param name="DeathAnimSeconds">A kind's death animation.</param>
/// <param name="Line">What was made, for the log.</param>
public sealed record RatingTables(HerTables Tables, CreatureAttackTimes Times, CreaturePaces Paces, Func<uint, double?> DeathAnimSeconds, string Line)
{
    internal SkillRule? Jump { get; init; }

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
            string.Create(CultureInfo.InvariantCulture, $"the rating's tables made from the dats in {ms:0} ms: {timed} War and Life spells' cast seconds, {untimed} with no player gesture"))
        {
            Jump = skills.TryGetSkill(MageTemplate.Jump, out var jump) ? SkillRule.Of(jump) : null,
        };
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
    private readonly RatingDesk _rating;
    private readonly IRatingStore? _steer;
    private readonly ILogSink _log;
    private readonly Func<string, Action, Task> _run;
    private readonly TimeProvider _clock;
    private readonly Func<IReadOnlyList<HuntingGround>> _grounds;
    private readonly IReadOnlySet<string> _embedded;
    private Task? _job;
    private Pass? _pass;
    private int _ratedCycle;
    private bool _toldWait;
    private bool _startAsked;
    private Queue<HuntingGround>? _ahead; // with on, the maps read or built before the start pick is asked, so that its wait is the sums'

    /// <summary>The last pick made, or null before the first. Set on the thinking thread.</summary>
    public GroundPick? Last => _again ? null : _last;
    private volatile GroundPick? _last;

    public GroundExperience? Experience { get; init; }
    private readonly record struct Inputs(int Level, string Ground, long Spent, int Book, ImmutableArray<EnchantmentDesc> Buffs, ImmutableDictionary<string, GroundExperience.Sample>? Recent);
    private Inputs? _inputs;
    private EquippedItem[] _worn = [];
    private bool _wasHome;
    private double _settleUntil;

    /// <summary>How many maps this run built from the dats, and their summed time.</summary>
    public (int Maps, double Milliseconds) Built => _rating.Built;

    /// <summary>True when the run was given a grounds folder (<see cref="GeneratedGrounds.Option"/>): without one only hand-written grounds are candidates.</summary>
    public bool GeneratedGiven { get; init; }

    /// <summary>Why a ground may not be picked now, by its key and her level (<see cref="GroundPickRule.Decide"/>'s <c>held</c>), read on the game thread when a pass starts; null: none is held.</summary>
    public Func<string, int, string?>? Held { get; init; }

    /// <summary>Why <paramref name="ground"/> may not be picked: the host's reason (<see cref="Held"/>), else the run's switches' (<see cref="GroundSwitches.Refusal"/>), or null.</summary>
    /// <param name="held">The host's reasons, or null.</param>
    /// <param name="ground">The ground.</param>
    /// <param name="level">Her level.</param>
    internal static string? HeldWhy(Func<string, int, string?>? held, HuntingGround ground, int level) => held?.Invoke(ground.Key, level) ?? GroundSwitches.Laid.Refusal(ground);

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

    private sealed record Pass(int Cycle, int Number, string At, HerSheet Sheet, RatedBody Body, string Today, bool SettingOff, bool ToldToSwitch, IReadOnlyDictionary<string, string> Held, double SheetMilliseconds, Queue<HuntingGround> Waiting, List<(HuntingGround Ground, GroundMapRead Map)> Maps, bool HasVitae, ImmutableDictionary<string, GroundExperience.Sample>? Recent, string? Incumbent);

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
        : this(mode, new RatingDesk(dats, mapStore, accountName, log, run, load, busy, clock), desk, log, run, clock, grounds)
    {
    }

    /// <summary>Creates it over a <see cref="RatingDesk"/> other readers share.</summary>
    /// <param name="mode">The option's mode.</param>
    /// <param name="rating">The rating's tables and maps.</param>
    /// <param name="desk">Where her sheet and the pick are written for the MCP (the run's steer folder), or null to write none.</param>
    /// <param name="log">The log.</param>
    /// <param name="run">Hands a job to the thinking thread (<c>ThinkingThread.Run</c>): it holds no decision.</param>
    /// <param name="clock">Times the jobs for their log lines.</param>
    /// <param name="grounds">The grounds to rate; null: every ground the game knows (<see cref="GroundCatalog.All"/>).</param>
    public RatingPlay(RatingPlayMode mode, RatingDesk rating, IRatingStore? desk, ILogSink log, Func<string, Action, Task> run, TimeProvider clock, Func<IReadOnlyList<HuntingGround>>? grounds = null)
    {
        (_mode, _rating, _steer, _log, _run, _clock) = (mode, rating ?? throw new ArgumentNullException(nameof(rating)), desk, log ?? throw new ArgumentNullException(nameof(log)), run ?? throw new ArgumentNullException(nameof(run)), clock ?? throw new ArgumentNullException(nameof(clock)));
        _grounds = grounds ?? (() => GroundCatalog.All);
        _embedded = GroundCatalog.EmbeddedKeys();
    }

    private bool EquipmentMatches(IReadOnlyList<EquippedItem> equipped)
    {
        if (_worn.Length != equipped.Count)
        {
            return false;
        }

        for (var i = 0; i < _worn.Length; ++i)
        {
            if (_worn[i] != equipped[i])
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>True while a pass waits for its maps or its sums.</summary>
    public bool Rating => _pass is not null;

    /// <summary>
    /// One step, on the game thread, each frame of the autopilot. A changed character invalidates a pending automatic pick before it can steer a hunt.
    /// </summary>
    /// <param name="state">The live state.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="buffCycles">How many buff cycles the run has made (<c>AutopilotScenario.BuffCycles</c>).</param>
    /// <param name="today">Today's ground: the ladder's rung's or the ordered hunt's.</param>
    /// <param name="settingOff">True when she is in town.</param>
    /// <param name="toldToSwitch">True when an order steers her ground.</param>
    /// <param name="incumbent">The current autonomous hunt, or the empty string for the first choice.</param>
    public void Tick(GameState state, double now, int buffCycles, string today, bool settingOff, bool toldToSwitch, string? incumbent = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (_mode == RatingPlayMode.Off)
        {
            return;
        }

        var q = state.Self.Qualities;
        if (_mode == RatingPlayMode.On && q.IsKnown)
        {
            // The immutable registry changes on a replacement enchantment too.
            // Do not start a map pass per spell while a buff service is casting.
            var inputs = new Inputs(q.Level, today, q.TotalExperience - q.AvailableExperience, state.Self.Spellbook.Count, q.Enchantments, Experience?.Recent);
            var equipped = state.Self.Inventory.Equipped;
            var changedGear = settingOff && !EquipmentMatches(equipped);
            if (changedGear)
            {
                _worn = [.. equipped];
            }
            if (_inputs is { } previous && _passes > 0 && (previous != inputs || changedGear || (settingOff && !_wasHome)))
            {
                _again = true;
                _settleUntil = previous.Buffs != inputs.Buffs || changedGear ? now + 1 : now;
            }
            _inputs = inputs;
            _wasHome = settingOff;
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
        if (_rating.Tables is not { } tables)
        {
            _job = _rating.MakeTables();
            return;
        }

        if (buffCycles < _ratedCycle)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: a new run counts her buff cycles from {buffCycles} (the run before it was rated at {_ratedCycle}): the next pass is at its next buff cycle"));
            _ratedCycle = buffCycles;
        }

        if (_again)
        {
            _pass = null; // discard an obsolete sheet, retaining the maps already cached
            if (now < _settleUntil)
            {
                return;
            }
            _last = null;
        }

        var start = _passes == 0 && (_mode == RatingPlayMode.Report || _startAsked);
        if (_pass is null && (start || buffCycles > _ratedCycle || _again) && state.Self.Qualities.IsKnown)
        {
            var at = buffCycles > _ratedCycle ? AtBuffCycle : start ? AtRunStart : AtAskedAgain;
            (_again, _ahead) = (false, null);
            var started = _clock.GetTimestamp();
            var sheet = HerSheetLive.FromState(state, tables.Tables, now);
            var grounds = _grounds();
            var held = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var g in grounds)
            {
                if (HeldWhy(Held, g, sheet.Level) is { } why)
                {
                    held[g.Key] = why;
                }
            }

            // Never queue expensive map work for destinations forbidden by her settings.
            var eligible = grounds.Where(g => !held.ContainsKey(g.Key));
            _pass = new Pass(buffCycles, ++_passes, at, sheet, BodyOf(state, sheet, tables.Jump), today, settingOff, toldToSwitch,
                held, _clock.GetElapsedTime(started).TotalMilliseconds, new Queue<HuntingGround>(eligible), [], q.TryGetVitae(out _), Experience?.Recent, incumbent);
            (_ratedCycle, _toldWait) = (buffCycles, false);
        }

        if (_pass is not { } pass)
        {
            if (_mode == RatingPlayMode.On && _passes == 0)
            {
                if (_ahead is null)
                {
                    _ahead = new Queue<HuntingGround>(_grounds().Where(g => HeldWhy(Held, g, q.Level) is null));
                    _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: maps: the maps of {_ahead.Count} grounds are read or built now, ahead of the start pick her first departure from town asks"));
                }

                if (_ahead.TryDequeue(out var early))
                {
                    _job = _rating.LoadMap(early);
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

            _job = _rating.LoadMap(ground, map => pass.Maps.Add((ground, map)));
            return;
        }

        if (_rating.Busy)
        {
            return;
        }

        _pass = null;
        _job = _run("rating pick", () => Finish(pass, tables));
    }

    /// <summary>The sums and the pick, on the thinking thread.</summary>
    private void Finish(Pass pass, RatingTables tables)
    {
        var started = _clock.GetTimestamp();
        var (pick, rated, her) = Compute(_mode, pass.Sheet, pass.Body, pass.Today, pass.SettingOff, pass.ToldToSwitch, pass.Maps, tables, _embedded, GeneratedGiven, pass.Held, GatesIgnored, pass.HasVitae, pass.Recent, pass.Incumbent);
        pick = pick with
        {
            Cycle = pass.Cycle,
            Pass = pass.Number,
            Level = pass.Sheet.Level,
            PassedOver = [.. pick.PassedOver, .. pass.Held.Select(pair => $"{pair.Key}: held: {pair.Value}")],
        };
        var ms = _clock.GetElapsedTime(started).TotalMilliseconds;
        _last = pick;
        _log.Info(LogCategory, pick.Line(pass.Cycle) + string.Create(CultureInfo.InvariantCulture, $" at={pass.At} sums_ms={ms:0} sheet_ms={pass.SheetMilliseconds:0.0} grounds={rated.Count} rated_grounds={rated.Count(r => r.XpPerHour is not null)} kinds={her.Kills.Count} maps_built={Built.Maps} maps_built_ms={Built.Milliseconds:0}"));
        foreach (var row in rated.OrderByDescending(r => r.XpPerHour ?? -1).ThenBy(r => r.Key, StringComparer.Ordinal))
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: ground={row.Key} xp_h={(row.XpPerHour is { } xp ? xp.ToString("0", CultureInfo.InvariantCulture) : "unrated")} open={(row.Open ? "yes" : "no")} generated={(row.Generated ? "yes" : "no")} why={row.Why}"));
        }

        var generated = rated.Count(r => r.Generated);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"rating-pick: candidates: buff_cycle={pass.Cycle} at={pass.At} level={pass.Sheet.Level} hand_written={rated.Count - generated} generated={generated} ({(GeneratedGiven ? "from the run's grounds folder, " + GeneratedGrounds.Option : "no " + GeneratedGrounds.Option + " was given: only hand-written grounds are candidates")}); passed over: {(pick.PassedOver.Count == 0 ? "none" : string.Join("; ", pick.PassedOver))}"));
        foreach (var todo in pass.Sheet.Todos.Append(GroundPickRule.QuestsTodo))
        {
            _log.Info(LogCategory, "rating-pick: " + todo);
        }

        if (pick.HuntKinds is { } plansByKey)
        {
            foreach (var (key, kinds) in plansByKey)
            {
                _log.Info(LogCategory, $"rating-targets: ground={key} eligible kinds for level-up hunting=[{string.Join(",", kinds.Order())}]");
            }
        }
        else
        {
            foreach (var line in TargetLines(pass.Maps, her, _embedded))
            {
                _log.Info(LogCategory, line);
            }
        }

        _steer?.Write(SheetFileName, HerSheetJson.Write(pass.Sheet));
        _steer?.Write(PickFileName, PickJson(pick, rated, pass, _clock.GetUtcNow()).ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Her numbers on every kind the maps place, each ground rated, and the pick. Reads nothing live.</summary>
    public static (GroundPick Pick, IReadOnlyList<RatedGround> Rated, SpotHer Her) Compute(RatingPlayMode mode, HerSheet sheet, RatedBody body, string today, bool settingOff, bool toldToSwitch, IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)> maps, RatingTables tables, IReadOnlySet<string> embedded, bool generatedGiven = true, IReadOnlyDictionary<string, string>? held = null, bool gatesIgnored = false, bool hasVitae = false, IReadOnlyDictionary<string, GroundExperience.Sample>? recent = null, string? incumbent = null)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(embedded);
        var wcids = maps.SelectMany(m => m.Map.Map?.Slots.Select(s => s.Wcid)
            ?? m.Ground.Outdoor?.Creatures.Select(c => c.Wcid) ?? []);
        var her = RatedSpotHer.Of(sheet, body, wcids, tables.Times, tables.Paces, tables.Tables, gatesIgnored ? GroundPickRule.IgnoredDeathBar : GroundPickRule.DeathBar, new RatedSpotOptions { DeathAnimSeconds = tables.DeathAnimSeconds }) with { Pace = SpotPace.MeasuredLive };
        var plans = new Dictionary<string, IReadOnlySet<uint>>(StringComparer.Ordinal);
        var rated = new List<RatedGround>(maps.Count);
        foreach (var (ground, read) in maps)
        {
            var kinds = read.Map is { } map
                ? RatedTargets.ForHunt(ground, map.Slots, her, RespawnCycle(map))
                : RatedTargets.ForOutdoor(ground, her);
            plans[ground.Key] = kinds ?? new HashSet<uint>();
            var hunter = her with { HuntKinds = plans[ground.Key] };
            var score = GroundPickRule.Rate(ground, read, hunter, !embedded.Contains(ground.Key), hasVitae, recent?.GetValueOrDefault(ground.Key));
            rated.Add(score);
            if (!score.Survives || (!score.Open && !gatesIgnored) || (score.Generated && !generatedGiven) || held?.ContainsKey(ground.Key) == true)
            {
                plans.Remove(ground.Key);
            }
        }

        var pick = GroundPickRule.Decide(mode, today, rated, settingOff, toldToSwitch, generatedGiven, held is null ? null : key => held.GetValueOrDefault(key), gatesIgnored, incumbent);
        return (mode == RatingPlayMode.On ? pick with { HuntKinds = plans } : pick, rated, her);
    }

    private static double RespawnCycle(DungeonMap map)
    {
        var delay = new Dictionary<uint, double?>();
        foreach (var generator in map.Generators)
        {
            delay.TryAdd(generator.Guid, generator.DelaySeconds);
        }

        return map.Slots.Select(s => s.DelaySeconds ?? delay.GetValueOrDefault(s.Generator)).OfType<double>().DefaultIfEmpty().Average();
    }

    /// <summary>
    /// Ruling 6's report-only step (docs/rating.md, "In play"): on each hand-written ground whose map is read, the kinds the rating would hunt (<see cref="RatedTargets.Choose"/> over the map's slots, her live numbers and
    /// the slots' mean respawn delay) against the ground's own list (<see cref="RatedTargets.AgainstList"/>). One line a ground; the list stands and nothing changes.
    /// </summary>
    /// <param name="maps">The grounds with their maps.</param>
    /// <param name="her">Her numbers on the maps' kinds.</param>
    /// <param name="embedded">The hand-written grounds' keys.</param>
    public static IEnumerable<string> TargetLines(IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)> maps, SpotHer her, IReadOnlySet<string> embedded)
    {
        ArgumentNullException.ThrowIfNull(maps);
        ArgumentNullException.ThrowIfNull(her);
        ArgumentNullException.ThrowIfNull(embedded);
        foreach (var (ground, read) in maps)
        {
            if (!embedded.Contains(ground.Key) || read.Map is not { Slots.Count: > 0 } map)
            {
                continue;
            }

            var cycle = RespawnCycle(map);
            var roles = RatedTargets.Choose(RatedTargets.KindsOf(map.Slots.Select(s => s.Wcid), her), cycle, her.Pace.StandSecondsPerKill, her.DeathBar);
            var differ = RatedTargets.AgainstList(ground, roles, wcid => map.Slots.FirstOrDefault(s => s.Wcid == wcid)?.Name ?? "creature");
            yield return string.Create(CultureInfo.InvariantCulture, $"rating-targets: ground={ground.Key} report-only: kinds={roles.Count} agree={roles.Count - differ.Count} differ={differ.Count}{(differ.Count == 0 ? string.Empty : ": " + string.Join("; ", differ))} (the ground's own list stands; the rating over her live sheet, a respawn cycle of {cycle:0} s)");
        }
    }

    /// <summary>Who she is beside her fight numbers, from the live state: her level, her Run, her Jump and her War Magic's start level plus ranks (ACE's cast range reads it, <see cref="Scenarios.FightScenario.CastRange"/>).</summary>
    public static RatedBody BodyOf(GameState state, HerSheet sheet, SkillRule? jump = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(sheet);
        var q = state.Self.Qualities;
        return new RatedBody(sheet.Name, sheet.Level)
        {
            RunSkill = SkillRules.TryCurrent(q, MageTemplate.Run, CreaturePace.RunFormula, SkillRules.TrainedClass, out var run) ? (int)run : null,
            JumpSkill = jump is { } rule && SkillRules.TryCurrent(q, MageTemplate.Jump, rule.Formula, rule.MinLevel, out var height) ? (int)height : null,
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
        ["todos"] = new JsonArray([.. pass.Sheet.Todos.Append(GroundPickRule.QuestsTodo).Append(RatedGroundMaps.SlotPointTodo).Append(RatedGroundMaps.ObjectsTodo).Select(t => (JsonNode)t)]),
    };
}
