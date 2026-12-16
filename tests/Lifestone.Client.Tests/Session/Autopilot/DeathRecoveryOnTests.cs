using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;
using Xunit.Abstractions;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The body recovery (docs/milestones/m6-finalization.md row F-0183, slice 3): after a death she goes for her body first; a failed try is followed by a second one; two failed tries stop the run by <c>body-lost</c>; a body
/// holding only coin is let go. The scripted world draws no luck: each death station's end is the row's own, and every run is bounded by the rig's frame cap.
/// </summary>
public sealed class DeathRecoveryOnTests(ITestOutputHelper output)
{
    private const string OnLine = "death recovery: on:";

    private static AutopilotOptions With(AutopilotJob job = AutopilotJob.Den) => new()
    {
        TestDeath = true,
        Job = job,
    };

    /// <summary>The ends of the death station's tries, in order: the first is the scripted death (it makes the corpse), a later one is the station entered again for the owed body.</summary>
    public static TheoryData<string, string[], string?, string[], int> Rows => new()
    {
        { "recovered on try 1", ["yes"], null, ["move=done today=counted"], 1 },
        { "nothing owed", ["none-needed"], null, ["move=done today=counted"], 1 },
        { "only coin: the body is let go and the run goes on", ["no:none-needed"], null, ["move=done today=counted"], 1 },
        { "try 1 aborts, the burn, try 2 recovers", ["no:trip-over-90s", "yes"], null, ["move=burn today=counted", "move=done today=counted"], 2 },
        { "try 1 not found, try 2 recovers", ["not-found", "yes"], null, ["move=burn today=counted", "move=done today=counted"], 2 },
        { "she dies on try 1's trip: the older body stays owed, the newer waits, both are got back", ["died", "yes", "yes"], null, ["move=try-now today=fetch", "move=burn today=restart", "move=try-now today=counted", "move=done today=counted"], 3 },
        { "she dies on try 1's trip and try 2 fails: the run stops", ["died", "no:open-refused"], "body-lost", ["move=try-now today=fetch", "move=burn today=restart", "move=stop today=counted"], 2 },
        { "try 2 fails: the run stops", ["no:trip-over-90s", "no:open-refused"], "body-lost", ["move=burn today=counted", "move=stop today=counted"], 2 },
        { "the clock calls the body rotted: try 2 goes and ends not found, the run stops", ["rotted", "not-found"], "body-lost", ["move=burn today=counted", "move=stop today=counted"], 2 },
    };

    /// <summary>Try 1's station: she dies, her body is made, the vitae-first rule is asked for it; she dies again on the way, a newer body is made and the rule is asked again; the handler ends where the body stands.</summary>
    private static ScriptedRun DiedOnTheTrip(ApWorld w, string name, Func<JourneyContext> context)
    {
        DeathFacts Facts(uint guid) => w.Trip.View.State.Objects.TryGet(guid, out var o) ? new DeathFacts(guid, o.Position, w.Now) : default;
        string? asked = null;
        return new ScriptedRun(
            name,
            step =>
            {
                switch (step)
                {
                    case 0:
                        return w.Factory.Died();
                    case 1:
                        w.Level(43);
                        MakeCorpse(w, 0x80000901);
                        return null;
                    case 2:
                        context().Facts.DeferCorpse!(w.Trip.View, Facts(0x80000901), w.Now);
                        return w.Factory.Died();
                    case 3:
                        MakeCorpse(w, 0x80000902);
                        return null;
                    case 4:
                        asked = context().Facts.DeferCorpse!(w.Trip.View, Facts(0x80000902), w.Now);
                        return ScenarioStatus.Succeeded;
                    default:
                        return ScenarioStatus.Succeeded;
                }
            },
            () => asked is null ? "deaths=2 corpse_recovered=no trip_abort=none" : "deaths=2 corpse_recovered=deferred trip_abort=vitae-first");
    }

