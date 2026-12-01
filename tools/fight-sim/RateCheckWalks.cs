using System.Globalization;
using System.Text.RegularExpressions;

namespace Lifestone.FightSim;

/// <summary>Why a walk stopped for a fight, in the stop line's own words.</summary>
internal enum WalkStop
{
    /// <summary>The stop line names neither.</summary>
    Other,

    /// <summary>She stopped to pull a group the route could not keep out of (<c>aggro: pull</c>).</summary>
    Pull,

    /// <summary>A creature attacked her on the walk (<c>attacked the player</c>).</summary>
    Attacked,
}

/// <summary>One kind in a walk's fight.</summary>
/// <param name="Wcid">Its weenie class when a line of the log names it for that creature; 0 when none does.</param>
/// <param name="Count">The creatures of that name she aimed at; 1 for a kind that only hit her.</param>
internal sealed record WalkCreature(string Name, uint Wcid, int Count);

/// <summary>One fight on a walk: a fight-back of the skirmish, from the stop to the walk going on.</summary>
/// <param name="At">When the walk stopped (UTC).</param>
/// <param name="Leg">The leg in the skirmish's word: run (a travel leg), hop (a portal hop's walk), quest (a quest walk).</param>
/// <param name="Station">The station whose line it is (<c>rung-change</c>, <c>portal-hop</c>, <c>quest-atlan-wand</c>).</param>
/// <param name="Walk">Where the walk was going: the leg's <c>to=</c>.</param>
/// <param name="Number">The fight-back's number on its walk.</param>
/// <param name="Level">Her level as the log last said it; 0 when the log never says it.</param>
/// <param name="HealthMax">Her maximum health at the stop.</param>
/// <param name="HealthStart">Her health at the stop.</param>
/// <param name="HealthLow">The lowest health a line of the fight read.</param>
/// <param name="Hits">The damage lines on her from the stop to the walk going on.</param>
/// <param name="DamageTaken">Their damage.</param>
/// <param name="LargestHit">The largest of them.</param>
/// <param name="FightSeconds">The stop to the fight-back's <c>done</c> line, or to the retreat.</param>
/// <param name="CostSeconds">The stop to the walk going on: the next leg on foot, the next stop, the retreat's end, or a teleport or a hunting ground's fight line when no leg on foot came first.</param>
/// <param name="Retreated">True when the walk's retreat came due in it.</param>
/// <param name="Died">True when a life check of the fight read her dead.</param>
/// <param name="WalkSecondsLeft">The seconds she then ran to the walk's end, fights left out; NaN when a retreat or the log's end cut the walk.</param>
/// <param name="GoalMetres">The metres to the goal the stop line read; NaN when it read none.</param>
/// <param name="SpeedMetresPerSecond">The walk's measured pace, its runs' metres over their seconds; NaN when a retreat or the log's end cut the walk.</param>
internal sealed record WalkFight(
    DateTime At,
    string Leg,
    string Station,
    string Walk,
    int Number,
    WalkStop Why,
    int Level,
    int HealthMax,
    int HealthStart,
    int HealthLow,
    IReadOnlyList<WalkCreature> Creatures,
    int Hits,
    int DamageTaken,
    int LargestHit,
    int Casts,
    int Kills,
    double FightSeconds,
    double CostSeconds,
    bool Retreated,
    bool Died,
    double WalkSecondsLeft,
    double GoalMetres,
    double SpeedMetresPerSecond);

/// <summary>One cycle of the climb, from its <c>[ladder] at=cycle</c> line.</summary>
/// <param name="Seconds">The cycle's seconds; <paramref name="WalkSeconds"/> and <paramref name="RestSeconds"/> are the part of them she walked and rested.</param>
/// <param name="FightLines">The cycle's <c>[fight]</c> and <c>[cast]</c> lines, for <see cref="LiveLogReader"/>.</param>
internal sealed record ClimbCycle(DateTime At, string Ground, int Level, int Kills, double Seconds, double WalkSeconds, double RestSeconds, IReadOnlyList<string> FightLines);

