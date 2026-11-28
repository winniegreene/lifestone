namespace Lifestone.Client.Session.Grounds.Maps;

/// <summary>
/// The world's events as a route goes (docs/dungeon-fit.md, "Routes"): which are on at each step, and so whose generators' spawns stand there. A generator with a GeneratorEvent runs only while its event is started
/// (ACE WorldObject_Generators.cs CheckEventStatus); when the event stops, DisableGenerator applies its GeneratorEndDestructionType: Destroy or Kill removes its spawns, Nothing leaves them standing
/// (ProcessGeneratorDestructionDirective). A generator with no event, or with one the event table does not hold (CheckEventStatus returns early), always runs.
/// </summary>
public sealed class RouteEvents
{
    /// <summary>ACE GameEventState On (ACE.Entity/Enum/GameEventState.cs): started; Disabled 2 refuses StartEvent and StopEvent (EventManager.StartEvent).</summary>
    public const int StateOn = 4, StateDisabled = 2;

    /// <summary>ACE GeneratorDestruct Destroy and Kill (ACE.Entity/Enum/GeneratorDestruct.cs): what removes a stopped generator's spawns.</summary>
    public const int DestructDestroy = 2, DestructKill = 3;

    private readonly Dictionary<string, int> _table;
    private readonly HashSet<string> _on = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _ever = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The events at world start.</summary>
    /// <param name="table">The event table: each event's name and its state at world start.</param>
    public RouteEvents(IReadOnlyDictionary<string, int> table)
    {
        ArgumentNullException.ThrowIfNull(table);
        _table = new Dictionary<string, int>(table, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, state) in _table.Where(e => e.Value == StateOn))
        {
            _on.Add(name);
            _ever.Add(name);
        }
    }

    /// <summary>The events on now, by name.</summary>
    public IReadOnlyList<string> On => [.. _on.Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether the event table holds <paramref name="name"/>.</summary>
    public bool Known(string name) => _table.ContainsKey(name);

    /// <summary>Whether <paramref name="name"/> is on now.</summary>
    public bool IsOn(string name) => _on.Contains(name);

    /// <summary>StartEvent (emote action 23); false when the table does not hold it or holds it disabled, as ACE refuses it.</summary>
    public bool Start(string name)
    {
        if (!_table.TryGetValue(name, out var state) || state == StateDisabled)
        {
            return false;
        }

        _on.Add(name);
        _ever.Add(name);
        return true;
    }

    /// <summary>StopEvent (emote action 24); false when the table does not hold it or holds it disabled.</summary>
    public bool Stop(string name)
    {
        if (!_table.TryGetValue(name, out var state) || state == StateDisabled)
        {
            return false;
        }

        _on.Remove(name);
        return true;
    }

    /// <summary>Whether a generator's spawns stand now.</summary>
    /// <param name="generatorEvent">Its PropertyString GeneratorEvent 34, or null.</param>
    /// <param name="endDestruction">Its PropertyInt GeneratorEndDestructionType 145, or null.</param>
    public bool Stands(string? generatorEvent, int? endDestruction) =>
        string.IsNullOrEmpty(generatorEvent) || !Known(generatorEvent) || _on.Contains(generatorEvent) || (_ever.Contains(generatorEvent) && endDestruction is not (DestructDestroy or DestructKill));

    /// <summary>The generators whose spawns do not stand now, by guid.</summary>
    /// <param name="generators">Each generator's guid, event and end destruction.</param>
    public IReadOnlySet<uint> Absent(IEnumerable<(uint Guid, string? Event, int? EndDestruction)> generators)
    {
        ArgumentNullException.ThrowIfNull(generators);
        return generators.Where(g => !Stands(g.Event, g.EndDestruction)).Select(g => g.Guid).ToHashSet();
    }
}
