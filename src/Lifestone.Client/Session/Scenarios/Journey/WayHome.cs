using System.Globalization;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Travel;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>What a character with no Lifestone Recall in its spellbook does to get home (M6 item 0 a6).</summary>
public enum WayHomeKind
{
    /// <summary>Cast Lifestone Recall (the spellbook holds it, or has not been read yet: the recall is tried, as before).</summary>
    Recall,

    /// <summary>Walk to the home's lifestone point through the travel seam (a point goal): the ground is outdoors and hunted from home on foot.</summary>
    Walk,

    /// <summary>No way: a loud stop by name (the first tie's walk and every other case are item 4's, <c>TODO(m6-first-tie-walk)</c>).</summary>
    Stop,
}

/// <summary>The way home the rule chose and why (the journey logs it as the purpose of the walk, M5 D47).</summary>
/// <param name="Kind">The way.</param>
/// <param name="Why">The reason, in a sentence for the log and the stop.</param>
public sealed record WayHomeChoice(WayHomeKind Kind, string Why);

/// <summary>
/// The way home and the way to an outdoor ground, as pure rules (M6 item 0 a6; the stations read the spellbook and the ground and act on the answer). A character whose spellbook holds Lifestone Recall casts it (BSD Mage, always: its build teaches
/// it); a climber that has not learned it (Lifestone Recall is a level 3 Item spell) <b>walks</b> home from an outdoor ground that the profile says is hunted from home on foot (no portal, cells listed: the belt, the forest) and the travel file reaches without a portal, and stops by name
/// anywhere else. The arrival at such a ground is the same walk the other way: to its first cell's point, never a portal or a place.
/// </summary>
public static class WayHomeRule
{
    /// <summary>
    /// The way home from <paramref name="ground"/> for a character with <paramref name="book"/>. A spellbook that has not been read yet is not a reason to walk (the recall is tried and fails by its own name, as before); one that is read and
    /// lacks <paramref name="recallSpell"/> walks from an outdoor ground reachable on foot and stops anywhere else.
    /// </summary>
    /// <param name="ground">The journey's ground (its home is the lifestone to reach).</param>
    /// <param name="book">The character's spellbook in the read model.</param>
    /// <param name="routes">The travel file, whose routes say whether the ground's way in crosses portals (<see cref="HomeOnFoot"/>).</param>
    /// <param name="recallSpell">The recall spell (<see cref="RecallHome.LifestoneRecallSpell"/>).</param>
    /// <param name="role">The role that goes home; one whose way home is the /lifestone command needs no spell for it.</param>
    public static WayHomeChoice Choose(HuntingGround ground, Spellbook book, TravelRoutes routes, uint recallSpell = RecallHome.LifestoneRecallSpell, CharacterRole? role = null)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(book);
        ArgumentNullException.ThrowIfNull(routes);
        if (role is { HomeByCommand: true })
        {
            return new(WayHomeKind.Recall, $"the way home of {role.Title} is the /lifestone command");
        }

        if (!book.IsKnown)
        {
            return new(WayHomeKind.Recall, "the spellbook is not read yet; the recall is tried (it fails by name if the book lacks it)");
        }

        if (book.Knows(recallSpell))
        {
            return new(WayHomeKind.Recall, $"the spellbook holds {RecallHome.SpellName(recallSpell)}");
        }

