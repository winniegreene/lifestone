using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>What a swinging role's hands hold when it comes to a ground whose creatures its weapon does nothing to (<see cref="WeaponExchange"/>).</summary>
public sealed class FightHandsTests(DatSetFixture dats) : IClassFixture<DatSetFixture>
{
    private const uint Golem = 0x80001001, NubilousGolem = 23082, Fire = 0x10, SlashAndThrust = 0x3;

    /// <summary>
    /// A Nubilous Golem takes nothing from fire and a tenth of a slash (weenie_properties_float 67 and 64 of 23082). He comes with a sword of fire in his hand and an Academy Dirk in his pack: the dirk is in his hand before the first
    /// stance, or before his first swing when a golem is on him already.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void He_takes_the_weapon_of_his_pack_that_hurts_what_stands_there(bool errand, bool attacked)
    {
        using var rig = AtTheGolems(errand, attacked, Fire, dirk: true);
        if (!attacked)
        {
            Assert.True(rig.RunUntil(() => rig.Logged("stage fight"), 30), rig.Tail(60));
            Assert.Contains("'Academy Dirk'", RoleHands.Names(rig.Session.State), StringComparison.Ordinal);
            rig.AttacksPlayer(Golem);
        }

        Assert.True(rig.RunUntil(() => rig.Kills > 0, 120), rig.Tail(60));
        Assert.Equal([(GameActionTypes.PutItemInContainer, rig.FirstWeapon), (GameActionTypes.GetAndWieldItem, HuntScriptRig.SpareGuid)], rig.HandSends);
        Assert.Contains("'Academy Dirk'", RoleHands.Names(rig.Session.State), StringComparison.Ordinal);
        Assert.Equal(attacked ? 1 : 0, rig.LineCount("which nothing in them hurts"));
        Assert.Equal(0, rig.LineCount("is set aside: no swing of his hurts it"));
    }

    /// <summary>With a sword that hurts it the dirk stays where it is, and with nothing that does the golem is left alone.</summary>
    [RequiresDatsTheory]
    [InlineData(SlashAndThrust, true, true)]
    [InlineData(Fire, false, false)]
    public void His_hands_stay_as_they_are_when_no_other_weapon_does_better(uint type, bool dirk, bool kills)
    {
        using var rig = AtTheGolems(errand: false, attacked: true, type, dirk);

        Assert.Equal(kills, rig.RunUntil(() => rig.Kills > 0, 60));
        Assert.Empty(rig.HandSends);
        Assert.Equal(kills, rig.LineCount("is set aside: no swing of his hurts it") == 0);
    }

    /// <summary>
    /// No swing of his hurts the golem on him, and its blows go on. He fells the wisp beyond it all the same (weenie_properties_float 67 of 7126 is 0.3): a creature he can do nothing to does not hold him to the spot, however he moves.
    /// </summary>
    [RequiresDatsFact]
    public void A_creature_that_nothing_he_holds_hurts_does_not_keep_him_from_the_next()
    {
        const uint Wisp = 0x80001002, CursedWisp = 7126;
        using var rig = AtTheGolems(errand: false, attacked: true, Fire, dirk: false, r =>
        {
            r.PlaceCreature(Wisp, "Cursed Wisp", 14, 100, CursedWisp);
            r.AttacksPlayer(Wisp);
        });

        Assert.True(rig.RunUntil(() => rig.Kills > 0, 60), rig.Tail(60));
        Assert.All(rig.Attacks, a => Assert.Equal(Wisp, a.Target));
        Assert.Equal(1, rig.LineCount("is set aside: no swing of his hurts it"));
    }

    private HuntScriptRig AtTheGolems(bool errand, bool attacked, uint type, bool dirk, Action<HuntScriptRig>? also = null)
    {
        var step = QuestCatalog.Get("atlan-sword").Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);
        var (hunt, mote) = (new FightOptions { Seconds = 300, Loot = false }, step.Item!.Wcid!.Value);
        hunt = errand
            ? JourneyStations.DenFightOptions(QuestStation.FightSpec("hunt", step.Ground!, [mote], QuestStation.UntilItem(mote, step.Count!.Value)), hunt, [])
            : hunt with { Kills = 1, GroundForTest = GroundCatalog.Get(step.Ground!) };
        return HuntScriptRig.InAFight(hunt, Policies.Swordsman(), r =>
        {
            r.Session.UseSpellsFrom(dats.Dats);
            r.Session.UseStatTables(null, SkillTableData.Load(dats.Dats));
            r.WeaponShows = SwingRig.Profile(42, 30, 1.05, type);
            if (dirk)
            {
                r.SpareWeapon("Academy Dirk", 12750, SwingRig.Profile(18, 15, 1.0));
            }

            r.PlaceCreature(Golem, "Nubilous Golem", 3, 100, NubilousGolem);
            if (attacked)
            {
                r.AttacksPlayer(Golem);
            }

            also?.Invoke(r);
        });
    }
}
