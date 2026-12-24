using System.Runtime.CompilerServices;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Housing;

/// <summary>One item last seen in a villa chest.</summary>
/// <param name="Guid">The item.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Name">Its name.</param>
/// <param name="Stack">Its stack size (1 for a single item).</param>
/// <param name="ItemType">Its ItemType bits as the chest's view gave them; 0 when unknown.</param>
public readonly record struct ChestThing(uint Guid, uint Wcid, string Name, int Stack, uint ItemType = 0)
{
    /// <summary>Usable item slots of a pack seen in this chest. The pack itself uses a separate slot.</summary>
    public int PackSlots { get; init; }
}

/// <summary>A chest's contents as last seen, with the time.</summary>
/// <param name="SeenUtc">When it was last seen, or null when no time was kept.</param>
/// <param name="Things">Its contents then.</param>
public sealed record ChestView(DateTimeOffset? SeenUtc, IReadOnlyList<ChestThing> Things);

/// <summary>
/// What the villa's chests held: a chest's contents are read only with it open (GameEvent 0x0196), so the storage trip writes each chest it opens, each move into it and each take-back here. This session's views answer
/// <see cref="Read"/> and <see cref="Holding"/>, which the storage rules decide by; an unseen chest is <see cref="Read"/> false, and the fetch rule looks in it (<see cref="StorageRule.FetchDue"/>). The views an earlier session
/// left in the checkpoint come back as <see cref="Earlier"/>, for planning only. An open this session replaces them. The live picture's <c>house</c> sheet reads both (docs/session.md section 117).
/// </summary>
public sealed class VillaChestMemory
{
    private static readonly ConditionalWeakTable<GameState, VillaChestMemory> PerSession = new();

    private readonly Dictionary<uint, List<ChestThing>> _chests = [];
    private readonly Dictionary<uint, double> _seenAt = [];
    private readonly Dictionary<uint, ChestView> _earlier = [];

    /// <summary>The memory of the session behind <paramref name="state"/>.</summary>
    /// <param name="state">The session's read model.</param>
    public static VillaChestMemory For(GameState state) => PerSession.GetOrCreateValue(state ?? throw new ArgumentNullException(nameof(state)));

    /// <summary>True when this session saw <paramref name="chest"/> open.</summary>
    /// <param name="chest">The chest's guid.</param>
    public bool Read(uint chest) => _chests.ContainsKey(chest);

    /// <summary>What <paramref name="chest"/> held when this session last saw it (empty when unseen this session).</summary>
    /// <param name="chest">The chest's guid.</param>
    public IReadOnlyList<ChestThing> Holding(uint chest) => _chests.TryGetValue(chest, out var things) ? things : [];

    /// <summary>When this session last saw <paramref name="chest"/> open (session-clock seconds), or NaN: unseen, or written with no time.</summary>
    /// <param name="chest">The chest's guid.</param>
    public double SeenAt(uint chest) => _seenAt.GetValueOrDefault(chest, double.NaN);

    /// <summary>What an earlier session last saw in <paramref name="chest"/>, or null: none carried, or this session has seen it.</summary>
    /// <param name="chest">The chest's guid.</param>
    public ChestView? Earlier(uint chest) => _earlier.GetValueOrDefault(chest);

    /// <summary>Use a complete checkpoint to avoid a fruitless trip. Only a live view authorizes a move.</summary>
    internal IReadOnlyList<ChestThing>? Last(uint chest) => Read(chest) ? Holding(chest) : Earlier(chest)?.Things;

    internal int? Used(VillaHouse? house, bool liveOnly = false)
    {
        if (house is null || house.Chests.Count == 0) return null;
        var used = 0;
        foreach (var chest in house.Chests)
        {
            if (liveOnly && !Read(chest.Guid) || Last(chest.Guid) is null) return null;
            used += Occupied(chest.Guid);
        }
        return used;
    }

    internal int Occupied(uint chest) => (Last(chest) ?? []).Count(t => t.PackSlots == 0);

    internal int Capacity(uint chest) => VillaFacts.ChestItems + (Last(chest) ?? []).Sum(t => t.PackSlots);

    internal int Capacity(VillaHouse? house) => house?.Chests.Sum(ch => Capacity(ch.Guid)) ?? 0;

    internal bool NeedsPack(uint chest) => (Last(chest) ?? []).All(t => t.PackSlots == 0);

    /// <summary>Every thing the chests were last seen to hold: this session's view of a chest, else an earlier session's.</summary>
    public IEnumerable<ChestThing> Everything() => _chests.Values.SelectMany(t => t).Concat(_earlier.Values.SelectMany(v => v.Things));

    /// <summary>Carries an earlier session's view of <paramref name="chest"/>; false, and nothing kept, when this session has seen it.</summary>
    /// <param name="chest">The chest's guid.</param>
    /// <param name="view">That session's view.</param>
    public bool Recall(uint chest, ChestView view)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (Read(chest))
        {
            return false;
        }

        _earlier[chest] = view;
        return true;
    }

    /// <summary>Every chest's last view, by guid: this session's, with <paramref name="utcOf"/> turning its session-clock seconds into a time, else an earlier session's.</summary>
    /// <param name="utcOf">The time of a session-clock second.</param>
    public IReadOnlyList<(uint Chest, ChestView View)> Views(Func<double, DateTimeOffset> utcOf)
    {
        ArgumentNullException.ThrowIfNull(utcOf);
        var views = _chests.Select(c => (c.Key, new ChestView(double.IsNaN(SeenAt(c.Key)) ? null : utcOf(SeenAt(c.Key)), [.. c.Value])));
        return [.. views.Concat(_earlier.Select(e => (e.Key, e.Value))).OrderBy(v => v.Key)];
    }

    /// <summary>Sets what <paramref name="chest"/> holds, as its open view lists it.</summary>
    /// <param name="chest">The chest's guid.</param>
    /// <param name="things">Its contents.</param>
    /// <param name="at">The session-clock seconds of the read; NaN for none.</param>
    public void Saw(uint chest, IEnumerable<ChestThing> things, double at = double.NaN)
    {
        _chests[chest] = [.. things ?? throw new ArgumentNullException(nameof(things))];
        _earlier.Remove(chest);
        Seen(chest, at);
    }

    /// <summary>Adds <paramref name="thing"/> to <paramref name="chest"/> (a move into it).</summary>
    /// <param name="chest">The chest's guid.</param>
    /// <param name="thing">The item.</param>
    /// <param name="at">The session-clock seconds of the move; NaN for none.</param>
    public void Stored(uint chest, ChestThing thing, double at = double.NaN)
    {
        if (!_chests.TryGetValue(chest, out var things))
        {
            _chests[chest] = things = [];
            _earlier.Remove(chest);
        }

        things.RemoveAll(t => t.Guid == thing.Guid);
        things.Add(thing);
        Seen(chest, at);
    }

    /// <summary>Takes <paramref name="item"/> out of <paramref name="chest"/> (a take-back).</summary>
    /// <param name="chest">The chest's guid.</param>
    /// <param name="item">The item's guid.</param>
    /// <param name="at">The session-clock seconds of the take-back; NaN for none.</param>
    public void Took(uint chest, uint item, double at = double.NaN)
    {
        if (_chests.TryGetValue(chest, out var things))
        {
            things.RemoveAll(t => t.Guid == item);
            Seen(chest, at);
        }
    }

    private void Seen(uint chest, double at)
    {
        if (!double.IsNaN(at))
        {
            _seenAt[chest] = at;
        }
    }
}
