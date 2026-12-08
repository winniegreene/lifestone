using System.Numerics;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The run past's stop and the fight-back read one set. Sprint m6r5 (<c>cache/m6/sprint/run-fresh-m6r5/one-window.log</c>), 2026-12-06T22:22:25.143 to 22:22:28.484 UTC: a Tusker Slave stopped the run (ranged-line), the
/// stance and a step for a line took 3.3 s, and the fight-back ended "no creature heard attacking her within 10 s" with casts=0, the slave last heard 11.7 s before; the same at 2026-12-07T06:09:29.943 and 07:31:34.815.
/// </summary>
public sealed partial class RungChangeTests
{
    /// <summary>
    /// An Armored Tusker (8.6 m/s over the run past rig) bites once as the run begins from 60 m off her line, then closes to 2 m 9 s later: the run past judges it caught and stops her with the bite 9 s old. The stance takes
    /// the server's answer and a second (<c>TravelStations.Mode</c>), so the heard window of 10 s has passed by the fight-back's first pick. The creature the stop judged she must fight is still offered: a bolt is cast at it.
    /// </summary>
    [Fact]
    public void The_creature_the_run_past_stopped_her_for_is_cast_at_after_its_heard_window_lapses()
    {
        var (t, context) = RunPastRig(anim: 3.0, seconds: 30);
        var closed = false;
        t.Travel.OnRun = (r, ran, arrived) =>
        {
            var here = t.R.H.State.Self.Position!.Value;
            if (ran == 0)
            {
                t.Attacker(Runner, "Armored Tusker", 1f, wcid: ArmoredTuskerWcid);
                t.MoveObject(Runner, here.CellId, here.Origin + new Vector3(0, 60, 0)); // the bite came from off her line, beyond the 40 m of the run past
                return;
            }

            if (!closed && ran >= 9.0 && t.R.H.State.Objects.TryGet(Runner, out _))
            {
                closed = true;
                t.MoveObject(Runner, here.CellId, here.Origin + new Vector3(2, 0, 0)); // it has caught her, the bite 9 s old
            }
        };
        t.CastAt = (_, target) => t.Kill(target);
        var (_, status) = t.RunStation(new RungChangeStation(), context);
        var trace = string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("fight-back", StringComparison.Ordinal) || l.Contains("run past", StringComparison.Ordinal)).Take(30));
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.True(t.Lines("the walk is stopped: 'Armored Tusker' 0x80001960 attacked the player").Exists(l => l.Contains("fight back (caught;", StringComparison.Ordinal)), trace);
        Assert.True(t.Events.Exists(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith("@80001960", StringComparison.Ordinal)), trace);
        Assert.True(t.Lines("fight-back: 'Armored Tusker' 0x80001960 is still fought").Exists(l => l.Contains("the stop judged she must fight it", StringComparison.Ordinal)), trace);
        Assert.Single(t.Lines("fight-back: 'Armored Tusker' 0x80001960 is dead"));
        Assert.DoesNotContain(t.Lines(": done: "), l => l.Contains("casts=0 ", StringComparison.Ordinal));
    }
}
