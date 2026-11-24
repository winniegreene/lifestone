using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Tests;
using Lifestone.Data.World;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The map page's house tab over the real layout (<see cref="GameHouseTab"/>; docs/retail-ui.md section 23.15.1), through the shell the game builds (the seam <c>GamePanels.F1.cs</c>): it is built, empty
/// before the server has said anything, lists the stand-in's answer to the house query asked at the player's setup, and rebuilds its list as rows of the dats' template, each fitted to its text and in its line's colour.
/// A made-up villa (the real one comes from the server).
/// </summary>
public sealed class GameHouseTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private sealed class Rig(LoginRig login, GamePlayScreen screen) : IDisposable
    {
        public LoginRig Login { get; } = login;

        public GameHouseTab Tab => Assert.Single(screen.PanelControllers!.ControllersOf(GameMapPage.Page).OfType<GameHouseTab>());

        public UiPanel Panel => Assert.IsType<UiPanel>(screen.PanelHost!.ElementFor(GameMapPage.Page));

        public void Dispose() => Login.Dispose();

        public void OpenPage()
        {
            Assert.True(screen.PanelHost!.Toggle(GameMapPage.Page));
            Login.Frame();
        }

        public void OpenHouseTab()
        {
            OpenPage();
            Assert.True(Login.Click(Panel.GetChildRecursive(GameMapPage.HouseTabId)!));
            Login.Frame();
            Assert.True(Panel.GetChildRecursive(GameMapPage.HouseTabPageId)!.IsShown);
        }
    }

    private Rig Enter()
    {
        var login = new LoginRig(fixture, liveGame: true);
        login.Run(2.5);
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameMapPage.Page).OfType<GameHouseTab>().Any() == true, 5), "the house tab was not built");
        return new Rig(login, screen);
    }

    /// <summary>The shell in the world of the stand-in server (the contracts tab tests' entry, with the player's description): its <see cref="StandInWorld"/> answers the actions it knows, the HouseQuery among them.</summary>
    private Rig EnterWorld()
    {
        IInboundMessageHandler? handler = null;
        var login = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        login.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        login.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        login.Frame();
        login.Frame();
        var screen = Assert.IsType<GamePlayScreen>(login.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(login.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        var context = new InboundContext(0, MessageQueue.SmartBox, 0);
        sink.OnPlayerDescription(context, new GameEventHeader(ReducerHarness.PlayerGuid, 1, GameEventTypes.PlayerDescription), new PlayerDescriptionMsg()); // ACE sends it with the PlayerCreate (Player_Networking.SendSelf)
        sink.OnPlayerCreate(context, new PlayerCreateMsg(ReducerHarness.PlayerGuid));
        login.Frame();
        Assert.True(login.RunUntil(() => screen.PanelControllers?.ControllersOf(GameMapPage.Page).OfType<GameHouseTab>().Any() == true, 5), "the house tab was not built");
        return new Rig(login, screen);
    }

    private static OwnedHouse Villa(bool paid)
    {
        var where = new AcPosition(LandDefs.LandCoordToCellId(1300, 1400), new Vector3((1300 % 8 * 24) + 10, (1400 % 8 * 24) + 10, 0), Quaternion.Identity);
        ImmutableArray<HousePayment> rent = [new(1000, paid ? 1000 : 10, 273, "Pyreal", "Pyreals")];
        return new OwnedHouse(new HouseDataMsg(1_700_000_000, 1_700_000_000, (uint)HouseType.Villa, false, [new(1000, 1000, 273, "Pyreal", "Pyreals")], rent, where), 0);
    }

    [RequiresLocalDatsFact]
    public void Before_the_server_has_answered_the_tab_is_empty()
    {
        // The login screens' stand-in has no world, so nothing asks it (the setup's query is for a server).
        using var rig = Enter();
        Assert.Equal(HouseOwnership.Unknown, rig.Login.Session.State.HouseStatus);
        rig.OpenHouseTab();
        Assert.Empty(rig.Tab.Lines);
        Assert.Empty(rig.Tab.Rows);
    }

    [RequiresLocalDatsFact]
    public void At_the_players_setup_the_stand_in_answers_the_house_query_as_ace_does_and_the_tab_lists_it()
    {
        // The world entry's description makes the Action API ask (QueryHouseAtSetup); the tab is not opened first.
        using var rig = EnterWorld();
        Assert.True(rig.Login.RunUntil(() => rig.Login.Session.State.HouseStatus != HouseOwnership.Unknown, 5), "the stand-in did not answer the HouseQuery: " + string.Join(" | ", rig.Login.Log.Lines.Where(static l => l.Contains("House", StringComparison.Ordinal))));
        Assert.Equal(HouseOwnership.None, rig.Login.Session.State.HouseStatus); // ACE's HandleActionQueryHouse: no house instance, HouseStatus 0x0226
        Assert.Equal("You do not currently own a house.", rig.Tab.Lines[0].Text);
        Assert.Equal(rig.Tab.Lines.Count, rig.Tab.Rows.Count);
    }

    [RequiresLocalDatsTheory]
    [InlineData(false, HouseRules.RentNotPaidColor)]
    [InlineData(true, HouseRules.RentPaidColor)]
    public void The_list_is_one_fitted_row_of_the_template_per_line_in_the_lines_colour(bool paid, int warningColor)
    {
        using var rig = Enter();
        var state = rig.Login.Session.State;
        state.House = Villa(paid);
        state.HouseStatus = HouseOwnership.Owned;
        var tab = rig.Tab;
        tab.Now = static () => 1_700_000_060;
        tab.Zone = TimeZoneInfo.Utc;
        tab.Rebuild();
        rig.OpenHouseTab();

        var purchase = state.Self.Qualities is { } q ? (q.TryGetInt(HouseRules.PurchaseTimestampProperty, out var stamp) ? stamp : 0) : (int?)null;
        Assert.Equal(HouseRules.Lines(state.House, purchase, 1_700_000_060, TimeZoneInfo.Utc, retail: false), tab.Lines);
        Assert.Equal(tab.Lines.Count, tab.Rows.Count);

        // The template's colours (layout 0x21000025, element 0x100001E7): white, green, yellow.
        UiRgbaColor[] colours = [UiRgbaColor.FromColor32(0xFFFFFFFF), UiRgbaColor.FromColor32(0xFF00FF00), UiRgbaColor.FromColor32(0xFFFFFF00)];
        for (var i = 0; i < tab.Rows.Count; i++)
        {
            var row = Assert.IsType<UiTextElement>(tab.Rows[i]);
            Assert.Equal(tab.Lines[i].Text.Replace("\n", string.Empty, StringComparison.Ordinal), row.Text.Replace("\n", string.Empty, StringComparison.Ordinal));
            Assert.True(row.FitToText);
            Assert.Equal(colours[tab.Lines[i].Color], row.FontColor);
        }

        Assert.Single(tab.Lines, l => l.Color == warningColor);
    }

    [RequiresLocalDatsFact]
    public void The_server_saying_no_house_leaves_the_no_house_line_and_the_purchase_line()
    {
        using var rig = Enter();
        var state = rig.Login.Session.State;
        state.House = null;
        state.HouseStatus = HouseOwnership.None;
        rig.Tab.Rebuild();
        Assert.Equal("You do not currently own a house.", rig.Tab.Lines[0].Text);
        Assert.Equal(state.Self.Qualities is null ? 1 : 2, rig.Tab.Lines.Count);
        Assert.Equal(rig.Tab.Lines.Count, rig.Tab.Rows.Count);
    }
}
