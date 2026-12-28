using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Session.Vitals;

/// <summary>
/// How long the server keeps a player busy with a healing kit, with a drink and with /lifestone. ACE takes each length from the human motion table (<c>MotionTable.GetAnimationLength</c> @95ef426d), and <c>RemedyTimesDatTests</c>
/// reads the same ones from the dats.
/// </summary>
public static class RemedyTimes
{
    /// <summary>A healing kit in peace: the SkillHealSelf motion, and the heal at its end (<c>Healer.DoHealMotion</c>, Healer.cs:115-168).</summary>
    public const double KitInPeace = 1.467;

    /// <summary>A healing kit in a combat stance, any of them: he keeps the stance.</summary>
    public const double KitInCombat = 2.334;

    /// <summary>A drink's motion to its effect, and as long again back to the ready pose (<c>Player.ApplyConsumable</c>, Player_Use.cs:267-318).</summary>
    public const double DrinkMotion = 0.734;

    /// <summary>The change from a combat stance to peace, which a drink makes first and takes back last: the longest of the melee stances' (0.545 s to 0.606 s).</summary>
    public const double StanceChange = 0.607;

    /// <summary>/lifestone: the LifestoneRecall motion, busy to its end (<c>Player.HandleActionTeleToLifestone</c>, Player_Location.cs:171-194).</summary>
    public const double Lifestone = 15.061;

    /// <summary>The seconds of a healing kit in the combat mode <paramref name="mode"/>.</summary>
    public static double Kit(int mode) => InCombat(mode) ? KitInCombat : KitInPeace;

    /// <summary>The seconds of a drink in the combat mode <paramref name="mode"/>: to its effect, and until he can act again.</summary>
    public static (double Effect, double Whole) Drink(int mode)
    {
        var change = InCombat(mode) ? StanceChange : 0;
        return (change + DrinkMotion, 2 * (change + DrinkMotion));
    }

    /// <summary>The seconds an answer is waited for after the motion's own (Lifestone's own bound): one that never comes does not hold his hands for good.</summary>
    public const double AnswerSeconds = 1.5;

    /// <summary>The seconds a use is waited for in the combat mode <paramref name="mode"/>.</summary>
    public static double Wait(bool kit, int mode) => (kit ? Kit(mode) : Drink(mode).Whole) + AnswerSeconds;

    /// <summary>True in every combat mode but peace.</summary>
    public static bool InCombat(int mode) => mode is CombatModes.Melee or CombatModes.Missile or CombatModes.Magic;
}
