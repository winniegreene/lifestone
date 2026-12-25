using System.Globalization;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>An hour of the swordsman's hunt by the level up job itself, on a scripted server (docs/hazzard.md, "How he fights", "How he stays alive" and "His own buffs").</summary>
[Collection(SharedComponentNeedsCollection.Name)]
public sealed class AutopilotSwordsmanHourTests(ITestOutputHelper output) : IDisposable
{
    private readonly BurnPlan _before = ComponentNeeds.Shared.Plan;

    private const double Hour = 3600;

    /// <summary>The hunt's own waits: for the weapon's appraisal, and for a body that is to stand still before a swing (<c>FightScenario.Swing.cs</c>).</summary>
    private const double NamedWait = 3;

    /// <summary>The spell table's Impenetrability II and Bludgeon Bane II, and the margin at which a line is due (<c>--buff-rebuff-margin-s</c>).</summary>
    private const double LineSeconds = 1800, Margin = 300;

    public void Dispose() => ComponentNeeds.Shared.StatePlan(_before);

    /// <summary>
    /// He kills the last creature on him with no more health than its largest hit takes (8 at level 12, docs/hazzard.md "How he stays alive"), and his pack is empty. The dead hit no more: he lies down where he won and hunts on.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(6)]
    [InlineData(5)]
    public void He_rests_where_he_won_with_less_health_than_one_hit_takes(int health)
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight && hour.Kills >= 1 && hour.Living == 1 && hour.Swings > 6, 900);
        while (hour.HealthNow > health && hour.Living == 1)
        {
            hour.Smite((int)Math.Min(8, hour.HealthNow - health));
            hour.Run(() => false, 0.3);
        }

        var kills = hour.Kills;
        hour.Run(() => hour.Kills > kills, 60);
        var (at, rests) = (hour.Now, hour.Rests.Count);
        Assert.True(hour.Living == 0 && hour.HealthNow <= health, $"{hour.Living} alive on him, {hour.HealthNow} health");
        hour.Run(() => hour.Kills > kills + 1, 400);

        Assert.DoesNotContain(hour.Log, l => l.At >= at && l.Text.StartsWith("recall: sending /lifestone", StringComparison.Ordinal));
        Assert.True(hour.Rests.Count > rests && hour.Kills > kills + 1 && hour.Autopilot.StopName is null, $"rests {hour.Rests.Count - rests}, kills {hour.Kills - kills}, {hour.Autopilot.State} {hour.Autopilot.StopName}");
        Assert.Empty(hour.Wrong);
    }

    /// <summary>
    /// He wins with less health than one hit takes, his pack is empty, and another of the kind stands in sight that has done nothing to him. He goes neither to it nor home: he rests on his feet until he would outlast it.
    /// </summary>
    [RequiresDatsFact]
    public void He_does_not_go_to_the_next_one_before_he_would_outlast_it()
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight && hour.Kills >= 1 && hour.Living == 1 && hour.Swings > 6, 900);
        hour.Sleeper(12);
        while (hour.HealthNow > 6 && hour.Living == 2)
        {
            hour.Smite((int)Math.Min(8, hour.HealthNow - 6));
            hour.Run(() => false, 0.3);
        }

        var kills = hour.Kills;
        hour.Run(() => hour.Kills > kills, 60);
        var (at, swings) = (hour.Now, hour.Swings);
        Assert.True(hour.Living == 1 && hour.HealthNow <= 6, $"{hour.Living} left, {hour.HealthNow} health");
        hour.Run(() => hour.Swings > swings, 400);
        Assert.True(hour.Swings > swings && hour.HealthNow > 15, $"he swings at {hour.Now:0} with {hour.HealthNow} health"); // a hit of 11, the largest the race counts for one, and what the way home needs
        hour.Run(() => hour.Kills > kills + 1, 60);

        Assert.True(hour.Kills > kills + 1 && hour.Autopilot.StopName is null, $"kills {hour.Kills - kills}, {hour.Autopilot.State} {hour.Autopilot.StopName}");
        Assert.DoesNotContain(hour.Log, l => l.At >= at && l.Text.StartsWith("recall: sending /lifestone", StringComparison.Ordinal));
        Assert.Empty(hour.Wrong);
    }

    /// <summary>
    /// He turns for home with nobody on him, and two run at him that have not struck yet. The fight costs him less than /lifestone would with those two on him: he kills them where he stands, and the command goes out after that. A
    /// third of their kind sleeps near by, and he does not wait for it.
    /// </summary>
    [RequiresDatsFact]
    public void He_fights_what_runs_at_him_before_he_goes_home()
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight && hour.Kills >= 1 && hour.Living == 0, 900);
        hour.Autopilot.RequestStop("host");
        hour.Run(() => hour.Autopilot.State == AutopilotState.Travel, 60);
        var (at, kills) = (hour.Now, hour.Kills);
        Assert.Equal((AutopilotState.Travel, 0), (hour.Autopilot.State, hour.Living));
        hour.Sleeper(20);
        hour.Runners(16, 2);
        hour.Run(() => hour.Autopilot.StopName is not null, 300);

        output.WriteLine(string.Join("\n", hour.Log.Where(l => l.At >= at).Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.At:0.0} {l.Category}: {l.Text}"))));
        var sent = Assert.Single(hour.Log, l => l.Text.StartsWith("recall: sending /lifestone", StringComparison.Ordinal));
        Assert.Equal(kills + 2, hour.Kills);
        Assert.InRange(sent.At - hour.LastKill, 0, 3);
        Assert.Empty(hour.Wrong);
    }

    /// <summary>
    /// No loss shows that one of them does to him: it runs at him and has not struck yet, or he has evaded it for longer than his loss is measured over. In the motion of /lifestone it reaches him, his shield is down and he evades
    /// less. With enough health for that he is told that he lives through the fight, and with too little that his health does not last.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void One_that_has_done_nothing_to_him_yet_counts_on_the_way_home(bool misses, bool fromAfar)
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight && hour.Kills >= 1 && hour.Living == 0, 900);
        (hour.EvadesAll, hour.AttacksNameNobody) = (misses, fromAfar);
        void Comes()
        {
            hour.Run(() => hour.Living == 0, 60);
            hour.Run(() => false, 11); // what the dead did is out of the measure
            Assert.Equal((0, null, null), (hour.Living, hour.Facts.WayHomeShort!(hour.View), hour.Facts.FightsFirst!(hour.View)));
            hour.Runners(16, misses ? 3 : 1);
            hour.Run(() => !misses || (hour.Living == 1 && hour.LastAttack > hour.LastKill), 60);
            hour.Run(() => false, misses ? 1 : 0);
        }

        Comes();
        Assert.Equal((1, null), (hour.Living, hour.Facts.WayHomeShort!(hour.View)));
        Assert.StartsWith("he lives through the fight with the 1 on him or running at him", hour.Facts.FightsFirst!(hour.View), StringComparison.Ordinal);

        hour.HealthIs(10);
        Comes();
        Assert.StartsWith("/lifestone binds the hands for 15.1 s in peace mode, which cost ", hour.Facts.WayHomeShort(hour.View), StringComparison.Ordinal);
    }

    /// <summary>One of two falls, and the other has struck at him but not since: it counts, though neither its next blow nor its run tells of it.</summary>
    [RequiresDatsFact]
    public void The_one_left_counts_before_it_strikes_again()
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight && hour.Kills >= 1 && hour.Living == 0, 900);
        hour.Run(() => false, 11);
        hour.Autopilot.RequestStop("host");
        hour.Run(() => hour.Autopilot.State == AutopilotState.Travel, 60);
        var kills = hour.Kills;
        hour.Runners(16, 2);
        hour.Run(() => hour.Kills > kills, 60);
        hour.Run(() => false, 0.2);

        Assert.True(hour.Living == 1 && hour.LastAttack < hour.LastKill && hour.Autopilot.State == AutopilotState.Travel, $"{hour.Living} on him, {hour.LastAttack:0.0} against {hour.LastKill:0.0}, {hour.Autopilot.State}");
        Assert.StartsWith("he lives through the fight with the 1 on him or running at him", hour.Facts.FightsFirst!(hour.View), StringComparison.Ordinal);
    }

    /// <summary>
    /// He comes with coin and nothing to heal with. What his first visit buys heals him in the hunt, and the next visit counts what the hunt used of it and fills him up again. With no kits to carry by his file it is the drinks.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(null, 629u)]
    [InlineData(0, 377u)]
    public void What_he_buys_in_town_heals_him_in_the_hunt_and_the_next_visit_counts_it(int? kits, uint ware)
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output, 5_000, [], Policies.Swordsman(healingKits: kits)) { HealerWares = true };
        var memory = PackRoomMemory.For(hour.State);
        hour.Run(() => memory.UseRecord is not null, 2 * Hour);
        output.WriteLine(hour.Table());
        var used = Assert.Single(hour.Used);
        Assert.True(used.Key == ware && used.Value > 1 && memory.UseRecord is not null, $"he used {used}");
        Assert.Equal(used.Value, memory.UseRecord.Use[ware]);

        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight, 900);
        var line = TripDesk.For(hour.State).Standing(hour.Ground)!.RemedyLines!.Choice(HealerCatalog.Default.Ware(ware)!.Kind)!.Value;
        Assert.True(line.Ware.Wcid == ware && line.Held >= (kits is null ? line.Keep : 1), $"he hunts on with {line.Held} of {line.Keep} {line.Ware.Name}"); // his purse does not pay all he drinks
        Assert.Empty(hour.Wrong);
        Assert.Equal((0, 0), (hour.Swallowed, hour.TooBusy));
    }

    /// <summary>
    /// He starts a session with two Handy kits and 60 pyreals. The opening trip is for kits, so kits are what it buys, although scrolls he could learn cost 50. The three it bought make a hundred uses, which is what four Adept kits hold,
    /// and that is the ware his money would buy next: the check after the trip counts them so.
    /// </summary>
    [RequiresDatsFact]
    public void A_session_that_starts_short_of_kits_buys_kits()
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output, 60, [20, 20], Policies.Swordsman()) { HealerWares = true };
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight, 900);

        Assert.Contains(hour.Log, l => l.Text.Contains("short of the session's start target: Handy Healing Kit 2<5", StringComparison.Ordinal));
        Assert.Equal(["bought 3 Handy Healing Kit"], hour.Log.Where(l => l.Text.Contains("resupply: bought ", StringComparison.Ordinal)).Select(l => l.Text[l.Text.IndexOf("bought ", StringComparison.Ordinal)..l.Text.IndexOf(" at ", StringComparison.Ordinal)]));
        Assert.Contains(hour.Log, l => l.Text.Contains("check after the top-up's trip: Handy Healing Kit 2 -> Adept Healing Kit 4 (target 4)", StringComparison.Ordinal));
    }

    /// <summary>
    /// A sword that sells for 10 lies on a corpse, and fells the tuskers of his ground faster than his dirk. It goes into his hand while nothing attacks him, and he fights on with it. Who comes at him while the hand is empty waits
    /// until it is filled. SELECT object_Id, type, value FROM ace_world.weenie_properties_int WHERE object_Id = 31115.
    /// </summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_better_sword_on_a_corpse_is_in_his_hand_for_the_next_fight(bool someoneComes)
    {
        const string Better = "Flaming Broad Sword + Round Shield";
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output)
        {
            Treasure = new HandItem("Flaming Broad Sword", 31115, 0x1, EquipMask.MeleeWeapon, 100, 20, 50, 44) { DamageType = 0x10, Value = 10, Ints = new Dictionary<uint, int> { [47] = 6, [353] = 2 } },
        };
        hour.Arms.Add(Better);
        hour.Run(() => hour.Hands == "Round Shield", 900);
        Assert.True(hour is { Hands: "Round Shield", Living: 0 }, $"{hour.Hands}, {hour.Living} alive");
        if (someoneComes)
        {
            hour.Runners(8, 1);
        }

        var (at, swings) = (hour.Now, hour.Swings);
        hour.Run(() => hour.Swings > swings + 3, 300);

        output.WriteLine(string.Join("\n", hour.Log.Where(l => l.At >= at - 30).Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.At:0.0} {l.Category}: {l.Text}"))));
        Assert.True(hour.Swings > swings + 3 && hour.Autopilot.StopName is null, $"{hour.Swings - swings} swings, {hour.Autopilot.State} {hour.Autopilot.StopName}");
        Assert.Equal(Better, hour.Hands);
        Assert.Contains(hour.Log, l => l.Text.StartsWith("loot: hands: they hold 'Academy Dirk' and 'Round Shield' and choose 'Flaming Broad Sword' 0x", StringComparison.Ordinal));
        Assert.Contains(hour.Log, l => l.Text.StartsWith("loot: hands: filled: ", StringComparison.Ordinal));
        Assert.Empty(hour.Wrong);
    }

    /// <summary>One runs at him on his way home that he would beat. He fights it first when an order sends him home, and not on a retreat: that way home leaves a fight he was not winning.</summary>
    [RequiresDatsTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void On_a_retreat_he_fights_nothing_first(bool retreats)
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output);
        hour.Run(() => hour.Autopilot.State == AutopilotState.Fight && hour.Kills >= 1 && hour.Living == 0, 900);
        hour.Run(() => false, 11); // what the dead did is out of the measure
        if (retreats)
        {
            hour.HealthIs(24);
            for (var i = 0; i < 4; i++)
            {
                hour.StrikesUnseen(1);
                hour.Run(() => false, 1);
            }
        }
        else
        {
            hour.Autopilot.RequestStop("host");
        }

        hour.Run(() => hour.Autopilot.State == AutopilotState.Travel, 120);
        hour.HealthIs(60);
        hour.Runners(16, 1);
        hour.Run(() => false, 0.5);

        Assert.Equal((AutopilotState.Travel, 1, retreats), (hour.Autopilot.State, hour.Living, hour.Log.Any(l => l.Text.StartsWith("retreat: taken from ", StringComparison.Ordinal))));
        Assert.Equal(retreats, hour.Facts.FightsFirst!(hour.View) is null);
    }

    [RequiresDatsTheory]
    [InlineData(new[] { 20, 20, 2 }, 1)]
    [InlineData(new[] { 2 }, 0)] // what this server's shops sell him heals nothing, so his pack is empty for most of it
    public void An_hour_of_his_hunt_at_level_twelve(int[] kits, int left)
    {
        using var dats = DatSet.Open();
        using var hour = new SwordsmanHour(dats, output, kits);

        hour.Run(() => hour.WayOut, 300);
        Assert.True(hour.WayOut, "he never came to the way out of town");
        var began = hour.Now;
        hour.Run(() => false, Hour);
        output.WriteLine(hour.Table());
        output.WriteLine($"the hour's log: cache/swordsman-hour-{left}.log");
        File.WriteAllLines(Path.Combine(Directory.CreateDirectory(Path.Combine(RepositoryFiles.Root, "cache")).FullName, $"swordsman-hour-{left}.log"), hour.Log.Select(l => string.Create(CultureInfo.InvariantCulture, $"{l.At:0.0} [{l.Category}] {l.Text}")));

        Assert.True(hour.Now - began > Hour - (2 * SwordsmanHour.Frame) && hour.Autopilot.StopName is null, $"the job ended after {hour.Now - began:0} s: {hour.Autopilot.StopName}");
        Assert.DoesNotContain(hour.Log, l => l.Text.StartsWith("watchdog:", StringComparison.Ordinal) || l.Text.Contains("Not explained yet", StringComparison.Ordinal));

        // while a kit is in his pack his health stays over the line at which he would leave the ground; with none, how low it goes is the timetable's doing, and he lives (SwordsmanHour.Wrong)
        Assert.True(left == 0 || hour.LeastHealthShare * 100 > hour.Ground.FightRetreatHealthPercent, $"his least health was {hour.LeastHealthShare:P0}");
        Assert.Empty(hour.Wrong);
        Assert.Equal((0, 0), (hour.Swallowed, hour.TooBusy)); // nothing the server swallows or refuses
        Assert.DoesNotContain(hour.SentWhileHeld.Keys, k => k is not (FakeSendKind.UseWithTarget or FakeSendKind.CancelAttack or FakeSendKind.RaiseAttribute or FakeSendKind.RaiseVital or FakeSendKind.RaiseSkill
            or FakeSendKind.QueryHealth or FakeSendKind.Identify)); // and nothing that costs him the swing under way
        Assert.True(hour.LongestIdle.Seconds <= NamedWait, $"he stood {hour.LongestIdle.Seconds:0.0} s until {hour.LongestIdle.At:0}");
        Assert.Equal(left, hour.Kits); // the one that was nearly used up is gone, and one more

        // a rest of the hunt begins under one of his two lines, one before a station under what the station asks; it goes on until both bars are over the line it ends at
        var lines = CharacterRole.Fighter.PullRest!;
        Assert.Contains(hour.Rests, r => !r.Cut);
        Assert.All(hour.Rests, r =>
        {
            var state = hour.States.Last(s => s.At <= r.At);
            var health = state.State == AutopilotState.Fight && r.At - state.At > 1 ? lines.HealthPercent : JourneyPlans.FightHealthPercent;
            Assert.True(r.From.Stamina < lines.StaminaPercent / 100.0 || r.From.Health < health / 100, $"the rest at {r.At:0} began at {r.From}");
            Assert.True(r.Cut || Math.Min(r.To.Stamina, r.To.Health) >= lines.UntilPercent / 100.0, $"the rest at {r.At:0} ended at {r.To}");
        });

        // each line on his armour and on his shield is cast again (he never swings without it, SwordsmanHour.Wrong), in the ground not before its margin, at home whenever his mana pays for it
        var own = hour.Casts.GroupBy(c => (c.Spell, c.On)).ToArray();
        Assert.Equal(4, own.Length);
        Assert.All(own, l =>
        {
            Assert.True(l.Count() >= 2, "a line of his own was cast once");
            Assert.All(l.Zip(l.Skip(1)), pair => Assert.True(pair.Second.State != AutopilotState.Upkeep || pair.Second.At - pair.First.At >= LineSeconds - Margin, $"a line cast at {pair.First.At:0} was cast again at {pair.Second.At:0}"));
        });

        // the pack at its top line brings him home, and he hunts again after the sale
        Assert.Contains(hour.Log, l => l.Text.Contains("station logistics ended Succeeded", StringComparison.Ordinal) && l.Text.Contains("trigger=cycle-full", StringComparison.Ordinal));
        var trip = hour.States.FindIndex(s => s.State == AutopilotState.Trip);
        Assert.Contains(hour.States.Skip(trip), s => s.State == AutopilotState.Fight);
        Assert.True(hour.SecondsIn(AutopilotState.Fight) > Hour * 2 / 3, $"he hunted for {hour.SecondsIn(AutopilotState.Fight):0} s of the hour");
    }
}
