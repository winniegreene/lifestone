using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Mage;

/// <content>The Atlan sword and the hunt for its motes: what his own weapon makes of the hunt's price (<see cref="SwingHunt"/>), and the made sword that waits for his skill.</content>
public sealed partial class RoleHandsTests
{
    // broad swords alike in all but the damage they do (ACE's DamageType: 0x3 slash and thrust, 0x8 cold, 0x40 lightning)
    private static HandItem Broad(string name, uint type) =>
        new(name, 31133, 0x1, EquipMask.MeleeWeapon, 100, 60, 50, 44) { DamageType = type, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 }, Value = 10 };

    private static QuestStep MoteHunt => QuestCatalog.Get("atlan-sword").Steps.Single(s => s.Kind == QuestStepKind.HuntUntil);

    /// <summary>
    /// The hunt is priced with the sword his hands take on its ground. The Nubilous Golem takes 0.1 of a slash, 0.85 of cold and all of lightning (weenie_properties_float 64 to 70 of 23082); the Cursed Wisp beside it takes no cold
    /// at all (7126), so a sword of cold stays in the pack and one of lightning does not. The corpses are the count over the chance a corpse has: 16 / 0.04.
    /// </summary>
    [RequiresDatsFact]
    public void The_mote_hunt_is_priced_with_the_sword_his_hands_take_on_its_ground()
    {
        using var dats = DatSet.Open();
        var ground = GroundCatalog.Get(MoteHunt.Ground!);
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(60));
        w.Hands.Wear(Broad("Broad Sword", 0x3));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Null(SwingHunt.Of(w.State, ground, MoteHunt, 16, out var why));
        Assert.Contains("no fight has read the swings yet", why, StringComparison.Ordinal);
        Assert.Contains("grind: not priced: ", SwingHunt.Line(w.State, ground, MoteHunt, 16), StringComparison.Ordinal);

        var worth = WeaponWorth.For(w.State);
        worth.On(GroundCatalog.Get("tusker-lodge"), dats, SkillTableData.Load(dats)); // the ground he stands on is another
        var slash = SwingHunt.Of(w.State, ground, MoteHunt, 16, out _)!;
        Assert.Equal(("Broad Sword", "Nubilous Golem", 400), (slash.Weapon, slash.Carrier, slash.Corpses));
        Assert.Equal(slash.KillSeconds + (worth.SecondsAKill(RoleHands.Wieldable(w.State).Single(), 7126)!.Value * 4 / 24), slash.CorpseSeconds, 6); // the walk reaches 4 of the wisps and 24 of the golems
        Assert.Equal(400 * slash.CorpseSeconds / 3600, slash.Hours, 6);
        Assert.Equal(slash.Hours / 2, SwingHunt.Of(w.State, ground, MoteHunt, 8, out _)!.Hours, 6);

        w.Reads(w.Hands.Give(Broad("Frost Broad Sword", 0x8)));
        Assert.Equal(slash, SwingHunt.Of(w.State, ground, MoteHunt, 16, out _));

        w.Reads(w.Hands.Give(Broad("Lightning Broad Sword", 0x40)));
        var lightning = SwingHunt.Of(w.State, ground, MoteHunt, 16, out _)!;
        Assert.Equal("Lightning Broad Sword", lightning.Weapon);
        Assert.True(lightning.KillSeconds < slash.KillSeconds / 4, $"{lightning} and {slash}");
        Assert.True(lightning.CorpseSeconds >= 210.0 / 24); // each of the 24 comes back 180 s and half a tick of 60 s after its death
        Assert.Contains("with 'Lightning Broad Sword' a Nubilous Golem falls in ", SwingHunt.Line(w.State, ground, MoteHunt, 16), StringComparison.Ordinal);

        worth.On(ground, dats, SkillTableData.Load(dats));
        Assert.Equal("Lightning Broad Sword", RoleHands.BetterInPack(w.State)?.Name);

        Assert.Null(SwingHunt.Of(w.State, ground, MoteHunt, 0, out _));
        Assert.Null(SwingHunt.Of(w.State, ground, MoteHunt with { Carriers = null }, 16, out _));
    }
}
