using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>Where the stats record keeps its files: one folder per character under the stats root, named by the guid (<see cref="StatsRecord.FolderOf"/>).</summary>
public interface IStatsStore
{
    /// <summary>The folder's <c>summary.json</c>, or null when it has none.</summary>
    /// <param name="folder">The character's folder name.</param>
    string? ReadSummary(string folder);

    /// <summary>Replaces <c>summary.json</c> in one step: a temporary file flushed to the disk, then a move over the old one.</summary>
    /// <param name="folder">The character's folder name.</param>
    /// <param name="json">The whole file.</param>
    void ReplaceSummary(string folder, string json);

    /// <summary>Adds one line to <c>samples.ndjson</c>.</summary>
    /// <param name="folder">The character's folder name.</param>
    /// <param name="line">The line, without its newline.</param>
    void AppendSample(string folder, string line);
}

/// <summary>
/// The character's lasting stats record (docs/autopilot-steer-contract.md, "The stats record"): her kills by creature, her deaths by killer, her own damage lines and the ten biggest, her casts and fizzles by spell, her level-ups,
/// her time in the world, and a sample of her level and experience every minute. One per process, beside the run tally: the first desk is handed it and a reopened desk its predecessor's (<see cref="DeskHandover"/>). It
/// hears the session's bus, so nothing depends on which scenario runs, and it adds to the folder of the character in the world, loading what an earlier run left there.
/// </summary>
public sealed class StatsRecord : IDisposable
{
    /// <summary>The summary's file name.</summary>
    public const string SummaryFile = "summary.json";

    /// <summary>The samples' file name.</summary>
    public const string SamplesFile = "samples.ndjson";

    /// <summary>The summary's format version.</summary>
    public const int Version = 1;

    /// <summary>The cadence of the samples and of the summary's rewrite while she is in the world, in seconds (the format's rule).</summary>
    public const double SampleSeconds = 60;

    /// <summary>The longest interval between two in-world observations still counted as time in the world, in seconds (the format's gap rule).</summary>
    public const double GapSeconds = 300;

    /// <summary>How many of her biggest hits the summary keeps.</summary>
    public const int TopHits = 10;

    /// <summary>The <c>health_source</c> of a health read from an appraisal.</summary>
    public const string AppraisalSource = "appraisal";

    /// <summary>The <c>health_source</c> of a health read from a health share and the appraised maximum.</summary>
    public const string HealthUpdateSource = "health_update";

    /// <summary>The most creatures followed as a kill's candidates at once (a bound on memory; each normally leaves with its deletion).</summary>
    private const int MaxTargets = 1024;

    /// <summary>The key of a death whose message names no killer.</summary>
    public const string UnknownKiller = "unknown";

    private readonly IStatsStore _store;
    private readonly ILogSink _log;
    private readonly HashSet<string> _unparsedLogged = new(StringComparer.Ordinal);
    private readonly List<IDisposable> _subscriptions = [];
    private IEventBus? _bus;
    private IGameSessionView? _session;
    private Sheet? _sheet;
    private DateTimeOffset? _inWorldUtc;
    private DateTimeOffset? _lastUtc;
    private DateTimeOffset? _nextSampleUtc;
    private int? _level;
    private bool _saveDue;
    private readonly Dictionary<uint, (long? Health, string Source)> _health = [];
    private readonly Dictionary<uint, string> _seen = [];
    private readonly Dictionary<uint, string?> _spellAt = [];
    private readonly HashSet<uint> _lined = [];
    private readonly List<(string Name, DateTimeOffset Utc)> _notices = [];
    private readonly List<(uint Guid, string Name, DateTimeOffset Utc)> _deaths = [];
    private readonly HashSet<string> _oneHitLogged = new(StringComparer.Ordinal);

    /// <param name="store">Where the files go.</param>
    /// <param name="log">The log.</param>
    /// <param name="root">The stats root as a full path, for the live picture's <c>stats_record</c>; null when the store has none.</param>
    public StatsRecord(IStatsStore store, ILogSink log, string? root = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        Root = root;
    }

    /// <summary>The stats root, a full path, or null.</summary>
    public string? Root { get; }

    /// <summary>
    /// The live picture's <c>stats_record</c> block (docs/autopilot-steer-contract.md, "The stats record"): the root and the character's folder while a character's record is open; null before one, or when it stopped.
    /// </summary>
    /// <param name="w">The writer.</param>
    public void WriteStatus(System.Text.Json.Utf8JsonWriter w)
    {
        ArgumentNullException.ThrowIfNull(w);
        if (_sheet is not { Broken: false } sheet)
        {
            w.WriteNull("stats_record");
            return;
        }

        w.WriteStartObject("stats_record");
        w.WriteString("root", Root);
        w.WriteString("folder", FolderOf(sheet.Guid));
        w.WriteEndObject();
    }

    /// <summary>The guid whose folder is being added to, or 0 before one.</summary>
    public uint Guid => _sheet?.Guid ?? 0;

    /// <summary>The kills of the character now, for the checks.</summary>
    public long Kills => _sheet?.KillsTotal ?? 0;

