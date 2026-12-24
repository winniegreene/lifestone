using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Fighter;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>One who swings read into a sheet three ways: from the live state, from a sheet the simulator saved, and from the sheet's own file.</summary>
public sealed class SwordsmanReadDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint GoldenbackTusker = 235, TuskerCrimsonback = 1627, DrudgeSkulker = 7;

    /// <summary>
    /// Him at 12 as the simulator writes him: his figures under the buff bot's round, the auras on his weapon, and his save's rows of the dirk (12750), the shield (93) and a kit (628), by the ids of <c>weenie_properties_int</c> and
    /// <c>_float</c>.
    /// </summary>
    private const string Saved = """
        {
          "character": "Synthetic", "level": 12, "xp_modifier": 1.04,
          "attributes": [
            {"name": "Strength", "base": 121, "current": 161}, {"name": "Endurance", "base": 31, "current": 71}, {"name": "Quickness", "base": 28, "current": 68},
            {"name": "Coordination", "base": 119, "current": 159}, {"name": "Focus", "base": 110, "current": 150}, {"name": "Self", "base": 20, "current": 60}],
          "vitals": [{"name": "health", "max": 61}, {"name": "stamina", "max": 71}, {"name": "mana", "max": 60}],
          "skills": [
            {"name": "HeavyWeapons", "base": 148, "current": 220, "advancement": "Specialized"}, {"name": "MeleeDefense", "base": 116, "current": 188, "advancement": "Specialized"},
            {"name": "Shield", "base": 129, "current": 214, "advancement": "Trained"}, {"name": "Healing", "base": 89, "current": 161, "advancement": "Trained"},
            {"name": "MagicDefense", "base": 26, "current": 82, "advancement": "Trained"}, {"name": "Run", "base": 35, "current": 120, "advancement": "Trained"}],
          "spells": [],
          "wielded": [{"wcid": 12750, "name": "Academy Dirk"}, {"wcid": 93, "name": "Round Shield"}],
          "enchantments": [
            {"spell": 5996, "category": 154, "power": 325, "stat_type": 33591300, "stat_key": 360, "stat_value": 22},
            {"spell": 6013, "category": 152, "power": 325, "stat_type": 33591304, "stat_key": 168, "stat_value": 0.17},
            {"spell": 6030, "category": 158, "power": 325, "stat_type": 33591300, "stat_key": 361, "stat_value": -70}],
          "save": {
            "format": 1, "character_id": 1, "account_name": "synthetic", "wielded": [10, 11],
            "tables": {
              "biota": [{"id": 1, "weenie_Class_Id": 1, "weenie_Type": 10}, {"id": 10, "weenie_Class_Id": 12750, "weenie_Type": 6}, {"id": 11, "weenie_Class_Id": 93, "weenie_Type": 1}, {"id": 12, "weenie_Class_Id": 628, "weenie_Type": 28}],
              "biota_properties_skill": [],
              "biota_properties_int": [
                {"object_Id": 1, "type": 326, "value": 1},
                {"object_Id": 10, "type": 1, "value": 1}, {"object_Id": 10, "type": 5, "value": 50}, {"object_Id": 10, "type": 44, "value": 18}, {"object_Id": 10, "type": 45, "value": 3},
                {"object_Id": 10, "type": 46, "value": 2}, {"object_Id": 10, "type": 47, "value": 6}, {"object_Id": 10, "type": 48, "value": 44}, {"object_Id": 10, "type": 49, "value": 15},
                {"object_Id": 10, "type": 51, "value": 1}, {"object_Id": 10, "type": 353, "value": 6},
                {"object_Id": 11, "type": 1, "value": 2}, {"object_Id": 11, "type": 5, "value": 690}, {"object_Id": 11, "type": 9, "value": 2097152}, {"object_Id": 11, "type": 28, "value": 20}, {"object_Id": 11, "type": 51, "value": 4},
                {"object_Id": 12, "type": 1, "value": 128}, {"object_Id": 12, "type": 89, "value": 2}, {"object_Id": 12, "type": 90, "value": 50}, {"object_Id": 12, "type": 92, "value": 18}],
              "biota_properties_float": [
                {"object_Id": 10, "type": 22, "value": 0.5}, {"object_Id": 10, "type": 29, "value": 1.03}, {"object_Id": 10, "type": 62, "value": 1.03}, {"object_Id": 10, "type": 63, "value": 1},
                {"object_Id": 11, "type": 13, "value": 1}, {"object_Id": 11, "type": 14, "value": 0.8}, {"object_Id": 11, "type": 15, "value": 1.2}, {"object_Id": 11, "type": 16, "value": 0.6},
                {"object_Id": 11, "type": 17, "value": 0.6}, {"object_Id": 11, "type": 18, "value": 1}, {"object_Id": 11, "type": 19, "value": 0.6}, {"object_Id": 12, "type": 100, "value": 1}],
              "biota_properties_string": [{"object_Id": 10, "type": 1, "value": "Academy Dirk"}, {"object_Id": 11, "type": 1, "value": "Round Shield"}, {"object_Id": 12, "type": 1, "value": "Handy Healing Kit"}]
            }
          }
        }
        """;

    [RequiresDatsFact]
    public void He_is_the_same_live_saved_and_from_his_own_file()
    {
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(12);
        var live = HerSheetLive.FromState(rig.State, tables, 0);
        var saved = HerSheetFile.FromJson(Saved, tables);
        var (now, then) = (live.Swing!, saved.Swing!);

        Assert.Equal(now.Sheet!.Weapon.Top, then.Sheet!.Weapon.Top);
        Assert.Equal((now.Sheet.Attack, now.Sheet.AttributeFactor, now.Sheet.AnimationSpeed, now.Sheet.Burden, now.Sheet.StaminaShare, now.Sheet.DamageRating), (then.Sheet.Attack, then.Sheet.AttributeFactor, then.Sheet.AnimationSpeed, then.Sheet.Burden, then.Sheet.StaminaShare, then.Sheet.DamageRating));
        Assert.Equal(now.Shield.Select(l => Math.Round(l, 4)), then.Shield.Select(l => Math.Round(l, 4))); // an appraisal shows a protection as a float
        Assert.Equal((now.SparedMelee, now.SparedMissile, now.Margin, now.SearchMetres, now.Rest, now.WayHomeSeconds), (then.SparedMelee, then.SparedMissile, then.Margin, then.SearchMetres, then.Rest, then.WayHomeSeconds));
        Assert.Equal((161, new Remedy(12, "Handy Healing Kit", IsKit: true, Remedies.Health, 50, 1, 18)), (then.Healing, Assert.Single(then.Remedies)));

        var file = HerSheetJson.Read(HerSheetJson.Write(saved), tables);
        Assert.Equal(HerSheetJson.Write(saved), HerSheetJson.Write(file));
        var (times, paces) = (CreatureAttackTimes.For(fixture.Dats), CreaturePaces.For(fixture.Dats));
        foreach (var kind in new[] { DrudgeSkulker, GoldenbackTusker, TuskerCrimsonback }.Select(w => Bestiary.Find(w)!))
        {
            var best = KindRating.Of(saved, kind).Best;
            Assert.True(best.SecondsPerKill > 0);
            Assert.Equal((best.SecondsPerKill, best.StaminaPerKill, best.LandChance), (KindRating.Of(live, kind).Best.SecondsPerKill, KindRating.Of(live, kind).Best.StaminaPerKill, KindRating.Of(live, kind).Best.LandChance));
            Assert.Equal((best, Incoming.Of(saved, kind, times, paces).PerSecond), (KindRating.Of(file, kind).Best, Incoming.Of(file, kind, times, paces).PerSecond));
        }
    }

    /// <summary>The Flaming Cestus (4191) beside his shield, by its rows of <c>weenie_properties_int</c> and <c>_float</c>: the stance of a sword and a shield holds no punch, so no swing of it could be rated there.</summary>
    [RequiresDatsFact]
    public void A_weapon_of_the_fists_is_swung_in_the_stance_of_bare_hands_beside_a_shield_too()
    {
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var rig = new SwingRig(fixture.Dats);
        rig.IsWhole(12);
        rig.Has(SwingRig.Sword, "a cestus", 135);
        rig.Shows(SwingRig.Sword, SwingRig.Profile(4 + 22, 0, 1.17, type: 0x10, variance: 0.75), string.Empty, (47, 0x1), (GearScore.WeaponDefenseFloat, 1.22)); // with the round's auras on it, as the server shows it
        (int Type, string Dirk, string Cestus)[] rows = [(5, "50", "135"), (44, "18", "4"), (45, "3", "16"), (46, "2", "1"), (47, "6", "1"), (49, "15", "20"), (353, "6", "1"), (22, "0.5", "0.75"), (29, "1.03", "1.05"), (62, "1.03", "1")];
        var text = rows.Aggregate(Saved, (all, row) => all.Replace($"{{\"object_Id\": 10, \"type\": {row.Type}, \"value\": {row.Dirk}}}", $"{{\"object_Id\": 10, \"type\": {row.Type}, \"value\": {row.Cestus}}}", StringComparison.Ordinal));
        var (live, saved) = (HerSheetLive.FromState(rig.State, tables, 0), HerSheetFile.FromJson(text, tables));

        Assert.Equal((CombatStances.HandCombat, CombatStances.HandCombat), (live.Swing!.Sheet!.Stance, saved.Swing!.Sheet!.Stance));
        Assert.Equal((26, 26), (live.Swing.Sheet.Weapon.Top, saved.Swing.Sheet.Weapon.Top));
        var kind = Bestiary.Find(DrudgeSkulker)!;
        Assert.InRange(KindRating.Of(live, kind).Best.SecondsPerKill, 1, 60);
        Assert.Equal(KindRating.Of(live, kind).Best.SecondsPerKill, KindRating.Of(saved, kind).Best.SecondsPerKill);
    }

    /// <summary>One who casts holds none of it, and her file has no word of it.</summary>
    [RequiresDatsFact]
    public void A_mage_s_sheet_has_no_part_of_it()
    {
        var her = RatingFixtures.Level81(fixture.Dats);

        Assert.Null(her.Swing);
        Assert.DoesNotContain("\"swing\"", HerSheetJson.Write(her), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(her.Todos, t => t.Contains("swing", StringComparison.OrdinalIgnoreCase));
    }
}
