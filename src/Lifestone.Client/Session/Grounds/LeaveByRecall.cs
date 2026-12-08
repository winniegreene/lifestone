namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// A generated ground she leaves only by Lifestone Recall: a pressure plate's wall alone stops the walk proof's walk from the hold spot back to the arrival (<c>--leave-by-recall=off|on</c>, off by default;
/// docs/session.md section 217.4, "Leaving by recall"). Every way out of a hunting ground is the recall while she can cast it, so the plate is never walked.
/// </summary>
public static class LeaveByRecall
{
    /// <summary>The option.</summary>
    public const string Option = "--leave-by-recall";

    /// <summary>The value that admits such a ground.</summary>
    public const string OnValue = "on";

    /// <summary>The proof's field naming a ground she leaves only by recall (<see cref="GeneratedGrounds.ProofJson"/>).</summary>
    public const string ProofField = "leave_by_recall";

    /// <summary>The refusal of such a ground by a run without the option.</summary>
    public const string Refusal = "TODO(auto-ground-leave-by-recall)";

    /// <summary>True when <paramref name="commandLine"/> turns the option on (<c>--leave-by-recall=on</c>); the last one given wins.</summary>
    /// <param name="commandLine">A process's command line.</param>
    public static bool On(IEnumerable<string> commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        var on = false;
        foreach (var a in commandLine)
        {
            if (a.StartsWith(Option + "=", StringComparison.Ordinal))
            {
                on = string.Equals(a[(Option.Length + 1)..], OnValue, StringComparison.Ordinal);
            }
        }

        return on;
    }
}
