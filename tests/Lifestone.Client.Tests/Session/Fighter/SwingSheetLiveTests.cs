using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.CharacterCreation;
using Lifestone.Data.Tests;

namespace Lifestone.Client.Tests.Session.Fighter;

/// <summary>His side of a swing out of the live state: the figures the simulator swings with, and a name for each one the state does not hold.</summary>
public sealed class SwingSheetLiveTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint AttackType = 47, ResistMagic = 36, ImbuedEffect = 179, Slayer = 166, CriticalFrequency = 147, IgnoreArmour = 155, ResistanceModifier = 157, ResistanceModifierType = 263;

    private SkillTableData Skills => SkillTableData.Load(fixture.Dats);

    private SwingSheetRead Read(SwingRig rig) => SwingSheetLive.Of(rig.State, Skills);

    /// <summary>Him at level 35 with the Sword of Lost Light and the Superior Shield, the sword not appraised yet.</summary>
    private SwingRig Level35(params uint[] on)
    {
        var rig = new SwingRig(fixture.Dats);
        Is(rig, on);
        rig.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        rig.Has(SwingRig.Shield, "Superior Shield", 450, armour: true);
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        rig.Wields(SwingRig.Shield, EquipMask.Shield);
        rig.Shows(SwingRig.Shield, null);
        return rig;
    }

    private static void Is(SwingRig rig, uint[] on, params (uint, int)[] ints) => rig.Is(185, 183, 90, 95, 256, on, ints);

    [RequiresDatsTheory] // his Strength, Coordination, Quickness, Endurance and Heavy Weapons before the enchantments, as fight-sim's her prints them at each level
    [InlineData(6, "bot", 106, 105, 15, 16, 105)]
    [InlineData(6, "self", 106, 106, 15, 16, 108)]
    [InlineData(12, "bot", 121, 119, 28, 31, 148)]
    [InlineData(12, "self", 121, 119, 28, 31, 148)]
    [InlineData(35, "bot", 185, 183, 90, 95, 256)]
    [InlineData(35, "self", 185, 183, 91, 95, 257)]
    [InlineData(60, "bot", 217, 215, 123, 127, 323)]
    [InlineData(60, "self", 217, 215, 123, 127, 323)]
    public void The_live_state_gives_the_sheet_the_simulator_swings_with(int level, string buffs, int strength, int coordination, int quickness, int endurance, int heavy)
    {
        var simulators = SwingSimulatorTests.Him(level, buffs);
        var (top, offence, time) = SwingSimulatorTests.WeaponOf(level, buffs);
        var rig = new SwingRig(fixture.Dats);
        rig.Is(strength, coordination, quickness, endurance, heavy, [.. SwingRig.Plate, .. level == 35 ? SwingRig.SwordOwn : [], .. buffs == "bot" ? SwingRig.Round : []]);
        rig.Has(SwingRig.Sword, "a sword", level < 35 ? 50 : level < 60 ? 450 : 600);
        rig.Has(SwingRig.Shield, "a shield", level < 35 ? 690 : 450, armour: true);
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        rig.Wields(SwingRig.Shield, EquipMask.Shield);
        rig.Shows(SwingRig.Shield, null);
        var own = level switch { 35 => new (uint, double)[] { (CriticalFrequency, 0.25) }, 60 => [(ResistanceModifier, 1), (ResistanceModifierType, 0x10)], _ => [] };
        rig.Shows(SwingRig.Sword, SwingRig.Profile(top, time, offence, simulators.Weapon.DamageType, simulators.Weapon.Variance), level == 60 ? "Of Atlan make. " + GearScore.ToughToMaster : string.Empty, [(AttackType, 0x6), .. own]);

        var (sheet, unknown) = Read(rig);
        Assert.Empty(unknown);
        Assert.Equal(level == 60 ? 2 : 1, sheet!.Weapon.Cuts[0x10]);
        var plain = simulators.Weapon with { Cuts = sheet.Weapon.Cuts, Name = "a sword" };
        Assert.Equal(simulators with { Weapon = plain }, sheet);
    }

    [RequiresDatsTheory] // the Sword of Lost Light does 22 at a time of 30 and an offence of 1.05 (weenie_properties_int 44 and 49, _float 62); ACE shows it with the auras he had when it was appraised
    [InlineData("none", "round", 22, 30, 1.05, 44, 0, 1.22)]
    [InlineData("none", "sword's own", 22, 30, 1.05, 34, 0, 1.15)]
    [InlineData("sword's own", "round", 34, 0, 1.15, 44, 0, 1.22)]
    [InlineData("round", "round", 44, 0, 1.22, 44, 0, 1.22)]
    [InlineData("none", "none", 22, 30, 1.05, 22, 30, 1.05)]
    [InlineData("sword's own", "none", 34, 5, 1.15, 22, 35, 1.05)] // one of a time of 35, as the Atlan sword's
    public void The_auras_he_had_at_the_appraisal_come_out_and_the_ones_he_has_now_go_in(string then, string now, uint damage, uint time, double offence, double top, uint speed, double attack)
    {
        static uint[] Auras(string which) => which switch { "round" => [.. SwingRig.SwordOwn, .. SwingRig.RoundAuras], "none" => [], _ => SwingRig.SwordOwn };
        var rig = Level35(Auras(then));
        rig.Shows(SwingRig.Sword, SwingRig.Profile(damage, time, offence), string.Empty, (AttackType, 0x6));
        Is(rig, Auras(now));
        var (sheet, unknown) = Read(rig);
        Assert.Empty(unknown);
        Assert.Equal((top, SwingMath.AnimationSpeed(90, speed), SwingMath.AttackSkill(261, attack)), (sheet!.Weapon.Top, sheet.AnimationSpeed, sheet.Attack));
    }

    [RequiresDatsFact]
    public void A_sword_that_takes_no_enchantment_takes_the_aura_on_its_speed_alone()
    {
        // WorldObject_Weapon.IsEnchantable: ResistMagic 9999; GetWeaponSpeed asks for no such thing
        var rig = Level35(SwingRig.RoundAuras);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 90, 1.05), string.Empty, (AttackType, 0x6), (ResistMagic, 9999));
        var sheet = Read(rig).Sheet!;
        Assert.Equal((22.0, SwingMath.AnimationSpeed(90, 20), SwingMath.AttackSkill(261, 1.05)), (sheet.Weapon.Top, sheet.AnimationSpeed, sheet.Attack));
    }

    [RequiresDatsFact]
    public void A_fist_weapon_is_swung_in_the_stance_of_bare_hands_beside_a_shield_too()
    {
        // the Flaming Cestus: weenie_properties_int 44, 45, 47, 49 and 353 of 4191. The server's SwordShieldCombat holds no punch
        var rig = Level35();
        rig.Shows(SwingRig.Sword, SwingRig.Profile(4, 20, 1, type: 0x10), string.Empty, (AttackType, 0x1), (AppraisalIds.WeaponType, 1));
        var sheet = Read(rig).Sheet!;
        Assert.Equal(CombatStances.HandCombat, sheet.Stance);
        var swing = SwingChoice.Of(sheet, SwingTarget.Of(7, Skills, []), SwingMotions.For(fixture.Dats)!);
        Assert.NotNull(swing.Choice);
        Assert.Contains("punch aimed", swing.Why, StringComparison.Ordinal);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(4, 20, 1, type: 0x10), string.Empty, (AttackType, 0x6), (AppraisalIds.WeaponType, 2));
        Assert.Equal(CombatStances.SwordShieldCombat, Read(rig).Sheet!.Stance);
    }

    [RequiresDatsFact]
    public void Without_a_figure_every_swing_needs_there_is_no_sheet_and_the_figure_is_named()
    {
        var rig = new SwingRig(fixture.Dats);
        void Lacks(string todo, SkillTableData? skills)
        {
            var (sheet, unknown) = SwingSheetLive.Of(rig.State, skills);
            Assert.Null(sheet);
            Assert.StartsWith($"TODO({todo}): ", Assert.Single(unknown), StringComparison.Ordinal);
        }

        Is(rig, []);
        Lacks("swing-hands", Skills); // nothing in his hands
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        Lacks("swing-hands-unread", Skills); // the server has not described it
        rig.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        Lacks("swing-weapon-unread", Skills);

        rig = new SwingRig(fixture.Dats);
        Is(rig, SwingRig.RoundAuras);
        rig.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1.05), string.Empty, (AttackType, 0x6));
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        Assert.Empty(Read(rig).Unknown); // shown in his pack, where ACE leaves his auras out (WeaponProfile asks for a wielder)
        rig.Shows(SwingRig.Sword, SwingRig.Profile(44, 0, 1.22), string.Empty, (AttackType, 0x6));
        Lacks("swing-skill-unread", null);
        Assert.Equal(CombatStances.SwordCombat, Read(rig).Sheet!.Stance);

        Is(rig, SwingRig.SwordOwn);
        Assert.Empty(Read(rig).Unknown); // 0 is all ACE shows of a time an aura takes under it, and what it showed in his pack still tells it
        Is(rig, SwingRig.RoundAuras);
        Assert.NotNull(Read(rig).Sheet);

        rig.Has(SwingRig.Helm, "a wand", 50);
        rig.Wields(SwingRig.Helm, EquipMask.Held);
        Lacks("swing-hands", Skills);
    }

    [RequiresDatsFact]
    public void What_the_figures_leave_out_is_named_beside_them()
    {
        var rig = Level35();
        rig.Has(SwingRig.Helm, "Pathwarden Helm", 100, armour: true);
        rig.Wields(SwingRig.Helm, EquipMask.HeadWear);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1.05), string.Empty, (AttackType, 0x6), (Slayer, 3), (IgnoreArmour, 1));
        var (sheet, unknown) = Read(rig);
        Assert.NotNull(sheet);
        Assert.Equal(["TODO(swing-worn-unread)", "TODO(swing-slayer-bonus)", "TODO(swing-armour-cleaving)"], unknown.Select(u => u.Split(':')[0]));
        Assert.Contains("the Pathwarden Helm he wears", unknown[0], StringComparison.Ordinal);
    }

    [RequiresDatsFact]
    public void His_ratings_are_his_own_and_those_of_what_he_wears()
    {
        // Creature_Rating.cs: GetDamageRating, GetCritRating, GetCritDamageRating; PropertyInt.cs for the ids. An augmentation to damage counts three times
        var rig = Level35();
        Is(rig, [], (307, 3), (309, 1), (333, 2), (313, 1), (298, 1), (314, 2), (299, 1), (335, 1));
        rig.Has(SwingRig.Helm, "a helm", 100, armour: true);
        rig.Wields(SwingRig.Helm, EquipMask.HeadWear);
        rig.Shows(SwingRig.Helm, null, string.Empty, (370, 4), (372, 2), (374, 3));
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1.05), string.Empty, (AttackType, 0x6));
        var sheet = Read(rig).Sheet!;
        Assert.Equal((3 + 3 + 2 + 4 + 5, 2 + 3 + 1 + 3), (sheet.DamageRating, sheet.CriticalDamageRating)); // 5 for a mastered weapon
        Assert.Equal(0.1 + 0.04, sheet.Weapon.CriticalChance, 9);
    }

    [RequiresDatsFact]
    public void An_imbue_is_read_by_his_skill_without_enchantments_and_the_better_of_it_and_the_weapon_s_own_counts()
    {
        // ACE.Entity/Enum/ImbuedEffectType.cs: CriticalStrike 0x1, CripplingBlow 0x2, ArmorRending 0x4, FireRending 0x200, IgnoreAllArmor 0x80000000. His Heavy Weapons is 256 before the enchantments
        SwingWeapon With(uint imbue, params (uint, double)[] own)
        {
            var rig = Level35(SwingRig.Round);
            rig.Shows(SwingRig.Sword, SwingRig.Profile(44, 0, 1.22, 0x10), string.Empty, [(AttackType, 0x6), (ImbuedEffect, unchecked((int)imbue)), .. own]);
            return Read(rig).Sheet!.Weapon;
        }

        Assert.Equal(156 / 600.0, With(0x1, (CriticalFrequency, 0.25)).CriticalChance, 9);
        Assert.Equal(0.3, With(0x1, (CriticalFrequency, 0.3)).CriticalChance, 9);
        Assert.Equal(216 / 60.0, With(0x2).CriticalMultiplier, 9);
        Assert.Equal([1, 1 - (96 / 400.0), 0], new[] { 0u, 0x4u, 0x80000000u }.Select(i => Math.Round(With(i).ArmourLeft, 9)));
        Assert.Equal((256 / 160.0, 1.0), (With(0x200).Cuts[0x10], With(0x200).Cuts[0x1]));
        Assert.Equal(2, With(0x200, (ResistanceModifier, 1), (ResistanceModifierType, 0x10)).Cuts[0x10]);
    }

    [RequiresDatsFact]
    public void A_weapon_of_a_retired_skill_is_swung_with_his_best_of_the_three_in_its_place()
    {
        // SkillExtensions.RetiredMelee, Player_Combat.GetHighestMeleeSkill: a weapon of the old Sword skill (11) with his Heavy Weapons, and one of Light Weapons (45) with that, which he has not trained
        uint Attack(uint skill)
        {
            var rig = Level35();
            rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1, skill: skill), string.Empty, (AttackType, 0x6));
            return Read(rig).Sheet!.Attack;
        }

        Assert.Equal((261u, 261u), (Attack(44), Attack(11)));
        Assert.InRange(Attack(45), 1u, 260u);
    }

    [RequiresDatsFact]
    public void A_sword_read_in_his_pack_is_swung_in_his_hand_and_after_a_death_has_taken_his_auras()
    {
        var rig = new SwingRig(fixture.Dats);
        Is(rig, SwingRig.RoundAuras);
        rig.Has(SwingRig.Sword, "Sword of Lost Light", 450);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1.05), string.Empty, (AttackType, 0x6));
        rig.Wields(SwingRig.Sword, EquipMask.MeleeWeapon);
        void Swings(double top, uint time, double offence)
        {
            var read = Read(rig);
            Assert.Empty(read.Unknown);
            Assert.Equal((WeaponReading.Enough, top, SwingMath.AnimationSpeed(90, time), SwingMath.AttackSkill(261, offence)), (read.Reading, read.Sheet!.Weapon.Top, read.Sheet.AnimationSpeed, read.Sheet.Attack));
            Assert.NotNull(new SwingChoice(fixture.Dats, new RecordingLogSink()).At(rig.State, Skills, 1629).Choice);
        }

        Swings(44, 0, 1.22);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(44, 0, 1.22), string.Empty, (AttackType, 0x6)); // read again in his hand, where the aura hides its time of 30
        Swings(44, 0, 1.22);
        Is(rig, []); // a death purges every enchantment (Player_Death.cs)
        Swings(22, 30, 1.05);
    }

    [RequiresDatsFact]
    public void A_time_an_aura_hid_is_taken_at_the_most_it_may_be_until_an_appraisal_tells_it()
    {
        var rig = Level35(SwingRig.RoundAuras);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(44, 0, 1.22), string.Empty, (AttackType, 0x6));
        Assert.Equal((WeaponReading.Enough, 0), (Read(rig).Reading, Read(rig).Unknown.Count));
        Is(rig, []);
        var read = Read(rig);
        Assert.StartsWith("TODO(swing-weapon-time): ", Assert.Single(read.Unknown), StringComparison.Ordinal);
        Assert.Equal((WeaponReading.Better, 22.0, SwingMath.AnimationSpeed(90, 70)), (read.Reading, read.Sheet!.Weapon.Top, read.Sheet.AnimationSpeed)); // the round's aura takes 70
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1.05), string.Empty, (AttackType, 0x6));
        read = Read(rig);
        Assert.Empty(read.Unknown);
        Assert.Equal((WeaponReading.Enough, SwingMath.AnimationSpeed(90, 30)), (read.Reading, read.Sheet!.AnimationSpeed));
    }

    [RequiresDatsFact]
    public void A_sword_shown_with_no_time_and_no_aura_is_swung_as_one_that_states_none_and_not_asked_about_again()
    {
        // WeaponProfile.GetWeaponSpeed shows 0 for both; WorldObject_Weapon.defaultSpeed is 40
        var rig = Level35();
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 0, 1.05), string.Empty, (AttackType, 0x6));
        var read = Read(rig);
        Assert.StartsWith("TODO(swing-weapon-no-time): ", Assert.Single(read.Unknown), StringComparison.Ordinal);
        Assert.Equal((WeaponReading.Enough, SwingMath.AnimationSpeed(90, 40)), (read.Reading, read.Sheet!.AnimationSpeed));
        Is(rig, SwingRig.RoundAuras);
        read = Read(rig);
        Assert.Empty(read.Unknown); // less 70 it is 0 either way
        Assert.Equal(SwingMath.AnimationSpeed(90, 0), read.Sheet!.AnimationSpeed);
    }

    [RequiresDatsFact]
    public void A_cast_on_a_strike_a_piece_not_described_and_a_stamina_not_sent_are_named()
    {
        var rig = Level35();
        (rig.Casts, rig.SendsStamina) = (2, false);
        Is(rig, []);
        rig.Wields(SwingRig.Helm, EquipMask.HeadWear);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(22, 30, 1.05), string.Empty, (AttackType, 0x6));
        var read = Read(rig);
        Assert.NotNull(read.Sheet);
        Assert.Null(read.Stamina);
        Assert.Equal(["TODO(swing-cast-on-strike)", "TODO(swing-worn-undescribed)", "TODO(swing-stamina-unread)"], read.Unknown.Select(u => u.Split(':')[0]));
        Assert.Contains("at HeadWear", read.Unknown[1], StringComparison.Ordinal);

        (rig.SendsStamina, rig.Stamina) = (true, 40);
        Is(rig, []);
        Assert.Equal(new SwingStamina(40, 95, 1.5), Read(rig).Stamina); // the most is his Endurance; 1.5 is what fight-sim's her prints for every 5 s
    }
}
