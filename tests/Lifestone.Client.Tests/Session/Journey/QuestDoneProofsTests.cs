using System.Numerics;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The done check's three proofs, as the Lady Aerfalle quest names them (docs/session.md section 218), over the quest's stand-in ACE (<see cref="QuestRig"/>) and recorded lines: the item arriving, a world broadcast that
/// names her (the done reply's <see cref="QuestDone.Her"/>), and a reward line of at least the file's fixed experience. A broadcast naming someone else, or a smaller award, leaves the quest not done by name.
/// </summary>
public sealed class QuestDoneProofsTests
{
    private const uint Npc = 0x77F90010;
    private const string NpcName = "Kuyiza bint Zayi the Translator";
    private const uint Token = 0x80000601;
    private const uint Pallium = 0x80000602;
    private const string Broadcast = "But the bold {0} has driven back the apprentice she left to guard her home... for now."; // the tail of the Apprentice's Death emote 74126, action 0 (ace_world)

    private static readonly QuestThing Kuyiza = new(5695, NpcName);

    private static Quest Proofs() =>
        QuestRig.Quest("test-proofs", new QuestDone(null, "But the bold {her} has driven back the apprentice", new QuestThing(28045, "Aerfalle's Pallium")) { RewardLine = true }, 72000,
            QuestRig.Step(0, QuestStepKind.Give, "the token", target: Kuyiza, item: new QuestThing(40913, "Aerfalle's Token"), expect: new QuestExpect("I know people who would be interested in this.", null, null)))
        with { Experience = new QuestExperience(15_000_000, QuestExperienceKind.Fixed, null, null, "the test's own record") };

    private static (IStationRun Run, ScenarioStatus Status, QuestRig Rig) Run(string killer, long award)
    {
        var rig = new QuestRig();
        rig.R.H.State.Self.Name = "Qwinnie";
        rig.R.H.State.Policy = Policies.ModelClimber();
        rig.Npc(Npc, NpcName, 5695, QuestRig.HomeCell, new Vector3(85, 8, 94));
        rig.PackItem(Token, 40913, "Aerfalle's Token");
        rig.OnGive[Npc] = item =>
        {
            // the recorded order: the Pallium came from the chest and the broadcast at the Apprentice's death, earlier in the quest; here in one give for the test
            rig.PackItem(Pallium, 28045, "Aerfalle's Pallium");
            rig.System(string.Format(System.Globalization.CultureInfo.InvariantCulture, Broadcast, killer));
            rig.Taken(item, Npc, NpcName, "Aerfalle's Token");
            rig.Tell(Npc, NpcName, "I know people who would be interested in this.");
            rig.Award(award);
        };
        var (run, status) = rig.Run(new QuestRun(rig.Context(), Proofs(), JourneyPlans.FromHome, null));
        return (run, status, rig);
    }

    [Fact]
    public void The_pallium_the_broadcast_naming_her_and_the_reward_line_make_it_done()
    {
        var (run, status, rig) = Run("Qwinnie", 15_000_000);

        Assert.Equal(ScenarioStatus.Succeeded, status);
        Assert.True(run.Ok);
        Assert.Single(rig.Lines("reply=yes item=yes stamp=- reward_line=yes: done=yes"));
    }

    [Theory]
    [InlineData("Someone Else", 15_000_000L, "reply=no item=yes stamp=- reward_line=yes")]
    [InlineData("Qwinnie", 14_999_999L, "reply=yes item=yes stamp=- reward_line=no")]
    public void A_broadcast_for_another_or_a_smaller_award_is_not_done(string killer, long award, string read)
    {
        var (run, status, rig) = Run(killer, award);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.False(run.Ok);
        Assert.Single(rig.Lines(read + ": done=no"));
        Assert.NotEmpty(rig.Lines("done:not-seen"));
    }
}
