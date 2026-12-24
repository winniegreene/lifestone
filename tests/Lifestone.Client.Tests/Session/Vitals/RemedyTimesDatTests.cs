using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The figures of <see cref="RemedyTimes"/> are the lengths ACE reads from the human motion table, never shorter and by no more than a hundredth.</summary>
public sealed class RemedyTimesDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>ACE's <c>MotionCommand</c>: SkillHealSelf, Eat and Drink.</summary>
    private const uint SkillHealSelf = 0x1000010e, Eat = 0x4000001a, Drink = 0x4000001b;

    /// <summary>The stances he fights in: bare hands, a sword, a sword and a shield.</summary>
    private static readonly uint[] Melee = [0x8000003C, 0x8000003E, CombatStances.SwordShieldCombat];

    [RequiresDatsFact]
    public void The_lengths_are_the_motion_tables()
    {
        var source = new DatAnimationSource(fixture.Dats);
        var table = source.GetMotionTable(SwingMotions.MotionTable)!;
        double Length(uint stance, uint motion) => CastGesturePlanner.AceAnimationLength(table, source, stance, motion);
        double From(uint stance, uint motion, uint current) => CastGesturePlanner.AceAnimationLength(table, source, stance, motion, current);
        const uint peace = MotionCommands.NonCombat;

        Close(RemedyTimes.KitInPeace, Length(peace, SkillHealSelf));
        Assert.All(Melee, stance => Close(RemedyTimes.KitInCombat, Length(stance, SkillHealSelf)));
        Assert.All(new[] { Eat, Drink }, motion => Close(RemedyTimes.DrinkMotion, Length(peace, motion)));
        Assert.All(new[] { Eat, Drink }, motion => Close(RemedyTimes.DrinkMotion, From(peace, MotionCommands.Ready, motion)));
        Close(RemedyTimes.StanceChange, Melee.Max(stance => From(stance, peace, MotionCommands.Ready)));
        Close(RemedyTimes.StanceChange, Melee.Max(stance => From(peace, stance, MotionCommands.Ready)));
        Close(RemedyTimes.Lifestone, Length(peace, QuestExitRecallRule.LifestoneRecallMotion));
    }

    private static void Close(double figure, double length) => Assert.InRange(figure, length, length + 0.01);
}