        return HomeOnFoot(ground, routes)
            ? new(WayHomeKind.Walk, $"the spellbook lacks {RecallHome.SpellName(recallSpell)} and {ground.Key} is an outdoor ground hunted from {ground.Home.Town} on foot (no portal): the way home is a walk to {ground.Home.Town}'s lifestone point")
            : new(WayHomeKind.Stop, string.Create(CultureInfo.InvariantCulture, $"the spellbook lacks {RecallHome.SpellName(recallSpell)} and {ground.Key} is not an outdoor ground reachable on foot from {ground.Home.Town} (portal {(ground.Portal is null ? "none" : "yes")}, kind {ground.Kind}); the first tie's walk is item 4's (TODO(m6-first-tie-walk))"));
    }

    /// <summary>
    /// M6 sprint (live 2026-11-18 20:30:09 UTC: a walk back to the outskirts was planned from Dryreach, about a hundred landblocks away, as if she stood in Holtburg): true when <paramref name="cellId"/> lies where a walk between
    /// <paramref name="ground"/> and its home starts by the ground's own facts: the home lifestone's landblock (<see cref="GroundHome.LifestoneCell"/>, where the town's vendors of the profile stand) or one of the ground's landblocks.
    /// Anywhere else a walk is no way home or back: the way is the travel rule's (a recall she can cast, or the portals), named.
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="cellId">Where she stands.</param>
    public static bool StandsNear(HuntingGround ground, uint cellId)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return cellId >> 16 == ground.Home.LifestoneCell >> 16 || ground.InLandblocks(cellId);
    }

    /// <summary>
    /// True when the ground is outdoors, has no portal, lists cells and is reached from home without a portal: it is hunted from its home on foot, so home is reachable on foot from it. The last fact is the travel file's
    /// (<see cref="PortalOnEveryRoute"/>): an island reached through the town network (the Kryst Mosswart Holding, the Dryreach siege) is no walk home. The profile's and the file's own facts, never a distance or a list of keys.
    /// </summary>
    /// <param name="ground">The ground.</param>
    /// <param name="routes">The travel file.</param>
    public static bool HomeOnFoot(HuntingGround ground, TravelRoutes routes)
    {
        ArgumentNullException.ThrowIfNull(ground);
        ArgumentNullException.ThrowIfNull(routes);
        return ground.Kind == GroundKind.Outdoor && ground.Portal is null && ground.Outdoor is { Cells.Count: > 0 } && !PortalOnEveryRoute(ground.Key, routes);
    }

    /// <summary>
    /// True when the travel file lists routes for <paramref name="groundKey"/> and every one of them takes a portal (a step whose edge is not a walk-only join): the ground is not reached on foot. A ground the file lists no route for, or one
    /// with a route of walks only (the outskirts' <c>on-foot</c>, no steps), is not.
    /// </summary>
    /// <param name="groundKey">The ground's profile key.</param>
    /// <param name="routes">The travel file.</param>
    public static bool PortalOnEveryRoute(string groundKey, TravelRoutes routes)
    {
        ArgumentNullException.ThrowIfNull(routes);
        var listed = routes.RoutesFor(groundKey);
        return listed.Count > 0 && listed.All(r => r.Steps.Any(s => !s.Edge.Walk));
    }

    /// <summary>The cell an outdoor ground is entered at on foot (its first listed cell, <c>outdoor.cells[0]</c>), or null for a dungeon or a ground that lists none.</summary>
    /// <param name="ground">The ground.</param>
    public static OutdoorCell? FirstCell(HuntingGround ground)
    {
        ArgumentNullException.ThrowIfNull(ground);
        return ground.Kind == GroundKind.Outdoor && ground.Outdoor is { Cells.Count: > 0 } outdoor ? outdoor.Cells[0] : null;
    }

    /// <summary>
    /// The hunt cell for <paramref name="cell"/> (its stop point is the profile's spot), so the terrain height and the standing point are read the way the hunt reads them (<see cref="HuntGround.TerrainHeight"/>, <see cref="HuntGround.StopPoint"/>).
    /// </summary>
    /// <param name="cell">The outdoor cell.</param>
    public static HuntCell HuntCellOf(OutdoorCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return new HuntCell(cell.Cell, cell.North, cell.East, 0, cell.Terrain switch { GroundTerrain.Water => HuntTerrain.Water, GroundTerrain.Steep => HuntTerrain.Steep, GroundTerrain.Dry => HuntTerrain.Dry, _ => HuntTerrain.Unread }) { Spot = new System.Numerics.Vector2(cell.Spot.X, cell.Spot.Y) };
    }
}
