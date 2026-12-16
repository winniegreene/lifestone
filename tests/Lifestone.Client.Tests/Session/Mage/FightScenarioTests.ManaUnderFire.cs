using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// The fight's mana under fire among Armored Tuskers, which let no drain through (their ResistHealthDrain is 0, <see cref="DrainResistTests"/>): the two deaths of one run (cache/m6/sprint/run-fresh-m6r7/one-window.log, 15:01 and
/// 16:42 UTC). The emergency that pays for nothing hands its mana need to the mana order or lets the fight go on, a held health drink is drunk when only a drain was "paid", and she never rests with an attacker on her.
/// Over the scripted caster with no mana regeneration, so every wait is the test's; nothing here needs a server.
/// </summary>
public sealed partial class FightScenarioTests
{
    private const uint ArmoredTuskerWcid = 11540;
    private const string ArmoredTusker = "Armored Tusker";

    /// <summary>Two Armored Tuskers at her and the fight bolting them (no regeneration; the health held by the test).</summary>
    private static (FightManaTests.Rig Rig, FightScenario Scenario) ArmoredOnHer(uint manaPotions = 0, params (uint Wcid, uint Count)[] drinks)
    {
        var r = new FightManaTests.Rig(mana: 400, stamina: 200, manaPotions: manaPotions, knowsDrain: true, healthDrinks: drinks) { HitsToKill = 400, TuskerWcid = ArmoredTuskerWcid, TuskerName = ArmoredTusker, TuskerFlags = Lifestone.Client.Session.Contracts.WorldObjectTable.AttackableFlag };
        r.Caster.HealthPerCast = 18;
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.AddTusker(FightManaTests.PlayerY + 1.5f); // at her, inside a melee blow's reach: the blows are theirs
        r.AddTusker(FightManaTests.PlayerY + 2.5f);
        var scenario = r.Scenario();
        r.Run(scenario, 20, 0.1, () => scenario.Stage == "fight");
        for (var i = 0; i < 40 && !r.BoltAnswers.Any(); i++)
        {
            HitBy(r, scenario, ArmoredTusker, 3, 0.5);
        }

        Assert.True(r.BoltAnswers.Any(), "the fight bolts the Armored Tuskers that attack her: " + Tail(r, 0));
        return (r, scenario);
    }

    /// <summary>The tuskers hit her every 1.2 s for <paramref name="seconds"/> s or until <paramref name="until"/>; the health is held at <paramref name="health"/> (the scripted caster's health is the test's).</summary>
    private static void UnderFire(FightManaTests.Rig r, FightScenario scenario, uint health, double seconds, Func<bool> until)
    {
        var end = r.Now + seconds;
        while (r.Now < end && !until())
        {
            HitBy(r, scenario, ArmoredTusker, 2, 1.2);
            r.Caster.SetHealth(health);
        }
    }

    private static string Tail(FightManaTests.Rig r, int from) => string.Join(" | ", r.Log.Lines.Skip(from).Where(l => !l.Contains("hit: ", StringComparison.Ordinal)).TakeLast(12));

    [Fact]
    public void At_mana_8_among_Armored_Tuskers_with_no_potion_she_never_rests_says_why_and_casts_once_her_mana_pays()
    {
        // 15:01:02: health 74 of 226, mana 8 to 10, stamina 22 of 336, no potion; for 27 s no cast and no line (ManaOrderStep handed every Decide back to the emergency, which paid for nothing).
        var (r, scenario) = ArmoredOnHer();
        var health = MaxHealthOf(r) * 33 / 100;
        r.Caster.SetVitals(8, 22);
        r.Caster.SetHealth(health);
        var (lines, answered) = (r.Log.Lines.Count, r.Caster.Answered.Count);

        UnderFire(r, scenario, health, 8, () => r.Log.Lines.Skip(lines).Any(l => l.Contains("nothing is castable", StringComparison.Ordinal)));

        var said = r.Log.Lines.Skip(lines).ToList();
        Assert.Contains(said, l => l.Contains("emergency: nothing is paid for at mana 8: ", StringComparison.Ordinal));
        Assert.Contains(said, l => l.Contains("mana: an attacker is on her and nothing is castable: her mana 8 pays no bolt she knows", StringComparison.Ordinal));
        Assert.False(said.Any(l => l.Contains("mana: a rest in peace for stamina:", StringComparison.Ordinal)), "no rest beside an attacker: " + string.Join(" | ", said.Where(l => !l.Contains("hit: ", StringComparison.Ordinal))));
        Assert.NotEqual(Lifestone.Client.Session.Contracts.CombatModes.NonCombat, r.R.H.State.Self.Qualities.CombatMode);

        r.Caster.SetVitals(10, 22); // the mana pays Flame Bolt I's 10 (the rig's table) and Heal Self I's
        UnderFire(r, scenario, health, 6, () => r.Caster.Answered.Count > answered);
        Assert.True(r.Caster.Answered.Count > answered, "a cast went within 6 s of the mana paying one: " + Tail(r, lines));
    }

