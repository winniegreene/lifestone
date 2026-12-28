using System.Collections.Immutable;
using System.Globalization;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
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
    private readonly Dictionary<(IReadOnlyList<(uint Wcid, int Count)> Pack, int Level, uint Weapon), string?> _packs = []; // each pack read together on her, by the list itself and the weapon she would hold
    private readonly Dictionary<uint, (string Name, uint Wcid)> _walled = [];
    private readonly HashSet<(uint Wcid, int Level)> _told = [];
    private (HandsSeen Hands, ImmutableArray<EnchantmentDesc> Buffs) _seen;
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

        if (!Verdict(s, wcid, out var why) || why is null)
        {
            return default; // one not read yet is asked again at the next plan
        }

        if (_told.Add((wcid, s.State.Self.Qualities.Level)))
        {
            _log?.Invoke(string.Create(CultureInfo.InvariantCulture, $"aggro: wall: '{o.Name}' (class {wcid}) is one she cannot beat at level {s.State.Self.Qualities.Level} ({why}): the wake disc of every one of its class the server has sent is a wall to every walk's plans, the first and every replan (M6 aggro reach)"));
        }

        _walled[o.Guid] = (o.Name ?? "creature", wcid);
        return new CreatureRead(true, Pace(o));
    }

    /// <summary>
    /// Why she cannot beat one of class <paramref name="wcid"/> alone, by the walls' own measure and with no creature in sight. Null when she can, and while the class is not read.
    /// </summary>
    public string? WhyNotAlone(IGameSessionView session, uint wcid)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Verdict(session, wcid, out var why) ? why : null;
    }

    /// <summary>As <see cref="WhyNotAlone(IGameSessionView, uint)"/>, with <paramref name="weapon"/> in his hand in place of what it holds.</summary>
    internal string? WhyNotAlone(IGameSessionView session, uint wcid, Mage.GearCandidate weapon)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Readable(session.State))
        {
            return null;
        }

        var key = (wcid, session.State.Self.Qualities.Level, weapon.Guid);
        if (!_withWeapon.TryGetValue(key, out var why))
        {
            if (UnbeatableAlone(session, wcid, weapon) is not { } read)
            {
                return null;
            }

            _withWeapon[key] = why = read.Why;
        }

        return why;
    }

    private readonly Dictionary<(uint Wcid, int Level, uint Weapon), string?> _withWeapon = [];

    /// <summary>
    /// Why she cannot beat <paramref name="pack"/> when all of it is on her together, by the walls' own measure. Null when she can, and while it is not read. The verdict is kept by the list itself, so a caller hands in the same one.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="pack">The creatures, by class.</param>
    /// <param name="weapon">What is in his hand then, or null for what it holds.</param>
    public string? WhyNotTogether(IGameSessionView session, IReadOnlyList<(uint Wcid, int Count)> pack, Mage.GearCandidate? weapon = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(pack);
        var readable = Readable(session.State);
        var key = (pack, session.State.Self.Qualities.Level, weapon?.Guid ?? 0);
        if (_packs.TryGetValue(key, out var why) || !readable || (_facts.PackDeath is { } given ? given(session, pack, weapon) : Rated(session, pack, weapon)) is not { } death)
        {
            return why;
        }

        return _packs[key] = OverBar(death, "together");
    }

    /// <summary>Reads class <paramref name="wcid"/> once a level: <paramref name="why"/> is why she cannot beat one alone, or null. False while it is not read: the rating's tables are not made yet, or his hands are not seen.</summary>
    private bool Verdict(IGameSessionView s, uint wcid, out string? why)
    {
        var readable = Readable(s.State);
        var key = (wcid, s.State.Self.Qualities.Level);
        if (_kinds.TryGetValue(key, out why))
        {
            return true;
        }

        if (!readable || UnbeatableAlone(s, wcid) is not { } read)
        {
            return false;
        }

        why = read.Why;
        _kinds[key] = why;
        return true;
    }

    /// <summary>
    /// True when a class may be read now. One who swings is another fighter with each round of buffs and each weapon, so a change of either drops every verdict. While his hands hold no weapon the server has shown there is nothing to
    /// read him by, and the verdicts he has stand.
    /// </summary>
    private bool Readable(GameState state)
    {
        var hands = SwingSheetLive.SeenOf(state);
        if (hands.Waits is not null)
        {
            return false;
        }

        if (hands.Swings && _seen != (hands, state.Self.Qualities.Enchantments))
        {
            _seen = (hands, state.Self.Qualities.Enchantments);
            _kinds.Clear();
            _withWeapon.Clear();
            _packs.Clear();
            _walled.Clear(); // each is read again at the next plan
        }

        return true;
    }

    /// <summary>
    /// Why she cannot beat one of class <paramref name="wcid"/> alone (null: she can), or null when it is not read: its death chance with her heals over the bar (<see cref="RatedSpotHer.Unbeatable"/>, the one measure the
    /// way in's discs and the simulator read), from <see cref="JourneyFacts.WallDeath"/> when a test gives one, else the rating's tables on her live sheet.
    /// </summary>
    private (string? Why, bool Read)? UnbeatableAlone(IGameSessionView s, uint wcid, Mage.GearCandidate? weapon = null)
    {
        var death = _facts.WallDeath is { } given ? given(s, wcid) : Rated(s, [(wcid, 1)], weapon);
        return death is { } d ? (OverBar(d, "alone"), true) : null;
    }

    private static string? OverBar(double death, string how) => death > GroundPickRule.DeathBar
        ? string.Create(CultureInfo.InvariantCulture, $"{how} on her from the pull lines her death chance with her heals is {death:0.####}, over the bar of {GroundPickRule.DeathBar:0.##}")
        : null;

    /// <summary>The healed death chance of <paramref name="pack"/> on her live sheet, from the session's rating tables, or null while they are not made. One ACE does not let her attack, or one with no numbers, counts for nothing.</summary>
    private static double? Rated(IGameSessionView s, IReadOnlyList<(uint Wcid, int Count)> pack, Mage.GearCandidate? weapon)
    {
        if (OutfitScoreDesk.For(s.State).Rating?.Tables is not { } tables)
        {
            return null;
        }

        var kinds = pack.Select(p => (Kind: Bestiary.Find(p.Wcid), p.Count)).Where(p => p.Kind is { } kind && kind.Defence.Attackable != false).ToArray();
        if (kinds.Length == 0)
        {
            return 0;
        }

        var sheet = weapon is null ? HerSheetLive.FromState(s.State, tables.Tables, s.Clock.Now) : HerSheetLive.WithWeapon(s.State, tables.Tables, s.Clock.Now, weapon);
        if (sheet is null)
        {
            return null;
        }

        GroupMember[] members = [.. kinds.Select(p => GroupMember.Of(sheet, p.Kind!, tables.Times, tables.Paces, p.Count))];
        return RatedSpotHer.Unbeatable(sheet, members, tables.Times, tables.Paces).DeathTailHealed;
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
