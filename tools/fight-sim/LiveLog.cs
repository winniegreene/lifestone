using System.Globalization;
using System.Text.RegularExpressions;

namespace Lifestone.FightSim;

/// <summary>One kill of a live log: the casts the fight aimed at the creature that died.</summary>
/// <param name="Kind">The creature's name.</param>
/// <param name="Bolts">Her war casts at it, fizzles and resists counted.</param>
/// <param name="Openers">Her vulnerability casts at it.</param>
/// <param name="CastSeconds">The seconds of those casts: each from its try to her next cast's try, to the kill, or to the loot step or walk the fight began instead.</param>
/// <param name="WallSeconds">From her first cast at it to the kill.</param>
/// <param name="Attackers">The mean of the attackers the fight read as she began each of those casts; NaN when it read none at any.</param>
/// <param name="OpenerSeconds">The share of <paramref name="CastSeconds"/> that is her vulnerability casts.</param>
/// <param name="Unanswered">Her bolts at it the fight's <c>miss:</c> line answered: resisted, or no damage line came.</param>
/// <param name="DrainsBefore">Her Drain Health casts at it before her first bolt or vulnerability at it.</param>
/// <param name="FirstHealth">The health percent the fight read of it at its first decision on it; null when the log holds none.</param>
/// <param name="FirstSource">Where that health came from, in the fight's word (unknown, pushed, queried, modelled).</param>
/// <param name="FirstUncast">True when no cast of hers had been aimed at it before that decision.</param>
internal sealed record LiveKill(
    string Kind,
    int Bolts,
    int Openers,
    double CastSeconds,
    double WallSeconds,
    double Attackers,
    double OpenerSeconds,
    int Unanswered,
    int DrainsBefore,
    int? FirstHealth,
    string? FirstSource,
    bool FirstUncast)
{
    /// <summary>The crowd on her over the kill: 1, 2, or 3 for three and more; 0 when the fight read no attacker at any of its casts.</summary>
    public int Crowd => double.IsNaN(Attackers) ? 0 : Attackers < 1.5 ? 1 : Attackers < 2.5 ? 2 : 3;

    /// <summary>
    /// True when the fight's first decision on it read a health under full that its own model made, with no cast of hers at it before: the model took another creature's damage for this one's. The fight credits a damage line,
    /// which names no guid, to the nearest living creature of that name (FightScenario.OnChatLine, <c>NearestLivingCreatureNamed</c>).
    /// </summary>
    public bool HurtUncast => FirstUncast && FirstHealth is < 100 && FirstSource == "modelled";
}

/// <summary>What one kind did to her in a live log, over the windows where the fight read its attackers.</summary>
internal sealed record LiveHits(int Hits, double Damage, double AttackerSeconds, double Seconds);

/// <summary>A live log read for the rating's check.</summary>
/// <param name="CutShort">The casts whose seconds ended at a loot step or a walk the fight began, not at her next cast.</param>
/// <param name="CutSeconds">The seconds from those ends to her next cast or the kill: what the casts would have counted more.</param>
internal sealed record LiveLog(
    IReadOnlyList<LiveKill> Kills,
    IReadOnlyDictionary<string, LiveHits> Hits,
    IReadOnlyDictionary<string, (int Hits, double Damage)> EveryHit,
    IReadOnlyDictionary<string, Dictionary<(uint Id, string Name), int>> Bolts,
    IReadOnlyDictionary<string, Dictionary<(uint Id, string Name), int>> Openers,
    int KillLines,
    double LineCasts,
    int Unattributed,
    int MixedWindows,
    IReadOnlyDictionary<string, (int Casts, double Seconds)> SingleTry,
    int CutShort,
    double CutSeconds);

/// <summary>
/// Reads a game log for L5 of the rating's check (docs/rating.md, "Accuracy"). The lines are the fight's own (<c>[cast] fight bolt: try</c>, <c>[fight] kill</c>, <c>[fight] hit:</c>, <c>[fight] vitals policy:</c>,
/// <c>[fight] decide:</c>); nothing is read from the screen. Plain C#, so the client's tests compile it.
/// </summary>
internal static partial class LiveLogReader
{
    /// <summary>Two of the fight's policy lines further apart than this are not one fight going on: the window between them is left out. A bound on the reading of a log, not a game number.</summary>
    public const double PolicyGapSeconds = 10;

    [GeneratedRegex(@"\[cast\] fight ([a-z ]+): try (\d+) (.+?) \((\d+)\)(?: at 0x([0-9A-Fa-f]{8}))?")]
    private static partial Regex CastTry();

    [GeneratedRegex(@"\[cast\] fight (?:bolt|opener): landed after 1 tries \((.+?), level \d+, ([0-9.]+) s")]
    private static partial Regex LandedFirst();

    [GeneratedRegex(@"\[fight\] kill \d+: casts=(\d+) ")]
    private static partial Regex KillLine();

