using System.Numerics;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Radar;

namespace Lifestone.Client.RetailUi.Selection;

/// <summary>One object of the visible-object table as <see cref="KeyboardSelectionRules.SelectNext"/> weighs it (the weenie and physics fields <c>CPlayerSystem::SelectNext</c> reads).</summary>
/// <param name="Guid">The object id.</param>
/// <param name="PlayerSpace">Its place in the player's frame (<see cref="RadarRules.ToPlayerSpace"/>).</param>
/// <param name="DescriptionFlags">The object description bits.</param>
/// <param name="ItemType">The ItemType.</param>
/// <param name="WielderId">Who wields it (0 for none).</param>
/// <param name="RadarBehavior">The radar behaviour (0 when the description sent none).</param>
/// <param name="PhysicsState">The physics state bits.</param>
/// <param name="HasPhysics">It has a physics object (a position of its own).</param>
/// <param name="InCell">Its physics object is in a cell.</param>
/// <param name="BeingRemoved">The weenie is being removed.</param>
/// <param name="Attackable"><see cref="KeyboardSelectionRules.IsAttackable"/>.</param>
/// <param name="IsFellow">It is in the player's fellowship.</param>
/// <param name="OpenedCorpse">A corpse the player has opened.</param>
public readonly record struct SelectionCandidate(uint Guid, Vector3 PlayerSpace, uint DescriptionFlags, uint ItemType, uint WielderId, byte RadarBehavior, uint PhysicsState, bool HasPhysics,
    bool InCell, bool BeingRemoved, bool Attackable, bool IsFellow, bool OpenedCorpse);

/// <summary>
/// Retail's keyboard selection (docs/retail-ui.md section 10.1): <c>CPlayerSystem::SelectNext</c> (11.6096 0x00560710) and its helpers <c>Farther</c> (0x0055E550),
/// <c>GetRadarRadius</c> (0x0055E5A0), <c>GetWeightedZDistance</c> (0x0055E530), <c>ObjectIsWithinRadarRange</c> (0x00560CE0), <c>ClientCombatSystem::ObjectIsAttackable</c>
/// (0x0056B340) and the fellow cycle of <c>ClientFellowshipSystem::SelectNextFellow</c> / <c>SelectPreviousFellow</c> (0x0056A290 / 0x0056A360). Pure and allocation-free.
/// </summary>
public static class KeyboardSelectionRules
{
    /// <summary>The weight of the height difference in a selection distance (<c>GetWeightedZDistance</c>).</summary>
    public const double ZWeight = 1.2;

    /// <summary>The far bound of an extreme search: the double 0x40F2000000000000 <c>SelectNext</c> builds.</summary>
    public const double FarBound = 73728.0;

    /// <summary>The object description bit of a lifestone (ACE <c>ObjectDescriptionFlag.LifeStone</c>).</summary>
    public const uint LifeStoneBit = 0x4000;

    /// <summary>The bit of a bindstone (ACE <c>ObjectDescriptionFlag.BindStone</c>).</summary>
    public const uint BindStoneBit = 0x8000000;

    /// <summary>The bit of a corpse (ACE <c>ObjectDescriptionFlag.Corpse</c>).</summary>
    public const uint CorpseBit = 0x2000;

    /// <summary>The physics state bit of a cloaked object (<c>PhysicsState.Cloaked</c>).</summary>
    public const uint CloakedState = 0x100000;

    /// <summary>The physics state bit <c>ReportCollisionsAsEnvironment</c>.</summary>
    public const uint EnvironmentState = 0x200000;

    private const uint PlaceBits = RadarRules.PortalBit | LifeStoneBit | BindStoneBit;

    /// <summary>The selection distance: the 2D distance plus 1.2 times the height difference (<c>Get2DDistance</c> + <c>GetWeightedZDistance</c>).</summary>
    public static double Distance(Vector3 playerSpace) => Flat(playerSpace) + (ZWeight * Math.Abs(playerSpace.Z));

    /// <summary>The candidate test's range: the 2D distance at most the radar radius, 75 m outdoors and 25 m indoors (<c>GetRadarRadius</c>).</summary>
    public static bool InRadarRange(Vector3 playerSpace, bool outdoor) => Flat(playerSpace) <= (outdoor ? RadarRules.OutdoorRange : RadarRules.IndoorRange);

    /// <summary><c>ObjectIsWithinRadarRange</c>, the last attacker's test: the 2D distance strictly under the radar radius.</summary>
    public static bool WithinRadarRange(Vector3 playerSpace, bool outdoor) => Flat(playerSpace) < (outdoor ? RadarRules.OutdoorRange : RadarRules.IndoorRange);

