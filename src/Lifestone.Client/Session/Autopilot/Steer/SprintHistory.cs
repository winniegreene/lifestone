using System.Text.Json;
using System.Text.Json.Serialization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Session.Autopilot.Steer;

/// <summary>Immutable records cross to the host writer. Never pass a session or a
/// deferred query into that thread. Timestamps are sampled on the game thread.</summary>
public sealed record SprintRecord(string Sprint, long Boot, uint Guid, long Seq, DateTimeOffset Utc,
    double Seconds, int Level, string Kind, int? Decision, string? Ground, string Stage, object Data)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
        Converters = { new EmbeddedConverter() },
    };

    public string Encode() => JsonSerializer.Serialize(this, Json);

    internal sealed record Embedded(string Text);

    private sealed class EmbeddedConverter : JsonConverter<Embedded>
    {
        public override Embedded Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, Embedded value, JsonSerializerOptions options)
        {
            using var document = JsonDocument.Parse(value.Text);
            document.RootElement.WriteTo(writer);
        }
    }
}

/// <summary>XP and time attributed to the actual ground while a forecast is current.
/// Keep quest and travel XP separate from time spent in a hunt station.</summary>
internal sealed class HuntInterval(string? ground, double? forecast, double start)
{
    private readonly Dictionary<string, double> _seconds = [];
    private readonly Dictionary<string, long> _xp = [];
    private long _kills;
    private int _deaths;
    private int _retreats;

    public void Add(string stage, double seconds, long xp, long kills, int deaths, int retreats)
    {
        _seconds[stage] = _seconds.GetValueOrDefault(stage) + seconds;
        _xp[stage] = _xp.GetValueOrDefault(stage) + xp;
        _kills += kills;
        _deaths += deaths;
        _retreats += retreats;
    }

    public object Finish(string why)
    {
        var hunt = _seconds.GetValueOrDefault("hunt");
        var total = _seconds.Values.Sum();
        var combat = _xp.GetValueOrDefault("hunt");
        double? Rate(double duration) => duration > 0 ? combat * 3600.0 / duration : null;
        return new
        {
            ground, forecastXpH = forecast, start, why, seconds = total, byStageSeconds = _seconds, byStageXp = _xp,
            kills = _kills, deaths = _deaths, retreats = _retreats, enteredHunt = hunt > 0,
            huntXpH = Rate(hunt), wallXpH = Rate(total), errorXpH = Rate(total) - forecast,
        };
    }
}

/// <summary>Keep one minute before each incident and fifteen seconds after it.
/// Repeated triggers in one incident extend the recording without duplicating the minute.</summary>
internal sealed class IncidentWindow
{
    private readonly Queue<(double At, object Value)> _ring = [];
    private double _until = double.NegativeInfinity;
    private double _sent = double.NegativeInfinity;
    public int Number { get; private set; }

    public object[]? Add(double now, object sample, bool trigger)
    {
        _ring.Enqueue((now, sample));
        while (_ring.Count > 0 && (_ring.Peek().At < now - 60 || _ring.Count > 256))
        {
            _ring.Dequeue();
        }

        if (trigger)
        {
            if (now > _until)
            {
                Number++;
                _sent = double.NegativeInfinity;
            }

            _until = now + 15;
        }

        if (now > _until)
        {
            return null;
        }

        var result = _ring.Where(x => x.At > _sent).Select(x => x.Value).ToArray();
        _sent = now;
        return result;
    }
}

public sealed class SprintHistory(string sprint, long boot, string build, Action<SprintRecord> write)
{
    private static readonly string[] Sections = ["attributes", "skills", "spells", "buffs", "equipped", "inventory", "gear", "armour", "spellbar", "quests", "house"];
    private IncidentWindow _incidents = new();
    private IDisposable? _inventory, _creates;
    private readonly List<InventoryChanged> _items = [];
    private readonly List<uint> _seen = [];
    private RespawnSchedule? _schedule;
    private readonly Dictionary<int, double> _due = [];
    private double _nextSchedule;
    private readonly Dictionary<(string Target, string Result), int> _queries = [];
    private readonly List<object> _casts = [];
    private HuntInterval? _interval;
    private RatingPlay.Report? _rating;
    private ActionLog? _log;
    private long _cursor, _seq, _xp, _kills, _spent, _revision = -1;
    private int _level, _deaths, _retreats, _book, _quests, _overlay = -1;
    private uint _guid;
    private string? _ground;
    private string _stage = "";
    private string _phase = "";
    private double _now, _last, _next, _peak, _settle, _nextStuck;
    private DateTimeOffset _utc;
    private bool _ready;

