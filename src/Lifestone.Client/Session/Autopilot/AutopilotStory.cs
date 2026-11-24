using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>
/// The run's story for the HUD (docs/session.md section 212): the moves worth a line, newest last, the oldest dropped past <see cref="Capacity"/>. A line equal to the newest one is not added again. Game thread only.
/// </summary>
public sealed class AutopilotStory
{
    /// <summary>The lines kept.</summary>
    public const int Capacity = 64;

    private readonly StoryEntry[] _ring = new StoryEntry[Capacity];
    private int _start;
    private int _count;

    /// <summary>Raised after a line is added.</summary>
    public event Action? Changed;

    /// <summary>The lines kept.</summary>
    public int Count => _count;

    /// <summary>True once a fight began in this story: the next fight is not the first.</summary>
    public bool HuntedBefore { get; set; }

    /// <summary>True when she left the ground (a trip, a way home, a death) since the last fight began.</summary>
    public bool LeftSinceHunt { get; set; }

    /// <summary>Lines added since the story began, the dropped ones included.</summary>
    public long Version { get; private set; }

    /// <summary>The line <paramref name="back"/> places before the newest (0 is the newest).</summary>
    /// <param name="back">How far back.</param>
    public StoryEntry Back(int back)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(back);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(back, _count);
        return _ring[(_start + _count - 1 - back) % Capacity];
    }

    /// <summary>Adds a line unless it repeats the newest.</summary>
    /// <param name="at">The session clock.</param>
    /// <param name="text">The line.</param>
    public void Add(double at, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (_count > 0 && string.Equals(Back(0).Text, text, StringComparison.Ordinal))
        {
            return;
        }

        if (_count == Capacity)
        {
            _ring[_start] = new StoryEntry(at, text);
            _start = (_start + 1) % Capacity;
        }
        else
        {
            _ring[(_start + _count) % Capacity] = new StoryEntry(at, text);
            _count++;
        }

        Version++;
        Changed?.Invoke();
    }
}
