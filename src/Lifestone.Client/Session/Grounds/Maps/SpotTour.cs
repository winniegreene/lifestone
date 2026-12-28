using System.Globalization;
using System.Numerics;

namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// What a kill costs her beyond its casting and its recovery (docs/dungeon-fit.md, "Between kills"). These are the bot's own seconds, measured in one live run, not ACE's: the simulator knows neither.
/// </summary>
/// <param name="StandSecondsPerKill">The seconds a kill she spends where she fights on looting the corpse, reading a looted scroll and the pauses round them. A hold spot keeps them.</param>
/// <param name="WalkPauseSeconds">The pause before each walk to the next stop of a tour, while ACE still holds her in the last pick-up's motions and the walk is planned.</param>
/// <param name="WalkSpeedShare">Her speed over a routed walk in a dungeon as a share of her run speed: the turns, the doorways and the starts cost the rest.</param>
public sealed record SpotPace(double StandSecondsPerKill, double WalkPauseSeconds, double WalkSpeedShare)
{
    /// <summary>No time between kills and a walk at her full run: the figure before the measure, kept for the ranking's arithmetic tests.</summary>
    public static SpotPace None { get; } = new(0, 0, 1);

    /// <summary>
    /// Qwinnie in the Tusker Armory with her loot on, 2026-11-26T22:02Z to 2026-11-27T03:52Z (<c>cache/m6/sprint/run-fresh-r3/step3-levelup.log</c>; 16,598 s of fight windows, 1,157 kills; docs/session-log.md section 217
    /// has the measure). Standing: 1.22 s a kill from a corpse's <c>loot: plan</c> line to its <c>loot: closed</c>, 0.74 s reading looted scrolls, and 1.17 s of the pauses round them that no line names. Before a walk:
    /// 2.22 s, the runner's own <c>run_s</c> less the span from <c>run started</c> to <c>run ended</c>, 692 s over 312 walks. On a walk: 8,808 m moved in the 1,350 s of those spans, 6.53 m/s, against the 10.84 m/s
    /// of her Run 313 to 336 (the log's <c>her Run N: rate</c> lines).
    /// <c>TODO(dungeon-fit-pace-derived)</c>: one run's figures stand for every dungeon and character. They are not worked out from what a creature drops, her loot rule, ACE's pick-up motions and the runner's
    /// steering; the spots verb says so each run.
    /// </summary>
    public static SpotPace MeasuredLive { get; } = new(1.22 + 0.74 + 1.17, 2.22, 6.53 / 10.84);

    /// <summary>
    /// The same of one who swings: the swordsman with his loot on, in the Tusker Lodge 2026-12-25T01:16Z to 04:10Z and in the Tusker Cave 04:14Z to 05:00Z and 2026-12-27T23:15Z to 2026-12-28T01:05Z
    /// (<c>climb/step3-levelup.log</c> of <c>cache/live/h14-own</c>, <c>h16-own</c> and <c>h19-own</c>; 18,888 s of fight windows, 1,714 kills). Standing: 2.85 s a kill, what is left of the windows when his swings at the
    /// seconds the rating gives one (the log's <c>[swing] class</c> lines), the walks of the round and his rests are taken out: 2.66 in the Lodge, 3.06 and 3.10 in the Cave. It is his corpses, his scrolls and the wait for a
    /// creature to come to his hand. <c>TODO(dungeon-fit-pace-derived)</c>: it goes with what he keeps of a corpse, 0.33 to 0.39 pieces in those two. At the Holtburg Redoubt his <c>[Loot]</c> line keeps 1.57 to 1.71, and the corpse
    /// alone takes him 4.4 to 4.7 s (<c>h06-a</c>, <c>h09-a</c>). Before a walk: 0.65 s from <c>run started</c> to the first key (<c>MoveIntent Command</c>), over 1,063 walks. On a walk: 24,866 m in 3,857 s of moving, 6.45 m/s, 0.75 of his run speed
    /// at each hour (the rating's own lines).
    /// </summary>
    public static SpotPace MeasuredSwinging { get; } = new(2.85, 0.65, 0.75);
}

