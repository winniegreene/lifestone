using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Rating;

namespace Lifestone.Client.Tests.Session.Autopilot;

public sealed partial class SteerDeskTests
{
    [Fact]
    public void History_freezes_each_observed_level_and_keeps_the_original_rating_and_incident()
    {
        var rig = LevelledRig();
        var rows = new List<SprintRecord>();
        var history = new SprintHistory("sprint", 9, "test", rows.Add);
        var pick = new GroundPick(RatingPlayMode.On, "test", null, null, null, false, "hold") { Pass = 11 };
        var report = new RatingPlay.Report(pick, [], "{\n  \"level\":30\n}", "{\"why\":\"hold\"}");
        void Tick()
        {
            rig.Turn();
            history.Tick(rig.View, rig.Logic, report, null, null, 16);
        }

        Tick();
        rig.Advance(0.1);
        rig.World.Trip.Vendor.R.PrivateInt(PlayerQualities.LevelProperty, 34);
        Tick();
        rig.Advance(0.1);
        ((EventBus)rig.View.Events).Publish(new PlayerDied("You died!", 0, DeathNoticeSource.VictimNotification));
        Tick();
        rig.Advance(0.1);
        rig.World.Trip.Vendor.R.PrivateInt(43, 1);
        Tick();
        history.Close("shutdown");

        Assert.All(rows, r => Assert.DoesNotContain('\n', r.Encode()));
        var json = rows.Select(r => JsonSerializer.Deserialize<JsonElement>(r.Encode())).ToArray();
        Assert.Equal([30, 34, 34], rows.Where(r => r.Kind == "snapshot").Select(r => r.Level));
        var before = json.First(r => r.GetProperty("kind").GetString() == "snapshot").GetProperty("data");
        Assert.Equal(30, before.GetProperty("status").GetProperty("level").GetInt32());
        Assert.True(before.GetProperty("sheets").TryGetProperty("inventory", out _));
        Assert.Single(rows, r => r.Kind == "forecast");
        Assert.Single(rows, r => r.Kind == "incident");
        Assert.Equal(11, Assert.Single(rows, r => r.Kind == "outcome").Decision);
        Assert.Single(rig.Events, line => line.Contains("\"kind\":\"death\"", StringComparison.Ordinal));
        Assert.Equal(1, rig.Logic.RunTally!.Deaths);
    }

    [Fact]
    public void Forecast_errors_use_hunt_xp_and_include_the_cost_of_failed_entry()
    {
        var window = new HuntInterval("armory", 1200, 0);
        window.Add("travel", 30, 4, 0, 0, 0);
        window.Add("quest", 30, 5000, 0, 0, 0);
        window.Add("hunt", 60, 20, 1, 0, 1);
        var outcome = JsonSerializer.SerializeToElement(window.Finish("retreat"));
        Assert.Equal(1200, outcome.GetProperty("huntXpH").GetDouble());
        Assert.Equal(600, outcome.GetProperty("wallXpH").GetDouble());
        Assert.Equal(-600, outcome.GetProperty("errorXpH").GetDouble());
        var failed = new HuntInterval("armory", 1200, 0);
        failed.Add("travel", 60, 0, 0, 1, 0);
        var result = JsonSerializer.SerializeToElement(failed.Finish("death"));
        Assert.False(result.GetProperty("enteredHunt").GetBoolean());
        Assert.Equal(0, result.GetProperty("wallXpH").GetDouble());
        Assert.Equal(JsonValueKind.Null, result.GetProperty("huntXpH").ValueKind);
    }

    [Fact]
    public void Incidents_include_a_minute_before_and_fifteen_seconds_after_without_repeats()
    {
        var window = new IncidentWindow();
        for (var i = 0; i < 90; i++)
        {
            Assert.Null(window.Add(i, i, false));
        }

        Assert.Equal(Enumerable.Range(30, 61), window.Add(90, 90, true)!.Cast<int>());
        Assert.Equal([91], window.Add(91, 91, true)!.Cast<int>());
        Assert.Equal([106], window.Add(106, 106, false)!.Cast<int>());
        Assert.Null(window.Add(107, 107, false));
        Assert.Equal(1, window.Number);
    }
}
