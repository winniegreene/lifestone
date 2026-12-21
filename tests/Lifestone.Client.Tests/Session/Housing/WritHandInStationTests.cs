using System.Numerics;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Journey;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// M6 sprint (<c>m6-villa-agent-class</c>, docs/session.md section 148): the writ hand-in finds Holtburg's Agent of the Arcanum by his weenie class near his point. He is a generator's child (landblock_instance_link: 0x7A9B4038
/// is the child of 0x7A9B4052, weenie 7923 <c>linkmonstergen3minutes</c>), so ACE sends him with a dynamic guid. In runs 8 to 11 every hand-in looked for 0x7A9B4038 and ended <c>agent-unreached</c> (run 8 2026-11-20
/// 19:19:46: the object table held him as 0x800095FF). The rig is <see cref="QuestRig"/>: the Agent as the server sends him, his two lines and the writ, the travel seam moving the body to the request's point.
/// </summary>
public sealed class WritHandInStationTests
{
    private const uint Agent = 0x800095FF; // run 8's dynamic guid
    private const uint Sign = 0x7A9B403B; // the sign beside him: weenie 12304, named "Agent of the Arcanum "
    private const uint StoneA = 0x80000901, StoneB = 0x80000902, Writ = 0x80000903;

    private static QuestRig Rig(bool agentInView)
    {
        var rig = new QuestRig();
        var agent = WritFacts.HoltburgAgent;
        rig.Npc(Sign, "Agent of the Arcanum ", 12304, 0xA9B40000, new Vector3(150.459f, 17.8832f, 94.005f));
        if (agentInView)
        {
            rig.Npc(Agent, agent.Name, agent.Wcid, agent.Cell, agent.Point, creature: true);
        }
        else
        {
            rig.Travel.RunningSteps = _ =>
            {
                rig.Npc(Agent, agent.Name, agent.Wcid, agent.Cell, agent.Point, creature: true); // he comes into view on the way
                return 0;
            };
        }

        rig.PackItem(StoneA, 6320, "Minor Smoldering Stone");
        rig.PackItem(StoneB, 6318, "Minor Sparking Stone");
        var gives = 0;
        rig.OnGive[Agent] = item =>
        {
            rig.Taken(item, Agent, agent.Name, "a minor stone");
            if (++gives == 1)
            {
                rig.Tell(Agent, agent.Name, WritFacts.FirstStoneLine);
                return;
            }

            rig.Tell(Agent, agent.Name, WritFacts.WritLine);
            rig.PackItem(Writ, VillaFacts.WritWcid, "Writ of Refuge");
        };
        return rig;
    }

    [Fact]
    public void The_Agent_sent_with_a_dynamic_guid_is_met_by_his_weenie_class_and_takes_the_pair_for_a_writ()
    {
        var rig = Rig(agentInView: true);

        var (run, status) = rig.Run(new WritHandInStation().Start(rig.Context()));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.Lines("writ")));
        Assert.True(run.Ok);
        Assert.Single(rig.Lines("writ: check before: Agent of the Arcanum (12050) is a generator's child (the landblock_instance 0x7A9B4038 is never sent): found by his weenie class as 0x800095FF (m6-villa-agent-class)"));
        var request = Assert.Single(rig.Travel.Requests);
        Assert.Equal(Agent, request.ObjectGuid); // an object goal: him, not the sign
        Assert.True(request.WalkIndoors);
        Assert.Equal(["give:80000901@800095FF", "give:80000902@800095FF"], rig.Events.Where(e => e.StartsWith("give:", StringComparison.Ordinal)).Order(StringComparer.Ordinal)); // both stones, to him (in the pack's order)
        Assert.Single(rig.Lines("writ_hand_in: stones_before=2 stones_after=0 writs_before=0 writs_after=1 gives=2 half_pending=no ok=yes reason=none"));
    }

    [Fact]
    public void The_Agent_out_of_view_is_the_walks_person_and_is_found_by_his_class_once_he_is_in_view()
    {
        var rig = Rig(agentInView: false);

        var (run, status) = rig.Run(new WritHandInStation().Start(rig.Context()));

        Assert.True(status == ScenarioStatus.Succeeded, string.Join(" | ", rig.Lines("writ")));
        Assert.True(run.Ok);
        var request = Assert.Single(rig.Travel.Requests);
        Assert.Equal(0u, request.ObjectGuid); // a point walk to his point: he was not in view
        Assert.True(request.WalkIndoors);
        var person = Assert.IsType<TravelPerson>(request.Person);
        Assert.Equal((WritFacts.HoltburgAgent.Name, WritFacts.AgentWcid), (person.Name, person.Wcid));
        Assert.Equal(Agent, person.Find()); // the walk's lookup finds him by his class (not the sign, weenie 12304)
        Assert.Single(rig.Lines("not in view within 40 m of his point in 0xA9B40172; the walk goes to the point, and its goal becomes him once he is in view (m6-villa-agent-class)"));
        Assert.Single(rig.Lines("writ_hand_in: stones_before=2 stones_after=0 writs_before=0 writs_after=1 gives=2 half_pending=no ok=yes reason=none"));
    }

    [Fact]
    public void Only_the_generators_children_are_looked_up_by_class()
    {
        Assert.True(WritFacts.HoltburgAgent.Generated);
        Assert.All(VillaFacts.Block1401.Houses.SelectMany(h => new[] { h.House, h.Guardian, h.HousePortal }.Concat(h.Chests)).Append(LockpickFacts.Merchant), t => Assert.False(t.Generated)); // a house's links and the Merchant keep their guids
    }
}
