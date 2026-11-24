using System.Collections.Immutable;
using DatReaderWriter.DBObjs;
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
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The skill page's character titles tab (<see cref="GameCharacterTitlesTab"/>, <c>gmCharacterTitleUI</c>; retail-gap S15, docs/retail-ui.md section 23.2.1) over the real layout of panel 11 and the
/// shell's staged wiring, with the stand-in world answering the set-display as ACE does: the layout's text before the table, the table drawn on the first show even when it came before the controller,
/// the rows in ordinal text order, the button's states, the click's send and answer, an add's one row with the selection kept, the stat header's heritage line ending with the title, and every title
/// the dat maps resolving to text.
/// </summary>
public sealed class GameCharacterTitlesTabTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    private const uint SkillPanel = GameAttributesTab.SkillPagePanelId;
    private const uint Player = ReducerHarness.PlayerGuid;

    private static readonly InboundContext Context = new(0, MessageQueue.SmartBox, 0);

    private sealed class Game(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler) : IDisposable
    {
        private uint _event = 700;

        public LoginRig Rig => rig;

        public GameCharacterTitlesTab Tab => Assert.Single(screen.PanelControllers!.ControllersOf(SkillPanel).OfType<GameCharacterTitlesTab>());

        public GameAttributesTab Attributes => Assert.Single(screen.PanelControllers!.ControllersOf(SkillPanel).OfType<GameAttributesTab>());

        public GamePanelHost Host => screen.PanelHost!;

        public UiPanel Panel => Assert.IsType<UiPanel>(Host.ElementFor(SkillPanel));

        public StandInWorld World => ((GameStateReducer)handler).LocalResponder!.World!;

        public ExamineNameTables Names => new(rig.Manager.Services.EnumNames!, rig.Manager.Services.Strings);

        public void Table(uint display, params uint[] titles)
        {
            var held = new StandInTitles(display, [.. titles]);
            World.HoldTitles(held);
            handler.OnCharacterTitle(Context, new GameEventHeader(Player, ++_event, GameEventTypes.CharacterTitle), StandInWorld.TitleTable(held));
            rig.Frame();
        }

        public void AddOrSet(uint title, bool display)
        {
            handler.OnAddOrSetCharacterTitle(Context, new GameEventHeader(Player, ++_event, GameEventTypes.AddOrSetCharacterTitle), new AddOrSetCharacterTitleEvent(title, display ? 1u : 0u));
            rig.Frame();
        }

        public void Describe(StandInPlayerStats stats)
        {
            handler.OnPlayerDescription(Context, new GameEventHeader(Player, ++_event, 0x0013), StandInSessions.SyntheticDescription(stats));
            rig.Frame();
        }

        public void OpenTitles()
        {
            if (Host.CurrentPanel != SkillPanel)
            {
                Assert.True(Host.Toggle(SkillPanel));
                rig.Frame();
            }

            Assert.True(rig.Click(Panel.GetChildRecursive(GameAttributesTab.TitlesTabId)!));
            rig.Frame();
            Assert.True(Panel.GetChildRecursive(GameAttributesTab.TitlesPageId)!.IsShown);
        }

        public void OpenAttributes()
        {
            Assert.True(rig.Click(Panel.GetChildRecursive(GameAttributesTab.TabId)!));
            rig.Frame();
        }

        public void Dispose() => rig.Dispose();
    }

    private Game Enter(Action<IAcSessionSink>? beforeShell = null)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true);
        rig.Run(2.5);
        StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        var sink = Assert.IsAssignableFrom<IAcSessionSink>(handler);
        beforeShell?.Invoke(sink);
        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        sink.OnSessionEvent(SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        sink.OnPlayerCreate(Context, new PlayerCreateMsg(Player));
        rig.Frame();
        Assert.True(rig.RunUntil(() => screen.PanelControllers?.ControllersOf(SkillPanel).OfType<GameCharacterTitlesTab>().Any() == true, 5), "the titles tab was not built");
        return new Game(rig, screen, sink);
    }

    [RequiresLocalDatsFact]
    public void Before_the_table_the_tab_keeps_the_layout_s_text_and_an_empty_ghosted_list_and_logs_no_titles_todo()
    {
        using var game = Enter();
        game.OpenTitles();

        Assert.Equal(0, game.Tab.Refreshes);
        Assert.Empty(game.Tab.Rows);
        Assert.Equal(string.Empty, game.Tab.DisplayText); // 0x1000052F has no default string
        Assert.IsType<UiField>(game.Panel.GetChildRecursive(GameAttributesTab.TitlesPageId)); // gmCharacterTitleUI is a UIElement_Field
        Assert.DoesNotContain(game.Rig.Log.Lines, static l => l.Contains("TODO(m3-character-titles)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_table_lists_its_titles_in_ordinal_text_order_with_the_display_title_s_text_and_the_button_follows_the_selection()
    {
        using var game = Enter();
        game.Table(1, 14, 1, 13);
        game.OpenTitles();

        var names = game.Names;
        Assert.Equal(CharacterTitleRules.TitleText(1, names), game.Tab.DisplayText);
        var rows = game.Tab.Rows.ToList();
        Assert.Equal(3, rows.Count);
        Assert.Equal(rows.Select(static r => r.Text).Order(StringComparer.Ordinal), rows.Select(static r => r.Text));
        Assert.All(rows, r => Assert.Equal(CharacterTitleRules.TitleText(r.Title, names), r.Text));
        Assert.Equal(UiStateIds.Ghosted, game.Tab.Button!.State); // nothing selected

        game.Tab.Select(1);
        Assert.Equal(UiStateIds.Ghosted, game.Tab.Button.State); // the display title
        game.Tab.Select(14);
        Assert.Equal(UiStateIds.Normal, game.Tab.Button.State);
    }

    [RequiresLocalDatsFact]
    public void A_table_that_came_before_the_controller_is_drawn_on_the_first_show()
    {
        using var game = Enter(sink => sink.OnCharacterTitle(Context, new GameEventHeader(Player, 1, GameEventTypes.CharacterTitle), new CharacterTitleEvent(1, 14, [1, 14])));
        Assert.Equal(0, game.Tab.Refreshes);
        game.OpenTitles();
        Assert.Equal(1, game.Tab.Refreshes);
        Assert.Equal(CharacterTitleRules.TitleText(14, game.Names), game.Tab.DisplayText);
        Assert.Equal(2, game.Tab.Rows.Count());
    }

    [RequiresLocalDatsFact]
    public void The_button_sends_the_selected_title_and_the_stand_in_s_answer_redraws_the_tab_and_the_header()
    {
        using var game = Enter();
        game.Describe(new StandInPlayerStats { Level = 5, Gender = 1, HeritageGroup = 1 });
        game.Table(1, 1, 14);
        game.OpenTitles();
        game.Tab.Select(14);
        Assert.True(game.Rig.Click(game.Tab.Button!));
        game.Rig.Frame();

        Assert.Equal([14u], game.World.TitleSets);
        Assert.Equal(ActionKind.SetDisplayTitle, game.Tab.LastAction!.Kind);
        Assert.True(game.Rig.RunUntil(() => game.Rig.Session.State.Titles.DisplayTitle == 14, 3), "the stand-in did not answer the set-display");
        game.Rig.Frame();
        Assert.Equal(CharacterTitleRules.TitleText(14, game.Names), game.Tab.DisplayText);
        Assert.Null(game.Tab.SelectedTitle); // Refresh clears the selection
        Assert.Equal(UiStateIds.Ghosted, game.Tab.Button!.State);
        Assert.Equal(ActionOutcomeKind.Confirmed, game.Tab.LastAction!.Outcome!.Value.Kind);

        game.OpenAttributes();
        var names = game.Names;
        Assert.Equal(StatHeaderRules.HeritageLine(StatHeaderRules.GenderHeritage(1, 1, names), CharacterTitleRules.TitleText(14, names)), game.Attributes.HeritageText);
        Assert.EndsWith(" " + CharacterTitleRules.TitleText(14, names), game.Attributes.HeritageText, StringComparison.Ordinal);
    }

    [RequiresLocalDatsFact]
    public void An_add_adds_its_one_row_and_keeps_the_selection_and_an_add_and_set_redraws()
    {
        using var game = Enter();
        game.Table(1, 1, 14);
        game.OpenTitles();
        game.Tab.Select(14);
        var refreshes = game.Tab.Refreshes;

        game.AddOrSet(13, display: false);
        Assert.Equal(refreshes, game.Tab.Refreshes);
        Assert.Equal(3, game.Tab.Rows.Count());
        Assert.Equal(14u, game.Tab.SelectedTitle);
        var rows = game.Tab.Rows.Select(static r => r.Text).ToList();
        Assert.Equal(rows.Order(StringComparer.Ordinal), rows);

        game.AddOrSet(2, display: true);
        Assert.Equal(refreshes + 1, game.Tab.Refreshes);
        Assert.Equal(CharacterTitleRules.TitleText(2, game.Names), game.Tab.DisplayText);
        Assert.Null(game.Tab.SelectedTitle);
    }

    [RequiresLocalDatsFact]
    public void Every_title_the_dat_maps_has_text_in_the_title_string_table()
    {
        // The span is the dat's own (EnumMapper 0x10000006; ACE's CharacterTitle enum defines 871 titles after Invalid, ACE.Entity/Enum/CharacterTitle.cs): each id must resolve without the
        // string table's error text. The count and any failure go to the cache dump, not to a tracked file.
        Assert.True(fixture.Dats.EnumMaps.TryResolve(EnumMapperNames.MapperGroup, CharacterTitleRules.TitleTokenMap, out var did));
        Assert.True(fixture.Dats.TryGetPortal<EnumMapper>(did, out var map));
        using var rig = new LoginRig(fixture);
        var names = new ExamineNameTables(rig.Manager.Services.EnumNames!, rig.Manager.Services.Strings);
        var failed = new List<string>();
        foreach (var id in map!.IdToStringMap.Keys.Order())
        {
            var text = CharacterTitleRules.TitleText(id, names);
            // An empty string is text (the dat's own: ID_CharacterTitle_NullTitle reads empty; retail draws an empty row for it, as GetCharacterTitleFromID finds it).
            if (id != 0 && (text is null || text.Contains("string table", StringComparison.OrdinalIgnoreCase)))
            {
                failed.Add($"{id} {map.IdToStringMap[id].Value} -> {text ?? "(none)"}");
            }
        }

        var dump = Path.Combine(CacheDir(), "title-census.txt");
        File.WriteAllLines(dump, [$"titles mapped: {map.IdToStringMap.Count} (EnumMapper 0x10000006 -> 0x{did:X8})", $"without text: {failed.Count}", .. failed]);
        Assert.True(map.IdToStringMap.Count > 1, "the title map is empty");
        Assert.Empty(failed);
    }

    private static string CacheDir()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, ".git")) && !File.Exists(Path.Combine(dir, ".git")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        var path = Path.Combine(dir ?? Path.GetTempPath(), "cache", "ui", "s15");
        Directory.CreateDirectory(path);
        return path;
    }
}
