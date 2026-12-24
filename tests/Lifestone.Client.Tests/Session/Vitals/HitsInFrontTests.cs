using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.World;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>The largest hit his line stands over is a creature's that can fight him: a townsperson beside him has facts of its own and raises nothing.</summary>
public sealed class HitsInFrontTests
{
    private const uint Drudge = 7, Townsperson = 5035;

    [Fact]
    public void Only_a_hostile_creature_near_him_raises_his_line()
    {
        Assert.True(CreatureFacts.All.Find(Townsperson) is not null && CreatureFacts.All.Find(Drudge) is not null);
        var rig = new FieldHealRig(33, 33).Enter();
        Stand(rig, 0x80000A01, Townsperson, 11, flags: 0);
        Assert.Equal(0, new HitsInFront().Largest(rig.Session, rig.Now));
        Stand(rig, 0x80000A02, Drudge, 60, WorldObjectTable.AttackableFlag); // out of reach
        Assert.Equal(0, new HitsInFront().Largest(rig.Session, rig.Now));
        Stand(rig, 0x80000A03, Drudge, 12, WorldObjectTable.AttackableFlag);
        Assert.True(new HitsInFront().Largest(rig.Session, rig.Now) > 0);
    }

    private static void Stand(FieldHealRig rig, uint guid, uint wcid, float x, uint flags)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD, x, 20), name: "Creature");
        rig.R.H.R.Reducer.OnCreateObject(rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x10, WeenieClassId = wcid, ObjectDescriptionFlags = flags } }, isUpdate: false);
    }
}
