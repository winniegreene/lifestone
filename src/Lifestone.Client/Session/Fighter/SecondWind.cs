using System.Globalization;
using System.Runtime.CompilerServices;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What his casts of Health to Stamina Self did.</summary>
/// <param name="Casts">The casts that succeeded.</param>
/// <param name="Fizzles">Those that did not.</param>
/// <param name="Took">The health they took.</param>
/// <param name="Gave">The stamina they gave.</param>
/// <param name="Seconds">The seconds of the whole moves, from the hands to the last heal.</param>
public readonly record struct WindTotals(int Casts, int Fizzles, long Took, long Gave, double Seconds)
{
    /// <summary>These less <paramref name="earlier"/>.</summary>
    public WindTotals Since(in WindTotals earlier) => new(Casts - earlier.Casts, Fizzles - earlier.Fizzles, Took - earlier.Took, Gave - earlier.Gave, Seconds - earlier.Seconds);

    /// <summary><c>wind_casts= wind_fizzles= wind_health= wind_stamina= wind_s=</c> for a verdict line.</summary>
    public string Fields => string.Create(CultureInfo.InvariantCulture, $"wind_casts={Casts} wind_fizzles={Fizzles} wind_health={Took} wind_stamina={Gave} wind_s={Seconds:0.0}");
}

/// <summary>What <see cref="SecondWind.Look"/> says.</summary>
/// <param name="Pick">The level he can cast now, or null.</param>
/// <param name="Soon">True when it would pay and only the last attack on him is not long enough ago.</param>
/// <param name="Why">Why he casts none now.</param>
public readonly record struct WindRead(WindPick? Pick, bool Soon, string Why);

/// <summary>What a move is to reach.</summary>
/// <param name="Stamina">The stamina at which he casts no more.</param>
/// <param name="Health">The health at which he heals no more.</param>
/// <param name="Place">Who asks, for the log.</param>
/// <param name="InFight">True with creatures on him: one cast, and the hands come back at once; the fight heals him.</param>
public readonly record struct WindGoal(uint Stamina, uint Health, string Place, bool InFight = false);

/// <summary>
/// The move that turns health into stamina for a character that casts nothing in the field: the caster in his hand, Health to Stamina Self while it pays (<see cref="StaminaWays.Pick"/>), the weapon and the shield back, and his
/// health healed. One a session, whoever asks for it. docs/hazzard.md, "His stamina".
/// </summary>
public sealed class SecondWind
{
    /// <summary>Its log category.</summary>
    public const string LogCategory = "stamina";

    /// <summary>The seconds one look stands. Lifestone's own: the rest that asks runs every frame.</summary>
    private const double LookSeconds = 0.5;

    /// <summary>The seconds between two looks round while his hands are open. Lifestone's own, as the rest before a pull looks.</summary>
    private const double WatchSeconds = 0.25;

    /// <summary>The seconds without a try after his hands or a cast failed. Lifestone's own.</summary>
    public const double AsideSeconds = 60;

    /// <summary>The most casts and the most kits of one move. Lifestone's own bound: his mana and his health end it before that.</summary>
    private const int MostTries = 12;

    /// <summary>The seconds after which a move that nobody steps is over: its caller was ended from outside.</summary>
    private const double LeftSeconds = 1;

    /// <summary>The seconds his hands take there and back until he measured them: the longest <c>swap_s=</c> of his own buff passes.</summary>
    private const double SeedHandSeconds = 1.9;

    /// <summary>The share of a new swap in <see cref="HandSeconds"/>, so that one slow answer of the server does not price the spell out. Lifestone's own, as the emergency's <see cref="FightEmergency.CastWeight"/>.</summary>
    private const double HandWeight = 0.2;

    /// <summary>The seconds that a call of the race stands: while he loses health it is read again every quarter of a second.</summary>
    private const double CallSeconds = 2;

    private static readonly ConditionalWeakTable<GameState, SecondWind> PerSession = [];

