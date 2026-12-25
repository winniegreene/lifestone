namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// What creatures do to one who stands in peace mode, where the /lifestone command puts him before its motion begins (<c>Player.HandleActionTeleToLifestone</c>). His shield stops nothing there (<c>Creature.GetShieldMod</c>) and
/// his weapon adds nothing to his defence (<c>WorldObject.GetWeaponMeleeDefenseModifier</c>), all @95ef426d. Zero for a role that casts its attack.
/// </summary>
/// <param name="PerSecond">Their damage a second. One rate does for the whole motion: in peace mode no attack takes any of his stamina (<c>Player.OnEvade</c>, <c>TakeDamage</c>).</param>
/// <param name="AtNone">Their damage a second when he has no stamina left as it begins.</param>
/// <param name="LargestHit">Their largest hit.</param>
public readonly record struct BlowsInPeace(double PerSecond, double AtNone, double LargestHit)
{
    /// <summary>These and <paramref name="more"/> together.</summary>
    public BlowsInPeace Plus(in BlowsInPeace more) => new(PerSecond + more.PerSecond, AtNone + more.AtNone, Math.Max(LargestHit, more.LargestHit));

    /// <summary>Those of <paramref name="share"/> of them.</summary>
    public BlowsInPeace Of(double share) => new(PerSecond * share, AtNone * share, LargestHit);
}
