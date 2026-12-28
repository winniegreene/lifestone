using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Quartermaster;

namespace Lifestone.Client.Session.Mage;

/// <summary>Where a <see cref="HandsRun"/> is.</summary>
public enum HandsStatus
{
    /// <summary>An action is under way: step again.</summary>
    Running,

    /// <summary>The role can fight with what the hands hold (<see cref="RoleHands.Armed"/>). <see cref="HandsRun.Gap"/> names the piece of its rule that is missing, if any.</summary>
    Done,

    /// <summary>It cannot, and <see cref="HandsRun.Why"/> names the piece and the reason.</summary>
    Failed,
}

/// <summary>
/// Puts in the hands what the role fights with (<see cref="RoleHands"/>), stepped by a caller each frame; every caller that fills the hands runs this one. The war mage's half wields the caster <see cref="HeldCaster.Rearm"/> names.
/// The swordsman's reads each weapon and shield it holds, then chooses the next action from the state: peace, what is in the way to a pack, the weapon, the shield, each checked after.
/// </summary>
/// <remarks>
/// The hands are emptied in peace: in a combat mode ACE changes the mode with each weapon that leaves the hand (<c>TryDequipObjectWithNetworking</c>, Player_Inventory.cs 396-453 @95ef426d). It never takes a piece off by itself: a wand beside a
/// weapon or a shield is refused (<c>CheckWeaponCollision</c>, 1878-2056). A weapon or shield the server refuses is passed over by name and the next best goes on.
/// </remarks>
/// <param name="against">The creature class the weapon is chosen for (<see cref="RoleHands.InPackAgainst"/>), or 0: the creatures of the ground.</param>
public sealed class HandsRun(uint against = 0)
{
    /// <summary>The longest the swordsman's half may take: a wield is a second or two on ACE, and it sends at most a handful.</summary>
    public const double MaxSeconds = 60.0;

    /// <summary>How long the read model may lag a confirmed action.</summary>
    public const double SettleSeconds = 3.0;

    private readonly Dictionary<uint, bool> _read = []; // the pieces read in this run, and whether each was in the hands then
    private readonly Dictionary<uint, string> _refused = [];
    private readonly HashSet<uint> _tried = []; // the weapons this run put into the hand
    private readonly List<string> _did = [];
    private ActionHandle? _pending;
    private Func<GameState, bool>? _shows; // the check after of the action in flight
    private uint _piece; // the weapon or shield the action in flight puts on, 0 for any other action
    private bool _reads; // the action in flight only reads: it is no change
    private double _start = double.NaN;
    private double _answered = double.NaN;

    /// <summary>The action under way, for a caller's own time limit.</summary>
    public string What { get; private set; } = string.Empty;

    /// <summary>What was done and what the hands hold, or why they do not.</summary>
    public string Why { get; private set; } = string.Empty;

    /// <summary>After <see cref="HandsStatus.Done"/>: a weapon of the role's skill, or a shield it holds, that is not in the hands, with the reason; null when none is missing.</summary>
    public string? Gap { get; private set; }

    /// <summary>True once something was put on or put away.</summary>
    public bool Changed => _did.Count > 0;

    /// <summary>The weapons and shields put on.</summary>
    public int PutOnCount { get; private set; }

