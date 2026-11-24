using System.Numerics;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Xunit;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 sprint (<c>m6-quest-person-reach</c>; run 11 2026-11-21 14:44:05 UTC: <c>a leg on foot begins leg=cell-14 to="Shoichi, indoors in Lin" ... object=null</c>): a go step whose person is not in view when its walk begins hands the walk
/// that person (<see cref="TravelPerson"/>), so the walk can make him its goal once he is in view; a person in view walks to him from the start, as before. The walk's own rule is <c>LinShoichiReachDatTests</c>'s.
/// </summary>
public sealed class QuestStationPersonTests
{
    private const uint Npc = 0x80003F2C;
    private const uint NpcWcid = 33968;
    private const string NpcName = "Shoichi";

    private static readonly QuestPlace Room = new(QuestRig.HomeCell, new Vector3(86, 12, 94), "his room");

    private static Quest GoTo() => QuestRig.Quest("test-person", new QuestDone(null, "x", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Shoichi", place: Room, target: new QuestThing(NpcWcid, NpcName)));

    [Fact]
    public void A_go_whose_person_is_not_in_view_hands_the_walk_its_person_and_the_lookup_finds_him_once_he_is()
    {
        var rig = new QuestRig();
        (uint Before, uint After)? found = null;
        rig.Travel.RunningSteps = request =>
        {
            // the walk begins with him out of view; he comes into view on the way (the server sends him)
            var before = request.Person?.Find() ?? uint.MaxValue;
            rig.Npc(Npc, NpcName, NpcWcid, QuestRig.HomeCell, new Vector3(87, 12, 94), creature: true);
            found = (before, request.Person?.Find() ?? uint.MaxValue);
            return 0;
        };

        rig.Run(new QuestRun(rig.Context(), GoTo(), JourneyPlans.FromHome, null, "0-0"));

        Assert.Single(rig.Lines("quest_step: n=0 kind=go what=to_Shoichi ok=yes")); // the go step (the one-step file's done check is not this test's)
        var request = Assert.Single(rig.Travel.Requests);
        Assert.Equal(0u, request.ObjectGuid); // a point walk: he was not in view
        var person = Assert.IsType<TravelPerson>(request.Person);
        Assert.Equal((NpcName, NpcWcid, QuestStepLeg.UseRange), (person.Name, person.Wcid, person.Range));
        Assert.Equal((0u, Npc), found); // not found before he is in view, found by his weenie class once he is
        Assert.Single(rig.Lines("is not in view yet: the walk goes to his point"), l => l.Contains("m6-quest-person-reach", StringComparison.Ordinal));
    }

    [Fact]
    public void A_go_whose_person_is_in_view_walks_to_him_from_the_start_with_no_person_to_find()
    {
        var rig = new QuestRig();
        rig.Npc(Npc, NpcName, NpcWcid, QuestRig.HomeCell, new Vector3(110, 12, 94), creature: true); // in view, 24 m from her: a walk

        rig.Run(new QuestRun(rig.Context(), GoTo(), JourneyPlans.FromHome, null, "0-0"));

        Assert.Single(rig.Lines("quest_step: n=0 kind=go what=to_Shoichi ok=yes")); // the go step (the one-step file's done check is not this test's)
        var request = Assert.Single(rig.Travel.Requests);
        Assert.Equal(Npc, request.ObjectGuid); // an object goal from the start
        Assert.Null(request.Person);
        Assert.Empty(rig.Lines("is not in view yet"));
    }
}
