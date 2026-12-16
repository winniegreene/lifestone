using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Ui;
using Lifestone.Net.Diagnostics;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Dialogs;

/// <summary>
/// The server's pop-up (GameEvent 0x0004) as retail's message box (<see cref="ServerPopup"/>; <c>ClientCommunicationSystem::Handle_Communication__PopUpString</c>, 11.6096 0x00580B90): a type 3
/// message with the server's text shown exactly, in the immediate queue and not modal, several at once, OK closes it, and the session's chat log keeps the line. The dialog layout is the synthetic one
/// of <see cref="DialogFactoryTests"/> (OK at 350,310); the session is ACE's reducer and the real Action API over a fake network.
/// </summary>
public sealed class ServerPopupTests
{
    private static void Popup(WorldActionRig r, string text) =>
        r.H.R.Reducer.OnPopup(r.H.R.Context, new GameEventHeader(ReducerHarness.PlayerGuid, 9, GameEventTypes.PopupString), new PopupEvent(text));

    [Fact]
    public void A_popup_is_a_message_box_with_the_servers_text_in_the_immediate_queue_and_not_modal()
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        using var popups = new ServerPopup(scene.Manager, new View(r.H));

        Popup(r, "Welcome!\nRead this [now]");

        var dialog = Assert.IsType<UiMessageDialog>(Assert.Single(scene.Manager.Dialogs.OpenDialogs));
        Assert.Equal("Welcome!\nRead this [now]", Assert.IsType<UiTextElement>(dialog.GetChildRecursive(UiDialog.TextElement)).Text); // the bracket survives: an escaped literal
        Assert.False(dialog.BlocksClicks); // no property 0xAC
        Assert.True(scene.Manager.Dialogs.IsDialogOpen(DialogFactory.ImmediateQueue));
        Assert.Equal(1, popups.Shown);
        Assert.Contains(scene.Log.Lines, static l => l.Contains("a server pop-up as retail's message box", StringComparison.Ordinal));
        Assert.DoesNotContain(scene.Log.Lines, static l => l.Contains("Read this", StringComparison.Ordinal)); // the log has the length, never the text
    }

    // The four pop-ups of a fresh character's intro and tutorial (ACE's first-login welcome and the Academy's three quest pop-ups; the sprint log's texts, one row each).
    [Theory]
    [InlineData("Welcome to Asheron's Call! To begin your training, speak to the Society Greeter.")]
    [InlineData("If you wish to skip this tutorial, go talk to Jonathan in the next room.")]
    [InlineData("Make sure you talk to Alcott to continue your journey.")]
    [InlineData("Don't forget to talk to your fellow adventurers. Simply type /cg before your message in chat.")]
    public void A_popup_closes_itself_at_ten_seconds_as_OK_does_and_a_message_of_another_kind_keeps_waiting(string text)
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        using var popups = new ServerPopup(scene.Manager, new View(r.H));
        var other = scene.Manager.Dialogs.MakeDialog(UiDialogData.Of(UiDialogType.Message, UiStringRef.FromLiteral("Not a server pop-up"))); // the same box kind with no duration
        scene.Frame(1);

        Popup(r, text);
        Assert.Single(popups.OpenContexts);
        scene.Frame(9.9); // 9.9 s after it opened
        Assert.Single(popups.OpenContexts);
        Assert.Equal(2, scene.Manager.Dialogs.OpenDialogs.Count());

        scene.Frame(0.101); // 10.001 s (single-precision clock)
        Assert.Empty(popups.OpenContexts);
        var left = Assert.IsType<UiMessageDialog>(Assert.Single(scene.Manager.Dialogs.OpenDialogs));
        Assert.Equal(other, left.Context);
        scene.Frame(60);
        Assert.Single(scene.Manager.Dialogs.OpenDialogs);
    }

    [Fact]
    public void Two_popups_show_at_once_and_OK_closes_each()
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        using var popups = new ServerPopup(scene.Manager, new View(r.H));

        Popup(r, "One");
        Popup(r, "Two");
        Assert.Equal(2, scene.Manager.Dialogs.OpenDialogs.Count());
        Assert.Equal(2, popups.OpenContexts.Count);

        scene.Click(350, 310);
        Assert.Single(scene.Manager.Dialogs.OpenDialogs);
        scene.Click(350, 310);
        Assert.Empty(scene.Manager.Dialogs.OpenDialogs);
        Assert.Empty(popups.OpenContexts);
        Assert.Equal(2, popups.Shown);
    }

    [Fact]
    public void Popups_of_the_current_entry_already_in_the_chat_log_show_when_the_shell_is_built_and_stay_in_the_log()
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        Popup(r, "Arrived before the shell");

        using var popups = new ServerPopup(scene.Manager, new View(r.H));

        Assert.Single(scene.Manager.Dialogs.OpenDialogs);
        Assert.Equal(1, popups.Shown);
        Assert.Contains(Enumerable.Range(0, r.H.State.Chat.Count).Select(i => r.H.State.Chat[i]), static l => l.Kind == ChatKind.Popup && l.Text == "Arrived before the shell"); // the trackers' input
    }

    [Fact]
    public void A_closed_popup_is_not_shown_again_by_a_second_shell_of_the_same_entry()
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        var view = new View(r.H);
        Popup(r, "Once");
        using (var first = new ServerPopup(scene.Manager, view))
        {
            Assert.Single(scene.Manager.Dialogs.OpenDialogs);
            scene.Click(350, 310);
        }

        using var second = new ServerPopup(scene.Manager, view);

        Assert.Empty(scene.Manager.Dialogs.OpenDialogs);
        Assert.Equal(0, second.Shown);
    }

    [Fact]
    public void After_dispose_a_popup_opens_nothing()
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        var popups = new ServerPopup(scene.Manager, new View(r.H));
        popups.Dispose();

        Popup(r, "Late");

        Assert.Empty(scene.Manager.Dialogs.OpenDialogs);
        Assert.Equal(0, popups.Shown);
    }

    [Fact]
    public void DismissAll_closes_every_open_popup()
    {
        var r = new WorldActionRig();
        var scene = DialogFactoryTests.Scene();
        using var popups = new ServerPopup(scene.Manager, new View(r.H));
        Popup(r, "One");
        Popup(r, "Two");

        Assert.Equal(2, popups.DismissAll("the test read them"));

        Assert.Empty(scene.Manager.Dialogs.OpenDialogs);
        Assert.Empty(popups.OpenContexts);
        Assert.Equal(2, scene.Log.Lines.Count(l => l.Contains("closed: the test read them", StringComparison.Ordinal)));
    }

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
}
