using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Fighter;

/// <summary>Which half of the swap a <see cref="CasterSwap"/> runs.</summary>
public enum SwapDirection
{
    /// <summary>Peace, the shield, the ammunition and the weapon to a pack, the caster wielded, the magic combat mode entered.</summary>
    In,

    /// <summary>Peace, the caster to a pack, the weapon wielded again, then the shield or the ammunition.</summary>
    Out,
}

/// <summary>Where a <see cref="CasterSwap"/> is.</summary>
public enum SwapStatus
{
    /// <summary>No half has been begun, or the last one ended and nothing runs.</summary>
    Idle,

    /// <summary>A half is under way: step again.</summary>
    Running,

    /// <summary>The half reached its goal (<see cref="CasterSwap.Seconds"/> and <see cref="CasterSwap.Fields"/> are set).</summary>
    Done,

    /// <summary>A step failed (<see cref="CasterSwap.Failure"/> names it, <c>swap:&lt;step&gt;</c>); a failed <see cref="SwapDirection.In"/> has already put the weapon back and the player in peace as far as the server allowed.</summary>
    Failed,
}

/// <summary>
/// The caster swap: how a character that holds a weapon casts (docs/hazzard.md, "His own buffs"). ACE keeps a player in the magic combat mode only with a caster in the hand (<c>Player_Combat.cs</c> 872-882 @95ef426d), and a caster and a
/// weapon or a shield refuse each other (<c>CheckWeaponCollision</c>, <c>Player_Inventory.cs</c> 1878-2056). So this machine empties the hands, puts the caster in, and fills them again after. What the hands are is
/// <see cref="SwapHands"/>, and what was taken out of them is <see cref="HandsAside"/>.
/// </summary>
/// <remarks>
/// <para><b>In</b>: <c>peace</c> when something has to come off in a combat mode, <c>unwield-shield</c>, <c>unwield-ammo</c>, <c>unwield-weapon</c>, <c>wield-caster</c>, <c>magic-mode</c>. <b>Out</b>: <c>peace</c>, <c>unwield-caster</c>,
/// <c>wield-weapon</c>, <c>wield-shield</c>, <c>wield-ammo</c>. The hands are emptied in peace: in a combat mode ACE changes the mode with each piece that leaves the hand (<c>TryDequipObjectWithNetworking</c>, <c>Player_Inventory.cs</c>
/// 396-453) and with each that goes in (<c>TryShuffleStance</c>, 252).</para>
/// <para><b>Room.</b> ACE takes a piece off before it looks for a place, and a put into a full pack then leaves it in a pack the client is not told of, or in none (<c>DoHandleActionPutItemInContainer</c>, <c>Player_Inventory.cs</c>
/// 1268-1345). So the swap counts the free slots its pieces need before the first comes off (<c>swap:no-room</c>), and names a pack with a free slot for each.</para>
/// <para>Each step is one action waited for, then the read model is read again to choose the next. A step that confirms while the read model still shows the old state waits <see cref="SettleSeconds"/> and then fails; a half is bounded by
/// <see cref="MaxHalfSeconds"/> and <see cref="MaxSteps"/>. A failure is named <c>swap:&lt;step&gt;</c> and never retried but for a busy answer. A failed In half runs the Out half as a restore, so the hands are filled again as far as the server allows.</para>
/// <para><b>The busy wait.</b> ACE refuses an item move sent into the player's busy chain (<c>Player.IsBusy</c>): before each action the swap waits while <see cref="IActionApi.BusyReason"/> names one, at most <see cref="BusyWaitSeconds"/>
/// (<c>swap:busy-wait</c> past it, nothing sent). ACE stays busy after the UseDone of a scroll too (<c>Scroll.ActOnUse</c>, <c>Scroll.cs</c> 118-124): a step it answers "You're too busy!" goes again after
/// <see cref="ResupplyRun.BusyPauseSeconds"/>, at most <see cref="ResupplyRun.BusyResends"/> times in a half.</para>
/// <para>Every send is <see cref="ActionSource.Automation"/>, so the kill switch and the dry run stop a swap where it stands. The pieces stay noted, and the next swap out, or whatever fills the hands (<see cref="HandsRun"/>), puts them back.</para>
/// </remarks>
public sealed class CasterSwap
{
    /// <summary>The log category of the swap's lines.</summary>
    public const string LogCategory = "swap";

