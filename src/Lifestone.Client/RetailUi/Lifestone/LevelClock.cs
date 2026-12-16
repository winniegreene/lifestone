using System.Globalization;
using Lifestone.Client.RetailUi.Core;

namespace Lifestone.Client.RetailUi.LifestonePanels;

/// <summary>What a <see cref="LevelClock"/> read said for the first time, for the host's log; <see cref="None"/> on every later read.</summary>
public enum LevelClockNote
{
    /// <summary>Nothing new.</summary>
    None,

    /// <summary>The clock counts: her creation time is known and she is under the level.</summary>
    Counting,

    /// <summary>The level message took her to the level: the clock stopped and its time is kept in the store.</summary>
    Stopped,

    /// <summary>She was at the level or past it when the clock first saw her, and the store held the time she reached it in.</summary>
    Recalled,

    /// <summary>Her description has no creation time: no clock is shown. A loud TODO.</summary>
    NoCreationTime,

    /// <summary>She was at the level or past it when the clock first saw her, and no time for it is kept: the line says the time is not known. A loud TODO.</summary>
    StopTimeNotKnown,
}

/// <summary>One read of a <see cref="LevelClock"/>.</summary>
/// <param name="Shown">True when the clock is on screen.</param>
/// <param name="Text">The line (the host's text, the autopilot's plain words); empty when not shown.</param>
/// <param name="Seconds">The seconds the line shows, or null when not known.</param>
/// <param name="Stopped">True once she is at the level or past it.</param>
/// <param name="Note">What this read said for the first time.</param>
public readonly record struct LevelClockReading(bool Shown, string Text, long? Seconds, bool Stopped, LevelClockNote Note);

/// <summary>
/// The clock from her creation to a level (docs/hero-video.md section 10): it counts from her creation time (PropertyInt 98, ACE's <c>PropertyInt.CreationTimestamp</c>, sent in the PlayerDescription), stops at the
/// moment the level message (PrivateUpdatePropertyInt 0x02CD of PropertyInt 25, ACE's <c>Player.CheckForLevelup</c>) takes her to the level, and keeps that time. ACE keeps no time of a level-up, so the time is
/// written to the store beside her settings file, and a reload that finds her at the level or past it shows that time again. Engine-free; the Godot label (<c>VideoTimer</c>) draws its reads.
/// </summary>
public sealed class LevelClock
{
    private readonly IScreenLayoutStore? _store;
    private readonly HashSet<LevelClockNote> _said = [];
    private readonly Func<int, long?, int, string> _text;
    private int _seen;
    private long? _reachedUnix;
    private long? _stopped;

    /// <param name="stopLevel">The level the clock stops at.</param>
    /// <param name="store">Where the time to the level is kept for a reload; null keeps nothing.</param>
    /// <param name="text">The line for the stop level, the seconds (null when not known) and her level now: the host passes the autopilot's plain words, which the retail UI may not name.</param>
    public LevelClock(int stopLevel, IScreenLayoutStore? store, Func<int, long?, int, string> text)
    {
        _text = text;
        ArgumentOutOfRangeException.ThrowIfLessThan(stopLevel, 2);
        StopLevel = stopLevel;
        _store = store;
    }

    public int StopLevel { get; }

    /// <summary>The store file that keeps <paramref name="character"/>'s time to a level.</summary>
    public static string RecordFileName(string character) => $"LevelClock-{ScreenLayoutFile.FileNamePart(character)}.txt";

    /// <summary>Her level as the session holds it (the description's, or a reload's first look). It is no level message, so it never stops the clock.</summary>
    public void Saw(int level)
    {
        if (level > 0 && _seen == 0)
        {
            _seen = level;
        }
    }

    /// <summary>
    /// The level message: <paramref name="level"/> arrived at <paramref name="atUnix"/>. When it takes her from under the level to the level or past it, that is the moment the clock stops at. A message seen
    /// before any level was known proves no crossing.
    /// </summary>
    public void LevelMessage(int level, long atUnix)
    {
        if (_reachedUnix is null && _seen > 0 && _seen < StopLevel && level >= StopLevel)
        {
            _reachedUnix = atUnix;
        }

        if (level > 0)
        {
            _seen = level;
        }
    }

    /// <summary>The clock now.</summary>
    /// <param name="character">Her name, which names the kept time's file; null keeps and reads nothing.</param>
    /// <param name="createdUnix">Her creation time in Unix seconds, or null when her description has none.</param>
    /// <param name="level">Her level now; 0 before her description.</param>
    /// <param name="nowUnix">The time now in Unix seconds.</param>
    public LevelClockReading Read(string? character, long? createdUnix, int level, long nowUnix)
    {
        Saw(level);
        if (createdUnix is not { } born || born <= 0)
        {
            return new LevelClockReading(false, string.Empty, null, false, level > 0 ? Once(LevelClockNote.NoCreationTime) : LevelClockNote.None);
        }

        if (_stopped is { } stopped)
        {
            return Shown(stopped, level, true, LevelClockNote.None);
        }

        if (level < StopLevel)
        {
            return Shown(nowUnix - born, level, false, Once(LevelClockNote.Counting));
        }

        if (_reachedUnix is { } reached)
        {
            _stopped = Math.Max(0, reached - born);
            Keep(character, born, _stopped.Value);
            return Shown(_stopped.Value, level, true, Once(LevelClockNote.Stopped));
        }

        if (Kept(character, born) is { } kept)
        {
            _stopped = kept;
            return Shown(kept, level, true, Once(LevelClockNote.Recalled));
        }

        return new LevelClockReading(true, _text(StopLevel, null, level), null, true, Once(LevelClockNote.StopTimeNotKnown));
    }

    private LevelClockReading Shown(long seconds, int level, bool stopped, LevelClockNote note) => new(true, _text(StopLevel, seconds, level), seconds, stopped, note);

    private LevelClockNote Once(LevelClockNote note) => _said.Add(note) ? note : LevelClockNote.None;

    private void Keep(string? character, long born, long seconds)
    {
        if (_store is null || string.IsNullOrWhiteSpace(character))
        {
            return;
        }

        _store.Write(RecordFileName(character), string.Create(CultureInfo.InvariantCulture, $"; The time from her creation to the level, kept so a reload shows it again.\ncreated = {born}\nlevel = {StopLevel}\nseconds = {seconds}\n"));
    }

    // The kept time when the file names this creation and this level; a re-created character has another creation time, so an old file is not hers.
    private long? Kept(string? character, long born)
    {
        if (_store is null || string.IsNullOrWhiteSpace(character) || _store.Read(RecordFileName(character)) is not { } text)
        {
            return null;
        }

        long? created = null, level = null, seconds = null;
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Split('=', 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            {
                continue;
            }

            switch (parts[0])
            {
                case "created":
                    created = value;
                    break;
                case "level":
                    level = value;
                    break;
                case "seconds":
                    seconds = value;
                    break;
            }
        }

        return created == born && level == StopLevel && seconds is >= 0 ? seconds : null;
    }
}