    [Fact]
    public void Among_Armored_Tuskers_a_mana_that_pays_only_a_drain_does_not_keep_the_health_drinks()
    {
        // 16:42:10: "none drunk at health 128 of 226 ... 7 health drink(s) held: the mana pays a heal ... (the cheapest heal offered costs 10)": Drain Health Other I's 10, while no tusker in reach takes a drain and Heal Self VI needs 70.
        var (r, scenario) = ArmoredOnHer(drinks: (FighterKit.PotionWcid, 3));
        var health = MaxHealthOf(r) * 40 / 100;
        r.Caster.SetVitals(20, 200); // pays every drain level the rig offers at 10 and 20, and Heal Self I; not the heal the fight holds
        r.Caster.SetHealth(health);
        var lines = r.Log.Lines.Count;

        UnderFire(r, scenario, health, 8, () => r.Caster.HealthDrinksDrunk.Count > 0);

        Assert.True(r.Caster.HealthDrinksDrunk.Count > 0, "a health drink went: " + Tail(r, lines));
        Assert.Contains(r.Log.Lines.Skip(lines), l => l.Contains("emergency: potion: check before: Potion of Healing", StringComparison.Ordinal) && l.Contains("the mana pays no heal", StringComparison.Ordinal));
    }

    [Fact]
    public void With_the_emergency_short_of_mana_for_its_heal_a_held_Mana_Potion_is_drunk_not_another_bolt()
    {
        // 16:42:38 to 16:43:10: every hit wait ended "the emergency acts now", the emergency paid for nothing, and she bolted on from mana 40 to 16 with 9 Mana Potions held.
        var (r, scenario) = ArmoredOnHer(manaPotions: 9);
        var health = MaxHealthOf(r) * 40 / 100;
        r.Caster.SetVitals(20, 200);
        r.Caster.SetHealth(health);
        var (lines, bolts, potions) = (r.Log.Lines.Count, r.BoltAnswers.Count(), r.Caster.ManaPotions);

        UnderFire(r, scenario, health, 8, () => r.Caster.ManaPotions < potions || r.BoltAnswers.Count() > bolts);

        Assert.True(r.Caster.ManaPotions < potions, "a Mana Potion went first: " + Tail(r, lines));
        Assert.Equal(bolts, r.BoltAnswers.Count());
        Assert.Contains(r.Log.Lines.Skip(lines), l => l.Contains("the mana order pays for it (a held potion, the press, Revitalize Self), not another bolt", StringComparison.Ordinal));
    }

    [Fact]
    public void The_mana_order_hands_the_decision_to_the_emergency_only_when_the_emergency_can_pay()
    {
        var (r, scenario) = ArmoredOnHer();
        var health = MaxHealthOf(r) * 33 / 100;
        r.Caster.SetVitals(8, 22);
        r.Caster.SetHealth(health);
        UnderFire(r, scenario, health, 4, () => false);

        // 4 s at mana 8: the emergency is asked at most once a second and frame by frame never again (the loop asked it at every frame)
        Assert.InRange(scenario.EmergencyIdlePasses, 1, 12);
        Assert.InRange(scenario.OrderIdlePasses, 1, 12);

        var answered = r.Caster.Answered.Count;
        r.Caster.SetVitals(400, 22); // the heal is paid: the order hands back, and the emergency's heal goes before any bolt
        UnderFire(r, scenario, health, 6, () => r.Caster.Answered.Count > answered);
        Assert.True(r.Caster.Answered.Count > answered, "a cast went");
        Assert.Contains(r.Caster.Answered[answered].Spell, VitalsMeans.HealSelf);
    }
}
