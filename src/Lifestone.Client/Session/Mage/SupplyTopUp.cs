using System.Globalization;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-session-top-up</c>, docs/session.md section 191): her measured use of the wares the visit's budget weighs, on one ground, summed over the visits that measured it (<see cref="PackRoomMemory.NoteUse"/>). The
/// checkpoint carries it to the next session (<c>AutopilotCheckpoint.SupplyUse</c>), so a new session's first audit can read how long her stock lasts (<see cref="SupplyTopUp"/>).
/// </summary>
/// <param name="Ground">The ground key it was measured on.</param>
/// <param name="Level">Her level at the last visit that added to it.</param>
/// <param name="Minutes">The minutes measured, summed.</param>
/// <param name="Use">The count of each ware used over <paramref name="Minutes"/>, by weenie class id.</param>
/// <param name="Visits">The visits whose measure it holds.</param>
public sealed record SupplyUse(string Ground, int Level, double Minutes, IReadOnlyDictionary<uint, int> Use, int Visits)
{
    /// <summary>The record of one measure.</summary>
    /// <param name="ground">The ground key.</param>
    /// <param name="level">Her level.</param>
    /// <param name="measure">The visit's measure.</param>
    public static SupplyUse Of(string ground, int level, PackUseMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        return new(ground, level, measure.Minutes, new Dictionary<uint, int>(measure.Use), 1);
    }

    /// <summary>This record with one more measure added (the minutes and every ware's use summed).</summary>
    /// <param name="level">Her level now.</param>
    /// <param name="measure">The visit's measure.</param>
    public SupplyUse Add(int level, PackUseMeasure measure)
    {
        ArgumentNullException.ThrowIfNull(measure);
        var use = new Dictionary<uint, int>(Use);
        foreach (var (wcid, used) in measure.Use)
        {
            use[wcid] = use.GetValueOrDefault(wcid) + used;
        }

        return new(Ground, level, Minutes + measure.Minutes, use, Visits + 1);
    }

    /// <summary>The count of <paramref name="wcid"/> used over <see cref="Minutes"/>, 0 when not measured.</summary>
    /// <param name="wcid">The ware.</param>
    public int UseOf(uint wcid) => Use.TryGetValue(wcid, out var used) ? used : 0;

    /// <summary>The record in words, for the log.</summary>
    public string Line() => string.Create(
        CultureInfo.InvariantCulture,
        $"on {Ground} over {Minutes:0.0} min ({Visits} visit(s), level {Level} at the last): used {(Use.Any(u => u.Value > 0) ? string.Join(", ", Use.Where(u => u.Value > 0).OrderBy(u => u.Key).Select(u => $"{u.Key} x{u.Value}")) : "nothing")}");
}

/// <summary>One stock line the session's first audit finds under its target (<see cref="SupplyTopUp.Read"/>).</summary>
/// <param name="Line">The stock line.</param>
/// <param name="Held">The count held.</param>
/// <param name="Target">The target: its need (its line and <see cref="PackBudgetRule.SupplyMinutes"/> of her measured use, at most its keep), or its keep with no measure.</param>
/// <param name="Why">How the target was read, in words.</param>
public sealed record TopUpLine(StockLine Line, int Held, int Target, string Why)
{
    /// <summary>The line as the audit prints it: <c>name held&lt;target (why)</c>.</summary>
    public string Text => string.Create(CultureInfo.InvariantCulture, $"{Line.Name} {Held}<{Target} ({Why})");

    /// <summary>What the line is carried for when it is a kit's or a drink's. The trip can buy the kind in another ware, so the check after it looks for this and not for the weenie.</summary>
    public RemedyKind? Remedy { get; init; }
}

/// <summary>What the session's first audit read of her supplies (<see cref="SupplyTopUp.Read"/>).</summary>
/// <param name="Applies">False when the rule does not read this audit (a later audit of the session, or a session that already has a visit).</param>
/// <param name="Source">What the targets were read from: the measure carried or made, or no measure (each line's keep).</param>
/// <param name="Short">The restockable lines under their target.</param>
public sealed record TopUpReading(bool Applies, string Source, IReadOnlyList<TopUpLine> Short);

/// <summary>
/// M6 sprint (<c>m6-session-top-up</c>, docs/session.md section 191; section 149's open item, run 7): the session's first audit tops up the supplies that would not last. A new session holds no measure of her use (the visit's
/// <see cref="PackRoomMemory"/> is the session's), so the counters read only the trip lines: run 7 (<c>cache/m6/sprint/run7/step3-levelup.log</c>, 2026-11-20 UTC) started at home with 665 of the Prismatic Taper's keep 850, over
/// its trip line 300 and its clear count 575 (<see cref="LogisticsCounters.ClearOf"/>; the trip's line of 18:28:33.383 reads <c>clear of its line at 575</c>); its audit at 17:51:59.885 read <c>every stock line at or over its stop and
/// trip lines</c>, and its taper trip came 36.6 minutes in. Run 6, the session before it on the same character and ground, had measured 1,700 tapers in 228.3 minutes over ten visits on the Quarters (<c>run6/one-window.log</c>, the
/// <c>pack budget: measured:</c> lines of 13:55:01 to 17:48:21 UTC).
/// <para><b>The rule</b> (<see cref="Read"/>), at the session's first audit only (no visit yet this session, and no earlier audit of it read the rule): for each stock line a home vendor sells that is not suspended and that the purse
/// pays (<see cref="LogisticsCounters.IsHeldBack"/> false), the target is its need by the visit's own formula (<see cref="PackBudgetRule.NeedOf"/>: its line plus one visit's use or <see cref="PackBudgetRule.SupplyMinutes"/> of her
/// measured use, whichever is more, at most its keep; the record's mean visit is the interval) with the use the checkpoint carried from an earlier session on this ground (<see cref="PackRoomMemory.UseRecord"/>), else its keep. A line under its target is short, and the audit's trip buys it (the session's
/// first visit buys to the profile's keeps: <see cref="PackBudgetVerdict.Unmeasured"/>).</para>
/// </summary>
public static class SupplyTopUp
{
    /// <summary>The rule's tag in the log.</summary>
    public const string Tag = "m6-session-top-up";

