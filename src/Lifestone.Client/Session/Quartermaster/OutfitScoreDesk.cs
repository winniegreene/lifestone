using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>
/// The session's outfit score (<c>--outfit-score</c>; docs/rating.md, "An outfit's score"): the terms the wear judges read (<see cref="Mage.GearContext.Outfit"/>), made on the game thread from the rating's tables and each ground's
/// reference pack. The tables are the rating desk's; a ground's pack is worked out on the map's own below-normal thread once a ground and level. Until both are at hand the judges of before decide, and the log says so once.
/// </summary>
public sealed class OutfitScoreDesk
{
    private static readonly ConditionalWeakTable<GameState, OutfitScoreDesk> PerSession = new();
    private readonly GameState _state;
    private readonly HashSet<string> _told = [];
    private readonly Dictionary<(string Ground, int Level), OutfitPack?> _packs = [];
    private readonly HashSet<(string Ground, int Level)> _loading = [];
    private readonly object _gate = new();

    private OutfitScoreDesk(GameState state) => _state = state;

    /// <summary>The desk of a session, made on first use: off until <see cref="Arm"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static OutfitScoreDesk For(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static s => new OutfitScoreDesk(s));
    }

    /// <summary>The option's mode.</summary>
    public GearJudgeMode Mode { get; private set; }

    /// <summary>The rating's tables and maps, given by a host that has the dats; null in a host without them.</summary>
    public RatingDesk? Rating { get; set; }

    private ILogSink? _log;
    private Func<double> _now = () => 0;

    /// <summary>Sets the mode, the log and the session clock (the armour ledger reads it).</summary>
    /// <param name="mode">The option's mode.</param>
    /// <param name="log">The log.</param>
    /// <param name="now">The session clock.</param>
    /// <param name="search">The outfit search's mode (<c>--outfit-search</c>); it needs the score, and without it reads off.</param>
    /// <param name="keep">The gear keep's mode (<c>--gear-keep</c>); it needs the search, and without it reads off.</param>
    /// <param name="outdoor">The all-around outfit's mode (<c>--outfit-outdoor</c>); it needs the score, and without it reads off.</param>
    /// <param name="armour">The outfit order's health key (<c>--outfit-armour</c>); it needs the search, and without it reads off.</param>
    /// <param name="field">The field re-check's mode (<c>--outfit-field</c>); it needs the search on, and without it reads off.</param>
    /// <param name="spares">The spare rule's mode (<c>--gear-spares</c>); it is the keep's, and without the keep reads off.</param>
    public void Arm(GearJudgeMode mode, ILogSink log, Func<double> now, GearJudgeMode search = GearJudgeMode.Off, GearJudgeMode keep = GearJudgeMode.Off, GearJudgeMode outdoor = GearJudgeMode.Off, GearJudgeMode armour = GearJudgeMode.Off, GearJudgeMode field = GearJudgeMode.Off, GearJudgeMode spares = GearJudgeMode.Report)
    {
        (Mode, _log, _now) = (mode, log ?? throw new ArgumentNullException(nameof(log)), now ?? throw new ArgumentNullException(nameof(now)));
        SearchMode = mode == GearJudgeMode.Off ? GearJudgeMode.Off : search;
        KeepMode = SearchMode == GearJudgeMode.Off ? GearJudgeMode.Off : keep;
        SparesMode = KeepMode == GearJudgeMode.Off ? GearJudgeMode.Off : spares;
        OutdoorMode = mode == GearJudgeMode.Off ? GearJudgeMode.Off : outdoor;
        if (outdoor != GearJudgeMode.Off && mode == GearJudgeMode.Off)
        {
            _log.Info(LogCategory, OutdoorNeedsScoreTodo);
        }

        ArmourMode = SearchMode == GearJudgeMode.Off ? GearJudgeMode.Off : armour;
        if (armour != GearJudgeMode.Off && SearchMode == GearJudgeMode.Off)
        {
            _log.Info(LogCategory, ArmourNeedsSearchTodo);
        }

        FieldMode = SearchMode == GearJudgeMode.On ? field : GearJudgeMode.Off;
        if (field != GearJudgeMode.Off && SearchMode != GearJudgeMode.On)
        {
            _log.Info(LogCategory, FieldNeedsSearchTodo);
        }

        if (search != GearJudgeMode.Off && mode == GearJudgeMode.Off)
        {
            _log.Info(LogCategory, SearchNeedsScoreTodo);
        }

        if (keep != GearJudgeMode.Off && SearchMode == GearJudgeMode.Off)
        {
            _log.Info(LogCategory, KeepNeedsSearchTodo);
        }
    }

    /// <summary>The all-around outfit's mode (<c>--outfit-outdoor</c>): off unless the score is on or in report.</summary>
    public GearJudgeMode OutdoorMode { get; private set; }

    /// <summary>The all-around outfit asked for without the score it ranks by.</summary>
    public const string OutdoorNeedsScoreTodo = "TODO(outfit-outdoor-needs-score): --outfit-outdoor is set and --outfit-score is off; the all-around outfit needs the score, so an outdoor ground's gear is judged as before";

    /// <summary>An outdoor ground with no dungeon ground of her ladder ahead of it to rank an all-around outfit by.</summary>
    public const string NoDungeonAheadTodo = "TODO(outfit-outdoor-no-dungeon-ahead): no dungeon ground of her ladder lies ahead of this outdoor ground, so there is nothing to rank an all-around outfit by";

    /// <summary>True when <paramref name="ground"/>'s outfit is the all-around one: the option on or in report, and the ground has no map to rate (docs/rating.md, "Outdoors: the all-around outfit").</summary>
    /// <param name="ground">The ground she judges gear for.</param>
    public bool AllAroundFor(HuntingGround ground) => Mode != GearJudgeMode.Off && OutdoorMode != GearJudgeMode.Off && RatedGroundMaps.Unmapped(ground ?? throw new ArgumentNullException(nameof(ground)));

    /// <summary>The grounds an outdoor ground's all-around outfit is ranked by, or null in a host with no ladder (then <see cref="NextGrounds"/>): its rung's ground and the next two rungs' (<c>AutopilotScenario.AroundGroundsOf</c>).</summary>
    public Func<HuntingGround, IReadOnlyList<HuntingGround>>? AroundGrounds { get; set; }

    /// <summary>The dungeon grounds the all-around outfit of <paramref name="ground"/> is ranked by: those of <see cref="AroundGrounds"/>, else of <see cref="NextGrounds"/>, that have a map.</summary>
    /// <param name="ground">The outdoor ground.</param>
    public IReadOnlyList<HuntingGround> AroundOf(HuntingGround ground) => [.. ((AroundGrounds ?? NextGrounds)?.Invoke(ground) ?? []).Where(g => !RatedGroundMaps.Unmapped(g))];

    /// <summary>The outfit order's health key (<see cref="OutfitHealthTie"/>): off unless the search is on or in report.</summary>
    public GearJudgeMode ArmourMode { get; private set; }

    /// <summary>The health key asked for without the search that orders by it.</summary>
    public const string ArmourNeedsSearchTodo = "TODO(outfit-armour-needs-search): --outfit-armour is set and the outfit search is off (it needs --outfit-search and --outfit-score); the health key orders the search's outfits, so nothing reads it";

    /// <summary>The field re-check's mode (<see cref="OutfitField"/>): off unless the search is on.</summary>
    public GearJudgeMode FieldMode { get; private set; }

    /// <summary>The field re-check asked for without the search it runs.</summary>
    public const string FieldNeedsSearchTodo = "TODO(outfit-field-needs-search): --outfit-field is set and the outfit search is not on (it needs --outfit-search=on and --outfit-score); a piece looted in the field waits for the next town visit";

    /// <summary>The gear keep's mode: off unless the search is on or in report.</summary>
    public GearJudgeMode KeepMode { get; private set; }

    /// <summary>The spare rule's mode (<c>--gear-spares</c>): off, no stand-in is kept; report, the bar and the horizon let nothing go; on, they act. Off unless the keep is on or in report.</summary>
    public GearJudgeMode SparesMode { get; private set; }

    /// <summary>The keep asked for without the search whose outfits it keeps.</summary>
    public const string KeepNeedsSearchTodo = "TODO(gear-keep-needs-search): --gear-keep is set and the outfit search is off (it needs --outfit-search and --outfit-score); the keep needs the search's outfits, so the bank, the villa and the sale keep gear as before";

    /// <summary>The outfit search's mode: off unless the score is on or in report.</summary>
    public GearJudgeMode SearchMode { get; private set; }

    /// <summary>The search asked for without the score it ranks by.</summary>
    public const string SearchNeedsScoreTodo = "TODO(outfit-search-needs-score): --outfit-search is set and --outfit-score is off; the search needs the score, so the visit plans armour sets as before";

    /// <summary>The grounds of the two rungs after a ground on her ladder (the ladder's order), or null in a host with no ladder: the search's next-ground profiles.</summary>
    public Func<HuntingGround, IReadOnlyList<HuntingGround>>? NextGrounds { get; set; }

    /// <summary>
    /// The terms of <see cref="Terms(HuntingGround)"/> with the exact score (<see cref="OutfitScore.Exact"/>) for the outfit search, or null when they are not at hand. The exact score reads her body as she stands, the rating's tables and the
    /// ground's map (read once, on the thread that first asks); it reads nothing of the live state, so it runs on the thinking thread.
    /// </summary>
    /// <param name="ground">The ground.</param>
    public OutfitTerms? SearchTerms(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (SearchTermsFrom is { } from)
        {
            return from(ground);
        }

        if (AllAroundFor(ground))
        {
            if (AllAround(ground, out _) is not { } parts)
            {
                return null;
            }

            var exacts = parts.Select(p => (p.Ground.Key, Exact: SearchTerms(p.Ground)?.Exact)).ToList();
            var all = AllAroundTerms(parts);
            return exacts.Any(e => e.Exact is null) ? all : all with { Exact = sheet => OutfitScore.AllAround([.. exacts.Select(e => (e.Key, e.Exact!(sheet)))]) };
        }

        if (Terms(ground) is not { } terms || Rating is not { } rating || rating.Tables is not { } tables)
        {
            return null;
        }

        if (terms.Lone)
        {
            return terms; // the exact score ranks spots, and he survives none here
        }

        var body = RatingPlay.BodyOf(_state, HerSheetLive.FromState(_state, tables.Tables, _now()));
        if (_state.Policy.BuffsByPlay)
        {
            body = body with { RunSkill = new QualitiesSkills(GearBuffs.Project(_state, _now(), tables.Tables.Spell).Qualities).Current(MageTemplate.Run) };
        }
        var map = new Lazy<GroundMapRead>(() => rating.Map(ground), LazyThreadSafetyMode.ExecutionAndPublication);
        return terms with { Exact = sheet => OutfitScore.Exact(sheet, body, ground, map.Value, tables) };
    }

    /// <summary>The outfit search's terms from another source than the rating desk (a host that scores outfits its own way, as <see cref="Use"/> gives the score's), or null: the desk's.</summary>
    public Func<HuntingGround, OutfitTerms?>? SearchTermsFrom { get; set; }

    /// <summary>Her state frozen for the outfit search (<see cref="HerFrame.Frozen"/>) at the session clock. Game thread.</summary>
    /// <param name="pieces">The pieces an outfit may hold.</param>
    public HerFrame Freeze(IEnumerable<uint> pieces) => HerFrame.Frozen(_state, _now(), pieces);

    /// <summary>Compute the plan and its report from the frozen inputs. Offline hosts can run inline.</summary>
    internal Task<OutfitSearchResult> Plan(OutfitSearchStart search, bool report) =>
        Plan(search, report, static result => result);

    internal async Task<T> Plan<T>(OutfitSearchStart search, bool report, Func<OutfitSearchResult, T> finish) where T : class
    {
        ArgumentNullException.ThrowIfNull(search);
        if (Rating is not { } rating)
        {
            return finish(search.RunAndPick(report));
        }

        T? result = null;
        await rating.Think("outfit search", () => result = finish(search.RunAndPick(report))).ConfigureAwait(false);
        return result!;
    }

    public const string LogCategory = "gear";

    public const string NoDeskTodo = "TODO(outfit-score-no-rating-desk): this host gives the outfit score no rating desk (no dats at hand)";

    /// <summary>The visit's wait for a ground's terms (<see cref="Settle"/>), the outfit search's own bound: a map read from the user data takes a second, a first build from the dats seconds. Not a game fact.</summary>
    public const double WaitSeconds = OutfitSearch.WaitSeconds;

    /// <summary>Who decides while there are no terms: the judges of before, and for one who swings nobody, for they are a caster's.</summary>
    internal string Meanwhile => _state.Policy.Role.Attack == RoleAttack.Swing ? "he keeps what he wears" : "the wear judges of before decide";

    /// <summary>The visit's wait ran out with the terms still not at hand.</summary>
    public const string LateTodo = "TODO(outfit-score-late): the outfit score's terms were not ready within the visit's wait";

    private RatingTables? _tables;
    private Action<HuntingGround, HerSheet, RatedBody, Action<OutfitPack?>>? _workOut;

    /// <summary>
    /// The tables and the pack's working out from another source than the rating desk: <paramref name="workOut"/> works a ground's reference pack out from her sheet and body as she stands, wherever it likes, and hands it to
    /// the callback (null: no spot she survives).
    /// </summary>
    /// <param name="tables">The rating's tables.</param>
    /// <param name="workOut">Works a ground's pack out.</param>
    public void Use(RatingTables tables, Action<HuntingGround, HerSheet, RatedBody, Action<OutfitPack?>> workOut) =>
        (_tables, _workOut) = (tables ?? throw new ArgumentNullException(nameof(tables)), workOut ?? throw new ArgumentNullException(nameof(workOut)));

    /// <summary>The terms for the wear judges on <paramref name="ground"/>, or null (see <see cref="Terms(HuntingGround, out string?)"/>).</summary>
    /// <param name="ground">The ground she judges gear for.</param>
    public OutfitTerms? Terms(HuntingGround ground) => Terms(ground, out _);

    /// <summary>
    /// The terms for the wear judges on <paramref name="ground"/>, or null: the option off, no rating desk, the tables not made yet, the ground's reference pack not worked out yet (its work is begun here), or no spot she
    /// survives there. <paramref name="absent"/> names why for every null but the option off, as the judges write it beside their verdict. Game thread.
    /// </summary>
    /// <param name="ground">The ground she judges gear for.</param>
    /// <param name="absent">Why there are no terms, or null.</param>
    public OutfitTerms? Terms(HuntingGround ground, out string? absent)
    {
        ArgumentNullException.ThrowIfNull(ground);
        absent = null;
        if (Mode == GearJudgeMode.Off)
        {
            return null;
        }

        string Absent(string why) => $"outfit score ({Mode.ToString().ToLowerInvariant()}): not judged: {why}; {Meanwhile}";
        if (AllAroundFor(ground))
        {
            if (AllAround(ground, out var why) is { } parts)
            {
                return AllAroundTerms(parts);
            }

            absent = Absent(why!);
            return null;
        }
        if (_tables is null && Rating is null)
        {
            Tell($"{NoDeskTodo}: {Meanwhile}");
            absent = Absent(NoDeskTodo);
            return null;
        }

        var tables = _tables ?? Rating!.Tables;
        if (tables is null)
        {
            Rating!.MakeTables();
            Tell($"outfit score: the rating's tables are being made: {Meanwhile} meanwhile");
            absent = Absent("the rating's tables are being made");
            return null;
        }

        var now = _now();
        HerFrame? projected = null;
        HerFrame Frame() => projected ??= HerFrame.Live(_state, now).WithBuffs(_state, GearBuffs.Project(_state, now, tables.Tables.Spell));
        var key = (ground.Key, _state.Self.Qualities.Level);
        OutfitPack? pack;
        lock (_gate)
        {
            if (!_packs.TryGetValue(key, out pack))
            {
                if (!_loading.Contains(key))
                {
                    var sheet = _state.Policy.BuffsByPlay
                        ? OutfitSheet.With(Frame(), tables.Tables.WithBoltCycle(_state), Frame().WornNow, null)
                        : HerSheetLive.FromState(_state, tables.Tables, now);
                    if (sheet.Swing is { Sheet: null })
                    {
                        absent = Absent(SheetSwing.NoSwingTodo); // a pack ranked on it would hold for the whole level
                        return null;
                    }

                    _loading.Add(key);
                    var body = RatingPlay.BodyOf(_state, sheet);
                    if (projected is not null)
                    {
                        body = body with { RunSkill = new QualitiesSkills(projected.Qualities).Current(MageTemplate.Run) };
                    }
                    _log?.Info(LogCategory, $"outfit score: the reference pack of {ground.Key} is worked out on its map's thread; {Meanwhile} meanwhile");
                    var workOut = _workOut ?? ((g, her, b, done) => _ = Rating!.LoadMap(g, map =>
                    {
                        var made = OutfitScore.Pack(her, b, g, map, tables);
                        if (made is null)
                        {
                            _log?.Info(LogCategory, $"outfit score: {g.Key} has no spot the ranking scores for her ({map.Line}): {Meanwhile} there");
                        }

                        done(made);
                    }));
                    workOut(ground, sheet, body, made => Worked(key, made));
                }

                if (!_packs.TryGetValue(key, out pack))
                {
                    absent = Absent($"the reference pack of {ground.Key} is being worked out");
                    return null;
                }
            }
        }

        if (pack is null)
        {
            absent = Absent($"{ground.Key} has no spot the ranking scores for her, so no reference pack");
            return null;
        }

        var state = _state;
        var swings = state.Policy.Role.Attack == RoleAttack.Swing;
        var terms = new OutfitTerms(Mode, ground.Key, (outfit, lore) => OutfitSheet.With(state, tables.Tables, now, outfit, lore), sheet => OutfitScore.Fast(sheet, pack, tables.Times, tables.Paces))
        {
            SheetOver = frame => (outfit, lore) => OutfitSheet.With(frame, tables.Tables, outfit, lore),
            FastKey = (pack, tables),
            HealthTie = ArmourMode == GearJudgeMode.On ? new OutfitHealthTie(LadderLoader.For(state.Policy.Role).WearScore.SwapMargin) : null,
            // her points stand for preferences the rating of a fight does not price; one who swings has none, so his hour alone orders his outfits
            Gear = swings ? null : new GearRating(new QualitiesSkills(state.Self.Qualities), g => WearScore.LitOn(state.Self.Qualities, g), SelfEquipJudge.DamageTypesOf(ground), tables.Tables.Spell),
            FillsOnGain = swings,
            Lone = pack.IsLone,
        };
        return state.Policy.BuffsByPlay ? terms.Over(Frame()) : terms;
    }

    /// <summary>
    /// Begins whatever work <paramref name="ground"/>'s terms still owe (the tables, its reference pack) and says whether waiting for it is over: true when the terms are at hand, when they never will be this session (the
    /// option off, no rating desk, no spot she survives), false while the tables or the pack are being made. Game thread; cheap once the work is begun, so it may be asked every frame.
    /// </summary>
    /// <param name="ground">The ground she will judge gear for.</param>
    public bool Settle(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        if (Mode == GearJudgeMode.Off || (_tables is null && Rating is null))
        {
            return true;
        }

        if (AllAroundFor(ground))
        {
            var settled = AroundOf(ground).Select(Settle).ToList(); // every ground's work begun, not only the first's
            return settled.All(s => s);
        }

        lock (_gate)
        {
            if (_packs.ContainsKey((ground.Key, _state.Self.Qualities.Level)))
            {
                return true;
            }
        }

        if (Terms(ground, out _) is not null)
        {
            return true;
        }

        lock (_gate)
        {
            return _packs.ContainsKey((ground.Key, _state.Self.Qualities.Level));
        }
    }

    /// <summary>
    /// The dungeon grounds ahead of an outdoor <paramref name="ground"/> with their terms, or null with <paramref name="why"/>: none ahead, one still being worked out (the all-around outfit waits for all of them), or none
    /// she survives. A ground whose pack has no spot she survives is left out, and the reason line names it.
    /// </summary>
    private List<(HuntingGround Ground, OutfitTerms Terms)>? AllAround(HuntingGround ground, out string? why)
    {
        var around = AroundOf(ground);
        if (around.Count == 0)
        {
            Tell(NoDungeonAheadTodo);
            why = $"{ground.Key}: {NoDungeonAheadTodo}";
            return null;
        }

        var parts = new List<(HuntingGround Ground, OutfitTerms Terms)>();
        var none = new List<string>();
        foreach (var g in around)
        {
            if (Terms(g, out var absent) is { } t)
            {
                parts.Add((g, t));
            }
            else if (!Settle(g))
            {
                why = $"the all-around outfit of {ground.Key} waits for {g.Key}: {absent}";
                return null;
            }
            else
            {
                none.Add(g.Key);
            }
        }

        if (parts.Count == 0)
        {
            why = $"the all-around outfit of {ground.Key}: no ground ahead has a spot the ranking scores for her ({string.Join(", ", none)})";
            return null;
        }

        why = null;
        if (none.Count > 0)
        {
            Tell($"outfit score: the all-around outfit of {ground.Key} leaves out {string.Join(", ", none)}: no spot the ranking scores for her there");
        }

        return parts;
    }

    /// <summary>The terms of an all-around outfit: the sheet as on any ground, and each score the all-around verdict of the grounds' own (<see cref="OutfitScore.AllAround"/>). Its mode is the lower of the score's and the option's.</summary>
    private OutfitTerms AllAroundTerms(List<(HuntingGround Ground, OutfitTerms Terms)> parts)
    {
        var mode = (GearJudgeMode)Math.Min((int)Mode, (int)OutdoorMode);
        return new OutfitTerms(mode, "all-around (" + string.Join(", ", parts.Select(p => p.Ground.Key)) + ")", parts[0].Terms.SheetOf, sheet => OutfitScore.AllAround([.. parts.Select(p => (p.Ground.Key, p.Terms.Fast(sheet)))]))
        {
            SheetOver = parts[0].Terms.SheetOver,
            Gear = parts[0].Terms.Gear?.Across(parts.SelectMany(p => SelfEquipJudge.DamageTypesOf(p.Ground) ?? [])),
            HealthTie = parts[0].Terms.HealthTie,
            FillsOnGain = parts[0].Terms.FillsOnGain,
        };
    }

    private void Worked((string Ground, int Level) key, OutfitPack? made)
    {
        lock (_gate)
        {
            _packs[key] = made;
            _loading.Remove(key);
        }

        if (made is not null)
        {
            _log?.Info(LogCategory, $"outfit score: the reference pack of {key.Ground}: {made} ({made.Why})");
        }
    }

    private void Tell(string line)
    {
        if (_told.Add(line))
        {
            _log?.Info(LogCategory, line);
        }
    }
}