/// <summary>One stop of a walked tour: a place she fights from, and the slots she kills there.</summary>
/// <param name="Candidate">The candidate's id.</param>
/// <param name="Cell">The room.</param>
/// <param name="Point">The point.</param>
/// <param name="Hits">The slots counted at this stop: the ones in line from it that no earlier stop of the round counts.</param>
/// <param name="LegMetres">The walk from the stop before it, over ways she can take; for the first stop, the walk back from the last.</param>
public sealed record MapTourStop(int Candidate, uint Cell, Vector3 Point, IReadOnlyList<int> Hits, float LegMetres);

/// <summary>A dungeon walked as a round of stops (<see cref="SpotRanking.Rank(DungeonMap, SpotHer, int, ICollection{string}?, out MapTour?, DoorShut?)"/>): what the bot makes of a ground whose one spot leaves her idle.</summary>
/// <param name="Stops">The stops in the round's order, the first the best spot's.</param>
/// <param name="Slots">How many slots the round kills.</param>
/// <param name="WalkMetres">The metres of one round.</param>
/// <param name="RoundSeconds">The seconds of one round: its walks, the pause before each, and her time on the kills that are back.</param>
/// <param name="KillsPerHour">Her kills an hour.</param>
/// <param name="XpPerHour">The experience an hour.</param>
/// <param name="Reason">One line: what the figure is made of.</param>
public sealed record MapTour(IReadOnlyList<MapTourStop> Stops, int Slots, double WalkMetres, double RoundSeconds, double KillsPerHour, double XpPerHour, string Reason)
{
    /// <summary>The most creatures at once it was judged with: where she stands at its stops, what each shot or walk from there brings with it, and where the ways to them and between them put her.</summary>
    internal int LargestPack { get; init; }
}

public static partial class SpotRanking
{
    /// <summary>
    /// The best spots as <see cref="Rank(DungeonMap, SpotHer, int, ICollection{string}?)"/> gives them, and the dungeon's walked tour beside them (docs/dungeon-fit.md, "The tour"). The tour's stops are each room's
    /// place with the most slots in line among the places that score (so each is safe by the spot's own rules: her walk to it, where she stands, every shot in line). The round starts at the best spot, or at each of the best
    /// <see cref="SpotHer.TourStarts"/> with the best round kept, and goes on to the nearest stop that adds a slot, by the map's walk over the ways she can take; it ends where one more stop stops paying. A slot is back once a round at most, and once every return time when the
    /// round is shorter. Null when no spot scores or her run speed is not known.
    /// </summary>
    /// <param name="map">A map with candidates.</param>
    /// <param name="her">Her numbers.</param>
    /// <param name="most">How many spots to keep.</param>
    /// <param name="asked">Where to add the keys of the mixed packs judged by the share rule, or null.</param>
    /// <param name="tour">The tour.</param>
    /// <param name="doors">What the map's doors shut to her (<see cref="ShutDoors"/>): its ways are not walked, and the slots and candidates behind them are left out; null for every door open.</param>
    public static DungeonMap Rank(DungeonMap map, SpotHer her, int most, ICollection<string>? asked, out MapTour? tour, DoorShut? doors = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(her);
        var walked = doors is { Candidates.Count: > 0 } ? map with { Candidates = [.. map.Candidates.Where(c => !doors.Candidates.Contains(c.Id))] } : map;
        var context = new Context(walked, her, asked)
        {
            Shut = doors is null ? new HashSet<MapWay>() : new HashSet<MapWay>(doors.Ways.Select(i => map.Ways[i]), ReferenceEqualityComparer.Instance),
            Behind = doors?.Slots ?? new HashSet<int>(),
        };
        var ranked = Rank(walked, her, Math.Max(most, her.TourStarts), context);
        tour = null;
        foreach (var first in ranked.BestSpots.Take(her.TourStarts))
        {
            if (context.Tour(first) is { } round && (tour is null || round.XpPerHour > tour.XpPerHour))
            {
                tour = round;
            }
        }

        return ranked with { BestSpots = [.. ranked.BestSpots.Take(most)], Candidates = map.Candidates };
    }