    /// <summary><c>CPlayerSystem::Farther</c>: a is farther than b when its distance is greater, or equal with the larger id.</summary>
    public static bool Farther(double a, uint idA, double b, uint idB) => a > b || (a == b && idA > idB);

    /// <summary>
    /// <c>ClientCombatSystem::ObjectIsAttackable</c>: none and the player are; a non-creature is not; either side free-PK is; a player is when both are PK or both PK-Lite; any other
    /// creature is when it has no pet owner and the attackable bit.
    /// </summary>
    public static bool IsAttackable(uint guid, uint flags, uint itemType, uint petOwner, uint playerGuid, uint playerFlags)
    {
        if (guid == 0 || guid == playerGuid)
        {
            return true;
        }

        if ((itemType & RadarRules.CreatureItemType) == 0)
        {
            return false;
        }

        if (((flags | playerFlags) & RadarRules.FreePkBit) != 0)
        {
            return true;
        }

        if ((flags & RadarRules.PlayerBit) != 0)
        {
            return ((flags & playerFlags & RadarRules.PlayerKillerBit) != 0) || ((flags & playerFlags & RadarRules.PkLiteBit) != 0);
        }

        return petOwner == 0 && (flags & RadarRules.AttackableBit) != 0;
    }

    /// <summary>The candidate rules of <c>SelectNext</c> but the range and the reference (<see cref="SelectNext"/> applies those).</summary>
    /// <param name="c">The object.</param>
    /// <param name="type">The search's type.</param>
    /// <param name="ignoreWielded">Leave out what the player wields.</param>
    /// <param name="playerGuid">The player.</param>
    /// <param name="combatMode">The player's combat mode (2 melee and 4 missile narrow the compass search).</param>
    public static bool IsCandidate(in SelectionCandidate c, UiSelectionType type, bool ignoreWielded, uint playerGuid, int combatMode)
    {
        if (c.Guid == 0 || c.Guid == playerGuid || !c.HasPhysics || (c.DescriptionFlags & RadarRules.UiHiddenBit) != 0)
        {
            return false;
        }

        var flags = c.DescriptionFlags;
        var showable = c.RadarBehavior is 2 or 3 or 4;
        var vendor = (flags & RadarRules.VendorBit) != 0;
        var typeOk = type switch
        {
            UiSelectionType.Item => c.WielderId == 0 && (c.RadarBehavior == 0 || (flags & PlaceBits) != 0),
            UiSelectionType.CompassItem => ((flags & PlaceBits) != 0 || showable)
                && (combatMode is not (2 or 4) || (c.Attackable && !c.IsFellow && !vendor && (c.PhysicsState & EnvironmentState) == 0)),
            UiSelectionType.Monster => c.Attackable && !vendor && showable && !c.IsFellow,
            UiSelectionType.Player => (flags & RadarRules.PlayerBit) != 0 && showable,
            UiSelectionType.UnopenedCorpse => (flags & CorpseBit) != 0 && !c.OpenedCorpse,
            _ => false,
        };
        if (!typeOk || (ignoreWielded && c.WielderId == playerGuid && playerGuid != 0) || c.BeingRemoved)
        {
            return false;
        }

        return c.InCell && (c.PhysicsState & CloakedState) == 0;
    }

