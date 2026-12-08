using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Net.Types;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// The way out (the owner's rulings of 2026-11-24, docs/autopilot-rules.md "The way out"): no mana reserve; under level 32 or with Mana Conversion untrained one Mana Potion is kept for Lifestone Recall and drunk before it when
/// the mana is short; from level 32 with Mana Conversion trained the recall is recast until it lands. The live case (<c>cache/m6/sprint/run-fresh/one-window.log</c>, 2026-11-24 20:47:42 to 20:47:46 UTC, the quest walk to the Minor
/// Smoldering Stone): health 84 of 88, mana 102 of 166, one Wild Monouga at 130 of 130 on her, Flame Bolt III at 15 mana, Mana Conversion 0, and she left by recall on a reserve line of 90. <c>fight-sim matchup "Wild Monouga"</c> on her
/// saved sheet: Flame Bolt III kills one in 4.91 casts (90% within 6) for 73.1 mana; one on her takes 1.9 of her health and she dies in 0.0% of fights. The quest walk's skirmish and the run leg's fight-back are the one
/// <see cref="Skirmish"/>, so the run leg's rig plays it; its Tusker Slave stands in for the monouga and its maxima for hers (no rule here reads either), her health the live share of the rig's maximum.
/// </summary>
public sealed partial class RungChangeTests
{
    /// <summary>Flame Bolt III's id (the SpellTable's; the live log's "spell 82").</summary>
    private const ushort FlameBoltThree = 82;

    /// <summary>The mana a Mana Potion restores: <c>SELECT value FROM weenie_properties_int WHERE object_Id = 379 AND type = 90</c> (BoostValue 25, on BoosterEnum 6, mana).</summary>
    private const uint PotionMana = 25;

    /// <summary>The live book (Flame Bolt III at 15, Heal Self III at 40, Lifestone Recall at 50, Drain Health Other I's row), no regeneration, Mana Conversion untrained as live; the attacker comes on the run.</summary>
    private static (RungRig Rig, HuntingGround Ground, uint Recall) LiveLineRig(uint mana, uint potions, double healthShare, int level = 10, bool manaConversion = false, uint tinctures = 0)
    {
        var (t, ground) = RetreatRig(recall: true, line: 0, book: [FlameBoltThree, 1158], level: level, manaPotions: potions, manaTinctures: tinctures);
        var recall = WayOutRows(t);
        t.Caster.Table[FlameBoltThree] = t.Caster.Table[FlameBoltThree] with { BaseMana = 15 };
        t.Caster.Table[1158] = WorldActionRig.Spell(1158, DatReaderWriter.Enums.SpellType.Boost) with { Name = "Heal Self III", BaseMana = 40, School = DatReaderWriter.Enums.MagicSchool.LifeMagic };
        var q = t.R.H.State.Self.Qualities;
        q.Skills[MageTemplate.ManaConversion] = q.Skills[MageTemplate.ManaConversion] with { AdvancementClass = manaConversion ? 2u : 1u };
        t.CasterVitals = true; // the scripted caster answers her drinks
        t.Caster.ManaRegenPerSecond = 0;
        t.Caster.StaminaRegenPerSecond = 0;
        Assert.True(q.TryGetVitalLevels(MageTemplate.MaxHealth, out _, out var healthMax));
        var health = (uint)Math.Ceiling(healthMax * healthShare);
        FirstRunAttacked(t, () =>
        {
            t.Attacker(0x80001944, "Tusker Slave", 3f);
            t.Caster.SetVitals(mana, 157);
            t.Caster.SetHealth(health);
        });
        return (t, ground, recall);
    }

