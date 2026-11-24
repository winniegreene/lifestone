using System.Globalization;
using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// M6 fight as they come (the owner's ruling of 2026-11-22, amending the run past of 2026-11-14 narrowly; sprint run 10, <c>cache/m6/sprint/run10/step3-levelup.log</c>: on the Holding's approach the walk ran 34 to 106 s with no attack,
/// then the first Reaper's bite at 09:01:52.908 UTC found 11 of them within 38 m, the race lost at 09:02:21.547; the same at 09:14:18 with four Infected Assailers and at 09:24:40 with five Reapers; docs/session.md section 196). The run
/// past stops only for an attacker heard on her, so creatures that chase her while she runs gather behind her and reach her together. Each frame of a travel leg's walk (and when a fight-back's set is spent), check, act, check:
/// <list type="bullet">
/// <item><b>Check before</b>: the creatures that will catch her anyway: alive, drawn within <see cref="FightBackReachMetres"/> of her, chasing her (the server's order to move to her, a MoveToObject naming her guid: ACE's
/// <c>Monster_Navigation.StartTurn</c> sends it while a melee monster closes on its attack target, Monster_Navigation.cs 70-109 @95ef426d), and keeping pace with her run (<see cref="RunPast.KeepsPace"/>, its pace live or from its facts
/// and the dats; a pace not known is not counted, its run past rule stands). The ones the run past already fights, and the ones a fight-back left, are not counted again. Then the vitals guard's own race now
/// (<see cref="JourneyFacts.Race"/>) and its read of each (<see cref="JourneyFacts.ComingRead"/>: the same derived incoming, health and kill seconds its race reads for an attacker on her).</item>
/// <item><b>Act</b> (<see cref="AsTheyCome.Decide"/>): she stops and fights, nearest first, the ones the race with them reads won (the count follows the live numbers); the rest are left to the run as before. A race that reads lost
/// stops her for none: she runs on, and the survival layer leaves as before. One line each time the decision changes (<c>run past: as-they-come: ...</c>).</item>
/// <item><b>Check after</b>: the fight-back's own (each cast, each death, the safety lines); when its set is spent the run past judges again where she stands, these creatures included, and the fight-back goes on while any is to be
/// fought (<see cref="RunPastAgain"/>); the walk is planned again only when none is. A creature in the set not yet heard attacking her is a target of the fight-back too (<see cref="NearestComing"/>).</item>
/// </list>
/// Not on the walk back of a retreat, and not on the run-only road (the den run). The loot: a travel leg's fight-back opens no corpse (docs/session.md section 141: a travel fight-back's loot is held by name; M5 D88: none under fire);
/// these kills are left unlooted by a ruling of 2026-11-22 (no loot on a travel leg for now, the owner's; <c>m6-travel-no-loot</c>), said once a leg.
/// </summary>
internal abstract partial class TravelLeg
{
    /// <summary>The seconds a decision stands while the same creatures are coming (Lifestone's own: the race is read again at least once a second, and at once when the set changes).</summary>
    private const double ComeReadSeconds = 1.0;

    private readonly List<(WorldObject O, double Metres, Pace Pace, bool Heard)> _coming = [];
    private readonly List<ComingCreature> _comingReads = [];

    /// <summary>The creatures the as-they-come rule stands her for that are not yet heard attacking her: the fight-back targets them too (<see cref="NearestComing"/>). Null: none.</summary>
    private HashSet<uint>? _comeOnly;

    private string? _comeKey;
    private double _comeAt = double.NegativeInfinity;
    private AsTheyComeAnswer? _comeAnswer;
    private string? _comeLogged;
    private bool _comeRaceUnreadLogged;
    private bool _comeLootLogged;

    /// <summary>The start of a walk: no decision carries over (<see cref="BeginRunPastWalk"/>).</summary>
    private void ResetAsTheyCome()
    {
        _comeOnly = null;
        (_comeKey, _comeAnswer, _comeAt) = (null, null, double.NegativeInfinity);
    }

