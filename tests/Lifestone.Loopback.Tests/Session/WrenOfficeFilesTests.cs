using Lifestone.Hosting;

namespace Lifestone.Loopback.Tests.Session;

public sealed class WrenOfficeFilesTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("lifestone-wren-office-");

    [Fact]
    public void A_resume_shares_work_orders_but_reads_only_its_own_run_signals()
    {
        var first = new WrenOfficeFiles(_folder.FullName, "first");
        var resumed = new WrenOfficeFiles(_folder.FullName, "resumed");

        Assert.Null(first.Read("job"));
        first.Publish("job", "work order");
        Assert.Equal("work order", resumed.Read("job"));
        resumed.Publish("job", "");
        Assert.Equal("", first.Read("job"));
        Assert.False(File.Exists(Path.Combine(_folder.FullName, "job.tmp")));

        foreach (var key in new[] { "ready", "stop", "caster-pack", "fire-next", "bludgeon-next", "workshop-status" })
        {
            first.Publish(key, "first run");
            Assert.Equal("first run", File.ReadAllText(Path.Combine(_folder.FullName, $"{key}-first")));
            Assert.False(resumed.Exists(key));
            Assert.Null(resumed.Read(key));
            resumed.Publish(key, "resumed run");
            Assert.True(resumed.Exists(key));
            Assert.Equal("resumed run", resumed.Read(key));
            Assert.Equal("first run", first.Read(key));
        }
    }

    public void Dispose()
    {
        foreach (var file in _folder.EnumerateFiles())
            file.Delete();
        _folder.Delete();
    }
}
