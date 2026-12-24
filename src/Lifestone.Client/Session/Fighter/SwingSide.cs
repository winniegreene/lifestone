using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Session.Fighter;

/// <summary>What his swing does to a kind of creature (<see cref="SwingChoice.At"/>), with the margin of his settings file, for a reader that asks each frame: a kind is worked out again after <see cref="Seconds"/>.</summary>
/// <param name="dats">The user's dats, for the animations.</param>
/// <param name="log">Where it says what is not known.</param>
public sealed class SwingSide(DatSet? dats, ILogSink log)
{
    /// <summary>The seconds one answer stands.</summary>
    private const double Seconds = 1;

    private readonly Dictionary<uint, (double At, SwingAnswer Answer)> _read = [];
    private SwingChoice? _choice;

    /// <summary>His swing at a creature of class <paramref name="wcid"/>, or at bare skin for 0.</summary>
    public SwingAnswer At(IGameSessionView session, uint wcid, double clock) =>
        _read.TryGetValue(wcid, out var read) && clock - read.At < Seconds && clock >= read.At ? read.Answer : Now(session, wcid, clock);

    /// <summary>The same, worked out at this moment.</summary>
    public SwingAnswer Now(IGameSessionView session, uint wcid, double clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        _choice ??= new SwingChoice(dats, log, session.State.Policy.Swings.Margin);
        var answer = _choice.At(session.State, session.SkillTable, wcid);
        _read[wcid] = (clock, answer);
        return answer;
    }
}
