using System.Globalization;
using System.Text.RegularExpressions;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Grounds;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// docs/session.md section 153's measure: a live log's respawn lines replayed into the schedule by ACE's rule (<c>m6-respawn-ace-rule</c>, <c>m6-respawn-reload</c>), and each timed return the log began asked again of the
/// replayed schedule. The log is the run's own (<c>cache/m6/sprint/run11/step3-levelup.log</c>, gitignored): set <see cref="Variable"/> to its path. A lead-run tool, not a check: <c>[Trait("Tier", "Tool")]</c> keeps it out of the
/// default filters. It reads the schedule's lines only (the kills by their logged slot, the creates that brought a slot back, the slots seen empty, the fight's state lines), so the pairing rules (<c>m6-respawn-kill-race</c>,
/// <c>m6-respawn-create-cell</c>) are not replayed: the log does not write the cell of each create.
/// </summary>
public sealed class RespawnReplayRunTests(ITestOutputHelper output)
{
    /// <summary>The log's path.</summary>
    public const string Variable = "LIFESTONE_RESPAWN_REPLAY_LOG";

    private static readonly Regex Schedule = new(@"\[fight\] the respawn schedule of (?<name>.+?): \d+ slot", RegexOptions.CultureInvariant);
    private static readonly Regex Died = new(@"\[fight\] respawn: slot (?<slot>\d+) \(wcid \d+ in 0x[0-9A-F]+, generator 0x[0-9A-F]+\) died at (?<t>[\d.]+) s", RegexOptions.CultureInvariant);
    private static readonly Regex Back = new(@"\[fight\] respawn: slot (?<slot>\d+) \(wcid (?<wcid>\d+) in 0x(?<cell>[0-9A-F]+)\) stands again at (?<t>[\d.]+) s", RegexOptions.CultureInvariant);
    private static readonly Regex Empty = new(@"\[fight\] respawn: slot (?<slot>\d+) \(wcid \d+ in 0x[0-9A-F]+\) is seen empty at (?<t>[\d.]+) s", RegexOptions.CultureInvariant);
    private static readonly Regex Unseen = new(@"\[fight\] respawn: slot \d+ .*TODO\(ground-respawn-unseen\)", RegexOptions.CultureInvariant);
    private static readonly Regex Return = new(@"\[fight\] tour: the timed return (?<n>\d+): slot (?<slot>\d+) in 0x[0-9A-F]+ on '.*?' is due at (?<due>-?\d+) s, in (?<in>-?\d+) s; the walk back is (?<walk>\d+) s", RegexOptions.CultureInvariant);
    private static readonly Regex ReturnWalk = new(@"\[fight\] walking: purpose=return \(the timed return (?<n>\d+):.*?; leg (?<leg>\d+) from 0x[0-9A-F]+ to 0x(?<to>[0-9A-F]+)", RegexOptions.CultureInvariant);
    private static readonly Regex Cancelled = new(@"\[fight\] leg (?<leg>\d+) to 0x(?<to>[0-9A-F]+) cancelled after walk_s=(?<s>[\d.]+)", RegexOptions.CultureInvariant);
    private static readonly Regex Arrived = new(@"\[fight\] leg (?<leg>\d+) arrived at (the spot in )?0x(?<to>[0-9A-F]+): .*?run_s=(?<s>[\d.]+)", RegexOptions.CultureInvariant);
    private static readonly Regex Leaves = new(@"\[autopilot\] autopilot state fight -> ", RegexOptions.CultureInvariant);
    private static readonly Regex Enters = new(@"\[autopilot\] autopilot state \S+ -> fight ", RegexOptions.CultureInvariant);

