using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Session.State;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The shell in the world of the stand-in server for the support pages' tests (the house tab tests' entry): the pages built by the seam <c>GamePanels.S21.cs</c>, the stand-in's
/// world (its sends and answers), and the reducer for feeding the server's events.
/// </summary>
internal sealed class SupportPagesRig : IDisposable
{
    private SupportPagesRig(LoginRig login, GamePlayScreen screen, IAcSessionSink sink)
    {
        Login = login;
        Screen = screen;
        Sink = sink;
    }

    public LoginRig Login { get; }

    public GamePlayScreen Screen { get; }

    public IAcSessionSink Sink { get; }

    public StandInWorld World => ((GameStateReducer)Sink).LocalResponder!.World!;

    /// <summary>The game actions the stand-in received, in order (type and fields).</summary>
    public List<(uint Type, uint First, uint Second, uint Third)> Sends => ((GameStateReducer)Sink).LocalResponder!.ActionSends;

    public GamePanelHost Host => Screen.PanelHost!;

    public T Controller<T>(uint page)
        where T : IGamePanel => Assert.Single(Screen.PanelControllers!.ControllersOf(page).OfType<T>());

    public InboundContext Context => new(0, MessageQueue.Ui, Login.Time.GetTimestamp());

    /// <summary>Enters the world of the stand-in (answers after <paramref name="answerSeconds"/>) with the given glitches restored.</summary>
    public static SupportPagesRig Enter(DatSetFixture fixture, Lifestone.Client.RetailUi.Core.UiRetailGlitches glitches = Lifestone.Client.RetailUi.Core.UiRetailGlitches.None, double answerSeconds = 0.1)
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        login.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(answerSeconds));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(new InboundContext(0, MessageQueue.SmartBox, 0), new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        login.Frame();
        Assert.True(
            login.RunUntil(() => screen.PanelControllers?.ControllersOf(SupportPageRules.AssistancePage).OfType<GameUrgentAssistancePage>().Any() == true, 5),
            "the support pages were not built");
        return new SupportPagesRig(login, screen, sink);
    }

    /// <summary>Opens <paramref name="page"/> through the host (its toggle action, as a bound key does) and runs a frame.</summary>
    public void Open(uint page)
    {
        Assert.True(Host.Toggle(page), $"page {page} did not toggle");
        Login.Frame();
        Assert.True(Host.ElementFor(page)!.IsShown, $"page {page} is not shown");
    }

    /// <summary>Clicks the element <paramref name="id"/> of page <paramref name="page"/> and runs a frame.</summary>
    public void Click(uint page, uint id)
    {
        var element = Host.ElementFor(page)!.GetChildRecursive(id) ?? throw new Xunit.Sdk.XunitException($"element 0x{id:X8} is not in page {page}");
        Assert.True(Login.Click(element), $"element 0x{id:X8} did not take the click");
        Login.Frame();
    }

    /// <summary>Types <paramref name="text"/> into the element <paramref name="id"/> of page <paramref name="page"/> the way the keyboard does.</summary>
    public void Type(uint page, uint id, string text)
    {
        var box = Host.ElementFor(page)!.GetChildRecursive(id)!;
        Login.Manager.SetFocusElement(box);
        foreach (var c in text)
        {
            Login.Manager.Input.Character(c);
        }

        Login.Frame();
    }

    /// <summary>A server event for the player (the stand-in's header).</summary>
    public GameEventHeader Header(uint type) => new(ReducerHarness.PlayerGuid, 9, type);

    public void Dispose() => Login.Dispose();
}