    private sealed partial class Context
    {
        /// <summary>The walked tour that starts at <paramref name="first"/>, the best spot (the rule is <see cref="Rank(DungeonMap, SpotHer, int, ICollection{string}?, out MapTour?, DoorShut?)"/>'s).</summary>
        public MapTour? Tour(MapSpot first)
        {
            if (her.RunMetresPerSecond is not { } speed || speed <= 0 || her.Pace.WalkSpeedShare <= 0)
            {
                return null;
            }

            // One stop a room: the place with the most slots in line among those that score.
            var stops = map.Candidates.Select(StandAt).Where(s => s.Why is null && s.C.Cell != first.Cell)
                .GroupBy(s => s.C.Cell).Select(g => g.OrderByDescending(s => s.Hits.Count).ThenBy(s => s.C.Id).First()).ToList();
            var start = StandAt(map.Candidates.First(c => c.Id == first.Candidate));
            var round = new List<(Stand Stand, float Leg, List<Hit> Hits)> { (start, 0f, [.. start.Hits]) };
            var counted = start.Hits.Select(h => h.Slot.Id).ToHashSet();
            var best = Figure(round, 0f, speed, out var bestHeld);
            var bestCount = 1;
            var bestBack = 0f;
            var walked = 0f;
            var distances = From(start.C);
            while (stops.Count > 0)
            {
                var next = stops.Where(s => s.Hits.Any(h => !counted.Contains(h.Slot.Id)))
                    .Select(s => (Stand: s, Metres: SpotFacts.Walked(distances, s.C.Cell, s.C.Point)))
                    .Where(s => s.Metres >= 0f).OrderBy(s => s.Metres).ThenBy(s => s.Stand.C.Id).Cast<(Stand Stand, float Metres)?>().FirstOrDefault();
                if (next is not { } go)
                {
                    break;
                }

                stops.Remove(go.Stand);
                walked += go.Metres;
                round.Add((go.Stand, go.Metres, [.. go.Stand.Hits.Where(h => counted.Add(h.Slot.Id))]));
                distances = From(go.Stand.C);

                // The round closed from here: the walk back to the first stop. Past a drop there is none, and the round goes on to a stop that has one.
                var back = SpotFacts.Walked(distances, start.C.Cell, start.C.Point);
                if (back >= 0f && Figure(round, walked + back, speed, out var held) is var figure && figure.Xp > best.Xp)
                {
                    (best, bestCount, bestBack, bestHeld) = (figure, round.Count, back, held);
                }
            }

            var kept = round.Take(bestCount).Select(s => (s.Stand, s.Leg, Hits: InRound(s.Stand, s.Hits, bestHeld))).ToArray();
            var metres = kept.Sum(s => s.Leg) + bestBack;
            var slots = kept.Sum(s => s.Hits.Count);
            var kinds = string.Join(", ", kept.SelectMany(s => s.Hits).GroupBy(h => h.Slot.Name, StringComparer.Ordinal).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"));
            var reason = bestCount == 1
                ? string.Create(CultureInfo.InvariantCulture, $"no round beats the best spot: {best.Xp:N0} XP an hour standing at it")
                : string.Create(CultureInfo.InvariantCulture, $"walks {bestCount} stops over {slots} slots ({kinds}); a round is {metres:0} m and {best.Round:0} s, {100 * best.Walking / best.Round:0}% of it walking at {speed * her.Pace.WalkSpeedShare:0.0} m/s; {best.Kills:0} kills and {best.Xp:N0} XP an hour");
            return new MapTour([.. kept.Select((s, i) => new MapTourStop(s.Stand.C.Id, s.Stand.C.Cell, s.Stand.C.Point, [.. s.Hits.Select(h => h.Slot.Id)], i == 0 ? bestBack : s.Leg))], slots, Math.Round(metres, 1), Math.Round(best.Round, 1), Math.Round(best.Kills, 1), Math.Round(best.Xp), reason) { LargestPack = LargestPack([.. kept.Select(k => k.Stand)]) };
        }

        private readonly Dictionary<int, Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)>> _from = [];