    /// <summary>The stats root by default: <c>stats</c> beside the steer desk's run folder.</summary>
    /// <param name="steerFolder">The run folder, a full path.</param>
    public static string DefaultRoot(string steerFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(steerFolder);
        var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(steerFolder)) ?? steerFolder;
        return Path.Combine(parent, "stats");
    }

    /// <summary>A character's folder name: the guid as 8 upper-case hex digits.</summary>
    /// <param name="guid">The guid.</param>
    public static string FolderOf(uint guid) => guid.ToString("X8", CultureInfo.InvariantCulture);

    /// <summary>Combine consecutive summaries for display, keeping both saved records unchanged.</summary>
    /// <param name="guid">The character shared by both records.</param>
    /// <param name="earlier">The archived summary.</param>
    /// <param name="later">The summary after the restart.</param>
    /// <param name="updated">The later record's last save.</param>
    public static string? JoinSummaries(uint guid, string earlier, string later, DateTimeOffset updated)
    {
        var first = Sheet.Parse(guid, null, earlier, out _);
        var next = Sheet.Parse(guid, null, later, out _);
        if (first is null || next is null || first.Name is null || first.Name != next.Name || first.Since >= next.Since)
        {
            return null;
        }

        first.SecondsInWorld += next.SecondsInWorld;
        first.KillsTotal += next.KillsTotal;
        foreach (var (name, row) in next.Kills)
        {
            row.N += first.Kills.GetValueOrDefault(name)?.N ?? 0;
            first.Kills[name] = row;
        }

        first.Deaths += next.Deaths;
        foreach (var (name, count) in next.DeathsBy)
        {
            first.DeathsBy[name] = first.DeathsBy.GetValueOrDefault(name) + count;
        }

        first.HitsN += next.HitsN;
        first.Crits += next.Crits;
        first.Damage += next.Damage;
        var best = first.Top.Concat(next.Top).OrderByDescending(h => h.Amount).Take(TopHits).ToArray();
        first.Top.Clear();
        first.Top.AddRange(best);
        foreach (var (key, row) in next.OneHits)
        {
            row.N += first.OneHits.GetValueOrDefault(key)?.N ?? 0;
            first.OneHits[key] = row;
        }

        foreach (var (id, row) in next.Casts)
        {
            if (first.Casts.TryGetValue(id, out var earlierCast))
            {
                row.Name ??= earlierCast.Name;
                row.Sent += earlierCast.Sent;
                row.Fizzled += earlierCast.Fizzled;
            }

            first.Casts[id] = row;
        }

        first.Levels.AddRange(next.Levels);
        return first.Json(updated);
    }

    /// <summary>
    /// Once a frame from the desk: hears <paramref name="session"/>'s bus (a new session's bus is heard from its first frame), follows the character in the world to her folder, counts her time in the world, records a level-up,
    /// and writes a sample and the summary when they are due.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="utc">The time.</param>
    public void Observe(IGameSessionView session, DateTimeOffset utc)
    {
        ArgumentNullException.ThrowIfNull(session);
        Hear(session);
        var self = session.State.Self;
        Frame(self.Guid, self.Name, session.State.IsInWorld && self.Qualities.IsKnown, AutopilotHostLogic.LevelOf(session), self.Qualities.TotalExperience, utc);
    }

    /// <summary><see cref="Observe"/>'s work on what it read: the character, whether she is in the world, her level (0 while the server has not said) and her total experience.</summary>
    /// <param name="guid">Her guid; 0 before the server gave one.</param>
    /// <param name="name">Her name, or null.</param>
    /// <param name="inWorld">In the world with her qualities described.</param>
    /// <param name="level">Her level.</param>
    /// <param name="xp">Her total experience.</param>
    /// <param name="utc">The time.</param>
    public void Frame(uint guid, string? name, bool inWorld, int level, long xp, DateTimeOffset utc)
    {
        _lastUtc = utc;
        if (!inWorld || guid == 0)
        {
            _inWorldUtc = null;
            SaveIfDue(utc);
            return;
        }

        var sheet = SheetFor(guid, name, utc);
        if (sheet is null)
        {
            return;
        }

        if (_inWorldUtc is { } was && (utc - was).TotalSeconds is > 0 and <= GapSeconds)
        {
            sheet.SecondsInWorld += (utc - was).TotalSeconds;
        }

        _inWorldUtc = utc;
        if (level < 1)
        {
            SaveIfDue(utc);
            return;
        }

        if (sheet.XpFirst is null)
        {
            (sheet.XpFirst, sheet.LevelFirst) = (xp, level);
        }

        var levelled = _level is { } before && level > before;
        _level = level;
        if (levelled)
        {
            sheet.Levels.Add((level, utc));
        }

        var due = _nextSampleUtc is not { } next || utc >= next;
        if (levelled || due)
        {
            Append(sheet, JsonLine(w =>
            {
                w.WriteString("utc", SteerJson.Utc(utc));
                w.WriteNumber("level", level);
                w.WriteNumber("xp", xp);
            }));
            if (due)
            {
                _nextSampleUtc = utc.AddSeconds(SampleSeconds);
            }

            _saveDue = true;
        }

        SaveIfDue(utc);
    }

    /// <summary>The game is closing or the desk closed: the summary is written now.</summary>
    /// <param name="session">The session, when one is known.</param>
    /// <param name="utc">The session's time, when one is known; else the last frame's.</param>
    public void Save(IGameSessionView? session, DateTimeOffset? utc)
    {
        if (session is not null && utc is { } now)
        {
            Observe(session, now);
        }

        if ((utc ?? _lastUtc) is { } at)
        {
            _saveDue = true;
            SaveIfDue(at);
        }
    }

    /// <summary>Stops hearing the bus.</summary>
    public void Dispose() => Unhear();

    /// <summary>
    /// A kill notice (GameEvent 0x01AD): the creature's name read by ACE's killer forms (<see cref="DeathMessageText.TryVictim"/>); a text no form reads is counted under itself, marked unparsed, and logged once. The kill is
    /// then tied to the creature that died (<see cref="Dead"/>) to be judged a one-hit kill or not.
    /// </summary>
    /// <param name="text">The notice's text.</param>
    /// <param name="utc">When it came.</param>
    public void Kill(string text, DateTimeOffset utc)
    {
        if (Current() is not { } sheet || string.IsNullOrEmpty(text))
        {
            return;
        }

        var parsed = DeathMessageText.TryVictim(text, out var name);
        if (!parsed)
        {
            name = text;
            if (_unparsedLogged.Add(text))
            {
                _log.Warn(OrderDesk.LogCategory, "TODO(stats-kill-name): a kill notice matches none of ACE's killer forms (Entity/Strings.cs @95ef426d); it is counted under its whole text, marked unparsed: " + text);
            }
        }

        if (!sheet.Kills.TryGetValue(name, out var row))
        {
            sheet.Kills[name] = row = new KillRow { Unparsed = !parsed };
        }

        row.N++;
        row.LastUtc = utc;
        sheet.KillsTotal++;
        if (!parsed)
        {
            return;
        }

        Expire(utc);
        var death = _deaths.FindIndex(d => string.Equals(d.Name, name, StringComparison.Ordinal));
        if (death >= 0)
        {
            var guid = _deaths[death].Guid;
            _deaths.RemoveAt(death);
            JudgeOneHit(sheet, guid, name, utc);
        }
        else
        {
            _notices.Add((name, utc));
        }
    }

    /// <summary>
    /// A creature's death motion (an <see cref="ObjectMotionChanged"/> whose forward command is Dead, <see cref="WorldObjectTable.DeadMotionLowWord"/>): ACE's <c>Creature_Death.cs</c> <c>Die</c> @95ef426d broadcasts it in the same
    /// step as <c>OnDeath</c>'s kill notice, so a notice and a death motion of the same name within <see cref="DeathPairing.PairWindowSeconds"/> are one kill, tied to this guid.
    /// </summary>
    /// <param name="guid">The creature.</param>
    /// <param name="name">Its name.</param>
    /// <param name="utc">When it came.</param>
    public void Dead(uint guid, string name, DateTimeOffset utc)
    {
        if (Current() is not { } sheet || string.IsNullOrEmpty(name))
        {
            return;
        }

        Expire(utc);
        var notice = _notices.FindIndex(n => string.Equals(n.Name, name, StringComparison.Ordinal));
        if (notice >= 0)
        {
            _notices.RemoveAt(notice);
            JudgeOneHit(sheet, guid, name, utc);
        }
        else
        {
            _deaths.Add((guid, name, utc));
        }
    }

    /// <summary>A notice no death motion followed, or a death no notice of hers named, within the window: the kill stays counted and is not judged (logged once a name).</summary>
    private void Expire(DateTimeOffset utc)
    {
        for (var i = _notices.Count - 1; i >= 0; i--)
        {
            if ((utc - _notices[i].Utc).TotalSeconds > DeathPairing.PairWindowSeconds)
            {
                if (_oneHitLogged.Add("untied:" + _notices[i].Name))
                {
                    _log.Warn(OrderDesk.LogCategory, $"TODO(stats-one-hit-untied): a kill of {_notices[i].Name} with no death motion of that name within {DeathPairing.PairWindowSeconds} s: it is counted and not judged a one-hit kill or not");
                }

                _notices.RemoveAt(i);
            }
        }

        _deaths.RemoveAll(d => (utc - d.Utc).TotalSeconds > DeathPairing.PairWindowSeconds); // another's kill, or a death she did not cause
    }

    /// <summary>
    /// A creature's health as the server last told it: from an appraisal (<see cref="AppraisalSource"/>, the creature profile's current health) or from a health share (<see cref="HealthUpdateSource"/>, GameEvent 0x01C0's
    /// fraction times the appraised maximum: ACE sends <c>(float)Health.Current / Health.MaxValue</c>, <c>WorldObject.QueryHealth</c> and <c>Player_Vitals.cs</c> <c>HandleTargetVitals</c> @95ef426d). Null when the latest
    /// message cannot be read exactly (a share with no appraised maximum).
    /// </summary>
    /// <param name="guid">The creature.</param>
    /// <param name="health">Its health, or null.</param>
    /// <param name="source">Where it came from.</param>
    public void CreatureHealth(uint guid, long? health, string source)
    {
        _health[guid] = (health, source);
        Bound(_health);
    }

    /// <summary>A creature in the world, for the records the bus does not name by guid: a damage line names a creature only by name (<see cref="Lined"/>).</summary>
    /// <param name="guid">The creature.</param>
    /// <param name="name">Its name.</param>
    public void Seen(uint guid, string name)
    {
        _seen[guid] = name;
        Bound(_seen);
    }

    /// <summary>The creature left the world (<see cref="ObjectDeleted"/>).</summary>
    /// <param name="guid">The creature.</param>
    public void Forget(uint guid)
    {
        _lined.Remove(guid);
        _health.Remove(guid);
        _seen.Remove(guid);
        _spellAt.Remove(guid);
    }

    /// <summary>
    /// A line of hers that damaged a creature named <paramref name="target"/>: every creature of that name in the world is marked (the line names no guid), so no kill is called one-hit wrongly. Her damage lines are the dealt
    /// spell line, Harm Other, a damage-over-time tick, a health drain's transfer and a melee or missile hit; a damage-over-time cast at a creature marks it too, as its ticks are silent by default.
    /// </summary>
    /// <param name="target">The creature's name.</param>
    public void Lined(string target)
    {
        foreach (var (guid, name) in _seen)
        {
            if (string.Equals(name, target, StringComparison.Ordinal))
            {
                _lined.Add(guid);
            }
        }

        if (_session is { } session)
        {
            foreach (var o in session.State.Objects.All)
            {
                if (o.Guid != session.State.Self.Guid && string.Equals(o.Name, target, StringComparison.Ordinal))
                {
                    _lined.Add(o.Guid);
                }
            }
        }
    }

    /// <summary>
    /// Her kill tied to the creature <paramref name="guid"/>: a one-hit kill when no damage line of hers touched it before (<see cref="Lined"/>). ACE writes no damage line for a killing blow (<c>SpellProjectile.cs</c>
    /// <c>DamageTarget</c> @95ef426d writes the attacker's line only in the <c>target.IsAlive</c> branch), so the kill's blow is the creature's whole health.
    /// </summary>
    private void JudgeOneHit(Sheet sheet, uint guid, string name, DateTimeOffset utc)
    {
        var lined = _lined.Contains(guid);
        var health = _health.TryGetValue(guid, out var known) ? known : HealthInState(guid);
        var spell = _spellAt.GetValueOrDefault(guid);
        Forget(guid);
        if (lined)
        {
            return;
        }

        if (health?.Health is null && _oneHitLogged.Add(name))
        {
            _log.Warn(OrderDesk.LogCategory, $"TODO(stats-one-hit-health): a one-hit kill of {name} whose health before the blow is not known exactly (no appraisal or health share read for it); counted with health null");
        }

        var key = (name, health?.Health);
        if (!sheet.OneHits.TryGetValue(key, out var row))
        {
            sheet.OneHits[key] = row = new OneHitRow();
        }

        row.N++;
        (row.Spell, row.LastUtc, row.Source) = (spell, utc, health?.Health is null ? null : health.Value.Source);
    }

    /// <summary>Her death (<see cref="PlayerDied"/>): the killer read by ACE's victim or broadcast forms (<see cref="DeathMessageText.TryKiller"/>), else <see cref="UnknownKiller"/>. The summary is written at the next frame.</summary>
    /// <param name="text">The death message.</param>
    /// <param name="broadcast">True for the 0x019E's text.</param>
    /// <param name="self">Her name.</param>
    public void Died(string text, bool broadcast, string? self)
    {
        if (Current() is not { } sheet)
        {
            return;
        }

        if (!DeathMessageText.TryKiller(text ?? string.Empty, broadcast, self, out var killer) && _unparsedLogged.Add(text ?? string.Empty))
        {
            _log.Warn(OrderDesk.LogCategory, "TODO(stats-death-killer): a death message matches none of ACE's victim or broadcast forms (Entity/Strings.cs @95ef426d); counted under unknown: " + text);
        }

        var key = killer ?? UnknownKiller;
        sheet.DeathsBy[key] = sheet.DeathsBy.GetValueOrDefault(key) + 1;
        sheet.Deaths++;
        _saveDue = true;
    }

    /// <summary>One of her own damage lines with its amount (<see cref="FightTally.TryOwnHit"/>, <see cref="FightTally.TryPeriodicHit"/>): counted in the hits and marks the creature (<see cref="Lined"/>).</summary>
    /// <param name="amount">The points.</param>
    /// <param name="critical">A critical hit.</param>
    /// <param name="spell">The spell, or what the tick is.</param>
    /// <param name="target">The target.</param>
    /// <param name="utc">When it came.</param>
    public void Hit(long amount, bool critical, string spell, string target, DateTimeOffset utc)
    {
        if (Current() is not { } sheet)
        {
            return;
        }

        Lined(target);
        sheet.HitsN++;
        sheet.Crits += critical ? 1 : 0;
        sheet.Damage += amount;
        var top = sheet.Top;
        var at = top.Count;
        while (at > 0 && top[at - 1].Amount < amount)
        {
            at--; // past every smaller one: a tie stays behind the earlier
        }

        if (at < TopHits)
        {
            top.Insert(at, new TopHit(amount, spell, target, critical, utc));
            if (top.Count > TopHits)
            {
                top.RemoveAt(top.Count - 1);
            }
        }
    }

    /// <summary>A cast that left the client (<see cref="SpellCastSent"/>).</summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="name">Its name in the spell table, or null when the table does not hold it.</param>
    /// <param name="target">The creature it was cast at; 0 for none or herself.</param>
    /// <param name="damageOverTime">The spell damages over time (<see cref="IsDamageOverTime"/>): the creature is marked, its ticks being silent on a server with <c>show_dot_messages</c> off.</param>
    public void Sent(uint spellId, string? name, uint target = 0, bool damageOverTime = false)
    {
        if (CastRow(spellId, name) is not { } row)
        {
            return;
        }

        row.Sent++;
        if (target == 0)
        {
            return;
        }

        _spellAt[target] = name;
        Bound(_spellAt);
        if (damageOverTime)
        {
            _lined.Add(target);
        }
    }

    /// <summary>A fizzle of the cast in flight (<see cref="SpellFizzled"/>).</summary>
    /// <param name="spellId">The spell.</param>
    /// <param name="name">Its name in the spell table, or null.</param>
    public void Fizzled(uint spellId, string? name)
    {
        if (CastRow(spellId, name) is { } row)
        {
            row.Fizzled++;
        }
    }

    /// <summary>
    /// ACE's <c>Spell.IsDamageOverTime</c> (<c>Entity/Spell.cs</c> @95ef426d) for a harmful spell: <c>SpellFlags.DamageOverTime</c>, or the categories DamageOverTimeRaising (618), AetheriaProcDamageOverTimeRaising (631) and
    /// NetherDamageOverTimeRaising 1 to 3 (636 to 638, <c>ACE.Entity/Enum/SpellCategory.cs</c>). ACE's third test, the StatModKey DamageOverTime, is not in the client's spell table: TODO(stats-dot-statmod).
    /// </summary>
    /// <param name="spell">The spell's table entry.</param>
    public static bool IsDamageOverTime(Lifestone.Data.Magic.SpellInfo spell)
    {
        ArgumentNullException.ThrowIfNull(spell);
        return (spell.Flags & Lifestone.Data.Magic.SpellFlags.DamageOverTime) != 0 || spell.Category is 618 or 631 or 636 or 637 or 638;
    }

    private void Bound<T>(Dictionary<uint, T> map)
    {
        if (map.Count > MaxTargets)
        {
            map.Remove(map.Keys.First()); // a creature never seen to leave: the oldest is dropped
        }
    }

    /// <summary>The summary as it would be written now, for the checks.</summary>
    /// <param name="utc">The time written as <c>updated_utc</c>.</param>
    public string? SummaryJson(DateTimeOffset utc) => _sheet is { } sheet ? sheet.Json(utc) : null;

    private CastCount? CastRow(uint spellId, string? name)
    {
        if (Current() is not { } sheet)
        {
            return null;
        }

        if (!sheet.Casts.TryGetValue(spellId, out var row))
        {
            sheet.Casts[spellId] = row = new CastCount();
        }

        row.Name ??= name;
        return row;
    }

    /// <summary>The sheet of the character the session holds now, loaded on the first event of hers that comes before a frame; null with none.</summary>
    private Sheet? Current()
    {
        if (_session is not { } session)
        {
            return _sheet is { Broken: false } held ? held : null;
        }

        var self = session.State.Self;
        return self.Guid == 0 ? null : SheetFor(self.Guid, self.Name, session.Clock.Time.GetUtcNow());
    }

    private Sheet? SheetFor(uint guid, string? name, DateTimeOffset utc)
    {
        if (_sheet is { } held && held.Guid == guid)
        {
            held.Name = name ?? held.Name;
            return held.Broken ? null : held;
        }

        if (_sheet is { Broken: false } old)
        {
            Write(old, utc); // another character: hers is written before the new one's is read
        }

        (_inWorldUtc, _nextSampleUtc, _level, _saveDue) = (null, null, null, false);
        _notices.Clear();
        _deaths.Clear();
        _sheet = Load(guid, name, utc);
        return _sheet.Broken ? null : _sheet;
    }

    private Sheet Load(uint guid, string? name, DateTimeOffset utc)
    {
        var folder = FolderOf(guid);
        string? text;
        try
        {
            text = _store.ReadSummary(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Error(OrderDesk.LogCategory, $"stats: {folder}/{SummaryFile} cannot be read ({e.GetType().Name}); nothing is recorded for this character this run, so the file is not overwritten");
            return new Sheet(guid, name, utc) { Broken = true };
        }

        if (text is null)
        {
            _log.Info(OrderDesk.LogCategory, $"stats: a new record for {SteerJson.Guid(guid)} in {folder}");
            return new Sheet(guid, name, utc);
        }

        var loaded = Sheet.Parse(guid, name, text, out var problem);
        if (loaded is null)
        {
            _log.Error(OrderDesk.LogCategory, $"stats: {folder}/{SummaryFile} cannot be carried on ({problem}); nothing is recorded for this character this run, so the file is not overwritten");
            return new Sheet(guid, name, utc) { Broken = true };
        }

        _log.Info(OrderDesk.LogCategory, $"stats: carries on {SteerJson.Guid(guid)}'s record in {folder} (kills {loaded.KillsTotal}, since {SteerJson.Utc(loaded.Since)})");
        return loaded;
    }

    private void SaveIfDue(DateTimeOffset utc)
    {
        if (!_saveDue || _sheet is not { Broken: false } sheet)
        {
            return;
        }

        _saveDue = false;
        Write(sheet, utc);
    }

    private void Write(Sheet sheet, DateTimeOffset utc) => Io(sheet, () => _store.ReplaceSummary(FolderOf(sheet.Guid), sheet.Json(utc)));

    private void Append(Sheet sheet, string line) => Io(sheet, () => _store.AppendSample(FolderOf(sheet.Guid), line));

    /// <summary>A file step; a failure is logged and the record stops writing for the character (one failure, then a safe stop: a half-working record would only mislead).</summary>
    private void Io(Sheet sheet, Action step)
    {
        try
        {
            step();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            sheet.Broken = true;
            _log.Error(OrderDesk.LogCategory, $"stats: writing {FolderOf(sheet.Guid)} failed ({e.GetType().Name}: {e.Message}); the record stops for this character this run");
        }
    }

    private void Hear(IGameSessionView session)
    {
        _session = session;
        if (ReferenceEquals(_bus, session.Events))
        {
            return;
        }

        Unhear();
        var bus = session.Events;
        _bus = bus;
        _subscriptions.Add(bus.Subscribe<PlayerKilledSomething>(OnKill));
        _subscriptions.Add(bus.Subscribe<PlayerDied>(OnDied));
        _subscriptions.Add(bus.Subscribe<ChatReceived>(OnChat));
        _subscriptions.Add(bus.Subscribe<SpellCastSent>(OnSent));
        _subscriptions.Add(bus.Subscribe<SpellFizzled>(OnFizzled));
        _subscriptions.Add(bus.Subscribe<HealthUpdated>(OnHealth));
        _subscriptions.Add(bus.Subscribe<AppraisalReceived>(OnAppraisal));
        _subscriptions.Add(bus.Subscribe<ObjectDeleted>(OnDeleted));
        _subscriptions.Add(bus.Subscribe<ObjectMotionChanged>(OnMotion));
        _subscriptions.Add(bus.Subscribe<CombatEvent>(OnCombat));
    }

    private void Unhear()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }

        _subscriptions.Clear();
        _bus = null;
    }

    private DateTimeOffset Now => _session?.Clock.Time.GetUtcNow() ?? DateTimeOffset.UnixEpoch;

    private void OnKill(in PlayerKilledSomething e) => Kill(e.Text, Now);

    private void OnDied(in PlayerDied e) => Died(e.Text, e.Source == DeathNoticeSource.PlayerKilledBroadcast, _session?.State.Self.Name);

    private void OnChat(in ChatReceived e)
    {
        if (e.Line.Kind != ChatKind.System || e.Line.Text is not { } text || e.Line.ChatType is not (FightTally.MagicChatType or FightTally.CombatSelfChatType))
        {
            return; // the server's own Magic and CombatSelf lines only
        }

        if (FightTally.TryOwnHit(text, out var amount, out var critical, out var spell, out var target) || FightTally.TryPeriodicHit(text, out amount, out spell, out target))
        {
            Hit(amount, critical, spell, target, Now);
        }
        else if (FightTally.TryHealthDrainedFrom(text, out _, out var drained))
        {
            Lined(drained);
        }
    }

    private void OnSent(in SpellCastSent e)
    {
        var target = 0u;
        if (_session is { } session && e.Target != 0 && e.Target != session.State.Self.Guid && session.State.Objects.TryGet(e.Target, out var o))
        {
            target = e.Target;
            Seen(target, o.Name);
            if (!_health.ContainsKey(target) && HealthInState(target) is { } known)
            {
                _health[target] = known;
            }
        }

        var info = _session?.Spell(e.SpellId);
        Sent(e.SpellId, info?.Name, target, info is not null && IsDamageOverTime(info));
    }

    /// <summary>
    /// A creature's health from what the state holds, when this record heard none of its messages: the health share times the appraised maximum, or the appraisal's current health, when only one of the two is held (with both,
    /// which came last is not known, so neither is taken unless they agree).
    /// </summary>
    private (long? Health, string Source)? HealthInState(uint guid)
    {
        if (_session is not { } session)
        {
            return null;
        }

        session.TryGetAppraisal(guid, out var appraisal);
        long? shared = session.State.Objects.TryGet(guid, out var o) && o.Health is { } f && appraisal?.CreatureHealthMax is { } max ? (long)Math.Round(f * (double)max) : null;
        long? appraised = appraisal?.CreatureHealth;
        return (shared, appraised) switch
        {
            ({ } a, null) => (a, HealthUpdateSource),
            (null, { } b) => (b, AppraisalSource),
            ({ } a, { } b) when a == b => (a, HealthUpdateSource),
            _ => null,
        };
    }

    private void OnMotion(in ObjectMotionChanged e)
    {
        if (!e.IsSelf && e.Motion.Forward == WorldObjectTable.DeadMotionLowWord && _session is { } session && session.State.Objects.TryGet(e.Guid, out var o))
        {
            Dead(e.Guid, o.Name, Now);
        }
    }

    private void OnCombat(in CombatEvent e)
    {
        if (e.Kind == CombatEventKind.AttackLanded && !string.IsNullOrEmpty(e.Who))
        {
            Lined(e.Who); // her melee or missile hit (GameEvent 0x01B1): not a spell line, so not in the hits, but damage on the creature
        }
    }

    private void OnHealth(in HealthUpdated e)
    {
        uint? max = _session is { } session && session.TryGetAppraisal(e.Guid, out var a) ? a.CreatureHealthMax : null;
        CreatureHealth(e.Guid, max is { } m ? (long)Math.Round(e.Health * (double)m) : null, HealthUpdateSource);
    }

    private void OnAppraisal(in AppraisalReceived e)
    {
        if (_session is { } session && session.TryGetAppraisal(e.Guid, out var a) && a.CreatureHealth is { } health)
        {
            CreatureHealth(e.Guid, health, AppraisalSource);
        }
    }

    private void OnDeleted(in ObjectDeleted e) => Forget(e.Guid);

    private void OnFizzled(in SpellFizzled e) => Fizzled(e.SpellId, _session?.Spell(e.SpellId)?.Name);

    private static string JsonLine(Action<Utf8JsonWriter> fields) => SteerJson.Text(w =>
    {
        w.WriteStartObject();
        fields(w);
        w.WriteEndObject();
    });

    private sealed class KillRow
    {
        public long N { get; set; }

        public DateTimeOffset? LastUtc { get; set; }

        public bool Unparsed { get; init; }
    }

    private sealed class CastCount
    {
        public string? Name { get; set; }

        public long Sent { get; set; }

        public long Fizzled { get; set; }
    }

    private sealed class OneHitRow
    {
        public long N { get; set; }

        public string? Spell { get; set; }

        public DateTimeOffset? LastUtc { get; set; }

        public string? Source { get; set; }
    }

    private readonly record struct TopHit(long Amount, string Spell, string Target, bool Crit, DateTimeOffset Utc);

    /// <summary>One character's record in memory; <see cref="Json"/> is the summary's shape.</summary>
    private sealed class Sheet(uint guid, string? name, DateTimeOffset since)
    {
        public uint Guid { get; } = guid;

        public string? Name { get; set; } = name;

        public DateTimeOffset Since { get; } = since;

        public bool Broken { get; set; }

        public double SecondsInWorld { get; set; }

        public long? XpFirst { get; set; }

        public int? LevelFirst { get; set; }

        public long KillsTotal { get; set; }

        public Dictionary<string, KillRow> Kills { get; } = new(StringComparer.Ordinal);

        public long Deaths { get; set; }

        public Dictionary<string, long> DeathsBy { get; } = new(StringComparer.Ordinal);

        public long HitsN { get; set; }

        public long Crits { get; set; }

        public long Damage { get; set; }

        public List<TopHit> Top { get; } = [];

        public Dictionary<uint, CastCount> Casts { get; } = [];

        public List<(int Level, DateTimeOffset Utc)> Levels { get; } = [];

        public Dictionary<(string Creature, long? Health), OneHitRow> OneHits { get; } = [];

        public string Json(DateTimeOffset utc) => SteerJson.Text(w =>
        {
            w.WriteStartObject();
            w.WriteNumber("version", Version);
            w.WriteString("guid", SteerJson.Guid(Guid));
            if (Name is { } n)
            {
                w.WriteString("name", n);
            }

            w.WriteString("since_utc", SteerJson.Utc(Since));
            w.WriteString("updated_utc", SteerJson.Utc(utc));
            w.WriteNumber("seconds_in_world", (long)Math.Round(SecondsInWorld));
            if (XpFirst is { } xp && LevelFirst is { } level)
            {
                w.WriteNumber("xp_first", xp);
                w.WriteNumber("level_first", level);
            }

            w.WriteStartObject("kills");
            w.WriteNumber("total", KillsTotal);
            w.WriteStartObject("by_creature");
            foreach (var (creature, row) in Kills)
            {
                w.WriteStartObject(creature);
                w.WriteNumber("n", row.N);
                if (row.LastUtc is { } last)
                {
                    w.WriteString("last_utc", SteerJson.Utc(last));
                }

                if (row.Unparsed)
                {
                    w.WriteBoolean("unparsed", true);
                }

                w.WriteEndObject();
            }

            w.WriteEndObject();
            w.WriteEndObject();

            w.WriteStartObject("deaths");
            w.WriteNumber("n", Deaths);
            w.WriteStartObject("by");
            foreach (var (killer, count) in DeathsBy)
            {
                w.WriteNumber(killer, count);
            }

            w.WriteEndObject();
            w.WriteEndObject();

            w.WriteStartObject("hits");
            w.WriteNumber("n", HitsN);
            w.WriteNumber("crits", Crits);
            w.WriteNumber("damage", Damage);
            w.WriteStartArray("top");
            foreach (var hit in Top)
            {
                w.WriteStartObject();
                w.WriteNumber("amount", hit.Amount);
                w.WriteString("spell", hit.Spell);
                w.WriteString("target", hit.Target);
                w.WriteBoolean("crit", hit.Crit);
                w.WriteString("utc", SteerJson.Utc(hit.Utc));
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteStartArray("one_hit_kills");
            foreach (var ((creature, health), row) in OneHits)
            {
                w.WriteStartObject();
                w.WriteString("creature", creature);
                if (health is { } h)
                {
                    w.WriteNumber("health", h);
                }
                else
                {
                    w.WriteNull("health");
                }

                w.WriteString("health_source", row.Source);
                w.WriteNumber("n", row.N);
                w.WriteString("spell", row.Spell);
                w.WriteString("last_utc", row.LastUtc is { } last ? SteerJson.Utc(last) : null);
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();

            w.WriteStartObject("casts");
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (id, row) in Casts)
            {
                var key = row.Name is { } spell && keys.Add(spell) ? spell : "#" + id.ToString(CultureInfo.InvariantCulture); // a spell the table does not name, or a second id under one name, is keyed by its id
                keys.Add(key);
                w.WriteStartObject(key);
                w.WriteNumber("id", id);
                w.WriteNumber("sent", row.Sent);
                w.WriteNumber("fizzled", row.Fizzled);
                w.WriteEndObject();
            }

            w.WriteEndObject();

            w.WriteStartArray("levels");
            foreach (var (lv, at) in Levels)
            {
                w.WriteStartObject();
                w.WriteNumber("level", lv);
                w.WriteString("utc", SteerJson.Utc(at));
                w.WriteEndObject();
            }

            w.WriteEndArray();
            w.WriteEndObject();
        });

        /// <summary>A summary read back, or null with the reason in <paramref name="problem"/>; a file of another guid or version is not carried on.</summary>
        public static Sheet? Parse(uint guid, string? name, string text, out string problem)
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                var root = doc.RootElement;
                if (!root.TryGetProperty("version", out var v) || v.ValueKind != JsonValueKind.Number || v.GetInt32() != Version)
                {
                    problem = "its version is not " + Version;
                    return null;
                }

                if (root.GetProperty("guid").GetString() != SteerJson.Guid(guid))
                {
                    problem = "it names another guid";
                    return null;
                }

                var sheet = new Sheet(guid, name ?? (root.TryGetProperty("name", out var n) ? n.GetString() : null), Time(root.GetProperty("since_utc")))
                {
                    SecondsInWorld = root.GetProperty("seconds_in_world").GetDouble(),
                };
                if (root.TryGetProperty("xp_first", out var xp) && root.TryGetProperty("level_first", out var lf))
                {
                    (sheet.XpFirst, sheet.LevelFirst) = (xp.GetInt64(), lf.GetInt32());
                }

                var kills = root.GetProperty("kills");
                sheet.KillsTotal = kills.GetProperty("total").GetInt64();
                foreach (var p in kills.GetProperty("by_creature").EnumerateObject())
                {
                    sheet.Kills[p.Name] = new KillRow
                    {
                        N = p.Value.GetProperty("n").GetInt64(),
                        LastUtc = p.Value.TryGetProperty("last_utc", out var last) ? Time(last) : null,
                        Unparsed = p.Value.TryGetProperty("unparsed", out var u) && u.GetBoolean(),
                    };
                }

                var deaths = root.GetProperty("deaths");
                sheet.Deaths = deaths.GetProperty("n").GetInt64();
                foreach (var p in deaths.GetProperty("by").EnumerateObject())
                {
                    sheet.DeathsBy[p.Name] = p.Value.GetInt64();
                }

                var hits = root.GetProperty("hits");
                (sheet.HitsN, sheet.Crits, sheet.Damage) = (hits.GetProperty("n").GetInt64(), hits.GetProperty("crits").GetInt64(), hits.GetProperty("damage").GetInt64());
                foreach (var h in hits.GetProperty("top").EnumerateArray())
                {
                    sheet.Top.Add(new TopHit(h.GetProperty("amount").GetInt64(), h.GetProperty("spell").GetString() ?? string.Empty, h.GetProperty("target").GetString() ?? string.Empty, h.GetProperty("crit").GetBoolean(), Time(h.GetProperty("utc"))));
                }

                if (hits.TryGetProperty("one_hit_kills", out var ones))
                {
                    foreach (var o in ones.EnumerateArray())
                    {
                        long? health = o.GetProperty("health").ValueKind == JsonValueKind.Number ? o.GetProperty("health").GetInt64() : null;
                        sheet.OneHits[(o.GetProperty("creature").GetString() ?? string.Empty, health)] = new OneHitRow
                        {
                            N = o.GetProperty("n").GetInt64(),
                            Spell = o.GetProperty("spell").GetString(),
                            LastUtc = o.GetProperty("last_utc").ValueKind == JsonValueKind.String ? Time(o.GetProperty("last_utc")) : null,
                            Source = o.GetProperty("health_source").GetString(),
                        };
                    }
                }

                foreach (var p in root.GetProperty("casts").EnumerateObject())
                {
                    var id = p.Value.GetProperty("id").GetUInt32();
                    sheet.Casts[id] = new CastCount { Name = p.Name.StartsWith('#') ? null : p.Name, Sent = p.Value.GetProperty("sent").GetInt64(), Fizzled = p.Value.GetProperty("fizzled").GetInt64() };
                }

                foreach (var l in root.GetProperty("levels").EnumerateArray())
                {
                    sheet.Levels.Add((l.GetProperty("level").GetInt32(), Time(l.GetProperty("utc"))));
                }

                problem = string.Empty;
                return sheet;
            }
            catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                problem = e.GetType().Name + ": " + e.Message;
                return null;
            }
        }

        private static DateTimeOffset Time(JsonElement e) => DateTimeOffset.Parse(e.GetString() ?? throw new FormatException("a time is null"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
    }
}
