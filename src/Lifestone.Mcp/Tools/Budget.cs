using System.Globalization;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The act tools' budgets (docs/instructions.md section 7, Budgets; the owner's decision 6 in section 14): at most <see cref="InstructsPerWindow"/> instruct
/// orders and <see cref="ItemsPerWindow"/> items in any <see cref="InstructWindow"/>, and at most <see cref="EditsPerWindow"/> edits (queue_edit and policy
/// orders, and an exit) in any <see cref="EditWindow"/>. Sliding windows over the injected clock, kept in this server process: a server starts with its client, so a
/// budget is the client's, and a client that starts its server again starts with a full one (the game counts none). The tools' descriptions and the help
/// say so (M7 slice S3 review, mcp#2: the lead kept the rule and asked for the words). Only an order that reaches the inbox spends: a refusal before the
/// write spends nothing, and a failed write gives its spend
/// back. Tools run at once, so every read and spend is under one lock. An over-budget call answers the token <c>budget</c>, naming which.
/// TODO(m7-mcp-budgets): named options of the server once the budgets are options (section 9); these are decision 6's values until then.
/// </summary>
public sealed class Budget
{
    /// <summary>Instruct orders in a window (decision 6).</summary>
    public const int InstructsPerWindow = 6;

    /// <summary>Instruction items in a window, all instruct orders together (decision 6).</summary>
    public const int ItemsPerWindow = 40;

    /// <summary>Edits in a window: queue_edit and policy orders together, and the owner's exit with them (decision 6).</summary>
    public const int EditsPerWindow = 20;

    /// <summary>The instruct and item window (decision 6: an hour).</summary>
    public static readonly TimeSpan InstructWindow = TimeSpan.FromHours(1);

    /// <summary>The edit window (decision 6: ten minutes).</summary>
    public static readonly TimeSpan EditWindow = TimeSpan.FromMinutes(10);

    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly List<Spend> _instructs = [];
    private readonly List<Spend> _edits = [];
    private long _next;

    /// <summary>Creates the budgets.</summary>
    /// <param name="clock">The clock the windows slide on.</param>
    public Budget(TimeProvider clock) => _clock = clock ?? throw new ArgumentNullException(nameof(clock));

    /// <summary>Spends one instruct order of <paramref name="items"/> items, or answers why not.</summary>
    /// <param name="items">The order's items.</param>
    /// <param name="ticket">The spend, for <see cref="Release"/>; 0 when refused.</param>
    /// <returns>Null when spent, else the <c>budget</c> refusal.</returns>
    public string? TakeInstruct(int items, out long ticket)
    {
        ticket = 0;
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            Prune(_instructs, now - InstructWindow);
            if (_instructs.Count >= InstructsPerWindow)
            {
                return string.Create(CultureInfo.InvariantCulture, $"budget: instructs: at most {InstructsPerWindow} instruct orders in {Words(InstructWindow)} (the owner's decision 6); the next is free at {Free(_instructs[0], InstructWindow)}");
            }

            var used = _instructs.Sum(s => s.Items);
            if (used + items > ItemsPerWindow)
            {
                return string.Create(CultureInfo.InvariantCulture, $"budget: items: at most {ItemsPerWindow} items in {Words(InstructWindow)} (the owner's decision 6); {used} spent and this order has {items}");
            }

            ticket = ++_next;
            _instructs.Add(new Spend(ticket, now, items));
            return null;
        }
    }

    /// <summary>Spends one edit (a queue_edit, a policy or an exit order), or answers why not.</summary>
    /// <param name="ticket">The spend, for <see cref="Release"/>; 0 when refused.</param>
    /// <returns>Null when spent, else the <c>budget</c> refusal.</returns>
    public string? TakeEdit(out long ticket)
    {
        ticket = 0;
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            Prune(_edits, now - EditWindow);
            if (_edits.Count >= EditsPerWindow)
            {
                return string.Create(CultureInfo.InvariantCulture, $"budget: edits: at most {EditsPerWindow} queue edits, policy orders and exits in {Words(EditWindow)} (the owner's decision 6); the next is free at {Free(_edits[0], EditWindow)}");
            }

            ticket = ++_next;
            _edits.Add(new Spend(ticket, now, 0));
            return null;
        }
    }

    /// <summary>Gives a spend back: its order never reached the inbox.</summary>
    /// <param name="ticket">The spend.</param>
    public void Release(long ticket)
    {
        lock (_gate)
        {
            _instructs.RemoveAll(s => s.Ticket == ticket);
            _edits.RemoveAll(s => s.Ticket == ticket);
        }
    }

    private static void Prune(List<Spend> spends, DateTimeOffset before) => spends.RemoveAll(s => s.At <= before);

    private static string Free(Spend oldest, TimeSpan window) => (oldest.At + window).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    private static string Words(TimeSpan window) => window.TotalHours >= 1 && window.TotalHours == Math.Floor(window.TotalHours)
        ? string.Create(CultureInfo.InvariantCulture, $"{window.TotalHours:0} h")
        : string.Create(CultureInfo.InvariantCulture, $"{window.TotalMinutes:0} min");

    private readonly record struct Spend(long Ticket, DateTimeOffset At, int Items);
}
