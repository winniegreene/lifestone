using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Tests.Session;
using Lifestone.Net.Diagnostics;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The menu's read-only quest timers are bound to the character in the world, so a re-created character under the same name does not show the old one's finished errands.</summary>
public sealed class MenuTimersBindTests
{
    private sealed class View(ActionHarness h) : IGameSessionView
    {
        public GameState State => h.State;

        public IEventBus Events => h.R.Bus;

        public IActionApi Actions => h.Api;

        public PlayerTools Tools => null!;

        public SessionClock Clock => h.R.Clock;

        public ActionLog ActionLog => h.ActionLog;

        public LinkStats Link => default;
    }

    [Fact]
    public void Records_under_another_guid_are_left_out_of_the_menu_and_the_same_guid_changes_nothing()
    {
        var harness = new ActionHarness();
        harness.InWorld();
        var view = new View(harness);
        var guid = view.State.Self.Guid;
        Assert.NotEqual(0u, guid);

        var timers = new QuestTimers("Winnie");
        Assert.Null(timers.BindTo(guid + 1)); // the old character's guid
        timers.Complete(LadderErrandTests.Errand(), new DateTimeOffset(2026, 11, 9, 14, 0, 0, TimeSpan.Zero), QuestTimers.HowReply);

        Assert.Null(AutopilotHostLogic.BindMenuTimers(timers, null)); // no session yet: nothing known, nothing changed
        Assert.Single(timers.Entries);

        var bind = AutopilotHostLogic.BindMenuTimers(timers, view);
        Assert.NotNull(bind);
        Assert.True(bind.Dropped);
        Assert.Equal(guid + 1, bind.FileGuid);
        Assert.Empty(timers.Entries);
        Assert.Equal(guid, timers.CharacterGuid);

        Assert.Null(AutopilotHostLogic.BindMenuTimers(timers, view)); // a second call for the same guid does nothing
    }
}