    /// <summary>One step at the session clock's <paramref name="now"/>.</summary>
    /// <param name="session">The session.</param>
    /// <param name="now">The session clock's seconds.</param>
    public HandsStatus Step(IGameSessionView session, double now)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.State.Policy.Role.Attack == RoleAttack.Swing ? WeaponAndShield(session, now) : Caster(session);
    }

    private HandsStatus Caster(IGameSessionView session)
    {
        var state = session.State;
        if (_pending is null)
        {
            if (HeldCaster.Held(state))
            {
                return End(HandsStatus.Done, "a caster is held already: nothing to wield");
            }

            // The self-equip's pick of the casters in the packs, else the usable one with the best war factor, else any.
            if (HeldCaster.Rearm(state, Wardrobe.For(state).RearmJudge(), out var why) is not { } caster)
            {
                return End(HandsStatus.Failed, "no caster to wield: " + why);
            }

            What = "wield " + why;
            var wield = new WieldResult();
            _pending = Wardrobe.Send(session, new WieldRequest(caster.Guid) { Name = caster.Name, Location = SelfEquipJudge.Held }, wield); // the wield routine's check before, slot and send; the check after is below
            return _pending is null ? End(HandsStatus.Failed, What + ": " + wield.Why) : HandsStatus.Running;
        }

        if (_pending.Outcome is not { } outcome)
        {
            return HandsStatus.Running;
        }

        _did.Add(What);
        return HeldCaster.Held(state)
            ? End(HandsStatus.Done, What + ": " + Describe(outcome) + "; a caster is held now")
            : End(HandsStatus.Failed, What + ": " + Describe(outcome) + "; the hands still hold no caster");
    }

    private HandsStatus WeaponAndShield(IGameSessionView session, double now)
    {
        var state = session.State;
        _start = double.IsNaN(_start) ? now : _start;
        if (now - _start > MaxSeconds)
        {
            return End(HandsStatus.Failed, Text($"weapon and shield: not in the hands within {MaxSeconds:0} s ({(session.Actions.BusyReason is { } busy ? "the player is busy: " + busy : What)}); the hands hold {RoleHands.Names(state)}"));
        }

        if (_pending is not null && !Answered(state, now, out var failed))
        {
            return failed is null ? HandsStatus.Running : End(HandsStatus.Failed, failed);
        }

        if (session.Actions.BusyReason is not null || !state.Self.Qualities.IsKnown)
        {
            return HandsStatus.Running; // ACE refuses a move sent into the player's busy chain; MaxSeconds bounds the wait
        }

        return Read(session) || Act(session) ? HandsStatus.Running : Judge(state);
    }

    /// <summary>True when the action in flight ended and its effect is settled; <paramref name="failed"/> is set when the run cannot go on without it.</summary>
    private bool Answered(GameState state, double now, out string? failed)
    {
        failed = null;
        if (_pending!.Outcome is not { } outcome)
        {
            return false;
        }

        _answered = double.IsNaN(_answered) ? now : _answered;
        var shown = _shows!(state);
        if (!shown && outcome.Succeeded && now - _answered <= SettleSeconds)
        {
            return false; // confirmed, and the read model does not show it yet
        }

        var piece = _piece;
        (_pending, _shows, _piece, _answered) = (null, null, 0, double.NaN);
        if (shown)
        {
            if (!_reads)
            {
                _did.Add(What);
                if (piece != 0)
                {
                    PutOnCount++;
                    _tried.Add(piece);
                }
            }

            return true;
        }

        if (piece == 0)
        {
            failed = $"{What}: {Describe(outcome)}; the hands hold {RoleHands.Names(state)}";
            return false;
        }

        _refused[piece] = $"was not put on ({Describe(outcome)})";
        return true;
    }

    /// <summary>
    /// Asks the server for the next weapon or shield not read yet; false when there is none left. With a choice of weapons each is read where it lies now, and again when it moved: the numbers differ in the hand
    /// (<see cref="WeaponJudge.Of"/>).
    /// </summary>
    private bool Read(IGameSessionView session)
    {
        var state = session.State;
        var candidates = RoleHands.Candidates(state);
        var choice = candidates.Count(RoleHands.IsWeapon) > 1;
        foreach (var c in candidates)
        {
            var inHand = RoleHands.InHand(state, c.Guid);
            var known = _read.TryGetValue(c.Guid, out var readInHand);
            if (choice && RoleHands.IsWeapon(c) ? !known || readInHand != inHand : !known && c.Appraisal is null)
            {
                _read[c.Guid] = inHand;
                Sent(Text($"read '{c.Name}' 0x{c.Guid:X8}"), session.Actions.Identify(c.Guid, ActionSource.Automation), static _ => true);
                _reads = true;
                return true;
            }
        }

        return false;
    }

    /// <summary>Sends the next action the state asks for; false when there is none left. The weapon goes before the shield, and each hand is filled before the other is emptied, so one free slot is enough for both.</summary>
    private bool Act(IGameSessionView session)
    {
        const uint ShieldArm = (uint)EquipMask.Shield;
        var pick = RoleHands.Pick(session.State, _refused, against);
        return pick.Weapon is { } weapon
            && (Fill(session, weapon, RoleHands.MainHand, (uint)EquipMask.MeleeWeapon, "weapon") || (pick.Shield is { } shield && Fill(session, shield, ShieldArm, ShieldArm, "shield")));
    }

    /// <summary>The next action that brings <paramref name="wanted"/> into the <paramref name="hand"/>: what is in its way there goes to a pack first. False when it is there. One that cannot go on is passed over by name.</summary>
    private bool Fill(IGameSessionView session, GearCandidate wanted, uint hand, uint slot, string what)
    {
        var state = session.State;
        if (SelfEquipJudge.Worn(state).FirstOrDefault(p => (p.Location & hand) != 0 && p.Guid != wanted.Guid) is { } piece)
        {
            var name = Text($"'{piece.Name}' 0x{piece.Guid:X8}");
            if (Wardrobe.For(state).IsPinned(piece.Guid))
            {
                _refused[wanted.Guid] = $"cannot go on: {name} is pinned in the hand";
                return Act(session);
            }

            if (state.Self.Qualities.CombatMode is CombatModes.Melee or CombatModes.Missile or CombatModes.Magic)
            {
                Sent("peace", session.Actions.SetCombatMode(CombatMode.NonCombat, ActionSource.Automation), static s => s.Self.Qualities.CombatMode == CombatModes.NonCombat);
                return true;
            }

            var into = PackLayout.PackWithRoom(state);
            if (into == 0)
            {
                _refused[wanted.Guid] = $"cannot go on: no pack has a free slot for {name} in the hand";
                return Act(session);
            }

            if (_tried.Contains(piece.Guid))
            {
                _refused[piece.Guid] = "was put on and reads worse in the hand"; // or the two would change places until the run's time is up
            }

            Sent("put away " + name, Wardrobe.SendTakeOff(session, new WieldBlocker(piece.Guid, piece.Name) { Into = into }), s => !RoleHands.InHand(s, piece.Guid));
            return true;
        }

        return PutOn(session, wanted, slot, what);
    }

    private bool PutOn(IGameSessionView session, GearCandidate piece, uint slot, string what)
    {
        if (RoleHands.InHand(session.State, piece.Guid))
        {
            return false;
        }

        var result = new WieldResult();
        if (Wardrobe.Send(session, new WieldRequest(piece.Guid) { Name = piece.Name, Location = slot }, result) is not { } handle)
        {
            _refused[piece.Guid] = "was not put on (" + result.Why + ")";
            return Act(session);
        }

        Sent(Text($"wield the {what} '{piece.Name}' 0x{piece.Guid:X8}"), handle, s => s.Self.Inventory.TryGetEquipped(piece.Guid, out var e) && (e.Location & slot) != 0);
        _piece = piece.Guid;
        return true;
    }

    private HandsStatus Judge(GameState state)
    {
        var pick = RoleHands.Pick(state, _refused, against);
        var done = _did.Count == 0 ? "nothing to do" : string.Join(", ", _did);
        var choice = $"weapon: {pick.WeaponWhy}; shield: {pick.ShieldWhy}";
        if (!RoleHands.Armed(state))
        {
            return End(HandsStatus.Failed, $"the hands hold {RoleHands.Names(state)}: {choice}; {done}");
        }

        Gap = pick.Weapon is null ? "weapon: " + pick.WeaponWhy
            : pick.Shield is null && RoleHands.Candidates(state).Any(RoleHands.IsShield) ? "shield: " + pick.ShieldWhy
            : null;
        if (!RoleHands.Missing(state).Any)
        {
            HandsAside.Of(state).Clear(); // what a cut swap put aside is judged with the rest: the hands hold the rule's choice now. A piece the server refused stays on the list, to be asked for again
        }

        return End(HandsStatus.Done, $"the hands hold {RoleHands.Names(state)}: {done}; {choice}");
    }

    private void Sent(string what, ActionHandle handle, Func<GameState, bool> shows) => (What, _pending, _shows, _piece, _reads) = (what, handle, shows, 0, false);

    private HandsStatus End(HandsStatus status, string why)
    {
        Why = why;
        return status;
    }

    private static string Describe(ActionOutcome outcome) => outcome.Kind + (outcome.Detail is null ? string.Empty : " (" + outcome.Detail + ")");

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
