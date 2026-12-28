using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Credentials;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>The host's shared records for a paired climb.</summary>
public interface IWrenOfficeStorage
{
    bool HasRun { get; }
    bool Exists(string key);
    string? Read(string key);
    void Publish(string key, string value);
}

/// <summary>Coordinates a paired climb through records supplied by its hosts.</summary>
public static class WrenOffice
{
    private static IWrenOfficeStorage? _storage;

    /// <summary>Supplies the paired climb's storage at host startup, or detaches it when the host stops.</summary>
    public static void Supply(IWrenOfficeStorage? storage) => _storage = storage;

    internal static bool Enabled => _storage is not null;
    internal static bool StopRequested => _storage?.Exists("stop") == true;
    internal static bool Paired(GameState state) => Enabled && state.Self.Name == "Qwinnie";

    internal static void Publish(string key, string value) => _storage?.Publish(key, value);
    internal static string? Read(string key) => _storage?.Read(key);
    internal static bool Exists(string key) => _storage?.Exists(key) == true;

    internal const double SnapshotIntervalSeconds = 5;
    private static readonly TimeSpan SnapshotMaxAge = TimeSpan.FromSeconds(3 * SnapshotIntervalSeconds);

    internal sealed record WorkshopSnapshot(uint Owner, DateTimeOffset AtUtc, int? Level, string Stage,
        int? Leadership, int? ArmorTinkering, int? WeaponTinkering, int? ItemTinkering, int? MagicItemTinkering,
        int? Casters, int? WorkArmor, string? Job, string? Bags);

    internal static int? Skill(IGameSessionView session, uint id)
    {
        var entry = session.SkillTable?.Skills.FirstOrDefault(s => s.Id == id);
        return entry is not null && SkillRules.TryCurrent(session.State.Self.Qualities, id, entry.Formula, entry.MinLevel, out var value)
            ? (int)value : null;
    }

    internal static void PublishWorkshop(IGameSessionView session, string stage, string? job)
    {
        if (_storage?.HasRun != true) return;

        var state = session.State;
        var self = state.Self;
        if (self.Name != TestAccounts.WrenCharacter || self.Guid == 0) return;

        try
        {
            var complete = self.Inventory.IsKnown && self.Inventory.ListsComplete;
            // Work armor stays in the count while worn. Check its class too, since ACE can reuse a lost item's id.
            bool Held(uint guid, uint wcid) => self.Inventory.Contains(guid) &&
                state.Objects.TryGet(guid, out var item) && item.Weenie.WeenieClassId == wcid;
            var snapshot = new WorkshopSnapshot(self.Guid, session.Clock.Time.GetUtcNow(), self.Qualities.Level is > 0 ? self.Qualities.Level : null, stage,
                Skill(session, WrenScenario.Leadership), Skill(session, WrenScenario.Armor), Skill(session, WrenScenario.Weapon),
                Skill(session, WrenScenario.Item), Skill(session, WrenScenario.MagicItem),
                complete ? WrenCasters.Roster().Where(c => Held(c.Id, c.Wcid)).DistinctBy(c => c.Id).Count() : null,
                complete ? WrenArmor.Roster().Where(p => Held(p.Id, p.Wcid)).DistinctBy(p => p.Id).Count() : null,
                job, complete ? WrenWorkshop.Manifest(WrenWorkshop.Stock(state)) : null);
            Publish("workshop-status", JsonSerializer.Serialize(snapshot));
            Publish("workshop-sheet", Autopilot.Steer.SteerPicture.WrenSheet(session, snapshot.AtUtc));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // The optional display ages out if its next snapshot cannot be published.
        }
    }

    internal static WorkshopSnapshot? ReadWorkshop(GameState state, DateTimeOffset utc)
    {
        if (!Paired(state) || _storage?.HasRun != true) return null;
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

    // Earlier manifests only named material and GUID. They can prove ownership,
    // but cannot fill a particular quality quota until Wren refreshes her inventory.
    internal static IEnumerable<uint> BagIds(uint material, string? inventory, SalvageBand band = default)
    {
        if (inventory == null) yield break;
        foreach (var row in inventory.Split('\n'))
        {
            var fields = row.Split(' ');
            if (fields.Length is not (2 or 3) || !uint.TryParse(fields[0], out var kind) || kind != material ||
                !uint.TryParse(fields[1], out var guid) || guid == 0) continue;
            float? work = fields.Length == 3 && float.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var wm) ? wm : null;
            if (band.MatchesBag(work)) yield return guid;
        }
    }

    internal static int CountBags(IEnumerable<uint> held, uint material, string? inventory, SalvageBand band = default) =>
        held.Union(BagIds(material, inventory, band)).Count();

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