    /// <summary>
    /// The rule's frame (see the class): adds the creatures she stands for to <paramref name="must"/> and the ones not yet heard to <see cref="_comeOnly"/>; the stop's words for the first, or null when she stands for none.
    /// </summary>
    /// <param name="her">Her planar position where the client draws her.</param>
    /// <param name="herSpeed">Her run speed (0: not read, every creature keeps pace).</param>
    /// <param name="speedWhy">Its sources.</param>
    /// <param name="must">The run past's set to fight, made here when null.</param>
    private string? AsTheyComeStops(Vector2 her, double herSpeed, string speedWhy, ref HashSet<uint>? must)
    {
        _comeOnly = null;
        if (_runRetreating)
        {
            return null; // the walk back of a retreat never stands; the run-only road never asks the run past at all (AttackerStopsWalk)
        }

        GatherComing(her, herSpeed, must);
        if (_coming.Count == 0)
        {
            if (_comeAnswer is not null)
            {
                Log("run past: as-they-come: check after: no creature is chasing her now that will catch her: the run past's own rule stands (M6 fight as they come)");
            }

            (_comeKey, _comeAnswer, _comeLogged) = (null, null, null);
            return null;
        }

        var now = S.Clock.Now;
        var key = string.Join(',', _coming.Select(x => x.O.Guid.ToString("X8", CultureInfo.InvariantCulture)).Order(StringComparer.Ordinal));
        if (_comeAnswer is null || !string.Equals(key, _comeKey, StringComparison.Ordinal) || now - _comeAt >= ComeReadSeconds)
        {
            if (Context.Facts.Race?.Invoke(S, now) is not { } live)
            {
                if (!_comeRaceUnreadLogged)
                {
                    _comeRaceUnreadLogged = true;
                    Log(string.Create(CultureInfo.InvariantCulture, $"run past: as-they-come: {_coming.Count} creature(s) will catch her, but the vitals guard's race is not read on this run (no guard reads it here): she runs on as before (M6 fight as they come)"));
                }

                return null;
            }

            _comingReads.Clear();
            foreach (var (o, metres, pace, heard) in _coming)
            {
                var chase = string.Create(CultureInfo.InvariantCulture, $"it chases her (its order to move to her) at {pace.MetresPerSecond:0.0} m/s ({pace.Why}) against her {herSpeed:0.0} m/s ({speedWhy}){(heard ? ", its name heard attacking her" : ", not yet heard attacking her")}");
                _comingReads.Add(Context.Facts.ComingRead?.Invoke(S, now, o.Guid, metres, heard, chase)
                    ?? new ComingCreature(o.Guid, o.Name ?? "creature", metres, heard, null, 0, null, null, chase + "; the vitals guard does not read it here"));
            }

            (_comeAnswer, _comeKey, _comeAt) = (AsTheyCome.Decide(in live.Input, _comingReads), key, now);
            NoteAsTheyCome(_comeAnswer);
        }

        var answer = _comeAnswer!;
        if (!answer.Stops)
        {
            return null;
        }

        string? stop = null;
        foreach (var guid in answer.Stand)
        {
            (must ??= []).Add(guid);
            var x = _coming.First(c => c.O.Guid == guid);
            if (!x.Heard)
            {
                (_comeOnly ??= []).Add(guid);
            }

            _runVerdicts[guid] = "as-they-come";
            stop ??= string.Create(CultureInfo.InvariantCulture, $"'{x.O.Name}' 0x{guid:X8} is chasing her {x.Metres:0.0} m away and will catch her anyway: she stands and fights it as it comes (as-they-come; M6 fight as they come, amending D137 on travel legs)");
        }

        return stop;
    }

