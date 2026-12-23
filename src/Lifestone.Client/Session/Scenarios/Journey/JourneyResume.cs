using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What a station answers about a first journey that was cut short.</summary>
public enum ResumeWord
{
    /// <summary>It runs from where the character stands.</summary>
    ToDo,

    /// <summary>Its part is behind the character: it is passed over.</summary>
    Done,

    /// <summary>It can neither run from this state nor be passed over.</summary>
    Refused,
}

/// <summary>A station's answer with what the state shows.</summary>
/// <param name="Word">The answer.</param>
/// <param name="Why">What the state shows, for the log or the refusal.</param>
public readonly record struct ResumeAnswer(ResumeWord Word, string Why);

/// <summary>Where a character stands and what it holds.</summary>
/// <param name="At">Its position, or null when it is not known.</param>
/// <param name="Held">The weenie classes in its packs and among its worn items.</param>
public sealed record ResumeState(CellFrame? At, IReadOnlySet<uint> Held)
{
    /// <summary>The character in the world now. The caller waits first for the objects its lists name.</summary>
    /// <param name="state">The session's state.</param>
    public static ResumeState Of(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var inventory = state.Self.Inventory;
        var held = new HashSet<uint>();
        foreach (var guid in inventory.Carried.Select(e => e.Guid).Concat(inventory.Equipped.Select(e => e.Guid)))
        {
            if (state.Objects.TryGet(guid, out var o))
            {
                held.Add(o.Weenie.WeenieClassId);
            }
        }

        return new ResumeState(state.Self.Position, held);
    }
}

/// <summary>A station that a first journey can go on with after a run was cut short (docs/hazzard.md, "Starting him").</summary>
public interface IResumableStation
{
    /// <summary>What is left of the station, read from the state alone: nothing is sent.</summary>
    /// <param name="state">Where the character stands and what it holds.</param>
    ResumeAnswer Resume(ResumeState state);
}

/// <summary>
/// What is left of a first journey that was cut short: the plan's stations are asked in their order. A station behind the character is passed over, the first one to do runs from where it stands, and those after it run whole. A station that
/// can do neither refuses the resume.
/// </summary>
/// <param name="Left">The plan with the stations left, or null when the resume is refused.</param>
/// <param name="Lines">What each station answered, in order, for the log.</param>
/// <param name="Refusal">Why it is refused, or null.</param>
public sealed record JourneyResume(JourneyPlan? Left, IReadOnlyList<string> Lines, string? Refusal)
{
    /// <summary>Asks the stations of <paramref name="plan"/>.</summary>
    /// <param name="plan">The first journey.</param>
    /// <param name="state">Where the character stands and what it holds.</param>
    public static JourneyResume Of(JourneyPlan plan, ResumeState state)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(state);
        var stations = JourneyStations.Create(plan, [], null);
        var lines = new List<string>();
        for (var i = 0; i < plan.Stations.Count; i++)
        {
            var spec = plan.Stations[i];
            var answer = stations.Create(spec) is IResumableStation station
                ? station.Resume(state)
                : new ResumeAnswer(ResumeWord.Refused, $"TODO(resume-station): a station of the kind '{spec.Kind}' has no way to go on from the middle");
            switch (answer.Word)
            {
                case ResumeWord.Refused:
                    return new JourneyResume(null, lines, $"-Resume: the first journey's part '{spec.Name}' cannot be gone on with: {answer.Why}. -SkipCreate goes on with the level up job as {plan.Character} is, and -Recreate deletes {plan.Character} and makes a new one");
                case ResumeWord.Done:
                    lines.Add($"resume: '{spec.Name}' is done and passed over: {answer.Why}");
                    break;
                default:
                    lines.Add($"resume: '{spec.Name}' is to do from here: {answer.Why}");
                    return new JourneyResume(plan with { Stations = [spec with { Resumed = true }, .. plan.Stations.Skip(i + 1)] }, lines, null);
            }
        }

        return new JourneyResume(plan with { Stations = [] }, lines, null);
    }
}
