using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    // Preserve the stable failure names used by the Blade recovery logic.
    private string TrailName => _quest.Key switch
    {
        MageMilestones.Oswald => "oswald",
        MageMilestones.Blue => "blue",
        MageMilestones.Yellow => "yellow",
        _ => "blade",
    };

    private readonly Dictionary<string, int> _serverFlags = new(StringComparer.OrdinalIgnoreCase);
    private bool Flag(string stamp) => _serverFlags.ContainsKey(stamp);
    private bool Have(uint item) => CountHeld(item) > 0 || WornWcid(item);

    private IEnumerable<ActionHandle?> ReadFlags(params string[] names)
    {
        foreach (var name in names)
        {
            var ask = S.Tools.HasQuest(name, ActionSource.Automation);
            yield return ask;
            if (ask.Outcome is not { Kind: ActionOutcomeKind.Confirmed } || ask.Result is null)
                Stop($"{TrailName}:flag-unread", $"{name}: {Describe(ask)}");
            if (ask.Result!.Held) _serverFlags[name] = ask.Result.Completions;
            else _serverFlags.Remove(name);
        }
    }

    private static IEnumerable<ActionHandle?> Sequence(params IEnumerable<ActionHandle?>[] legs)
    {
        foreach (var leg in legs)
            foreach (var h in leg) yield return h;
    }

    private IEnumerable<ActionHandle?> WalkToPlace(QuestPlace spot, float range = 3, Func<bool>? arrived = null, uint? target = null)
    {
        LastPlace = spot;
        var walk = new TravelRequest(Destination(spot.Name, spot.Cell, spot.Point!.Value), TravelPurpose.Cell, Range: range)
        {
            InteractionTarget = target is { } id ? (id, null) : null
        };
        foreach (var h in WalkWithRecovery(walk, spot.Name, portalArrived: arrived)) yield return h;
    }

    private IEnumerable<ActionHandle?> Through(uint portal, QuestPlace? entrance = null, uint drop = 0)
    {
        var origin = entrance ?? BladePlaces.At(portal);
        var dest = drop == 0 ? BladePlaces.Drop(portal) : drop;
        // Portals inside a single dungeon or on the fort's roof need the destination cell.
        bool Arrived() => S.State.Self.Travel == SelfTravel.Present && S.State.Self.Position is { } at &&
            (origin.Cell >> 16 == dest >> 16 ? at.CellId == dest : at.CellId >> 16 == dest >> 16);
        if (Arrived()) yield break;
        foreach (var h in WalkToPlace(origin, 4, Arrived)) yield return h;
        if (Arrived()) yield break;
        foreach (var h in PeaceMode()) yield return h;
        foreach (var h in Until(() => Arrived() || NearestOfWcid(portal) != 0, NpcSeconds)) yield return h;
        if (Arrived()) yield break;
        var guid = NearestOfWcid(portal);
        if (guid == 0) Stop($"{TrailName}:portal-missing", origin.Name);
        yield return S.Actions.Use(guid, ActSource);
        foreach (var h in Until(Arrived, PortalSeconds)) yield return h;
        if (!Arrived()) Stop($"{TrailName}:portal", $"{origin.Name}: expected 0x{dest:X8}, got {Here()}");
    }
}
