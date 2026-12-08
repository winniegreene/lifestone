// Follows ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/WorldObject_Magic.cs (CalculateProjectileOrigins) and Player_Magic.cs (FinishCast) (AGPL-3.0): a projectile's origin and a cast's last wait,
// re-expressed. No ACE source is copied (docs/third-party/fight-sim.md).
//
// The two ends of a kill (docs/fight-sim.md, "The kill"): what her first cast at a creature costs before the server starts its windup, and when her last cast's projectile strikes.
// Plain C# with no ACE type, so Lifestone.Client.Tests compiles it too (KillEndsTests); the ACE figures it takes are read in Strikes.cs (Strikes.TurnSeconds, Strikes.GeometryOf).

using System.Globalization;

namespace Lifestone.FightSim;

/// <summary>
/// The inputs of a kill's two ends that only play knows (docs/fight-sim.md, "The kill", names the live log line that measures each). Each is 0 when not given; <see cref="Distance"/> 0 is contact.
/// </summary>
internal sealed record KillEnds
{
    /// <summary>The target's distance at her first cast at it, metres (<c>--distance</c>): the bolt's flight and the decider's distance.</summary>
    public double Distance { get; init; }

    /// <summary>The client's wait for her hands before it sends her first cast at a creature, seconds (<c>--hands-wait</c>).</summary>
    public double HandsWait { get; init; }

    /// <summary>
    /// The rest of the seconds from the client's try at her first cast to the server's turn order coming back, past <see cref="HandsWait"/> (<c>--send-wait</c>): the client's other waits before it sends, her cast's way
    /// to the server and the server's word back.
    /// </summary>
    public double SendWait { get; init; }

    /// <summary>The angle she turns through before her first cast at a creature, degrees (<c>--turn-degrees</c>).</summary>
    public double TurnDegrees { get; init; }

    /// <summary>
    /// The angle she turns through when a fight's cast goes at another creature than the one she faces, degrees (<c>--switch-degrees</c>): a target switch, and a drain at another creature and the bolt back. The live log
    /// gives it as the difference of the bearings the server's turn orders name for two creatures one after another.
    /// </summary>
    public double SwitchDegrees { get; init; }

    /// <summary>All at 0: the target at contact, no wait, no turn.</summary>
    public static KillEnds Contact { get; } = new();

    /// <summary>The inputs as one line of text, each one given or not.</summary>
    public string Describe() => string.Create(
        CultureInfo.InvariantCulture,
        $"the target {(Distance > 0 ? Distance.ToString("0.0#", CultureInfo.InvariantCulture) + " m away at her first cast (--distance)" : "at contact (--distance not given: 0 m, no flight)")}; hands wait {Given(HandsWait, "--hands-wait")}; send wait {Given(SendWait, "--send-wait")}; turn {(TurnDegrees > 0 ? TurnDegrees.ToString("0.#", CultureInfo.InvariantCulture) + " degrees (--turn-degrees)" : "0 degrees (--turn-degrees not given)")}");

    private static string Given(double seconds, string option) => seconds > 0 ? string.Create(CultureInfo.InvariantCulture, $"{seconds:0.0##} s ({option})") : $"0 s ({option} not given)";
}

/// <summary>Where a projectile starts and what it must cross to strike, as ACE places it (<see cref="KillTiming.FlightMetres"/>).</summary>
/// <param name="CreateOffsetY">The spell's own forward offset of the projectile's origin (Spell.CreateOffset's Y), metres.</param>
/// <param name="HerRadius">Her physics radius (PhysicsObj.GetPhysicsRadius: her setup's first cylsphere, else sphere, times her scale).</param>
/// <param name="HerReach">Her setup's radius times her scale (PhysicsObj.GetRadius, which GetCylinderDistance reads).</param>
/// <param name="ProjectileRadius">The projectile's radius (WorldObject_Magic.cs GetProjectileRadius: its setup's first sphere times its DefaultScale).</param>
/// <param name="TargetRadius">The target's physics radius, as <paramref name="HerRadius"/>.</param>
/// <param name="TargetReach">The target's setup radius, as <paramref name="HerReach"/>.</param>
/// <param name="Speed">The projectile's speed, metres a second (its weenie's MaximumVelocity: WorldObject_Magic.cs GetProjectileSpeed with no distance, as CalculateProjectileVelocity calls it).</param>
internal readonly record struct ProjectileGeometry(double CreateOffsetY, double HerRadius, double HerReach, double ProjectileRadius, double TargetRadius, double TargetReach, double Speed);

/// <summary>A kill's two ends.</summary>
internal static class KillTiming
{
    /// <summary>The seconds her first cast at a creature costs before the server starts its windup: the client's hands wait, its other waits and the way to the server and back, and ACE's turn.</summary>
    /// <param name="handsWait">The client's wait for her hands.</param>
    /// <param name="sendWait">The client's other waits before it sends, and the way to the server and back.</param>
    /// <param name="turnSeconds">ACE's turn before the cast (Strikes.TurnSeconds: Player.GetRotateDelay).</param>
    public static double FirstCastSeconds(double handsWait, double sendWait, double turnSeconds) => Math.Max(0, handsWait) + Math.Max(0, sendWait) + Math.Max(0, turnSeconds);

