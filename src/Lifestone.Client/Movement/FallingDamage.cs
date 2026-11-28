using Lifestone.Data.Physics;

namespace Lifestone.Client.Movement;

/// <summary>
/// The damage ACE does to a player who lands (<c>Player.HandleFallingDamage</c>, Player_Move.cs:247-276 @95ef426d, re-expressed): the body's downward speed at the landing, past ACE's fixed jump velocity of 11.25434 m/s and
/// 4.5 m/s of leeway, over that jump velocity, times 87.29381; nothing below that speed. Before her resistances (<c>TakeDamage_Falling</c>): the most it can do.
/// </summary>
public static class FallingDamage
{
    private const double JumpVelocity = 11.25434, Leeway = 4.5, DamageScale = 87.293810; // ACE's own constants, Player_Move.cs:254, 259, 270

    /// <summary>The damage of a landing at <paramref name="downMetresPerSecond"/> (the speed down, positive).</summary>
    /// <param name="downMetresPerSecond">The body's speed down at the landing, in metres a second.</param>
    public static double AtSpeed(double downMetresPerSecond)
    {
        var ratio = -(JumpVelocity - downMetresPerSecond + Leeway) / JumpVelocity;
        return ratio > 0 ? ratio * DamageScale : 0;
    }

    /// <summary>The damage of a fall of <paramref name="metres"/> from rest, under the client's gravity (<see cref="PhysicsGlobals.Gravity"/>).</summary>
    /// <param name="metres">The fall's height.</param>
    public static double FromHeight(double metres) => AtSpeed(SpeedAfter(metres));

    /// <summary>The speed down after a fall of <paramref name="metres"/> from rest, in metres a second.</summary>
    /// <param name="metres">The fall's height.</param>
    public static double SpeedAfter(double metres) => Math.Sqrt(2 * -PhysicsGlobals.Gravity * Math.Max(metres, 0));

    /// <summary>The highest fall from rest that does no damage, in metres (the speed ACE lets go: 11.25434 + 4.5 m/s).</summary>
    public static double HarmlessMetres => (JumpVelocity + Leeway) * (JumpVelocity + Leeway) / (2 * -PhysicsGlobals.Gravity);
}