    private void Emit(string kind, object body) =>
        write(new SprintRecord(sprint, boot, _guid, ++_seq, _utc, _now, _level, kind, _rating?.Pick.Pass, _ground, _stage, body));

    public void Tick(IGameSessionView session, AutopilotHostLogic logic, RatingPlay.Report? rating,
        QuestTimers? timers, SteerOverlay? overlay, double frameMs)
    {
        var self = session.State.Self;
        var q = self.Qualities;
        var level = AutopilotHostLogic.LevelOf(session);
        if (!q.IsKnown || level < 1 || self.Guid == 0)
        {
            Close("out-of-world");
            return;
        }

        if (_guid != 0 && _guid != self.Guid)
        {
            Close("character-change");
        }

        var scenario = logic.Scenario;
        var tally = logic.RunTally;
        var kills = tally?.Kills ?? 0;
        var retreats = tally?.Retreats ?? 0;
        var deaths = tally?.Deaths ?? 0;
        var ground = scenario?.Ground.Key;
        var stage = scenario?.Stage ?? "idle";
        var phase = scenario?.Hunting == true ? "hunt" : stage;
        var now = session.Clock.Now;
        if (now < _last || !ReferenceEquals(_log, session.ActionLog))
        {
            Close("session-change");
            _log = session.ActionLog;
            _cursor = 0;
            _next = _nextStuck = 0;
        }

        _guid = self.Guid;
        _now = now;
        _utc = session.Clock.Time.GetUtcNow();
        var first = _interval is null;
        if (first)
        {
            _inventory = session.Events.Subscribe<InventoryChanged>((in InventoryChanged e) => _items.Add(e));
            _creates = session.Events.Subscribe<ObjectCreated>((in ObjectCreated e) =>
            {
                if (e.InWorld && !e.IsSelf)
                {
                    _seen.Add(e.Guid);
                }
            });
        }

        var newPick = rating is not null && !ReferenceEquals(rating, _rating);
        var newGround = ground != _ground;
        var death = !first && deaths > _deaths;
        var retreat = !first && retreats > _retreats;
        var gained = first ? 0 : q.TotalExperience - _xp;
        _interval?.Add(_phase, now - _last, gained, kills - _kills, deaths - _deaths, retreats - _retreats);
        if (newPick || newGround)
        {
            EndInterval(newPick ? "new-rating" : "changed-ground");
        }

        var previous = _level;
        _level = level;
        _ground = ground;
        _last = now;
        _xp = q.TotalExperience;
        _kills = kills;
        _deaths = deaths;
        _retreats = retreats;
        if (newPick)
        {
            _rating = rating;
        }

        if (first || _stage != stage || newGround)
        {
            _stage = stage;
            Emit("stage", new { cycle = scenario?.Cycle, logic.Status.LastDecision, deaths, retreats, kills, xp = _xp });
        }

        _phase = phase;
        if (newPick && rating is { } report)
        {
            Emit("forecast", new { sheet = new SprintRecord.Embedded(report.SheetJson), pick = new SprintRecord.Embedded(report.PickJson) });
        }

        _interval ??= new HuntInterval(ground, _rating?.Grounds.FirstOrDefault(r => r.Key == ground)?.XpPerHour, now);
        if (gained != 0)
        {
            Emit("experience", new { gained, total = _xp, available = q.AvailableExperience, kills });
        }

        var settings = logic.Options.SettingsLive;
        if (first || _revision != (settings?.Revision ?? 0) || _overlay != (overlay?.Version ?? 0))
        {
            _revision = settings?.Revision ?? 0;
            _overlay = overlay?.Version ?? 0;
            Emit("configuration", new
            {
                build, self.Name, target = SteerRun.Of(logic)?.StopLevel,
                settings = new SprintRecord.Embedded(SteerPicture.SettingsSheet(settings, q.Gender)),
                overlay = overlay is null ? null : new SprintRecord.Embedded(overlay.ToJson()),
            });
        }

        var spent = _xp - q.AvailableExperience;
        ReadWorldChanges(session, scenario?.HistorySchedule);
        var changed = ReadActions(session) || spent > _spent || _book != self.Spellbook.Spells.Count;
        _book = self.Spellbook.Spells.Count;
        _spent = spent;
        var superseded = !first && previous != level && !_ready;
        if (changed || previous != level || first)
        {
            _ready = false;
            _settle = now + 2;
        }

        var quests = timers?.Version ?? 0;
        var reason = first ? "login" : previous != level ? "level" : death ? "death" : retreat ? "retreat"
            : _quests != quests ? "quest" : !_ready && _settle <= now && phase == "hunt" ? "combat-ready" : null;
        _quests = quests;
        if (reason is not null)
        {
            if (reason == "combat-ready")
            {
                _ready = true;
            }

            var args = new SteerSheetArgs(Run: SteerRun.Of(logic));
            var sheets = Sections.ToDictionary(k => k, k => new SprintRecord.Embedded(SteerPicture.Sheet(k, session, timers, args)));
            Emit("snapshot", new { reason, previous, superseded, xp = _xp, spent, deaths, retreats, kills, sheets,
                status = new SprintRecord.Embedded(SteerPicture.Status(new SteerStatusInput(session, logic, _utc, _seq, sprint, build, true, 0, _overlay, null, null, Timers: timers))) });
        }

        _peak = Math.Max(_peak, frameMs);
        if (death || retreat || now >= _next || frameMs >= 500)
        {
            Trace(session, logic, death ? "death" : retreat ? "retreat" : _peak >= 500 ? "stall" : null);
        }
    }