    /// <summary>The seconds the read model may lag a confirmed step before the swap fails it.</summary>
    public const double SettleSeconds = 3.0;

    /// <summary>The seconds one half may take (a wield or unwield is a second or two on ACE).</summary>
    public const double MaxHalfSeconds = 60.0;

    /// <summary>The most actions one half may send (a loud bound against a loop that never reaches its goal).</summary>
    public const int MaxSteps = 12;

    /// <summary>The most seconds the swap waits for <see cref="IActionApi.BusyReason"/> to clear before an action (<see cref="RecallHome.BusyWaitSeconds"/>'s bound).</summary>
    public const double BusyWaitSeconds = RecallHome.BusyWaitSeconds;

    private const EquipMask MeleeSlots = EquipMask.MeleeWeapon | EquipMask.TwoHanded;
    private const EquipMask AmmoSlot = EquipMask.MissileAmmo;
    private const EquipMask HeldSlot = EquipMask.Held;

    private readonly IActionApi _actions;
    private readonly GameState _state;
    private readonly SwapHands _hands;
    private readonly ILogSink _log;
    private readonly List<uint> _scratch = [];
    private readonly List<string> _sent = [];

    private SwapDirection _direction;
    private bool _restoring;
    private ActionHandle? _pending;
    private string _pendingStep = string.Empty;
    private string? _lastKey;
    private double _settleSince;
    private double _halfStart;
    private int _halfSteps;
    private double _seconds;
    private string? _firstFailure;
    private string? _firstDetail;
    private double _busySince = double.NaN;
    private long _sentMark; // the chat's lines at the last send
    private int _busyAgain;
    private double _againAt = double.NegativeInfinity;
    private string _lack = string.Empty; // why the next step has no action
    private bool _turnBack;
    private List<(uint Guid, EquipMask Location)>? _targets; // what this Out half puts on, read once the caster is out of the hand

    /// <summary>A swap of <paramref name="hands"/> over an Action API and a read model.</summary>
    /// <param name="actions">The Action API the wields, unwields and combat-mode changes go through.</param>
    /// <param name="state">The read model.</param>
    /// <param name="hands">What the hands swap.</param>
    /// <param name="log">Where the swap logs.</param>
    public CasterSwap(IActionApi actions, GameState state, SwapHands hands, ILogSink log)
    {
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _hands = hands ?? throw new ArgumentNullException(nameof(hands));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>A swap over an Action API and a read model for the fighter whose kit is <paramref name="kit"/>.</summary>
    /// <param name="actions">The Action API the wields, unwields and combat-mode changes go through.</param>
    /// <param name="state">The read model.</param>
    /// <param name="kit">The fighter's kit, with a caster in it.</param>
    /// <param name="log">Where the swap logs.</param>
    public CasterSwap(IActionApi actions, GameState state, FighterKit kit, ILogSink log)
        : this(actions, state, SwapHands.Of(kit), log)
    {
    }

    /// <summary>The swap of the character of <paramref name="state"/> by its hands (<see cref="SwapHands.For"/>), or null when it swaps none.</summary>
    /// <param name="actions">The Action API.</param>
    /// <param name="state">The read model.</param>
    /// <param name="template">The gate fighter the character is, or null.</param>
    /// <param name="log">The log.</param>
    public static CasterSwap? For(IActionApi actions, GameState state, FighterTemplate? template, ILogSink log) =>
        SwapHands.For(state, template) is { } hands ? new CasterSwap(actions, state, hands, log) : null;

    /// <summary>The swap for what the character casts away from a buff pass (a heal, a recall, a lifestone's tie), or null: a mage holds its caster there, and a role that casts nothing in the field never swaps for it.</summary>
    /// <param name="actions">The Action API.</param>
    /// <param name="state">The read model.</param>
    /// <param name="template">The gate fighter the character is, or null.</param>
    /// <param name="log">The log.</param>
    public static CasterSwap? InTheField(IActionApi actions, GameState state, FighterTemplate? template, ILogSink log)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.Policy.Role.CastsInTheField ? For(actions, state, template, log) : null;
    }

