using System.Collections.Immutable;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Vitals;
using Xunit;

namespace Lifestone.Client.Tests.Session.Vitals;

/// <summary>
/// A caster with a weak melee and a bolt book that lays its own vulnerabilities, read by the one threat model (<see cref="AttackTiming"/>) that the race, the walk's pull and the approach check all read. The creature is the Mosswart
/// Cynic of the villa trip's walk (weenie 87769; <c>cache/m6/sprint/run-fresh-m6r7l/step3-levelup.log</c>, 2026-12-09 18:32:54 and 19:46:41 UTC): its book (SELECT spell, probability FROM ace_world.weenie_properties_spell_book WHERE
/// object_Id = 87769) holds Incantation of Imperil Other, Flame Arc, Frost Bolt, Lightning Bolt and Cold, Fire and Lightning Vulnerability Other, each at 2.02 (ACE's <c>TryRollSpell</c>: 2 %, rolled in book order); the bolts deal
/// 142 to 204 a projectile and each vulnerability multiplies her resistance by 3.1 (SELECT base_Intensity, variance, stat_Mod_Val FROM ace_world.spell WHERE id IN (4423, 4447, 4451, 4479, 4481, 4483)). An attack every 1.86 s and the
/// melee hit through her armour at the log's factor 0.0143; its health 4275 (Health 4100 and Endurance 350 / 2: SELECT FROM ace_world.weenie_properties_attribute_2nd and _attribute), her 102.5 s to kill
/// it a stand-in the judgement does not read; her protection 0.35 against each element, her health and heal the walking race's of run 10 (245, 9.4 a second, the next heal 3.8 s). Draws nothing: the spells' facts are
/// the embedded <c>creature-arms.json</c>.
/// </summary>
public sealed class CasterThreatTests
{
    private const double Seconds = 1.86;
    private const double Protection = 0.35;
    private const double BoltTop = 204;
    private const double BoltMean = (142 + (62 / 2.0)) + (AttackTimings.MagicCriticalChance * AttackTimings.MagicCriticalAdd * BoltTop);
    private const double Vulnerability = 3.1;

    private static readonly LadderHitter WeakMelee = new("Mosswart Cynic", 87769, 20, 0.5, 200);

    /// <summary>The book in its order, each spell's share of the attacks ACE's roll gives it (2 % of what the spells before it leave).</summary>
    private static AttackTiming Cynic(bool vulnerabilities = true)
    {
        (uint Id, string Name, double Mean, double Top, uint Element)[] book =
        [
            (4312, "Incantation of Imperil Other", 0, 0, 0),
            (4423, "Incantation of Flame Arc", BoltMean, BoltTop, 0x10),
            (4447, "Incantation of Frost Bolt", BoltMean, BoltTop, 0x8),
            (4451, "Incantation of Lightning Bolt", BoltMean, BoltTop, 0x40),
            (4479, "Incantation of Cold Vulnerability Other", 0, 0, 0),
            (4481, "Incantation of Fire Vulnerability Other", 0, 0, 0),
            (4483, "Incantation of Lightning Vulnerability Other", 0, 0, 0),
        ];
        var spells = book.Where(s => vulnerabilities || !s.Name.Contains("Vulnerability", StringComparison.Ordinal))
            .Select((s, k) => new SpellAttack(s.Id, s.Name, 0.02 * Math.Pow(0.98, k), s.Mean, s.Top, s.Element, null))
            .ToImmutableArray();
        return new AttackTiming(87769, "Mosswart Cynic", Seconds, 1 - spells.Sum(s => s.Share), 1, spells, "the test's caster");
    }

    private static ComingCreature Read(AttackTiming timing, uint n = 0) =>
        new(0x800199F2 + n, "Mosswart Cynic", 60, false, (FightLines.MeanHit(WeakMelee) * 0.0143 * timing.HitsPerSecond) + timing.SpellPerSecond(_ => Protection), Math.Max(FightLines.CriticalHit(WeakMelee) * 0.0143, timing.LargestSpellHit(_ => Protection)), 4275, 102.5, "the test's read");

    /// <summary>The Cynic as the guard reads it on her (its incoming and its largest hit), for the walk's tests.</summary>
    internal static (double PerSecond, double Largest) CynicOnHer()
    {
        var read = Read(Cynic());
        return (read.IncomingPerSecond!.Value, read.LargestHit);
    }

    private static LosingRaceInput Walking() => new(245, 0, 0, 9.4, 3.8, RecallWayOut.Seconds) { KillUnknown = "no attacker read on her" };

