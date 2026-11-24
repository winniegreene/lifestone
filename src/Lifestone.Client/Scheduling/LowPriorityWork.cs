namespace Lifestone.Client.Scheduling;

/// <summary>
/// One piece of long background work on a dedicated thread of its own at <see cref="ThreadPriority.BelowNormal"/> (the owner, 2026-11-22: the background work at a lower priority, so it never takes the machine;
/// docs/thinking-thread.md): what <c>Task.Factory.StartNew(..., TaskCreationOptions.LongRunning, ...)</c> did for the autopilot's loads (the spell table, a dungeon's rooms), one thread a load, but under the game's
/// own threads and every program at normal priority. The work must not touch what the game thread changes meanwhile (the loads read the dats, which are thread-safe, and build new objects). Not retail: Lifestone's own.
/// </summary>
public static class LowPriorityWork
{
    /// <summary>The threads' priority.</summary>
    public static ThreadPriority Priority => ThreadPriority.BelowNormal;

    /// <summary>Runs <paramref name="work"/> on a new background thread at <see cref="Priority"/> named <c>lifestone-</c><paramref name="name"/>.</summary>
    /// <typeparam name="T">The result's type.</typeparam>
    /// <param name="name">The thread's name after <c>lifestone-</c>.</param>
    /// <param name="work">The work.</param>
    /// <returns>A task that ends with the work's result, or faulted with its exception.</returns>
    public static Task<T> Run<T>(string name, Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(work);
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(work());
            }
            catch (Exception e)
            {
                done.SetException(e);
            }
        })
        {
            IsBackground = true,
            Name = "lifestone-" + name,
            Priority = Priority,
        };
        thread.Start();
        return done.Task;
    }
}
