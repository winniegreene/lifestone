using System.Globalization;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Session.Housing;

/// <summary>What ends a villa order: its one next step, or every step until the account owns a house.</summary>
public enum VillaUntil
{
    /// <summary>The villa schedule's next step, once.</summary>
    Step,

    /// <summary>Each step in turn, one take each, until the account owns a house.</summary>
    Owned,

    /// <summary>The walk-only test: the purchase's walk to the guardian, never the purchase; refused <see cref="VillaOrderRule.WalkOnlyOff"/> unless <c>--villa-walk-only=on</c>.</summary>
    Walk,
}

/// <summary>What a villa order's check answers now.</summary>
public enum VillaOrderAnswer
{
    /// <summary>The schedule's next step runs for the order.</summary>
    Run,

    /// <summary>Nothing runs now; the order stays queued and is read again at the next change.</summary>
    Hold,

    /// <summary>A fact the order cannot run against: it ends refused.</summary>
    Refuse,

    /// <summary>What it asks is already true: it ends done.</summary>
    Done,
}

/// <summary>A villa order's check: the answer, its report token, the same in words, and the step it names (<see cref="VillaStep.None"/> for none).</summary>
/// <param name="Answer">What the check answers.</param>
/// <param name="Token">The token: a refusal's name, a hold's token after <see cref="VillaOrderRule.PacePrefix"/>, or a done outcome.</param>
/// <param name="Detail">The answer in words, with the schedule's pace and each weighed step for a hold.</param>
/// <param name="Step">The step it runs or ran.</param>
public sealed record VillaOrderVerdict(VillaOrderAnswer Answer, string Token, string Detail, VillaStep Step);

/// <summary>
/// The villa order's rule, pure: it reads the schedule's call (<see cref="VillaSchedule.Decide"/>) and the order's ask, never the state. A model's order never runs the purchase; a person's does (docs/instructions.md section 16).
/// </summary>
public static class VillaOrderRule
{
    /// <summary>The refusal when the villa switch is off (<c>--autopilot-villa=off</c>).</summary>
    public const string Off = "villa-off";

    /// <summary>The refusal of <c>/villa walk</c> while <c>--villa-walk-only</c> is off (its default).</summary>
    public const string WalkOnlyOff = "walk-only-off";

    /// <summary>The refusal under another job or task than the level up job's own loop: the hunt's token.</summary>
    public const string NotLevelUp = "not-level-up";

    /// <summary>The refusal of a model's order whose next step is the purchase: the kind's purchase half is not built for models.</summary>
    public const string PurchaseToken = "not-built";

    /// <summary>The TODO the purchase refusal names and logs.</summary>
    public const string PurchaseTodo = "m7-villa-purchase-decision";

    /// <summary>The purchase refusal in words.</summary>
    public const string PurchaseDetail = "TODO(" + PurchaseTodo + "): the villa schedule's next step is the purchase; buying the villa stays the owner's (docs/autopilot-rules.md, the section on buying the villa), so no model order runs it; her own climb buys it at a town trip, or a person's own /villa does; nothing was done";

    /// <summary>The hold's prefix: <c>held:villa-pace:&lt;token&gt;</c>.</summary>
    public const string PacePrefix = "villa-pace:";

    /// <summary>The hold while a villa station or stone fetch is in flight.</summary>
    public const string StepRunning = "step-running";

    /// <summary>The hold when the take found the step would not start (a stop due, a quest trip, the run taken by another).</summary>
    public const string NotStarted = "not-started";

    /// <summary>The done outcome's prefix: <c>done:villa:&lt;step&gt;</c>.</summary>
    public const string DonePrefix = "villa:";

    /// <summary>The order's end from a chat line's words: none or <c>step</c> is <see cref="VillaUntil.Step"/>, <c>owned</c> is <see cref="VillaUntil.Owned"/>, <c>walk</c> is <see cref="VillaUntil.Walk"/>; anything else is null.</summary>
    /// <param name="args">The words after the command.</param>
    public static VillaUntil? UntilOf(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        return args.Count switch
        {
            0 => VillaUntil.Step,
            1 when string.Equals(args[0], "step", StringComparison.OrdinalIgnoreCase) => VillaUntil.Step,
            1 when string.Equals(args[0], "owned", StringComparison.OrdinalIgnoreCase) => VillaUntil.Owned,
            1 when string.Equals(args[0], "walk", StringComparison.OrdinalIgnoreCase) => VillaUntil.Walk,
            _ => null,
        };
    }

    /// <summary>The schedule's token while the house status is unread (<see cref="VillaSchedule.Decide"/>).</summary>
    public const string StatusUnread = "status-unread";

    /// <summary>The schedule's token when no step is due (<see cref="VillaSchedule.Decide"/>).</summary>
    public const string NothingDue = "nothing-due";