    private void ReadWorldChanges(IGameSessionView session, RespawnSchedule? schedule)
    {
        foreach (var item in _items)
        {
            if (item.Kind is InventoryChangeKind.PropertyChanged or InventoryChangeKind.Reset)
            {
                continue;
            }

            session.State.Objects.TryGet(item.Guid, out var obj);
            Emit("inventory", new { change = item.Kind.ToString(), item.Guid, item.Container, item.FromContainer,
                item.Location, item.FromLocation, name = obj?.Name, wcid = obj?.Weenie.WeenieClassId,
                stack = item.Kind == InventoryChangeKind.StackChanged ? (uint?)item.StackSize : obj?.StackSize,
                value = item.Kind == InventoryChangeKind.StackChanged ? item.Value : obj?.Weenie.Value });
        }

        _items.Clear();
        if (!ReferenceEquals(schedule, _schedule))
        {
            _schedule = schedule;
            _due.Clear();
            _nextSchedule = 0;
        }

        if (schedule is not null)
        {
            foreach (var guid in _seen)
            {
                var index = schedule.SlotOfGuid(guid);
                if (index >= 0 && schedule.IsHunted(index))
                {
                    Emit("sighting", new { guid, index, slot = schedule.Slot(index), due = _due.Remove(index, out var due) ? (double?)due : null });
                }
            }

            if (_now >= _nextSchedule)
            {
                _nextSchedule = _now + 1;
                for (var i = 0; i < schedule.Count; i++)
                {
                    if (schedule.IsHunted(i) && !schedule.IsStanding(i) && schedule.DueAt(i) is var due &&
                        double.IsFinite(due) && (!_due.TryGetValue(i, out var old) || old != due))
                    {
                        _due[i] = due;
                        Emit("scheduled-return", new { index = i, slot = schedule.Slot(i), due, empty = schedule.IsSeenEmpty(i) });
                    }
                }
            }
        }

        _seen.Clear();
    }

