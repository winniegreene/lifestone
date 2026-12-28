namespace Lifestone.Client.Session.Fighter;

/// <summary>
/// How long a fight has gone after each creature in vain: the seconds in which he was turned to one out of his reach and came no nearer to it, since the server last took up a swing at it. docs/hazzard.md, "How he fights".
/// </summary>
internal sealed class SwingPatience
{
    /// <summary>How much nearer than before the way to a creature must bring him not to be in vain, in metres. Lifestone's own.</summary>
    private const double NearerMetres = 1;

    private readonly Dictionary<uint, (double Vain, double Nearest)> _tries = [];
    private uint _target;
    private double _seenAt;

    /// <summary>
    /// The seconds he has gone after <paramref name="target"/> in vain, or 0 while it is in his reach. The time since the last look counts when that was at the same creature, out of his reach.
    /// </summary>
    /// <param name="target">The creature he is turned to.</param>
    /// <param name="way">How far off it stands when he has to walk to it, in metres, or NaN when it is in his reach.</param>
    /// <param name="now">The time in seconds, without the time in which he was held.</param>
    public double Look(uint target, double way, double now)
    {
        var (vain, nearest) = _tries.GetValueOrDefault(target, (0, double.PositiveInfinity));
        if (ComesNearer(ref nearest, way))
        {
            vain = 0;
        }
        else if (target == _target)
        {
            vain += now - _seenAt;
        }

        _tries[target] = (vain, nearest);
        var inReach = double.IsNaN(way);
        (_target, _seenAt) = (inReach ? 0 : target, now);
        return inReach ? 0 : vain;
    }

    /// <summary>He swings at <paramref name="target"/>, or leaves it: the next look at it begins a new try.</summary>
    /// <param name="target">The creature.</param>
    public void BeginAgain(uint target)
    {
        _tries.Remove(target);
        _target = 0;
    }

    /// <summary>True when a way brought him a metre nearer to a creature than <paramref name="nearest"/>, which then is <paramref name="metres"/>.</summary>
    /// <param name="nearest">The nearest it brought him before, in metres.</param>
    /// <param name="metres">How far off the creature stands, or NaN.</param>
    public static bool ComesNearer(ref double nearest, double metres)
    {
        if (!(metres < nearest - NearerMetres))
        {
            return false;
        }

        nearest = metres;
        return true;
    }
}
