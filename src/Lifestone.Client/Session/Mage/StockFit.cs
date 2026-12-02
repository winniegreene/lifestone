using System.Globalization;

namespace Lifestone.Client.Session.Mage;

/// <summary>One supply line the fit sizes (<see cref="StockFitRule.Plan"/>).</summary>
/// <param name="Wcid">The ware's weenie class id.</param>
/// <param name="Name">The ware's name.</param>
/// <param name="Held">The count held.</param>
/// <param name="Keep">The line's keep.</param>
/// <param name="Floor">The line: the higher of its trip and stop lines.</param>
/// <param name="Unit">The burden of one; 0 when it is not known, and the line is then not sized: it stands at its keep.</param>
/// <param name="Trims">
/// True when what she holds over the line's target is taken away after the fit (Dora's build trims it, <c>DoraStepKind.Trim</c>): the count held is then no floor, and the fit plans what she will hold after the trim. False (the run's
/// start, which only tops up): nothing is taken away, so the count held is the floor.
/// </param>
public readonly record struct StockFitLine(uint Wcid, string Name, int Held, int Keep, int Floor, int Unit, bool Trims = false)
{
    /// <summary>The most the fit gives it: its keep, or the count held when that is more and nothing is taken away.</summary>
    public int Top => Trims ? Keep : Math.Max(Held, Keep);

    /// <summary>The least the fit gives it: one over its line, so her first use calls no top-up, never over its keep, and never under the count held when nothing is taken away.</summary>
    public int Least => Trims ? Math.Min(Keep, Floor + 1) : Math.Max(Held, Math.Min(Keep, Floor + 1));
}

/// <summary>How the supplies fit under the burden line.</summary>
public enum StockFitVerdict
{
    /// <summary>Every line at its keep is under the line.</summary>
    Within,

    /// <summary>Some lines are cut under their keep, each still clear of its trip line.</summary>
    Cut,

    /// <summary>Even with each line just clear of its trip line the supplies are over the line.</summary>
    Over,
}

/// <summary>What the fit leaves each supply line at (<see cref="StockFitRule.Plan"/>).</summary>
/// <param name="Verdict">How it fits.</param>
/// <param name="Capacity">The capacity it was read at.</param>
/// <param name="LinePercent">The burden line, in percent of the capacity.</param>
/// <param name="Line">The burden line.</param>
/// <param name="Fixed">Everything she holds that is not a sized line.</param>
/// <param name="AtKeep">The sized lines at their tops.</param>
/// <param name="AtLeast">The sized lines at their least.</param>
/// <param name="Lines">The lines, in the order given.</param>
/// <param name="Targets">Each line's count, in the same order.</param>
public sealed record StockFit(StockFitVerdict Verdict, int Capacity, int LinePercent, long Line, long Fixed, long AtKeep, long AtLeast, IReadOnlyList<StockFitLine> Lines, IReadOnlyList<int> Targets)
{
    /// <summary>Her burden with every line at its target.</summary>
    public long Planned => Fixed + Lines.Select((l, i) => (long)Targets[i] * l.Unit).Sum();

    /// <summary>The target of <paramref name="wcid"/>, or null when no line of the fit is it.</summary>
    /// <param name="wcid">The ware.</param>
    public int? TargetOf(uint wcid)
    {
        for (var i = 0; i < Lines.Count; i++)
        {
            if (Lines[i].Wcid == wcid)
            {
                return Targets[i];
            }
        }

        return null;
    }

    /// <summary>The fit in one line, for the log.</summary>
    public string Summary() => string.Create(
        CultureInfo.InvariantCulture,
        $"supply fit ({Verdict}): capacity {Capacity}, the burden line {LinePercent}% = {Line}, held outside the supplies {Fixed}; the supplies weigh {AtKeep} at their keeps, {AtLeast} just clear of their trip lines; planned {Planned}");

