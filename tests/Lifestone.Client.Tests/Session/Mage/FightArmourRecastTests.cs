using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Tests.Shared.Net;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>
/// M6 sprint (<c>m6-armour-recast</c>, <c>docs/session.md</c> section 142): the armour lines under fire. Live, runs 9 and 11 (<c>cache/m6/sprint/run9/step3-levelup.log</c> 2026-11-21 02:59:51 to 04:57:58 UTC,
/// <c>cache/m6/sprint/run11/step3-levelup.log</c> 15:27:29 to 18:25:15 UTC): Impenetrability, Bludgeon Bane and the auras lapsed under fire for 908 to 1,325 s in all, held by the way out's guard at "cast up to 294 + reserve 86",
/// the price of Brogard's Defiance (VII, which her pass never cast) with the surcharge on all 16 equipped items, where ACE charges her pass's Impenetrability VI on the 9 Clothing pieces at most 168. What these prove, over the
/// scripted caster (whose armour cast charges the mana mod for each of its five leather pieces, as ACE does, and not for the wand or the jewelry): the guard prices the cast the pass makes, so a recast master held over her maximum
/// goes under fire with the way out still paid at the worst roll; a level that cannot be met under fire gives way to the highest level that can; and the pass never casts a level dearer than the one the guard priced.
/// </summary>
public sealed class FightArmourRecastTests(ITestOutputHelper output)
{
    private static readonly string[] Armour = ["Impenetrability", "Bludgeon Bane"];

    /// <summary>The jewelry worn beside the rig's wand and leather: two rings, two bracelets, an amulet and a pocket watch (her worn set of runs 9 and 11, ItemType Jewelry 0x8: no armour surcharge in ACE).</summary>
    private static readonly (uint Guid, string Name, int Location)[] Jewelry =
    [
        (0x80000301, "Ring", 0x40000), (0x80000302, "Ring", 0x80000), (0x80000303, "Bracelet", 0x10000), (0x80000304, "Bracelet", 0x20000), (0x80000305, "Amulet", 0x8000), (0x80000306, "Pocket Watch", 0x4000000),
    ];

    private void Dump(FightManaTests.Rig r)
    {
        foreach (var line in r.Log.Lines.Where(l => l.Contains("buff refresh", StringComparison.Ordinal) || l.Contains("way out", StringComparison.Ordinal) || l.Contains("m6-armour-recast", StringComparison.Ordinal) || l.Contains("(upkeep: ", StringComparison.Ordinal)).Take(60))
        {
            output.WriteLine(line);
        }
    }

    private static string? LineOf(uint spell) => ArenaProfile.Lines.FirstOrDefault(l => l.IsBuff && l.Spells.Any(s => s.Id == spell))?.Name;

    private static int LevelOf(uint spell) => ArenaProfile.Lines.SelectMany(l => l.Spells).First(s => s.Id == spell).Position;