    /// <summary>The swap for a fighter template, or null when the template has no caster in its kit (the Hunter).</summary>
    /// <param name="template">The template, or null.</param>
    /// <param name="actions">The Action API.</param>
    /// <param name="state">The read model.</param>
    /// <param name="log">The log.</param>
    public static CasterSwap? For(FighterTemplate? template, IActionApi actions, GameState state, ILogSink log) =>
        template is { Kit.HasCaster: true } ? new CasterSwap(actions, state, template.Kit, log) : null;

    /// <summary>The swap for the character named <paramref name="characterName"/>, or null for the mage (it wields its wand), the Hunter and any other character.</summary>
    /// <param name="characterName">The character's name as the read model holds it, or null.</param>
    /// <param name="actions">The Action API.</param>
    /// <param name="state">The read model.</param>
    /// <param name="log">The log.</param>
    public static CasterSwap? ForCharacter(string? characterName, IActionApi actions, GameState state, ILogSink log) =>
        For(FighterTemplate.ForName(characterName), actions, state, log);

    /// <summary>Where the swap is.</summary>
    public SwapStatus Status { get; private set; }

    /// <summary>The half under way or last run.</summary>
    public SwapDirection Direction => _direction;

    /// <summary>The first failure as <c>swap:&lt;step&gt;</c> (<c>swap:wield-caster</c>), or null. Cleared by the next <see cref="SwapDirection.In"/> half.</summary>
    public string? Failure { get; private set; }

    /// <summary>The sentence behind <see cref="Failure"/> (the outcome's kind and detail), or null.</summary>
    public string? Detail { get; private set; }

    /// <summary>The step names of every action sent since the last In half began, in order.</summary>
    public IReadOnlyList<string> Steps => _sent;

    /// <summary>True when the In half moved at least one item (a weapon aside or the caster into the hand): <c>swapped=yes</c>. False for a fighter that already held the caster.</summary>
    public bool Swapped { get; private set; }

    /// <summary>The session seconds spent in the halves that ended since the last In half began (<c>swap_s</c>).</summary>
    public double Seconds => _seconds;

    /// <summary>The verdict fields: <c>swapped=yes|no swap_s=&lt;n&gt;</c> (and <c>swap_why=swap:&lt;step&gt;</c> after a failure).</summary>
    public string Fields =>
        string.Create(CultureInfo.InvariantCulture, $"swapped={(Swapped ? "yes" : "no")} swap_s={_seconds:0.0}{(Failure is null ? string.Empty : " swap_why=" + Failure)}");

    /// <summary>True when the caster is wielded now.</summary>
    public bool CasterWielded => _hands.FindCaster(_state, out _, out var wielded, out _) && wielded;

    /// <summary>True when the caster is held (pack or hand): a swap can run.</summary>
    public bool CasterHeld => _hands.FindCaster(_state, out _, out _, out _);

    /// <summary>Why no caster can go into the hand now, as the In half's step and its reason: none is held, or the packs have no room for what has to come off. Null when one can, or is in the hand.</summary>
    public (string Step, string Why)? Lack()
    {
        if (!_hands.FindCaster(_state, out _, out _, out var why))
        {
            return ("caster-missing", why);
        }

        var off = PutAway();
        return off.Count > 0 && PackView.ReceiveRoom(_state) is var free && free < off.Count
            ? ("no-room", string.Create(CultureInfo.InvariantCulture, $"{off.Count} free pack slots are needed for {string.Join(" and ", off.Select(p => Name(p.Guid)))}, and the packs have {free}: nothing is taken off"))
            : null;
    }

    /// <summary>Begins a half. An In half clears the record of the last swap. Returns false when a half is already running.</summary>
    /// <param name="direction">The half.</param>
    /// <param name="now">The session clock's time.</param>
    public bool Begin(SwapDirection direction, double now)
    {
        if (Status == SwapStatus.Running)
        {
            return false;
        }

        if (direction == SwapDirection.In)
        {
            _sent.Clear();
            _seconds = 0;
            Swapped = false;
            Failure = null;
            Detail = null;
            _firstFailure = null;
            _firstDetail = null;
            _restoring = false;
            HandsAside.Of(_state).Left = false;
            HandsAside.Of(_state).Note(_state, _hands);
        }

        Start(direction, now);
        return true;
    }

    /// <summary>Turns a running In half round after the action in flight: the hands are filled again and the half that ends is an Out half. False when no In half runs.</summary>
    public bool TurnBack()
    {
        _turnBack = Status == SwapStatus.Running && _direction == SwapDirection.In;
        return _turnBack;
    }

