using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Lifestone.Client.Tests;
using Lifestone.ServerMod.Tests.Support;

namespace Lifestone.ServerMod.Tests.Scripts;

public sealed class VillaResumeScriptTests
{
    [Theory]
    [InlineData("success")]
    [InlineData("missing-item")]
    [InlineData("pack")]
    [InlineData("unconfirmed")]
    [InlineData("wrong-pair")]
    [InlineData("new-item")]
    public async Task PairedResumeRequiresVerifiedArchiveAndOnlyRunsOnce(string mode)
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            string PathOf(string name) => Path.Combine(dir.FullName, name);
            var module = RepositoryFiles.PathOf("tools", "lib", "VillaResume.psm1");
            var checkpoint = PathOf("autopilot/qwinnie.json");
            dir.CreateSubdirectory("autopilot");
            const string before = """
                {"character":"Qwinnie","characterGuid":100,"minutesUsed":451,"completed":["quest"],
                 "chests":[{"guid":2,"items":[{"guid":3000000001,"wcid":44,"count":42,"name":"item"}]},{"guid":3,"items":[]}]}
                """;
            File.WriteAllText(checkpoint, before);
            var args = $$"""
                Import-Module {{PowerShellHost.Quote(module)}} -Force
                $root = {{PowerShellHost.Quote(dir.FullName)}}
                $options = @{ Store=$root; UserData=$root; Pair=[guid]'{{Guid.NewGuid()}}' }
                """;
            var start = args + "\n" + $$"""
                New-VillaResumePlan @options -House 99
                if ('{{mode}}' -eq 'wrong-pair') { $options.Pair = [guid]::NewGuid() }
                if ('{{mode}}' -eq 'new-item') {
                    $file = Join-Path $root 'autopilot/qwinnie.json'
                    [IO.File]::WriteAllText($file, [IO.File]::ReadAllText($file).Replace('3000000001','3000000002'))
                }
                Invoke-VillaResume @options -Runtime $root
                """;
            var run = Task.Run(() => PowerShellHost.Run("pwsh", start, 35));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            var signal = PathOf("villa-resume.request");
            while (!File.Exists(signal) && !run.IsCompleted)
                await Task.Delay(25, timeout.Token);
            string? id = null;
            if (File.Exists(signal))
            {
                id = File.ReadAllText(signal);
                using var pipe = new NamedPipeClientStream(".", "ls-villa-" + id, PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(timeout.Token);
                using var reader = new StreamReader(pipe);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
                var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
                var plan = JsonSerializer.Deserialize<ResumeChests>((await reader.ReadLineAsync(timeout.Token))!, options)!;
                plan.Validate();
                Assert.Equal(100u, plan.Owner);
                var archive = JsonSerializer.Serialize(new
                {
                    format = "lifestone-villa-v1", id, owner = plan.Owner, house = 99, chests = plan.Chests,
                    items = new[]
                    {
                        new
                        {
                            // ACE.Entity.Enum.WeenieType distinguishes Clothing (2) from Container (21).
                            id = 3000000001u, weenie_class_id = 44, weenie_type = mode == "pack" ? 21 : 2,
                            biota_properties_iid = new[] { new { type = 2, value = 2 } },
                            biota_properties_int = new[] { new { type = 12, value = 42 } },
                        },
                    }.Take(mode == "missing-item" ? 0 : 1),
                }, options);
                await writer.WriteLineAsync(archive);
                var receipt = await reader.ReadLineAsync(timeout.Token);
                if (mode is "missing-item" or "pack")
                    Assert.Null(receipt);
                else
                {
                    Assert.Equal(ResumeChests.Receipt(id, archive), receipt);
                    var history = PathOf($"history/{plan.Owner}/{id}");
                    Assert.Equal(archive, File.ReadAllText(Path.Combine(history, "chests.json")));
                    Assert.Equal(before, File.ReadAllText(Path.Combine(history, "checkpoint.before.json")));
                    Assert.Equal(before, File.ReadAllText(checkpoint));
                    await writer.WriteLineAsync(mode == "success" ? "verified " + id : "unexpected");
                }
            }
            var result = await run;
            Assert.False(File.Exists(signal), result.AllText);
            Assert.Equal(mode is "wrong-pair" or "new-item", id == null);
            Assert.True((mode == "success") == (result.ExitCode == 0), result.AllText);
            Assert.Equal(mode is "wrong-pair" or "new-item" or "missing-item" or "pack", File.Exists(PathOf("Qwinnie.next.json")));
            Assert.Equal(mode == "unconfirmed", File.Exists(PathOf("Qwinnie.started.json")));
            using var saved = JsonDocument.Parse(File.ReadAllText(checkpoint));
            Assert.Equal(mode != "success", saved.RootElement.TryGetProperty("chests", out _));
            Assert.Equal("quest", saved.RootElement.GetProperty("completed")[0].GetString());
            Assert.Equal(451, saved.RootElement.GetProperty("minutesUsed").GetInt32());
            if (mode is "success" or "unconfirmed")
            {
                var again = PowerShellHost.Run("pwsh", args + "\nInvoke-VillaResume @options -Runtime $root");
                if (mode == "success")
                    Assert.True(again.ExitCode == 0, again.AllText);
                else
                    Assert.Contains("needs review", again.AllText, StringComparison.Ordinal);
            }
        }
        finally { dir.Delete(recursive: true); }
    }
}