/// <summary>A climb's log read for the trivial cutoff's history and for L4.</summary>
/// <param name="Character">Who played, from the log's own start line; empty when it has none.</param>
/// <param name="Classes">The weenie classes the log names for a creature's name.</param>
/// <param name="RunningHits">The damage lines on her while a leg on foot ran and no fight was on.</param>
/// <param name="RunningSeconds">The seconds of those legs.</param>
/// <param name="TailKillLines">The kill lines after the last cycle line: in no cycle.</param>
internal sealed record WalkLog(
    string Character,
    IReadOnlyList<WalkFight> Fights,
    IReadOnlyList<ClimbCycle> Cycles,
    IReadOnlyDictionary<string, SortedSet<uint>> Classes,
    int RunningHits,
    int RunningDamage,
    double RunningSeconds,
    int TailKillLines);

/// <summary>
/// Reads a climb's game log for the walks' fights (docs/rating.md, "The trivial cutoff's history") and its cycles (L4). The lines are the skirmish's own (<c>fight-back N on the run leg: the walk is stopped</c>, its
/// <c>done</c> line, <c>retreat due on the walk</c>), the journey runner's (<c>a leg on foot begins</c>, <c>the leg arrived</c>), the wayfinder's <c>run ended</c>, the server's damage lines in the chat, and the ladder's cycle line. Plain C#, so the client's
/// tests compile it.
/// </summary>
internal static partial class WalkLogReader
{
    /// <summary>What marks the ground of a log's last cycle that no cycle line closed.</summary>
    public const string UnclosedMark = " (not closed)";

    /// <summary>A stop line and its fight-back line come in one frame; a stop line older than this is another stop's. A bound on the reading of a log, not a game number.</summary>
    public const double StopLineSeconds = 1;

    // run, hop and quest are walks; the heal stations' own fight-back (harm-heal) is no walk's, and its word does not match
    [GeneratedRegex(@"\[live ([a-z0-9-]+) t=[0-9.]+\] fight-back (\d+) on the ([a-z]+) leg(?: \(retreating\))?: the walk is stopped; health (\d+)/(\d+)")]
    private static partial Regex FightStart();

    [GeneratedRegex(@"fight-back \d+ on the [a-z]+ leg: done: .*; casts=(\d+) kills=(\d+) s=([0-9.]+); health (\d+)/(\d+)")]
    private static partial Regex FightDone();

    [GeneratedRegex(@": the walk is stopped: (.*)")]
    private static partial Regex StopWhy();

    [GeneratedRegex(@"walk stops: .*?(?:, (\d+) m from the goal|\(\d+ m then, (\d+) m now\))")]
    private static partial Regex GoalMetres();

    [GeneratedRegex(@"fight-back: target '(.+?)' 0x([0-9A-Fa-f]{8})")]
    private static partial Regex Target();

    [GeneratedRegex(@"hits weenie (\d+) hardest.* at '(.+?)' 0x([0-9A-Fa-f]{8})")]
    private static partial Regex CastAt();

    [GeneratedRegex(@"'([^']+)' 0x([0-9A-Fa-f]{8}) \(class (\d+)\)")]
    private static partial Regex Classed();

    [GeneratedRegex(@"\[fight\] stamina read: (.+?) 0x([0-9A-Fa-f]{8}) \(weenie (\d+)\)")]
    private static partial Regex StaminaRead();

    [GeneratedRegex(@"\[chat\] chat line kind=System type=\d+ text=""(?:Critical hit! )?(.+?) [a-z]+ (?:your [a-z ]+ for (\d+) points? of [a-z]+ damage!|you for (\d+) points? with .+\.)""")]
    private static partial Regex DamageOnHer();

    [GeneratedRegex(@"health[ =](\d+)/(\d+)(?:, mana| alive=| is under)")]
    private static partial Regex HerHealth();

    [GeneratedRegex(@"a leg on foot begins leg=\S+ to=(?:""([^""]*)""|(\S+))")]
    private static partial Regex LegBegins();

    [GeneratedRegex(@"\[journey-runner\] the leg arrived leg=\S+ fields=""route_m=[0-9.]+ run_s=[0-9.]+ speed_mps=([0-9.]+)")]
    private static partial Regex LegArrived();

    [GeneratedRegex(@"\[wayfinding\] run ended [A-Za-z]+ route_m=([0-9.]+) run_s=([0-9.]+)")]
    private static partial Regex RunEnded();

