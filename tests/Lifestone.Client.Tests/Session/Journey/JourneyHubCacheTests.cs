using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class JourneyHubCacheTests
{
    [Fact]
    public void A_ground_change_reuses_pending_or_finished_work_and_can_retry_a_failed_warm_up()
    {
        var cache = new JourneyHubCache();
        var pending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Assert.True(cache.TryStart(() => pending.Task));
        Assert.False(cache.TryStart(() => throw new InvalidOperationException("duplicate worker")));
        pending.SetResult(false);
        Assert.True(cache.TryStart(() => Task.FromResult(true)));
        Assert.False(cache.TryStart(() => throw new InvalidOperationException("repeated work")));
        Assert.True(new JourneyHubCache().TryStart(() => Task.FromResult(true)));
    }
}
