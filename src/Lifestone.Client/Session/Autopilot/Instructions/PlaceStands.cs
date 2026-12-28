using System.Globalization;
using System.Numerics;
using System.Text;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Autopilot.Instructions;

/// <summary>
/// M7 S5 (decisions E6, E8): where an order can stand to act: a target (an NPC or object a catalog quest step names) or a vendor (the ground profiles' vendors and town stock, the scrivener catalog), each with its cell, point and
/// travel place and a travel place by key. Built once per catalog on first use.
/// <list type="bullet">
/// <item>A target's key is the slug of its name (<see cref="Slug"/>), from the go, use and give steps of every catalog quest (<see cref="QuestCatalog.All"/>); two weenies of one name carry their weenie (<c>surface-4966</c>). Its stand is the
/// first catalog go step that walks to it (its place, cell and point), else the go step before the first use or give that names it; its place is the travel place holding the stand's landblock (<see cref="TravelRoutes.PlaceAt"/>).
/// A target whose stand is in no place, or that no go step reaches, is <c>no-route:&lt;key&gt;</c> (<see cref="TargetRefusal"/>).</item>
/// <item>A vendor's key is <c>&lt;place&gt;.&lt;name slug&gt;</c>: the travel place of his stand, else (a stand in no place) the slug of his town. The sources, in this order: every ground profile's <c>vendors</c>, then every profile's
/// <c>town_stock</c>, then the scrivener catalog's scriveners (<see cref="ScrivenerCatalog.VendorsIn"/>, town by town) and its scarab sellers. One entry per world instance (his guid); a vendor two profiles list sells the union of their
/// wares. His stand is the profile's stop cell, and the stop point else his own point, and it carries his guid. Any other ware is no catalog fact (<c>TODO(m7-vendor-facts)</c>): stock and price are read only at the counter.</item>
/// <item>A vendor behind a door that opens only by its lever (<see cref="LeverDoors"/>) is no seller of any ware, and naming him is <c>lever-door:&lt;door&gt;</c> (<see cref="VendorRefusal"/>).</item>
/// </list>
/// Holtburg's scriveners stand in landblock 0xA9B3, which no travel place holds: they are <c>no-route</c>, and the travel file is not edited in S5 (decision E8, <c>TODO(m7-place-a9b3)</c>).
/// </summary>
public static class PlaceStands
{
    /// <summary>The longest key an argument of type <see cref="ArgType.Key"/> takes (<see cref="InstructionKinds.IsKey"/>).</summary>
    public const int KeyMax = 64;

    private static readonly GroundLibrary.Index<Index> Built = new(Build);

    /// <summary>Every target a catalog quest step names (go, use, give), routed or not, in the catalog's order.</summary>
    public static IReadOnlyList<TargetListing> Targets => Built.Value.TargetList;

    /// <summary>Every catalog vendor, routed or not, in the sources' order (see the class).</summary>
    public static IReadOnlyList<VendorListing> Vendors => Built.Value.VendorList;

    /// <summary>The stand of the target whose key is <paramref name="key"/>, or null (no such target, or it stands in no travel place: <see cref="TargetRefusal"/> says which).</summary>
    /// <param name="key">The target's key (a slug of its name).</param>
    public static Stand? Target(string key) => Built.Value.Targets.GetValueOrDefault(key ?? string.Empty)?.Stand;

    /// <summary>
    /// The stand of the vendor whose key is <paramref name="key"/> (<c>&lt;place&gt;.&lt;name slug&gt;</c>), or null (no such vendor, or he stands in no travel place: <see cref="VendorRefusal"/> says which). A vendor behind a lever door
    /// has a stand, and <see cref="VendorRefusal"/> refuses him.
    /// </summary>
    /// <param name="key">The vendor's key.</param>
    public static Stand? Vendor(string key) => Built.Value.Vendors.GetValueOrDefault(key ?? string.Empty)?.Stand;