    /// <summary>
    /// Advances the half: reads the action in flight, then looks at the read model, sends the next step or ends the half. Call every frame while <see cref="SwapStatus.Running"/>; it allocates nothing while an action is in flight.
    /// </summary>
    /// <param name="now">The session clock's time.</param>
    public SwapStatus Step(double now)
    {
        if (Status != SwapStatus.Running)
        {
            return Status;
        }

        if (_pending is not null)
        {
            if (_pending.Outcome is not { } outcome)
            {
                return CheckClock(now);
            }

            _pending = null;
            if (!outcome.Succeeded)
            {
                if (_busyAgain < ResupplyRun.BusyResends && _state.Chat.Gives(WeenieErrorText.YoureTooBusy, _sentMark))
                {
                    _busyAgain++;
                    (_lastKey, _againAt) = (null, now + ResupplyRun.BusyPauseSeconds);
                    _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"swap:{_pendingStep}: the server answered \"You're too busy!\": it goes again in {ResupplyRun.BusyPauseSeconds:0.#} s ({_busyAgain} of {ResupplyRun.BusyResends})"));
                    return Status;
                }

                return Fail(_pendingStep, outcome.Kind + (outcome.Code == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" (code 0x{outcome.Code:X})")) + (outcome.Detail is null ? string.Empty : ": " + outcome.Detail), now);
            }

            _settleSince = now;
        }

        if (_turnBack)
        {
            _seconds += Math.Max(0, now - _halfStart);
            _log.Info(LogCategory, "swap in: turned round, the hands are filled again");
            Start(SwapDirection.Out, now);
        }

        if (CheckClock(now) != SwapStatus.Running)
        {
            return Status;
        }

        var next = _direction == SwapDirection.In ? DecideIn(out var action) : DecideOut(out action);
        if (next is null)
        {
            return Complete(now);
        }

        if (action is null)
        {
            return Fail(StepOf(next), _lack, now);
        }

        if (string.Equals(next, _lastKey, StringComparison.Ordinal))
        {
            // The action confirmed, but the read model still shows the old state: give it a moment, then name the step.
            return now - _settleSince > SettleSeconds
                ? Fail(StepOf(next), "the step was confirmed but the read model still shows the old state after " + SettleSeconds.ToString("0.#", CultureInfo.InvariantCulture) + " s", now)
                : Status;
        }

        if (now < _againAt)
        {
            return Status;
        }

        // The busy wait (M4 fresh-gate fix): never send into ACE's busy chain (a potion's Ready, a move's chain); bounded, then one send.
        if (_actions.BusyReason is { } busy)
        {
            if (double.IsNaN(_busySince))
            {
                _busySince = now;
                _log.Info(LogCategory, "swap:busy-wait: the player is busy (" + busy + "); " + StepOf(next) + " waits up to " + BusyWaitSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
            }

            return now - _busySince > BusyWaitSeconds
                ? Fail("busy-wait", "the player was still busy after " + BusyWaitSeconds.ToString("0", CultureInfo.InvariantCulture) + " s (" + busy + "); " + StepOf(next) + " was not sent", now)
                : Status;
        }

        if (!double.IsNaN(_busySince))
        {
            _log.Info(LogCategory, "swap:busy-wait: the player is free after " + (now - _busySince).ToString("0.00", CultureInfo.InvariantCulture) + " s");
            _busySince = double.NaN;
        }

        if (++_halfSteps > MaxSteps)
        {
            return Fail(StepOf(next), "more than " + MaxSteps.ToString(CultureInfo.InvariantCulture) + " actions in one half", now);
        }

        _lastKey = next;
        _pendingStep = StepOf(next);
        _sent.Add(_pendingStep);
        if (_direction == SwapDirection.In && _pendingStep is not ("magic-mode" or "peace"))
        {
            Swapped = true;
        }

        _sentMark = _state.Chat.Total;
        _log.Info(LogCategory, "swap " + _direction.ToString().ToLowerInvariant() + ": " + _pendingStep + (_restoring ? " (restoring after " + _firstFailure + ")" : string.Empty));
        _pending = action();
        return Status;
    }

    // ------------------------------------------------------------------------------------------------ the In half

    /// <summary>The key of the next In step (<c>step:guid</c>) with its action, or null when the goal holds (the hands empty but for the caster, the magic mode). A key with no action is a lack, which <c>_lack</c> says.</summary>
    private string? DecideIn(out Func<ActionHandle>? action)
    {
        action = null;
        var off = PutAway();
        if (off.Count > 0)
        {
            if (Lack() is { } lack)
            {
                _lack = lack.Why;
                return lack.Step; // the hands are not emptied for a caster that is not there, nor into packs with no room
            }

            if (_state.Self.Qualities.CombatMode is CombatModes.Melee or CombatModes.Missile or CombatModes.Magic)
            {
                action = () => _actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
                return "peace:" + Hex(0);
            }

            return PutAway(off[0].Step, off[0].Guid, out action);
        }

        if (!_hands.FindCaster(_state, out var caster, out var wielded, out _lack))
        {
            return "caster-missing";
        }

        if (!wielded)
        {
            action = () => _actions.Wield(caster, EquipMask.Held, ActionSource.Automation);
            return "wield-caster:" + Hex(caster);
        }

        if (_state.Self.Qualities.CombatMode != CombatModes.Magic)
        {
            action = () => _actions.SetCombatMode(CombatMode.Magic, ActionSource.Automation);
            return "magic-mode:" + Hex(0);
        }

        return null;
    }

    /// <summary>What has to leave the hands before a caster goes in, in order.</summary>
    private List<(string Step, uint Guid)> PutAway()
    {
        var off = new List<(string, uint)>();
        Add("unwield-shield", EquippedAt(EquipMask.Shield));
        Add("unwield-ammo", FighterItems.WieldedAmmunition(_state));
        Add("unwield-weapon", FighterItems.WieldedLauncher(_state, _scratch)?.Guid ?? 0);
        Add("unwield-weapon", EquippedAt(MeleeSlots | HeldSlot));
        return off;

        void Add(string step, uint guid)
        {
            if (guid != 0)
            {
                off.Add((step, guid));
            }
        }
    }

    /// <summary>One piece out of the hands into a pack that has a slot for it.</summary>
    private string PutAway(string step, uint guid, out Func<ActionHandle>? action)
    {
        var into = PackLayout.PackWithRoom(_state);
        if (into == 0)
        {
            action = null;
            _lack = "no pack has a free slot for " + Name(guid);
            return "no-room";
        }

        action = into == _state.Self.Guid ? () => _actions.Unwield(guid, ActionSource.Automation) : () => _actions.MoveToPack(guid, into, 0, ActionSource.Automation);
        return step + ":" + Hex(guid);
    }

    // ------------------------------------------------------------------------------------------------ the Out half

    /// <summary>The key of the next Out step, or null when the goal holds (peace, no caster in the hand, the hands filled again).</summary>
    private string? DecideOut(out Func<ActionHandle>? action)
    {
        action = null;
        if (_state.Self.Qualities.CombatMode is not (0 or CombatModes.NonCombat))
        {
            action = () => _actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation);
            return "peace:" + Hex(0);
        }

        if (_hands.FindCaster(_state, out var caster, out var wielded, out _) && wielded)
        {
            return PutAway("unwield-caster", caster, out action);
        }

        foreach (var (guid, location) in _targets ??= Targets())
        {
            if (_state.Self.Inventory.TryGetEquipped(guid, out var held) && (held.Location & (uint)location) != 0)
            {
                continue;
            }

            var step = (location & AmmoSlot) != 0 ? "wield-ammo" : (location & EquipMask.Shield) != 0 ? "wield-shield" : "wield-weapon";
            if (!_state.Objects.Contains(guid))
            {
                _lack = "an item the swap put aside is no longer held";
                return step + ":gone";
            }

            action = () => _actions.Wield(guid, location, ActionSource.Automation);
            return step + ":" + Hex(guid);
        }

        if (_hands.Lacks(_state) is { } lacks)
        {
            _lack = lacks;
            return "wield-weapon:none";
        }

        return null;
    }

    /// <summary>What the Out half wields: the pieces a swap of this session put aside, and for a hand with none what the hands are to hold (<see cref="SwapHands.Fill"/>).</summary>
    private List<(uint Guid, EquipMask Location)> Targets()
    {
        var targets = HandsAside.Of(_state).Pieces.ToList();
        foreach (var piece in _hands.Fill(_state))
        {
            if (!targets.Exists(t => HandsAside.SameHand(t.Location, piece.Location)))
            {
                targets.Add(piece);
            }
        }

        return targets;
    }

    // ------------------------------------------------------------------------------------------------ plumbing

    private void Start(SwapDirection direction, double now)
    {
        _direction = direction;
        _pending = null;
        _lastKey = null;
        _halfStart = now;
        _halfSteps = 0;
        (_busyAgain, _againAt) = (0, double.NegativeInfinity);
        _settleSince = now;
        _busySince = double.NaN;
        _targets = null;
        _turnBack = false;
        Status = SwapStatus.Running;
        HandsAside.Of(_state).Move = direction == SwapDirection.In ? HandsMove.PuttingAway : HandsMove.TakingBack;
    }

    private SwapStatus CheckClock(double now) =>
        now - _halfStart > MaxHalfSeconds
            ? Fail(string.IsNullOrEmpty(_pendingStep) ? "timeout" : _pendingStep, "the half did not end within " + MaxHalfSeconds.ToString("0", CultureInfo.InvariantCulture) + " s", now)
            : Status;

    private SwapStatus Complete(double now)
    {
        _seconds += Math.Max(0, now - _halfStart);
        _pending = null;
        HandsAside.Of(_state).Move = _direction == SwapDirection.In ? HandsMove.Aside : HandsMove.None;
        if (_restoring)
        {
            _restoring = false;
            Failure = _firstFailure;
            Detail = _firstDetail;
            Status = SwapStatus.Failed;
            _log.Warn(LogCategory, $"swap restored after {Failure}: the weapon is wielded again and the player is in peace; {Fields}");
            return Status;
        }

        Status = SwapStatus.Done;
        _log.Info(LogCategory, $"swap {_direction.ToString().ToLowerInvariant()} done: {Fields}");
        return Status;
    }

    private SwapStatus Fail(string step, string detail, double now)
    {
        var failure = "swap:" + step;
        _pending = null;
        _log.Warn(LogCategory, $"FAILED {failure}: {detail}");
        if (_restoring)
        {
            // The restore itself failed: no second restore and no retry; the first failure stays the reason.
            _seconds += Math.Max(0, now - _halfStart);
            _restoring = false;
            Failure = _firstFailure;
            Detail = (_firstDetail ?? string.Empty) + "; the restore then failed at " + failure + ": " + detail;
            Status = SwapStatus.Failed;
            (HandsAside.Of(_state).Move, HandsAside.Of(_state).Left) = (HandsMove.None, true);
            return Status;
        }

        if (_direction == SwapDirection.In)
        {
            // Put the weapon back and the player in peace as far as the server allows (the same steps as the Out half, logged), then report the failure.
            _seconds += Math.Max(0, now - _halfStart);
            (_firstFailure, _firstDetail) = (failure, detail);
            _restoring = true;
            HandsAside.Of(_state).Uncast = true;
            Start(SwapDirection.Out, now);
            return Status;
        }

        _seconds += Math.Max(0, now - _halfStart);
        Failure = failure;
        Detail = detail;
        Status = SwapStatus.Failed;
        (HandsAside.Of(_state).Move, HandsAside.Of(_state).Left) = (HandsMove.None, true);
        return Status;
    }

    /// <summary>The step name of a decision key (<c>wield-caster:0000ABCD</c> is <c>wield-caster</c>).</summary>
    private static string StepOf(string key) => key.Contains(':', StringComparison.Ordinal) ? key[..key.IndexOf(':', StringComparison.Ordinal)] : key;

    private static string Hex(uint guid) => guid.ToString("X8", CultureInfo.InvariantCulture);

    private string Name(uint guid) => _state.Objects.TryGet(guid, out var o) && !string.IsNullOrEmpty(o.Name) ? "'" + o.Name + "'" : "0x" + Hex(guid);

    /// <summary>The guid of an equipped item at any of <paramref name="slots"/> that is no caster of these hands, or 0.</summary>
    private uint EquippedAt(EquipMask slots)
    {
        var equipped = _state.Self.Inventory.Equipped;
        for (var i = 0; i < equipped.Count; i++)
        {
            var entry = equipped[i];
            if ((entry.Location & (uint)slots) != 0 && !(_state.Objects.TryGet(entry.Guid, out var o) && _hands.IsCaster(o)))
            {
                return entry.Guid;
            }
        }

        return 0;
    }
}