    [GeneratedRegex(@"\[fight\] hit: (.+?) hit the player for (\d+)")]
    private static partial Regex HitLine();

    [GeneratedRegex(@"\[fight\] vitals policy: .*; attackers (\d+|unread);")]
    private static partial Regex PolicyLine();

    [GeneratedRegex(@"\[fight\] (?:decide|pick): .+? on (.+?) 0x([0-9A-Fa-f]{8})(?: \(health (\d+) % ([a-z]+))?")]
    private static partial Regex TargetName();

    /// <summary>The fight begins something that is no cast: the walk to a creature it has no line to, or the Use of a corpse.</summary>
    [GeneratedRegex(@"\[fight\] (?:walking: |loot: the corpse 0x[0-9A-Fa-f]{8} of '.*?' is [0-9.]+ m away)")]
    private static partial Regex NotACast();

    /// <summary>The fight's answer to a bolt that took nothing: resisted, or no damage line came.</summary>
    [GeneratedRegex(@"\[fight\] miss: (?:the bolt was resisted|the projectile was confirmed but no damage line)")]
    private static partial Regex Unanswered();

    private sealed class Aimed
    {
        public int Bolts { get; set; }

        public int Openers { get; set; }

        public double CastSeconds { get; set; }

        public double OpenerSeconds { get; set; }

        public double FirstAt { get; set; } = double.NaN;

        public int AttackerSum { get; set; }

        public int AttackerReads { get; set; }

        public int Unanswered { get; set; }

        public int DrainsBefore { get; set; }

        public bool AnyCast { get; set; }

        public bool Decided { get; set; }

        public int? FirstHealth { get; set; }

        public string? FirstSource { get; set; }

        public bool FirstUncast { get; set; }
    }

