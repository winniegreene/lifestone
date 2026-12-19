using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// M6 16 Q8 (the one fight-back, part 2): the quest steps' kill and their walks' defence cast through the skirmish (<c>QuestStepLeg.Skirmish.cs</c>). Each decision is shown on one state, over the stand-in ACE of the quest
/// walk's tests (<see cref="QuestRig"/>).
/// </summary>
public sealed class QuestSkirmishTests
{
    private const uint Npc = 0x7F68200D;
    private const uint Reaver = 0x80001950;
    private const string ReaverName = "Jungle Reaver";
    private const uint Gout = 0x80007AA4;
    private const uint GoutWcid = 21164; // creature-resists.json: ResistFire 0, ResistCold 0.65 (the world database's table)

    private static QuestPlace Room => new(QuestRig.HomeCell, new Vector3(89, 12, 94), "her room");

    private static QuestThing Brighteyes => new(22642, "Brighteyes, the Tailor");

    private static QuestRig Rig()
    {
        var rig = new QuestRig();
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) => rig.Kill(target);
        return rig;
    }

    private static QuestRun GoRun(QuestRig rig) =>
        new(rig.Context(), QuestRig.Quest("test-go", new QuestDone(null, "never said", null), null, QuestRig.Step(0, QuestStepKind.Go, "to Brighteyes", place: Room, target: Brighteyes), QuestRig.Step(1, QuestStepKind.Talk, "her intro", target: Brighteyes)), JourneyPlans.FromHome, null, "0-0");

    private static void FirstWalkAttacked(QuestRig rig, Action attacked)
    {
        var first = true;
        rig.Travel.RunningSteps = r =>
        {
            if (!first || r.Destination.Name != "her room")
            {
                return 0;
            }

            first = false;
            attacked();
            return int.MaxValue;
        };
    }

    [Fact]
    public void A_walk_defender_with_a_sliver_of_health_gets_the_cheapest_fire_bolt()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () =>
        {
            rig.Attacker(Reaver, "Tusker Guard", 3f, 22593);
            rig.R.Server((p, s) => AceWireWriters.UpdateHealth(p, s, Reaver, 0.02f));
        });
        var (_, status) = rig.Run(GoRun(rig));
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.Contains($"cast:{WarSpellData.BoltLineIds["fire"][0]}@{Reaver:X8}", rig.Events);
    }

    private static string Trace(QuestRig rig) => string.Join(" | ", rig.Lines("kill").Concat(rig.Lines("fight-back")).Take(40));

    private static int CastsAt(QuestRig rig, uint guid) => rig.Events.Count(e => e.StartsWith("cast:", StringComparison.Ordinal) && e.EndsWith($"@{guid:X8}", StringComparison.Ordinal));

    /// <summary>
    /// The 90 s wait and the mana line. State: a Jungle Reaver bites her walk, her mana and stamina at 0 (nothing to cast, nothing to dance with), no regeneration. No fight path leaves on a mana line (docs/autopilot-rules.md,
    /// "Staying alive"): with the Reaver on her there is no rest, so the skirmish leaves it at once and the same walk goes on.
    /// </summary>
    [Fact]
    public void With_no_mana_and_no_dance_an_attacker_is_left_at_once_and_the_walk_goes_on()
    {
        QuestRig Attacked(out ScenarioStatus status, out double seconds)
        {
            var rig = Rig();
            rig.Caster.ManaRegenPerSecond = 0;
            rig.Caster.SetVitals(0, 0);
            FirstWalkAttacked(rig, () => rig.Attacker(Reaver, ReaverName, 3f));
            var start = rig.Now;
            (_, status) = rig.Run(GoRun(rig), maxSeconds: 900);
            seconds = rig.Now - start;
            Assert.Equal(0, CastsAt(rig, Reaver));
            return rig;
        }

        var rig = Attacked(out var status, out var seconds);
        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.True(seconds < 10, $"{seconds:0.0} s"); // no wait: nothing rests under attack
        Assert.Single(rig.Lines($"fight-back: mana 0 is under "), l => l.Contains($"with '{ReaverName}' 0x{Reaver:X8} attacking: no dance pays and no spare drink is held: left; the walk goes on", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("why=no-mana"));
        Assert.Empty(rig.Lines("recovery=rest-for-mana: ")); // no rest taken
        Assert.Contains(rig.Lines("recovery=rest-for-mana not taken: a creature attacks her: no rest under attack"), l => l.Contains("kill: ", StringComparison.Ordinal));
        Assert.Contains(" fail=none", Assert.Single(rig.Lines("quest: key=test-go")), StringComparison.Ordinal);
    }

    /// <summary>
    /// The element and the dance (the live Gout of ladder64). State: a Gout (fire resistance 0) bites her walk with her mana at 20; she holds the fire and the cold lines. The stamina dance pays the bolt first, the skirmish casts the
    /// cold bolt (the line that hits its weenie hardest), it dies, and the same walk goes on; no fire bolt.
    /// </summary>
    [Fact]
    public void A_fire_immune_attacker_with_her_mana_low_gets_the_cold_bolt_through_the_skirmish_and_the_walk_goes_on()
    {
        var rig = Rig();
        var fire = ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id).ToArray();
        var cold = WarSpellData.BoltLineIds["cold"].Take(fire.Length).Select(id => (ushort)id).ToArray();
        for (var i = 0; i < cold.Length; i++)
        {
            rig.Caster.Table[cold[i]] = rig.Caster.Table[fire[i]] with { Id = cold[i], Name = "Frost Bolt " + LevelFloor.Roman[i] };
        }

        rig.Armed([.. cold]);
        rig.CasterVitals = true;
        rig.Caster.ManaRegenPerSecond = 0;
        rig.Caster.StaminaRegenPerSecond = 0;
        rig.Caster.SetVitals(20, 275);
        FirstWalkAttacked(rig, () => rig.Attacker(Gout, "Gout", 3f, GoutWcid));
        rig.CastAt = (spell, target) =>
        {
            if (cold.Contains((ushort)spell))
            {
                rig.Kill(target);
            }
            else
            {
                rig.MagicLine("You singe Gout for 0 points with Ilservian's Flame.");
            }
        };

        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.NotEmpty(rig.Lines("kill: the dance for Frost Bolt "));
        var atGout = rig.Events.Where(e => e.EndsWith("@80007AA4", StringComparison.Ordinal)).ToList();
        Assert.Contains(cold, id => Assert.Single(atGout) == $"cast:{id}@80007AA4");
        Assert.DoesNotContain(fire, id => rig.Events.Contains($"cast:{id}@80007AA4"));
        Assert.Single(rig.Lines("fight-back: 'Gout' 0x80007AA4 is dead"));
        Assert.Single(rig.Lines("walk fight-back: check after: the walk to to Brighteyes went on after 1 fight-back(s): it arrived"));
    }

    /// <summary>
    /// Bolts of 0 points (the quest steps' rule, kept by the skirmish for this host). State: only the fire line, a Gout singed for 0 points by each bolt, no Harm Other in the book. After <see cref="ShotLedger.WastedBeforeDrop"/>
    /// bolts its bolts are given up, no life spell answers it, it is left, and the same walk goes on: never the kill's timeout.
    /// </summary>
    [Fact]
    public void An_attacker_her_bolts_do_not_hurt_is_left_and_the_walk_goes_on()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () => rig.Attacker(Gout, "Gout", 3f, GoutWcid));
        rig.CastAt = (_, _) => rig.MagicLine("You singe Gout for 0 points with Ilservian's Flame.");

        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.True(ShotLedger.WastedBeforeDrop == CastsAt(rig, Gout), Trace(rig));
        Assert.Single(rig.Lines($"fight-back: 'Gout' 0x80007AA4: {ShotLedger.WastedBeforeDrop} bolts in a row came to nothing"));
        Assert.Single(rig.Lines("fight-back: 'Gout' 0x80007AA4: its bolts came to nothing"), l => l.Contains("left; the walk goes on", StringComparison.Ordinal));
        Assert.Empty(rig.Lines("way out is due"));
        Assert.Single(rig.Lines("walk fight-back: check after: the walk to to Brighteyes went on after 1 fight-back(s): it arrived"));
    }

    /// <summary>
    /// The reach. State: a Jungle Reaver 30 m off casts a bolt at her walk (inside her bolt's own range). The skirmish casts from where she stands, no walk.
    /// </summary>
    [Fact]
    public void An_attacker_inside_her_bolts_range_is_bolted_from_where_she_stands_with_no_chase()
    {
        QuestRig Attacked()
        {
            var rig = Rig();
            FirstWalkAttacked(rig, () =>
            {
                rig.Creature(Reaver, ReaverName, 30f);
                rig.MagicLine(ReaverName + " casts Flame Bolt I on you");
            });
            var (_, status) = rig.Run(GoRun(rig));
            Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
            return rig;
        }

        var after = Attacked();
        Assert.DoesNotContain(after.Travel.Requests, r => r.Destination.Name == ReaverName);
        Assert.Equal(1, CastsAt(after, Reaver));
        Assert.Single(after.Lines("fight-back: 'Jungle Reaver' 0x80001950 is dead"));
    }

    /// <summary>
    /// The bound. State: a Jungle Reaver that resists every bolt and bites on. The skirmish's own bound sets its way out due and the walk fails by the old name (<c>go:walk-fight:kill:timeout</c>), so the errand's walk rule keeps it
    /// callable; a resist is no bolt that came to nothing, so she does not run past it.
    /// </summary>
    [Fact]
    public void An_attacker_that_resists_every_bolt_ends_the_walk_at_the_skirmishs_bound_by_the_same_name()
    {
        var rig = Rig();
        FirstWalkAttacked(rig, () => rig.Attacker(Reaver, ReaverName, 3f));
        rig.CastAt = (_, _) =>
        {
            rig.Attacker(Reaver, ReaverName, 3f);
            rig.MagicLine(ReaverName + " resists your spell");
        };

        var (_, status) = rig.Run(GoRun(rig), maxSeconds: 400);

        Assert.Equal(ScenarioStatus.Failed, status);
        Assert.NotEmpty(rig.Lines("kill: the skirmish's way out is due (why=timeout)"));
        Assert.Contains(rig.Lines("quest: key=test-go"), l => l.Contains(" fail=go:walk-fight:kill:timeout", StringComparison.Ordinal));
    }

    /// <summary>
    /// Mana Conversion untrained and drinks in the pack: at mana 90, over the bolt's 70 and under the bolt and the next press together, she presses Stamina to Mana Self from the stamina she holds, then bolts; no drink is spent (sprint m6r17,
    /// 2026-12-16T12:54:11 UTC: at 14 mana neither the bolt nor the press could be cast, and a Mana Potion paid).
    /// </summary>
    [Fact]
    public void With_Mana_Conversion_untrained_she_presses_before_the_mana_is_gone_and_drinks_nothing()
    {
        var rig = new QuestRig(manaTinctures: 1) { CasterVitals = true };
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) => rig.Kill(target);
        var skills = rig.R.H.State.Self.Qualities.Skills;
        skills.Remove(MageTemplate.ManaConversion);
        rig.Caster.ManaRegenPerSecond = 0;
        rig.Caster.SetVitals(90, 275);
        FirstWalkAttacked(rig, () => rig.Attacker(Reaver, ReaverName, 3f));

        var (_, status) = rig.Run(GoRun(rig));

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        var press = rig.Events.FindIndex(e => e.StartsWith("self:", StringComparison.Ordinal));
        var bolt = rig.Events.FindIndex(e => e.EndsWith($"@{Reaver:X8}", StringComparison.Ordinal));
        Assert.True(press >= 0 && bolt > press, string.Join(" ", rig.Events) + " | " + string.Join(" | ", rig.Lines("fire dance")));
        Assert.NotEmpty(rig.Lines("fire dance: mana 90 is under "));
        Assert.Empty(rig.Caster.ManaTincturesDrunk);
    }

    private const uint Prowler = 0x800040E4;
    private const uint ProwlerWcid = 192; // Drudge Prowler (try 5, 2026-11-25 22:00:43.246 UTC: "weenie 192")

    /// <summary>
    /// Her mana at <paramref name="mana"/> and her stamina at 0 (no dance pays), a Drudge Prowler that does not attack her standing where her walk cannot go round it (the walker's <c>npc-in-lane</c>), the scripted ACE regenerating her mana: the fight
    /// with it, with <paramref name="tinctures"/> Mana Tinctures in her pack.
    /// </summary>
    private static (QuestRig Rig, QuestRun Run, ScenarioStatus Status) NoManaInTheLane(uint mana, uint tinctures)
    {
        var rig = new QuestRig(manaTinctures: tinctures) { CasterVitals = true };
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        rig.Armed([.. ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => (ushort)b.Id)]);
        rig.CastAt = (_, target) => rig.Kill(target);
        rig.Caster.SetVitals(mana, 0);
        rig.Creature(Prowler, "Drudge Prowler", 10f, ProwlerWcid);
        var walks = 0;
        rig.Travel.Refuse = r => r.Destination.Name == "her room" && ++walks == 1 ? $"plan 2 rung 0: no path: npc-in-lane:0x{Prowler:X8}: 0x{Prowler:X8} (Drudge Prowler) stands where the plan cannot go round" : null;
        var run = GoRun(rig);
        var (_, status) = rig.Run(run, maxSeconds: 400);
        return (rig, run, status);
    }

    /// <summary>
    /// Try 5, 2026-11-25 21:22:05 UTC (Worcer's Missing Heirlooms, step 10): mana 2 of 155 under Harm Other II's 20, no Mana Potion held (her first was bought at 21:25:02), Mana Conversion untrained so no dance pays: the quest
    /// failed <c>go:walk-fight:kill:no-mana</c>. Now, with no drink and nothing attacking her, she rests for the mana once (<c>recovery=rest-for-mana</c>) and the fight goes on to the kill and the walk.
    /// </summary>
    [Fact]
    public void Out_of_mana_with_no_drink_and_nothing_on_her_she_rests_once_and_fights_on()
    {
        var (rig, run, status) = NoManaInTheLane(mana: 0, tinctures: 0);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig) + " | " + string.Join(" | ", rig.Lines("rest")));
        Assert.Single(rig.Lines("recovery=rest-for-mana: mana 0 is under "));
        Assert.Single(rig.Lines("check after: recovery=rest-for-mana: the mana is back after "));
        Assert.Empty(rig.Lines("a mana drink first"));
        Assert.Equal(1, CastsAt(rig, Prowler));
        Assert.Single(rig.Lines("walk fight-back 1: 'Drudge Prowler' 0x800040E4 is dead; the same walk to to Brighteyes goes on"));
        var said = ((IStationSays)run).Said?.Text;
        Assert.Equal(AutopilotPlain.RestsForManaInFight(lying: false), said); // the Prowler 10 m off is in sight: on her feet
        Assert.Null(AutopilotPlain.Jargon(said!));
        Assert.Null(AutopilotPlain.Jargon(AutopilotPlain.RestsForManaInFight(lying: true)));
    }

    /// <summary>The same with a Mana Tincture held and her mana at 30: the fight's own drink rule drinks it and she fights on; no rest.</summary>
    [Fact]
    public void Out_of_mana_with_a_drink_held_she_drinks_and_fights_on_with_no_rest()
    {
        var (rig, _, status) = NoManaInTheLane(mana: 30, tinctures: 1); // the tincture's 50 pays the rig's 70-mana bolt from 30

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig));
        Assert.NotEmpty(rig.Lines("a mana drink first: Mana Tincture"));
        Assert.Single(rig.Caster.ManaTincturesDrunk);
        Assert.Empty(rig.Lines("recovery=rest-for-mana"));
        Assert.Equal(1, CastsAt(rig, Prowler));
    }

    private const uint Sneaker = 0x80007EB7; // r7's lane creature (the sprint's one-window.log, 2026-12-08 03:30:09.563 UTC)
    private const uint SneakerWcid = 940; // Drudge Sneaker (QuestWalkFightBackTests: the try 5 log's "weenie 940")
    private const uint HarmOtherII = 1172; // HarmOtherRows: II is 1172

    /// <summary>
    /// The r7 shape (the sprint's one-window.log, 2026-12-08 03:30:05 to 03:30:10 UTC, Nen Ai's Pet Drudge, step 5 to the Greenmire Cider): a Drudge Sneaker that does not attack her stands where her walk cannot go round; her
    /// bolts cost 15 (Flame Bolt III's, "mana 15 of up to 15" at 03:30:10.221) and come to nothing, so Life Magic takes it with Harm Other II (20 mana, "under Harm Other II's 20" at 03:30:09.563), and her mana is 15. Stamina 0
    /// and no drink: no dance pays. No mana comes back while she bolts; from the Harm Other on it regenerates at <paramref name="manaRegen"/> a second. The Harm Other kills it.
    /// </summary>
    private static (QuestRig Rig, ScenarioStatus Status) SneakerInTheLane(double manaRegen)
    {
        var rig = new QuestRig { CasterVitals = true };
        rig.Npc(Npc, Brighteyes.Name, 22642, QuestRig.HomeCell, new Vector3(90, 12, 94));
        var bolts = ArenaProfile.LineNamed(ArenaProfile.WarLineName)!.Spells.Select(b => b.Id).ToArray();
        foreach (var id in bolts)
        {
            rig.Caster.Table[id] = rig.Caster.Table[id] with { BaseMana = 15 }; // whichever bolt her skill picks
        }

        rig.Caster.Table[HarmOtherII] = WorldActionRig.Spell(HarmOtherII, DatReaderWriter.Enums.SpellType.Boost) with
        {
            Name = "Harm Other II",
            School = DatReaderWriter.Enums.MagicSchool.LifeMagic,
            Power = 50, // the test's: the pick reads the rows' take, not the power
            BaseMana = 20,
            BaseRangeConstant = 20f,
            BaseRangeMod = 0f,
        };
        rig.Armed([.. bolts.Select(id => (ushort)id), (ushort)HarmOtherII]);
        var wasted = 0;
        rig.CastAt = (spell, target) =>
        {
            if (spell == HarmOtherII)
            {
                rig.Kill(target);
                return;
            }

            rig.MagicLine("You singe Drudge Sneaker for 0 points with Ilservian's Flame."); // a bolt that came to nothing
            if (++wasted == ShotLedger.WastedBeforeDrop)
            {
                rig.Caster.ManaRegenPerSecond = manaRegen;
            }
        };
        rig.Caster.ManaRegenPerSecond = 0;
        rig.Caster.StaminaRegenPerSecond = 0;
        rig.Caster.SetVitals(15, 0);
        rig.Creature(Sneaker, "Drudge Sneaker", 7.9f, SneakerWcid); // 7.9 m, as at 03:30:09.563; hostile, not attacking
        var walks = 0;
        rig.Travel.Refuse = r => r.Destination.Name == "her room" && ++walks == 1 ? $"plan 2 rung 0: no path: npc-in-lane:0x{Sneaker:X8}: 0x{Sneaker:X8} (Drudge Sneaker) stands where the plan cannot go round" : null;
        var (_, status) = rig.Run(GoRun(rig), maxSeconds: 400);
        return (rig, status);
    }

    /// <summary>
    /// r7 at 03:30:09.565 to 03:30:10.167 UTC. The rest for the mana waited for the bolt's cost, not the Harm Other's that was short ("the mana is back after 0.0 s: mana 15 -> 15 of 166, Flame Bolt III's 15 paid"); the next
    /// Harm Other was short again, the skirmish set the way out due (<c>why=no-mana</c>) and the quest failed <c>go:walk-fight:kill:no-mana</c>. After: the rest waits for Harm Other II's 20, the Harm Other is cast, the Sneaker
    /// dies and the same walk goes on.
    /// </summary>
    [Fact]
    public void R7_short_of_a_harm_other_in_the_lane_she_rests_for_that_cast_and_fights_on()
    {
        var (rig, status) = SneakerInTheLane(manaRegen: 2.0);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig) + " | " + string.Join(" | ", rig.Lines("rest")));
        Assert.Single(rig.Lines("recovery=rest-for-mana: mana "), l => l.Contains($" is under Harm Other II's 20 with 'Drudge Sneaker' 0x{Sneaker:X8} attacking;", StringComparison.Ordinal) && l.Contains("until she pays Harm Other II's 20", StringComparison.Ordinal));
        Assert.Single(rig.Lines("check after: recovery=rest-for-mana: the mana is back after "), l => l.Contains("Harm Other II's 20 paid", StringComparison.Ordinal));
        Assert.Contains($"cast:{HarmOtherII}@{Sneaker:X8}", rig.Events);
        Assert.Empty(rig.Lines("why=no-mana"));
        Assert.Single(rig.Lines($"walk fight-back 1: 'Drudge Sneaker' 0x{Sneaker:X8} is dead; the same walk to to Brighteyes goes on"));
    }

    /// <summary>
    /// r7 at 03:30:10.165 UTC, the brief's shape: short of the Harm Other again after the fight's one rest. Before: <c>kill: the skirmish's way out is due in the fight in the lane (why=no-mana)</c> and the quest failed
    /// <c>go:walk-fight:kill:no-mana</c>. After: no fight path leaves on a mana line (docs/autopilot-rules.md, "Staying alive"): the skirmish leaves the Sneaker and the same walk goes on; no regeneration here, so the rest ends at
    /// its bound unpaid.
    /// </summary>
    [Fact]
    public void R7_still_short_after_the_one_rest_the_creature_in_the_lane_is_left_and_the_walk_goes_on()
    {
        var (rig, status) = SneakerInTheLane(manaRegen: 0);

        Assert.True(status == ScenarioStatus.Succeeded, Trace(rig) + " | " + string.Join(" | ", rig.Lines("rest")));
        Assert.Single(rig.Lines("recovery=rest-for-mana: mana 15 is under Harm Other II's 20"));
        Assert.Single(rig.Lines($"fight-back: mana 15 is under Harm Other II's 20 with 'Drudge Sneaker' 0x{Sneaker:X8} attacking: no dance pays and no spare drink is held: left; the walk goes on"));
        Assert.DoesNotContain($"cast:{HarmOtherII}@{Sneaker:X8}", rig.Events);
        Assert.Empty(rig.Lines("why=no-mana"));
        Assert.Single(rig.Lines($"walk fight-back 1: 'Drudge Sneaker' 0x{Sneaker:X8} still stands (the fight left it); the same walk to to Brighteyes goes on"));
        Assert.Contains(" fail=none", Assert.Single(rig.Lines("quest: key=test-go")), StringComparison.Ordinal);
    }

    /// <summary>The rest's refusals, in their order: one rest a fight, a held drink first, never under attack, and from level 36 or with Mana Conversion trained none (docs/autopilot-rules.md, "Her rest to recharge").</summary>
    [Theory]
    [InlineData(false, false, false, true, true, null)]
    [InlineData(false, false, false, false, false, null)] // a character the rest policy does not hold rests as the kill always did
    [InlineData(true, false, false, true, true, "the one rest for mana of this fight was taken")]
    [InlineData(false, false, true, true, true, "a mana drink is held: the drink comes first")]
    [InlineData(false, true, false, true, true, "a creature attacks her: no rest under attack")]
    [InlineData(false, false, false, true, false, "from level 36, or with Mana Conversion trained, she does not rest for mana")]
    public void The_rest_for_mana_is_refused_by_rule(bool taken, bool attacked, bool drinkHeld, bool policy, bool mayLieDown, string? why) =>
        Assert.Equal(why, QuestStepLeg.ManaRestRefusal(taken, attacked, drinkHeld, policy, mayLieDown));
}
