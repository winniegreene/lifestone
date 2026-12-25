using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.World;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The walls of every walk's plans (docs/session.md section 200.6): the session board's reader (<see cref="WalkAwareness.Reader"/>), the one for a whole run, so a trip, a quest leg, the villa trip, a hunt's walk and a fight's
/// point goal all plan round the wake disc of each creature she cannot beat alone. One a run, on its facts (<see cref="JourneyFacts.Walls"/>).
/// </summary>
public sealed class UnbeatableWalls
{
    private readonly JourneyFacts _facts;
    private readonly Dictionary<(uint Wcid, int Level), string?> _kinds = []; // each weenie class read alone on her at her level: why she cannot beat it, or null when she can
    private readonly HashSet<(uint Wcid, int Level)> _told = [];
    private readonly Dictionary<uint, (string Name, uint Wcid)> _walled = [];
    private (uint Weapon, ImmutableArray<EnchantmentDesc> Buffs) _swungWith; // what a swordsman's verdicts were read with
    private (double At, LosingRaceInput? Race) _race = (double.NaN, null);
    private readonly Func<WorldObject, CreatureRead> _read;
    private IGameSessionView? _session;
    private DatSet? _dats;
    private Action<string>? _log;

    internal UnbeatableWalls(JourneyFacts facts)
    {
        _facts = facts;
        _read = Read;
    }

    /// <summary>Makes this the reader of <paramref name="session"/>'s walks (a new session after a reconnect too); a reader already ours stays.</summary>
    /// <param name="session">The session.</param>
    /// <param name="dats">The dats, for the creatures' run speeds (none in a test without dats).</param>
    /// <param name="log">Where a new wall's line goes.</param>
    public void Install(IGameSessionView session, DatSet? dats, Action<string> log)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(log);
        _session = session;
        _dats = dats;
        _log = log;
        if (_facts.WallDeath is null && OutfitScoreDesk.For(session.State).Rating is { Tables: null } desk)
        {
            desk.MakeTables(); // on the game thread: the walls read the rating's tables, made once on their own thread
        }

