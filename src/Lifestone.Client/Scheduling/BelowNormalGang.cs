using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace Lifestone.Client.Scheduling;

/// <summary>
/// A few dedicated helper threads at <see cref="ThreadPriority.BelowNormal"/> that share loops with the thread that asks (<see cref="For"/>): the outfit search scores on up to four cores at below-normal
/// priority (the owner, 2026-12-11; docs/thinking-thread.md). The asking thread works the loop too, so a gang of n helpers runs at most n + 1 bodies at once; nested loops are worked by their own asker, so
/// none waits on a helper that is busy. Not retail: Lifestone's own.
/// </summary>
public sealed class BelowNormalGang : IDisposable
{
    private readonly BlockingCollection<Action> _work = new(new ConcurrentQueue<Action>());
    private readonly Thread[] _threads;

    /// <summary>A gang of <paramref name="helpers"/> threads named <c>lifestone-</c><paramref name="name"/>; 0 helpers runs every loop on the asking thread.</summary>
    /// <param name="helpers">The helper threads, besides the asking one.</param>
    /// <param name="name">The threads' name after <c>lifestone-</c>.</param>
    public BelowNormalGang(int helpers, string name)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(helpers);
        ArgumentNullException.ThrowIfNull(name);
        _threads = new Thread[helpers];
        for (var i = 0; i < helpers; i++)
        {
            _threads[i] = new Thread(() =>
            {
                foreach (var work in _work.GetConsumingEnumerable())
                {
                    work();
                }
            })
            {
                IsBackground = true,
                Name = "lifestone-" + name,
                Priority = ThreadPriority.BelowNormal,
            };
            _threads[i].Start();
        }
    }

    /// <summary>The helper threads.</summary>
    public int Helpers => _threads.Length;

    /// <summary>Runs <paramref name="body"/> for 0 to <paramref name="count"/> - 1 on the asking thread and the helpers, and returns when every one has run. The first exception is thrown after all have run.</summary>
    /// <param name="count">The bodies.</param>
    /// <param name="body">One body, by its index; it must be safe to run beside the others.</param>
    public void For(int count, Action<int> body)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (count <= 1 || _threads.Length == 0)
        {
            for (var i = 0; i < count; i++)
            {
                body(i);
            }

            return;
        }

        var next = -1;
        var left = count;
        Exception? failed = null;
        var done = new ManualResetEventSlim();
        void Drain()
        {
            int i;
            while ((i = Interlocked.Increment(ref next)) < count)
            {
                try
                {
                    body(i);
                }
                catch (Exception e)
                {
                    Interlocked.CompareExchange(ref failed, e, null);
                }

                if (Interlocked.Decrement(ref left) == 0)
                {
                    done.Set();
                }
            }
        }

        for (var h = 0; h < Math.Min(_threads.Length, count - 1); h++)
        {
            _work.Add(Drain);
        }

        Drain();
        done.Wait();
        if (failed is not null)
        {
            ExceptionDispatchInfo.Throw(failed);
        }
    }

    /// <summary>Ends the helpers once the loops given them have run.</summary>
    public void Dispose() => _work.CompleteAdding();
}