    /// <summary>Reads a game log's lines.</summary>
    public static LiveLog Parse(IEnumerable<string> lines)
    {
        var names = new Dictionary<uint, string>();
        var aimed = new Dictionary<uint, Aimed>();
        var kills = new List<LiveKill>();
        var everyHit = new Dictionary<string, (int Hits, double Damage)>(StringComparer.Ordinal);
        var bolts = new Dictionary<string, Dictionary<(uint, string), int>>(StringComparer.Ordinal);
        var openers = new Dictionary<string, Dictionary<(uint, string), int>>(StringComparer.Ordinal);
        var pendingSpells = new Dictionary<uint, List<(bool Opener, uint Id, string Name)>>();
        var hits = new List<(double At, string Kind, int Damage)>();
        var policy = new List<(double At, int? Attackers)>();
        var singleTry = new Dictionary<string, (int Casts, double Seconds)>(StringComparer.Ordinal);
        (uint Guid, double At, bool Counted, bool Opener)? open = null;
        uint lastBolt = 0;
        int? attackersNow = null;
        double? cutAt = null;
        var (killLines, lineCasts, unattributed, cutShort, cutSeconds) = (0, 0.0, 0, 0, 0.0);
        Aimed Of(uint guid) => aimed.TryGetValue(guid, out var a) ? a : aimed[guid] = new Aimed();
        void Close(double at)
        {
            if (open is { Counted: true } cast && aimed.TryGetValue(cast.Guid, out var a))
            {
                a.CastSeconds += at - cast.At;
                a.OpenerSeconds += cast.Opener ? at - cast.At : 0;
            }

            open = null;
        }

        void EndCut(double at)
        {
            cutSeconds += cutAt is { } from ? at - from : 0;
            cutAt = null;
        }

        foreach (var line in lines)
        {
            if (line.Length < 24 || !DateTime.TryParse(line.AsSpan(0, 24), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var stamp))
            {
                continue;
            }

            var at = stamp.Ticks / (double)TimeSpan.TicksPerSecond;
            if (TargetName().Match(line) is { Success: true } target)
            {
                var guid = uint.Parse(target.Groups[2].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                names[guid] = target.Groups[1].Value;
                var a = Of(guid);
                if (!a.Decided && target.Groups[3].Success)
                {
                    (a.Decided, a.FirstHealth, a.FirstSource, a.FirstUncast) = (true, int.Parse(target.Groups[3].ValueSpan, CultureInfo.InvariantCulture), target.Groups[4].Value, !a.AnyCast);
                }
            }

            if (CastTry().Match(line) is { Success: true } cast)
            {
                Close(at);
                EndCut(at);
                var kind = cast.Groups[1].Value;
                var guid = cast.Groups[5].Success ? uint.Parse(cast.Groups[5].ValueSpan, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0u;
                var counted = guid != 0 && kind is "bolt" or "opener";
                if (guid != 0)
                {
                    var a = Of(guid);
                    a.AnyCast = true;
                    a.DrainsBefore += kind == "drain" && a.Bolts + a.Openers == 0 ? 1 : 0;
                }

                if (counted)
                {
                    var a = Of(guid);
                    a.FirstAt = double.IsNaN(a.FirstAt) ? at : a.FirstAt;
                    if (attackersNow is > 0 and var on)
                    {
                        a.AttackerSum += on;
                        a.AttackerReads++;
                    }

                    var spell = (kind == "opener", uint.Parse(cast.Groups[4].ValueSpan, CultureInfo.InvariantCulture), cast.Groups[3].Value);
                    (pendingSpells.TryGetValue(guid, out var list) ? list : pendingSpells[guid] = []).Add(spell);
                    if (kind == "bolt")
                    {
                        a.Bolts++;
                        lastBolt = guid;
                    }
                    else
                    {
                        a.Openers++;
                    }
                }

                open = (guid, at, counted, kind == "opener");
                continue;
            }

            if (LandedFirst().Match(line) is { Success: true } first)
            {
                var was = singleTry.GetValueOrDefault(first.Groups[1].Value);
                singleTry[first.Groups[1].Value] = (was.Casts + 1, was.Seconds + double.Parse(first.Groups[2].ValueSpan, CultureInfo.InvariantCulture));
                continue;
            }

            if (NotACast().IsMatch(line))
            {
                if (open is { Counted: true })
                {
                    cutShort++;
                    cutAt = at;
                }

                Close(at);
                continue;
            }

            if (Unanswered().IsMatch(line))
            {
                if (lastBolt != 0 && aimed.TryGetValue(lastBolt, out var a))
                {
                    a.Unanswered++;
                }

                continue;
            }

            if (KillLine().Match(line) is { Success: true } kill)
            {
                killLines++;
                lineCasts += int.Parse(kill.Groups[1].ValueSpan, CultureInfo.InvariantCulture);
                if (open is { } running && running.Guid == lastBolt)
                {
                    Close(at);
                }

                EndCut(at);
                if (lastBolt != 0 && aimed.Remove(lastBolt, out var a) && names.TryGetValue(lastBolt, out var name))
                {
                    var attackers = a.AttackerReads > 0 ? a.AttackerSum / (double)a.AttackerReads : double.NaN;
                    kills.Add(new LiveKill(name, a.Bolts, a.Openers, a.CastSeconds, at - a.FirstAt, attackers, a.OpenerSeconds, a.Unanswered, a.DrainsBefore, a.FirstHealth, a.FirstSource, a.FirstUncast));
                    foreach (var (opener, id, spellName) in pendingSpells.GetValueOrDefault(lastBolt) ?? [])
                    {
                        var into = opener ? openers : bolts;
                        var of = into.TryGetValue(name, out var counts) ? counts : into[name] = [];
                        of[(id, spellName)] = of.GetValueOrDefault((id, spellName)) + 1;
                    }
                }
                else
                {
                    unattributed++;
                }

                pendingSpells.Remove(lastBolt);
                lastBolt = 0;
                continue;
            }

            if (HitLine().Match(line) is { Success: true } hit)
            {
                var damage = int.Parse(hit.Groups[2].ValueSpan, CultureInfo.InvariantCulture);
                var who = hit.Groups[1].Value;
                hits.Add((at, who, damage));
                var was = everyHit.GetValueOrDefault(who);
                everyHit[who] = (was.Hits + 1, was.Damage + damage);
                continue;
            }

            if (PolicyLine().Match(line) is { Success: true } read)
            {
                attackersNow = int.TryParse(read.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : null;
                policy.Add((at, attackersNow));
            }
        }

        // the windows between two policy lines of one fight: its attackers as the fight read them, and the hits that fell in it
        var byKind = new Dictionary<string, LiveHits>(StringComparer.Ordinal);
        var (mixed, next) = (0, 0);
        string? last = null;
        for (var i = 0; i + 1 < policy.Count; i++)
        {
            var (from, attackers) = policy[i];
            var until = policy[i + 1].At;
            while (next < hits.Count && hits[next].At < from)
            {
                next++;
            }

            var end = next;
            while (end < hits.Count && hits[end].At < until)
            {
                end++;
            }

            var inside = hits[next..end];
            next = end;
            if (attackers is not (> 0 and var count) || until - from > PolicyGapSeconds)
            {
                continue;
            }

            var kinds = inside.Select(h => h.Kind).Distinct(StringComparer.Ordinal).ToList();
            if (kinds.Count > 1)
            {
                mixed++;
                continue;
            }

            last = kinds.Count == 1 ? kinds[0] : last;
            if (last is null)
            {
                continue;
            }

            var was = byKind.GetValueOrDefault(last) ?? new LiveHits(0, 0, 0, 0);
            byKind[last] = new LiveHits(was.Hits + inside.Count, was.Damage + inside.Sum(h => (double)h.Damage), was.AttackerSeconds + (count * (until - from)), was.Seconds + (until - from));
        }

        return new LiveLog(kills, byKind, everyHit, bolts, openers, killLines, lineCasts, unattributed, mixed, singleTry, cutShort, cutSeconds);
    }
}