    /// <summary>The session's first audit's read of her supplies (see the class); it marks the session read (<see cref="PackRoomMemory.StartTopUpRead"/>).</summary>
    /// <param name="counters">The counters the audit's kit check just ran (<see cref="LogisticsCounters.Check"/>: the counts are theirs).</param>
    /// <param name="memory">The session's pack memory.</param>
    /// <param name="groundKey">The run's ground.</param>
    public static TopUpReading Read(LogisticsCounters counters, PackRoomMemory memory, string groundKey)
    {
        ArgumentNullException.ThrowIfNull(counters);
        ArgumentNullException.ThrowIfNull(memory);
        if (memory.StartTopUpRead || memory.Visits > 0)
        {
            return new(false, memory.Visits > 0 ? "the session has a visit of its own: its counters and the visit's budget read her supplies" : "the session's first audit read them already", []);
        }

        memory.StartTopUpRead = true;
        var record = memory.UseRecord;
        var use = record is { Minutes: > 0 } && string.Equals(record.Ground, groundKey, StringComparison.Ordinal) ? record : null;
        var source = use is not null
            ? $"her use carried from an earlier session's visits {use.Line()}: each line's target is its line and {PackBudgetRule.SupplyMinutes:0} min of that use, at most its keep"
            : record is not null
                ? $"her use was measured on {record.Ground}, not {groundKey}: no measure of this ground, so each line's keep is the target"
                : "no measure of her use is carried (a first session, a checkpoint written before the record, or no visit measured yet): each line's keep is the target";
        var shortLines = new List<TopUpLine>();
        for (var i = 0; i < counters.LineCount; i++)
        {
            if (counters.IsSuspended(i) || counters.IsCarried(i) || counters.IsHeldBack(i))
            {
                continue; // a drink the dance ditched, the account's formula with every focus held; a line no home vendor sells (the buy-trip's); a line the purse cannot pay (its trip is held back)
            }

            var line = counters.LineAt(i);
            var held = counters.HeldOf(i);
            var keep = TopUpKeep(counters, i, use);
            if (held >= keep)
            {
                continue;
            }

            var floor = Math.Max(line.TripUnder, line.StopUnder);
            if (use is not null && !counters.IsRemedy(i)) // the keep of a kit or drink line is by its use already
            {
                var used = use.UseOf(line.Wcid);
                var visits = Math.Max(1, use.Visits);
                var target = PackBudgetRule.NeedOf(floor, keep, (int)Math.Ceiling((double)used / visits), use.Minutes / visits); // one mean visit's stretch: the formula's interval is one visit's use, its horizon the same rate
                if (held < target)
                {
                    shortLines.Add(new TopUpLine(line, held, target, string.Create(CultureInfo.InvariantCulture, $"its line {floor} and {PackBudgetRule.SupplyMinutes:0} min of her use, {used} in {use.Minutes:0.0} min, at most its keep {keep}")));
                }
            }
            else
            {
                shortLines.Add(new TopUpLine(line, held, keep, "its keep: no measure of her use") { Remedy = counters.RemedyAt(i) });
            }
        }

        return new(true, source, shortLines);
    }

    /// <summary>
    /// The most the first audit tops line <paramref name="index"/> up to: its keep. M6 sprint (<c>m6-spare-burn</c>, docs/session.md section 194): a spare's keep in the counters stands one burn over its line (<see cref="LogisticsCounters.SpareKeep"/>),
    /// a margin the trips that happen buy so a single burn never calls a trip, and no need of its own: here the spare's keep is the profile's while no use of it is measured, and the spare keep that the carried use sizes when she burned
    /// it (its line plus 75 minutes of that use). A spare whose trip line the passes' needs raised (<c>ComponentNeeds</c>) is a need, and keeps the counters' keep.
    /// </summary>
    private static int TopUpKeep(LogisticsCounters counters, int index, SupplyUse? use)
    {
        var line = counters.LineAt(index);
        var profile = counters.ProfileLineAt(index);
        if (!counters.IsSpareAt(index) || line.TripUnder != profile.TripUnder)
        {
            return line.Keep;
        }

        var used = use?.UseOf(line.Wcid) ?? 0;
        return used > 0 && use is not null ? LogisticsCounters.SpareKeep(profile, used, use.Minutes) : profile.Keep;
    }
}
