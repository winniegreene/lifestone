using System.Globalization;
using System.Numerics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// One ground's bench inputs (<see cref="WalkBench"/>), each from the corpus (the bench tests name their sources).
/// </summary>
/// <param name="Key">The ground's profile key.</param>
/// <param name="FightSeconds">The fight's length played.</param>
/// <param name="RunMetresPerSecond">Her run speed on the room graph, the tour's own measure in a live log of the ground.</param>
/// <param name="KillSeconds">Her seconds a kill, two readings: the simulator's all-in and the live verdict's split.</param>
/// <param name="RangeMetres">Her cast range at the ground (the live verdict's <c>range_m</c>).</param>
/// <param name="AwarenessMetres">How near a creature of the ground notices her and comes to her (the world rows' sight).</param>
/// <param name="Level">Her level, for the profile's level keep-out (<see cref="GroundHunt.HoldsAt"/>, as the live fight applies it).</param>
internal sealed record BenchGround(string Key, double FightSeconds, double RunMetresPerSecond, double[] KillSeconds, double RangeMetres, double AwarenessMetres, int Level)
{
    public HuntingGround Ground => GroundCatalog.Get(Key);
}

/// <summary>One bench run's counts.</summary>
internal sealed record Bench(string Name, double WalkSeconds, double HoldSeconds, int Kills, int Walks, int WorthHolds, double Seconds)
{
    public double WalkShare => WalkSeconds / Seconds;

    public double IdleShare => (WalkSeconds + HoldSeconds) / Seconds;

    public double KillsAnHour => Kills * 3600 / Seconds;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Name}: walk_s={WalkSeconds:0} ({WalkShare:P1}) hold_s={HoldSeconds:0} kills={Kills} ({KillsAnHour:0}/h) walks={Walks} worth_holds={WorthHolds}");
}

/// <summary>
/// M6 sprint (<c>m6-walk-worth</c>, docs/session.md section 195): a ground's tour, offline, on the retail dats' room graph and visible-cell lists, against a world that brings each slot back by ACE's rule: free its generator's delay after
/// the kill, back at the generator's first tick past it (<c>GeneratorProfile.IsAvailable</c>, <c>WorldObject.GeneratorRegeneration</c>, docs/session.md section 153.1). The Dead motion before the destroy is not modelled (0 s):
/// <c>TODO(m6-bench-death-anim)</c>. Two models of what she can shoot from where she stands bracket the truth: <c>view</c>, any living slot of her view within the cast range (a visible-cell list is wider than a clear line);
/// <c>near</c>, only her own cell, a cell the room graph joins to hers, or one in view within the creatures' sight (a creature that comes to her). The creates she hears are those of her view (<c>PhysicsObj.handle_visible_cells</c>),
/// and a creature heard of stays in her object table until it dies, so the tour's walks to a seen target are made as live. Not modelled: packs, loot, buffs, rests, the trophy's carrier and the hold spot's on.
/// </summary>
internal static class WalkBench
{
    /// <summary>The tick phases each case is played at.</summary>
    public static readonly double[] Phases = [0.0, 20.0, 40.0];

    /// <summary>The Run skill of the sheet the grounds' run speeds were logged on (BSD Mage's): the tour's walk back read 10.4 m/s with it.</summary>
    private const uint RunSkill = 278;

    /// <summary>A sheet whose Run is <see cref="RunSkill"/>: Quickness over 1 (<c>CreaturePace.RunFormula</c>), Run trained with no ranks.</summary>
    private static PlayerQualities Runner()
    {
        var q = new PlayerQualities { IsKnown = true };
        q.Attributes[MageTemplate.Quickness] = new AttributeDesc(MageTemplate.Quickness, 0, RunSkill, 0);
        q.Skills[MageTemplate.Run] = new SkillDesc(MageTemplate.Run, 0, 1, 2u, 0, 0u, 0, 0);
        return q;
    }

    /// <summary>One row: a model, a kill time and a phase, played before (off) and after (on).</summary>
    public sealed record Row(string Model, double Kill, double Phase, Bench Off, Bench On);