    /// <summary>
    /// The metres a projectile flies to a target whose centre is <paramref name="distance"/> from hers. ACE makes it in front of her (WorldObject_Magic.cs:1569-1600 @95ef426d, CalculateProjectileOrigins): the spell's
    /// CreateOffset plus twice her physics radius and twice its own, or her radius and its own once when the cylinder distance (GetCylinderDistance: the distance less both setup radii) is under 0.6 m; it strikes when
    /// its sphere meets the target's (the distance less its radius and the target's). Never under 0: a target nearer than the origin is struck at once.
    /// </summary>
    /// <param name="distance">The centres' distance, metres.</param>
    /// <param name="g">The geometry.</param>
    public static double FlightMetres(double distance, in ProjectileGeometry g)
    {
        if (distance <= 0)
        {
            return 0;
        }

        var close = distance - g.HerReach - g.TargetReach < CloseCylinderMetres;
        var origin = g.CreateOffsetY + (close ? g.HerRadius + g.ProjectileRadius : 2 * (g.HerRadius + g.ProjectileRadius));
        return Math.Max(0, distance - origin - g.ProjectileRadius - g.TargetRadius);
    }

    /// <summary>The cylinder distance under which ACE makes a projectile nearer her (WorldObject_Magic.cs:1588 @95ef426d), metres.</summary>
    public const double CloseCylinderMetres = 0.6;

    /// <summary>The seconds of <see cref="FlightMetres"/> at the projectile's speed; 0 for a speed of 0 (a spell with no projectile).</summary>
    /// <param name="distance">The centres' distance, metres.</param>
    /// <param name="g">The geometry.</param>
    public static double FlightSeconds(double distance, in ProjectileGeometry g) => g.Speed > 0 ? FlightMetres(distance, g) / g.Speed : 0;

    /// <summary>
    /// The seconds of a kill from the client's first try at the creature to the strike that kills it: <paramref name="first"/> before the server starts, every cast's whole time (<paramref name="casts"/>), less the
    /// last cast's wait after its effect (<paramref name="lastRecoil"/>: the kill does not wait for it), plus its projectile's flight (<paramref name="lastFlight"/>).
    /// </summary>
    /// <param name="first">The first cast's seconds before the server starts (<see cref="FirstCastSeconds"/>).</param>
    /// <param name="casts">The casts' seconds, each its effect and its wait after.</param>
    /// <param name="lastRecoil">The last cast's wait after its effect.</param>
    /// <param name="lastFlight">The last cast's flight (<see cref="FlightSeconds"/>).</param>
    public static double KillSeconds(double first, double casts, double lastRecoil, double lastFlight) => first + casts - lastRecoil + lastFlight;
}

/// <summary>
/// The waits before the server starts each cast of a fight (docs/fight-sim.md, "With her heals", "The clock"): the fight's first cast waits for her hands and the way to the server; her first cast at a creature turns her
/// through <see cref="KillEnds.TurnDegrees"/>; a later cast at another creature than the one she faces turns her through <see cref="KillEnds.SwitchDegrees"/>. A cast at herself turns her nowhere (ACE starts a cast whose
/// target is not a world object at once: HandleActionCastTargetedSpell, Player_Magic.cs:151-157 @95ef426d, with GetTargetCategory's Self for her own guid, 235).
/// </summary>
internal sealed class FightFacing
{
    private readonly double _firstWaits;
    private readonly double _firstTurn;
    private readonly double _switchTurn;
    private bool _started;