    /// <summary>
    /// The stands of every catalog vendor she can reach that sells weenie <paramref name="wcid"/>: in a travel place, and not behind a door that opens only by its lever (<see cref="LeverDoors"/>; such a vendor is
    /// <see cref="VendorRefusal"/>'s <c>lever-door:&lt;key&gt;</c>). Those in the places of <paramref name="first"/> come first, in its order, then the rest, each group in the sources' order.
    /// </summary>
    /// <param name="wcid">The ware's weenie class.</param>
    /// <param name="first">
    /// The places whose sellers come first: at a take, her run's ground's home and where she stands (<see cref="Kinds.Go.SellerOrder"/>). Null for the catalog-only check, which knows no run and puts the travel file's start first.
    /// </param>
    public static IEnumerable<Stand> VendorsSelling(uint wcid, IReadOnlyList<string?>? first = null)
    {
        if (!Built.Value.Sellers.TryGetValue(wcid, out var sellers))
        {
            return [];
        }

        IReadOnlyList<string?> order = first ?? [Built.Value.Start];
        return sellers.OrderBy(s => Rank(order, s.PlaceKey)); // OrderBy is stable: the sources' order within each group
    }

    /// <summary>The catalog vendor whose key is <paramref name="key"/>, routed or not, or null.</summary>
    /// <param name="key">The vendor's key.</param>
    public static VendorListing? FindVendor(string key) => Built.Value.Vendors.GetValueOrDefault(key ?? string.Empty);

    /// <summary>Every catalog vendor that lists weenie <paramref name="wcid"/>, routed or not, in the sources' order (the refusals name an unrouted one).</summary>
    /// <param name="wcid">The ware's weenie class.</param>
    public static IReadOnlyList<VendorListing> ListedBy(uint wcid) => Built.Value.Listed.TryGetValue(wcid, out var list) ? list : [];

    /// <summary>The travel place whose key is <paramref name="key"/>, or null.</summary>
    /// <param name="key">The place's key.</param>
    public static TravelPlace? Place(string key)
    {
        foreach (var place in TravelRoutes.Default.Places)
        {
            if (string.Equals(place.Key, key, StringComparison.Ordinal))
            {
                return place;
            }
        }

        return null;
    }

    /// <summary>Why the target <paramref name="key"/> has no stand (<c>unknown-target</c>, <c>no-route:&lt;key&gt;</c>), or null when it has one.</summary>
    /// <param name="key">The target's key.</param>
    public static InstructionBind? TargetRefusal(string key)
    {
        if (Built.Value.Targets.GetValueOrDefault(key ?? string.Empty) is not { } entry)
        {
            return new InstructionBind(null, "unknown-target", $"'{key}' is no target a catalog quest step names (catalog kind=targets lists them)");
        }

        return entry.PlaceKey is not null ? null : new InstructionBind(null, "no-route:" + entry.Key, NoRoute(entry.Name, entry.Wcid, entry.Cell, entry.Source));
    }

    /// <summary>
    /// Why no order can stand at the vendor <paramref name="key"/> (<c>unknown-vendor</c>; <c>no-route:&lt;key&gt;</c> for a stand in no travel place; <c>lever-door:&lt;door&gt;</c> for a vendor <see cref="LeverDoors"/> puts behind a
    /// door, the town trip's own refusal, <see cref="TownNetworkTrip.Judge"/>), or null when she can.
    /// </summary>
    /// <param name="key">The vendor's key.</param>
    public static InstructionBind? VendorRefusal(string key)
    {
        if (Built.Value.Vendors.GetValueOrDefault(key ?? string.Empty) is not { } entry)
        {
            return new InstructionBind(null, "unknown-vendor", $"'{key}' is no catalog vendor (catalog kind=vendors lists them)");
        }

        if (entry.PlaceKey is null)
        {
            return new InstructionBind(null, "no-route:" + entry.Key, NoRoute(entry.Name, entry.Wcid, entry.Cell, entry.Source) + " (TODO(m7-place-a9b3) for Holtburg's scriveners)");
        }

        return LeverDoors.Default.Before(entry.Guid) is { } door
            ? new InstructionBind(null, "lever-door:" + door.Key, string.Create(CultureInfo.InvariantCulture, $"{entry.Name} 0x{entry.Guid:X8} is behind {door.Town}'s door 0x{door.DoorGuid:X8}, which opens only by its lever 0x{door.LeverGuid:X8} ({LeverDoors.FileName}, TODO(door-lever))"))
            : null;
    }

