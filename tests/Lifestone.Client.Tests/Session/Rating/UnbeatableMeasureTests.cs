using System.Globalization;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Tests;
using Xunit;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The one measure of a pack she cannot beat (<see cref="RatedSpotHer.Unbeatable"/>), on her level-80 dungeon-fit sheet: its death chance with her heals over the 1 % bar. Two Grievvers are no wall, though the no-heal tail
/// of two is 6 %; one Banderling Crusher is. Set <c>LIFESTONE_UNBEATABLE_SHEET</c> to another <c>sheet.json</c> to rate another her, and <c>LIFESTONE_UNBEATABLE_KINDS</c> to print more packs.
/// <c>Tier=Tool</c>: it reads a file outside the repository's tracked files, so it is no part of the default run.
/// </summary>
public sealed class UnbeatableMeasureTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint Grievver = 43486;
    private const uint BanderlingCrusher = 43485;

    /// <summary>The sheet <c>tools\auto-ground.ps1 -Her Qwinnie -Level 80</c> rates the way in on: her dungeon-fit run's level-80 folder in the main checkout.</summary>
    private static string SheetPath => Environment.GetEnvironmentVariable("LIFESTONE_UNBEATABLE_SHEET") is { Length: > 0 } given
        ? given
        : Path.Combine(RepositoryFiles.MainCheckout, "cache", "dungeon-fit", "runs", "Qwinnie", "19b7a034bf12", "level-80", "sheet.json");

    /// <summary>
    /// tools\fight-sim.ps1, Qwinnie at level 80 as last saved: <c>matchup --pack 43486x3</c> 0.0 % deaths with her heals (54.1 % bolts only); <c>matchup 43485</c> 3.9 % deaths with her heals with one on her.
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Tool")]
    public void A_Grievver_pack_is_no_wall_and_a_Banderling_Crusher_is()
    {
        Assert.True(File.Exists(SheetPath), $"no sheet at {SheetPath}: run tools\\dungeon-fit.ps1 -Her Qwinnie for level 80, or set LIFESTONE_UNBEATABLE_SHEET");
        var her = HerSheetFile.FromJson(File.ReadAllText(SheetPath), HerTables.FromDats(fixture.Dats, string.Empty));
        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var c = CultureInfo.InvariantCulture;

        GroupRating Rate(uint wcid, int count)
        {
            var kind = Bestiary.Find(wcid) ?? throw new InvalidOperationException($"class {wcid} is not in the bestiary");
            Span<GroupMember> pack = [GroupMember.Of(her, kind, times, paces) with { Count = count }];
            var fight = RatedSpotHer.Unbeatable(her, pack, times, paces);
            output.WriteLine(string.Create(c, $"{kind.Identity.Name} x{count}: healed death {fight.DeathTailHealed:0.####}, no-heal tail {fight.DeathTail:0.####}, won {fight.Won}, the old way-in figure {RatedSpotHer.Death(fight, GroundPickRule.DeathBar):0.####}; {fight.Reason}"));
            return fight;
        }

        var each = Enumerable.Range(1, 4).Select(n => Rate(Grievver, n)).ToArray();
        var crusher = Rate(BanderlingCrusher, 1);
        Assert.All(each.Append(crusher), f => Assert.Equal(f.DeathTailHealed > GroundPickRule.DeathBar, RatedSpotHer.Walls(in f))); // the one measure: the healed chance over the bar
        Assert.False(RatedSpotHer.Walls(in each[1]), "two Grievvers are a wall");
        Assert.True(RatedSpotHer.Walls(in crusher), "one Banderling Crusher is no wall");

        // LIFESTONE_UNBEATABLE_KINDS: more packs to print, as wcid x count with commas between (43486x3,14800x1), to set beside the simulator's matchup of each
        foreach (var pack in (Environment.GetEnvironmentVariable("LIFESTONE_UNBEATABLE_KINDS") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = pack.Split('x');
            Rate(uint.Parse(parts[0], c), parts.Length > 1 ? int.Parse(parts[1], c) : 1);
        }
    }

    /// <summary>
    /// Her mana in a fight is her bar, her regeneration, her presses and, past the stamina she holds, the dance with Revitalize Self, as the simulator plays it (docs/rating.md, "A group"). Her kit holds
    /// no drink (<c>cache/m6/sprint/run-fresh-m6r7p/step3-levelup.log</c> 05:05:04.897: "no potion is bought or kept"), and none is counted. <c>toolsight-sim.ps1 matchup N --her-sheet</c> on this sheet,
    /// 2,000 fights a row with her heals: Crystal Golem (14800) 0.0 % deaths with one and 0.1 % with four; Olthoi Warrior (23482) 3.1 % with six; Banderling Crusher (43485) 5.6 % with one. Read through
    /// the planner's wall (<see cref="RatedSpotHer.Unbeatable"/>) and the fight's target rating (<see cref="RatedSpotHer.Of"/>'s death chances, which <see cref="RatedTargets.Choose"/> reads).
    /// </summary>
    [RequiresDatsFact]
    [Trait("Tier", "Tool")]
    public void Her_dance_pays_the_kills_and_with_no_Revitalize_Self_the_mana_rule_still_bites()
    {
        Assert.True(File.Exists(SheetPath), $"no sheet at {SheetPath}");
        var json = File.ReadAllText(SheetPath);
        var tables = HerTables.FromDats(fixture.Dats, string.Empty);
        var her = HerSheetFile.FromJson(json, tables);
        var times = CreatureAttackTimes.For(fixture.Dats);
        var paces = CreaturePaces.For(fixture.Dats);
        var body = RatedBody.FromSheetJson(json);
        var c = CultureInfo.InvariantCulture;
        Assert.True(her.Rest.Revitalizes > 0 && her.Rest.PressesPerSecond > 0, "her sheet dances with Revitalize Self");
        var bare = her with { Revitalizes = [] };

        (GroupRating Wall, double Target) Both(HerSheet sheet, uint wcid, int count)
        {
            var kind = Bestiary.Find(wcid) ?? throw new InvalidOperationException($"class {wcid} is not in the bestiary");
            Span<GroupMember> pack = [GroupMember.Of(sheet, kind, times, paces) with { Count = count }];
            var wall = RatedSpotHer.Unbeatable(sheet, pack, times, paces);
            var target = RatedSpotHer.Of(sheet, body, [wcid], times, paces, tables, GroundPickRule.DeathBar).Kills[wcid].Death[count - 1];
            output.WriteLine(string.Create(c, $"{(ReferenceEquals(sheet, her) ? "her" : "no Revitalize Self")}: {kind.Identity.Name} ({wcid}) x{count}: healed {wall.DeathTailHealed:0.####}, the target's {target:0.####}, mana for the kills {wall.ManaForKills:0.#}; {wall.Reason}"));
            return (wall, target);
        }

        foreach (var (wcid, count) in new (uint, int)[] { (14800, 1), (14800, 4), (43486, 3), (24958, 6) })
        {
            var (wall, target) = Both(her, wcid, count);
            Assert.False(RatedSpotHer.Walls(in wall), $"{wcid} x{count} is a wall");
            Assert.True(target <= GroundPickRule.DeathBar, $"{wcid} x{count} is no target");
            var (lost, lostTarget) = Both(bare, wcid, count);
            Assert.Equal((FightVerdict.Lose, GroupRating.ManaReason), (lost.Verdict, lost.Reason));
            Assert.True(RatedSpotHer.Walls(in lost) && lostTarget > GroundPickRule.DeathBar);
        }

        // over the bar, as in the simulator, and no longer for her mana
        foreach (var (wcid, count) in new (uint, int)[] { (23482, 6), (43485, 1) })
        {
            var (wall, target) = Both(her, wcid, count);
            Assert.True(RatedSpotHer.Walls(in wall) && target > GroundPickRule.DeathBar, $"{wcid} x{count} is no wall");
            Assert.NotEqual(GroupRating.ManaReason, wall.Reason);
        }

        var one = RatedTargets.Choose([new RatedTargetKind(14800, 1, 1, 1, Both(her, 14800, 1).Target), new RatedTargetKind(43485, 1, 1, 1, Both(her, 43485, 1).Target)], 0, 0, GroundPickRule.DeathBar);
        Assert.Equal((true, false), (one[14800].Target, one[43485].Target));
    }
}
