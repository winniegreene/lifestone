using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Xunit;

namespace Lifestone.Client.Tests.Session.Rating;

/// <summary>
/// The ground one who swings picks for himself at each level, on his own sheets (<see cref="SwordsmanSheet"/>), the way in counted: his ladder file's grounds, those he leaves them for in a dungeon, and every outdoor ground. The
/// whole catalogue gives the same picks.
/// </summary>
public sealed partial class SwordsmanPickDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const string Redoubt = "holtburg-redoubt", Lodge = "tusker-lodge", Cave = "tusker-cave", Abode = "tusker-abode", Quarters = "tusker-quarters", Barracks = "tusker-barracks", Crag = "crystalline-crag", Retreat = "tusker-retreat", Den = "black-spawn-den-sho";

    private static IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)>? s_maps; // seconds a map: built once for the class

    private IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)> Maps => s_maps ??= [.. GroundCatalog.All
        .Where(g => g.Outdoor is not null || g.Key is Redoubt or Lodge or Retreat or Cave or Abode or Quarters or Den or Barracks)
        .OrderBy(g => g.Key, StringComparer.Ordinal)
        .AsParallel().AsOrdered()
        .Select(g => (g, new RatedGroundMaps(fixture.Dats, null).For(g)))];

    /// <summary>
    /// A tenth over the most kills an hour he ever made live: 140 in 1,221 s of the Tusker Cave, from level 15 to 20 with another's round on him (<c>climb/step3-levelup.log</c> of <c>cache/live/h12-a</c>). Every ground is held to it on every
    /// sheet up to 40 (<see cref="Pick(HerSheet, RatedBody, Func{string, bool}?)"/>), and he has not lived past 39. At 60 with the sword the Tusker Retreat is rated at 461, which no hour of his tests.
    /// </summary>
    private const double Most = 1.1 * 3600 * 140 / 1221;

    private static string Rung(int level) => LadderLoader.For(CharacterRole.Fighter).RungFor(level).GroundKey!;

    /// <summary>With the dirk and the shield he starts with.</summary>
    private (GroundPick Pick, IReadOnlyDictionary<string, RatedGround> Rated) Pick(int level) => Pick(SwordsmanSheet.Plain(level, fixture.Dats), SwordsmanSheet.Body(level));

    private (GroundPick Pick, IReadOnlyDictionary<string, RatedGround> Rated) Pick(HerSheet him, RatedBody body, Func<string, bool>? may = null)
    {
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        var maps = may is null ? Maps : [.. Maps.Where(m => may(m.Ground.Key))];
        var (pick, rated, _) = RatingPlay.Compute(RatingPlayMode.On, him, body, Rung(him.Level), settingOff: true, toldToSwitch: false, maps, tables, GroundCatalog.EmbeddedKeys());
        Assert.All(rated.Where(_ => him.Level <= 40), r => Assert.InRange(r.KillsPerHour, 0, Most));
        return (pick, rated.ToDictionary(r => r.Key));
    }

    /// <summary>
    /// <paramref name="ground"/> is what pays him the most, and he goes there when it pays enough more than his ladder's own (<paramref name="leaves"/>): with the dirk and the shield he starts with, or with the Sword of Lost Light and the
    /// Superior Shield (<paramref name="better"/>). Where the others of a pack stand is not known (<see cref="SheetSwing.BehindTodo"/>): with every blow past his shield he picks <paramref name="bare"/>.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, false, Redoubt, Redoubt, false, Redoubt)]
    [InlineData(6, false, Redoubt, Redoubt, false, Redoubt)]
    [InlineData(10, false, Lodge, Lodge, false, Lodge)]
    [InlineData(12, false, Cave, Lodge, false, Lodge)]
    [InlineData(20, false, Abode, Cave, true, Cave)]
    [InlineData(20, true, Abode, Abode, false, Cave)]
    [InlineData(30, false, Abode, Abode, false, Abode)]
    [InlineData(30, true, Abode, Quarters, false, Quarters)]
    [InlineData(40, false, Barracks, Quarters, true, Quarters)]
    [InlineData(40, true, Barracks, Den, true, Den)]
    [InlineData(60, false, Barracks, Crag, true, Crag)]
    [InlineData(60, true, Barracks, Crag, true, Crag)]
    public void He_picks_his_own_ground_and_leaves_home_for_it(int level, bool better, string rung, string ground, bool leaves, string bare)
    {
        var him = better ? SwordsmanSheet.At(level, fixture.Dats) : SwordsmanSheet.Plain(level, fixture.Dats);
        var (pick, _) = Pick(him, SwordsmanSheet.Body(level));

        Assert.Equal((rung, ground, leaves), (Rung(level), pick.Best?.Key, pick.Leaves));
        Assert.InRange(pick.Best!.KillsPerHour, 55, Most);

        // his first departure waits for a pick and goes with this one
        var gate = new FirstPickGate();
        gate.Arm(NullLogSink.Instance, () => { });
        Assert.NotNull(gate.Hold(0, rung));
        gate.Picked(pick);
        Assert.Null(gate.Hold(1, rung));
        Assert.False(gate.Unavailable(ground));
        Assert.NotEmpty(gate.PlanFor(ground)!);

        var unshielded = (him with { Swing = him.Swing! with { Shield = [] } }).Over(HerTables.FromDats(fixture.Dats, string.Empty));
        Assert.Equal(bare, Pick(unshielded, SwordsmanSheet.Body(level)).Pick.Best?.Key);
    }

    /// <summary>His first settings file lets the rating send him to some of the grounds only (<c>[Grounds]</c>). It leaves him one he survives at every level, so he does not stand at home for want of a hunt.</summary>
    [RequiresDatsTheory]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(20)]
    [InlineData(30)]
    [InlineData(40)]
    [InlineData(60)]
    public void His_first_settings_file_leaves_him_a_ground_at_every_level(int level)
    {
        var file = AutopilotGroundRules.Of("his", AutopilotSettingsFile.FirstSwordsman());

        var (pick, _) = Pick(SwordsmanSheet.Plain(level, fixture.Dats), SwordsmanSheet.Body(level), ground => file.Refusal(ground, GroundTaker.Rating, level) is null);

        Assert.NotNull(pick.Best);
        Assert.Null(file.Refusal(pick.Best.Key, GroundTaker.Rating, level));
        Assert.InRange(pick.Best.KillsPerHour, 55, Most);
    }

    /// <summary>
    /// With no buff bot only his own lines stand on him. From 15 on his ladder's ground of the level is then not safe for him, with a kit in the pack or without one, and a ground of his lower levels is. This is the best paid of
    /// those, and its kills an hour. His first settings file leaves the rating one of them.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(15, true, Redoubt, 244)]
    [InlineData(15, false, Redoubt, 244)]
    [InlineData(20, true, Lodge, 108)]
    [InlineData(20, false, Redoubt, 263)]
    [InlineData(30, true, Lodge, 201)]
    [InlineData(30, false, Lodge, 143)]
    [InlineData(40, true, Lodge, 259)]
    [InlineData(40, false, Lodge, 259)]
    [InlineData(60, true, Cave, 222)]
    [InlineData(60, false, Cave, 222)]
    public void With_no_buff_bot_a_ground_of_his_lower_levels_is_safe_and_that_of_his_level_is_not(int level, bool kit, string best, double kills)
    {
        var (sheet, body) = SwordsmanSheet.Alone(fixture.Dats, level, kit);

        var rated = Pick(sheet, body).Rated;

        var lower = Enumerable.Range(5, level - 5).Select(Rung).Distinct().Where(key => key != Rung(level)).Select(key => rated[key]);
        var paid = lower.Where(r => r.Open && r.Survives).MaxBy(r => r.XpPerHour);
        Assert.Equal((false, best), (rated[Rung(level)].Survives, paid?.Key));
        Assert.Equal(kills, paid!.KillsPerHour, 1.0);
        var file = AutopilotGroundRules.Of("his", AutopilotSettingsFile.FirstSwordsman());
        Assert.NotNull(Pick(sheet, body, key => file.Refusal(key, GroundTaker.Rating, level) is null).Pick.Best);
    }

    /// <summary>
    /// A round goes on to the nearest stop, so where it starts decides what it holds: from his best spot alone it has 100 kills an hour of the Tusker Cave at 12, and 220 from the best of 24. A mage's has one start, and her
    /// own pace.
    /// </summary>
    [RequiresDatsFact]
    public void His_round_of_a_dungeon_is_tried_from_more_than_his_best_spot()
    {
        double Kills(SpotHer hunter) => GroundPickRule.Rate(On(Cave).Ground, On(Cave).Map, hunter, generated: false).KillsPerHour;
        var him = Hunter(SwordsmanSheet.Plain(12, fixture.Dats), SwordsmanSheet.Body(12), Cave);

        Assert.InRange(Kills(him), 2 * Kills(him with { TourStarts = 1 }), Most);
        var mage = Hunter(HerSheet.Build(SwordsmanSheet.Read(12) with { Swing = null }, RatingTables.FromDats(fixture.Dats, string.Empty).Tables), SwordsmanSheet.Body(12), Cave);
        Assert.Equal((SpotPace.MeasuredSwinging, 1, SpotPace.MeasuredLive), (him.Pace, mage.TourStarts, mage.Pace));
    }

    private (HuntingGround Ground, GroundMapRead Map) On(string ground) => Maps.Single(m => m.Ground.Key == ground);

    /// <summary>The numbers a live pick ranks a ground's map with.</summary>
    private SpotHer Hunter(HerSheet sheet, RatedBody body, string ground)
    {
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        var (_, _, all) = RatingPlay.Compute(RatingPlayMode.On, sheet, body, ground, settingOff: true, toldToSwitch: false, [On(ground)], tables, GroundCatalog.EmbeddedKeys());
        return RatedTargets.ForMap(On(ground).Ground, On(ground).Map.Map!, all);
    }

    /// <summary>
    /// He walks to none that comes to him by itself. A thousand seconds more before each walk, which no wait for a creature to come back hides, change nothing at a place of the Cave where all he kills notice him or are called by one that
    /// does. They cost him kills where one does neither.
    /// </summary>
    [RequiresDatsFact]
    public void Who_comes_to_him_by_himself_costs_him_no_walk()
    {
        var map = On(Cave).Map.Map!;
        var him = Hunter(SwordsmanSheet.Plain(12, fixture.Dats), SwordsmanSheet.Body(12), Cave);
        var slow = him with { Kills = him.Kills.ToDictionary(k => k.Key, k => k.Value with { ApproachPauseSeconds = k.Value.ApproachPauseSeconds + 1000 }) };
        var paid = SpotRanking.Rank(map, him, 60, null, out _).BestSpots.Select(spot =>
        {
            var come = SpotRanking.StandingPack(map, him with { ReachRule = PackReachRule.Rooms }, spot);
            return (AllCome: spot.Hits.All(come.Contains), Share: SpotRanking.Score(map, slow, map.Candidates.First(c => c.Id == spot.Candidate)).XpPerHour / spot.XpPerHour);
        }).ToLookup(s => s.AllCome, s => s.Share);

        Assert.NotEmpty(paid[true]);
        Assert.All(paid[true], share => Assert.Equal(1, share, 1e-9));
        Assert.All(paid[false], share => Assert.InRange(share, 0, 1));
        Assert.Contains(paid[false], share => share < 0.9);
    }

    /// <summary>With what he is at 10 the Lodge pays him three times the Redoubt, and no portal to it admits him at 9.</summary>
    [RequiresDatsFact]
    public void A_ground_he_cannot_enter_is_no_candidate()
    {
        var (pick, rated) = Pick(SwordsmanSheet.Plain(10, fixture.Dats) with { Level = 9 }, SwordsmanSheet.Body(10) with { Level = 9 });

        Assert.Equal((false, true, Redoubt), (rated[Lodge].Open, rated[Lodge].XpPerHour > 2 * rated[Redoubt].XpPerHour, pick.Best?.Key));
        Assert.True(Pick(10).Rated[Lodge].Open);
    }

    /// <summary>The floor of a rung is half his kills an hour on its ground (fighter.json, sources.move_on_rule): the rating's, with his walk from creature to creature and his looting in it.</summary>
    [RequiresDatsTheory]
    [InlineData(10, Lodge)]
    [InlineData(12, Cave)]
    [InlineData(20, Abode)]
    [InlineData(40, Barracks)]
    public void The_floor_of_a_rung_is_half_his_kills_an_hour_there(int level, string ground)
    {
        Assert.Equal(ground, Rung(level));
        Assert.InRange(2 * Floor(level) / Pick(level).Rated[ground].KillsPerHour, 0.95, 1.05);
    }

    private static double Floor(int level) => LadderLoader.For(CharacterRole.Fighter).RungFor(level).MoveOn.KillsAnHourFloor!.Value;

    /// <summary>
    /// The rating is held to the hours of his with his loot on, by the figures he had when each began: the kills an hour the round of the ground is rated at, and those he made in his fights there, his walks and his rests in them
    /// (<c>climb/step3-levelup.log</c> of the run under <c>cache/live</c>; docs/hazzard.md, "Where he climbs", has the counts). Rated with a walk to every creature, a mage's pace and a rest standing in peace the first three were 205, 202 and
    /// 205. His pace was measured in these same three (<see cref="SpotPace.MeasuredSwinging"/>), so what they test is the map's walks and his rests, not his standing. The Abode's had no part in it. He went from level 20 to 25 in
    /// <c>h13-a</c>, and this is his sheet at 22: at 25 one pull more is one he survives, and he is rated at 229. In the last three he took pulls larger than those he survives, which the rating does not promise, so they hold it from above alone.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData("h14-own", Lodge, 344.5, 0.9)]
    [InlineData("h16-own", Cave, 305.2, 0.9)]
    [InlineData("h19-own", Cave, 307.6, 0.9)]
    [InlineData("h13-a", Abode, 229.3, 0.88)]
    [InlineData("h18-own", Abode, 85.4, 0)]
    [InlineData("h21-own", Abode, 114.8, 0)]
    [InlineData("h23-own", Abode, 116.8, 0)]
    public void The_rating_is_held_to_the_hours_he_gave(string run, string ground, double given, double least)
    {
        var (sheet, body) = SwordsmanSheet.Lived(fixture.Dats, run);
        var rated = Pick(sheet, body, key => key == ground).Rated[ground].KillsPerHour;
        Assert.True(rated / given > least && rated / given < 1.1, $"rated {rated}, given {given}");
    }

    /// <summary>
    /// At the Redoubt the floor is half the live count: a double of him with no buff bot killed 38 in 733 s of fighting, from level 6 to 9 (docs/hazzard.md, "Where he climbs"). On his sheet at 8 the rating has 210 an hour of those 187, an
    /// eighth too many: he keeps more of a corpse there than where his pace was measured, and stands longer at it (<c>TODO(dungeon-fit-pace-derived)</c>). The bot's round makes it 300 at 6.
    /// </summary>
    [RequiresDatsFact]
    public void The_rating_of_the_Redoubt_is_held_to_the_live_count()
    {
        const double live = 3600.0 * 38 / 733;
        var (sheet, body) = SwordsmanSheet.Alone(fixture.Dats);

        Assert.InRange(Pick(sheet, body).Rated[Redoubt].KillsPerHour / live, 1.1, 1.15);
        Assert.InRange(Pick(6).Rated[Redoubt].KillsPerHour / live, 1.55, 1.65);
        Assert.Equal(Math.Floor(live / 2), Floor(6));
    }

    /// <summary>
    /// What his standing at the Redoubt costs the rating. With hands that kill at one blow he made 98 kills there in 1,554 s from level 8 to 10, and 93 in 1,556 s from 13 to 15 (<c>climb/step3-levelup.log</c> of <c>cache/live/h06-a</c> and
    /// <c>h09-a</c>), standing 7.73 and 8.04 s a kill, the steps to a corpse in it. At the 2.85 s of the Lodge and the Cave the rating has 19 and 30 percent too many. With the standing of the hour it is within a tenth, on a ground his
    /// walks were not measured on.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(8, 7.73, 3600.0 * 98 / 1554)]
    [InlineData(15, 8.04, 3600.0 * 93 / 1556)]
    public void At_the_Redoubt_it_is_his_standing_that_is_missing(int level, double stood, double given)
    {
        var (sheet, body) = SwordsmanSheet.Alone(fixture.Dats, level);
        var (own, cestus) = (sheet.Swing!.Sheet!, SwordsmanSheet.Lived(fixture.Dats, "h14-own").Sheet.Swing!.Sheet!);
        var swing = cestus with { AttributeFactor = own.AttributeFactor, AnimationSpeed = own.AnimationSpeed };
        var him = Hunter((sheet with { Swing = sheet.Swing with { Sheet = swing } }).Over(HerTables.FromDats(fixture.Dats, string.Empty)), body, Redoubt);

        double Kills(double stand) => GroundPickRule.Rate(On(Redoubt).Ground, On(Redoubt).Map, him with { Pace = him.Pace with { StandSecondsPerKill = stand } }, generated: false).KillsPerHour;
        Assert.InRange(Kills(him.Pace.StandSecondsPerKill) / given, 1.15, 1.35);
        Assert.InRange(Kills(stood) / given, 0.9, 1.1);
    }
}
