using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace Lifestone.Tests.Shared;

/// <summary>
/// Every test host runs in the owner's light mode, whoever starts it: below normal priority, on the upper half of the logical processors (cores 16 to 31 here, where cores 0 to 15 hold the cache games
/// favour; <c>src/Lifestone.WorldWalk/MachineLimits.cs</c>). It is set as the test assembly loads and ends with the process; nothing is written to the machine. tests/Shared/README.md.
/// </summary>
internal static class TestHostLimits
{
    [SuppressMessage("Usage", "CA2255", Justification = "the test host's own setting, not a library's")]
    [ModuleInitializer]
    internal static void Apply()
    {
        using var self = Process.GetCurrentProcess();
        if (self.PriorityClass is ProcessPriorityClass.Normal or ProcessPriorityClass.AboveNormal or ProcessPriorityClass.High or ProcessPriorityClass.RealTime)
        {
            self.PriorityClass = ProcessPriorityClass.BelowNormal;
        }

        ulong wanted = 0;
        ulong actual = 0;
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            var allowed = (ulong)(long)self.ProcessorAffinity;
            wanted = Affinity(allowed);
            if (wanted != allowed)
            {
                self.ProcessorAffinity = (nint)(long)wanted;
            }

            self.Refresh();
            actual = (ulong)(long)self.ProcessorAffinity;
        }

        self.Refresh();
        if (actual != wanted || self.PriorityClass is ProcessPriorityClass.Normal or ProcessPriorityClass.AboveNormal or ProcessPriorityClass.High or ProcessPriorityClass.RealTime)
        {
            throw new InvalidOperationException($"test-host-limits-not-applied: priority {self.PriorityClass}, affinity 0x{actual:X}, wanted 0x{wanted:X}");
        }
    }

    /// <summary>
    /// The upper half of the processors a host may use, counted up to the highest one it may use: 0xFFFF0000 for a host allowed all 32, and the same again for one already there. What it may use when
    /// that half holds none of them.
    /// </summary>
    internal static ulong Affinity(ulong allowed)
    {
        var processors = 64 - BitOperations.LeadingZeroCount(allowed);
        if (processors < 2)
        {
            return allowed;
        }

        var lowerHalf = (1UL << (processors / 2)) - 1;
        var upper = allowed & ~lowerHalf;
        return upper == 0 ? allowed : upper;
    }
}
