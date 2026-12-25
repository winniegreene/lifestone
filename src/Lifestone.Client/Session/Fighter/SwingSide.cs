using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Dat;

namespace Lifestone.Client.Session.Fighter;

/// <summary>How fast he takes a creature's health over a whole kill, as long as it holds nothing that a strike also reads; else the most his swings may take.</summary>
/// <param name="PerSecond">With stamina to spare.</param>
/// <param name="SpentPerSecond">With none, when ACE reads his power as 0 (<c>Player_Melee.PowerLevel</c>); 0 when it regains as much.</param>
/// <param name="StaminaPerSecond">What his swings take of his stamina, what comes back not counted.</param>
public readonly record struct SwingPace(double PerSecond, double SpentPerSecond, double StaminaPerSecond);

/// <summary>What his swing does to a kind of creature (<see cref="SwingChoice.At"/>), with the margin of his settings file, for a reader that asks each frame: a kind is worked out again after <see cref="Seconds"/>.</summary>
/// <param name="dats">The user's dats, for the animations.</param>
/// <param name="log">Where it says what is not known.</param>
public sealed class SwingSide(DatSet? dats, ILogSink log)
{
    /// <summary>The seconds one answer stands.</summary>
    private const double Seconds = 1;

    private readonly Dictionary<uint, (double At, SwingAnswer Answer)> _read = [];
    private readonly Dictionary<uint, (double At, SwingPace? Pace)> _pace = [];
    private SwingChoice? _choice;
    private bool _wandSaid;

    /// <summary>His swing at a creature of class <paramref name="wcid"/>, or at bare skin for 0.</summary>
    public SwingAnswer At(IGameSessionView session, uint wcid, double clock) =>
        _read.TryGetValue(wcid, out var read) && clock - read.At < Seconds && clock >= read.At ? read.Answer : Now(session, wcid, clock);

    /// <summary>The same, worked out at this moment.</summary>
    public SwingAnswer Now(IGameSessionView session, uint wcid, double clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (CombatModeGuard.Read(session.State) is { Caster: { } wand, Other: null })
        {
            if (!_wandSaid)
            {
                log.Info("swing", $"the {wand.Name} for his own buffs is in his hands: he takes his weapon before he swings");
            }

            _wandSaid = true;
            return new SwingAnswer(null, null, null, "his wand is in his hands", []);
        }

        _wandSaid = false;
        _choice ??= new SwingChoice(dats, log, session.State.Policy.Swings.Margin);
        var answer = _choice.At(session.State, session.SkillTable, wcid);
        _read[wcid] = (clock, answer);
        return answer;
    }

    /// <summary>His pace against a creature of class <paramref name="wcid"/>; null when no swing of his is known.</summary>
    public SwingPace? Pace(IGameSessionView session, uint wcid, double clock)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (_pace.TryGetValue(wcid, out var read) && clock - read.At < Seconds && clock >= read.At)
        {
            return read.Pace;
        }

        var pace = SwingSheetLive.Of(session.State, session.SkillTable).Sheet is { } him && SwingMotions.For(dats) is { } motions
            ? PaceOf(him, SwingTarget.Of(wcid, session.SkillTable, []), motions, session.State.Policy.Swings.Margin) // At says what is not known of it
            : null;
        _pace[wcid] = (clock, pace);
        return pace;
    }

    /// <summary>The same by the figures alone.</summary>
    public static SwingPace? PaceOf(SwingSheet him, SwingTarget it, SwingMotions motions, double margin)
    {
        ArgumentNullException.ThrowIfNull(it);
        var rested = SwingChoice.Of(him, it, motions, margin);
        if (rested.Choice is not { } swing)
        {
            return null;
        }

        var spent = SwingChoice.Options(him, it, motions, spent: true).MaxBy(o => o.DamagePerSecond);
        return !it.IsWhole ? new SwingPace(swing.DamagePerSecond, spent?.DamagePerSecond ?? 0, swing.Stamina / swing.Clock.Seconds)
            : rested.Kill is not { } kill ? null
            : new SwingPace(it.Health / kill.Seconds, spent is not null && SwingMath.Kill(him, it, spent, null, null) is { } tired ? it.Health / tired.Seconds : 0, kill.Stamina / kill.Seconds);
    }

    /// <summary>His stamina and what a second of a fight gives back of it; null when it is not known.</summary>
    public static (int Now, int Most, double BackPerSecond)? StaminaOf(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return SwingSheetLive.Of(session.State, session.SkillTable).Stamina is { } his ? (his.Now, his.Most, -SwingMath.Drain(0, new SwingClock([], 1), his)) : null;
    }
}
