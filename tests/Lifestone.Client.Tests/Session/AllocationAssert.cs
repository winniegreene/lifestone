namespace Lifestone.Client.Tests.Session;

/// <summary>Allocation checks for the session's hot paths (run them in <see cref="AllocationMeasurementCollection"/>).</summary>
internal static class AllocationAssert
{
    /// <summary>The windows that may allocate before the check fails: a warm call that allocates does so in every window.</summary>
    public const int AllocatingWindows = 3;

    /// <summary>The windows measured at most, those with a GC inside among them.</summary>
    public const int Windows = 12;

    /// <summary>
    /// Runs <paramref name="work"/> once to warm up, then measures it one call a window until two windows in a row, with no GC
    /// inside, allocate nothing. A warm call that allocates shows in every window, and one that allocates every other call in
    /// every second window, so neither gives two clean windows in a row; it fails after <see cref="AllocatingWindows"/> windows
    /// that allocated. A one-off of the runtime's lands in one window only (an array pool refilled after a collection trimmed
    /// it, for one), so a busy machine does not fail the check. A window with a GC inside is not judged and breaks the run of
    /// clean ones.
    /// </summary>
    public static void Nothing(Action work)
    {
        work();
        var clean = 0;
        var allocated = new List<long>(AllocatingWindows);
        for (var attempt = 0; attempt < Windows; attempt++)
        {
            var window = AllocationWindow.Open();
            work();
            var (bytes, gcInside) = window.Close();
            if (gcInside)
            {
                clean = 0;
                continue;
            }

            if (bytes == 0)
            {
                if (++clean == 2)
                {
                    return;
                }

                continue;
            }

            clean = 0;
            allocated.Add(bytes);
            if (allocated.Count == AllocatingWindows)
            {
                Assert.Fail($"{AllocatingWindows} measured windows allocated: {string.Join(", ", allocated)} bytes");
            }
        }

        Assert.Fail($"no two windows in a row without a GC inside allocated nothing in {Windows} (the windows that allocated: {(allocated.Count == 0 ? "none" : string.Join(", ", allocated) + " bytes")})");
    }
}
