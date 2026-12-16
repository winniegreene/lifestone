using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The tries of a hunt order through the two routes that make one (docs/commands.md, <c>/hunt</c>; docs/instructions.md, the hunt row): a keyboard line, and a model's <c>instruct</c> item, which the desk binds to the same line. Both
/// reach the one parser (<see cref="HuntLine"/>), the same order, the same dedupe key and the same lease, refuse a bad count by the same name, and report the tries once it is more than one.
/// </summary>
public sealed partial class AutopilotHostTests
{
    /// <summary>The line an <c>instruct</c> body of one item binds to, read as the desk reads it (<see cref="InstructBody.Read"/>), or the whole read when it is refused.</summary>
    private static InstructRead Instruct(string item) => InstructBody.Read(JsonDocument.Parse($$"""{"iv":1,"items":[{{item}}]}""").RootElement.Clone(), "director");

    public static TheoryData<string> Callers => new() { "keyboard", "instruct" };

    /// <summary>The line the caller makes for <c>hunt &lt;ground&gt; kills 5 tries 3</c>: typed, or bound from the model's item.</summary>
    private static string LineOf(string caller, string ground, string tries)
    {
        if (caller == "keyboard")
        {
            return $"hunt {ground} kills 5 tries {tries}";
        }

        var read = Instruct($$"""{"do":"hunt","ground":"{{ground}}","until":"kills","n":5,"tries":{{tries}}}""");
        Assert.True(read.Refusal is null, $"{read.Refusal}: {read.Detail}");
        return Assert.Single(read.Items).Line;
    }

    [Theory]
    [MemberData(nameof(Callers))]
    public void An_order_with_tries_carries_them_from_its_line_to_its_lease_and_its_reports_whichever_route_made_it(string caller)
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var runner = LeaseRunner(dial, log);
        var g = HuntGround;
        var line = LineOf(caller, g, "3");
        Assert.Equal($"hunt {g} kills 5 tries 3", line); // the item binds to what the keyboard types

        var entry = runner.Submit(line, "desk", "h1", by: "director", kind: "hunt");
        Assert.Equal((CommandEntryState.Waiting, "waiting"), (entry.State, entry.Name));
        Assert.Equal(new HuntAsk(g, new HuntUntil(HuntUntilKind.Kills, 5), null, 3), entry.Order!.Hunt);
        Assert.Equal($"hunt|{g}|kills|5||tries|3", entry.Intent);
        Assert.Contains("tries 3", entry.Label, StringComparison.Ordinal); // the queue's and the status's lines name the order by its line

        // the same hunt with one try is another order: it is not the same act, and it keeps the key it always had
        Assert.Equal($"hunt|{g}|kills|5|", runner.Submit($"hunt {g} kills 5", "desk", "h2", by: "director", kind: "hunt").Intent);
        Assert.Equal(("refused", "same-intent:h1"), (runner.Submit($"hunt {g} kills 5 tries 3", "desk", "h3", by: "director", kind: "hunt").State.ToString().ToLowerInvariant(), runner.History[^1].Name));

        var lease = Take(dial, runner, entry);
        Assert.Equal((3, 0, "kills 5 tries 3"), (lease.Tries, lease.FailedTries, lease.Words));