        private int LargestPack(IReadOnlyList<Stand> stops)
        {
            var most = Math.Max(stops.Max(s => s.Worst), OnTheWay(Walk(), stops[0].C));
            for (var i = 0; i < stops.Count; i++)
            {
                most = Math.Max(most, OnTheWay(From(stops[i].C), stops[(i + 1) % stops.Count].C));
            }

            return most;
        }

        /// <summary>The largest pack the rooms on the walk to <paramref name="to"/> wake as she enters them.</summary>
        private int OnTheWay(Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> walks, MapCandidate to)
        {
            _ways ??= map.Ways.Select(w => (w.From, w.To, At: w.Push, w.Wakes, w.Reaches)).Concat(map.Inner.Select(p => (From: p.Cell, To: p.Destination, At: p.DestinationPoint, p.Wakes, p.Reaches))).ToLookup(w => (w.From, w.To));
            var most = 0;
            for (var room = to.Cell; walks.TryGetValue(room, out var here) && here.From is { } before; room = before)
            {
                foreach (var way in _ways[(before, room)].Where(w => w.At == here.Entry && w.Wakes is not null).Take(1))
                {
                    most = Math.Max(most, PackOf(way.Wakes!, room, way.At, way.Reaches).Count);
                }
            }

            return most;
        }

        private ILookup<(uint From, uint To), (uint From, uint To, Vector3 At, IReadOnlyList<int>? Wakes, IReadOnlyList<int>? Reaches)>? _ways;

        /// <summary>Her walk from a stop to every room, over the ways she can take (<see cref="Opens"/>).</summary>
        private Dictionary<uint, (float Metres, Vector3 Entry, float Need, float Drop, uint? From)> From(MapCandidate stop) =>
            _from.TryGetValue(stop.Id, out var walks) ? walks
                : _from[stop.Id] = SpotFacts.Distances(map, [(stop.Cell, stop.Point)], reverse: false, Opens, p => Safe(p.Wakes, p.Destination, p.DestinationPoint, p.Reaches));

        /// <summary>
        /// What a round pays an hour in a session (docs/rating.md, "A session on a ground"). A round leaves her idle only while she walks: its walking seconds over its kills. A stop whose shots
        /// were judged after more idle than that (<see cref="Stand.IdleSeconds"/>) is judged again after the round's (<see cref="StandAfter"/>), the slots it then holds are named in
        /// <paramref name="held"/>, and the round is figured again with them; fewer kills leave her more idle than was counted, the safe side.
        /// </summary>
        private (double Xp, double Kills, double Round, double Walking) Figure(IReadOnlyList<(Stand Stand, float Leg, List<Hit> Hits)> round, float metres, double speed, out IReadOnlyDictionary<int, HashSet<int>> held)
        {
            held = EveryHit;
            var figure = Figure(round, metres, speed, held);
            if (round.Count == 1 || !round.Any(s => s.Stand.IdleSeconds > 0))
            {
                return figure; // one stop is the spot's own hour, which its own idle was read from
            }

            var perRound = figure.Kills * figure.Round / Hour;
            var idle = perRound > 0 ? figure.Walking / perRound : double.PositiveInfinity;
            var again = new Dictionary<int, HashSet<int>>();
            foreach (var (stand, _, _) in round)
            {
                if (stand.IdleSeconds > idle)
                {
                    var judged = StandAfter(stand, idle);
                    again[stand.C.Id] = judged.Why is null ? [.. judged.Hits.Select(h => h.Slot.Id)] : [];
                }
            }

            if (again.Count == 0)
            {
                return figure;
            }

            held = again;
            return Figure(round, metres, speed, held);
        }

