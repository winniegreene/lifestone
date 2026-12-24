using Lifestone.Client.Session.Mage;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>An hour of the swordsman's hunt by the level up job itself, on a scripted server (docs/hazzard.md, "How he fights", "How he stays alive" and "His own buffs").</summary>
[Collection(SharedComponentNeedsCollection.Name)]
public sealed class AutopilotSwordsmanHourTests(ITestOutputHelper output) : IDisposable
{
    private readonly BurnPlan _before = ComponentNeeds.Shared.Plan;

    public void Dispose() => ComponentNeeds.Shared.StatePlan(_before);

    [RequiresDatsFact]
    public void An_hour_of_his_hunt_at_level_twelve()
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);

        hour.Run(() => false, 4000);

        foreach (var (at, category, text) in hour.Log)
        {
            output.WriteLine($"{at:0.0} [{category}] {text}");
        }

        output.WriteLine($"{hour.Autopilot.State} {hour.Autopilot.Stage} stop={hour.Autopilot.StopName}");
    }
}