    private static uint MaxMana(FightManaTests.Rig r) => r.R.H.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out _, out var max) ? max : 0;

    /// <summary>Master's price (d229b7af, <c>FightScenario.BuffGuardCost</c>): the dearest level the book holds, with the surcharge on every equipped item.</summary>
    private static uint MastersPrice(FightManaTests.Rig r, string line)
    {
        var self = r.R.H.State.Self;
        return ArenaProfile.LineNamed(line)!.Spells.Where(s => self.Spellbook.Knows(s.Id) && r.Caster.Table.ContainsKey(s.Id)).Max(s => GearCasts.ManaCeiling(r.Caster.Table[s.Id], self.Inventory.Equipped.Count));
    }

    /// <summary>The level the refresh's pass casts (the buff cycle's own rule on the live skill), read by a cycle built as the fight builds its own.</summary>
    private static int PassLevel(FightManaTests.Rig r, string line) =>
        new BuffCycle(r.View, r.Caster.Table, r.Buff, NullLogSink.Instance, ArmourBuffLedger.For(r.R.H.State), profile: r.Fight.BuffProfile).ReachLevel(line);

    /// <summary>The way out guard's price of the line in the rig (<c>FightScenario.BuffGuardPrice</c> when the pass's level fits): the pass's level at ACE's worst roll on the five leather pieces.</summary>
    internal static uint GuardPrice(FightManaTests.Rig r, string line) => WorstRoll(r, line, PassLevel(r, line));

    /// <summary>ACE's worst roll of a level of the line in the rig: its base mana and the mana mod on the five leather pieces (<c>Creature.CalculateManaUsage</c>, as the scripted caster charges it).</summary>
    private static uint WorstRoll(FightManaTests.Rig r, string line, int level) => GearCasts.ManaCeiling(r.Caster.Table[ArenaProfile.LineNamed(line)!.Spells[level - 1].Id], ScriptedCaster.PieceNames.Length);

    /// <summary>
    /// The Quarters' shape under fire: the climber, eight tuskers and a hit every second, the jewelry worn, Impenetrability with <paramref name="left"/> s left (the rest long), no fill to be had (no Stamina to Mana, no stamina
    /// drain, no potion; with <paramref name="dance"/> her Stamina to Mana Self levels and a full stamina bar), the mana at <paramref name="mana"/>, and the way out armed with <paramref name="line"/>. With <paramref name="tuskers"/> 0, no
    /// creature is near (a lull).
    /// </summary>
    private (FightManaTests.Rig Rig, FightScenario Scenario) UnderFire(Func<FightManaTests.Rig, uint> line, Func<FightManaTests.Rig, uint> mana, double left = 25, bool dance = false, int tuskers = 8)
    {
        var r = new FightManaTests.Rig(mana: 400, stamina: 200, manaPotions: 0, knowsRevitalize: false, knowsDrain: true, knowsStaminaDrain: false, knowsDance: dance) { HitsToKill = 3, Respawn = tuskers > 0, Fight = new FightOptions { Kills = 200, MaxLevel = 1, Seconds = 3600 } };
        r.R.H.State.Self.Name = MageTemplate.ClimberName;
        r.Caster.ManaRegenPerSecond = 0;
        r.Caster.StaminaRegenPerSecond = 0;
        r.Caster.CastSeconds = 2;
        for (var i = 0; i < tuskers; i++)
        {
            r.AddTusker(12 + (i * 0.5f));
        }

        foreach (var (guid, name, location) in Jewelry)
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
            r.R.H.R.Reducer.OnCreateObject(r.R.H.R.Context, basis with { Weenie = basis.Weenie with { ItemType = 0x8 } }, isUpdate: false);
            r.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, location));
        }

        r.R.Tick();
        FightF24Tests.Prime(r, l => l.Name == "Impenetrability" ? left : 1500); // one line due: each recast is priced alone at its worst roll
        r.Caster.SetVitals(mana(r), dance ? 275u : 200u);
        r.R.Tick();
        var scenario = r.Scenario();
        scenario.RequestBuffRefresh(300, 20, "a line under the 300 s margin");
        var reserve = line(r);
        scenario.ArmWayOut(ManaWayOut.LineOf(reserve - 10, 10));
        return (r, scenario);
    }

    private static void RunUnderFire(FightManaTests.Rig r, FightScenario scenario, double seconds, Func<bool> until, Action? eachFrame = null)
    {
        var last = double.NegativeInfinity;
        r.Run(scenario, seconds, 0.1, () =>
        {
            eachFrame?.Invoke();
            if (r.Now - last >= 1)
            {
                last = r.Now;
                r.R.Server((p, s) => AceM3Writers.DefenderNotification(p, s, "Tusker Slave", 4, 0.1, 1, 4, false, 0));
            }

            return until();
        });
    }

    private static List<(uint Spell, double At)> Recasts(FightManaTests.Rig r, string line) => [.. r.Caster.Answered.Where(x => LineOf(x.Spell) == line && !x.Fizzled).Select(x => (x.Spell, x.At))];

    /// <summary>Records the mana in the first frame after each armour charge (the scripted caster charges and sends the vital at once; the regeneration is off).</summary>
    private static Action AfterCharges(FightManaTests.Rig r, List<(uint Spell, uint Cost, uint After)> into)
    {
        var seen = 0;
        return () =>
        {
            for (; seen < r.Caster.Charged.Count; seen++)
            {
                var (spell, cost) = r.Caster.Charged[seen];
                if (LineOf(spell) is { } name && Armour.Contains(name))
                {
                    into.Add((spell, cost, r.Mana));
                }
            }
        };
    }

    [Fact]
    public void Run_9s_shape_a_recast_master_held_over_her_maximum_goes_under_fire_and_the_way_out_stays_paid_at_the_worst_roll()
    {
        // Run 9 at 04:47:39 UTC: "Impenetrability waits for mana: 377 of the 380 the way out needs (cast up to 294 + reserve 86) ... the need is over her maximum 377". Here master's price (the dearest level in the book, VIII,
        // on all twelve equipped items: 100 + 14 x 12 = 268) and the way out's line are her maximum and 3; the pass casts VII, which ACE charges on the five leather pieces: at most 70 + 14 x 5 = 140.
        var (r, scenario) = UnderFire(rig => MaxMana(rig) + 3 - MastersPrice(rig, "Impenetrability"), rig => MaxMana(rig) - 10);
        r.Caster.CeilingCost = true; // every cast charges its worst roll
        var reserve = MaxMana(r) + 3 - MastersPrice(r, "Impenetrability");
        var level = PassLevel(r, "Impenetrability");
        var worst = WorstRoll(r, "Impenetrability", level);
        Assert.Equal(268u, MastersPrice(r, "Impenetrability"));
        Assert.Equal((7, 140u), (level, worst));
        Assert.True(MastersPrice(r, "Impenetrability") + reserve > MaxMana(r), "master's need is over her maximum");
        Assert.True(worst + reserve <= r.Mana, $"the pass's worst roll {worst} and the line {reserve} fit her mana {r.Mana}");
        var start = r.Now;
        var charges = new List<(uint Spell, uint Cost, uint After)>();

        RunUnderFire(r, scenario, 40, () => Recasts(r, "Impenetrability").Count > 0 && charges.Count > 0, AfterCharges(r, charges));
        Dump(r);

        var recast = Assert.Single(Recasts(r, "Impenetrability"));
        Assert.True(recast.At < start + 25, $"recast at {recast.At - start:0.#} s, before its lapse at 25 s");
        Assert.Equal(level, LevelOf(recast.Spell));
        Assert.Equal(0, scenario.BuffsExpired);
        var charge = Assert.Single(charges);
        Assert.Equal(worst, charge.Cost);
        Assert.True(charge.After >= reserve, $"after the worst roll the mana {charge.After} still pays the way out's {reserve}");
        Assert.Contains(r.Log.Lines, l => l.Contains("buff refresh: hard: Impenetrability has", StringComparison.Ordinal) && l.Contains("the way out's guard priced Brogard's Defiance: no dearer level is cast (m6-armour-recast)", StringComparison.Ordinal)); // level VII of the line
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("over her maximum", StringComparison.Ordinal));
    }

    [Fact]
    public void Run_11s_shape_a_need_one_under_her_maximum_as_master_priced_it_is_reached_by_the_policys_fills_and_the_line_is_recast_before_it_lapses()
    {
        // Run 11 from 16:22 UTC: "Impenetrability waits for mana: 157 of the 381 ... (cast up to 294 + reserve 87)", her maximum 382: the target one under her maximum, which no press reaches by the policy's arithmetic, and
        // the press toward it waited for its whole give (ArmourRecastUpkeepTests, on her numbers). In the rig her press gives at most its cap (45 here), so its whole give fits and the presses climb a give at a time: under
        // master's price they stop within a give of her maximum, short of the need one under it; at the guard's own number (the pass's worst roll, far under her maximum) the climb reaches it and the line is recast.
        var (r, scenario) = UnderFire(rig => MaxMana(rig) - 1 - MastersPrice(rig, "Impenetrability"), _ => 150, left: 40, dance: true);
        var reserve = MaxMana(r) - 1 - MastersPrice(r, "Impenetrability");
        var need = WorstRoll(r, "Impenetrability", PassLevel(r, "Impenetrability")) + reserve;
        Assert.True(r.Mana < need, $"mana {r.Mana} under the guard's {need}");
        Assert.True(need < MaxMana(r), $"the guard's {need} under her maximum {MaxMana(r)}");
        var start = r.Now;

        RunUnderFire(r, scenario, 60, () => Recasts(r, "Impenetrability").Count > 0);
        Dump(r);

        Assert.NotEmpty(Recasts(r, "Impenetrability"));
        Assert.True(Recasts(r, "Impenetrability")[0].At < start + 40, "recast before its lapse at 40 s");
        Assert.Equal(0, scenario.BuffsExpired);
        Assert.Contains(r.Log.Lines, l => l.Contains("vitals policy: press ", StringComparison.Ordinal) && l.Contains("upkeep target " + need + ": ", StringComparison.Ordinal)); // the policy fills toward the guard's own number (master's: 435)
    }

    [Fact]
    public void A_level_that_cannot_be_met_under_fire_gives_way_to_the_highest_level_that_leaves_the_way_out_paid()
    {
        // The pass's level (VII, Brogard's Defiance, at most 140 on the five pieces) and the way out's line are over her maximum by 3: under fire no fill can meet them. VI costs the same 70 base in the rig; V (50 + 14 x 5 = 120) fits.
        var (r, scenario) = UnderFire(rig => MaxMana(rig) + 3 - WorstRoll(rig, "Impenetrability", PassLevel(rig, "Impenetrability")), MaxMana);
        r.Caster.CeilingCost = true;
        var reserve = MaxMana(r) + 3 - WorstRoll(r, "Impenetrability", PassLevel(r, "Impenetrability"));
        Assert.Equal(120u, WorstRoll(r, "Impenetrability", 5));
        var charges = new List<(uint Spell, uint Cost, uint After)>();

        RunUnderFire(r, scenario, 40, () => Recasts(r, "Impenetrability").Count > 0 && charges.Count > 0, AfterCharges(r, charges));
        Dump(r);

        var recast = Assert.Single(Recasts(r, "Impenetrability"));
        Assert.Equal(5, LevelOf(recast.Spell)); // Impenetrability V
        Assert.Equal(0, scenario.BuffsExpired);
        var charge = Assert.Single(charges);
        Assert.Equal(120u, charge.Cost);
        Assert.True(charge.After >= reserve, $"after the worst roll the mana {charge.After} still pays the way out's {reserve}");
        var fit = Assert.Single(r.Log.Lines, l => l.Contains("buff refresh: Impenetrability: ", StringComparison.Ordinal) && l.Contains("(m6-armour-recast)", StringComparison.Ordinal));
        Assert.Contains("Brogard's Defiance costs up to 140 on 5 pieces, which with the way out's " + reserve + " is over her maximum " + MaxMana(r), fit, StringComparison.Ordinal);
        Assert.Contains("under fire Impenetrability V (up to 120) is cast", fit, StringComparison.Ordinal);
        Assert.Contains(r.Log.Lines, l => l.Contains("Impenetrability: the fight's guard priced level V: Impenetrability V is cast, not Brogard's Defiance", StringComparison.Ordinal)); // the pass's own check after
    }

    [Fact]
    public void With_no_hostile_near_the_pass_casts_the_level_the_rule_gives_uncapped()
    {
        // The same line as above at a lull (no creature, no hit): the guard is not in force, so the pass is not capped.
        var (r, scenario) = UnderFire(rig => MaxMana(rig) + 3 - WorstRoll(rig, "Impenetrability", PassLevel(rig, "Impenetrability")), MaxMana, tuskers: 0);
        r.Run(scenario, 40, 0.1, () => Recasts(r, "Impenetrability").Count > 0);
        Dump(r);

        var recast = Assert.Single(Recasts(r, "Impenetrability"));
        Assert.Equal(7, LevelOf(recast.Spell));
        Assert.DoesNotContain(r.Log.Lines, l => l.Contains("(m6-armour-recast)", StringComparison.Ordinal));
    }
}
