using Lifestone.Client.RetailUi.LifestonePanels;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The autopilot HUD's words over the scripted run (docs/session.md section 212): a trip out and back is told in a player's words, and nothing the HUD shows reads as jargon.</summary>
public sealed partial class AutopilotHostTests
{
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
        Assert.Equal($"Left {ground}: her regular trip to sell loot.", story[left]); // the forced trip after the kills the options set
        Assert.Contains(story.Skip(left + 1), l => l == $"Back in {ground}.");

        var input = AutopilotHudFeed.Gather(rig.Host, rig.View);
        var view = AutopilotHudModel.Format(input);
        Assert.Equal("Autopilot: on", view.Title);
        Assert.True(input.PlainSince is { } since && since <= input.Now, $"the task's start {input.PlainSince} against the clock {input.Now}");
        Assert.True(view.Now.StartsWith(input.Plain.Doing, StringComparison.Ordinal), view.Now);
        Assert.Matches(@"^Right now  \d{2,}:\d{2}:\d{2}$", view.NowHeading);
        output.WriteLine(string.Join(Environment.NewLine, view.Now, view.Why, view.Next, view.Goal, view.Character));
        Assert.True(view.Next.Contains("Stops at level 80.", StringComparison.Ordinal), view.Next);
        Assert.True(view.Goal.StartsWith("Reach level 80", StringComparison.Ordinal), view.Goal);
        var tapers = Assert.IsType<SupplyCount>(input.Tapers); // the den's stock has a Prismatic Taper line: its count is in her character and its line leads "up next"
        Assert.Equal("Prismatic Tapers", tapers.Name);
        Assert.EndsWith($"\n{tapers.Held:N0} Prismatic Tapers.", view.Character, StringComparison.Ordinal);
        var taperLine = GroundCatalog.Get(Den).Supplies.Stock.First(l => l.Wcid == FociComponents.PrismaticTaperWcid);
        Assert.StartsWith($"Back to town when Prismatic Tapers drop under {taperLine.TripUnder:N0} ({tapers.Held:N0} left).", view.Next, StringComparison.Ordinal);
        foreach (var text in new[] { view.Title, view.Now, view.Why, view.Next, view.Goal, view.Character }.Concat(view.Story).Concat(story))
        {
            Assert.True(AutopilotPlain.Jargon(text) is null, $"jargon '{AutopilotPlain.Jargon(text)}' in: {text}");
        }

        rig.Host.Stop("test");
        Assert.True(rig.RunUntil(() => rig.Host.Mode == AutopilotMode.Done));
        Assert.Equal("Stopped: someone asked it to stop.", rig.Host.Story.Back(0).Text);
        Assert.Equal("Stopped.", rig.Host.Scenario!.Plain.Doing);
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