        var board = session.State.Objects.WalkAwareness;
        if (!ReferenceEquals(board.Reader, _read))
        {
            board.Reader = _read;
        }
    }

    /// <summary>The creatures in view whose wake discs are walls now, by guid.</summary>
    public IReadOnlyList<(uint Guid, string Name, uint Wcid)> WalledNow() =>
        _session is not { } s ? [] : [.. _walled.Where(p => s.State.Objects.TryGet(p.Key, out _)).Select(p => (p.Key, p.Value.Name, p.Value.Wcid))];

    /// <summary>
    /// The plan's read of <paramref name="o"/>: under <c>--travel-aggro=pull</c>, one she cannot beat alone (<see cref="UnbeatableAlone"/>: its healed death chance over the 1 % bar, read once a weenie class at her level) whose Tolerance lets a
    /// passing player wake it (<see cref="WakeReach.WakeBlockingTolerance"/>), and that is not chasing her already, is a wall, with its run speed (<see cref="Pace"/>); every other is not.
    /// </summary>
    private CreatureRead Read(WorldObject o)
    {
        if (_session is not { } s || s.State.Objects.WalkAwareness.TravelAggro != TravelAggroMode.Pull)
        {
            return default;
        }

        var wcid = o.Weenie.WeenieClassId;
        if ((Bestiary.Alerting(wcid).ToleranceBits & WakeReach.WakeBlockingTolerance) != 0 || WakeReachWalk.Chasing(o, s.State.Self.Guid))
        {
            return default; // one that never wakes on a passer-by, or one awake on her already: the fight's, not the plan's
        }

        if (Swings(s.State))
        {
            ForgetWhenHeChanges(s.State);
        }

        var key = (wcid, s.State.Self.Qualities.Level);
        if (!_kinds.TryGetValue(key, out var why))
        {
            if (UnbeatableAlone(s, o) is not { } read)
            {
                return default; // not read (the rating's tables not made yet): asked again at the next plan
            }

            why = read.Why;
            _kinds[key] = why;
            if (why is not null && _told.Add(key))
            {
                _log?.Invoke(string.Create(CultureInfo.InvariantCulture, $"aggro: wall: '{o.Name}' (class {wcid}) is one she cannot beat at level {key.Level} ({why}): the wake disc of every one of its class the server has sent is a wall to every walk's plans, the first and every replan (M6 aggro reach)"));
            }
        }

        if (why is null)
        {
            return default;
        }

        _walled[o.Guid] = (o.Name ?? "creature", wcid);
        return new CreatureRead(true, Pace(o));
    }

    private static bool Swings(GameState state) => state.Policy.Role is { Attack: RoleAttack.Swing };

    /// <summary>One who swings is another fighter with each round of buffs and each weapon: a change of either drops every verdict, and the next plan reads them again.</summary>
    private void ForgetWhenHeChanges(GameState state)
    {
        var weapon = 0u;
        var equipped = state.Self.Inventory.Equipped;
        for (var i = 0; i < equipped.Count; i++)
        {
            weapon = (equipped[i].Location & (uint)(EquipMask.MeleeWeapon | EquipMask.TwoHanded)) != 0 ? equipped[i].Guid : weapon;
        }

        var with = (weapon, state.Self.Qualities.Enchantments);
        if (_swungWith != with)
        {
            _swungWith = with;
            _kinds.Clear();
            _walled.Clear();
        }
    }

    /// <summary>
    /// Why one who swings cannot beat one of <paramref name="o"/>'s class alone (null: he can), or null when it is not read, and no wall then: in a hunt's own walks, before his weapon is known, for a class with no facts. The rating
    /// prices bolts only, so the guard's race reads it on him from a full bar (<see cref="PullOnPurpose.Alone"/>), as his walks read one that chases him.
    /// </summary>
    private (string? Why, bool Read)? RacedAlone(IGameSessionView s, WorldObject o)
    {
        if (Bestiary.Find(o.Weenie.WeenieClassId) is { Defence.Attackable: false })
        {
            return (null, true); // ACE does not let him attack it
        }

        var now = s.Clock.Now;
        if (!_race.At.Equals(now))
        {
            _race = (now, _facts.WakeRace?.Invoke(s, now)?.Input); // once for all the creatures of one plan
        }

        if (_race.Race is not { } live || _facts.WakeRead?.Invoke(s, now, o.Guid, double.NaN, false, "asleep") is not { } read)
        {
            return null;
        }

        var answer = PullOnPurpose.Alone(in live, in read, s.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var full) ? full : null);
        return answer.Call == PullCall.Unread ? null : (answer.Pulls ? null : answer.Why, true);
    }

    /// <summary>
    /// Why she cannot beat one of <paramref name="o"/>'s class alone (null: she can), or null when it is not read: its death chance with her heals over the bar (<see cref="RatedSpotHer.Unbeatable"/>, the one measure the
    /// way in's discs and the simulator read), from <see cref="JourneyFacts.WallDeath"/> when a test gives one, else the rating's tables on her live sheet. One who swings is read by <see cref="RacedAlone"/>.
    /// </summary>
    private (string? Why, bool Read)? UnbeatableAlone(IGameSessionView s, WorldObject o)
    {
        if (Swings(s.State))
        {
            return RacedAlone(s, o);
        }

        var wcid = o.Weenie.WeenieClassId;
        var death = _facts.WallDeath is { } given ? given(s, wcid) : RatedAlone(s, wcid);
        if (death is not { } d)
        {
            return null;
        }

        return (d > GroundPickRule.DeathBar ? string.Create(CultureInfo.InvariantCulture, $"alone on her from the pull lines her death chance with her heals is {d:0.####}, over the bar of {GroundPickRule.DeathBar:0.##}") : null, true);
    }

    /// <summary>The healed death chance of one of class <paramref name="wcid"/> alone on her live sheet, from the session's rating tables; null while they are not made, or for a class the bestiary does not rate.</summary>
    private static double? RatedAlone(IGameSessionView s, uint wcid)
    {
        if (OutfitScoreDesk.For(s.State).Rating?.Tables is not { } tables)
        {
            return null;
        }

        if (Bestiary.Find(wcid) is not { } kind || kind.Defence.Attackable == false)
        {
            return 0; // one ACE does not let her attack, or one with no numbers: never a wall
        }

        var sheet = HerSheetLive.FromState(s.State, tables.Tables, s.Clock.Now);
        Span<GroupMember> pack = [GroupMember.Of(sheet, kind, tables.Times, tables.Paces)];
        return RatedSpotHer.Unbeatable(sheet, pack, tables.Times, tables.Paces).DeathTailHealed;
    }

    /// <summary>
    /// The run speed of <paramref name="o"/> in metres a second: with a MoveTo order, its motion table's run speed times the order's run rate times its scale (ACE's <c>Monster_Navigation.GetMovementSpeed</c>, <see cref="CreaturePace.Speed"/>);
    /// else the velocity the server sent; null when neither is read.
    /// </summary>
    private float? Pace(WorldObject o)
    {
        var physics = o.Created.Physics;
        if (o.Motion?.MoveTo is { RunRate: > 0f } move && physics.MotionTableId is { } table and not 0 && CreaturePaces.For(_dats).AnimOf(table) is { } anim)
        {
            return (float)CreaturePace.Speed(anim, move.RunRate, physics.Scale is { } scale and > 0f ? scale : 1f);
        }

        var speed = o.Velocity.Length();
        return speed > 0f ? speed : null;
    }
}
