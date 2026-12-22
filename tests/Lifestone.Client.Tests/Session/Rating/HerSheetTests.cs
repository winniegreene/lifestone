using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>Her sheet (docs/rating.md, "Her sheet"): ACE's rules the sheet adds to the client's reads, and the reader of a saved <c>sheet.json</c> on a synthetic file (no number of it is a game fact).</summary>
public sealed class HerSheetTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>ACE's <c>Player.GetNaturalResistance</c> (Player_Combat.cs:935-960 @95ef426d): none at 200 or less of base Strength and Endurance together, then down to a half at 500.</summary>
    [Theory]
    [InlineData(100u, 100u, 1.0)]
    [InlineData(150u, 150u, 1.0 - (100 / 300.0 * 0.5))]
    [InlineData(145u, 227u, 1.0 - (172 / 300.0 * 0.5))] // the level 81 fixture: 0.713, under which her protections' 0.35 stand
    [InlineData(250u, 250u, 0.5)]
    [InlineData(290u, 290u, 0.5)]
    public void Her_natural_resistance_is_ACE_s(uint strength, uint endurance, double expected) => Assert.Equal(expected, HerSheet.NaturalResistance(strength, endurance), 12);

    /// <summary>ACE's <c>Creature.GetResistanceMod</c> (Creature_Properties.cs:100-152): the stronger of a protection and the natural resistance, times a vulnerability.</summary>
    [Theory]
    [InlineData(0.35, 0.713, 0.35)] // a protection stronger than her natural resistance
    [InlineData(0.9, 0.713, 0.713)] // a weaker one: the natural resistance stands (the client's FightLines.ResistanceMod alone says 0.9)
    [InlineData(1.0, 0.713, 0.713)] // none: the client's read says 1
    [InlineData(1.5, 0.713, 0.713 * 1.5)] // a vulnerability on her natural resistance
    public void Her_resistance_is_the_stronger_of_protection_and_nature_times_a_vulnerability(double registry, double natural, double expected) =>
        Assert.Equal(expected, HerSheet.ResistanceOn(registry, natural), 12);

    /// <summary>Underwear is a layer of armour on the part it lies under (<c>BodyParts.GetCoverageMask</c>, BodyPart.cs:115-140).</summary>
    [Fact]
    public void Underwear_covers_the_outerwear_part_it_lies_under()
    {
        Assert.Equal(0x8u | 0x400u, HerSheet.LayerCoverage(0x8)); // UnderwearChest: OuterwearChest
        Assert.Equal(0x2u | 0x100u | 0x4u | 0x200u, HerSheet.LayerCoverage(0x2 | 0x4)); // breeches: upper and lower legs
        Assert.Equal(0x4000u, HerSheet.LayerCoverage(0x4000)); // a helm stays the head's
        Assert.Equal(GearCoverage.Body & 0x3F00u, HerSheet.LayerCoverage(HerSheet.UnderwearCoverage) & GearCoverage.Body);
    }

    private const string Sheet = """
        {
          "character": "Synthetic", "level": 50, "xp_modifier": 1.25,
          "attributes": [
            {"name": "Strength", "base": 150, "current": 160}, {"name": "Endurance", "base": 150, "current": 150}, {"name": "Quickness", "base": 60, "current": 60},
            {"name": "Coordination", "base": 60, "current": 60}, {"name": "Focus", "base": 200, "current": 200}, {"name": "Self", "base": 200, "current": 200}],
          "vitals": [{"name": "health", "max": 150}, {"name": "stamina", "max": 250}, {"name": "mana", "max": 350}],
          "skills": [
            {"name": "WarMagic", "current": 300}, {"name": "LifeMagic", "current": 300}, {"name": "CreatureEnchantment", "current": 250}, {"name": "ManaConversion", "current": 200},
            {"name": "MagicDefense", "current": 180}, {"name": "Run", "current": 200}],
          "spells": [27, 81, 6],
          "enchantments": [
            {"spell": 9001, "category": 109, "power": 100, "stat_type": 33574920, "stat_key": 67, "stat_value": 0.9},
            {"spell": 9002, "category": 103, "power": 100, "stat_type": 33574920, "stat_key": 66, "stat_value": 0.5},
            {"spell": 9003, "category": 106, "power": 100, "stat_type": 33574920, "stat_key": 68, "stat_value": 1.5},
            {"spell": 9004, "category": 115, "power": 100, "stat_type": 33595520, "stat_key": 0, "stat_value": 100},
            {"spell": 9005, "category": 37, "power": 100, "stat_type": 33591312, "stat_key": 6, "stat_value": 20},
            {"spell": 9006, "category": 97, "power": 100, "stat_type": 33574920, "stat_key": 5, "stat_value": 1.5},
            {"spell": 9007, "category": 156, "power": 100, "stat_type": 33591304, "stat_key": 169, "stat_value": 0.15},
            {"spell": 9008, "category": 195, "power": 100, "stat_type": 33574920, "stat_key": 171, "stat_value": 1.5}],
          "save": {
            "format": 1, "character_id": 1, "account_name": "synthetic", "wielded": [10, 11, 12],
            "tables": {
              "biota_properties_skill": [{"object_Id": 1, "type": 6, "init_Level": 5, "level_From_P_P": 0, "s_a_c": 1}],
              "biota_properties_int": [
                {"object_Id": 1, "type": 326, "value": 1},
                {"object_Id": 10, "type": 1, "value": 2}, {"object_Id": 10, "type": 4, "value": 1024}, {"object_Id": 10, "type": 28, "value": 100},
                {"object_Id": 11, "type": 1, "value": 4}, {"object_Id": 11, "type": 4, "value": 8}, {"object_Id": 11, "type": 28, "value": 0},
                {"object_Id": 12, "type": 1, "value": 32768}, {"object_Id": 12, "type": 45, "value": 16}, {"object_Id": 12, "type": 263, "value": 16}],
              "biota_properties_float": [
                {"object_Id": 10, "type": 15, "value": 1.0}, {"object_Id": 11, "type": 15, "value": 1.0},
                {"object_Id": 12, "type": 29, "value": 1.1}, {"object_Id": 12, "type": 152, "value": 1.2}, {"object_Id": 12, "type": 157, "value": 1.0}, {"object_Id": 12, "type": 144, "value": 0.1}],
              "biota_properties_string": [{"object_Id": 12, "type": 1, "value": "Synthetic Wand"}],
              "biota_properties_enchantment_registry": [
                {"object_Id": 11, "spell_Id": 9101, "spell_Category": 160, "power_Level": 250, "stat_Mod_Type": 33591300, "stat_Mod_Key": 28, "stat_Mod_Value": 200},
                {"object_Id": 11, "spell_Id": 9102, "spell_Category": 160, "power_Level": 200, "stat_Mod_Type": 33591300, "stat_Mod_Key": 28, "stat_Mod_Value": 150},
                {"object_Id": 11, "spell_Id": 9103, "spell_Category": 164, "power_Level": 250, "stat_Mod_Type": 33591304, "stat_Mod_Key": 15, "stat_Mod_Value": 1.5}]
            }
          }
        }
        """;

    [RequiresDatsFact]
    public void A_saved_fire_rend_uses_base_war_and_never_substitutes_current_skill()
    {
        var tables = HerTables.FromDats(fixture.Dats, "synthetic");
        var fire = RatingElements.IndexOf("fire");
        var rend = Sheet.Replace("\"type\": 263, \"value\": 16", "\"type\": 179, \"value\": 512", StringComparison.Ordinal);
        Assert.Equal(1, HerSheetFile.FromJson(rend, tables).Cleave[fire]);
        var read = rend.Replace("\"WarMagic\",", "\"WarMagic\", \"base\": 288,", StringComparison.Ordinal);
        Assert.Equal(2, HerSheetFile.FromJson(read, tables).Cleave[fire]);
    }

    /// <summary>A saved sheet read: her figures, and from her save's rows an untrained defence, each worn layer's armour with the enchantments on it, and her caster's terms.</summary>
    [RequiresDatsFact]
    public void A_saved_sheet_is_read_with_its_save_s_rows()
    {
        var her = HerSheetFile.FromJson(Sheet, HerTables.FromDats(fixture.Dats, "synthetic"));
        Assert.Equal(("Synthetic", 50, 300u, 300u, 250u), (her.Name, her.Level, her.WarMagic, her.LifeMagic, her.CreatureEnchantment));
        Assert.Equal((150u, 250u, 350u, 1.25), (her.HealthMax, her.StaminaMax, her.ManaMax, her.XpModifier));

        // an untrained defence is not among the figures: ACE's CreatureSkill.Current from the save's row, the dats' formula over her current attributes, her registry's +20 and Jack of All Trades' +5
        var formula = QualitiesSkills.Formula(MageTemplate.MeleeDefense)!.Value.Formula;
        Assert.True(formula.TryCalculate(60, 60, out var part));
        Assert.Equal(part + 5 + 20 + 5, her.Defence.Melee);
        Assert.Equal(180, her.Defence.Magic);
        Assert.NotNull(her.Defence.Missile);

        // her caster: fire's elemental 1.2 and cleaving 1 + 1; it is masterable, so ACE's 1.05; its defence 1.1 plus her aura's 0.15; her Mana Conversion 200 x (1 + 0.1 x her aura's 1.5)
        var fire = RatingElements.IndexOf("fire");
        Assert.Equal((1.2, 2.0, 1.0, 1.0), (her.Elemental[fire], her.Cleave[fire], her.Elemental[fire - 1], her.Cleave[fire - 1]));
        Assert.Equal(GearScore.MasteryBonus, her.DamageRating);
        Assert.Equal(1.25, her.MeleeDefenceMod, 6); // the aura's 0.15 is a float in the registry
        Assert.Equal(230u, her.ManaConversion);
        Assert.Equal(her.Defence.Melee!.Value * 1.25, her.EffectiveMeleeDefence!.Value, 4);

        // her armour against bludgeon: her body armour 100 everywhere; on her chest the vest's 100 x 1 and the shirt under it, 0 + the Impenetrability's 200 (the stronger of the two on it) times its protection 1 + the bane's 1.5, at ACE's most 2
        var parts = ArmorReport.HitShares.Select(p => p.Part).ToList();
        var bludgeon = RatingElements.IndexOf("bludgeon");
        Assert.Equal(ArmorReport.FactorOf(100 + 100 + (200 * 2.0)), her.ArmourOn(bludgeon, parts.IndexOf("chest")), 12);
        Assert.Equal(ArmorReport.FactorOf(100), her.ArmourOn(bludgeon, parts.IndexOf("head")), 12);

        // her resistances: natural 0.833 (150 + 150); the bludgeon protection 0.5 is stronger; the fire protection 0.9 is weaker; the cold vulnerability multiplies it
        var natural = HerSheet.NaturalResistance(150, 150);
        Assert.Equal((0.5, natural, natural * 1.5, natural), (her.Resistance[bludgeon], her.Resistance[fire], her.Resistance[RatingElements.IndexOf("cold")], her.Resistance[RatingElements.IndexOf("acid")]));
        Assert.Equal(natural * 1.5, her.SpellResistance(0x8));

        // her regeneration: the mana rate's multiplier 1.5
        Assert.Equal(VitalsPolicy.Regen(VitalsPolicy.ManaAtOne, 1.0, 1.5), her.ManaRegen, 12);
        Assert.Equal(CreaturePace.RunRate(200) * Lifestone.Data.Motion.MotionInterpreter.RunAnimSpeed, her.RunSpeed);

        // her book: Flame Bolt I and II and Heal Self I, each timed by the dats' cast gestures
        Assert.Equal(["Flame Bolt I", "Flame Bolt II"], her.Bolts.Select(b => b.Name));
        Assert.All(her.Bolts, b => Assert.True(b.Element == fire && b.CastChance > 0.99 && b.CastSeconds > 1 && b.Mana > 0));
        Assert.Equal(("Heal Self I", 1, MeasuredHeals.SelfSeed(1)), (her.Heal.Name, her.Heal.Level, her.Heal.Heal));
        Assert.Empty(her.Vulnerabilities);
        Assert.DoesNotContain(HerSheet.CastSecondsTodo, her.Todos);
        Assert.DoesNotContain(HerSheetFile.NoSaveTodo, her.Todos);
        Assert.Contains(HerSheet.DrainHealsTodo, her.Todos);
    }

    /// <summary>
    /// Her rest's casts and her heal are the levels the fight is offered: those she casts at <see cref="BuffOptions.DefaultCastChance"/> (FightRefill.Fill, the fight's dance levels, VitalsMeans.Pick). The
    /// refill takes the highest level it is offered, so with every level she holds on offer a Life Magic of 257 played Revitalize Self VII at its 4.7 % and the dance gave 0.08 mana a second, where Dora at 30
    /// pressed 5,362 mana in 968 s on the Tusker Retreat (docs/rating.md section 8, "Dora at 30").
    /// </summary>
    [RequiresDatsFact]
    public void Her_rest_and_her_heal_are_the_levels_she_casts_at_the_fight_s_bar()
    {
        var ids = BuffStatMods.StaminaToMana.Select(r => r.Id).Concat(BuffStatMods.Revitalize.Select(r => r.Id)).Concat(VitalsMeans.HealSelf);
        var held = Sheet.Replace("\"spells\": [27, 81, 6]", "\"spells\": [" + string.Join(", ", ids) + "]", StringComparison.Ordinal).Replace("\"LifeMagic\", \"current\": 300", "\"LifeMagic\", \"current\": 257", StringComparison.Ordinal);
        var her = HerSheetFile.FromJson(held, HerTables.FromDats(fixture.Dats, "synthetic"));
        Assert.Equal(257u, her.LifeMagic);
        Assert.Equal([1, 2, 3, 4, 5], her.Presses.Select(p => p.Level));
        Assert.Equal([1, 2, 3, 4, 5], her.Revitalizes.Select(p => p.Level));
        Assert.All(her.Presses, p => Assert.True(p.Chance >= BuffOptions.DefaultCastChance));
        Assert.Equal((5, true), (her.Heal.Level, her.Heal.CastChance >= BuffOptions.DefaultCastChance));
        Assert.True(her.Rest.PressesPerSecond > 3, $"the dance gives {her.Rest.PressesPerSecond:0.##} mana a second");
    }

    /// <summary>A sheet written before fight-sim kept the save says what it could not read, and reads the rest.</summary>
    [RequiresDatsFact]
    public void A_sheet_with_no_save_names_what_it_did_not_read()
    {
        var cut = Sheet[..Sheet.IndexOf("\"save\"", StringComparison.Ordinal)].TrimEnd().TrimEnd(',') + "}";
        var her = HerSheetFile.FromJson(cut, HerTables.FromDats(fixture.Dats, string.Empty));
        Assert.Contains(HerSheetFile.NoSaveTodo, her.Todos);
        Assert.Null(her.Defence.Melee);
        Assert.Equal((1.0, 1.0, 200u), (her.MeleeDefenceMod, her.DamageRating, her.ManaConversion));
        Assert.Equal(1.0, her.ArmourOn(2, 1));
        Assert.Equal(2, her.Bolts.Length);
    }

    /// <summary>
    /// Her cast seconds are ACE's: the gestures, then the fixed second of recoil ACE waits before it frees a player who is not a PK type (<c>Player.FinishCast</c>, Player_Magic.cs:982 @95ef426d), not the motion
    /// table's link back to Ready, which gave Inferno's Gift 3.3007 s and Adja's Intervention 3.3174 s. The simulator's fight plays the opener's cast at 3.73 s (<c>fight-sim matchup 14800 --her Qwinnie</c>,
    /// <c>cache/m6/b31-scarabs/sim-q-14800.txt</c>: "its debuff cast seconds 3.73 s").
    /// </summary>
    [RequiresDatsFact]
    public void Her_cast_seconds_end_with_ACE_s_fixed_second_of_recoil()
    {
        var tables = HerTables.FromDats(fixture.Dats, "qwinnie");
        Assert.Equal(3.7341, tables.CastSeconds!(2170)!.Value, 4);
        Assert.Equal(3.1507, tables.CastSeconds!(2073)!.Value, 4);
    }

    /// <summary>
    /// The recoil reaches the kill: against one Armored Tusker (11540) her kill behind Inferno's Gift takes each of the opener's tries 0.4334 s longer than with the gesture's link back to Ready
    /// (3.7341 s against 3.3007 s, the test above).
    /// </summary>
    [RequiresDatsFact]
    public void The_recoil_lengthens_a_kill_behind_her_vulnerability()
    {
        var tables = HerTables.FromDats(fixture.Dats, "qwinnie");
        var linked = tables with { CastSeconds = id => id == 2170 ? 3.3007 : tables.CastSeconds!(id) };
        HashSet<uint> book = [85, 2128, 2170]; // Flame Bolt VI and VII, Inferno's Gift
        var read = new HerRead("recoil", 81) { WarMagic = 390, LifeMagic = 400, ManaConversion = 274, StaminaMax = 408, ManaMax = 417, Knows = book.Contains };
        var tusker = Bestiary.Find(11540)!;
        var (her, link) = (KindRating.Of(HerSheet.Build(read, tables), tusker).Best, KindRating.Of(HerSheet.Build(read, linked), tusker).Best);

        Assert.True(her.Vulnerable && link.Vulnerable);
        var tries = (her.SecondsPerKill - link.SecondsPerKill) / (3.7341 - 3.3007);
        Assert.True(tries >= 1 - 1e-3, $"the opener's tries {tries:0.###}");
    }

    /// <summary>Her book's war spells of one projectile are all read, by shape and level; a blast is not one. Her vulnerability is the level her fight opens with, and her rest's casts are her book's.</summary>
    [RequiresDatsFact]
    public void Her_whole_book_is_read()
    {
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var (five, six, seven) = (tables.Debuffs.Find(DebuffKind.FireVulnerability, 5)!.Value, tables.Debuffs.Find(DebuffKind.FireVulnerability, 6)!.Value, tables.Debuffs.Find(DebuffKind.FireVulnerability, 7)!.Value);
        HashSet<uint> book = [85, 2744, 1801, 118, five.Id, six.Id, seven.Id, 1680, 1681, 1181, 1182]; // Flame Bolt, Arc, Streak and Blast VI; Fire Vulnerability V to VII; Stamina to Mana Self V and VI; Revitalize Self V and VI
        var read = new HerRead("book", 60) { WarMagic = 300, LifeMagic = seven.Power - 51, ManaConversion = 200, StaminaMax = 300, ManaMax = 300, Knows = book.Contains };
        var her = HerSheet.Build(read, tables);

        Assert.Equal(["Flame Bolt VI", "Flame Arc VI", "Flame Streak VI"], her.Bolts.Select(b => b.Name));
        Assert.All(her.Bolts, b => Assert.Equal((RatingElements.IndexOf("fire"), 6), (b.Element, b.Level)));
        Assert.Equal((her.Bolts[0].MinDamage, her.Bolts[0].MaxDamage), (her.Bolts[1].MinDamage, her.Bolts[1].MaxDamage));
        Assert.True(her.Bolts[2].CastSeconds < her.Bolts[0].CastSeconds); // a streak has no windup (FastCast)

        // level VII is over her skill by more than 50, where ACE gives no cast chance (Player_Magic.cs GetCastingPreCheckStatus); VI is under the fight's bar, so the fight opens with V
        Assert.True(seven.Power > read.LifeMagic + 50);
        Assert.True(GearCasts.Chance(read.LifeMagic, six.Power) < tables.FightCastChance);
        Assert.Equal([five.Name], her.Vulnerabilities.Select(v => v.Name));

        // her rest's casts are the levels she casts at the fight's bar: level VI, a point over her skill, is not offered to the fight's dance or its refill
        Assert.Equal((1, 1, 5, 5), (her.Presses.Length, her.Revitalizes.Length, her.Presses[0].Level, her.Revitalizes[0].Level));
        Assert.True(her.Rest.PressesPerSecond > 0 && her.Rest.Revitalizes > 0);
        Assert.DoesNotContain(HerSheet.ManaDrinksTodo, her.Todos);
        Assert.Contains(HerSheet.ManaDrinksTodo, HerSheet.Build(read with { Knows = id => id != 1680 && book.Contains(id) }, tables).Todos);
    }

    /// <summary>
    /// Her vulnerability on an element is the one her fight opens with (<c>FightScenario.ChooseOpenerLevel</c>): the highest level under the fight's cap, the highest war level she casts at the fight's chance
    /// (<c>FightScenario.PlanCap</c>'s live cap, <see cref="SpellPlan.LevelAt(uint, double)"/>), whose own chance reaches that chance. A level she casts less often opens no kill, however strong.
    /// </summary>
    /// <param name="lifeOverSeven">Her Life Magic less level VII's power: 32 is a chance of 0.904, Qwinnie's at level 60 (Life Magic 357, <c>fight-sim matchup 11540</c>), 43 one of 0.953.</param>
    /// <param name="warMagic">Her War Magic: 371 casts war level VII at 0.95, 330 level VI, 280 level V.</param>
    /// <param name="fightChance">The fight's chance: the level up job's 0.95, or a command line's <c>--buff-cast-chance</c>.</param>
    /// <param name="level">The level the fight opens with.</param>
    [RequiresDatsTheory]
    [InlineData(43, 371u, 0.95, 7)]
    [InlineData(32, 371u, 0.95, 6)] // Qwinnie at 60: Inferno's Gift at 90 %, so her fight casts Fire Vulnerability Other VI (live run m6r5, 2026-12-07 04:46:44.817 UTC: the opener's try names VI)
    [InlineData(32, 371u, 0.90, 7)]
    [InlineData(43, 330u, 0.95, 6)]
    [InlineData(43, 280u, 0.95, 5)]
    [InlineData(-20, 371u, 0.95, 5)] // VI under the bar too (its power is 25 under VII's)
    public void Her_vulnerability_is_the_level_her_fight_opens_with(int lifeOverSeven, uint warMagic, double fightChance, int level)
    {
        var tables = HerTables.FromDats(fixture.Dats, string.Empty) with { FightCastChance = fightChance };
        var levels = Enumerable.Range(5, 3).Select(l => tables.Debuffs.Find(DebuffKind.FireVulnerability, l)!.Value).ToArray();
        HashSet<uint> book = [85, .. levels.Select(v => v.Id)];
        var read = new HerRead("opener", 60) { WarMagic = warMagic, LifeMagic = (uint)(levels[2].Power + lifeOverSeven), ManaMax = 300, Knows = book.Contains };
        var her = HerSheet.Build(read, tables);
        var fire = Assert.Single(her.Vulnerabilities);
        Assert.Equal((RatingElements.IndexOf("fire"), level), (fire.Element, fire.Level));
        Assert.True(fire.CastChance >= fightChance);
    }

    /// <summary>Her heal, her dance's presses and her refill are the levels her fight casts at its chance (<c>FightDrain.Fill</c>'s <c>VitalsMeans.Pick</c>, <c>FightScenario.FillDanceLevels</c>, <c>FightRefill.Fill</c>).</summary>
    /// <param name="lifeOverSeven">Her Life Magic less Heal Self VII's power: 35 is a chance of 0.92.</param>
    /// <param name="fightChance">The fight's chance.</param>
    /// <param name="level">The Heal Self level of her sheet.</param>
    [RequiresDatsTheory]
    [InlineData(35, 0.95, 6)]
    [InlineData(35, 0.90, 7)]
    [InlineData(45, 0.95, 7)]
    public void Her_heal_is_the_level_her_fight_casts(int lifeOverSeven, double fightChance, int level)
    {
        var tables = HerTables.FromDats(fixture.Dats, string.Empty) with { FightCastChance = fightChance };
        var seven = tables.Spell(VitalsMeans.HealSelf[6])!;
        HashSet<uint> book = [85, VitalsMeans.HealSelf[5], VitalsMeans.HealSelf[6]];
        var her = HerSheet.Build(new HerRead("heal", 60) { WarMagic = 371, LifeMagic = (uint)(seven.Power + lifeOverSeven), ManaMax = 300, Knows = book.Contains }, tables);
        Assert.Equal(level, her.Heal.Level);
        Assert.True(her.Heal.CastChance >= fightChance);
    }

    /// <summary>The world database's rows agree with the client's older table wherever both hold a spell of one projectile, and the table's count is the bound <see cref="KindRating.MostLines"/> is made of.</summary>
    [Fact]
    public void The_one_projectile_rows_agree_with_the_war_picker_s_table()
    {
        Assert.Equal(WarProjectileRows.Count, WarProjectileRows.All.Count);
        Assert.Equal(WarProjectileRows.Count * 8, KindRating.MostLines);
        var shared = 0;
        foreach (var old in WarSpellData.Rows.Where(r => r.Projectiles == 1))
        {
            Assert.True(WarProjectileRows.TryGet(old.Id, out var row), $"spell {old.Id}");
            Assert.Equal((old.BaseIntensity, old.BaseIntensity + old.Variance, old.SpeedMetresPerSecond), (row.MinDamage, row.MaxDamage, row.SpeedMetresPerSecond));
            shared++;
        }

        Assert.True(shared >= 7 * 8); // the seven bolt lines at least
        Assert.All(WarProjectileRows.All, r => Assert.InRange(r.Element, 0, RatingElements.Count - 1));
    }
}