    private static void MakeCorpse(ApWorld w, uint guid = 0x80000901)
    {
        var h = w.Trip.Vendor.H.R;
        var cell = w.Trip.Vendor.H.State.Self.Position?.CellId ?? 0x01D90123;
        var corpse = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(cell, 50, 30), name: "Corpse");
        corpse = corpse with { Weenie = corpse.Weenie with { Name = "Corpse of " + w.Trip.Vendor.H.State.Self.Name, ObjectDescriptionFlags = WorldObjectTable.CorpseFlag } };
        h.Reducer.OnCreateObject(h.Context, corpse, isUpdate: false);
    }

    [Theory]
    [MemberData(nameof(Rows))]
    public void She_goes_for_her_body_first_tries_once_more_and_stops_only_when_two_tries_fail(string row, string[] ends, string? stop, string[] lines, int stations)
    {
        var w = new ApWorld(Den, output, atHome: false);
        var calls = 0;
        JourneyContext? context = null;
        w.Prime = c => context = c;
        w.Factory.Script = spec =>
        {
            if (spec.Kind != StationKinds.Death)
            {
                return null;
            }

            var end = ends[Math.Min(calls++, ends.Length - 1)].Split(':');
            var first = calls == 1;
            if (end[0] == "died")
            {
                return DiedOnTheTrip(w, spec.Name, () => context!);
            }

            var abort = end.Length > 1 ? end[1] : "none";
            var corpse = end[0] == "no" ? "no" : end[0];
            return new ScriptedRun(
                spec.Name,
                step =>
                {
                    if (first && step == 0)
                    {
                        return w.Factory.Died();
                    }

                    if (first && step == 1)
                    {
                        w.Level(43); // the rot time and the burn read her level at the death
                        MakeCorpse(w);
                        return null;
                    }

                    return ScenarioStatus.Succeeded;
                },
                () => $"deaths={(first ? 1 : 0)} corpse_recovered={corpse} trip_abort={abort} route=recall rebuffed=yes");
        };
        var autopilot = w.Autopilot(With());

        w.Run(autopilot, a => stop is null ? a.Cycles > stations : a.State == AutopilotState.Stopped);

        output.WriteLine(row);
        foreach (var line in w.Lines.Where(l => l.Contains("death recovery", StringComparison.Ordinal)))
        {
            output.WriteLine(line);
        }

        Assert.Equal(stop, autopilot.StopName);
        var got = w.Lines.Where(l => l.Contains(OnLine + " move=", StringComparison.Ordinal)).ToList();
        Assert.Equal(lines.Length, got.Count);
        for (var i = 0; i < lines.Length; i++)
        {
            Assert.Contains(lines[i], got[i], StringComparison.Ordinal);
        }

        Assert.Equal(stations, w.Lines.Count(l => l.Contains("autopilot death: station death ended", StringComparison.Ordinal)));
        if (stop is not null)
        {
            Assert.Equal(AutopilotPlain.BodyLostStop, AutopilotPlain.StopReason(stop));
        }
    }

    [Fact]
    public void The_vitae_first_deferral_does_not_happen_before_try_one()
    {
        // Dora's report run (level 43, Tusker Barracks): the old rule deferred the trip behind the vitae. Now she goes for the body first.
        var w = new ApWorld(Den, output, atHome: false);
        var context = w.Context();
        var autopilot = new AutopilotScenario(With(AutopilotJob.LevelUp), w.Factory, context, null, null, null);

        var answer = context.Facts.DeferCorpse!(w.Trip.View, new DeathFacts(0x80000123, null, 100), 200);

        Assert.Null(answer); // fetch now
        Assert.Contains(w.Lines, l => l.Contains(OnLine + " move=try-now today=fetch", StringComparison.Ordinal));
        Assert.DoesNotContain(w.Lines, l => l.Contains("vitae burn: deferred", StringComparison.Ordinal));
        GC.KeepAlive(autopilot);
    }

    [Fact]
    public void A_corpse_trip_given_up_after_the_station_failed_is_a_failed_try_and_is_asked_of_the_rule()
    {
        var w = new ApWorld(Den, output, atHome: false);
        w.Factory.FailWith = spec => spec.Kind == StationKinds.Death ? "handler: route=rung-change: travel:rung-change:exit:tusker-burrow:walk" : null;
        var autopilot = w.Autopilot(With());

        w.Run(autopilot, a => a.Cycles == 1 || a.State == AutopilotState.Stopped);

        Assert.Contains(w.Lines, l => l.Contains(OnLine + " move=burn today=corpse-lost", StringComparison.Ordinal));
        Assert.Equal(1, autopilot.Totals.CorpsesLost + autopilot.CycleTally.CorpsesLost);
    }
}
