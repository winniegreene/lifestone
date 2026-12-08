namespace Lifestone.Client.Tests.Session;

/// <summary>
/// The allocation check's own rule (<see cref="AllocationAssert.Nothing"/>): a warm call that allocates fails it every time, as
/// does one that allocates every other call; a single allocation after the warm-up, as the runtime's own one-offs are, does not.
/// </summary>
[Collection(AllocationMeasurementCollection.Name)]
public sealed class AllocationAssertTests
{
    private static byte[]? _sink; // the arrays escape, so no JIT keeps them on the stack

    [Fact]
    public void A_warm_call_that_allocates_fails_and_so_does_one_every_other_call()
    {
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AllocationAssert.Nothing(() => _sink = new byte[64]));

        var calls = 0;
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AllocationAssert.Nothing(() => _sink = ++calls % 2 == 0 ? new byte[64] : _sink));

        calls = 0;
        Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => AllocationAssert.Nothing(() => _sink = ++calls % 2 == 1 ? new byte[64] : _sink));
    }

    [Fact]
    public void One_allocation_after_the_warm_up_does_not_fail_it()
    {
        var calls = 0;
        AllocationAssert.Nothing(() => _sink = ++calls == 2 ? new byte[64] : _sink);
        Assert.True(calls >= 4); // the warm-up, the window that allocated, and two clean windows
    }
}
