namespace Lifestone.Client.Session.Grounds;

/// <summary>
/// A generated ground she leaves only by Lifestone Recall: a pressure plate's wall alone stops the walk proof's walk from the hold spot back to the arrival (<c>--leave-by-recall=off|on</c>, off by default;
/// docs/session.md section 217.4, "Leaving by recall"). Every way out of a hunting ground is the recall while she can cast it, so the plate is never walked. A run without the option refuses such a ground by name
/// (<see cref="GroundSwitches.Refusal"/>).
/// </summary>
public static class LeaveByRecall
{
    /// <summary>The option.</summary>
    public const string Option = SessionOptions.LeaveByRecallOption;

    /// <summary>The value that admits such a ground.</summary>
    public const string OnValue = "on";

    /// <summary>The proof's field naming a ground she leaves only by recall (<see cref="GeneratedGrounds.ProofJson"/>).</summary>
    public const string ProofField = "leave_by_recall";

    /// <summary>The refusal of such a ground by a run without the option.</summary>
    public const string Refusal = "TODO(auto-ground-leave-by-recall)";
}
