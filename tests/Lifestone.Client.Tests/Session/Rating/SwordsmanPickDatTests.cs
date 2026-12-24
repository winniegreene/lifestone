using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Grounds;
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
public sealed class SwordsmanPickDatTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const string Redoubt = "holtburg-redoubt", Lodge = "tusker-lodge", Cave = "tusker-cave", Abode = "tusker-abode", Quarters = "tusker-quarters", Barracks = "tusker-barracks", Crag = "crystalline-crag", Retreat = "tusker-retreat", Den = "black-spawn-den-sho";

    private static IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)>? s_maps; // seconds a map: built once for the class

    private IReadOnlyList<(HuntingGround Ground, GroundMapRead Map)> Maps => s_maps ??= [.. GroundCatalog.All
        .Where(g => g.Outdoor is not null || g.Key is Redoubt or Lodge or Retreat or Cave or Abode or Quarters or Den or Barracks)
        .OrderBy(g => g.Key, StringComparer.Ordinal)
        .AsParallel().AsOrdered()
        .Select(g => (g, new RatedGroundMaps(fixture.Dats, null).For(g)))];

    private static string Rung(int level) => LadderLoader.For(CharacterRole.Fighter).RungFor(level).GroundKey!;

    private (GroundPick Pick, IReadOnlyDictionary<string, RatedGround> Rated) Pick(int level) => Pick(SwordsmanSheet.At(level, fixture.Dats), SwordsmanSheet.Body(level));

    private (GroundPick Pick, IReadOnlyDictionary<string, RatedGround> Rated) Pick(HerSheet him, RatedBody body, Func<string, bool>? may = null)
    {
        var tables = RatingTables.FromDats(fixture.Dats, string.Empty);
        var maps = may is null ? Maps : [.. Maps.Where(m => may(m.Ground.Key))];
        var (pick, rated, _) = RatingPlay.Compute(RatingPlayMode.On, him, body, Rung(him.Level), settingOff: true, toldToSwitch: false, maps, tables, GroundCatalog.EmbeddedKeys());
        return (pick, rated.ToDictionary(r => r.Key));
    }

    /// <summary>
    /// <paramref name="ground"/> is what pays him the most, and he goes there when it pays enough more than his ladder's own (<paramref name="leaves"/>). Where the others of a pack stand is not known (<see cref="SheetSwing.BehindTodo"/>):
    /// with every blow past his shield he picks <paramref name="bare"/>.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(5, Redoubt, Redoubt, false, Redoubt)]
    [InlineData(6, Redoubt, Redoubt, false, Redoubt)]
    [InlineData(10, Lodge, Retreat, false, Retreat)]
    [InlineData(12, Cave, Retreat, true, Retreat)]
    [InlineData(20, Abode, Abode, false, Abode)]
    [InlineData(30, Abode, Den, true, Quarters)]
    [InlineData(40, Barracks, Barracks, false, Barracks)]
    [InlineData(60, Barracks, Crag, true, Crag)]
    public void He_picks_his_own_ground_and_leaves_home_for_it(int level, string rung, string ground, bool leaves, string bare)
    {
        var (pick, _) = Pick(level);

        Assert.Equal((rung, ground, leaves), (Rung(level), pick.Best?.Key, pick.Leaves));
        Assert.InRange(pick.Best!.KillsPerHour, 90, 260);

        // his first departure waits for a pick and goes with this one
        var gate = new FirstPickGate();
        gate.Arm(NullLogSink.Instance, () => { });
        Assert.NotNull(gate.Hold(0, rung));
        gate.Picked(pick);
        Assert.Null(gate.Hold(1, rung));
        Assert.False(gate.Unavailable(ground));
        Assert.NotEmpty(gate.PlanFor(ground)!);

        var him = SwordsmanSheet.At(level, fixture.Dats);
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

        var (pick, _) = Pick(SwordsmanSheet.At(level, fixture.Dats), SwordsmanSheet.Body(level), ground => file.Refusal(ground, GroundTaker.Rating, level) is null);

        Assert.NotNull(pick.Best);
        Assert.Null(file.Refusal(pick.Best.Key, GroundTaker.Rating, level));
        Assert.InRange(pick.Best.KillsPerHour, 90, 260);
    }

    /// <summary>The Lodge pays him three times the Redoubt at 5, and no portal to it admits him before 10.</summary>
    [RequiresDatsFact]
    public void A_ground_he_cannot_enter_is_no_candidate()
    {
        var (pick, rated) = Pick(5);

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
    /// At the Redoubt the floor is half the live count: a double of him at 6, with no buff bot, killed 38 in 738 s of fighting (docs/hazzard.md, "Where he climbs"). The rating is held to it on that double's sheet, 157 an hour of
    /// 185; the bot's round makes it 223.
    /// </summary>
    [RequiresDatsFact]
    public void The_rating_of_the_Redoubt_is_held_to_the_live_count()
    {
        const double live = 3600.0 * 38 / 738;
        var (sheet, body) = SwordsmanSheet.Alone(fixture.Dats);

        Assert.InRange(Pick(sheet, body).Rated[Redoubt].KillsPerHour / live, 0.8, 1.0);
        Assert.InRange(Pick(6).Rated[Redoubt].KillsPerHour / live, 1.0, 1.25);
        Assert.Equal(Math.Floor(live / 2), Floor(6));
    }
}
