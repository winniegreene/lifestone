using System.Text.Json;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>Only paired climbs inherit this directory. Game actions still go through the two clients.</summary>
internal static class WrenOffice
{
    internal static readonly string? Folder = Environment.GetEnvironmentVariable("LIFESTONE_WREN_DIR");
    private static readonly string? Run = Environment.GetEnvironmentVariable("LIFESTONE_WREN_RUN");
    private static string FileName(string key) => key is "ready" or "stop" or "caster-pack" or "fire-next" or "workshop-status" ? $"{key}-{Run}" : key;
    internal static bool StopRequested => Folder != null && File.Exists(Path.Combine(Folder, FileName("stop")));
    internal static bool Paired(GameState state) => Folder != null && state.Self.Name == "Qwinnie";

    internal static void Publish(string key, string value)
    {
        if (Folder is null) return;
        var path = Path.Combine(Folder, FileName(key));
        File.WriteAllText(path + ".tmp", value);
        File.Move(path + ".tmp", path, true);
    }

    internal static string? Read(string key)
    {
        if (Folder is null) return null;
        try
        {
            using var stream = File.Open(Path.Combine(Folder, FileName(key)), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (IOException) { return null; }
    }

    internal const double SnapshotIntervalSeconds = 5;
    private static readonly TimeSpan SnapshotMaxAge = TimeSpan.FromSeconds(3 * SnapshotIntervalSeconds);

    internal sealed record WorkshopSnapshot(uint Owner, DateTimeOffset AtUtc, int? Level, string Stage,
        int? Leadership, int? ArmorTinkering, int? WeaponTinkering, int? ItemTinkering, int? MagicItemTinkering,
        int? Casters, int? WorkArmor, string? Job, string? Bags);

    internal static void PublishWorkshop(IGameSessionView session, string stage, string? job)
    {
        if (Folder is null || string.IsNullOrEmpty(Run)) return;

        var state = session.State;
        var self = state.Self;
        if (self.Name != TestAccounts.WrenCharacter || self.Guid == 0) return;

        int? Skill(uint id)
        {
            var entry = session.SkillTable?.Skills.FirstOrDefault(s => s.Id == id);
            return entry is not null && SkillRules.TryCurrent(self.Qualities, id, entry.Formula, entry.MinLevel, out var value)
                ? (int)value : null;
        }

        try
        {
            var complete = self.Inventory.IsKnown && self.Inventory.ListsComplete;
            // Work armor stays in the count while worn. Check its class too, since ACE can reuse a lost item's id.
            bool Held(uint guid, uint wcid) => self.Inventory.Contains(guid) &&
                state.Objects.TryGet(guid, out var item) && item.Weenie.WeenieClassId == wcid;
            var snapshot = new WorkshopSnapshot(self.Guid, session.Clock.Time.GetUtcNow(), self.Qualities.Level is > 0 ? self.Qualities.Level : null, stage,
                Skill(WrenScenario.Leadership), Skill(WrenScenario.Armor), Skill(WrenScenario.Weapon),
                Skill(WrenScenario.Item), Skill(WrenScenario.MagicItem),
                complete ? WrenCasters.Roster().Where(c => Held(c.Id, c.Wcid)).DistinctBy(c => c.Id).Count() : null,
                complete ? WrenArmor.Roster().Where(p => Held(p.Id, p.Wcid)).DistinctBy(p => p.Id).Count() : null,
                job, complete ? WrenWorkshop.Manifest(WrenWorkshop.Stock(state)) : null);
            Publish("workshop-status", JsonSerializer.Serialize(snapshot));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // The optional display ages out if its next snapshot cannot be published.
        }
    }

    internal static WorkshopSnapshot? ReadWorkshop(GameState state, DateTimeOffset utc)
    {
        if (!Paired(state) || string.IsNullOrEmpty(Run)) return null;
        try
        {
            if (!uint.TryParse(Read("ready"), out var ready) || !Verified(state, ready) ||
                Read("workshop-status") is not { } text)
                return null;

            var snapshot = JsonSerializer.Deserialize<WorkshopSnapshot>(text);
            return snapshot is not null && IsCurrent(snapshot, ready, utc) ? snapshot : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    internal static bool IsCurrent(WorkshopSnapshot snapshot, uint ready, DateTimeOffset utc) =>
        ready != 0 && snapshot.Owner == ready && snapshot.AtUtc <= utc && utc - snapshot.AtUtc <= SnapshotMaxAge;

    internal static string? JobFor(string? job, uint owner) =>
        job?.Split(' ') is [var player, var target, var mode] && uint.TryParse(player, out var guid) && guid != 0 &&
        guid == owner && uint.TryParse(target, out var item) && item != 0 ? mode : null;

    internal static int CountBags(IEnumerable<uint> held, uint material, string? inventory)
    {
        var full = held.ToHashSet();
        if (inventory != null)
        {
            foreach (var row in inventory.Split('\n'))
            {
                if (row.Split(' ') is [var type, var id] && uint.TryParse(type, out var kind) && kind == material &&
                    uint.TryParse(id, out var guid) && guid != 0) full.Add(guid);
            }
        }
        return full.Count;
    }

    internal static bool Verified(GameState state, uint wren) =>
        wren != 0 && state.Allegiance is { } tree && tree.MonarchId == wren &&
        tree.PatronOf(state.Self.Guid) is { Name: TestAccounts.WrenCharacter } patron && patron.Guid == wren;
}

internal sealed class WrenOath
{
    private double _refresh, _retry;
    private GameState? _state;
    private bool _verified;

    internal bool Ready(IGameSessionView session, ILogSink log)
    {
        var state = session.State;
        if (!WrenOffice.Paired(state)) return true;
        if (state != _state)
        {
            _state = state;
            _refresh = _retry = 0;
            _verified = false;
        }
        if (_verified) return true;
        var now = session.Clock.Now;
        if (now < _refresh) return false;
        _refresh = now + 2;
        session.Actions.RequestAllegianceUpdate(true);
        if (!uint.TryParse(WrenOffice.Read("ready"), out var wren) || wren == 0) return false;
        if (WrenOffice.Verified(state, wren))
        {
            _verified = true;
            log.Info("wren", "Qwinnie verified Wren as her patron and monarch");
            return true;
        }
        if (now < _retry) return false;
        if (state.Allegiance?.PatronOf(state.Self.Guid) is not null)
        {
            log.Warn("wren", "another patron is recorded, waiting without breaking the oath");
            return false;
        }
        if (!state.Objects.TryGet(wren, out var target) || target.Name != TestAccounts.WrenCharacter)
        {
            log.Info("wren", "waiting for Wren to come into view");
            return false;
        }

        session.Actions.SwearAllegiance(wren);
        _retry = now + 30; // ACE Player_Allegiance.SwearAllegiance confirmation lifetime
        log.Info("wren", "oath requested, waiting for the allegiance profile");
        return false;
    }
}