        private static readonly IReadOnlyDictionary<int, HashSet<int>> EveryHit = new Dictionary<int, HashSet<int>>();

        /// <summary>A stop's hits in a round: its own, or, for a stop of <paramref name="held"/>, those of them the round's idle still holds.</summary>
        private static List<Hit> InRound(Stand stand, List<Hit> hits, IReadOnlyDictionary<int, HashSet<int>> held) =>
            held.TryGetValue(stand.C.Id, out var slots) ? [.. hits.Where(h => slots.Contains(h.Slot.Id))] : hits;

        /// <summary>
        /// What a round pays an hour. Its walking is its metres at her run's share over a routed walk (<see cref="SpotPace.WalkSpeedShare"/>) and the pause before each leg (<see cref="SpotPace.WalkPauseSeconds"/>). A slot is killed once a round when the round is at least its return
        /// time, else in that share of the rounds, so the round's seconds are the smallest that hold its walking and her time on the kills that are back: <c>P = W + sum(min(1, P / R) x busy)</c>. A round of one
        /// stop has no walking, and is the spot's own hour.
        /// </summary>
        private (double Xp, double Kills, double Round, double Walking) Figure(IReadOnlyList<(Stand Stand, float Leg, List<Hit> Hits)> round, float metres, double speed, IReadOnlyDictionary<int, HashSet<int>> held)
        {
            var hits = round.SelectMany(s => InRound(s.Stand, s.Hits, held)).Select(h => new Hit(h.Slot, h.KillsPerHour, h.Busy, h.Xp, h.Flight)).ToList();
            Cap(hits);
            if (round.Count == 1)
            {
                var left = Hour;
                var (xp, kills) = (0.0, 0.0);
                foreach (var hit in hits.OrderByDescending(h => h.Xp / Math.Max(h.Busy, 1e-9)))
                {
                    var n = Math.Min(hit.KillsPerHour, left / Math.Max(hit.Busy, 1e-9));
                    if (n <= 0)
                    {
                        break;
                    }

                    xp += n * hit.Xp;
                    kills += n;
                    left -= n * hit.Busy;
                }

                return (xp, kills, 0, 0);
            }

            var walking = (metres / (speed * her.Pace.WalkSpeedShare)) + (round.Count * her.Pace.WalkPauseSeconds);
            var period = walking;
            for (var i = 0; i < 500; i++)
            {
                // Spread only the time this round actually spends walking over the
                // kills it makes. It can replace passive recovery, never a cast.
                var count = hits.Sum(h => Math.Min(1.0, period * h.KillsPerHour / Hour));
                var walkPerKill = count > 0 ? walking / count : 0;
                var next = walking;
                foreach (var h in hits)
                {
                    var kill = her.Kills[h.Slot.Wcid];
                    var elapsed = her.Pace.StandSecondsPerKill + h.Flight;
                    var rest = kill.RestSeconds(elapsed + walkPerKill);
                    var busy = rest is { } remaining ? kill.SecondsPerKill!.Value + elapsed + remaining : h.Busy;
                    next += Math.Min(1.0, period * h.KillsPerHour / Hour) * busy;
                }
                if (Math.Abs(next - period) < 0.01)
                {
                    period = next;
                    break;
                }

                period = next;
            }

            if (period <= 0)
            {
                return (0, 0, 0, 0);
            }

            var perRound = hits.Sum(h => Math.Min(1.0, period * h.KillsPerHour / Hour));
            var xpPerRound = hits.Sum(h => Math.Min(1.0, period * h.KillsPerHour / Hour) * h.Xp);
            return (xpPerRound * Hour / period, perRound * Hour / period, period, walking);
        }
    }
}
