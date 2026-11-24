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
    /// What comes next, in a player's words, nearest first: the stock line closest to the trip it calls, the forced trip, the level and time stop rules; in place of the level's line, the level stop's hold while it stands. Empty when nothing is known. It reads the trip desk's reading twin, which
    /// moves nothing the trigger reads; it allocates, so the HUD asks it at most once a second.
    /// </summary>
    public IReadOnlyList<string> PlainNext()
    {
        var lines = new List<string>(3);
        var unread = false;
        if (_session is { } session && NearestStockLine(session, out var counters, out var best, out unread))
        {
            if (best < 0)
            {
                lines.Add("Her supplies are stocked.");
            }
            else
            {
                var line = counters.LineAt(best);
                var held = counters.HeldOf(best);
                lines.Add(counters.IsCarried(best)
                    ? string.Create(CultureInfo.InvariantCulture, $"Stops when {AutopilotPlain.Plural(line.Name)} drop under {line.StopUnder:N0} ({held:N0} left).")
                    : string.Create(CultureInfo.InvariantCulture, $"Back to town when {AutopilotPlain.Plural(line.Name)} drop under {line.TripUnder:N0} ({held:N0} left)."));
            }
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

    /// <summary>
    /// The stock line that has used the most of its room between its keep and the line it calls (the trip, or the stop for a carried line), from the trip desk's reading twin. <paramref name="best"/> is -1 when every line
    /// is under half used: the HUD then says her supplies are stocked, so a line with a small keep (ten scarabs, trip under four) never reads as short while it is full. False when there are no counts to read;
    /// <paramref name="unread"/> says they are not read yet.
    /// </summary>
    private bool NearestStockLine(IGameSessionView session, out LogisticsCounters counters, out int best, out bool unread)
    {
        counters = null!;
        best = -1;
        unread = false;
        if ((_scenario?.TripReader ?? (_stockGround is { } stockGround ? Quartermaster.TripDesk.For(session.State).Reading(stockGround) : null)) is not { Active: true } reader)
        {
            return false;
        }

        counters = reader;
        if (reader.Check(session.State).Kind == LogisticsKind.Unread)
        {
            unread = true;
            return false;
        }

        var most = ShownFrom;
        for (var i = 0; i < reader.LineCount; i++)
        {
            if (reader.IsSuspended(i) || reader.IsFloorOnly(i))
            {
                continue;
            }

            var line = reader.LineAt(i);
            var used = Used(line, reader.HeldOf(i), reader.IsCarried(i));
            if (used >= most)
            {
                (best, most) = (i, used);
            }
        }

        return true;
    }

    /// <summary>A supply line is named in "up next" once this share of its room is used.</summary>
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