    /// <summary>
    /// <c>CPlayerSystem::SelectNext</c>: the object to select, or 0 when no candidate qualifies (the selection does not change). With a usable reference (the selection, else the previous
    /// selection, with a physics object in a cell) and not <paramref name="extreme"/>, "closer" is the farthest candidate nearer than the reference and "farther" the nearest beyond it;
    /// extreme, or with no reference, closer is the nearest candidate and farther the farthest. Ties go by <see cref="Farther"/>.
    /// </summary>
    /// <param name="visible">The visible objects.</param>
    /// <param name="referenceGuid">The reference object's id (0 for none).</param>
    /// <param name="referencePlayerSpace">The reference in the player's frame, or null when it is no reference.</param>
    /// <param name="closer">Search toward the player.</param>
    /// <param name="extreme">The nearest or the farthest, whatever is selected.</param>
    /// <param name="type">The search's type.</param>
    /// <param name="ignoreWielded">Leave out what the player wields.</param>
    /// <param name="playerGuid">The player.</param>
    /// <param name="combatMode">The player's combat mode.</param>
    /// <param name="outdoor">The player is outdoors (the radar radius).</param>
    public static uint SelectNext(ReadOnlySpan<SelectionCandidate> visible, uint referenceGuid, Vector3? referencePlayerSpace, bool closer, bool extreme, UiSelectionType type, bool ignoreWielded,
        uint playerGuid, int combatMode, bool outdoor)
    {
        var seekCloser = closer;
        double bound;
        uint boundId;
        var hasReference = !extreme && referenceGuid != 0 && referencePlayerSpace is not null;
        if (hasReference)
        {
            bound = Distance(referencePlayerSpace!.Value);
            boundId = referenceGuid;
        }
        else
        {
            seekCloser = !closer;
            bound = closer ? 0.0 : FarBound;
            boundId = 0;
        }

        uint best = 0;
        var bestDistance = 0.0;
        for (var i = 0; i < visible.Length; i++)
        {
            ref readonly var c = ref visible[i];
            if (!IsCandidate(c, type, ignoreWielded, playerGuid, combatMode) || !InRadarRange(c.PlayerSpace, outdoor) || (hasReference && c.Guid == referenceGuid))
            {
                continue;
            }

            var d = Distance(c.PlayerSpace);
            if (seekCloser)
            {
                // the farthest of those nearer than the bound
                if (Farther(bound, boundId, d, c.Guid) && (best == 0 || Farther(d, c.Guid, bestDistance, best)))
                {
                    best = c.Guid;
                    bestDistance = d;
                }
            }
            else if (Farther(d, c.Guid, bound, boundId) && (best == 0 || Farther(bestDistance, best, d, c.Guid)))
            {
                // the nearest of those beyond the bound
                best = c.Guid;
                bestDistance = d;
            }
        }

        return best;
    }

    /// <summary>
    /// The "previous / next" keys of <c>CPlayerSystem::OnAction</c> (11.6096 0x00562600): <see cref="SelectNext"/> not extreme, and when that leaves the selection as it was, the
    /// opposite direction extreme (previous wraps to the farthest, next to the nearest). Returns the object to select, or 0 for no change.
    /// </summary>
    /// <param name="visible">The visible objects.</param>
    /// <param name="selected">The selection now (0 for none).</param>
    /// <param name="referenceGuid">The reference (the selection, else the previous selection).</param>
    /// <param name="referencePlayerSpace">The reference in the player's frame, or null.</param>
    /// <param name="closer">Previous (true) or next (false).</param>
    /// <param name="type">The search's type.</param>
    /// <param name="playerGuid">The player.</param>
    /// <param name="combatMode">The player's combat mode.</param>
    /// <param name="outdoor">The player is outdoors.</param>
    public static uint Cycle(ReadOnlySpan<SelectionCandidate> visible, uint selected, uint referenceGuid, Vector3? referencePlayerSpace, bool closer, UiSelectionType type, uint playerGuid,
        int combatMode, bool outdoor)
    {
        var first = SelectNext(visible, referenceGuid, referencePlayerSpace, closer, extreme: false, type, ignoreWielded: false, playerGuid, combatMode, outdoor);
        if (first != 0 && first != selected)
        {
            return first;
        }

        return SelectNext(visible, referenceGuid, referencePlayerSpace, !closer, extreme: true, type, ignoreWielded: false, playerGuid, combatMode, outdoor);
    }

    /// <summary>
    /// <c>ClientFellowshipSystem::SelectNextFellow</c>: the member after the selected fellow in the table's order; the first member when the selection is not a fellow or is the last one;
    /// 0 for an empty table.
    /// </summary>
    public static uint NextFellow(IReadOnlyList<uint> members, uint selected)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (members.Count == 0)
        {
            return 0;
        }

        for (var i = 0; i < members.Count - 1; i++)
        {
            if (members[i] == selected)
            {
                return members[i + 1];
            }
        }

        return members[0];
    }

    /// <summary>
    /// <c>ClientFellowshipSystem::SelectPreviousFellow</c>: the member before the selected fellow; the walk runs to the end when the selection is the first member or not a fellow, so
    /// the last member then; 0 (a deselect) for an empty table.
    /// </summary>
    public static uint PreviousFellow(IReadOnlyList<uint> members, uint selected)
    {
        ArgumentNullException.ThrowIfNull(members);
        uint last = 0;
        for (var i = 0; i < members.Count; i++)
        {
            if (members[i] == selected && i > 0)
            {
                return last;
            }

            last = members[i];
        }

        return last;
    }

    private static double Flat(Vector3 v) => Math.Sqrt((v.X * (double)v.X) + (v.Y * (double)v.Y));
}