    private static string Trace(RungRig t) => string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("fight-back", StringComparison.Ordinal) || l.Contains("retreat", StringComparison.Ordinal) || l.Contains("way out", StringComparison.Ordinal) || l.Contains("recall", StringComparison.Ordinal)).Take(24));

    /// <summary>
    /// The live replay: at mana 102 with one Mana Potion held she bolts the attacker to its death (five bolts of 15, the simulator's mean 4.91 rounded up), keeps her potion, and does not recall: no reserve refuses a bolt.
    /// </summary>
    [Fact]
    public void At_the_live_mana_102_she_bolts_to_the_kill_keeps_her_potion_and_does_not_recall()
    {
        var (t, ground, recall) = LiveLineRig(mana: 102, potions: 1, healthShare: 84.0 / 88);
        var bolts = 0;
        t.CastAt = (spell, target) =>
        {
            t.Caster.SetVitals(t.Caster.Mana - 15, t.Caster.Stamina);
            if (++bolts == 5)
            {
                t.Kill(target);
            }
            else
            {
                t.Resisted(target);
                t.Attacker(target, "Tusker Slave", 3f);
            }
        };
        t.RunStation(new RungChangeStation(), t.Context(ground));
        var trace = Trace(t);
        Assert.True(t.Lines("fight-back 1 on the run leg: the walk is stopped;").Any(l => l.Contains("mana 102/", StringComparison.Ordinal) && l.Contains("the way out's reserve none: no mana reserve", StringComparison.Ordinal)), trace);
        Assert.True(t.Events.Count(e => e.StartsWith("cast:" + FlameBoltThree + "@", StringComparison.Ordinal)) == 5, string.Join(" ", t.Events) + " || " + trace);
        Assert.True(t.Lines("fight-back: 'Tusker Slave' 0x80001944 is dead").Count == 1, trace);
        Assert.True(t.Lines("retreat due").Count == 0, trace);
        Assert.DoesNotContain(t.Events, e => e == "cast:" + recall);
        Assert.Equal(27u, t.Caster.Mana); // 102 less five bolts of 15
        Assert.Equal(1u, t.Caster.ManaPotions); // the recall's potion is not drunk
    }

    /// <summary>
    /// The owner's ruling of 2026-11-24 (no mana reserve): short of the bolt (mana 10 under Flame Bolt III's 15) she first makes mana as the fight does; with no dance known, a mana drink that is not the recall's kept potion.
    /// a Mana Tincture and the kept Mana Potion held: the tincture is drunk, she bolts the attacker to its death, and the kept potion stays for the recall; no retreat.
    /// </summary>
    [Fact]
    public void Short_of_the_bolt_she_drinks_a_drink_that_is_not_the_kept_potion_bolts_on_and_keeps_the_recalls()
    {
        var (t, ground, recall) = LiveLineRig(mana: 10, potions: 1, healthShare: 84.0 / 88, tinctures: 1); // the kept potion and a Mana Tincture
        t.CastAt = (spell, target) =>
        {
            t.Caster.SetVitals(t.Caster.Mana - 15, t.Caster.Stamina);
            t.Kill(target);
        };
        t.RunStation(new RungChangeStation(), t.Context(ground));
        var trace = Trace(t);
        var drink = t.Events.IndexOf("drink:" + ScriptedCaster.ManaTinctureGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
        var bolt = t.Events.FindIndex(e => e.StartsWith("cast:" + FlameBoltThree + "@", StringComparison.Ordinal));
        Assert.True(drink >= 0 && bolt > drink, string.Join(" ", t.Events) + " || " + string.Join(" || ", t.R.H.Log.Lines.Where(l => l.Contains("mana drink", StringComparison.Ordinal) || l.Contains("retreat due", StringComparison.Ordinal) || l.Contains("fire dance", StringComparison.Ordinal) || l.Contains("the way out's", StringComparison.Ordinal)).Take(10)));
        Assert.True(t.Lines("fight-back: mana 10 is under Flame Bolt III's 15").Any(l => l.Contains("a mana drink first: Mana Tincture", StringComparison.Ordinal)), trace);
        Assert.Empty(t.Lines("retreat due"));
        Assert.DoesNotContain(t.Events, e => e == "cast:" + recall);
        Assert.Equal(1u, t.Caster.ManaPotions); // the recall's kept potion
    }

    /// <summary>
    /// Short of the bolt with the stamina dance known (the dance rig: Revitalize Self VI and Stamina to Mana Self VI, Mana Conversion trained, stamina 40), she dances under fire for the mana first, as the fight does, and bolts on:
    /// mana 65 under the rig's highest bolt's 70 and over Revitalize Self VI's most of 60 (at 50 it pays neither, and the way out runs); no retreat.
    /// </summary>
    [Fact]
    public void Short_of_the_bolt_with_the_dance_known_she_dances_for_the_mana_first_and_bolts_on()
    {
        var (t, ground) = DanceRig();
        var context = t.Context(ground);
        FirstRunAttacked(t, () =>
        {
            t.Attacker(0x80001944, "Tusker Slave", 3f);
            t.Caster.SetVitals(65, 40);
        });
        t.CastAt = (spell, target) =>
        {
            t.Caster.SetVitals(t.Caster.Mana - 20, t.Caster.Stamina);
            t.Kill(target);
        };
        t.RunStation(new RungChangeStation(), context, maxSeconds: 1200);
        var lines = t.R.H.Log.Lines.ToList();
        var trace = string.Join(" || ", lines.Where(l => l.Contains("fire dance", StringComparison.Ordinal) || l.Contains("retreat", StringComparison.Ordinal)).Take(12));
        var dance = lines.FindIndex(l => l.Contains("fire dance: mana 65 is under ", StringComparison.Ordinal) && l.Contains("she makes mana before any way out", StringComparison.Ordinal));
        var dead = lines.FindIndex(l => l.Contains("fight-back: 'Tusker Slave' 0x80001944 is dead", StringComparison.Ordinal));
        Assert.True(dance >= 0 && dead > dance, trace);
        Assert.Empty(t.Lines("why=no-mana"));
    }

    /// <summary>
    /// The live case of <c>cache/m6/sprint/run-fresh-m6r6/one-window.log</c>, 2026-12-07 18:19:17.527 UTC: on the run leg, health 189 of 201 (over the leg's line of 20% from the attackers present, 18:19:00.593), mana 14 under
    /// Frost Bolt VI's 30 with a Reedshark Ravager attacking, no dance paid and no spare drink; the leg set <c>why=no-mana</c> and recalled at 18:21:02.554. Here the bolt's row costs the live 30, her mana is 14 and only the recall's
    /// kept potion is held; her health is full, over this rig's line of 95% from its Tusker Slave, as hers was over the live line. No mana reserve on the way out (docs/autopilot-rules.md, "Staying alive"): she leaves the attacker
    /// and the walk goes on; no retreat, the kept potion stays and no recall is cast.
    /// </summary>
    [Fact]
    public void Short_of_the_bolt_with_only_the_kept_potion_she_leaves_the_attacker_and_walks_on()
    {
        var (t, ground, recall) = LiveLineRig(mana: 14, potions: 1, healthShare: 1);
        t.Caster.Table[FlameBoltThree] = t.Caster.Table[FlameBoltThree] with { BaseMana = 30 };
        var (run, status) = t.RunStation(new RungChangeStation(), t.Context(ground));
        var trace = Trace(t);
        Assert.True(status == ScenarioStatus.Succeeded, trace);
        Assert.Contains(" fail=none ", run.VerdictFields(), StringComparison.Ordinal);
        Assert.True(t.Lines("fire dance: mana 14 is under Flame Bolt III's 30 with 'Tusker Slave' 0x80001944 attacking: no dance pays").Count == 1, trace);
        var left = Assert.Single(t.Lines("fight-back: mana 14 is under Flame Bolt III's 30 with 'Tusker Slave' 0x80001944 attacking"), l => l.Contains(": left; the walk goes on", StringComparison.Ordinal));
        Assert.Contains("no fight path leaves on a mana line", left, StringComparison.Ordinal);
        Assert.Empty(t.Lines("a mana drink first"));
        Assert.Empty(t.Lines("retreat due"));
        Assert.Empty(t.Lines("retreat on run:"));
        Assert.DoesNotContain(t.Events, e => e == "cast:" + recall || e.StartsWith("drink:", StringComparison.Ordinal));
        Assert.Equal(1u, t.Caster.ManaPotions); // the recall's kept potion
    }

    /// <summary>The potion rule: a retreat comes (her health under the fight's line) at mana 30, under the recall's 50, with one Mana Potion held: she drinks it, the mana rises by its 25, and Lifestone Recall is cast.</summary>
    [Fact]
    public void A_retreat_at_mana_30_with_one_potion_drinks_it_then_casts_lifestone_recall()
    {
        var (t, ground, recall) = LiveLineRig(mana: 30, potions: 1, healthShare: 0.3);
        var (_, status) = t.RunStation(new RungChangeStation(), t.Context(ground));
        var trace = Trace(t);
        Assert.True(status == ScenarioStatus.Failed, trace);
        Assert.True(t.Lines("retreat on run: check before:").Any(l => l.Contains("-> way=recall", StringComparison.Ordinal)), trace);
        var drink = t.Events.IndexOf("drink:" + ScriptedCaster.ManaPotionGuid.ToString("X8", System.Globalization.CultureInfo.InvariantCulture));
        var cast = t.Events.IndexOf("cast:" + recall);
        Assert.True(drink >= 0 && cast > drink, string.Join(" ", t.Events) + " || " + trace);
        Assert.True(t.Lines("retreat on run: the way out's drink: check before: mana 30 of ").Any(l => l.Contains("Lifestone Recall needs 50; Mana Potion 0x", StringComparison.Ordinal)), trace);
        Assert.True(t.Lines("retreat on run: the way out's drink: check after: ").Any(l => l.Contains($"mana 30 -> {30 + PotionMana}", StringComparison.Ordinal)), trace);
        Assert.Equal(0u, t.Caster.ManaPotions);
    }

    /// <summary>The potion rule with no potion held: the same retreat at mana 30 does what it can, the old order (the walk back, the recall being unpaid), and nothing stops the run for the missing potion.</summary>
    [Fact]
    public void A_retreat_at_mana_30_with_no_potion_takes_the_old_order()
    {
        var (t, ground, recall) = LiveLineRig(mana: 30, potions: 0, healthShare: 0.3);
        t.RunStation(new RungChangeStation(), t.Context(ground));
        var trace = Trace(t);
        Assert.True(t.Lines("retreat on run: check before:").Any(l => l.Contains("lifestone_recall=yes but the mana ", StringComparison.Ordinal) && l.Contains("-> way=walk-back", StringComparison.Ordinal)), trace);
        Assert.DoesNotContain(t.Events, e => e == "cast:" + recall);
        Assert.DoesNotContain(t.Events, e => e.StartsWith("drink:", StringComparison.Ordinal));
    }

    /// <summary>The pound rule (level 32, Mana Conversion trained): the same retreat at mana 30 with no potion casts Lifestone Recall at once, recast on a fizzle or a refusal up to the fizzles her mana pays (30 / 5 = 6).</summary>
    [Fact]
    public void At_level_32_with_mana_conversion_a_retreat_at_mana_30_pounds_the_recall_with_no_potion()
    {
        var (t, ground, recall) = LiveLineRig(mana: 30, potions: 0, healthShare: 0.3, level: 32, manaConversion: true);
        t.RunStation(new RungChangeStation(), t.Context(ground));
        var trace = Trace(t);
        Assert.True(t.Lines("retreat on run: check before:").Any(l => l.Contains("-> way=recall", StringComparison.Ordinal)), trace);
        Assert.Contains(t.Lines("retreat on run: the pound rule: Lifestone Recall is recast on a fizzle or a refusal for mana, up to 6 tries at mana 30/"), _ => true);
        Assert.Contains(t.Events, e => e == "cast:" + recall);
        Assert.DoesNotContain(t.Events, e => e.StartsWith("drink:", StringComparison.Ordinal));
    }
}
