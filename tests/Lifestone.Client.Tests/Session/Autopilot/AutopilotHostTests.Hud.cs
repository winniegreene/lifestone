using System.Text.Json;
using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The autopilot HUD's words over the scripted run (docs/session.md section 212): a trip out and back is told in a player's words, and nothing the HUD shows reads as jargon.</summary>
public sealed partial class AutopilotHostTests
{
    /// <summary>The panel, the inspector's lines and the status file go by the gender the server sent (ACE's Gender.cs: 1 a man, 2 a woman), whichever way the character plays. Not sent yet, it is "she".</summary>
    /// <param name="gender">The server's gender, or null while it has not said.</param>
    /// <param name="swordsman">The swordsman's role in place of the climber's.</param>
    /// <param name="who">The word the sentences use.</param>
    [Theory]
    [InlineData(1, false, "he")]
    [InlineData(1, true, "he")]
    [InlineData(2, true, "she")]
    [InlineData(null, false, "she")]
    public void Every_word_of_the_panel_goes_by_the_gender_the_server_sent(int? gender, bool swordsman, string who)
    {
        var rig = new Rig(output, Den, new AutopilotOptions { TripAfterKills = 2, Minutes = 30, Level = 80 });
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.World.Factory.Made.Any(s => s.Kind == StationKinds.Logistics) && rig.Fighting()));
        rig.View.State.Policy = swordsman ? Policies.Swordsman() : rig.View.State.Policy;
        if (gender is { } said)
        {
            rig.View.State.Self.Qualities.Ints[PlayerQualities.GenderProperty] = said;
        }

        var input = AutopilotHudFeed.Gather(rig.Host, rig.View) with { Attackers = 2 };
        var view = AutopilotHudModel.Format(input);
        var place = AutopilotPlain.Place(GroundCatalog.Get(Den).Name);
        Assert.Equal(gender ?? 0, input.Gender);
        Assert.Contains(view.Story, l => l.EndsWith($"Left {place}: {who} reached the town trip goal of 2 kills.", StringComparison.Ordinal));
        Assert.Equal($"2 creatures are attacking {(who == "he" ? "him" : "her")}.", view.NowLines[^1]);
        Assert.Contains(Enumerable.Range(0, rig.Host.Story.Count).Select(i => rig.Host.Story.Back(i).Text), l => l == $"Left {place}: she reached the town trip goal of 2 kills."); // as it is written

        using var status = JsonDocument.Parse(SteerPicture.Status(new SteerStatusInput(rig.View, rig.Host, DateTimeOffset.UnixEpoch, 1, "run-1", "test-build", true, 300, 0, null, null, Desk: new SteerDeskPicture(0, null, default, [], 0, []))));
        var dial = status.RootElement.GetProperty("dial");
        Assert.All([("decision", rig.Host.Status.LastDecision), ("next_trigger", rig.Host.Status.NextTrigger)], ((string Name, string Said) line) =>
            Assert.Equal(who == "he" ? HisWords.Of(line.Said) : line.Said, dial.GetProperty(line.Name).GetString()));
    }

    /// <summary>The set rule runs for one who never wore a robe too: only a role that starts in one is told that the set beats it.</summary>
    [Theory]
    [InlineData(false, "the robe")]
    [InlineData(true, "what she wore")]
    public void The_armour_rules_line_names_a_robe_only_for_a_role_that_starts_in_one(bool swordsman, string before)
    {
        var rig = new Rig(output, Den, new AutopilotOptions { Minutes = 30, Level = 80 });
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting()));
        rig.View.State.Policy = swordsman ? Policies.Swordsman() : rig.View.State.Policy;
        ArmourSetMemory.For(rig.View.State).Note(ArmourStoreEventKind.SetWorn, 5);
        Assert.True(rig.RunUntil(() => Enumerable.Range(0, rig.Host.Story.Count).Any(i => rig.Host.Story.Back(i).Text == $"Her cantrip armour serves her better than {before}: put on the full set of 5 pieces.")));
    }

    [Fact]
    public void The_story_tells_why_she_left_the_ground_and_that_she_came_back_in_plain_words()
    {
        var rig = new Rig(output, Den, new AutopilotOptions { TripAfterKills = 2, Minutes = 30, Level = 80 });
        var ground = AutopilotPlain.Place(GroundCatalog.Get(Den).Name);
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.World.Factory.Made.Any(s => s.Kind == StationKinds.Logistics) && rig.Fighting()));

        var story = Enumerable.Range(0, rig.Host.Story.Count).Select(i => rig.Host.Story.Back(i).Text).Reverse().ToList();
        output.WriteLine(string.Join(Environment.NewLine, story));
        var left = story.FindIndex(l => l.StartsWith($"Left {ground}: ", StringComparison.Ordinal));
        Assert.True(left >= 0, "the trip out names the ground and why");
        Assert.Equal($"Left {ground}: she reached the town trip goal of 2 kills.", story[left]); // the forced trip after the kills the options set
        Assert.Contains(story.Skip(left + 1), l => l == $"Back in {ground}.");

        var input = AutopilotHudFeed.Gather(rig.Host, rig.View);
        var view = AutopilotHudModel.Format(input);
        Assert.Equal("Autopilot: on", view.Title);
        Assert.True(input.PlainSince is { } since && since <= input.Now, $"the task's start {input.PlainSince} against the clock {input.Now}");
        Assert.True(view.Now.StartsWith(input.Plain.Doing, StringComparison.Ordinal), view.Now);
        Assert.Matches(@"^Right now  \d{2,}:\d{2}:\d{2}$", view.NowHeading);
        output.WriteLine(string.Join(Environment.NewLine, view.Now, view.Why, view.Next, view.Progress, view.Supplies));
        Assert.True(view.Next.Contains("Stops at level 80.", StringComparison.Ordinal), view.Next);
        // Progress: the run's own tallies, not a second count.
        var progress = Assert.NotNull(input.Progress);
        var tally = Assert.IsType<SteerRunTally>(rig.Host.RunTally);
        Assert.Equal((tally.Kills, tally.Deaths), (progress.Kills, progress.Deaths)); // the tally counts the server's kill notices, which this scripted world does not send
        Assert.Equal(rig.Host.Scenario!.SecondsUsed, progress.RunSeconds);
        Assert.Equal(input.Level > 0, view.Progress.StartsWith("Level ", StringComparison.Ordinal)); // a level line only once her level is read
        Assert.Contains("No kills yet, no deaths.", view.Progress, StringComparison.Ordinal);
        Assert.EndsWith("Goal: level 80.", view.Progress, StringComparison.Ordinal);

        // Up next and the supplies: the trip trigger's own judgment of the den's Prismatic Taper line, through the reading twin.
        var reader = Assert.IsType<LogisticsCounters>(rig.Host.StockReader(rig.View));
        var outlooks = Enumerable.Range(0, reader.LineCount).Select(reader.OutlookOf).ToArray();
        var taper = Array.FindIndex(outlooks, o => o.Line.Wcid == FociComponents.PrismaticTaperWcid);
        Assert.True(taper >= 0, "the den's stock has a Prismatic Taper line");
        var supplies = Assert.IsAssignableFrom<IReadOnlyList<string>>(input.Supplies);
        Assert.Equal(AutopilotPlain.StockHeld(outlooks[taper]), supplies[0]);
        Assert.InRange(supplies.Count, 1, 3);
        Assert.DoesNotContain(supplies, line => line.StartsWith("Pack ", StringComparison.Ordinal));
        Assert.True(supplies.Count(line => line.Contains("Scarab", StringComparison.Ordinal)) <= 1);
        Assert.Contains(AutopilotPlain.StopsIn(30 * 60 - progress.RunSeconds), input.Next);
        Assert.DoesNotContain(input.Next, line => line.Contains("so far", StringComparison.Ordinal));
        Assert.Equal(view.Supplies, string.Join("\n", supplies));

        // status.json's stock[] is the same judgment, line for line.
        using (var status = JsonDocument.Parse(SteerPicture.Status(new SteerStatusInput(rig.View, rig.Host, DateTimeOffset.UnixEpoch, 1, "run-1", "test-build", true, 300, 0, null, null, Desk: new SteerDeskPicture(0, null, default, [], 0, [])))))
        {
            var stock = status.RootElement.GetProperty("stock");
            Assert.Equal(outlooks.Length, stock.GetArrayLength());
            for (var i = 0; i < outlooks.Length; i++)
            {
                var e = stock[i];
                var o = outlooks[i];
                Assert.Equal(
                    (o.Line.Name, o.Held, o.Under, reader.StopUnderOf(i), o.Keep, SteerPicture.RuleWord(o.Rule), SteerPicture.CallWord(o.Call)),
                    (e.GetProperty("name").GetString(), e.GetProperty("held").GetInt32(), e.GetProperty("trip_under").GetInt32(), e.GetProperty("stop_under").GetInt32(), e.GetProperty("keep").GetInt32(), e.GetProperty("rule").GetString(), e.GetProperty("call").GetString()));
            }
        }
        foreach (var text in new[] { view.Title, view.Now, view.Why, view.Next, view.Progress, view.Supplies }.Concat(view.Story).Concat(story))
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        rig.Host.Stop("test");
        Assert.True(rig.RunUntil(() => rig.Host.Mode == AutopilotMode.Done));
        Assert.Equal("Stopped: someone asked it to stop.", rig.Host.Story.Back(0).Text);
        Assert.Equal("Stopped.", rig.Host.Scenario!.Plain.Doing);
        var done = AutopilotHudModel.Format(AutopilotHudFeed.Gather(rig.Host, rig.View));
        Assert.Equal("Someone asked it to stop.", done.Why);
        Assert.Empty(done.NextLines);
        Assert.Equal("Right now", done.NowHeading);
    }

    [Fact]
    public void Pausing_clears_the_old_fight_and_resuming_uses_the_remaining_run_budget()
    {
        var rig = new Rig(output, Den, new AutopilotOptions { Minutes = 30, TripAfterKills = 20 });
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting()));
        var running = AutopilotHudFeed.Gather(rig.Host, rig.View);
        Assert.Contains(running.Next, line => line.StartsWith("Town trip after 20 kills", StringComparison.Ordinal));

        rig.Host.StopHere(rig.View);
        rig.Frame();
        var paused = AutopilotHudFeed.Gather(rig.Host, rig.View);
        Assert.Null(paused.PlainSince);
        Assert.Empty(paused.Next);
        Assert.Null(paused.Supplies);
        Assert.True(rig.Host.HandBack(rig.View));
        Assert.True(rig.RunUntil(() => rig.Fighting()));
        var resumed = AutopilotHudFeed.Gather(rig.Host, rig.View);
        var elapsed = Assert.NotNull(resumed.Progress).RunSeconds;
        Assert.True(elapsed > Assert.NotNull(running.Progress).RunSeconds);
        Assert.Contains(AutopilotPlain.StopsIn(30 * 60 - elapsed), resumed.Next);
    }

    [Fact]
    public void A_run_on_an_ordered_hunts_ground_says_on_the_hud_that_she_was_ordered_there_and_until_when()
    {
        var options = new AutopilotOptions { Minutes = 30, Level = 80 };
        var lease = new HuntLease("h1", Den, new HuntUntil(HuntUntilKind.Kills, 200), new DateTimeOffset(2026, 11, 22, 18, 0, 0, TimeSpan.Zero));
        options.Leases.Arm(lease); // the take's arm: the run is built on its ground
        var rig = new Rig(output, Den, options);
        var ground = AutopilotPlain.Place(GroundCatalog.Get(Den).Name);
        rig.Host.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting()));

        var plain = rig.Host.Scenario!.Plain;
        Assert.Equal(new PlainNow($"Hunting in {ground}.", "Ordered to hunt here until 200 kills.", $"Started hunting in {ground}."), plain);
        var story = Enumerable.Range(0, rig.Host.Story.Count).Select(i => rig.Host.Story.Back(i).Text).Reverse().ToList();
        output.WriteLine(string.Join(Environment.NewLine, story));
        foreach (var text in new[] { plain.Doing, plain.Why }.Concat(story))
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        rig.Host.Stop("test");
        Assert.True(rig.RunUntil(() => rig.Host.Mode == AutopilotMode.Done));
        Assert.Equal("Stopped: someone asked it to stop.", rig.Host.Story.Back(0).Text); // a person's stop says its own reason, lease or none
    }
}
