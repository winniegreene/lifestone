using System.Collections.Immutable;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Session.State;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Quests;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The quest page's Contracts tab (<see cref="GameContractsTab"/>, <c>gmContractsUI</c>; quest page e1, docs/retail-ui.md section 23.14.1) over the real layout of panel 25 and the shell's staged
/// wiring, with the stand-in world answering the abandon as ACE does: nothing built while hidden, the rows from the ContractTable, both sorts and their reverse, the 0.5 s refresh and its countdown, the
/// details of the selection (the contact rule, the places, "Indoors", the timer), a tracker change while shown and while hidden, Abandon's send and its refusals, and the two glitch fixes against
/// their retail flags.
/// </summary>
public sealed class GameContractsTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint QuestPanel = GameContractsTab.QuestPanelId;
    private const uint Player = ReducerHarness.PlayerGuid;

    private static readonly InboundContext Context = new(0, MessageQueue.SmartBox, 0);

    private static ContractTableData? _table;

    private ContractTableData Table => _table ??= ContractTableData.Load(fixture.Dats);

    private sealed class Game(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler) : IDisposable
    {
        private uint _event = 900;

        public LoginRig Rig => rig;

        public GameContractsTab Tab => Assert.Single(screen.PanelControllers!.ControllersOf(QuestPanel).OfType<GameContractsTab>());

        public GamePanelHost Host => screen.PanelHost!;

        public UiElement Page => Host.ElementFor(QuestPanel)!.GetChildRecursive(GameContractsTab.PageId)!;

        public StandInWorld World => ((GameStateReducer)handler).LocalResponder!.World!;

        public IInboundMessageHandler Handler => handler;

        public void Open()
        {
            Assert.True(Host.Toggle(QuestPanel));
            rig.Frame();
            Assert.Equal(QuestPanel, Host.CurrentPanel);
        }

        public void Close()
        {
            Assert.True(Host.Toggle(QuestPanel));
            rig.Frame();
            Assert.NotEqual(QuestPanel, Host.CurrentPanel);
        }

        public void Hold(params StandInContract[] contracts)
        {
            ImmutableArray<StandInContract> held = [.. contracts];
            World.HoldContracts(held);
            handler.OnContractTrackerTable(Context, new GameEventHeader(Player, ++_event, GameEventTypes.SendClientContractTrackerTable), StandInWorld.ContractTable(held));
            rig.Frame();
        }

        public void Update(StandInContract c, bool delete = false)
        {
            handler.OnContractTracker(Context, new GameEventHeader(Player, ++_event, GameEventTypes.SendClientContractTracker), new ContractTrackerEvent(new ContractTrackerDesc(0, c.ContractId, c.Stage, c.TimeWhenDone, c.TimeWhenRepeats), delete ? 1u : 0u, 0));
            rig.Frame();
        }

        public void Click(uint elementId)
        {
            Assert.True(rig.Click(Page.GetChildRecursive(elementId)!), $"the click on 0x{elementId:X8} was not taken");
            rig.Frame();
        }

        public void Dispose() => rig.Dispose();
    }

    private Game Enter(UiRetailGlitches glitches = UiRetailGlitches.None, ContractTableData? table = null)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, glitches: glitches);
        rig.Session.UseContractTable(table ?? Table);
        rig.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(Context, new PlayerCreateMsg(Player));
        rig.Frame();
        return new Game(rig, screen, sink);
    }

    private static StandInContract C(uint id, uint stage, double done = 0, double repeats = 0) => new(id, stage, done, repeats);

    // ------------------------------------------------------------------ building and showing

    [RequiresLocalDatsFact]
    public void The_tab_is_built_in_a_staged_unit_and_lists_nothing_until_it_shows()
    {
        using var g = Enter();
        g.Hold(C(183, 2), C(50, 3, repeats: 72_000), C(297, 11), C(187, 1));

        Assert.Equal(PanelPageKind.Built, g.Host.KindOf(QuestPanel));
        Assert.Equal(QuestPanel, g.Tab.PanelId);
        Assert.Equal(0, g.Tab.Rebuilds); // hidden: nothing built
        Assert.Empty(g.Tab.Rows);

        g.Open();
        Assert.True(g.Tab.IsTabShown); // Contracts is the panel's default tab (property 0x32 of its tab list)
        Assert.Equal(1, g.Tab.Rebuilds);
        Assert.Equal(4, g.Tab.List!.Items.Count);
    }

    [RequiresLocalDatsFact]
    public void The_rows_name_the_table_s_contracts_with_their_status_in_name_order()
    {
        using var g = Enter();
        g.Hold(C(183, 2), C(50, 3, repeats: 72_000), C(297, 11), C(187, 1));
        g.Open();

        var expected = new uint[] { 183, 50, 297, 187 }.OrderBy(id => Table.Find(id)!.Name.ToLowerInvariant(), StringComparer.Ordinal).ToArray();
        var rows = g.Tab.Rows.ToList();
        Assert.Equal(expected, rows.Select(static r => r.ContractId));
        Assert.All(rows, r => Assert.Equal(Table.Find(r.ContractId)!.Name, r.Name));
        Assert.Equal("In Progress", rows.Single(static r => r.ContractId == 183).Status);
        Assert.Equal("Available", rows.Single(static r => r.ContractId == 187).Status);
        Assert.StartsWith("Done (19h 59m", rows.Single(static r => r.ContractId == 50).Status, StringComparison.Ordinal);
        Assert.Equal(ContractLines.FormatProgress(Table.Find(297)!.DescriptionProgress, 7), rows.Single(static r => r.ContractId == 297).Status);
    }

    [RequiresLocalDatsFact]
    public void The_headers_sort_by_name_and_by_status_and_a_second_click_reverses()
    {
        using var g = Enter();
        g.Hold(C(183, 2), C(184, 1), C(185, 3, repeats: 600), C(186, 3, repeats: 60));
        g.Open();
        string[] Statuses() => [.. g.Tab.Rows.Select(static r => r.Status)];

        g.Click(GameContractsTab.NameHeaderId); // already by name: the click reverses
        Assert.Equal(GameContractsTab.SortCriteria.Name, g.Tab.Criteria);
        Assert.True(g.Tab.Reversed);
        var reversed = g.Tab.Rows.Select(static r => r.Name).ToList();
        Assert.Equal(reversed.OrderByDescending(static n => n.ToLowerInvariant(), StringComparer.Ordinal), reversed);

        g.Click(GameContractsTab.StatusHeaderId); // another criteria: forward
        Assert.Equal(GameContractsTab.SortCriteria.Status, g.Tab.Criteria);
        Assert.False(g.Tab.Reversed);
        Assert.Equal(new uint[] { 184, 186, 185, 183 }, g.Tab.Rows.Select(static r => r.ContractId)); // "Available", then the two done rows by the time left (60 s before 600 s), then "In Progress"
        Assert.Equal("Available", Statuses()[0]);

        g.Click(GameContractsTab.StatusHeaderId);
        Assert.True(g.Tab.Reversed);
        Assert.Equal(new uint[] { 183, 185, 186, 184 }, g.Tab.Rows.Select(static r => r.ContractId));
    }

    // ------------------------------------------------------------------ the refresh and the countdowns

    [RequiresLocalDatsFact]
    public void The_shown_tab_refreshes_every_half_second_and_rewrites_a_countdown_only_on_a_new_second()
    {
        using var g = Enter();
        g.Hold(C(50, 3, repeats: 72_000), C(183, 2));
        g.Open();
        g.Tab.Select(50);
        var first = g.Tab.Rows.Single(static r => r.ContractId == 50).Status;
        var refreshes = g.Tab.Refreshes;

        g.Rig.Run(2.1);
        Assert.Equal(4, g.Tab.Refreshes - refreshes); // ListenToGlobalMessage: at most every 0.5 s
        var now = g.Rig.Session.State.Contracts[50];
        Assert.Equal(ContractLines.Status(now, Table.Find(50), g.Rig.Session.Clock.Now), g.Tab.Rows.Single(static r => r.ContractId == 50).Status);
        Assert.NotEqual(first, g.Tab.Rows.Single(static r => r.ContractId == 50).Status);
        Assert.Equal(g.Tab.Rows.Single(static r => r.ContractId == 50).Status, g.Tab.DetailTexts.Status);

        var writes = g.Tab.TextWrites;
        g.Rig.Run(0.45); // inside one whole second at most one new second shows
        Assert.InRange(g.Tab.TextWrites - writes, 0, 2); // the row's status and the details' status, once each
    }

    [RequiresLocalDatsFact]
    public void An_idle_refresh_allocates_nothing()
    {
        using var g = Enter();
        g.Hold(C(183, 2), C(187, 1), C(297, 11));
        g.Open();
        g.Tab.Select(183);
        var tab = g.Tab;
        var t = 1_000.0;
        for (var warm = 0; warm < 8; warm++)
        {
            tab.Step(t += 0.6);
        }

        var refreshes = tab.Refreshes;
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 200; i++)
        {
            tab.Step(t += 0.3);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(tab.Refreshes - refreshes >= 100, "the steps did not refresh");
        Assert.True(allocated <= 0, $"{allocated} bytes allocated by 200 steps of a tab with no countdown");
    }

    [RequiresLocalDatsFact]
    public void A_timer_counts_down_in_the_details_then_reads_finished()
    {
        var table = ContractTableData.FromContracts([ContractLinesTests.Contract(7, name: "Timed", timer: "Timer_0511")]);
        using var g = Enter(table: table);
        g.Hold(C(7, 2, done: 3));
        g.Open();
        g.Tab.Select(7);
        Assert.Matches("^[23]s$", g.Tab.DetailTexts.Timed);

        g.Rig.Run(3.5);
        Assert.Equal(ContractLines.TimerFinished, g.Tab.DetailTexts.Timed);
    }

    // ------------------------------------------------------------------ the details

    [RequiresLocalDatsFact]
    public void The_details_show_the_selected_contract_with_its_contact_by_the_stage_and_its_places()
    {
        using var g = Enter();
        g.Hold(C(50, 1), C(183, 2));
        g.Open();

        g.Tab.Select(50); // a tablet: no giver, so the hand-in at every stage
        var tablet = Table.Find(50)!;
        var d = g.Tab.DetailTexts;
        Assert.Equal(tablet.NameNpcEnd, d.Contact);
        Assert.Equal(ContractLines.LocationText(tablet.LocationNpcEnd), d.ContactLocation);
        Assert.Equal(ContractLines.LocationText(tablet.LocationQuestArea), d.QuestLocation);
        Assert.Equal(tablet.Description, d.Notes);
        Assert.Equal("Available", d.Status);
        Assert.Equal(ContractLines.NotTimed, d.Timed);

        g.Tab.Select(183); // in progress: the hand-in
        Assert.Equal(Table.Find(183)!.NameNpcEnd, g.Tab.DetailTexts.Contact);
        g.Update(C(183, 3)); // done: the giver again
        Assert.Equal(183u, g.Tab.SelectedContract);
        Assert.Equal(Table.Find(183)!.NameNpcStart, g.Tab.DetailTexts.Contact);
        Assert.Equal("Done", g.Tab.DetailTexts.Status);
    }

    [RequiresLocalDatsFact]
    public void An_indoor_place_reads_indoors_and_cell_zero_clears_unless_retail_s_stale_text_is_restored()
    {
        var table = ContractTableData.FromContracts(
        [
            ContractLinesTests.Contract(1, name: "A outdoors", endCell: 0xA9B4001A, areaCell: 0xA9B4001A),
            ContractLinesTests.Contract(2, name: "B indoors and nowhere", endCell: 0x01D90123, areaCell: 0),
        ]);
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(retail ? UiRetailGlitches.ContractsStaleDetails : UiRetailGlitches.None, table);
            g.Hold(C(1, 2), C(2, 2));
            g.Open();
            g.Tab.Select(1);
            Assert.Equal("42.2N, 33.6E", g.Tab.DetailTexts.QuestLocation);

            g.Tab.Select(2);
            Assert.Equal(ContractLines.Indoors, g.Tab.DetailTexts.ContactLocation);
            Assert.Equal(retail ? "42.2N, 33.6E" : string.Empty, g.Tab.DetailTexts.QuestLocation); // cell 0: retail keeps the earlier contract's place
        }
    }

    [RequiresLocalDatsFact]
    public void A_tracker_change_while_shown_rebuilds_at_once_and_one_while_hidden_waits_for_the_show()
    {
        using var g = Enter();
        g.Hold(C(183, 1));
        g.Open();
        var rebuilds = g.Tab.Rebuilds;

        g.Update(C(183, 2));
        Assert.Equal(rebuilds + 1, g.Tab.Rebuilds);
        Assert.Equal("In Progress", Assert.Single(g.Tab.Rows).Status);

        g.Close();
        g.Update(C(184, 1));
        g.Update(C(183, 3));
        Assert.Equal(rebuilds + 1, g.Tab.Rebuilds); // hidden: nothing built

        g.Open();
        Assert.Equal(rebuilds + 2, g.Tab.Rebuilds);
        Assert.Equal(2, g.Tab.Rows.Count());
        Assert.Equal("Done", g.Tab.Rows.Single(static r => r.ContractId == 183).Status);
    }

    [RequiresLocalDatsFact]
    public void Another_tab_hides_the_contracts_and_coming_back_rebuilds()
    {
        using var g = Enter();
        g.Hold(C(183, 1));
        g.Open();
        var panel = Assert.IsAssignableFrom<UiPanel>(g.Host.ElementFor(QuestPanel));
        var rebuilds = g.Tab.Rebuilds;
        var journalTab = panel.Pairs.First(p => p.Page != GameContractsTab.PageId).Tab;

        Assert.True(panel.OpenTab(journalTab));
        g.Rig.Frame();
        Assert.False(g.Tab.IsTabShown);
        g.Update(C(183, 2));
        Assert.Equal(rebuilds, g.Tab.Rebuilds);

        Assert.True(panel.OpenTab(GameContractsTab.TabId));
        g.Rig.Frame();
        Assert.True(g.Tab.IsTabShown);
        Assert.Equal(rebuilds + 1, g.Tab.Rebuilds);
        Assert.Equal("In Progress", Assert.Single(g.Tab.Rows).Status);
    }

    // ------------------------------------------------------------------ Abandon

    [RequiresLocalDatsFact]
    public void Abandon_sends_the_selected_contract_and_its_row_leaves_when_the_server_deletes_it()
    {
        using var g = Enter();
        g.Hold(C(183, 2), C(184, 2));
        g.Open();
        g.Tab.Select(184);

        g.Click(GameContractsTab.AbandonId);
        var handle = Assert.IsType<ActionHandle>(g.Tab.LastAbandon);
        Assert.Equal(ActionKind.AbandonContract, handle.Kind);
        Assert.Equal(ActionSource.Ui, handle.Source);
        g.Rig.Run(0.5);

        Assert.Equal([184u], g.World.Abandons); // GameAction 0x0316 with the selected row's id
        Assert.Equal(ActionOutcomeKind.Confirmed, handle.Outcome!.Value.Kind);
        Assert.Equal([183u], g.Tab.Rows.Select(static r => r.ContractId));
        Assert.Equal(0u, g.Tab.SelectedContract); // the abandoned contract's row is gone, and the selection with it
        Assert.Equal((string.Empty, string.Empty, string.Empty), (g.Tab.DetailTexts.Status, g.Tab.DetailTexts.Contact, g.Tab.DetailTexts.Notes));
    }

    [RequiresLocalDatsFact]
    public void Abandon_sends_nothing_with_no_selection_and_is_refused_outside_the_world()
    {
        using var g = Enter();
        g.Hold(C(183, 2));
        g.Open();

        g.Click(GameContractsTab.AbandonId);
        Assert.Null(g.Tab.LastAbandon);
        Assert.Empty(g.World.Abandons);

        g.Tab.Select(183);
        ((IAcSessionSink)g.Handler).OnSessionEvent(SessionEvent.PhaseChanged(g.Rig.Time.GetTimestamp(), SessionPhase.InWorld, SessionPhase.CharacterSelect));
        var refused = g.Tab.Abandon();
        g.Rig.Frame();
        Assert.Equal(ActionOutcomeKind.Refused, refused!.Outcome!.Value.Kind);
        Assert.Empty(g.World.Abandons);
    }

    // ------------------------------------------------------------------ the selection across a rebuild

    [RequiresLocalDatsFact]
    public void A_re_sort_keeps_the_selected_contract_unless_retail_s_row_selection_is_restored()
    {
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(retail ? UiRetailGlitches.ContractsRowSelection : UiRetailGlitches.None);
            g.Hold(C(183, 2), C(184, 1), C(187, 3));
            g.Open();
            var first = g.Tab.Rows.First().ContractId;
            g.Tab.Select(first);

            g.Click(GameContractsTab.NameHeaderId); // reversed: the first row is now the last
            var now = g.Tab.Rows.ToList();
            Assert.NotEqual(first, now[0].ContractId);
            Assert.Equal(retail ? now[0].ContractId : first, g.Tab.SelectedContract); // retail keeps the index 0, Lifestone the contract
            Assert.Equal(Table.Find(g.Tab.SelectedContract)!.Description, g.Tab.DetailTexts.Notes);
        }
    }

    [RequiresLocalDatsFact]
    public void After_the_last_contract_leaves_the_details_clear_unless_retail_s_stale_details_are_restored()
    {
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(retail ? UiRetailGlitches.ContractsStaleDetails : UiRetailGlitches.None);
            g.Hold(C(183, 2));
            g.Open();
            g.Tab.Select(183);
            var notes = Table.Find(183)!.Description;
            Assert.Equal(notes, g.Tab.DetailTexts.Notes);

            g.Update(C(183, 2), delete: true);
            Assert.Empty(g.Tab.Rows);
            Assert.Equal(retail ? notes : string.Empty, g.Tab.DetailTexts.Notes);
            Assert.Equal(retail ? "In Progress" : string.Empty, g.Tab.DetailTexts.Status);
        }
    }

    [RequiresLocalDatsFact]
    public void A_contract_the_table_lacks_is_listed_by_a_placeholder_name_and_logged_once()
    {
        using var g = Enter();
        g.Hold(C(183, 2), C(99_999, 2));
        g.Open();
        g.Update(C(99_999, 1));

        var unknown = g.Tab.Rows.Single(static r => r.ContractId == 99_999);
        Assert.Equal("Contract 99999", unknown.Name);
        Assert.Equal(string.Empty, unknown.Status); // AddContractToListbox leaves the status of a contract the table lacks
        Assert.Single(g.Rig.Log.Entries, e => e.Message.Contains("TODO(quest-contract-unknown)", StringComparison.Ordinal));
        g.Tab.Select(99_999);
        Assert.Equal(string.Empty, g.Tab.DetailTexts.Notes); // no details for it
    }
}