    private readonly List<WindLevel> _levels = [];
    private readonly List<uint> _scratch = [];
    private readonly List<Remedy> _held = [];
    private readonly HashSet<(uint Wcid, string Name)> _kinds = [];
    private readonly Dictionary<(uint Wcid, string Name), double> _blows = []; // the largest of each kind on him as he fights
    private readonly uint[] _spell = new uint[1];
    private LiveFightLine? _line;
    private uint _landblock;
    private IReadOnlyDictionary<uint, SpellInfo> _spells = new Dictionary<uint, SpellInfo>();
    private ILogSink _log = NullLogSink.Instance;
    private CasterSwap? _swap;
    private CastAttempt? _cast;
    private CastChatProof? _proof;
    private FieldHeal? _kits;
    private ActionHandle? _stance;

    private double _lookedAt = double.NegativeInfinity;
    private WindRead _read;
    private string _said = string.Empty;
    private double _asideUntil = double.NegativeInfinity;
    private string _asideWhy = string.Empty;
    private double _foughtAt = double.NegativeInfinity;
    private double _calledAt = double.NegativeInfinity;
    private StaminaSpell _inFight;
    private Stage _stage;
    private WindGoal _goal;
    private WindPick _pick;
    private bool _healing; // the cast in flight is Heal Self
    private double _began;
    private double _steppedAt;
    private double _watchAt;
    private int _mode;
    private int _tries;
    private uint _healthFrom, _staminaFrom, _manaFrom;
    private WindTotals _at;
    private long _healed;
    private string _end = string.Empty;
    private string? _cut;
    private bool _disturbed;

    private enum Stage
    {
        None,
        HandsIn,
        Casting,
        HandsOut,
        Kits,
        Stance,
    }

