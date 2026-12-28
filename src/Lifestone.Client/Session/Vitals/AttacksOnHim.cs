namespace Lifestone.Client.Session.Vitals;

/// <summary>How often he is attacked, hits and evades alike, over the last <see cref="RecentHits.RecentSeconds"/>: each takes a point of his stamina (<c>Player.TakeDamage</c> and <c>Player.OnEvade</c> @95ef426d).</summary>
public sealed class AttacksOnHim
{
    private readonly Queue<double> _at = new();
    private int _counted;

    /// <summary>The attacks a second.</summary>
    /// <param name="clock">The clock.</param>
    /// <param name="total">The attacks since the fight began; a smaller total than the last is a new fight's.</param>
    public double PerSecond(double clock, int total)
    {
        _counted = Math.Min(_counted, total);
        for (; _counted < total; _counted++)
        {
            _at.Enqueue(clock);
        }

        while (_at.TryPeek(out var oldest) && clock - oldest > RecentHits.RecentSeconds)
        {
            _at.Dequeue();
        }

        return _at.Count / RecentHits.RecentSeconds;
    }
}
