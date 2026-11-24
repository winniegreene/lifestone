using System.Diagnostics;
using Lifestone.Tests.Shared;

namespace Lifestone.Data.Tests.Checkout;

/// <summary>The test host's light mode (<see cref="TestHostLimits"/>): the mask it picks, and that this host runs under it.</summary>
public sealed class TestHostLimitsTests
{
    [Theory]
    [InlineData(0xFFFFFFFFUL, 0xFFFF0000UL)]
    [InlineData(0xFFFF0000UL, 0xFFFF0000UL)]
    [InlineData(0xFFFFFFFFFFFFFFFFUL, 0xFFFFFFFF00000000UL)]
    [InlineData(0x1UL, 0x1UL)]
    public void The_host_takes_the_upper_half_of_what_it_may_use_and_keeps_it(ulong allowed, ulong wanted)
    {
        Assert.Equal(wanted, TestHostLimits.Affinity(allowed));
        Assert.Equal(wanted, TestHostLimits.Affinity(wanted));
    }

    [Fact]
    public void This_host_runs_below_normal_on_its_half()
    {
        using var self = Process.GetCurrentProcess();
        Assert.True(self.PriorityClass is ProcessPriorityClass.BelowNormal or ProcessPriorityClass.Idle, $"priority {self.PriorityClass}");
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            var mask = (ulong)(long)self.ProcessorAffinity;
            Assert.Equal(TestHostLimits.Affinity(mask), mask);
        }
    }
}