    [ReplayLogFact]
    [Trait("Tier", "Tool")]
    public void The_logs_timed_returns_asked_again_of_the_schedule_by_ACEs_rule()
    {
        var lines = File.ReadAllLines(Environment.GetEnvironmentVariable(Variable)!);
        RespawnSchedule? schedule = null;
        HuntingGround? ground = null;
        var offset = double.NaN; // wall seconds minus session seconds, from the first death line
        var left = double.NaN; // the wall clock of the last "fight ->" while away
        var (unseen, returns, kept, reloads) = (0, 0, 0, 0);
        var dropped = new HashSet<int>();
        var walksOf = new Dictionary<int, List<(int Leg, string To)>>();
        var seconds = new Dictionary<int, double>();
        var open = new List<(int Return, int Leg, string To)>();
        foreach (var line in lines)
        {
            if (line.Length < 24 || !DateTime.TryParse(line[..24], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var stamp))
            {
                continue;
            }

            var wall = stamp.TimeOfDay.TotalSeconds;
            if (Schedule.Match(line) is { Success: true } made && schedule is null)
            {
                ground = GroundCatalog.All.Single(g => g.Name == made.Groups["name"].Value);
                schedule = new RespawnSchedule(ground, NullLogSink.Instance);
                continue;
            }

            if (schedule is null || ground is null)
            {
                continue;
            }

            if (Leaves.IsMatch(line))
            {
                left = wall;
            }
            else if (Enters.IsMatch(line) && double.IsFinite(left) && double.IsFinite(offset))
            {
                var gap = wall - left;
                left = double.NaN;
                if (gap > RespawnSchedule.UnloadSeconds)
                {
                    schedule.Reloaded(wall - offset, gap); // m6-respawn-reload: a trip home of more than ACE's unload (the creatures' new guids are the log's evidence: section 153.1)
                    reloads++;
                }
            }

            if (Died.Match(line) is { Success: true } died)
            {
                var t = Num(died, "t");
                offset = double.IsFinite(offset) ? offset : wall - t;
                schedule.Expire(t);
                schedule.ReplayDeath(Int(died, "slot"), t, seenEmpty: false);
            }
            else if (Empty.Match(line) is { Success: true } empty)
            {
                var t = Num(empty, "t");
                schedule.Expire(t);
                schedule.ReplayDeath(Int(empty, "slot"), t, seenEmpty: true);
            }
            else if (Back.Match(line) is { Success: true } back)
            {
                var t = Num(back, "t");
                schedule.Expire(t);
                schedule.Created(uint.Parse(back.Groups["wcid"].Value, CultureInfo.InvariantCulture), uint.Parse(back.Groups["cell"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture), t);
            }
            else if (Unseen.IsMatch(line))
            {
                unseen++;
            }
            else if (Return.Match(line) is { Success: true } r)
            {
                // The return began at due - in (the line's whole seconds); by ACE's rule it begins only for a dead slot of the arrival's storey not yet back, due within the walk back plus the margin.
                var now = Num(r, "due") - Num(r, "in");
                schedule.Expire(now);
                var arrival = ground.StoreyOf(ground.Arrival.Cell);
                var first = schedule.EarliestDueOn(arrival);
                returns++;
                if (first >= 0 && schedule.DueAt(first) - now <= Num(r, "walk") + GroundTour.ReturnMarginSeconds)
                {
                    kept++;
                }
                else
                {
                    dropped.Add(Int(r, "n"));
                }
            }
            else if (ReturnWalk.Match(line) is { Success: true } w)
            {
                var n = Int(w, "n");
                (walksOf.TryGetValue(n, out var list) ? list : walksOf[n] = []).Add((Int(w, "leg"), w.Groups["to"].Value));
                open.Add((n, Int(w, "leg"), w.Groups["to"].Value));
            }
            else if (Cancelled.Match(line) is { Success: true } c && open.FindIndex(o => o.Leg == Int(c, "leg") && o.To == c.Groups["to"].Value) is var i and >= 0)
            {
                seconds[open[i].Return] = seconds.GetValueOrDefault(open[i].Return) + Num(c, "s");
                open.RemoveAt(i);
            }
            else if (Arrived.Match(line) is { Success: true } a && open.FindIndex(o => o.Leg == Int(a, "leg") && o.To == a.Groups["to"].Value) is var j and >= 0)
            {
                seconds[open[j].Return] = seconds.GetValueOrDefault(open[j].Return) + Num(a, "s");
                open.RemoveAt(j);
            }
        }

        Assert.NotNull(schedule);
        var walks = walksOf.Values.Sum(l => l.Count);
        var savedWalks = dropped.Sum(n => walksOf.GetValueOrDefault(n)?.Count ?? 0);
        var savedSeconds = dropped.Sum(n => seconds.GetValueOrDefault(n));
        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"replay of {ground!.Name}: the log's TODO(ground-respawn-unseen) lines {unseen}; back by ACE's rule in the replay {schedule.Expired}; reloads {reloads}; timed returns begun {returns} ({walks} walks, {seconds.Values.Sum():0.0} s); by ACE's rule {kept} would begin and {returns - kept} would not ({savedWalks} walks, {savedSeconds:0.0} s): returns {string.Join(",", dropped.Order())}"));
        Assert.True(returns > 0, "the log holds no timed return");
    }

    private static double Num(Match m, string name) => double.Parse(m.Groups[name].Value, CultureInfo.InvariantCulture);

    private static int Int(Match m, string name) => int.Parse(m.Groups[name].Value, CultureInfo.InvariantCulture);
}

/// <summary>Skips <see cref="RespawnReplayRunTests"/> unless <see cref="RespawnReplayRunTests.Variable"/> names a log that exists.</summary>
internal sealed class ReplayLogFactAttribute : FactAttribute
{
    public ReplayLogFactAttribute()
    {
        var path = Environment.GetEnvironmentVariable(RespawnReplayRunTests.Variable);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            Skip = $"the replay tool: set {RespawnReplayRunTests.Variable} to a live log's path (a lead-run tool, Tier=Tool)";
        }
    }
}