    private bool ReadActions(IGameSessionView session)
    {
        var log = session.ActionLog;
        var changed = false;
        var floor = log.Total - log.Count;
        if (_cursor < floor)
        {
            Emit("action-gap", new { missed = floor - _cursor });
            _cursor = floor;
        }

        while (_cursor < log.Total)
        {
            var row = log[(int)(_cursor++ - floor)];
            if (row.Kind == ActionKind.QueryHealth)
            {
                var key = (row.Summary, row.Outcome.Kind.ToString());
                _queries[key] = _queries.GetValueOrDefault(key) + 1;
                continue;
            }

            if (row.Kind is not (ActionKind.CastSpell or ActionKind.Attack or ActionKind.RaiseAttribute or ActionKind.RaiseVital
                or ActionKind.RaiseSkill or ActionKind.TrainSkill or ActionKind.Wield or ActionKind.Unwield or ActionKind.PickUp
                or ActionKind.Drop or ActionKind.Give or ActionKind.Buy or ActionKind.Sell or ActionKind.MoveToPack or ActionKind.Salvage))
            {
                continue;
            }

            var action = new { row.Id, kind = row.Kind.ToString(), row.Summary, result = row.Outcome.Kind.ToString(), row.Outcome.Detail, row.QueuedAt, row.CompletedAt };
            if (row.Kind is ActionKind.CastSpell or ActionKind.Attack)
            {
                _casts.Add(action);
            }
            else
            {
                changed |= row.Outcome.Succeeded && row.Kind is ActionKind.Wield or ActionKind.Unwield or ActionKind.TrainSkill;
                Emit("action", new { action, coin = PurseView.Coin(session.State), session.State.Self.Inventory.Burden });
            }
        }

        return changed;
    }

    private void Trace(IGameSessionView session, AutopilotHostLogic logic, string? trigger)
    {
        var pending = session.Actions.PendingByKind();
        if (trigger is null && _now >= _nextStuck && pending.Any(p => p.OldestSeconds >= 5))
        {
            trigger = "stuck";
            _nextStuck = _now + 15;
        }

        var board = ThreatBoard.For(session);
        var self = session.State.Self;
        var at = self.Position;
        uint? Vital(uint id) => self.Qualities.TryGetVitalLevels(id, out var current, out _) ? current : null;
        var sample = new
        {
            t = _now, utc = _utc, stage = _stage, trigger, frameMs = _peak,
            hp = Vital(1), stamina = Vital(3), mana = Vital(5), cell = at?.CellId,
            x = at?.Origin.X, y = at?.Origin.Y, z = at?.Origin.Z, target = session.Attack.Target,
            board.LastHitBy, damage = board.Window(null, _now, 1), pending, session.Actions.PendingText, logic.Status.LastDecision,
            guard = logic.Scenario?.HistoryGuard is { } g ? new { g.Holding, g.CastRunning, g.Casts, g.Busy, g.Landed, g.RaceLost, g.RaceWhy } : null,
            attackers = Enumerable.Range(0, board.AttackerCount).Select(board.AttackerAt)
                .Where(a => a.LastAttackAt >= _now - 10).Select(a => new { a.Name, a.Wcid, a.Hits, a.Damage }).ToArray(),
            casts = _casts.ToArray(),
            queries = _queries.Select(p => new { p.Key.Target, p.Key.Result, count = p.Value }).ToArray(),
        };
        if (_incidents.Add(_now, sample, trigger is not null) is { } rows)
        {
            Emit("incident", new { incident = _incidents.Number, trigger, rows });
        }

        _casts.Clear();
        _queries.Clear();
        _next = _now + 1;
        _peak = 0;
    }

    private void EndInterval(string why)
    {
        if (_interval is not null)
        {
            Emit("outcome", _interval.Finish(why));
            _interval = null;
        }
    }

    public void Close(string reason)
    {
        if (_interval is not null)
        {
            EndInterval(reason);
            Emit("end", new { reason, xp = _xp, kills = _kills, deaths = _deaths, retreats = _retreats });
            _rating = null;
        }

        if (_guid != 0)
        {
            _inventory?.Dispose();
            _creates?.Dispose();
            _items.Clear();
            _seen.Clear();
            _casts.Clear();
            _queries.Clear();
            _schedule = null;
            _incidents = new();
            _guid = 0;
            _level = 0;
            _peak = _next = _nextStuck = 0;
        }
    }
}