    /// <summary>
    /// Its bolts' largest hit counts the vulnerability its own book lays on her: 204 through her protection of 0.35 is 71.4, and under its Lightning Vulnerability of 3.1 it is 221.3 (live: 167 and 156 from its Lightning Bolt under it,
    /// 62 and 51 from its Frost Bolt before its Cold Vulnerability). A vulnerability on her already as large is not counted twice; a book with none is read as before.
    /// </summary>
    [Fact]
    public void A_casters_own_vulnerabilities_count_in_its_hits_on_her()
    {
        Assert.Equal(BoltTop * Protection * Vulnerability, Cynic().LargestSpellHit(_ => Protection), 6);
        Assert.Equal(BoltTop * Protection, Cynic(vulnerabilities: false).LargestSpellHit(_ => Protection), 6);
        Assert.Equal(BoltTop * Protection * Vulnerability, Cynic().LargestSpellHit(_ => Protection * Vulnerability, _ => Vulnerability), 6); // one landed already: counted once

        var rate = Cynic().SpellPerSecond(_ => Protection, null);
        var bare = Cynic(vulnerabilities: false).SpellPerSecond(_ => Protection, null);
        Assert.True(rate > 2.5 * bare, $"{rate} against {bare}"); // the bolts' shares shift a little with the book's order; the vulnerability's 3.1 dominates
        Assert.True(Read(Cynic()).IncomingPerSecond > 3 * FightLines.MeanHit(WeakMelee) * 0.0143 * Cynic().HitsPerSecond);
    }

    /// <summary>
    /// The one decision: alone on her from a full bar of 245 its largest hit of 221 leaves her 3.8 s at its incoming, under the next heal's 3.8 s and the way out's 4.45 s, so it is one she cannot beat, alone or in a group; read without
    /// its vulnerabilities (as before) the race reads it won and it was pulled. A creature she beats is pulled as before.
    /// </summary>
    [Fact]
    public void A_caster_she_cannot_beat_is_deadly_and_never_pulled()
    {
        var alone = PullOnPurpose.Decide(Walking(), [Read(Cynic())], fullHealth: 245);
        Assert.Equal(PullCall.Deadly, alone.Call);
        Assert.False(alone.Pulls);
        Assert.StartsWith("'Mosswart Cynic' 0x800199F2 is one she cannot beat: alone on her from a full bar of 245 the race reads a death risk: its largest hit 221 ", alone.Why, StringComparison.Ordinal);

        var beatable = new ComingCreature(0x8000EA00, "Reaper", 30, false, 14.8 / 5, 11, 517, 22.6, "the walking race's Reaper");
        Assert.Equal(PullCall.Deadly, PullOnPurpose.Decide(Walking(), [beatable, Read(Cynic(), 1)], fullHealth: 245).Call);
        Assert.Equal(PullCall.Pull, PullOnPurpose.Decide(Walking(), [beatable], fullHealth: 245).Call);
        Assert.Equal(PullCall.Pull, PullOnPurpose.Decide(Walking(), [Read(Cynic(vulnerabilities: false))], fullHealth: 245).Call); // the old read: its 71 leaves her time
    }

    /// <summary>
    /// The approach check reads the same model: a camp of one Cynic takes its spells over the recall's 4.45 s and its largest hit, the bolt under its vulnerability (221 of 245, the line at the top): she cannot leave it alive.
    /// Without its vulnerabilities and its spell's top (the old read: the melee critical alone) the camp's loss was a few points and the approach passed.
    /// </summary>
    [Fact]
    public void The_approach_check_refuses_a_caster_she_cannot_beat()
    {
        var hostile = new GroundApproachHostile(87769, "Mosswart Cynic") { Level = 240, DamageTypes = 0x4, DVal = WeakMelee.DVal, DVar = WeakMelee.DVar, Strength = WeakMelee.Strength };
        var approach = new GroundApproach([0xC95B], [hostile], "the test's approach");

        var held = ApproachCheck.Judge("mire-hill", approach, 245, recallReady: true, (_, _) => (0.0143, 0x4u), (_, _) => Cynic(), _ => Protection);
        Assert.False(held.Survivable, held.Why);
        Assert.Equal(BoltTop * Protection * Vulnerability, held.Worst!.Value.LargestSpellHit, 6);
        Assert.Contains("or a spell's top of 221.3", held.Why, StringComparison.Ordinal);

        var old = ApproachCheck.Judge("mire-hill", approach, 245, recallReady: true, (_, _) => (0.0143, 0x4u), (_, _) => Cynic(vulnerabilities: false));
        Assert.True(old.Survivable, old.Why); // no spell read: the melee alone
    }
}