    /// <summary>The check before and the act in words, once a change of the decision; the loot's named TODO once a leg.</summary>
    private void NoteAsTheyCome(AsTheyComeAnswer answer)
    {
        var c = CultureInfo.InvariantCulture;
        var words = string.Join("; ", _comingReads.OrderBy(r => r.Metres).Select(r => string.Create(c, $"'{r.Name}' 0x{r.Guid:X8} at {r.Metres:0.0} m: {r.Why}")));
        var said = string.Join(',', answer.Stand) + "|" + string.Join(',', answer.Left);
        if (string.Equals(said, _comeLogged, StringComparison.Ordinal))
        {
            return;
        }

        _comeLogged = said;
        Log(string.Create(c, $"run past: as-they-come: check before: {_comingReads.Count} creature(s) will catch her anyway: {words} (M6 fight as they come)"));
        Log(answer.Stops
            ? $"run past: as-they-come: act: she stands and fights as they come: {answer.Why} (M6 fight as they come; the safety lines and the survival layer's leave stand)"
            : $"run past: as-they-come: act: she runs on as before: {answer.Why} (M6 fight as they come)");
        if (answer.Stops && !_comeLootLogged)
        {
            _comeLootLogged = true;
            Log("run past: as-they-come: no corpse is opened on a travel leg (m6-travel-no-loot: no loot on runs for now, by a ruling of 2026-11-22; docs/session.md section 141 holds a travel fight-back's loot by name; M5 D88: no loot under fire), so these kills are left unlooted");
        }
    }

    /// <summary>The creatures that will catch her anyway (see the class) into <see cref="_coming"/>, the ones in <paramref name="must"/> and the ones left set aside. Allocates nothing for a creature that is not chasing her.</summary>
    private void GatherComing(Vector2 her, double herSpeed, HashSet<uint>? must)
    {
        _coming.Clear();
        var state = S.State;
        var self = state.Self.Guid;
        foreach (var o in state.Objects.All)
        {
            if (o.Motion is not { MovementType: MovementType.MoveToObject, MoveTo: { TargetGuid: { } target } } || target != self || !HostileReach.LivingCreature(state, o)
                || _left.ContainsKey(o.Guid) || (must is not null && must.Contains(o.Guid)) || S.Live.At(o) is not { } body)
            {
                continue;
            }

            var g = body.ToGlobal();
            var metres = Vector2.Distance(new Vector2((float)g.X, (float)g.Y), her);
            if (metres > FightBackReachMetres || Paces.Live(o, CreatureFacts.All, out _) is not { } pace || (herSpeed > 0 && !RunPast.KeepsPace(pace.MetresPerSecond, herSpeed)))
            {
                continue; // beyond the reach, a pace not known (its run past rule stands), or one she outpaces
            }

            var heard = false;
            foreach (var p in _runPresent)
            {
                heard |= p.Guid == o.Guid;
            }

            _coming.Add((o, metres, pace, heard));
        }
    }

    /// <summary>
    /// The nearest creature of <see cref="_comeOnly"/> still alive, drawn within <see cref="FightBackReachMetres"/> of her and not set aside by <paramref name="skip"/>: the fight-back's target among the ones the as-they-come rule stood her
    /// for that are not yet heard attacking her; false when none.
    /// </summary>
    private bool NearestComing(Func<uint, bool>? skip, out uint guid, out string name, out double metres)
    {
        (guid, name, metres) = (0u, string.Empty, double.NaN);
        if (_comeOnly is not { Count: > 0 } only || HerPlanar() is not { } her)
        {
            return false;
        }

        var best = FightBackReachMetres;
        foreach (var id in only)
        {
            if (!S.State.Objects.TryGet(id, out var o) || !HostileReach.LivingCreature(S.State, o) || (skip is not null && skip(id)) || S.Live.At(o) is not { } body)
            {
                continue;
            }

            var g = body.ToGlobal();
            var d = Vector2.Distance(new Vector2((float)g.X, (float)g.Y), her);
            if (d <= best)
            {
                (best, guid, name, metres) = (d, id, o.Name ?? "creature", d);
            }
        }

        return guid != 0;
    }
}
