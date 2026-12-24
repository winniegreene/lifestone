using System.Text.Json.Nodes;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Grounds;

// One publication point for profiles, routes and the facts read from those profiles.
// Readers that already have a map or a route can finish using it.
internal sealed class GroundLibrary(IReadOnlyList<GeneratedGroundFiles> files)
{
    // Indexes belong to a catalog generation. Let them go with their old maps.
    internal sealed class Index<T>(Func<Snapshot, T> build)
    {
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Snapshot, Lazy<T>> _values = new();
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<Snapshot, Lazy<T>>.CreateValueCallback _create =
            snapshot => new Lazy<T>(() => build(snapshot));
        internal T Value => _values.GetValue(GeneratedGrounds.Library.Active, _create).Value;
    }

    internal sealed class Snapshot
    {
        internal Snapshot(IReadOnlyList<GeneratedGroundFiles> files, Snapshot? previous = null)
        {
            Files = files.ToArray();
            var travel = TravelRoutes.ResourceText() ?? throw new FileNotFoundException(TravelRoutes.FileName);
            Generated = GeneratedGrounds.ReadFiles(Files, GroundCatalog.EmbeddedKeys(), travel);
            Routes = TravelRoutes.Parse(TravelRoutes.FileName, Generated.TravelJson ?? travel);
            var old = previous?.Generated.Grounds.ToDictionary(g => g.Key);
            var generated = Generated.Grounds.Select(g => old?.GetValueOrDefault(g.Key) is { } prior &&
                prior.ProfileVersion == g.ProfileVersion && prior.ProofPlateCrossings.SequenceEqual(g.ProofPlateCrossings) &&
                prior.ProofRecallPlates.SequenceEqual(g.ProofRecallPlates) ? prior : g).ToArray();
            Generated = Generated with { Grounds = generated };
            Grounds = GroundCatalog.Embedded.Concat(generated).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
            Keys = Grounds.Select(g => g.Key).ToHashSet(StringComparer.Ordinal);
            Creatures = CreatureFacts.Of(Grounds);
            Drain = DrainResist.Recorded(Grounds);
        }

        internal IReadOnlyList<GeneratedGroundFiles> Files { get; }
        internal GeneratedGrounds.Read Generated { get; }
        internal TravelRoutes Routes { get; }
        internal IReadOnlyList<HuntingGround> Grounds { get; }
        internal IReadOnlySet<string> Keys { get; }
        internal CreatureFacts Creatures { get; }
        internal IReadOnlyDictionary<uint, double> Drain { get; }
    }

    internal sealed record Change(Snapshot Before, Snapshot After, IReadOnlyList<string> Added, IReadOnlyList<string> Updated);

    private Snapshot _active = new(files);
    internal Snapshot Active => Volatile.Read(ref _active);

    internal Change? Prepare(IReadOnlyList<GeneratedGroundFiles> files)
    {
        var active = Active;
        if (active.Files.SequenceEqual(files))
        {
            return null;
        }

        var before = ByKey(active.Files);
        var after = ByKey(files);
        foreach (var key in before.Keys.Except(after.Keys))
        {
            if (!active.Generated.Refused.ContainsKey(key))
            {
                throw new InvalidDataException($"{key} disappeared. Restore the folder or restart to remove it.");
            }
        }

        var changed = files.Where(f => before.GetValueOrDefault(f.Key) != f).ToList();
        if (changed.Count == 0)
        {
            return null;
        }

        foreach (var file in changed)
        {
            if (before.TryGetValue(file.Key, out var prior) && (prior.Profile is null) != (file.Profile is null))
            {
                throw new InvalidDataException($"{file.Key} changed between a ground and a quest place. Check its profile before restarting.");
            }

            CheckPair(file);
        }

        Snapshot next;
        try
        {
            next = new Snapshot(files, active);
        }
        catch (NullReferenceException e)
        {
            // The legacy overlay readers assume required entries are present.
            throw new InvalidDataException($"Incomplete ground or route data in {string.Join(", ", changed.Select(f => f.Key))}.", e);
        }

        foreach (var (key, reason) in next.Generated.Refused)
        {
            if (before.GetValueOrDefault(key) != after[key] || !active.Generated.Refused.ContainsKey(key))
            {
                throw new InvalidDataException($"{key}: {reason}");
            }
        }

        // An added place may make a previously disconnected route usable too.
        foreach (var file in files.Where(f => active.Generated.Refused.ContainsKey(f.Key) && !next.Generated.Refused.ContainsKey(f.Key) && !changed.Contains(f)))
        {
            CheckPair(file);
            changed.Add(file);
        }

        CheckSharedRoutes(next, changed);
        var added = changed.Where(f => !before.ContainsKey(f.Key) || active.Generated.Refused.ContainsKey(f.Key)).Select(f => f.Key).ToArray();
        var updated = changed.Select(f => f.Key).Except(added).ToArray();
        return new Change(active, next, added, updated);
    }

