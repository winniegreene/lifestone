namespace Lifestone.Client.Session.Autopilot;

/// <summary>What a wait for the lull reads on the hostile watch.</summary>
internal enum LullRead
{
    /// <summary>No hit inside the quiet (<see cref="HostileWatch.Lull"/>): a creature that only stands near holds nothing.</summary>
    NoHit,

    /// <summary>No hit inside the quiet and no creature of the ground within the reach (<see cref="HostileWatch.InReach"/>).</summary>
    Clear,
}

/// <summary>What one frame of a bounded wait said (<see cref="LullWait.Step"/>).</summary>
internal enum LullStep
{
    /// <summary>No wait runs: go.</summary>
    Free,

    /// <summary>The wait that ran is over: it is quiet now.</summary>
    Came,

    /// <summary>The wait begins: hold.</summary>
    Began,

    /// <summary>The wait goes on: hold.</summary>
    Holds,

    /// <summary>The bound ends the wait now: go, though it is not quiet.</summary>
    Bound,
}

/// <summary>
/// The one wait for the lull (docs/autopilot-rules.md, "A lull means no hits"): what it reads and how long it waits at most. Whatever ends a ground fight, or waits to leave one, asks through it.
/// </summary>
/// <param name="read">What holds the wait.</param>
/// <param name="atMost">The seconds it holds at most.</param>
internal sealed class LullWait(LullRead read, double atMost = double.PositiveInfinity)
{
    private double _since = -1;
    private bool _spent; // the bound ended it: it holds no more

    /// <summary>Time left on a running wait at the current frame, including time between trigger checks.</summary>
    internal double? Remaining(double now, double limit) => _since < 0 || _spent ? null : Math.Max(0, limit - (now - _since));

    /// <summary>The seconds the wait had run at the last <see cref="Step"/>.</summary>
    public double Waited { get; private set; }

    /// <summary>True when nothing holds the wait now. With no watch nothing does.</summary>
    public bool Quiet(HostileWatch? watch, double now) => watch is null || (read == LullRead.NoHit ? watch.Lull(now).Quiet : !watch.InReach(now, out _));

    /// <summary>What holds the wait, for its line: the last hit heard, and before it, for <see cref="LullRead.Clear"/>, what is in reach.</summary>
    public string Holding(HostileWatch? watch, double now)
    {
        if (watch is null)
        {
            return "no watch on her";
        }

        var lastHit = HostileWatch.LastHit(watch.Lull(now), now);
        return read == LullRead.Clear && watch.InReach(now, out var what) ? what + "; " + lastHit : lastHit;
    }

    /// <summary>True when the bound has passed since <paramref name="since"/>; <paramref name="limit"/>, when given, stands in for the wait's own bound.</summary>
    public bool Past(double since, double now, double? limit = null) => now - since >= (limit ?? atMost);

    /// <summary>One frame of the bounded wait, which begins at the first frame something holds it.</summary>
    public LullStep Step(HostileWatch? watch, double now)
    {
        var ran = !_spent && _since >= 0;
        Waited = ran ? now - _since : 0;
        if (_spent || Quiet(watch, now))
        {
            _since = -1;
            return ran ? LullStep.Came : LullStep.Free;
        }

        if (!ran)
        {
            _since = now;
        }

        if (!Past(_since, now))
        {
            return ran ? LullStep.Holds : LullStep.Began;
        }

        _spent = true;
        return LullStep.Bound;
    }
}