    /// <summary>The means of a model and kill time over the phases.</summary>
    public sealed record Mean(string Model, double Kill, double OffWalk, double OnWalk, double OffIdle, double OnIdle, double OffKills, double OnKills)
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"model={Model} kill_s={Kill:0.0} mean over the phases: off walk {OffWalk:P1} walk+hold {OffIdle:P1} {OffKills:0} kills/h; on walk {OnWalk:P1} walk+hold {OnIdle:P1} {OnKills:0} kills/h");
    }

    /// <summary>Every row of <paramref name="g"/>: both models, both kill times, every phase, off and on.</summary>
    public static IReadOnlyList<Row> Rows(RoomGraph graph, BenchGround g, Action<string> line)
    {
        var rows = new List<Row>();
        foreach (var kill in g.KillSeconds)
        {
            foreach (var near in new[] { false, true })
            {
                foreach (var phase in Phases)
                {
                    var off = Run(graph, g, WalkWorthMode.Off, near, phase, kill);
                    var on = Run(graph, g, WalkWorthMode.On, near, phase, kill);
                    rows.Add(new Row(near ? "near" : "view", kill, phase, off, on));
                    line(string.Create(CultureInfo.InvariantCulture, $"{g.Key} model={(near ? "near" : "view")} kill_s={kill:0.0} phase={phase:0}: {off} | {on}"));
                }
            }
        }

        return rows;
    }

    /// <summary>The means over the phases, by model and kill time.</summary>
    public static IReadOnlyList<Mean> Means(IEnumerable<Row> rows) =>
        [.. rows.GroupBy(r => (r.Model, r.Kill)).Select(g => new Mean(
            g.Key.Model,
            g.Key.Kill,
            g.Average(r => r.Off.WalkShare),
            g.Average(r => r.On.WalkShare),
            g.Average(r => r.Off.IdleShare),
            g.Average(r => r.On.IdleShare),
            g.Average(r => r.Off.KillsAnHour),
            g.Average(r => r.On.KillsAnHour)))];

    /// <summary>One play of the fight.</summary>
    public static Bench Run(RoomGraph graph, BenchGround g, WalkWorthMode mode, bool near, double phase, double killSeconds, HoldSpotMode spot = HoldSpotMode.Off, bool holdOnView = false)
    {
        var joined = new Dictionary<(uint, uint), bool>();
        bool Joined(uint a, uint b)
        {
            if (!joined.TryGetValue((a, b), out var j))
            {
                j = graph.FindPath(a, b) is { Count: <= 2 };
                joined[(a, b)] = j;
            }

            return j;
        }

        var ground = g.Ground;
        var log = new RecordingLogSink();
        var tour = (GroundTour)GroundTour.For(ground, graph, log);
        tour.Her = Runner(); // as the fight does: without her Run the tour measures the walk back at the slowest run until it has measured one
        tour.WalkWorth = mode;
        tour.HoldSpot = spot;
        if (holdOnView)
        {
            tour.HoldReach = null;
        }

        if (ground.Hunt is { } hunt && hunt.HoldsAt(g.Level))
        {
            tour.KeepOut(hunt.KeepOut); // the live fight's keep-out at her level (FightScenario.ApplyHuntKeepOut)
        }

        var schedule = tour.Schedule;
        var n = schedule.Count;
        var generatorOf = new GeneratorModel[n];
        for (var i = 0; i < n; i++)
        {
            generatorOf[i] = ground.Respawn.Generators.First(x => x.Guid == schedule.Slot(i).Generator);
        }

        var alive = new bool[n];
        var backAt = new double[n];
        var guid = new uint[n];
        var known = new bool[n];
        var next = 0x80001000u;
        Vector3? Middle(uint cell) => graph.RoomFrame(cell)?.Origin;
        double Apart(uint a, uint b) => Middle(a) is { } x && Middle(b) is { } y ? Vector3.Distance(x, y) : double.PositiveInfinity;
        bool InView(uint from, uint cell) => from == cell || (graph.Cells.GetCell(from)?.VisibleCellIds?.Contains(cell) ?? false);
        bool Shootable(uint from, uint cell)
        {
            if (!InView(from, cell))
            {
                return false;
            }

            var metres = Apart(from, cell);
            return near
                ? from == cell || metres <= g.AwarenessMetres || Joined(from, cell)
                : metres <= g.RangeMetres;
        }

        for (var i = 0; i < n; i++)
        {
            alive[i] = true;
            guid[i] = next++;
        }

        var cell = ground.Arrival.Cell;
        var t = 0.0;
        double walkS = 0, holdS = 0;
        var kills = 0;
        var walks = 0;
        var byPurpose = new SortedDictionary<TourPurpose, double>();

        void See(uint at)
        {
            for (var i = 0; i < n; i++)
            {
                if (alive[i] && !known[i] && InView(at, schedule.Slot(i).Cell))
                {
                    known[i] = true; // ACE sends the creatures of her view
                }
            }
        }

        void Respawn(double now)
        {
            for (var i = 0; i < n; i++)
            {
                if (!alive[i] && backAt[i] <= now)
                {
                    alive[i] = true;
                    guid[i] = next++;
                    known[i] = false;
                    if (InView(cell, schedule.Slot(i).Cell))
                    {
                        known[i] = true;
                        tour.Created(schedule.Slot(i).Wcid, schedule.Slot(i).Cell, backAt[i], guid[i]);
                    }
                }
            }
        }

        WorldObjectTable Table()
        {
            var table = new WorldObjectTable();
            for (var i = 0; i < n; i++)
            {
                if (alive[i] && known[i])
                {
                    table.Set(GroundTourPurposeTests.Creature(guid[i], schedule.Slot(i).Wcid, schedule.Slot(i).Cell, "creature"));
                }
            }

            return table;
        }

        int Target(uint at)
        {
            var best = -1;
            var bestM = double.PositiveInfinity;
            for (var i = 0; i < n; i++)
            {
                if (alive[i] && schedule.IsHunted(i) && Shootable(at, schedule.Slot(i).Cell) && Apart(at, schedule.Slot(i).Cell) is var m && m < bestM)
                {
                    (best, bestM) = (i, m);
                }
            }

            return best;
        }

        double NextBack()
        {
            var soonest = double.PositiveInfinity;
            for (var i = 0; i < n; i++)
            {
                if (!alive[i])
                {
                    soonest = Math.Min(soonest, backAt[i]);
                }
            }

            return soonest;
        }

        See(cell);
        tour.Seed(Table(), t);
        while (t < g.FightSeconds)
        {
            Respawn(t);
            See(cell);
            tour.Look(cell, Table(), t);
            if (Target(cell) is var target && target >= 0)
            {
                t += killSeconds;
                alive[target] = false;
                known[target] = false;
                var generator = generatorOf[target];
                var free = t + generator.DelaySeconds;
                backAt[target] = generator.TickSeconds > 0 ? phase + ((Math.Floor((free - phase) / generator.TickSeconds) + 1) * generator.TickSeconds) : free; // the first tick past the delay
                tour.Killed(schedule.Slot(target).Wcid, schedule.Slot(target).Cell, t, guid[target]);
                kills++;
                continue;
            }

            var offer = tour.Next(cell, t) ?? cell;
            if (offer == cell || tour.Purpose == TourPurpose.Hold)
            {
                var until = Math.Min(Math.Min(NextBack(), t + 1.0), g.FightSeconds);
                holdS += until - t;
                t = Math.Max(until, t + 0.25);
                continue;
            }

            walks++;
            var purpose = tour.Purpose;
            var path = graph.FindPath(cell, offer);
            if (path is not { Count: > 1 })
            {
                tour.LegFailed(offer, t);
                t += 1;
                continue;
            }

            var legStart = t;
            var dropped = false;
            for (var k = 1; k < path.Count && t < g.FightSeconds; k++)
            {
                var step = Apart(path[k - 1], path[k]) / g.RunMetresPerSecond;
                t += double.IsFinite(step) ? step : 1;
                cell = path[k];
                Respawn(t);
                See(cell);
                if (Target(cell) >= 0 && k < path.Count - 1)
                {
                    dropped = true; // the fight drops the walk at a clear line (FightWalk's sight)
                    break;
                }
            }

            walkS += t - legStart;
            byPurpose[purpose] = byPurpose.GetValueOrDefault(purpose) + (t - legStart);
            if (!dropped)
            {
                tour.LegWalked(offer, t, t - legStart);
            }
        }

        var split = string.Join(",", byPurpose.Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Key.ToString().ToLowerInvariant()}:{p.Value:0}")));
        return new Bench($"worth={mode.ToString().ToLowerInvariant()} [{split}]", walkS, holdS, kills, walks, tour.WorthHolds, g.FightSeconds);
    }
}
