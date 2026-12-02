using System.Globalization;

namespace Lifestone.Client.Movement.Wayfinding;

/// <summary>What a hop does with a portal that stands off her level (<c>--hop-use-reach</c>).</summary>
public enum HopUseReachMode
{
    /// <summary>The height is not read: the Use is sent.</summary>
    Off,

    /// <summary>The height is read and logged, and the Use is sent.</summary>
    Report,

    /// <summary>A portal off her level ends the hop by name before the Use.</summary>
    On,
}

/// <summary>
/// Whether a body beside a portal, seen from above, is on the portal's level (docs/wayfinding.md, "A portal off her level"). Every walk's reach of a portal is measured in the plane, and ACE measures in height too.
/// <para><b>ACE's Use.</b> <c>Player.CreateMoveToChain</c> (WorldObjects/Player_Move.cs) asks <c>Landblock.WithinUseRadius</c>, which is <c>WorldObject.IsWithinUseRadiusOf</c> (WorldObjects/WorldObject_Use.cs): the cylinder distance
/// of the two bodies against the target's UseRadius (PropertyFloat 54; -0.1 on the Crystal Mine portals, weenies 22866 to 22872). <c>Position.CylinderDistance</c> (Physics/Common/Position.cs) takes the length of the whole offset,
/// height included, less the two radii. Out of reach, a portal is walked to with <c>Creature.MoveToPosition(target.Location)</c> at distance 0, and the chain ends unsuccessful after 15 s (<c>defaultMoveToTimeout</c>).</para>
/// <para><b>The touch.</b> The portal takes a body whose spheres meet its own (<see cref="PortalKeepOff"/>): at scale 1 that sphere reaches 2.78 m over the portal's origin and a body stands 1.84 m tall, so no body more than
/// <see cref="PortalKeepOff.StoreyMetres"/> over or under the origin touches it, and a walk on the land under a portal in the air never arrives.</para>
/// Not retail: Lifestone's own.
/// </summary>
public static class PortalUseReach
{
    /// <summary>How far the portal's origin stands over the body's feet, in metres (negative: under).</summary>
    public static float Over(float bodyZ, float portalZ) => portalZ - bodyZ;

    /// <summary>Whether the portal's origin is more than a storey over or under the body's feet: no touch, and no Use ACE takes from there.</summary>
    public static bool OffHerLevel(float bodyZ, float portalZ) => MathF.Abs(Over(bodyZ, portalZ)) > PortalKeepOff.StoreyMetres;

    /// <summary>Why a body at <paramref name="bodyZ"/> beside the portal is not taken by it, or null when it is on the portal's level.</summary>
    /// <param name="portal">The portal's name.</param>
    /// <param name="bodyZ">The height of the body's feet.</param>
    /// <param name="portalZ">The height of the portal's origin.</param>
    public static string? Refusal(string portal, float bodyZ, float portalZ)
    {
        if (!OffHerLevel(bodyZ, portalZ))
        {
            return null;
        }

        var over = Over(bodyZ, portalZ);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{portal} stands {MathF.Abs(over):0.0} m {(over > 0f ? "over" : "under")} her (its origin at z {portalZ:0.0}, her feet at z {bodyZ:0.0}), more than the {PortalKeepOff.StoreyMetres:0.#} m a portal's touch reaches in height: the server counts the height in its use reach (ACE Position.CylinderDistance), so a Use from here walks her under it and ends with no teleport");
    }
}
