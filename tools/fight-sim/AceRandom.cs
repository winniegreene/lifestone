// Reaches into ACEmulator/ACE@95ef426d Source/ACE.Common/ThreadSafeRandom.cs (AGPL-3.0): its private per-thread System.Random, made unseeded. Nothing of ACE is re-expressed here and no ACE source is copied
// (docs/third-party/fight-sim.md).

using System.Reflection;
using ACE.Common;

namespace Lifestone.FightSim;

/// <summary>
/// Seeds ACE's random source on this thread, so the rolls ACE's code makes for one creature, or for one run of fights, are the same in every process and in any order (docs/fight-sim.md, "The samples").
/// </summary>
internal static class AceRandom
{
    private static readonly ThreadLocal<Random> Source = typeof(ThreadSafeRandom).GetField("random", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as ThreadLocal<Random>
        ?? throw new InvalidOperationException("TODO(fight-sim-ace-random): ACE's ThreadSafeRandom holds no static ThreadLocal<Random> named 'random'; its rolls cannot be seeded");

    /// <summary>Mixed into every seed (<c>--seed</c>): another draw of every sample, to measure how far a figure moves with its draw.</summary>
    public static int Offset { get; private set; }

    /// <summary>Sets the offset, then proves the hook: one seed gives ACE's rolls the same values twice.</summary>
    public static void Start(int offset)
    {
        Offset = offset;
        Seed(0);
        var first = ThreadSafeRandom.Next(0, int.MaxValue - 1);
        Seed(0);
        if (ThreadSafeRandom.Next(0, int.MaxValue - 1) != first)
        {
            throw new InvalidOperationException("TODO(fight-sim-ace-random): seeding ACE's ThreadSafeRandom did not repeat its rolls");
        }
    }

    /// <summary>Seeds ACE's rolls on this thread from <paramref name="key"/> (a weenie class id, a run's seed) and <see cref="Offset"/>.</summary>
    public static void Seed(long key) => Source.Value = new Random(Mixed(key));

    /// <summary>The seed for the simulator's own <see cref="Random"/> keyed by <paramref name="key"/>, the offset mixed in: SplitMix64's finaliser, so every bit of the key (a spawn's number sits in its high half) moves the seed.</summary>
    public static int Mixed(long key)
    {
        unchecked
        {
            var z = (ulong)key + (0x9E3779B97F4A7C15UL * (ulong)(Offset + 1));
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return (int)(z ^ (z >> 31));
        }
    }
}
