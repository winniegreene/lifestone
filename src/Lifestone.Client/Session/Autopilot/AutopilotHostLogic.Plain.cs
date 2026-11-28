using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Autopilot;

/// <summary>The dial's side of the HUD's plain words (docs/session.md section 212): the story it keeps across scenarios, and what comes next.</summary>
public sealed partial class AutopilotHostLogic
{
    private readonly AutopilotStory _story = new();
    private int _storyLevel;

    /// <summary>The run's story, kept across the scenarios the dial installs (a rung move and a hand-back build new ones).</summary>
    public AutopilotStory Story => _story;

    /// <summary>
    /// What comes next, in a player's words, nearest first: the supply line (<see cref="NamedLine"/>), the forced trip, the level and time stop rules; in place of the level's line, the level stop's hold while it stands.
    /// Empty when nothing is known. It reads the trip desk's reading twin, which moves nothing the trigger reads; it allocates, so the HUD asks it at most once a second.
    /// </summary>
    /// <param name="tapers">Her Prismatic Tapers as the same read counts them, or null when her stock has no taper line or the counts are not read.</param>
    public IReadOnlyList<string> PlainNext(out SupplyCount? tapers)
    {
        var lines = new List<string>(3);
        var unread = false;
        tapers = null;
        if (_session is { } session && ReadStock(session, out var readings, out unread))
        {
            if (TaperLine(readings, inForce: false) is >= 0 and var taper)
            {
                var (line, held, _, _) = readings[taper];
                tapers = new SupplyCount(held == 1 ? line.Name : AutopilotPlain.Plural(line.Name), held);
            }

            lines.Add(SupplyLine(readings));
        }
        else if (unread)
        {
            lines.Add("Still counting her supplies.");
        }

        if (_options.TripAfterKills > 0 && !_forcedTripDone)
        {
            var kills = (_scenario?.CycleTally.Kills ?? 0) + FightKills();
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Back to town after {_options.TripAfterKills} kills ({kills} so far)."));
        }

        if (_scenario?.FinishHoldPlain is { } hold)
        {
            lines.Add(hold);
        }
        else if (_options.Level > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"Stops at level {_options.Level}."));
        }

        if (_options.Minutes > 0)
        {
            var left = Math.Max(0, (_options.Minutes * 60) - (_scenario?.SecondsUsed ?? 0));
            lines.Add($"Stops in {PlainNumbers.Ago(left).Replace("now", "under a minute", StringComparison.Ordinal)}.");
        }

        return lines;
    }

    /// <summary>Adds a story line when her level rose since the last frame that read it.</summary>
    private void NoteLevel(IGameSessionView session, double clock)
    {
        if (!session.State.Self.Qualities.TryGetInt(PlayerQualities.LevelProperty, out var level))
        {
            return;
        }

        if (_storyLevel > 0 && level > _storyLevel)
        {
            _story.Add(clock, string.Create(CultureInfo.InvariantCulture, $"Reached level {level}."));
        }

        _storyLevel = level;
    }

    /// <summary>Reads every stock line from the trip desk's reading twin, in the profile's order. False when there are no counts to read; <paramref name="unread"/> says they are not read yet.</summary>
    private bool ReadStock(IGameSessionView session, out StockReading[] readings, out bool unread)
    {
        readings = [];
        unread = false;
        if ((_scenario?.TripReader ?? (_stockGround is { } stockGround ? Quartermaster.TripDesk.For(session.State).Reading(stockGround) : null)) is not { Active: true } reader)
        {
            return false;
        }

        if (reader.Check(session.State).Kind == LogisticsKind.Unread)
        {
            unread = true;
            return false;
        }

        readings = new StockReading[reader.LineCount];
        for (var i = 0; i < readings.Length; i++)
        {
            readings[i] = new StockReading(reader.LineAt(i), reader.HeldOf(i), reader.IsCarried(i), reader.IsSuspended(i) || reader.IsFloorOnly(i));
        }

        return true;
    }

    /// <summary>The supply sentence of "up next" for <paramref name="lines"/>: the line <see cref="NamedLine"/> names with its count, or "Her supplies are stocked."</summary>
    /// <param name="lines">The stock lines in the profile's order.</param>
    internal static string SupplyLine(IReadOnlyList<StockReading> lines)
    {
        if (NamedLine(lines) is not (>= 0 and var named))
        {
            return "Her supplies are stocked.";
        }

        var (line, held, carried, _) = lines[named];
        return carried
            ? string.Create(CultureInfo.InvariantCulture, $"Stops when {AutopilotPlain.Plural(line.Name)} drop under {line.StopUnder:N0} ({held:N0} left).")
            : string.Create(CultureInfo.InvariantCulture, $"Back to town when {AutopilotPlain.Plural(line.Name)} drop under {line.TripUnder:N0} ({held:N0} left).");
    }

    /// <summary>
    /// The stock line "up next" names, or -1 for "Her supplies are stocked." While a Prismatic Taper line is in force it is named whatever share of its room is used, since tapers are almost always her shortage
    /// (docs/session.md section 212). Another line takes its place only when it is at or past the line it calls and the tapers are not: of those, the one that has used the most of its room, the first on a tie.
    /// With no taper line, the line that has used the most of its room is named once that share reaches <see cref="ShownFrom"/>, so a line with a small keep (ten scarabs, trip under four) never reads as short
    /// while it is full.
    /// </summary>
    /// <param name="lines">The stock lines in the profile's order.</param>
    internal static int NamedLine(IReadOnlyList<StockReading> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var taper = TaperLine(lines, inForce: true);
        if (taper >= 0)
        {
            if (Used(lines[taper]) >= 1)
            {
                return taper;
            }

            var due = -1;
            var most = 1.0;
            for (var i = 0; i < lines.Count; i++)
            {
                var used = i == taper || lines[i].Skipped ? 0 : Used(lines[i]);
                if (used > most || (due < 0 && used >= most))
                {
                    (due, most) = (i, used);
                }
            }

            return due >= 0 ? due : taper;
        }

        var best = -1;
        var share = ShownFrom;
        for (var i = 0; i < lines.Count; i++)
        {
            var used = lines[i].Skipped ? 0 : Used(lines[i]);
            if (used >= share)
            {
                (best, share) = (i, used);
            }
        }

        return best;
    }

    /// <summary>The first Prismatic Taper line (<see cref="FociComponents.PrismaticTaperWcid"/>), or -1; with <paramref name="inForce"/>, the first that is neither suspended nor floor-only.</summary>
    private static int TaperLine(IReadOnlyList<StockReading> lines, bool inForce)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Line.Wcid == FociComponents.PrismaticTaperWcid && !(inForce && lines[i].Skipped))
            {
                return i;
            }
        }

        return -1;
    }

    private static double Used(in StockReading reading) => Used(reading.Line, reading.Held, reading.Carried);

    /// <summary>A supply line is named in "up next" once this share of its room is used, when her stock has no taper line in force.</summary>
    internal const double ShownFrom = 0.5;

    /// <summary>
    /// The share of a line's room used: 0 at its keep, 1 at the line it calls (the trip, or the stop for a carried line), above 1 past it. A line with no room (a keep at or under its line, or no line) reads 0 until
    /// it is held under its line, then 1.
    /// </summary>
    /// <param name="line">The stock line.</param>
    /// <param name="held">The count held.</param>
    /// <param name="carried">True for a carried line, which stops the run rather than calling a trip.</param>
    internal static double Used(StockLine line, int held, bool carried)
    {
        var under = carried ? line.StopUnder : line.TripUnder;
        if (under <= 0)
        {
            return 0;
        }

        var room = line.Keep - under;
        return room <= 0 ? (held < under ? 1 : 0) : (double)(line.Keep - held) / room;
    }
}

/// <summary>One stock line as "up next" reads it.</summary>
/// <param name="Line">The stock line.</param>
/// <param name="Held">The count held.</param>
/// <param name="Carried">True for a carried line, which stops the run rather than calling a trip.</param>
/// <param name="Skipped">True for a line that calls nothing now: suspended, or floor-only.</param>
internal readonly record struct StockReading(StockLine Line, int Held, bool Carried, bool Skipped);
