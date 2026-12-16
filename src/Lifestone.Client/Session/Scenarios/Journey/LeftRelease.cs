using System.Globalization;
using Lifestone.Client.Session.Autopilot;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// The one release rule for an attacker a fight-back left alone: one left for standing beyond her reach is fought again when it attacks her again from within that reach, or from where she cannot read it. One left for good
/// (given up) is never released. What counts as "attacked again" is each fight's own read (<see cref="Release{T}"/>'s <c>read</c>): the walk counts attacks heard from the name, the quest step compares the time of the last one.
/// Both read by name, so one notice releases every left creature of that name.
/// <para>Under <c>shared_fight_answers</c> (docs/autopilot-rules.md, "The fights answer alike"; F-0164) a notice releases only the left creature of that name she can tell attacked: one in reach and facing her
/// (<see cref="HostileReach.Names"/>); every one of that name only when she can tell none, or all alike. "Attacked again" is one rule for both fights: an attack heard after she left it, by the time of the last attack
/// (<see cref="AttackedAgain"/>).</para>
/// </summary>
internal static class LeftRelease
{
    /// <summary>Whether a left creature is released, from the three facts the rule reads.</summary>
    /// <param name="forRange">True when it was left for standing beyond her reach.</param>
    /// <param name="attackedAgain">True when its name was heard attacking her again since it was left.</param>
    /// <param name="planarMetres">Its planar distance from her, NaN when not read.</param>
    /// <param name="reach">The reach it was left with.</param>
    internal static bool IsDue(bool forRange, bool attackedAgain, double planarMetres, double reach) =>
        forRange && attackedAgain && (double.IsNaN(planarMetres) || planarMetres <= reach);

    /// <summary>
    /// Whether a left creature attacked again, by the mode: off reads the fight's own way (<paramref name="byCount"/> for the walk, <paramref name="byTime"/> for the quest step); on and report-only differ in what acts: on reads the time of
    /// the last attack, the quest step's way, for both fights.
    /// </summary>
    /// <param name="mode">The setting.</param>
    /// <param name="byCount">The walk's own read: more attacks heard from its name than when it was left.</param>
    /// <param name="byTime">The quest step's read: an attack heard from its name after it was left.</param>
    /// <param name="today">True when the fight's own read is the count (the walk), false when it is the time (the quest step).</param>
    /// <param name="differs">True when the two reads disagree: where report says it.</param>
    internal static bool AttackedAgain(SharedFightAnswersMode mode, bool byCount, bool byTime, bool today, out bool differs)
    {
        differs = byCount != byTime;
        return mode == SharedFightAnswersMode.On || !today ? byTime : byCount;
    }

    /// <summary>Takes every due creature out of <paramref name="left"/> and tells <paramref name="released"/> of each, after its removal.</summary>
    /// <typeparam name="T">The fight's record of a left creature.</typeparam>
    /// <param name="left">The creatures left, by guid.</param>
    /// <param name="scratch">A list the owner may clear and fill.</param>
    /// <param name="read">The record's range flag, its reach and the fight's own "attacked again" read.</param>
    /// <param name="planarMetres">The planar metres from her to a guid, NaN when not read.</param>
    /// <param name="released">Told the guid and its record.</param>
    /// <param name="rule">The shared rule's reads, or null: every due creature is released, as today.</param>
    internal static void Release<T>(Dictionary<uint, T> left, List<uint> scratch, Func<T, (bool ForRange, bool AttackedAgain, double Reach)> read, Func<uint, double> planarMetres, Action<uint, T> released, SharedRelease<T>? rule = null)
    {
        if (left.Count == 0)
        {
            return;
        }

        scratch.Clear();
        foreach (var (guid, record) in left)
        {
            var (forRange, attackedAgain, reach) = read(record);
            if (IsDue(forRange, attackedAgain, planarMetres(guid), reach))
            {
                scratch.Add(guid);
            }
        }

        if (rule is not null && rule.Mode != SharedFightAnswersMode.Off && scratch.Count > 1)
        {
            Narrow(left, scratch, planarMetres, read, rule);
        }

        foreach (var guid in scratch)
        {
            var record = left[guid];
            left.Remove(guid);
            released(guid, record);
        }
    }

    /// <summary>
    /// The shared rule over the creatures due this frame: for each kind (its name) with more than one due, the ones she can tell attacked (in reach and facing her) are the ones released, when she can tell some and not all.
    /// Report says so and releases them all, as today; on takes the others out of <paramref name="due"/>.
    /// </summary>
    private static void Narrow<T>(Dictionary<uint, T> left, List<uint> due, Func<uint, double> planarMetres, Func<T, (bool ForRange, bool AttackedAgain, double Reach)> read, SharedRelease<T> rule)
    {
        foreach (var kind in due.Select(guid => rule.KindOf(left[guid])).Distinct(StringComparer.Ordinal).ToList())
        {
            var group = due.Where(guid => rule.KindOf(left[guid]) == kind).ToList();
            var told = group.Where(guid => planarMetres(guid) is var metres && !double.IsNaN(metres) && metres <= read(left[guid]).Reach && rule.FacesHer(guid)).ToList();
            if (group.Count < 2 || told.Count == 0 || told.Count == group.Count)
            {
                continue;
            }

            if (rule.Mode == SharedFightAnswersMode.On)
            {
                due.RemoveAll(guid => group.Contains(guid) && !told.Contains(guid));
            }
            else if (rule.Report is { } say)
            {
                say(string.Create(CultureInfo.InvariantCulture, $"shared fight answers (report): '{kind}' attacked her again: today she releases all {group.Count} left ({string.Join(", ", group.Select(guid => $"0x{guid:X8}"))}); the shared rule releases only the {told.Count} she can tell attacked, in reach and facing her ({string.Join(", ", told.Select(guid => $"0x{guid:X8}"))})"));
            }
        }
    }
}

/// <summary>The shared release rule's inputs (<see cref="LeftRelease.Release{T}"/>).</summary>
/// <typeparam name="T">The fight's record of a left creature.</typeparam>
/// <param name="Mode">The setting.</param>
/// <param name="KindOf">A record's kind: its name.</param>
/// <param name="FacesHer">True when the creature is facing her now (its motion names her).</param>
/// <param name="Report">Where report says where the rule would answer otherwise.</param>
internal sealed record SharedRelease<T>(SharedFightAnswersMode Mode, Func<T, string> KindOf, Func<uint, bool> FacesHer, Action<string>? Report);
