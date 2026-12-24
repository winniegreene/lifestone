using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Client.World;
using Lifestone.Tests.Shared.Net;
using Lifestone.Net.Messages;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>A fighter's stamina in a fight: when it does not last (<see cref="StaminaNeed"/>), and what of the pack restores it (<see cref="FieldHeal"/> over the stamina).</summary>
public sealed class StaminaNeedTests
{
    private const string Category = "stamina-test";

    /// <summary>A swing of 5 points and 2 s, and a drink that takes 1 s. An attack each second takes one more. That the rest does not finish the creature is no reason to drink: he swings on until the next swing leaves none.</summary>
    [Theory]
    [InlineData("nothing is missing", 100u, 30, 1, StaminaCall.Enough)]
    [InlineData("the kill takes 20 and one point is left over", 21u, 4, 0, StaminaCall.Enough)]
    [InlineData("the kill takes all of it, and more than a swing is left", 20u, 4, 0, StaminaCall.Enough)]
    [InlineData("the attacks on him take the rest of it", 28u, 4, 1, StaminaCall.Enough)]
    [InlineData("the attacks leave one point", 29u, 4, 1, StaminaCall.Enough)]
    [InlineData("a drink would fit whole", 75u, 30, 0, StaminaCall.Enough)]
    [InlineData("the next swing leaves none and does not finish it", 5u, 2, 0, StaminaCall.Spent)]
    [InlineData("the next swing finishes it", 6u, 1, 0, StaminaCall.Enough)]
    [InlineData("nothing is known of the kill, and a swing is left", 6u, double.NaN, 0, StaminaCall.Enough)]
    [InlineData("nothing is known of the kill, and the last of it goes", 5u, double.NaN, 0, StaminaCall.Spent)]
    [InlineData("the swing, and the attacks until the drink is down", 8u, double.NaN, 1, StaminaCall.Spent)]
    [InlineData("it is gone", 0u, 1, 0, StaminaCall.Spent)]
    public void It_is_restored_before_it_is_gone(string what, uint stamina, double swings, double attacksPerSecond, StaminaCall call)
    {
        var input = new StaminaNeedInput(stamina, 100, 5, 2, swings, attacksPerSecond, 1);
        Assert.True(call == StaminaNeed.Decide(in input), what);
    }

    [Fact]
    public void A_stamina_kit_goes_first_and_the_drinks_go_when_it_is_used_up()
    {
        var rig = new FieldHealRig(60, 60, stamina: 10).Holds(FieldHealRig.Kit, "Lesser Stamina Kit", true, 100, 1, 1.6, Remedies.Stamina)
            .Holds(FieldHealRig.Drink, "Stamina Potion", false, 25, 1, vital: Remedies.Stamina).Holds(FieldHealRig.SmallDrink, "Potion of Healing", false, 15, 5).Enter();
        var stamina = new FieldHeal(rig.R.H.Log, Category, Remedies.Stamina);
        rig.Run(4, () => stamina.Learn(rig.Session, rig.Now));
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(i < 2, stamina.Step(rig.Session, rig.Now, default, "stamina"));
            rig.Run(3, () => { });
        }

        Assert.Equal(["Lesser Stamina Kit", "Stamina Potion"], rig.Used); // and no health drink for it
        Assert.Equal(10u + 10 + 25, rig.Stamina);
        Assert.Contains(rig.Lines(Category), l => l.Contains("the last use of the Lesser Stamina Kit is gone: 0 kit use(s) and 1 stamina drink(s) are left", StringComparison.Ordinal));
        Assert.Contains(rig.Lines(Category), l => l.Contains("the last Stamina Potion is gone: 0 kit use(s) and 0 stamina drink(s) are left", StringComparison.Ordinal));
    }

    /// <summary>In a fight: with none left and an attack on him he drinks; with nobody at him, or with stamina to spare, he does not; and the war mage never does by this rule.</summary>
    [Theory]
    [InlineData(0u, true, true, 1)]
    [InlineData(0u, false, true, 0)]
    [InlineData(50u, true, true, 0)]
    [InlineData(0u, true, false, 0)]
    public void A_fight_at_zero_stamina_takes_a_drink(uint left, bool attacked, bool fighter, int drinks)
    {
        var pack = new FieldHealRig(60, 60).Holds(FieldHealRig.Drink, "Stamina Potion", false, 25, 3, vital: Remedies.Stamina);
        var r = new FightManaTests.Rig(mana: 0, stamina: left, fight: new FightOptions { Kills = 1, Seconds = 3600 }, world: pack.R);
        pack.Pack();
        if (!fighter)
        {
            pack.R.H.State.Policy = Lifestone.Client.Session.Mage.CharacterPolicy.Of(new Lifestone.Client.Session.Autopilot.AutopilotSettings { PlaysAs = Lifestone.Client.Session.Autopilot.AutopilotPlaysAs.Climber });
        }

        r.Caster.StaminaRegenPerSecond = 0;
        var h = pack.R.H.R;
        h.Reducer.OnPlayerTeleport(h.Context, new PlayerTeleportMsg(2));
        h.Reducer.OnUpdatePosition(h.Context, ReducerHarness.Move(ActionHarness.Amy, 1, 2, 2, 1, cell: FightManaTests.Den, x: FightManaTests.PlayerX));
        r.AddTusker(y: 48);
        var scenario = r.Scenario();
        if (fighter)
        {
            var wand = pack.R.H.State.Objects.All.Single(o => o.Name == "Test Wand").Guid;
            pack.R.Server((p, s) => AceM3Writers.PutObjInContainer(p, s, wand, p, 0, 0)); // the scripted kit is a mage's: with the wand in hand his stance is refused, and his fight begins in it
        }

        var next = r.Now + 3;
        pack.Run(12, () =>
        {
            r.Caster.Pump();
            if (attacked && r.Now >= next)
            {
                next = r.Now + 2;
                pack.R.Server((p, s) => AceM3Writers.EvasionDefenderNotification(p, s, "Tusker Slave"));
            }

            _ = scenario.Step(pack.Session, r.Now);
        });

        Assert.True(drinks == pack.Used.Count, string.Join("\n", pack.R.H.Log.Lines.TakeLast(14).Select(l => l.Length > 230 ? l[..230] : l)));
    }
}