    /// <summary>The hold's full name for <paramref name="token"/> (<c>villa-pace:&lt;token&gt;</c>), with no new string for the known tokens: the runner reads it every frame for every held entry.</summary>
    /// <param name="token">The hold's token.</param>
    public static string HoldName(string token) => token switch
    {
        StatusUnread => PacePrefix + StatusUnread,
        NothingDue => PacePrefix + NothingDue,
        StepRunning => PacePrefix + StepRunning,
        NotStarted => PacePrefix + NotStarted,
        _ => PacePrefix + token,
    };

    /// <summary>
    /// The order's answer over the schedule's call, in this order: <see cref="VillaUntil.Owned"/> with a house owned is done <c>already</c>; <see cref="VillaUntil.Step"/> with a villa step that ended well after the ask's
    /// <see cref="VillaAsk.Since"/> is done by that step (her own schedule or another villa order may have run it); a step in flight holds <see cref="StepRunning"/>; the house status unread holds; the purchase as the next step is refused
    /// <see cref="PurchaseToken"/> for a model and runs for a person; any other step runs; else it holds by the schedule's token, its detail naming the pace and every weighed step.
    /// </summary>
    /// <param name="call">The schedule's call, read now.</param>
    /// <param name="ask">The order's ask.</param>
    /// <param name="owned">True when the account owns a house.</param>
    /// <param name="lastStep">The last villa step that ended well this run and when (session clock), or null.</param>
    /// <param name="stepRunning">True while a villa station or stone fetch is in flight.</param>
    public static VillaOrderVerdict Judge(VillaCall call, VillaAsk ask, bool owned, (string Step, DateTimeOffset Utc)? lastStep, bool stepRunning)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(ask);
        if (ask.Until == VillaUntil.Owned && owned)
        {
            return new(VillaOrderAnswer.Done, Autopilot.Commands.CommandRunner.AlreadyName, "the account owns a house", VillaStep.None);
        }

        if (ask.Until == VillaUntil.Step && lastStep is { } last && ask.Since is { } since && last.Utc > since) // strictly after: a step that ended in the frame the item was accepted in ended before it
        {
            return new(VillaOrderAnswer.Done, DonePrefix + last.Step, string.Create(CultureInfo.InvariantCulture, $"a villa step ended well since this order was accepted: {last.Step}, at {last.Utc.UtcDateTime:u} (the order was accepted at {since.UtcDateTime:u})"), StepOf(last.Step));
        }

        if (stepRunning)
        {
            return new(VillaOrderAnswer.Hold, StepRunning, "a villa step runs now (a station or a stone fetch): the order is read again when it ends", VillaStep.None);
        }

        if (call.Token == StatusUnread)
        {
            return new(VillaOrderAnswer.Hold, StatusUnread, call.Why + "; read again at every change", VillaStep.None);
        }

        if (call.Runs && call.Step == VillaStep.Purchase && !ask.ByPerson)
        {
            return new(VillaOrderAnswer.Refuse, PurchaseToken, PurchaseDetail, VillaStep.Purchase);
        }

        if (call.Runs)
        {
            return new(VillaOrderAnswer.Run, VillaSchedule.Name(call.Step), $"the villa schedule's next step is {VillaSchedule.Name(call.Step)} ({call.Token}): {call.Why}", call.Step);
        }

        return new(VillaOrderAnswer.Hold, call.Token, $"no villa step is due now: the writ pace {call.Pace.Token}: {call.Pace.Why}; {Weighed(call.Lines)}; read again at every change and at the trip's end", VillaStep.None);
    }

    /// <summary>The step a name stands for (<see cref="VillaSchedule.Name"/>), or <see cref="VillaStep.None"/>.</summary>
    private static VillaStep StepOf(string name) => Enum.GetValues<VillaStep>().FirstOrDefault(s => s != VillaStep.None && VillaSchedule.Name(s) == name);

    /// <summary>The schedule's weighed lines (<c>villa: weigh &lt;step&gt;: &lt;token&gt;: &lt;why&gt;</c>) in words, <c>&lt;step&gt;: &lt;token&gt; (&lt;why&gt;)</c> each.</summary>
    private static string Weighed(IReadOnlyList<string> lines)
    {
        const string Head = "villa: weigh ";
        var each = new List<string>(lines.Count);
        foreach (var line in lines)
        {
            var text = line.StartsWith(Head, StringComparison.Ordinal) ? line[Head.Length..] : line;
            var name = text.IndexOf(": ", StringComparison.Ordinal);
            var token = name < 0 ? -1 : text.IndexOf(": ", name + 2, StringComparison.Ordinal);
            each.Add(token < 0 ? text : $"{text[..token]} ({text[(token + 2)..]})");
        }

        return each.Count == 0 ? "no step was weighed" : string.Join("; ", each);
    }
}