    [GeneratedRegex(@"\[ladder\] at=cycle n=\d+ level=(\d+) rung=\S+ ground=(\S+) kills=(\d+) .*? walk_s=([0-9.]+) rest_s=([0-9.]+) s=([0-9.]+)")]
    private static partial Regex Cycle();

    [GeneratedRegex(@"\[ladder\] at=\S+ n=\d+ level=(\d+)|rung_change: ground=\S+ level=(\d+)|\] gate: level (\d+) passes")]
    private static partial Regex LevelSaid();

    [GeneratedRegex(@"autopilot start: (\S+) on ")]
    private static partial Regex Started();

    private sealed class Open
    {
        public DateTime At { get; init; }

        public double Began { get; init; }

        public string Leg { get; init; } = string.Empty;

        public string Station { get; init; } = string.Empty;

        public string Walk { get; set; } = string.Empty;

        public int Number { get; init; }

        public WalkStop Why { get; init; }

        public int Level { get; set; }

        public int HealthMax { get; init; }

        public int HealthStart { get; init; }

        public int HealthLow { get; set; }

        public Dictionary<uint, string> Targets { get; } = [];

        public HashSet<string> Hitters { get; } = new(StringComparer.Ordinal);

        public int Hits { get; set; }

        public int Damage { get; set; }

        public int Largest { get; set; }

        public int Casts { get; set; }

        public int Kills { get; set; }

        public double FightSeconds { get; set; } = double.NaN;

        public double CostSeconds { get; set; } = double.NaN;

        public bool Retreated { get; set; }

        public bool Died { get; set; }

        public bool Done { get; set; }

        public double Left { get; set; }

        public bool Arrived { get; set; }

        public double Goal { get; init; } = double.NaN;

        public double Speed { get; set; } = double.NaN;
    }