    /// <summary>Where the vendor <paramref name="vendorKey"/>'s listing of weenie <paramref name="wcid"/> comes from (the catalog file and entry), or null when he does not list it.</summary>
    /// <param name="vendorKey">The vendor's key.</param>
    /// <param name="wcid">The ware.</param>
    public static string? WareSource(string vendorKey, uint wcid) => Built.Value.WareSources.GetValueOrDefault((vendorKey, wcid));

    /// <summary>
    /// A name as a key: lower-case ASCII letters and digits, apostrophes dropped, every other run of characters one <c>-</c>, none at either end, at most <paramref name="max"/> characters (<c>Brighteyes, the Tailor</c> is
    /// <c>brighteyes-the-tailor</c>); <c>x</c> for a name with no letter or digit.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="max">The longest slug.</param>
    public static string Slug(string name, int max = KeyMax)
    {
        ArgumentNullException.ThrowIfNull(name);
        var slug = new StringBuilder(name.Length);
        foreach (var c in name.ToLowerInvariant())
        {
            if (c is '\'' or '’' or '`')
            {
                continue;
            }

            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var text = slug.ToString().Trim('-');
        if (text.Length > max)
        {
            text = text[..max].TrimEnd('-');
        }

        return text.Length == 0 ? "x" : text;
    }

    private static int Rank(IReadOnlyList<string?> order, string place)
    {
        for (var i = 0; i < order.Count; i++)
        {
            if (string.Equals(order[i], place, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return order.Count;
    }

    private static string NoRoute(string name, uint wcid, uint cell, string source) => cell == 0
        ? string.Create(CultureInfo.InvariantCulture, $"{name} ({wcid}): no catalog go step stands at it ({source}), so no route reaches it")
        : string.Create(CultureInfo.InvariantCulture, $"{name} ({wcid}) stands in cell 0x{cell:X8} ({source}), whose landblock is in no place of {TravelRoutes.FileName}: no route reaches it");

    private static Index Build(GroundLibrary.Snapshot snapshot)
    {
        var routes = snapshot.Routes;
        return new Index(BuildTargets(routes), BuildVendors(routes, snapshot.Grounds), routes.StartPlace);
    }

    private static List<TargetListing> BuildTargets(TravelRoutes routes)
    {
        // Per weenie: its first name, and its stand (a go step to it with a place first, else the go before a use or give naming it).
        var seen = new List<uint>();
        var onRoutes = new HashSet<uint>(); // named by a quest that keeps to the travel file's places
        var names = new Dictionary<uint, string>();
        var direct = new Dictionary<uint, (QuestPlace Place, string Source)>();
        var before = new Dictionary<uint, (QuestPlace Place, string Source)>();
        foreach (var quest in QuestCatalog.AllCited)
        {
            QuestStep? lastGo = null;
            foreach (var step in quest.Steps)
            {
                if (step.Kind is QuestStepKind.Go or QuestStepKind.Use or QuestStepKind.Give && step.Target is { Wcid: { } wcid } target)
                {
                    if (names.TryAdd(wcid, target.Name))
                    {
                        seen.Add(wcid);
                    }

                    if (quest.Travel is null)
                    {
                        onRoutes.Add(wcid);
                    }

                    var at = string.Create(CultureInfo.InvariantCulture, $"quests/{quest.Key}.json $.steps[{step.Index}] ({QuestStepKinds.Word(step.Kind)}) '{target.Name.Trim()}'");
                    if (step.Kind == QuestStepKind.Go && step.Place is { } place)
                    {
                        direct.TryAdd(wcid, (place, at + string.Create(CultureInfo.InvariantCulture, $": its place 0x{place.Cell:X8}")));
                    }
                    else if (step.Kind != QuestStepKind.Go && lastGo?.Place is { } prior)
                    {
                        before.TryAdd(wcid, (prior, at + string.Create(CultureInfo.InvariantCulture, $": the place 0x{prior.Cell:X8} of the go before it ($.steps[{lastGo.Index}])")));
                    }
                }

                if (step.Kind == QuestStepKind.Go && step.Place is not null)
                {
                    lastGo = step;
                }
            }
        }

        // Two weenies of one slug carry their weenie in the key, so a key names one thing. A thing in a quest's own places (Quest.Travel), where no order's route goes, leaves the plain key to its namesake elsewhere.
        var slugs = seen.GroupBy(w => Slug(names[w])).Where(g => g.Count() > 1).ToDictionary(g => g.Key, g => g.Where(onRoutes.Contains).ToList(), StringComparer.Ordinal);
        var list = new List<TargetListing>(seen.Count);
        foreach (var wcid in seen)
        {
            var name = names[wcid];
            var suffix = string.Create(CultureInfo.InvariantCulture, $"-{wcid}");
            var key = slugs.TryGetValue(Slug(name), out var namesakes) && !(namesakes is [var only] && only == wcid) ? Slug(name, KeyMax - suffix.Length) + suffix : Slug(name);
            var (place, source) = direct.TryGetValue(wcid, out var d) ? d : before.TryGetValue(wcid, out var b) ? b : (null, string.Create(CultureInfo.InvariantCulture, $"named by a catalog quest step and reached by no go step with a place"));
            var placeKey = place is null ? null : routes.PlaceAt((ushort)(place.Cell >> 16))?.Key;
            list.Add(new TargetListing(key, name.Trim(), wcid, place?.Cell ?? 0, place?.Point, placeKey, source));
        }

        return list;
    }

    private static VendorBuild BuildVendors(TravelRoutes routes, IReadOnlyList<HuntingGround> grounds)
    {
        var build = new VendorBuild(routes);
        foreach (var ground in grounds)
        {
            for (var i = 0; i < ground.Vendors.Count; i++)
            {
                var v = ground.Vendors[i];
                build.Add(v.Name, v.Wcid, v.Guid, v.StopCell, v.StopPoint ?? v.Point, ground.Home.Town, v.Sells, string.Create(CultureInfo.InvariantCulture, $"profiles/{ground.Key}.json vendors[{i}] '{v.Name}': the stop cell 0x{v.StopCell:X8} and {(v.StopPoint is null ? "his own point" : "the stop point")}"));
            }
        }

        foreach (var ground in grounds)
        {
            foreach (var line in ground.TownStock)
            {
                var v = line.Vendor;
                build.Add(v.Name, v.Wcid, v.Guid, v.StopCell, v.StopPoint ?? v.Point, line.Town, [new VendorWare(line.Wcid, line.Name, line.Price)], string.Create(CultureInfo.InvariantCulture, $"profiles/{ground.Key}.json town_stock '{line.Name}' of {line.Town}'s '{v.Name}': his cell 0x{v.StopCell:X8} and point"));
            }
        }

        var catalog = ScrivenerCatalog.Default;
        foreach (var town in catalog.Scriveners.SelectMany(s => s.Places).Select(p => p.Town).Distinct(StringComparer.Ordinal))
        {
            foreach (var v in catalog.VendorsIn(town))
            {
                build.Add(v.Name, v.Wcid, v.Guid, v.StopCell, v.StopPoint ?? v.Point, town, v.Sells, string.Create(CultureInfo.InvariantCulture, $"scriveners.json scriveners {v.Wcid} '{v.Name}' of {town} (and scrivener-stock.json): the stop cell 0x{v.StopCell:X8}"));
            }
        }

        foreach (var seller in catalog.ScarabSellers)
        {
            foreach (var place in seller.Places)
            {
                var cell = place.StopCell ?? place.Cell;
                var sells = seller.Sells.Select(s => new VendorWare(s.ScarabWcid, s.Name, seller.PriceOf(s.Value))).ToList();
                build.Add(seller.Name, seller.Wcid, place.Guid, cell, place.StopPoint ?? place.Point, place.Town, sells, string.Create(CultureInfo.InvariantCulture, $"scriveners.json scarab_sellers {seller.Wcid} '{seller.Name}' of {place.Town}: the cell 0x{cell:X8}"));
            }
        }

        return build;
    }

    private sealed class VendorBuild(TravelRoutes routes)
    {
        private readonly Dictionary<uint, int> _byGuid = [];
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

        public List<Pending> Entries { get; } = [];

        public Dictionary<(string Key, uint Wcid), string> WareSources { get; } = [];

        public void Add(string name, uint wcid, uint guid, uint cell, Vector3? point, string town, IEnumerable<VendorWare> sells, string source)
        {
            if (!_byGuid.TryGetValue(guid, out var at))
            {
                var placeKey = routes.PlaceAt((ushort)(cell >> 16))?.Key;
                var prefix = placeKey ?? Slug(town);
                var key = prefix + "." + Slug(name, KeyMax - prefix.Length - 1);
                if (!_keys.Add(key))
                {
                    var suffix = string.Create(CultureInfo.InvariantCulture, $"-{guid:x8}");
                    key = prefix + "." + Slug(name, KeyMax - prefix.Length - 1 - suffix.Length) + suffix; // another instance of one name in one place: the guid tells them apart
                    _keys.Add(key);
                }

                at = Entries.Count;
                _byGuid[guid] = at;
                Entries.Add(new Pending(key, name, wcid, guid, cell, point, placeKey, town, source));
            }

            var entry = Entries[at];
            foreach (var ware in sells)
            {
                if (entry.Wcids.Add(ware.Wcid))
                {
                    entry.Sells.Add(ware);
                    WareSources[(entry.Key, ware.Wcid)] = source;
                }
            }
        }
    }

    private sealed class Pending(string key, string name, uint wcid, uint guid, uint cell, Vector3? point, string? placeKey, string town, string source)
    {
        public string Key { get; } = key;

        public HashSet<uint> Wcids { get; } = [];

        public List<VendorWare> Sells { get; } = [];

        public VendorListing Entry() => new(Key, name, wcid, guid, cell, point, placeKey, town, Sells.AsReadOnly(), source);
    }

    private sealed class Index
    {
        public Index(List<TargetListing> targets, VendorBuild vendors, string home)
        {
            TargetList = targets.AsReadOnly();
            Targets = targets.ToDictionary(t => t.Key, StringComparer.Ordinal);
            VendorList = vendors.Entries.Select(p => p.Entry()).ToList().AsReadOnly();
            Vendors = VendorList.ToDictionary(v => v.Key, StringComparer.Ordinal);
            WareSources = vendors.WareSources;
            foreach (var vendor in VendorList)
            {
                foreach (var ware in vendor.Sells)
                {
                    if (!Listed.TryGetValue(ware.Wcid, out var list))
                    {
                        Listed[ware.Wcid] = list = [];
                    }

                    list.Add(vendor);
                }
            }

            Start = home;
            foreach (var (wcid, list) in Listed)
            {
                Sellers[wcid] = [.. list.Where(v => v.Stand is not null && LeverDoors.Default.Before(v.Guid) is null).Select(v => v.Stand!)];
            }
        }

        public string Start { get; }

        public IReadOnlyList<TargetListing> TargetList { get; }

        public Dictionary<string, TargetListing> Targets { get; }

        public IReadOnlyList<VendorListing> VendorList { get; }

        public Dictionary<string, VendorListing> Vendors { get; }

        public Dictionary<(string Key, uint Wcid), string> WareSources { get; }

        public Dictionary<uint, List<VendorListing>> Listed { get; } = [];

        public Dictionary<uint, List<Stand>> Sellers { get; } = [];
    }
}

/// <summary>M7 S5 (decision E6): a target a catalog quest step names, routed or not.</summary>
/// <param name="Key">Its key (<see cref="PlaceStands.Slug"/> of its name; with <c>-&lt;wcid&gt;</c> when two weenies share the slug).</param>
/// <param name="Name">Its name (the quest file's).</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Cell">The cell of its stand, or 0 when no catalog go step stands at it.</param>
/// <param name="Point">The point of its stand, or null.</param>
/// <param name="PlaceKey">The travel place holding the stand's landblock, or null (no route reaches it).</param>
/// <param name="Source">The quest file and step the stand comes from.</param>
public sealed record TargetListing(string Key, string Name, uint Wcid, uint Cell, Vector3? Point, string? PlaceKey, string Source)
{
    /// <summary>The stand an order walks to, or null when no travel place holds it. It carries no guid: a quest file names its target by weenie only.</summary>
    public Stand? Stand { get; } = PlaceKey is null ? null : new Stand(Key, Name, Wcid, Cell, Point, PlaceKey, Source, 0);
}

/// <summary>M7 S5 (decision E8): a catalog vendor, routed or not.</summary>
/// <param name="Key">Its key, <c>&lt;place&gt;.&lt;name slug&gt;</c> (the town's slug for a stand in no place).</param>
/// <param name="Name">His name.</param>
/// <param name="Wcid">His weenie class.</param>
/// <param name="Guid">His world instance's guid.</param>
/// <param name="Cell">The stand's cell (the stop cell).</param>
/// <param name="Point">The stand's point (the stop point, else his own).</param>
/// <param name="PlaceKey">The travel place holding the stand's landblock, or null (no route reaches him).</param>
/// <param name="Town">His town (the profile's home, the town stock's or the catalog's town).</param>
/// <param name="Sells">The wares the catalogs list for him, each once (the price is the catalog's, never an order's promise: the counter reads the wire's).</param>
/// <param name="Source">The catalog entry the stand comes from.</param>
public sealed record VendorListing(string Key, string Name, uint Wcid, uint Guid, uint Cell, Vector3? Point, string? PlaceKey, string Town, IReadOnlyList<VendorWare> Sells, string Source)
{
    /// <summary>The stand an order walks to, or null when no travel place holds it.</summary>
    public Stand? Stand { get; } = PlaceKey is null ? null : new Stand(Key, Name, Wcid, Cell, Point, PlaceKey, Source, Guid);
}

/// <summary>M7 S5: where an order stands to act on a target or at a vendor.</summary>
/// <param name="Key">The stand's key.</param>
/// <param name="Name">The NPC's, object's or vendor's name.</param>
/// <param name="Wcid">Its weenie class.</param>
/// <param name="Cell">The cell to stand in.</param>
/// <param name="Point">The point in the cell, or null (the cell alone).</param>
/// <param name="PlaceKey">The travel place that holds the cell's landblock.</param>
/// <param name="Source">Where the values come from (the catalog file and entry).</param>
/// <param name="Guid">
/// The vendor's world guid, which the town trip's lever-door check reads (<see cref="TownNetworkTrip.Judge"/>); 0 for a quest target or a quest's vendor, which the quest files name by weenie only, so a door in front of one is
/// not seen before the walk (<c>TODO(m7-target-guid)</c>).
/// </param>
public sealed record Stand(string Key, string Name, uint Wcid, uint Cell, Vector3? Point, string PlaceKey, string Source, uint Guid);

/// <summary>M7 S5 (decision E3): where an ordered item comes from.</summary>
/// <param name="Kind"><c>vendor</c> or <c>quest-buy</c>.</param>
/// <param name="Vendor">The vendor's stand, or null.</param>
/// <param name="Quest">The catalog quest whose buy step yields it, or null.</param>
/// <param name="Step">That buy step's index, or null.</param>
/// <param name="Source">Where the values come from.</param>
public sealed record ItemSource(string Kind, Stand? Vendor, Quest? Quest, int? Step, string Source);
