using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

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

    /// <summary>Whoever asks first after a login gets an answer: the asking reads the swings, so no fight has to come before it. A sword of fire hurts no Nubilous Golem (weenie_properties_float 67 of 23082 is 0).</summary>
    [RequiresDatsTheory]
    [InlineData("price")]
    [InlineData("line")]
    [InlineData("weapon")]
    public void The_hunt_is_judged_before_his_first_fight(string asked)
    {
        using var dats = DatSet.Open();
        var ground = GroundCatalog.Get(MoteHunt.Ground!);
        var w = new World { Dats = dats, SkillTable = SkillTableData.Load(dats) };
        w.R.H.Describe(SwordsmanSheet.At(60));
        w.Hands.Wear(Broad("Broad Sword", asked == "weapon" ? 0x10u : 0x3u));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var answer = asked switch
        {
            "price" => SwingHunt.Of(w, ground, MoteHunt, 16, out _)?.Carrier,
            "line" => SwingHunt.Line(w, ground, MoteHunt, 16),
            _ => SwingHunt.Unhurt(w, MoteHunt),
        };

        Assert.Contains("Nubilous Golem", answer, StringComparison.Ordinal);
    }

    /// <summary>
    /// A sword of lightning that is worse than his own on the ground he is on fells the golem of the motes sooner. While his errand hunts it he takes such a sword from a corpse, whatever it sells for, and no sale takes it; without the
    /// errand it is loot like any other.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_sword_the_errands_hunt_needs_stays_in_his_pack(bool hunts)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(60));
        w.Hands.Wear(Broad("Broad Sword", 0x3));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        var worth = WeaponWorth.For(w.State);
        worth.On(GroundCatalog.Get("tusker-barracks"), dats, SkillTableData.Load(dats));
        worth.Quarry = hunts ? [(23082, "Nubilous Golem")] : [];
        var lightning = Broad("Lightning Broad Sword", 0x40) with { Damage = 40 };

        var find = w.OnACorpse(lightning);
        Assert.Equal(hunts ? [find] : [], w.Plan().Kept);

        var held = w.Hands.Give(lightning);
        w.Reads(held);
        Assert.Null(RoleHands.BetterInPack(w.State));
        Assert.Equal(hunts, RoleHands.Keeps(w.State).TryGetValue(held, out var why) && why.StartsWith("kept for the hunt of the Nubilous Golem: a kill of it in ", StringComparison.Ordinal));
    }

    /// <summary>
    /// Made before his base Heavy Weapons is 325, the Minor Smoldering Atlan Sword lies in his pack: no choice of his hands takes it, and no sale does. The points that bring him there put it in his hand between two fights, for it fells
    /// the guards of his ground faster than what he holds.
    /// </summary>
    [RequiresDatsFact]
    public void The_made_sword_waits_in_his_pack_and_goes_into_his_hand_when_his_skill_gets_there()
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(60)); // base Heavy Weapons 323
        w.Hands.Wear(Broad("Broad Sword", 0x3));
        w.Hands.Wear(HandItem.RoundShield);
        w.Reads(w.Hands.Give(HandItem.MadeAtlanSword));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        var ground = GroundCatalog.Get("tusker-barracks");
        WeaponWorth.For(w.State).On(ground, dats, SkillTableData.Load(dats));

        var made = w.State.Objects.All.Single(o => o.Weenie.WeenieClassId == HandItem.MadeAtlanSword.Wcid);
        Assert.Null(RoleHands.BetterInPack(w.State));
        Assert.Contains("'Minor Smoldering Atlan Sword'", RoleHands.Pick(w.State, new Dictionary<uint, string>()).WeaponWhy, StringComparison.Ordinal);
        Assert.Equal("Broad Sword + Round Shield", w.Hands.Hands);
        Assert.Equal("quest-item", Lifestone.Client.Session.Quartermaster.SaleVerdict.Of(made.Guid, made, false, Lifestone.Client.Session.Quartermaster.SaleContext.For(w.State, ground, null, new Dictionary<uint, Lifestone.Data.Magic.SpellInfo>())).Rule);

        var skill = w.State.Self.Qualities.Skills[FighterTemplate.HeavyWeapons];
        w.R.Raw(AceWireWriters.PrivateUpdateSkill(1, new AceSkill(skill.Id, (ushort)(skill.Ranks + 1), skill.AdvancementClass, 0, skill.Init)));
        Assert.Null(RoleHands.BetterInPack(w.State));
        w.R.Raw(AceWireWriters.PrivateUpdateSkill(2, new AceSkill(skill.Id, (ushort)(skill.Ranks + 2), skill.AdvancementClass, 0, skill.Init)));
        Assert.Equal(made.Guid, RoleHands.BetterInPack(w.State)?.Guid);
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal("Minor Smoldering Atlan Sword + Round Shield", w.Hands.Hands);
    }

    private sealed partial class World
    {
        public DatSet? Dats { get; set; }

        public SkillTableData? SkillTable { get; set; }
    }
}