    private static Dictionary<string, GeneratedGroundFiles> ByKey(IEnumerable<GeneratedGroundFiles> files)
    {
        var result = new Dictionary<string, GeneratedGroundFiles>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            if (!result.TryAdd(file.Key, file))
            {
                throw new InvalidDataException($"Multiple folders claim {file.Key}. Keep one complete set of files.");
            }
        }

        return result;
    }

    // The startup merger keeps the first definition of a shared key. A live edit must
    // neither be silently ignored nor displace a different definition another trip uses.
    private static void CheckSharedRoutes(Snapshot next, List<GeneratedGroundFiles> changed)
    {
        var definitions = new Dictionary<(string List, string Key), JsonNode>();
        void Add(string folder, string text, bool check)
        {
            var overlay = JsonNode.Parse(text)?.AsObject() ?? throw new InvalidDataException($"{folder}: empty overlay.");
            foreach (var list in new[] { "places", "edges", "ways_home" })
            {
                foreach (var item in overlay[list]?.AsArray() ?? [])
                {
                    var key = item?["key"]?.GetValue<string>() ?? throw new InvalidDataException($"{folder}: missing {list} key.");
                    if (!definitions.TryAdd((list, key), item!) && check && !JsonNode.DeepEquals(definitions[(list, key)], item))
                    {
                        throw new InvalidDataException($"{folder}: conflicting {list} definition for {key}. Rebuild the shared paths together.");
                    }
                }
            }
        }

        Add(TravelRoutes.FileName, TravelRoutes.ResourceText()!, false);
        foreach (var file in next.Files.Except(changed).Where(f => !next.Generated.Refused.ContainsKey(f.Key)))
        {
            Add(file.Key, file.Travel!, false);
        }

        foreach (var file in changed)
        {
            Add(file.Key, file.Travel!, true);
        }
    }

    private static void CheckPair(GeneratedGroundFiles file)
    {
        var key = file.Key;
        if (file.Travel is null || file.Proof is null)
        {
            throw new InvalidDataException($"{key} needs both its travel overlay and walk proof.");
        }

        JsonNode? proof;
        try
        {
            proof = JsonNode.Parse(file.Proof);
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new InvalidDataException($"{key}: invalid walk proof. {e.Message}", e);
        }

        if (proof?["key"]?.GetValue<string>() != key || proof["refusals"] is not JsonArray { Count: 0 } ||
            proof["way_in_passed"]?.GetValue<bool>() != true || file.Profile is not null && proof["walk_passed"]?.GetValue<bool>() != true)
        {
            throw new InvalidDataException($"{key} needs a successful walk proof for this folder.");
        }

        if (proof["travel_sha256"]?.GetValue<string>() != GeneratedGrounds.Sha256(file.Travel))
        {
            throw new InvalidDataException($"{key} needs a new walk proof for this exact travel overlay.");
        }
    }

    internal bool Publish(Change change) =>
        ReferenceEquals(Interlocked.CompareExchange(ref _active, change.After, change.Before), change.Before);
}
