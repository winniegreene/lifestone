using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>What a weapon casts, a sword for later and a shield, on a corpse and in his pack.</summary>
public sealed partial class RoleHandsTests
{
    /// <summary>A sword he may not wield yet is kept while its skill or its level lies within ten levels of him, and one farther off is left. The sale keeps the same one.</summary>
    [RequiresDatsTheory]
    [InlineData(2, 44, 285, true, "skill 44 base 273 < 285")] // the raw skill of his weapon
    [InlineData(2, 44, 325, false, "325")]
    [InlineData(7, 0, 50, true, "level 40 < 50")]
    [InlineData(7, 0, 51, false, "51")]
    [InlineData(2, 6, 260, false, "skill 6")] // Melee Defense: his hands do not say how far off it is
    public void A_sword_he_can_wield_soon_is_kept_for_then(int type, int skill, int asks, bool kept, string why)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.Earned(40, XpTableData.Load(dats)));
        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-barracks"), dats, SkillTableData.Load(dats));
        w.Hands.Wear(SwordsmanSheet.Dirk);
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var find = w.OnACorpse(new HandItem("Flamberge", 1, 0x1, EquipMask.MeleeWeapon, 450, 40, 45, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [158] = type, [159] = skill, [160] = asks, [353] = 2 }, Value = 10 });
        var plan = w.Plan();

        Assert.Equal(kept ? [find] : [], plan.Kept);
        var line = Assert.Single(plan.DecisionLines());
        Assert.Contains(why, line, StringComparison.Ordinal);
        Assert.Equal(kept, line.Contains("kept to wield within 10 levels", StringComparison.Ordinal));

        w.TakesFromTheCorpse(find);
        Assert.Null(RoleHands.BetterInPack(w.State)); // it stays in the pack
        Assert.Equal(kept, RoleHands.Keeps(w.State).ContainsKey(find));
    }

    /// <summary>What his own shares so far promise of his raw weapon skill ten levels on, against what the simulator's build of him has there (<see cref="SwordsmanSheet.At"/>).</summary>
    [RequiresDatsTheory]
    [InlineData(10)]
    [InlineData(20)]
    [InlineData(30)]
    public void The_forecast_of_his_weapon_skill_is_what_his_build_reaches(int level)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.Earned(level, XpTableData.Load(dats)));
        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-barracks"), dats, SkillTableData.Load(dats));
        uint Raw(int at) => SwordsmanSheet.At(at).Skills.Single(s => s.Id == FighterTemplate.HeavyWeapons) is var s && SwordsmanSheet.At(at).Attributes.ToDictionary(a => a.Id, a => a.Start) is var a
            ? s.Init + s.Ranks + (uint)Math.Round((a[FighterTemplate.Strength] + a[FighterTemplate.Coordination]) / 3.0, MidpointRounding.AwayFromZero) : 0;

        Assert.InRange(WeaponWorth.For(w.State).PointsAhead(FighterTemplate.HeavyWeapons, 10)!.Value - (int)(Raw(level + 10) - Raw(level)), -1, 1); // the build buys whole ranks
    }

    /// <summary>One sword for later is enough: the better one takes the other's place, and one no better than what he holds is loot.</summary>
    [RequiresDatsFact]
    public void Of_the_swords_for_later_the_best_alone_is_kept()
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.Earned(40, XpTableData.Load(dats)));
        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-barracks"), dats, SkillTableData.Load(dats));
        w.Hands.Wear(SwordsmanSheet.Dirk);
        HandItem Later(string name, uint damage) => new(name, 1, 0x1, EquipMask.MeleeWeapon, 450, damage, 45, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [158] = 2, [159] = 44, [160] = 285, [353] = 2 }, Value = 10 };
        var (weak, good, best) = (w.Hands.Give(Later("Weak Sword", 8)), w.Hands.Give(Later("Good Sword", 40)), w.Hands.Give(Later("Best Sword", 50)));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        foreach (var guid in new[] { weak, good, best })
        {
            w.Reads(guid);
        }

        var keeps = RoleHands.Keeps(w.State);

        Assert.Equal((false, false, true), (keeps.ContainsKey(weak), keeps.ContainsKey(good), keeps.ContainsKey(best)));
    }

    /// <summary>With neither a sword nor his dirk in his pack, a sword for later is kept though the weapon he holds is worth more.</summary>
    [RequiresDatsFact]
    public void A_sword_for_later_is_kept_though_what_he_holds_is_better_and_no_sword()
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.Earned(40, XpTableData.Load(dats)));
        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-barracks"), dats, SkillTableData.Load(dats));
        w.Hands.Wear(new HandItem("Flaming Cestus", 4191, 0x1, EquipMask.MeleeWeapon, 100, 28, 20, 44) { Ints = new Dictionary<uint, int> { [353] = 1 } });
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var find = w.OnACorpse(new HandItem("Weak Sword", 1, 0x1, EquipMask.MeleeWeapon, 450, 8, 45, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [158] = 2, [159] = 44, [160] = 285, [353] = 2 }, Value = 10 });

        Assert.Equal([find], w.Plan().Kept);
    }

    /// <summary>
    /// Two swords alike but for what one of them casts once it is wielded: an aura on him (Blood Drinker IV, 12 damage), a cantrip on the weapon itself (Major Blood Thirst, 4) or a line on him (Heavy Weapon Mastery V). It has to have
    /// the mana, and a line of a caster is worth nothing to him. A looted weapon that casts asks its own skill of him too (LootGenerationFactory_Magic.cs <c>TryMutate_ItemSkillLimit</c> 177 @95ef426d).
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(1614u, 1000, 0, true)]
    [InlineData(2586u, 1000, 0, true)]
    [InlineData(422u, 1000, 0, true)]
    [InlineData(1614u, 0, 0, false)]
    [InlineData(1478u, 1000, 0, false)] // Hermetic Link IV
    [InlineData(1614u, 1000, 100, true)]
    [InlineData(2586u, 1000, 100, true)]
    [InlineData(1614u, 1000, 400, false)] // more than his Heavy Weapons at level 20
    public void What_a_weapon_casts_in_his_hand_counts(uint spell, int mana, int asks, bool taken)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(20));
        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-lodge"), dats, SkillTableData.Load(dats));
        var sword = new HandItem("Broad Sword", 31133, 0x1, EquipMask.MeleeWeapon, 450, 30, 45, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 }, Value = 10 };
        w.Hands.Wear(sword);
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var ints = new Dictionary<uint, int> { [47] = 6, [107] = mana, [108] = 1000, [353] = 2 };
        var find = w.OnACorpse(sword with { Name = "Magic Sword", Spells = [spell], Ints = asks == 0 ? ints : new Dictionary<uint, int>(ints) { [115] = asks, [176] = 44 } });

        Assert.Equal(taken ? [find] : [], w.Plan().Kept);
    }

    /// <summary>
    /// His sword casts Blood Drinker III on him, 8 damage, and does 14 by itself: 22 in his hand. A plain one that does more than 14 and less than 22 is no better, on a corpse or in his pack, as what his own casts leaves the hand
    /// with it. So it is where the ground is stated, from the first step of a run, and where it is not.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(15, true)]
    [InlineData(21, true)]
    [InlineData(15, false)]
    [InlineData(21, false)]
    public void What_the_sword_in_his_hand_casts_goes_with_it(int plain, bool ground)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(40));
        w.Hands.SpellTable = Lifestone.Data.Magic.SpellTableData.Load(dats).Spells;
        if (ground)
        {
            WeaponWorth.For(w.State).Expect(GroundCatalog.Get("tusker-cave"), dats, SkillTableData.Load(dats));
        }

        var sword = new HandItem("Takuba", 1, 0x1, EquipMask.MeleeWeapon, 450, (uint)plain, 45, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 }, Value = 10 };
        w.Hands.Wear(sword with { Name = "Bloody Takuba", Damage = 14, Spells = [1613], Ints = new Dictionary<uint, int> { [47] = 6, [107] = 1000, [108] = 1000, [115] = 100, [176] = 44, [353] = 2 } });
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var find = w.OnACorpse(sword);
        var plan = w.Plan();
        Assert.Empty(plan.Kept);
        Assert.Matches($@"damage [\d.]+ to {plain}, .*'Bloody Takuba': .*damage [\d.]+ to 22, ", Assert.Single(plan.DecisionLines()));

        w.TakesFromTheCorpse(find);
        Assert.Null(RoleHands.BetterInPack(w.State));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal("Bloody Takuba", w.Hands.Hands);
        Assert.DoesNotContain(find, RoleHands.Keeps(w.State).Keys);
    }

    /// <summary>While the ground has not judged his swords, how hard and fast each hits says which one he holds, and none is sold on its word.</summary>
    [RequiresDatsFact]
    public void No_sword_is_sold_before_the_ground_has_judged_it()
    {
        using var dats = DatSet.Open();
        var (w, skills) = (new World(), SkillTableData.Load(dats));
        w.R.H.Describe(SwordsmanSheet.At(40));
        var sword = new HandItem("Broad Sword", 31133, 0x1, EquipMask.MeleeWeapon, 450, 30, 45, 44) { Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 }, Value = 10 };
        var held = w.Hands.Wear(sword);
        var spare = w.Hands.Give(sword with { Damage = 20 });

        WeaponWorth.For(w.State).On(GroundCatalog.Get("holtburg-outskirts"), dats, skills); // no creature of it is in the bestiary in full
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal([held, spare], RoleHands.Keeps(w.State).Keys.Order());

        WeaponWorth.For(w.State).On(GroundCatalog.Get("tusker-lodge"), dats, skills);
        Assert.Equal([held], RoleHands.Keeps(w.State).Keys);
    }

    /// <summary>A shield that stops no more than his own stays on the corpse, though it casts a Major the keep-aside rule wants. His hands are the one judge of a shield.</summary>
    [RequiresDatsTheory]
    [InlineData(100, true)]
    [InlineData(400, false)]
    public void A_great_cantrip_makes_no_worse_shield_worth_a_look(int worn, bool taken)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(60));
        var (ground, spells) = (GroundCatalog.Get("tusker-barracks"), Lifestone.Data.Magic.SpellTableData.Load(dats).Spells);
        w.Hands.Wear(SwordsmanSheet.Dirk);
        w.Hands.Wear(SwordsmanSheet.Shield with { ArmorLevel = worn });
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        const uint MajorStrength = 2576;
        var find = w.OnACorpse(LootRows.KiteShield with { Spells = [MajorStrength], Ints = new Dictionary<uint, int>() }); // it has no mana left, so it casts nothing on him
        Assert.True(w.State.Appraisals.TryGet(find, out var read));
        var rule = KeepAsideRule.For(ground, w.State.Policy)!;
        Assert.Contains("Major Strength", rule.Match(0x2, read!, id => spells.TryGetValue(id, out var s) ? s.Name : null, CantripJudge.Of(w.State)), StringComparison.Ordinal);
        var rules = new MageLootRules(new MageLootThresholds { MinPayout = int.MaxValue, MinPayoutPerBurden = 100, KeepAside = rule }, spells);

        var plan = rules.Plan("Corpse of Tusker", "Hazzard", rules.ReadCorpse(w.State, w.State.Containers.Viewed!, () => Wardrobe.For(w.State).JudgeOn(ground, spells)), burden: 0, capacity: 20000, freeSlots: 10);

        Assert.Equal(taken ? [find] : [], plan.Kept);
    }

    /// <summary>
    /// A shield on a corpse goes on his arm when less of a blow passes it. ACE counts no more of it than his skill, here 171 at level 20, so of two over that the lighter one stays, and the one that casts a line on him goes first.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(20, 100, 500, 0u, 0, true)] // its armour level, the find's, the find's burden, its spell, the Melee Defense it asks
    [InlineData(100, 20, 100, 0u, 0, false)]
    [InlineData(240, 300, 900, 0u, 0, false)]
    [InlineData(240, 300, 900, 2583u, 0, true)] // Minor Strength
    [InlineData(240, 300, 900, 2583u, 100, true)]
    [InlineData(240, 300, 900, 2583u, 400, false)]
    public void The_shield_that_stops_the_most_goes_on_his_arm(int worn, int found, int burden, uint spell, int asks, bool taken)
    {
        using var dats = DatSet.Open();
        var w = new World();
        w.R.H.Describe(SwordsmanSheet.At(20));
        var (ground, spells) = (GroundCatalog.Get("tusker-lodge"), Lifestone.Data.Magic.SpellTableData.Load(dats).Spells);
        WeaponWorth.For(w.State).On(ground, dats, SkillTableData.Load(dats));
        float[] even = [1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f];
        w.Hands.Wear(SwordsmanSheet.Dirk);
        w.Hands.Wear(HandItem.RoundShield with { ArmorLevel = worn, Protections = even });
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));

        var ints = new Dictionary<uint, int> { [107] = 1000, [108] = 1000 };
        var find = w.OnACorpse(new HandItem("Kite Shield", 91, 0x2, EquipMask.Shield, (uint)burden, ArmorLevel: found) { Protections = even, Value = 10, Spells = spell == 0 ? [] : [spell], Ints = asks == 0 ? ints : new Dictionary<uint, int>(ints) { [115] = asks, [176] = 6 } });
        var plan = w.Plan(() => Wardrobe.For(w.State).JudgeOn(ground, spells));

        Assert.Equal(taken ? [find] : [], plan.Kept);
        Assert.Contains("for the hands: armour level ", Assert.Single(plan.DecisionLines()), StringComparison.Ordinal);

        w.TakesFromTheCorpse(find);
        Assert.Equal(taken ? find : null, RoleHands.BetterInPack(w.State)?.Guid);
        Assert.Equal(taken, RoleHands.Keeps(w.State).ContainsKey(find));
        Assert.Equal(HandsStatus.Done, w.Run(new HandsRun()));
        Assert.Equal(taken, RoleHands.InHand(w.State, find));
    }
}
