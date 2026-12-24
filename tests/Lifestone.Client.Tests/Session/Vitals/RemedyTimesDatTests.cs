using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.Animation;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Vitals;

public sealed class RemedyTimesDatTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    [RequiresDatsFact]
    public void Print()
    {
        var source = new DatAnimationSource(fixture.Dats);
        var table = source.GetMotionTable(SwingMotions.MotionTable)!;
        double L(uint stance, uint motion, uint current) => CastGesturePlanner.AceAnimationLength(table, source, stance, motion, current);
        double D(uint stance, uint motion) => CastGesturePlanner.AceAnimationLength(table, source, stance, motion);
        var peace = MotionCommands.NonCombat;
        foreach (var stance in new[] { peace, 0x8000003Cu, 0x8000003Eu, 0x80000040u, 0x80000049u })
        {
            output.WriteLine($"stance 0x{stance:X8}: kit {D(stance, 0x1000010e):0.0000}; to peace {L(stance, peace, MotionCommands.Ready):0.0000}; back {L(peace, stance, MotionCommands.Ready):0.0000}");
        }

        foreach (var use in new[] { (Name: "eat", Id: 0x4000001au), (Name: "drink", Id: 0x4000001bu) })
        {
            output.WriteLine($"{use.Name}: {D(peace, use.Id):0.0000}, back to Ready {L(peace, MotionCommands.Ready, use.Id):0.0000}");
        }

        output.WriteLine($"lifestone recall {D(peace, QuestExitRecallRule.LifestoneRecallMotion):0.0000}");
    }
}