        lease.Reached(log);
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "lease-on:" + g), (entry.State, entry.Name));
        Assert.Contains("; tries 3, 0 failed", entry.Detail, StringComparison.Ordinal); // the report shows the tries when there are more than one
        Assert.Contains(w.Lines, l => l.StartsWith($"autopilot order: h1 hunt {g}: lease on: she fights on its ground until kills 5 tries 3 (", StringComparison.Ordinal));

        var said = entry.Detail;
        Assert.False(lease.TryFailed("fight-retreat", log)); // the first failure of its ground: the order goes on
        runner.Tick();
        Assert.Equal((CommandEntryState.Running, "lease-on:" + g), (entry.State, entry.Name));
        Assert.Contains("; tries 3, 1 failed", entry.Detail, StringComparison.Ordinal);
        Assert.NotEqual(said, entry.Detail);
        Assert.Null(lease.EndAsked);
        Assert.Same(entry, runner.Active);

        Assert.False(lease.TryFailed("lost-race", log));
        Assert.True(lease.TryFailed("death", log)); // the third is the last: its end is asked as the scenario asks it
        lease.AskEnd($"failed:hunt:{g}:death", "a death while the hunt steered (deaths=1)" + lease.TriesNote);
        runner.Tick();
        Assert.Equal("lease-ending:failed:hunt:" + g + ":death", entry.Name);
        Assert.Contains("; tries 3, 3 failed", entry.Detail, StringComparison.Ordinal);

        lease.End($"failed:hunt:{g}:death", lease.EndAskedWhy!, log);
        runner.Tick();
        Assert.Equal((CommandEntryState.Failed, $"failed:hunt:{g}:death"), (entry.State, entry.Name));
        Assert.Contains("(try 3 of 3)", entry.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Callers))]
    public void An_order_with_no_tries_is_one_try_whichever_route_made_it_and_its_report_names_none(string caller)
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var line = caller == "keyboard" ? $"hunt {g} kills 5" : Assert.Single(Instruct($$"""{"do":"hunt","ground":"{{g}}","until":"kills","n":5}""").Items).Line;

        var entry = runner.Submit(line, "desk", "h1", by: "director", kind: "hunt");
        Assert.Equal(new HuntAsk(g, new HuntUntil(HuntUntilKind.Kills, 5), null), entry.Order!.Hunt);
        Assert.Equal(1, entry.Order.Hunt!.Tries);
        var lease = Take(dial, runner, entry);
        lease.Reached(w.Context().Log);
        runner.Tick();
        Assert.Equal(("kills 5", 1), (lease.Words, lease.Tries));
        Assert.DoesNotContain("tries", entry.Detail, StringComparison.Ordinal);

        Assert.True(lease.TryFailed("fight-retreat", w.Context().Log)); // its first failure is its last
        Assert.Equal(string.Empty, lease.TriesNote);
    }

    [Theory]
    [MemberData(nameof(Callers))]
    public void A_tries_count_that_is_no_whole_number_from_1_to_10_is_refused_by_name_whichever_route_made_it(string caller)
    {
        var (w, dial) = LeaseRig();
        var runner = LeaseRunner(dial, w.Context().Log);
        var g = HuntGround;
        var n = 0;
        foreach (var tries in new[] { "0", "11", "-1", "2.5", "\"three\"", "9999999999" })
        {
            if (caller == "keyboard")
            {
                if (tries.Contains('"', StringComparison.Ordinal))
                {
                    continue; // a typed word is a word: the item's string is the model's mistake
                }

                var entry = runner.Submit($"hunt {g} kills 5 tries {tries}", "desk", "b" + ++n, by: "director", kind: "hunt");
                Assert.Equal((CommandEntryState.Refused, "bad-args"), (entry.State, entry.Name));
                Assert.Contains("tries", entry.Detail, StringComparison.Ordinal);
            }
            else
            {
                var read = Instruct($$"""{"do":"hunt","ground":"{{g}}","until":"kills","n":5,"tries":{{tries}}}""");
                Assert.Equal("bad-args", read.Refusal);
                Assert.Equal(1, read.FailedItem);
                Assert.Contains("tries", read.Detail, StringComparison.Ordinal);
                Assert.Empty(read.Items); // all or none
            }
        }

        Assert.Empty(runner.Queued); // a refused line asks nothing
    }

    [Fact]
    public void The_failed_tries_are_saved_with_the_lease_and_a_restart_goes_on_with_the_tries_that_are_left()
    {
        var (w, dial) = LeaseRig();
        var log = w.Context().Log;
        var store = new MemoryCheckpointStore();
        var runner = LeaseRunner(dial, log, store);
        runner.Tick();
        var g = HuntGround;
        var entry = runner.Submit($"hunt {g} kills 5 tries 3", "desk", "h1", by: "director", kind: "hunt");
        var lease = Take(dial, runner, entry);
        Assert.False(lease.TryFailed("fight-retreat", log));
        Assert.False(lease.TryFailed("death", log));
        runner.Tick();
        dial.Now = 2; // past the coalesce
        runner.Tick();
        var saved = Assert.Single(Stored(store).Items);
        Assert.Equal(2, saved.Lease!.TriesFailed);
        Assert.Equal($"hunt {g} kills 5 tries 3", saved.Line);

        var (w2, again) = LeaseRig(); // the process ends with the order taken; a new one reads the book
        var after = LeaseRunner(again, w2.Context().Log, store);
        var back = Assert.Single(after.Queued);
        after.Tick();
        Assert.Equal(new HuntAsk(g, new HuntUntil(HuntUntilKind.Kills, 5), lease.Progress, 3), back.Order!.Hunt); // the line says the tries, the book how many were lost
        var rearmed = Take(again, after, back);
        Assert.Equal((3, 2, 1, true), (rearmed.Tries, rearmed.FailedTries, rearmed.TriesLeft, rearmed.Retrying));
        Assert.True(rearmed.TryFailed("lost-race", w2.Context().Log)); // the third failure, after the restart, is the last
    }
}