    /// <param name="firstWaits">The fight's first cast's hands wait and send wait, seconds.</param>
    /// <param name="firstTurn">ACE's turn before her first cast at a creature, seconds.</param>
    /// <param name="switchTurn">ACE's turn before a cast at another creature than the one she faces, seconds.</param>
    public FightFacing(double firstWaits, double firstTurn, double switchTurn) => (_firstWaits, _firstTurn, _switchTurn) = (Math.Max(0, firstWaits), Math.Max(0, firstTurn), Math.Max(0, switchTurn));

    /// <summary>The creature she faces (-1: none yet).</summary>
    public int Facing { get; private set; } = -1;

    /// <summary>The seconds before the server starts a cast at creature <paramref name="foe"/> (-1: herself); she faces it after.</summary>
    /// <param name="foe">The creature, or -1.</param>
    /// <param name="turned">True when the cast turned her to another creature.</param>
    public double Before(int foe, out bool turned)
    {
        var seconds = _started ? 0 : _firstWaits;
        _started = true;
        turned = foe >= 0 && Facing != foe;
        if (turned)
        {
            seconds += Facing < 0 ? _firstTurn : _switchTurn;
            Facing = foe;
        }

        return seconds;
    }
}

/// <summary>
/// The clock of a race that kills its creatures one after another with whole casts (Commands.DeathChance, MixedDeathChance; docs/fight-sim.md, "The kill"): each creature's first cast waits (<see cref="Before"/>), each dies
/// at its killing projectile's strike, and the next one's first cast starts when the server frees her from the last.
/// </summary>
/// <param name="FirstWaits">The fight's first cast's hands wait and send wait, seconds.</param>
/// <param name="FirstTurn">ACE's turn before her first cast at the first creature, seconds.</param>
/// <param name="SwitchTurn">ACE's turn before her first cast at each later creature, seconds.</param>
/// <param name="Recoil">The last cast's wait after its effect, which the kill does not wait for, seconds.</param>
/// <param name="Flight">The last cast's flight, seconds.</param>
internal readonly record struct ChainTiming(double FirstWaits, double FirstTurn, double SwitchTurn, double Recoil, double Flight)
{
    /// <summary>The seconds before the server starts the first cast at the creature in place <paramref name="index"/> of the order.</summary>
    /// <param name="index">0 for the first creature.</param>
    public double Before(int index) => index == 0 ? FirstWaits + FirstTurn : SwitchTurn;

    /// <summary>The seconds from the start of that creature's waits to the strike that kills it, its casts' whole seconds being <paramref name="casts"/>.</summary>
    /// <param name="index">0 for the first creature.</param>
    /// <param name="casts">Its casts' seconds, each its effect and its wait after.</param>
    public double Strike(int index, double casts) => KillTiming.KillSeconds(Before(index), casts, Recoil, Flight);

    /// <summary>The seconds from the start of that creature's waits to the start of the next one's: the server frees her a whole cast after its last.</summary>
    /// <param name="index">0 for the first creature.</param>
    /// <param name="casts">Its casts' seconds.</param>
    public double Next(int index, double casts) => Before(index) + casts;
}