    /// <summary>Reads a game log's lines.</summary>
    public static WalkLog Parse(IEnumerable<string> lines)
    {
        var all = new List<Open>();
        var cycles = new List<ClimbCycle>();
        var classes = new Dictionary<string, SortedSet<uint>>(StringComparer.Ordinal);
        var guidClass = new Dictionary<uint, uint>();
        var fightLines = new List<string>();
        var onWalk = new List<Open>(); // the walk's fights that wait for its arrival
        var unlevelled = new List<Open>();
        Open? fight = null; // from the stop to the walk going on
        var character = string.Empty;
        var walk = string.Empty;
        var level = 0;
        double? running = null;
        (double At, string Text)? stop = null;
        double goal = double.NaN, goalAt = double.NaN;
        var (walkMetres, walkRunSeconds) = (0.0, 0.0);
        var between = true; // no leg on foot has begun since the walk before ended
        var (runningHits, runningDamage, runningSeconds, tailKills) = (0, 0, 0.0, 0);

        void Class(string name, uint guid, uint wcid)
        {
            (classes.TryGetValue(name, out var set) ? set : classes[name] = []).Add(wcid);
            guidClass[guid] = wcid;
        }

        void Ran(double at)
        {
            if (running is { } since)
            {
                runningSeconds += at - since;
                foreach (var waiting in onWalk)
                {
                    waiting.Left += at - since;
                }
            }

            running = null;
        }

        // the walk is over: its fights have their seconds left, and its pace is its runs' metres over their seconds
        void WalkEnded(double arrivalSpeed)
        {
            var pace = walkRunSeconds >= 1 ? walkMetres / walkRunSeconds : arrivalSpeed > 0 ? arrivalSpeed : double.NaN;
            foreach (var waiting in onWalk)
            {
                (waiting.Arrived, waiting.Speed) = (true, pace);
            }

            onWalk.Clear();
            (walkMetres, walkRunSeconds, between) = (0, 0, true);
        }

        void WalksOn(double at)
        {
            if (fight is { } f)
            {
                f.CostSeconds = at - f.Began;
                f.FightSeconds = double.IsNaN(f.FightSeconds) ? f.CostSeconds : f.FightSeconds;
                if (!f.Retreated && !f.Died)
                {
                    onWalk.Add(f);
                }
            }

            fight = null;
        }

        var lastStamp = default(DateTime);
        foreach (var line in lines)
        {
            if (line.Length < 24 || !DateTime.TryParse(line.AsSpan(0, 24), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var stamp))
            {
                continue;
            }

            lastStamp = stamp;

            var at = stamp.Ticks / (double)TimeSpan.TicksPerSecond;
            if (line.Contains("[fight]", StringComparison.Ordinal) || line.Contains("[cast]", StringComparison.Ordinal))
            {
                if (line.Contains("[fight]", StringComparison.Ordinal))
                {
                    WalksOn(at); // the hunting ground's fight has begun: the walk's is over, with no leg on foot after it
                }

                fightLines.Add(line);
                tailKills += line.Contains("[fight] kill ", StringComparison.Ordinal) ? 1 : 0;
                if (StaminaRead().Match(line) is { Success: true } read)
                {
                    Class(read.Groups[1].Value, Hex(read.Groups[2].ValueSpan), uint.Parse(read.Groups[3].ValueSpan, CultureInfo.InvariantCulture));
                }

                continue;
            }

            if (line.Contains("[chat]", StringComparison.Ordinal))
            {
                if (DamageOnHer().Match(line) is { Success: true } hit && hit.Groups[1].Value != "You")
                {
                    var damage = int.Parse(hit.Groups[2].Success ? hit.Groups[2].ValueSpan : hit.Groups[3].ValueSpan, CultureInfo.InvariantCulture);
                    if (fight is { } f)
                    {
                        f.Hitters.Add(hit.Groups[1].Value);
                        f.Hits++;
                        f.Damage += damage;
                        f.Largest = Math.Max(f.Largest, damage);
                    }
                    else if (running is not null)
                    {
                        runningHits++;
                        runningDamage += damage;
                    }
                }

                continue;
            }

            if (LevelSaid().Match(line) is { Success: true } said)
            {
                level = int.Parse((said.Groups[1].Success ? said.Groups[1] : said.Groups[2].Success ? said.Groups[2] : said.Groups[3]).ValueSpan, CultureInfo.InvariantCulture);
                foreach (var waiting in unlevelled)
                {
                    waiting.Level = level;
                }

                unlevelled.Clear();
                if (Cycle().Match(line) is { Success: true } c)
                {
                    double Num(int group) => double.Parse(c.Groups[group].ValueSpan, CultureInfo.InvariantCulture);
                    cycles.Add(new ClimbCycle(stamp, c.Groups[2].Value, level, (int)Num(3), Num(6), Num(4), Num(5), fightLines));
                    fightLines = [];
                    tailKills = 0;
                }

                continue;
            }

            if (line.Contains("[play] the server teleported the player", StringComparison.Ordinal))
            {
                WalksOn(at); // a portal or a recall took her: the fight is behind her, and so is the walk
                Ran(at);
                WalkEnded(0);
                continue;
            }

            if (character.Length == 0 && Started().Match(line) is { Success: true } who)
            {
                character = who.Groups[1].Value;
                continue;
            }

            foreach (Match classed in Classed().Matches(line))
            {
                Class(classed.Groups[1].Value, Hex(classed.Groups[2].ValueSpan), uint.Parse(classed.Groups[3].ValueSpan, CultureInfo.InvariantCulture));
            }

            // a fight-back that is not done walks too: its step for a line is a leg of its own, and no part of the walk
            var fighting = fight is { Done: false, Retreated: false };
            if (LegBegins().Match(line) is { Success: true } begins)
            {
                var to = begins.Groups[1].Success ? begins.Groups[1].Value : begins.Groups[2].Value;
                if (fighting && to != walk)
                {
                    continue;
                }

                WalksOn(at);
                Ran(at);
                if (between)
                {
                    // she was stopped before this walk's first leg began: those fights are this walk's
                    foreach (var waiting in onWalk)
                    {
                        waiting.Walk = to;
                    }
                }
                else if (to != walk)
                {
                    WalkEnded(0); // another walk begins: the one before ended where its last run did
                }

                (walk, running, between) = (to, at, false);
                continue;
            }

            if (RunEnded().Match(line) is { Success: true } ran)
            {
                if (!fighting)
                {
                    Ran(at);
                    walkMetres += double.Parse(ran.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
                    walkRunSeconds += double.Parse(ran.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
                }

                continue;
            }

            if (LegArrived().Match(line) is { Success: true } arrived)
            {
                if (!fighting)
                {
                    Ran(at);
                    WalkEnded(double.Parse(arrived.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
                }

                continue;
            }

            if (GoalMetres().Match(line) is { Success: true } metres)
            {
                (goal, goalAt) = (double.Parse((metres.Groups[1].Success ? metres.Groups[1] : metres.Groups[2]).ValueSpan, CultureInfo.InvariantCulture), at);
                continue;
            }

            if (FightStart().Match(line) is { Success: true } start)
            {
                WalksOn(at); // she fights again where she stands: the fight before cost her until now
                Ran(at);
                var why = stop is { } s && at - s.At <= StopLineSeconds
                    ? s.Text.Contains("aggro: pull", StringComparison.Ordinal) ? WalkStop.Pull : s.Text.Contains("attacked the player", StringComparison.Ordinal) ? WalkStop.Attacked : WalkStop.Other
                    : WalkStop.Other;
                var (health, max) = (int.Parse(start.Groups[4].ValueSpan, CultureInfo.InvariantCulture), int.Parse(start.Groups[5].ValueSpan, CultureInfo.InvariantCulture));
                fight = new Open
                {
                    At = stamp,
                    Began = at,
                    Leg = start.Groups[3].Value,
                    Station = start.Groups[1].Value,
                    Walk = walk,
                    Number = int.Parse(start.Groups[2].ValueSpan, CultureInfo.InvariantCulture),
                    Why = why,
                    Level = level,
                    HealthMax = max,
                    HealthStart = health,
                    HealthLow = health,
                    Goal = at - goalAt <= StopLineSeconds ? goal : double.NaN,
                };
                all.Add(fight);
                if (level == 0)
                {
                    unlevelled.Add(fight);
                }

                continue;
            }

            if (StopWhy().Match(line) is { Success: true } stopped)
            {
                stop = (at, stopped.Groups[1].Value);
                continue;
            }

            if (fight is not { } on)
            {
                continue;
            }

            if (Target().Match(line) is { Success: true } target)
            {
                on.Targets[Hex(target.Groups[2].ValueSpan)] = target.Groups[1].Value;
            }

            if (CastAt().Match(line) is { Success: true } cast)
            {
                Class(cast.Groups[2].Value, Hex(cast.Groups[3].ValueSpan), uint.Parse(cast.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
            }

            if (HerHealth().Match(line) is { Success: true } hers && int.Parse(hers.Groups[2].ValueSpan, CultureInfo.InvariantCulture) == on.HealthMax)
            {
                on.HealthLow = Math.Min(on.HealthLow, int.Parse(hers.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
            }

            if (line.Contains("life check", StringComparison.Ordinal) && line.Contains(" alive=no", StringComparison.Ordinal))
            {
                on.Died = true;
            }

            if (!on.Done && FightDone().Match(line) is { Success: true } done)
            {
                (on.Done, on.Casts, on.Kills) = (true, int.Parse(done.Groups[1].ValueSpan, CultureInfo.InvariantCulture), int.Parse(done.Groups[2].ValueSpan, CultureInfo.InvariantCulture));
                on.FightSeconds = at - on.Began;
                on.HealthLow = Math.Min(on.HealthLow, int.Parse(done.Groups[4].ValueSpan, CultureInfo.InvariantCulture));
            }
            else if (!on.Retreated && line.Contains("retreat due on the walk", StringComparison.Ordinal))
            {
                on.Retreated = true;
                on.FightSeconds = double.IsNaN(on.FightSeconds) ? at - on.Began : on.FightSeconds;
                on.CostSeconds = at - on.Began;
                onWalk.Clear(); // the walk ends here: its fights never saw it arrive
                (walkMetres, walkRunSeconds) = (0, 0);
            }
            else if (on.Retreated && line.Contains("retreat on ", StringComparison.Ordinal) && line.Contains(": why=", StringComparison.Ordinal))
            {
                WalksOn(at); // the retreat's own end line: she is away
            }
        }

        if (fight is { } last && double.IsNaN(last.CostSeconds))
        {
            last.CostSeconds = last.FightSeconds; // the log ends in it
        }

        var fights = new List<WalkFight>(all.Count);
        foreach (var f in all)
        {
            var creatures = f.Targets
                .GroupBy(t => (Name: t.Value, Wcid: guidClass.GetValueOrDefault(t.Key)))
                .Select(g => new WalkCreature(g.Key.Name, g.Key.Wcid, g.Count()))
                .Concat(f.Hitters.Where(h => !f.Targets.ContainsValue(h)).Select(h => new WalkCreature(h, 0, 1)))
                .OrderBy(c => c.Name, StringComparer.Ordinal).ThenBy(c => c.Wcid)
                .ToList();
            fights.Add(new WalkFight(f.At, f.Leg, f.Station, f.Walk, f.Number, f.Why, f.Level, f.HealthMax, f.HealthStart, f.HealthLow, creatures, f.Hits, f.Damage, f.Largest, f.Casts, f.Kills, f.FightSeconds, f.CostSeconds, f.Retreated, f.Died, f.Arrived ? f.Left : double.NaN, f.Goal, f.Speed));
        }

        // a run that ended before its ladder closed the cycle (a hunt cut by its time limit): its kills are a last cycle on the ground of the last cycle line, whose walk and rest seconds no line gives
        if (tailKills > 0 && cycles.Count > 0)
        {
            var closed = cycles[^1];
            cycles.Add(new ClimbCycle(lastStamp, closed.Ground + UnclosedMark, level, tailKills, Math.Max(0, (lastStamp - closed.At).TotalSeconds), 0, 0, fightLines));
        }

        return new WalkLog(character, fights, cycles, classes, runningHits, runningDamage, runningSeconds, tailKills);
    }

    private static uint Hex(ReadOnlySpan<char> text) => uint.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}

/// <summary>One walk's fight as the trivial judge reads it: its number, and what it cost her live.</summary>
/// <param name="RatedShare">The rating's damage over the exposure at the p95 hit, as a share of her sheet's maximum health; NaN when a kind is not rated or the exposure is not known.</param>
/// <param name="LiveShare">The damage she took in it, as a share of her maximum health then.</param>
internal sealed record JudgedWalkFight(string Name, double RatedShare, double LiveShare, double CostSeconds, bool Retreated, bool Died);

/// <summary>One row of the owner's table: what a cutoff would have run past.</summary>
/// <param name="Passed">The fights the rating calls trivial under the cutoff.</param>
/// <param name="MedianLive">The median of what those fights cost her live, as a share of her health.</param>
/// <param name="WorstLive">The largest of them.</param>
/// <param name="SecondsSaved">Their seconds, stop to walk on.</param>
/// <param name="Over">The fights among them that cost her the cutoff or more live.</param>
/// <param name="Lost">The fights among them she retreated from or died in.</param>
internal sealed record CutoffRow(double Cutoff, int Passed, double MedianLive, double WorstLive, double SecondsSaved, IReadOnlyList<JudgedWalkFight> Over, IReadOnlyList<JudgedWalkFight> Lost);

/// <summary>The owner's table for the trivial cutoff (m6-plan.md D146, ruling 1): each candidate against the walks' fights already played.</summary>
internal static class TrivialHistory
{
    /// <summary>The candidates the table shows; the owner picks. Not a game number.</summary>
    public static readonly IReadOnlyList<double> Cutoffs = [0.01, 0.02, 0.05, 0.10, 0.15, 0.20];

    /// <summary>One row for each cutoff, over the fights the rating has a number for. A fight is trivial under the cutoff as <c>Trivial.Judge</c> has it: its share is under the cutoff.</summary>
    public static IReadOnlyList<CutoffRow> Table(IReadOnlyList<JudgedWalkFight> fights, IEnumerable<double> cutoffs)
    {
        var rows = new List<CutoffRow>();
        foreach (var cutoff in cutoffs)
        {
            var passed = fights.Where(f => f.RatedShare < cutoff).ToList();
            var live = passed.Select(f => f.LiveShare).Order().ToList();
            var median = live.Count == 0 ? double.NaN : live.Count % 2 == 1 ? live[live.Count / 2] : (live[(live.Count / 2) - 1] + live[live.Count / 2]) / 2;
            rows.Add(new CutoffRow(cutoff, passed.Count, median, live.Count == 0 ? double.NaN : live[^1], passed.Sum(f => f.CostSeconds), [.. passed.Where(f => f.LiveShare >= cutoff)], [.. passed.Where(f => f.Retreated || f.Died)]));
        }

        return rows;
    }
}
