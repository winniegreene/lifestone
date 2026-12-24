using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;

namespace Lifestone.Client.Session.Quartermaster;

/// <summary>Per-session transitions. The ordinary run log is the durable record, including late corrections.</summary>
internal sealed class SalvageLedger
{
    private sealed record Entry(uint Corpse, uint Material, float Work, string Status, string Reason);
    private readonly Dictionary<uint, Entry> _items = [];
    private readonly Dictionary<uint, HashSet<uint>> _pending = [];

    internal (int Missed, int Retained, int Queued, Dictionary<uint, int> SalvagedByMaterial) Counts()
    {
        var missed = 0;
        var retained = 0;
        var queued = 0;
        var salvaged = new Dictionary<uint, int>();
        foreach (var entry in _items.Values)
        {
            switch (entry.Status)
            {
                case "missed": missed++; break;
                case "retained": retained++; break;
                case "collected":
                case "queued": queued++; break;
                case "salvaged": salvaged[entry.Material] = salvaged.GetValueOrDefault(entry.Material) + 1; break;
            }
        }

        return (missed, retained, queued, salvaged);
    }

    internal int SalvagedIn(uint material, SalvageBand band) => _items.Values.Count(e =>
        e.Status == "salvaged" && e.Material == material && band.MatchesBag(e.Work));

    internal bool Tracking(uint guid) => _items.ContainsKey(guid);

    internal void Plan(GameState state, uint corpse, IReadOnlyList<MageLootItem> items, IReadOnlyList<uint> kept, Action<string> log)
    {
        var goals = SalvageGoals.For(state);
        if (!goals.Acting)
        {
            return;
        }

        foreach (var item in items)
        {
            if (item.Held || !state.Objects.TryGet(item.Guid, out var o) || !goals.TakesHeld(state, o))
            {
                continue;
            }

            Observe(item.Guid, corpse, o, log);
            if (kept.Contains(item.Guid))
            {
                if (!_pending.TryGetValue(corpse, out var pending))
                {
                    _pending[corpse] = pending = [];
                }

                pending.Add(item.Guid);
                Record(item.Guid, "planned", "take", log);
            }
            else
            {
                Record(item.Guid, "missed", item.Salvage == SalvageMode.On ? "loot-plan" : "no-ust", log);
            }
        }
    }

    internal void Close(uint corpse, string reason, Action<string> log)
    {
        if (_pending.Remove(corpse, out var pending))
        {
            foreach (var guid in pending)
            {
                if (_items[guid].Status == "planned")
                {
                    Record(guid, "missed", reason, log);
                }
            }
        }
    }

    private void Observe(uint guid, uint corpse, WorldObject o, Action<string> log)
    {
        if (_items.TryAdd(guid, new(corpse, SalvageRules.MaterialOf(o), o.Weenie.Workmanship ?? 0, "", "")))
        {
            Record(guid, "eligible", corpse == 0 ? "pack" : "corpse", log);
        }
    }

    internal void PickedUp(GameState state, uint guid, Action<string> log)
    {
        var goals = SalvageGoals.For(state);
        if (goals.Acting && state.Objects.TryGet(guid, out var o) && goals.TakesHeld(state, o))
        {
            Observe(guid, 0, o, log);
        }

        if (_items.ContainsKey(guid))
        {
            goals.ReadAt = double.NegativeInfinity;
            Record(guid, "collected", "pickup", log);
        }
    }

    internal void Held(uint guid, WorldObject item, string rule, Action<string> log)
    {
        Observe(guid, 0, item, log);
        Record(guid, rule == SalvageGoals.HeldRow ? "queued" : "retained", rule, log);
    }

    internal void Record(uint guid, string status, string reason, Action<string> log)
    {
        if (!_items.TryGetValue(guid, out var entry) || (status == entry.Status && reason == entry.Reason)
            || (entry.Status == "dropped" && status is "salvaged" or "unconfirmed"))
        {
            return;
        }

        _items[guid] = entry with { Status = status, Reason = reason };
        log(FormattableString.Invariant($"salvage-ledger item=0x{guid:X8} corpse=0x{entry.Corpse:X8} material={entry.Material} work={entry.Work:0.###} status={status} reason={reason}"));
    }
}
