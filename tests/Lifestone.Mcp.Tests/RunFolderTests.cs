using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Mcp.Run;

namespace Lifestone.Mcp.Tests;

/// <summary>The run folder (docs/instructions.md section 7): one writer per folder, and the probes it writes are orders the desk's own parser accepts.</summary>
public sealed class RunFolderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-run-" + Guid.NewGuid().ToString("N"));

    public RunFolderTests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Only_one_server_holds_the_writer_lock_and_it_frees_when_that_server_ends()
    {
        using var first = new RunFolder(_dir);
        Assert.True(first.TryTakeWriter());
        using (var second = new RunFolder(_dir))
        {
            Assert.False(second.TryTakeWriter());
        }

        first.Dispose();
        using var third = new RunFolder(_dir);
        Assert.True(third.TryTakeWriter());
    }

    [Fact]
    public void Ids_rise_and_are_ids_the_desk_accepts()
    {
        using var run = new RunFolder(_dir);
        var (a, idA) = run.NextId();
        var (b, idB) = run.NextId();
        Assert.True(b > a);
        Assert.True(SteerOrder.IsId(idA) && SteerOrder.IsId(idB));
        Assert.True(SteerFileName.TryParse($"{a}-{idA}.json", out var seq, out var id) && seq == a && id == idA);
    }

    [Fact]
    public void Ids_taken_at_once_by_many_calls_are_all_different()
    {
        // Sheet calls for different sections probe at the same time, and two equal ids would name one inbox file twice.
        using var run = new RunFolder(_dir);
        var ids = new System.Collections.Concurrent.ConcurrentBag<long>();
        Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            for (var i = 0; i < 2000; i++)
            {
                ids.Add(run.NextId().Seq);
            }
        });

        Assert.Equal(16_000, ids.Distinct().Count());
    }

    [Fact]
    public void The_writer_lock_taken_by_many_calls_at_once_is_taken_once_and_every_call_is_the_writer()
    {
        for (var round = 0; round < 20; round++)
        {
            using var run = new RunFolder(_dir);
            var answers = new System.Collections.Concurrent.ConcurrentBag<bool>();
            Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ => answers.Add(run.TryTakeWriter()));
            Assert.All(answers, Assert.True);
        }
    }

    [Fact]
    public async Task A_sheet_probe_is_an_order_the_desk_parses_and_its_report_is_returned()
    {
        WriteStatus();
        using var run = new RunFolder(_dir);
        using var cancel = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var probe = run.ProbeAsync(SteerKinds.Sheet, new JsonObject { ["section"] = "skills" }, "test", "observer", TimeSpan.FromSeconds(8), cancel.Token);

        // Play the desk: read the inbox file with the desk's own parser, then answer it.
        var file = await WaitForInboxFile(cancel.Token);
        var parsed = SteerOrder.Parse(await DeskFiles.ReadAsync(file, cancel.Token));
        Assert.Null(parsed.Refusal);
        Assert.Equal(SteerKinds.Sheet, parsed.Order!.Kind);
        Assert.Equal("observer", parsed.Order.By);
        Assert.Equal("0x50000A12", parsed.Order.Guard.CharacterGuid is { } g ? $"0x{g:X8}" : null);
        Directory.CreateDirectory(Path.Combine(_dir, "outbox"));
        await File.WriteAllTextAsync(Path.Combine(_dir, "outbox", parsed.Order.Id + ".json"), $$"""{"v":1,"id":"{{parsed.Order.Id}}","kind":"sheet","state":"done","name":"sheet:skills","detail":""}""", new UTF8Encoding(false), cancel.Token);

        var (report, refusal) = await probe;
        Assert.Null(refusal);
        Assert.Equal("done", report!["state"]!.GetValue<string>());
    }

    [Fact]
    public async Task Only_probes_are_sent_and_no_status_means_desk_stale()
    {
        using var run = new RunFolder(_dir);
        var (_, notProbe) = await run.ProbeAsync(SteerKinds.Trip, null, "test", "observer", TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.StartsWith("not-a-probe", notProbe, StringComparison.Ordinal);
        var (_, stale) = await run.ProbeAsync(SteerKinds.Sheet, new JsonObject { ["section"] = "skills" }, "test", "observer", TimeSpan.FromSeconds(1), CancellationToken.None);
        Assert.StartsWith("desk-stale", stale, StringComparison.Ordinal);
    }

    private void WriteStatus() => File.WriteAllText(Path.Combine(_dir, SteerSpool.StatusFile), """{"v":1,"character":{"name":"Test Mage","guid":"0x50000A12"}}""");

    private async Task<string> WaitForInboxFile(CancellationToken cancel)
    {
        var inbox = Path.Combine(_dir, "inbox");
        while (true)
        {
            if (Directory.Exists(inbox) && Directory.GetFiles(inbox, "*.json") is [var file])
            {
                return file;
            }

            await Task.Delay(20, cancel);
        }
    }
}