    /// <summary>The session's move, made on first use.</summary>
    public static SecondWind Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return PerSession.GetValue(state, static _ => new SecondWind());
    }

    /// <summary>True for a role that casts nothing in the field, until its file's <c>stamina_from_health</c> says off.</summary>
    public static bool On(CharacterPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return !policy.Role.CastsInTheField && policy.Swings.StaminaFromHealth;
    }

    /// <summary>True while a caller steps the move: his hands are its own until it ends.</summary>
    public bool Holds(double now) => _stage != Stage.None && now - _steppedAt < LeftSeconds;

    /// <summary>True when a move is open and nobody steps it: <see cref="Stop"/> ends it.</summary>
    public bool Dropped(double now) => _stage != Stage.None && !Holds(now);

    /// <summary>What it did so far this session.</summary>
    public WindTotals Totals { get; private set; }

    /// <summary>What the last move did, for the panel; its casts are 0 when none succeeded. <c>Why</c> is what ended it early, or empty.</summary>
    public (WindTotals Did, bool Healed, bool InFight, string Why) Last { get; private set; }

    /// <summary>The seconds his hands take there and back: the seed, and a share of each whole swap since.</summary>
    internal double HandSeconds { get; private set; } = SeedHandSeconds;

    /// <summary>How many moves are over.</summary>
    public int Moves { get; private set; }

    /// <summary>
    /// The largest blow he may take here as he fights, since his shield is back before a creature from outside <see cref="VitalsKeeper.QuietMetres"/> reaches him: of the kinds seen in this landblock, and until it shows him one, of
    /// those he saw last. 0 when he has seen none. While a move has his shield in the pack a kind keeps the blow it had before.
    /// </summary>
    public double LargestBlow(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        var landblock = (state.Self.Position?.CellId ?? 0) >> 16;
        foreach (var o in state.Objects.All)
        {
            if (!HostileCreatureFeed.IsHostile(o, state.Self.Guid))
            {
                continue;
            }

            if (landblock != _landblock)
            {
                _landblock = landblock;
                _kinds.Clear();
            }

            _ = _kinds.Add((o.Weenie.WeenieClassId, o.Name ?? "creature"));
        }

        _line ??= new LiveFightLine { Times = CreatureAttackTimes.For(session.Dats) };
        var largest = 0.0;
        foreach (var kind in _kinds)
        {
            if ((_stage == Stage.None || !_blows.ContainsKey(kind)) && CreatureFacts.All.Find(kind.Wcid) is { } fact)
            {
                _blows[kind] = _line.DerivedOn(state, kind.Wcid, kind.Name, fact, now).LargestHit;
            }

            largest = Math.Max(largest, _blows.GetValueOrDefault(kind));
        }

        return largest;
    }

    /// <summary>What the spell would do for him now, with nothing on him. Nothing is sent. The reason he casts none is logged when it changes.</summary>
    /// <param name="session">The session.</param>
    /// <param name="spells">The SpellTable.</param>
    /// <param name="log">The asker's log.</param>
    /// <param name="now">The session clock's seconds.</param>
    public WindRead Look(IGameSessionView session, IReadOnlyDictionary<uint, SpellInfo> spells, ILogSink log, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!On(session.State.Policy))
        {
            return default;
        }

        (_spells, _log) = (spells, log);
        if (now >= _lookedAt && now < _lookedAt + LookSeconds)
        {
            return _read;
        }

        _lookedAt = now;
        _kits ??= new FieldHeal(_log, LogCategory);
        _kits.Learn(session, now); // a kit counts once the server said what it heals
        var pick = Choose(session, now, inHand: false, out var why);
        var attacked = now - ThreatBoard.For(session).LastAttackAt < RebuffDriver.FightQuietSeconds;
        var blocks = pick is null ? null : SwapQuiet.Blocks(session, now);
        _read = new WindRead(blocks is null ? pick : null, blocks is not null && attacked, blocks ?? why);
        var said = blocks is null ? why : attacked ? "attacked a moment ago" : "a creature is near";
        if (said != _said)
        {
            _said = said;
            if (said.Length > 0)
            {
                _log.Info(LogCategory, $"the spell waits: {_read.Why}");
            }
        }

        return _read;
    }

    /// <summary>The casts the race may count for a fight (<see cref="RaceStamina.Spell"/>); none where he has not all that one needs. Nothing is sent. While one is on its way only the seconds left of it count.</summary>
    /// <param name="session">The session.</param>
    /// <param name="spells">The SpellTable.</param>
    /// <param name="log">The asker's log.</param>
    /// <param name="now">The session clock's seconds.</param>
    /// <param name="floorPercent">The emergency's floor, from which he heals himself in a fight.</param>
    public StaminaSpell InFight(IGameSessionView session, IReadOnlyDictionary<uint, SpellInfo> spells, ILogSink log, double now, int floorPercent)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!On(session.State.Policy))
        {
            return default;
        }

        if (_stage != Stage.None)
        {
            var landed = Totals.Casts - _at.Casts;
            return landed > 0 ? _inFight with { Count = _inFight.Count - landed } : _inFight with { Seconds = Math.Max(0, _inFight.Seconds - (now - _began)) };
        }

        if (now < _foughtAt || now >= _foughtAt + LookSeconds)
        {
            (_spells, _log, _foughtAt) = (spells, log, now);
            var (state, q) = (session.State, session.State.Self.Qualities);
            _inFight = Choose(session, now, inHand: false, out _, inFight: true) is { } pick && q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) && q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var most)
                ? new StaminaSpell(pick.Level.Row, Math.Max(1, (int)((mana - BuffPasses.For(state).ManaOwed(now, ahead: false)) / pick.Mana)), pick.Seconds, HealsAfter(state, in pick, health, most, floorPercent)) : default;
        }

        return _inFight;
    }

    /// <summary>The race says that he falls without the spell, and lives with it or can not get away (<see cref="LosingRaceAnswer.StaminaCasts"/>): it goes once his stamina is spent.</summary>
    public void Call(double now) => _calledAt = now;

    /// <summary>True while the race's call stands.</summary>
    public bool Called(double now) => now - _calledAt < CallSeconds;

    /// <summary>Begins the cast the race called for. False with no call, or where he cannot cast it now.</summary>
    public bool BeginInFight(IGameSessionView session, double now)
    {
        if (_stage != Stage.None || !Called(now) || Choose(session, now, inHand: false, out _, inFight: true) is not { } pick)
        {
            return false;
        }

        Begin(session, now, in pick, new WindGoal(uint.MaxValue, 0, "fight", InFight: true));
        return true;
    }

    /// <summary>Begins the move with <paramref name="pick"/>. The caller steps it each frame until it is over and does nothing else meanwhile.</summary>
    public void Begin(IGameSessionView session, double now, in WindPick pick, in WindGoal goal)
    {
        ArgumentNullException.ThrowIfNull(session);
        var state = session.State;
        var q = state.Self.Qualities;
        (_goal, _pick, _healing, _began, _steppedAt, _watchAt, _tries, _at, _end, _cut, _disturbed) = (goal, pick, false, now, now, now + WatchSeconds, 0, Totals, string.Empty, null, false);
        (_mode, _healed, _spell[0]) = (q.CombatMode, _kits?.Restored ?? 0, pick.Level.Info.Id);
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out _healthFrom, out var healthMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out _staminaFrom, out var staminaMax);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out _manaFrom, out _);
        var worth = goal.InFight ? string.Create(CultureInfo.InvariantCulture, $"{pick.Seconds:0.0} s without his shield, {pick.Saves:0.0} stamina for each")
            : string.Create(CultureInfo.InvariantCulture, $"{pick.Seconds:0.0} s with its heal, {pick.Saves:0.0} s less than a rest; on to stamina {goal.Stamina}, health {goal.Health}");
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{goal.Place}: the spell at stamina {_staminaFrom} of {staminaMax}, health {_healthFrom} of {healthMax}, mana {_manaFrom}: {pick.Level.Info.Name} takes {pick.Takes} health and gives {pick.Gives} stamina, chance {pick.Level.Chance:0.00}, {pick.Mana:0.#} mana, {worth}"));
        _cast ??= new CastAttempt(session.Actions, state, _log, _spells);
        _swap ??= CasterSwap.For(session.Actions, state, null, _log);
        if (_swap is null)
        {
            Fail(now, "his hands hold no caster");
            Over(session, now);
            return;
        }

        if (_swap.CasterWielded && q.CombatMode == CombatModes.Magic)
        {
            Press(session, now);
            return;
        }

        _stage = Stage.HandsIn;
        _ = _swap.Begin(SwapDirection.In, now);
    }

    /// <summary>One frame of the move. True while it runs.</summary>
    public bool Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        _steppedAt = now;
        switch (_stage)
        {
            case Stage.HandsIn:
                if (Disturbed(session, now) is { } early && _end.Length == 0)
                {
                    (_end, _disturbed) = (early, true);
                    _ = _swap!.TurnBack();
                }

                if (_swap!.Step(now) == SwapStatus.Running)
                {
                    return true;
                }

                if (_swap.Status == SwapStatus.Done && _swap.CasterWielded)
                {
                    Press(session, now);
                    return true;
                }

                if (_end.Length == 0)
                {
                    Fail(now, $"the caster did not come to his hand ({_swap.Failure}: {_swap.Detail})");
                }

                _stage = Stage.Kits; // a half that did not end with the caster in the hand gave the hands back itself
                return true;

            case Stage.Casting:
                if (_cast!.Step(now) == CastEnd.Running)
                {
                    return true;
                }

                Settle(session, now);
                if (Next(session, now))
                {
                    return true;
                }

                _stage = Stage.HandsOut;
                _ = _swap!.Begin(SwapDirection.Out, now);
                return true;

            case Stage.HandsOut:
                if (_swap!.Step(now) == SwapStatus.Running)
                {
                    return true;
                }

                if (_swap.Status == SwapStatus.Failed)
                {
                    Fail(now, $"his hands were not filled again ({_swap.Failure}: {_swap.Detail})");
                }
                else if (_swap.Swapped)
                {
                    HandSeconds += HandWeight * (_swap.Seconds - HandSeconds);
                }

                _tries = 0;
                _stage = Stage.Kits;
                return true;

            case Stage.Kits:
                if (Heals(session, now))
                {
                    return true;
                }

                if (_mode == CombatModes.Melee && session.State.Self.Qualities.CombatMode != CombatModes.Melee)
                {
                    _stage = Stage.Stance;
                    _stance = session.Actions.SetCombatMode(CombatMode.Melee, ActionSource.Automation);
                    return true;
                }

                break;

            case Stage.Stance when _stance is { IsCompleted: false }:
                return true;

            case Stage.None:
                return false;

            default:
                break;
        }

        Over(session, now);
        return false;
    }

    /// <summary>Ends the move early: a cast in flight finishes, the hands come back, and nothing more is healed. The caller steps it on until it is over.</summary>
    public void Cut(string why) => _cut ??= why;

    /// <summary>The caller is ended and steps it no more: the cast in flight is left, and the hands are given back by who watches over them (<see cref="HandsAside.Left"/>).</summary>
    public void Stop(IGameSessionView session, double now, string why)
    {
        if (_stage == Stage.None)
        {
            return;
        }

        if (_cast is { IsRunning: true })
        {
            _cast.Stop(why, now);
            _ = session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
            Own(session).Leaves(health);
        }

        HandsAside.Of(session.State).Left |= HandsAside.Open(session.State);
        _end = why;
        Over(session, now);
    }

    private static OwnHealthSpent Own(IGameSessionView session) => OwnHealthSpent.Of(session.State);

    // A creature that came near or attacked: the caster leaves the hand at once. In a fight the attacks are known
    private string? Disturbed(IGameSessionView session, double now)
    {
        if (_cut is not null || _goal.InFight || now < _watchAt)
        {
            return _cut;
        }

        _watchAt = now + WatchSeconds;
        return SwapQuiet.Blocks(session, now);
    }

    private void Press(IGameSessionView session, double now)
    {
        _stage = Stage.Casting;
        _tries++;
        var q = session.State.Self.Qualities;
        _ = q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
        if (!_healing)
        {
            Own(session).Begins(health, _pick.Takes, now);
        }

        _proof ??= new CastChatProof(session.State, _spells);
        _ = _cast!.Start(
            new CastRequest
            {
                Levels = _spell,
                Rules = CastRules.Once,
                Purpose = "stamina",
                WornItems = session.State.Self.Inventory.Equipped.Count,
                Proof = _proof,
            },
            now);
    }

    // What the cast did, by the server's own line
    private void Settle(IGameSessionView session, double now)
    {
        var state = session.State;
        var report = _cast!.Report;
        _ = state.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
        if (_healing)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{_goal.Place}: Heal Self with the caster in his hand: {report.End}; health {health}"));
            _tries = report.End is CastEnd.Landed or CastEnd.Unproven or CastEnd.Fizzled ? _tries : MostTries;
            return;
        }

        var (took, gave) = (0u, 0u);
        if (report.End == CastEnd.Landed)
        {
            var chat = state.Chat;
            for (var i = chat.Count - (int)Math.Min(chat.Count, Math.Max(0, chat.Total - _cast.ChatMark)); i < chat.Count; i++)
            {
                if (TryParse(chat[i].Text, out var took1, out var gave1))
                {
                    (took, gave) = (took1, gave1);
                }
            }
        }

        Own(session).Ends(took, health);
        Totals = Totals with { Casts = Totals.Casts + (took > 0 ? 1 : 0), Fizzles = Totals.Fizzles + (report.End == CastEnd.Fizzled ? 1 : 0), Took = Totals.Took + took, Gave = Totals.Gave + gave };
        if (took > 0)
        {
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{_goal.Place}: {_pick.Level.Info.Name} took {took} health and gave {gave} stamina"));
        }
        else if (report.End == CastEnd.Fizzled)
        {
            _log.Info(LogCategory, $"{_goal.Place}: {_pick.Level.Info.Name} fizzled");
        }
        else
        {
            Fail(now, $"{_pick.Level.Info.Name}: {report.End}: {report.Why}");
        }
    }

    // The next cast with the caster still in his hand; false when the hands come back now
    private bool Next(IGameSessionView session, double now)
    {
        _watchAt = double.NegativeInfinity;
        if (now < _asideUntil || _tries >= MostTries || (_goal.InFight && Totals.Casts > _at.Casts))
        {
            return false;
        }

        if (Disturbed(session, now) is { } why)
        {
            (_end, _disturbed) = (why, true);
            return false;
        }

        var q = session.State.Self.Qualities;
        _ = q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _);
        if (stamina < _goal.Stamina && Choose(session, now, inHand: true, out _, _goal.InFight) is { } again)
        {
            (_pick, _spell[0], _healing) = (again, again.Level.Info.Id, false);
            Press(session, now);
            return true;
        }

        if (_goal.InFight || HealSelf(session, now) is not { } heal)
        {
            return false;
        }

        (_spell[0], _healing) = (heal.Id, true);
        Press(session, now);
        return true;
    }

    // The kits that give the health back, also after a cast or a swap that failed at the end
    private bool Heals(IGameSessionView session, double now)
    {
        _kits ??= new FieldHeal(_log, LogCategory);
        if (!_kits.Pending)
        {
            if (_goal.InFight || _cut is not null || _disturbed || _tries++ >= MostTries || Uses(session.State, inFight: false).Free == 0)
            {
                return false;
            }

            if (Totals.Casts == _at.Casts && session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _) && health >= _healthFrom)
            {
                return false; // nothing was taken
            }

            if (ThreatBoard.For(session).LastAttackAt > _began)
            {
                _end = "an attack came";
                return false;
            }
        }

        return _kits.KitsUpTo(session, now, _goal.Health, _goal.Place);
    }

    private void Fail(double now, string why)
    {
        (_asideUntil, _asideWhy, _end) = (now + AsideSeconds, why, why);
        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{_goal.Place}: {why}: no such cast for {AsideSeconds:0} s"));
    }

    private void Over(IGameSessionView session, double now)
    {
        (_stage, _stance, _lookedAt) = (Stage.None, null, double.NegativeInfinity);
        Own(session).Over();
        Totals = Totals with { Seconds = Totals.Seconds + (now - _began) };
        Moves++;
        var did = Totals.Since(in _at);
        var q = session.State.Self.Qualities;
        _ = q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out _);
        _ = q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _);
        _ = q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _);
        Last = (did, health >= Math.Min(_healthFrom, _goal.Health), _goal.InFight, _end);
        var uses = Uses(session.State, inFight: false);
        _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"{_goal.Place}: turned {did.Took} health into {did.Gave} stamina in {did.Casts} cast(s), {did.Fizzles} fizzled; stamina {_staminaFrom} -> {stamina}, health {_healthFrom} -> {health} ({(_kits?.Restored ?? 0) - _healed} by kits, {uses.Left} uses left, {uses.Left - uses.Free} of them kept for his fights), mana {_manaFrom} -> {mana}, {did.Seconds:0.0} s, hands {_swap?.Seconds ?? 0:0.0} s, {HandSeconds:0.0} s on average{(_end.Length > 0 ? "; ended: " + _end : string.Empty)}"));
    }

    // The level he would cast now
    private WindPick? Choose(IGameSessionView session, double now, bool inHand, out string why, bool inFight = false)
    {
        var state = session.State;
        var q = state.Self.Qualities;
        why = string.Empty;
        if (now < _asideUntil)
        {
            why = _asideWhy;
            return null;
        }

        if (!q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax) || !q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax) || !q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _))
        {
            return null;
        }

        _swap ??= CasterSwap.For(session.Actions, state, null, _log);
        if (!inHand && (_swap is null ? ("caster-missing", "his hands hold no caster") : _swap.Lack()) is var (_, lack))
        {
            why = lack;
            return null;
        }

        var passes = BuffPasses.For(state);
        ReadLevels(state, passes);
        if (_levels.Count == 0)
        {
            why = "he knows no level of Health to Stamina Self that he holds the components for";
            return null;
        }

        var blow = LargestBlow(session, now);
        if (blow <= 0)
        {
            why = "he has seen no creature yet whose blows are known, so he cannot tell how much health to keep";
            return null;
        }

        var owed = passes.ManaOwed(now, ahead: !inFight); // in a fight for his life only what is due now goes before the spell
        var multipliers = VitalsPolicy.RegenMultipliers(q);
        var lying = PullRestRule.HealthStance(RestPosture.Lie);
        q.TryGetAttributeLevels(MageTemplate.Strength, out _, out var strength);
        q.TryGetAttributeLevels(MageTemplate.Endurance, out _, out var endurance);
        var uses = Uses(state, inFight);
        var (healSeconds, healStamina, repays) = HealCost(state, health, healthMax, staminaMax, mana - owed, uses.Free);
        var taken = inHand ? Math.Max(0, (double)_healthFrom - health) : 0; // by the casts of this move, and not healed yet
        var input = new WindInput(health, stamina, staminaMax, mana - owed, blow, VitalsPolicy.Regen(VitalsPolicy.StaminaAtOne, lying, multipliers.Stamina), healSeconds, healStamina, inHand ? 0 : HandSeconds)
        {
            InFight = inFight,
            Repays = Math.Max(0, repays - taken),
            LyingSeconds = 1 / VitalsPolicy.Regen(VitalsPolicy.HealthAtOne, lying, multipliers.Health, strength, endurance),
        };
        var pick = StaminaWays.Pick(_levels, in input, out why);
        if (pick is null && owed > 0 && StaminaWays.Pick(_levels, input with { Mana = mana }, out _) is not null)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"the lines of his own that are due now or soon need {owed:0} of his {mana} mana");
        }
        else if (pick is null && uses.Free < uses.Left && HealCost(state, health, healthMax, staminaMax, mana - owed, uses.Left) is var all
            && StaminaWays.Pick(_levels, input with { HealSeconds = all.Seconds, HealStamina = all.Stamina, Repays = Math.Max(0, all.Most - taken) }, out _) is not null)
        {
            why = string.Create(CultureInfo.InvariantCulture, $"{uses.Left - uses.Free} of the {uses.Left} uses left of his kits are kept for his fights: {why}");
        }

        _spell[0] = pick?.Level.Info.Id ?? 0;
        return pick;
    }

    private void ReadLevels(GameState state, BuffPasses passes)
    {
        _levels.Clear();
        var rows = BuffStatMods.HealthToStamina;
        for (var i = 0; i < rows.Count; i++)
        {
            if (state.Self.Spellbook.Knows(rows[i].Id) && _spells.TryGetValue(rows[i].Id, out var info) && GearCasts.TryCurrentSkill(state.Self.Qualities, GearCasts.SkillOf(info.School), out var skill, out _) && passes.HasComponents(state, info))
            {
                // the seconds of a level are those measured of the same level of Heal Self: the simulator's 1.31, 1.85 and 2.32 s of the first three are 0.17 s under them
                _levels.Add(new WindLevel(info, rows[i], GearCasts.Chance(skill, info.Power), MeasuredHeals.SelfSecondsSeedOf(i + 1)));
            }
        }
    }

    // The uses his kits have left, and those the spell may spend: in a fight all of them, between fights what is over the uses kept for his fights
    private (int Left, int Free) Uses(GameState state, bool inFight)
    {
        var (left, full) = Remedies.KitUses(state, _scratch, _held);
        return (left, inFight ? left : Math.Max(0, left - RemedyPick.KeptForFights(full)));
    }

    // What a point of health costs him to heal, and how much he can heal so: with the best kit he holds, else with Heal Self while the mana pays. What is over that comes back lying down
    private (double Seconds, double Stamina, double Most) HealCost(GameState state, uint health, uint healthMax, uint staminaMax, double mana, int uses)
    {
        var kit = uses > 0 ? BestKit(state, health / 2, healthMax, staminaMax) : default;
        var after = mana - _levels[0].Info.BaseMana;
        var self = BestHealSelf(state, healthMax - (health / 2), after);
        var most = (uses * kit.PerUse) + (self is { } heal ? Math.Floor(after / heal.Info.BaseMana) * heal.PerCast : 0);
        return kit.PerSecond > 0 ? (1 / kit.PerSecond, FieldHeal.StaminaShare, most) : self is { PerSecond: > 0 } spell ? (1 / spell.PerSecond, 0, most) : default;
    }

    // What he holds to heal with in a fight once the cast has taken its health and given its stamina
    private HealStock HealsAfter(GameState state, in WindPick pick, uint health, uint healthMax, int floorPercent)
    {
        Remedies.Held(state, _scratch, Remedies.Health, _held, out _);
        _ = RecoveryRules.ReadHealingSkill(state.Self.Qualities, out var healing, out var specialised);
        return FieldHeal.Stock(_held, new FieldHealInput(FieldHeal.From(health - pick.Takes, healthMax, floorPercent), healthMax, pick.Gives, healing, specialised, CombatModes.Melee, default));
    }

    // The health a second and a use of the best kit he holds
    private (double PerSecond, double PerUse) BestKit(GameState state, uint health, uint healthMax, uint stamina)
    {
        Remedies.Held(state, _scratch, Remedies.Health, _held, out _);
        _ = RecoveryRules.ReadHealingSkill(state.Self.Qualities, out var healing, out var specialised);
        var input = new FieldHealInput(health, healthMax, stamina, healing, specialised, CombatModes.NonCombat, default);
        var best = (PerSecond: 0.0, PerUse: 0.0);
        foreach (var one in _held)
        {
            if (one.IsKit && FieldHeal.Kit(in one, in input) is var candidate && HealPick.Sustained(in candidate) is var perSecond && perSecond > best.PerSecond)
            {
                best = (perSecond, candidate.Chance * candidate.Heal);
            }
        }

        return best;
    }

    private (SpellInfo Info, double PerSecond, double PerCast)? BestHealSelf(GameState state, double missing, double mana)
    {
        (SpellInfo Info, double PerSecond, double PerCast)? best = null;
        var ids = VitalsMeans.HealSelf;
        for (var i = 0; i < ids.Count; i++)
        {
            if (state.Self.Spellbook.Knows(ids[i]) && _spells.TryGetValue(ids[i], out var info) && info.BaseMana <= mana && BuffStatMods.HealOf(ids[i]) is { } row
                && GearCasts.TryCurrentSkill(state.Self.Qualities, GearCasts.SkillOf(info.School), out var skill, out _) && BuffPasses.For(state).HasComponents(state, info))
            {
                var perCast = Math.Min(missing, row.Boost + (row.Variance / 2.0)) * GearCasts.Chance(skill, info.Power);
                var perSecond = perCast / MeasuredHeals.SelfSecondsSeedOf(i + 1);
                best = best is { } other && other.PerSecond >= perSecond ? best : (info, perSecond, perCast);
            }
        }

        return best;
    }

    /// <summary>Heal Self with the caster in his hand anyway: where it heals more a second than his best kit, the stamina that kit takes counted, and his mana pays for it and for the next cast of the spell. With no use of a kit to spend the health goes before that cast.</summary>
    private SpellInfo? HealSelf(IGameSessionView session, double now)
    {
        var state = session.State;
        var q = state.Self.Qualities;
        if (!q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var max) || health >= Math.Min(_goal.Health, max) || !q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _) || !q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _))
        {
            return null;
        }

        var rest = VitalsPolicy.Regen(VitalsPolicy.StaminaAtOne, PullRestRule.HealthStance(RestPosture.Lie), VitalsPolicy.RegenMultipliers(q).Stamina);
        var kit = Uses(state, inFight: false).Free > 0 ? BestKit(state, health, max, stamina).PerSecond : 0;
        var withKit = kit > 0 ? (1 / kit) + (FieldHeal.StaminaShare / rest) : double.PositiveInfinity;
        return BestHealSelf(state, max - health, mana - BuffPasses.For(state).ManaOwed(now, ahead: true) - (kit > 0 ? _pick.Level.Info.BaseMana : 0)) is { PerSecond: > 0 } heal && 1 / heal.PerSecond < withKit ? heal.Info : null;
    }

    /// <summary>Reads ACE's line of a transfer on oneself: "You cast X on yourself and lose N points of health and also gain M points of stamina".</summary>
    /// <param name="text">The line.</param>
    /// <param name="took">The health.</param>
    /// <param name="gave">The stamina.</param>
    internal static bool TryParse(string? text, out uint took, out uint gave)
    {
        const string Lose = " on yourself and lose ";
        const string Gain = " points of health and also gain ";
        const string End = " points of stamina";
        (took, gave) = (0, 0);
        if (text is null || !text.StartsWith("You cast ", StringComparison.Ordinal) || text.IndexOf(Lose, StringComparison.Ordinal) is not (> 0 and var lose) || text.IndexOf(Gain, StringComparison.Ordinal) is not (> 0 and var gain) || gain < lose
            || text.IndexOf(End, gain + Gain.Length, StringComparison.Ordinal) is not (> 0 and var end))
        {
            return false;
        }

        return uint.TryParse(text.AsSpan(lose + Lose.Length, gain - lose - Lose.Length), NumberStyles.None, CultureInfo.InvariantCulture, out took)
            & uint.TryParse(text.AsSpan(gain + Gain.Length, end - gain - Gain.Length), NumberStyles.None, CultureInfo.InvariantCulture, out gave);
    }
}