    /// <summary>Each line cut under its keep, for the log: <c>name keep -&gt; target (held h, its line f, burden u each)</c>.</summary>
    public IEnumerable<string> CutLines()
    {
        for (var i = 0; i < Lines.Count; i++)
        {
            var l = Lines[i];
            if (Targets[i] < l.Keep)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"{l.Name} ({l.Wcid}) {l.Keep} -> {Targets[i]} (held {l.Held}, its line {l.Floor}, burden {l.Unit} each)");
            }
        }
    }
}

/// <summary>
/// The supplies a character granted in place starts with (<c>restock = grant</c>; docs/session.md sections 219 and 220): each line at its keep where her burden line allows it, else cut, each cut line still clear of its trip
/// line where that fits. Dora's build sizes her stock by it and the run's start under <c>grant</c> tops up to it, so the two agree. Pure.
/// <para>Live 2026-12-02 19:08:35 UTC: a build that stocked every line at its keep on tusker-temple-fort-tethana started her at "burden 93% over the line 90%", and the start audit sent her to town.</para>
/// </summary>
public static class StockFitRule
{
    /// <summary>
    /// The share of her capacity where the game first slows her: ACE's <c>EncumbranceSystem.GetBurdenMod</c> (<c>Physics/Common/EncumbranceSystem.cs</c>:32) is 1.0 under a burden of 1.0 and falls above it. Under
    /// <c>restock = grant</c> the run's start says a burden over the counters' line and calls no trip, so a granted start is fitted to this line, not the counters' sale line.
    /// </summary>
    public const int GameSlowsPercent = 100;

    /// <summary>
    /// The fit: every line at its top when that is under the line; else each line from its least toward its top by one share of the room, then what room is left given to the lines in order, one at a time, while one more fits.
    /// The result is a fixed point: a fit of the state it leaves gives the same targets, with or without <see cref="StockFitLine.Trims"/> (the trim leaves each such line at its target, which a fit that keeps the count held
    /// as its floor then reads as its least). Lines of unknown burden stand at their top and weigh in <see cref="StockFit.Fixed"/> as held.
    /// </summary>
    /// <param name="capacity">Her capacity.</param>
    /// <param name="linePercent">The burden line, in percent of <paramref name="capacity"/>; 0 reads as the whole capacity.</param>
    /// <param name="burden">Her burden now.</param>
    /// <param name="lines">The supply lines.</param>
    public static StockFit Plan(int capacity, int linePercent, long burden, IReadOnlyList<StockFitLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var percent = linePercent <= 0 ? 100 : linePercent;
        var line = (long)Math.Max(0, capacity) * percent / 100;
        var held = lines.Sum(l => (long)l.Held * l.Unit);
        var fixedBurden = Math.Max(0, burden - held);
        var room = line - fixedBurden;
        var atTop = lines.Sum(l => (long)l.Top * l.Unit);
        var atLeast = lines.Sum(l => (long)(l.Unit > 0 ? l.Least : l.Top) * l.Unit);
        var targets = lines.Select(l => l.Top).ToArray();
        if (atTop <= room)
        {
            return new StockFit(StockFitVerdict.Within, capacity, percent, line, fixedBurden, atTop, atLeast, lines, targets);
        }

        for (var i = 0; i < lines.Count; i++)
        {
            targets[i] = lines[i].Unit > 0 ? lines[i].Least : lines[i].Top;
        }

        if (atLeast > room)
        {
            return new StockFit(StockFitVerdict.Over, capacity, percent, line, fixedBurden, atTop, atLeast, lines, targets);
        }

        var scale = (double)(room - atLeast) / (atTop - atLeast);
        var left = room;
        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (l.Unit > 0)
            {
                targets[i] = l.Least + (int)Math.Floor((l.Top - l.Least) * scale);
            }

            left -= (long)targets[i] * l.Unit;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            if (l.Unit > 0 && targets[i] < l.Top && left >= l.Unit)
            {
                var more = (int)Math.Min(l.Top - targets[i], left / l.Unit);
                targets[i] += more;
                left -= (long)more * l.Unit;
            }
        }

        return new StockFit(StockFitVerdict.Cut, capacity, percent, line, fixedBurden, atTop, atLeast, lines, targets);
    }
}
