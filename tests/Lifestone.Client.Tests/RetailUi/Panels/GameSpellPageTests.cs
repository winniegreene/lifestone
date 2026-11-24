using System.Collections.Immutable;
using System.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Dialogs;
using Lifestone.Client.RetailUi.Flow;
using Lifestone.Client.RetailUi.Input;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Rendering;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.StandIn;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Client.Tests.Session;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;
using Lifestone.Data.Tests;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using Lifestone.Net.Types;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The spell page (M3 2.2 slice b3): the spellbook tab <see cref="GameSpellbookPage"/> (retail's filter rule and sort over a scripted spellbook, a 247-spell book filled over frames, the filter buttons and their send, a list
/// that waits for the SpellTable, the delete question and the removal; retail gap S09) and the components tab <see cref="GameComponentsPage"/> (the pack's components by category with summed counts and the desired amounts,
/// live on inventory events, the buy-rate box's send), and the toolbar's spells button opening the page on the spellbook tab. Everything is scripted on the offline stand-in (its world answers the S09 actions as ACE does):
/// no server is contacted.
/// </summary>
public sealed class GameSpellPageTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    private const uint SpellsButton = 0x10000198;
    private const uint Player = 0x50000001;
    private const uint ComponentsTab = 0x100002AA;
    private const uint WarButton = 0x1000029B;
    private const uint CreatureButton = 0x10000298;
    private const uint Level1Button = 0x1000029C;
    private const uint ComponentItemType = 0x1000;

    private SpellTableData Table => _table ??= SpellTableData.Load(fixture.Dats);

    private SpellTableData? _table;

    private sealed class Game(LoginRig rig, GamePlayScreen screen, IInboundMessageHandler handler) : IDisposable
    {
        private uint _event = 1;

        public LoginRig Rig => rig;

        public GamePlayScreen Screen => screen;

        public IInboundMessageHandler Handler => handler;

        public GamePanelHost Host => screen.PanelHost!;

        public GameSpellbookPage Book => Assert.IsType<GameSpellbookPage>(Assert.Single(screen.PanelControllers!.ControllersOf(13).OfType<GameSpellbookPage>()));

        public GameComponentsPage Components => Assert.IsType<GameComponentsPage>(Assert.Single(screen.PanelControllers!.ControllersOf(13).OfType<GameComponentsPage>()));

        public UiButton Button => Assert.IsAssignableFrom<UiButton>(screen.Root!.GetChildRecursive(SpellsButton));

        public InboundContext Context => new(0, MessageQueue.SmartBox, 0);

        public void Create(CreateObjectMsg message) => handler.OnCreateObject(Context, message, isUpdate: false);

        public void Put(uint item, uint container, uint placement) =>
            handler.OnInventoryPutObjInContainer(Context, new GameEventHeader(Player, ++_event, 0x0022), new InventoryPutObjInContainerEvent(item, container, placement, 0));

        public void Learn(uint spell) => handler.OnMagicUpdateSpell(Context, new GameEventHeader(Player, ++_event, 0x02C1), new MagicUpdateSpellEvent((ushort)spell, 1));

        public void Frames(int n)
        {
            for (var i = 0; i < n; i++)
            {
                rig.Frame();
            }
        }

        public void Open()
        {
            Assert.True(rig.Click(Button));
            Frames(2);
            Assert.Equal(13u, Host.CurrentPanel);
        }

        public void Close()
        {
            Assert.True(rig.Click(Button));
            Frames(2);
        }

        public UiPanel Panel => Assert.IsType<UiPanel>(Host.ElementFor(13));

        public void Dispose() => rig.Dispose();
    }

    private Game Enter(bool tables = true, bool describe = true, IEnumerable<uint>? spells = null, uint filters = 0x3FFF, ImmutableArray<DesiredComponentDesc> desired = default, IEnumerable<uint>? packed = null, Func<IUiImageSource, IUiImageSource>? wrapImages = null, bool world = true, UiRetailGlitches glitches = UiRetailGlitches.None, Func<string?>? loginAccount = null)
    {
        IInboundMessageHandler? handler = null;
        var rig = new LoginRig(fixture, h =>
        {
            handler = h;
            StandInSessions.DataCheckThenCharacterSelect(h, TimeSpan.FromSeconds(2));
            StandInSessions.AnswerLocally(h, TimeSpan.FromSeconds(0.6));
        }, liveGame: true, wrapImages: wrapImages, glitches: glitches, loginAccount: loginAccount);
        if (tables)
        {
            rig.Session.UseSpellsFrom(fixture.Dats);
            rig.Session.SpellTableLoaded.Wait(); // decoded on a worker
        }

        rig.Run(2.5);
        if (world)
        {
            // Retail gap S09: the filter, delete and buy-rate actions go to the stand-in server in the world (StandInWorld.Spellbook.cs answers them as ACE does).
            StandInSessions.AnswerWorld(handler!, new StandInVisit(), TimeSpan.FromSeconds(0.1));
        }

        rig.Flow.QueueUIMode(UiModes.GamePlay);
        rig.Frame();
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        if (world)
        {
            ((IAcSessionSink)handler!).OnSessionEvent(SessionEvent.PhaseChanged(rig.Time.GetTimestamp(), SessionPhase.CharacterSelect, SessionPhase.InWorld));
        }

        var game = new Game(rig, screen, handler!);
        if (describe)
        {
            Describe(game, spells ?? [], filters, desired, packed ?? []);
        }

        return game;
    }

    private static void Describe(Game g, IEnumerable<uint> spells, uint filters, ImmutableArray<DesiredComponentDesc> desired, IEnumerable<uint> packed)
    {
        g.Handler.OnPlayerCreate(g.Context, new PlayerCreateMsg(Player));
        g.Create(ReducerHarness.Create(Player, ReducerHarness.Stamps(), ReducerHarness.Position(0x860201AD), state: PhysicsState.Hidden | PhysicsState.Gravity, name: "Tester"));
        var book = ImmutableDictionary.CreateBuilder<uint, float>();
        foreach (var id in spells)
        {
            book[id] = 2f;
        }

        var contents = packed.Select(static guid => new ContentDesc(guid, 0)).ToImmutableArray();
        g.Handler.OnPlayerDescription(
            g.Context,
            new GameEventHeader(Player, 1, 0x0013),
            new PlayerDescriptionMsg
            {
                Spells = book.ToImmutable(),
                SpellbookFilters = filters,
                DesiredComponents = desired.IsDefault ? [] : desired,
                Inventory = contents,
            });
        g.Frames(2);
    }

    private static CreateObjectMsg Component(uint guid, uint wcid, string name, int stack, uint icon = 0x060011D3)
    {
        var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name);
        return basis with
        {
            Weenie = basis.Weenie with { WeenieClassId = wcid, IconId = icon, ItemType = ComponentItemType, ContainerId = Player, StackSize = (ushort)stack },
        };
    }

    private static uint WcidOf(uint componentId)
    {
        Assert.True(ComponentWeenies.TryGetByComponent(componentId, out var c));
        return c.Wcid;
    }

    /// <summary>The spells of the table a filter word of 0x3FFF shows, ordered by id: a book of them is never cut by the level rule.</summary>
    private List<SpellInfo> Listable() => [.. Table.Spells.Values.Where(static s => !GameSpellbookPage.IsFilteredOut(0x3FFF, s)).OrderBy(static s => s.Id)];

    private static List<uint> ExpectedOrder(IEnumerable<SpellInfo> spells, uint filters) =>
        [.. spells.Where(s => !GameSpellbookPage.IsFilteredOut(filters, s)).OrderBy(static s => s.DisplayOrder).ThenBy(static s => s.Id).Select(static s => s.Id)];

    // ------------------------------------------------------------------ the filter rule (no dats)

    [Theory]
    [InlineData(0x3FFFu, 4u, 1, false)] // the default word shows everything: creature level 1
    [InlineData(0x3FFFu, 5u, 8, false)] // void level 8
    [InlineData(0x3FFFu, 3u, 9, false)] // item level 9 (bit 0x1000)
    [InlineData(0x3FFEu, 4u, 3, true)] // creature bit cleared
    [InlineData(0x3FF7u, 1u, 3, true)] // war bit cleared
    [InlineData(0x3FFBu, 2u, 3, true)] // life bit cleared
    [InlineData(0x3FFDu, 3u, 3, true)] // item bit cleared
    [InlineData(0x1FFFu, 5u, 3, true)] // void bit cleared
    [InlineData(0x3FEFu, 1u, 1, true)] // level 1 bit cleared
    [InlineData(0x3F7Fu, 1u, 4, true)] // level 4 bit (0x80) cleared
    [InlineData(0x37FFu, 1u, 8, true)] // level 8 bit (0x800) cleared
    [InlineData(0x2FFFu, 1u, 9, true)] // level 9 bit (0x1000) cleared
    [InlineData(0x3FFFu, 1u, 0, true)] // no level by the rough heuristic: filtered out
    [InlineData(0x3FFFu, 1u, 10, true)] // a level past 9: filtered out
    [InlineData(0x3FFFu, 0u, 3, true)] // no school: filtered out
    [InlineData(0xFFFF3FFFu, 1u, 3, false)] // only the low 16 bits count
    public void IsFilteredOut_follows_retails_rule(uint filters, uint school, int level, bool expected) =>
        Assert.Equal(expected, GameSpellbookPage.IsFilteredOut(filters, school, level));

    [Theory]
    [InlineData(1u, 0u)] // the first scarab
    [InlineData(6u, 0u)]
    [InlineData(7u, 1u)] // the first herb
    [InlineData(24u, 1u)]
    [InlineData(25u, 2u)] // the first powder
    [InlineData(37u, 3u)] // the first potion
    [InlineData(49u, 4u)] // the first talisman
    [InlineData(63u, 5u)] // the first taper
    [InlineData(74u, 5u)]
    [InlineData(188u, 5u)] // the Prismatic Taper
    [InlineData(190u, 4u)] // the Banyan Talisman
    [InlineData(300u, 6u)] // not in the map: a pea
    public void A_component_id_has_its_retail_category(uint componentId, uint category) => Assert.Equal((int)category, SpellPageData.CategoryOfComponent(componentId));

    [RequiresLocalDatsFact]
    public void The_category_ranges_match_the_SpellComponentTable_types_of_every_pinned_component()
    {
        var table = SpellComponentTableData.Load(fixture.Dats);
        var byType = new SortedDictionary<string, SortedSet<int>>();
        foreach (var weenie in ComponentWeenies.All)
        {
            var info = table.Components[weenie.ComponentId];
            var key = $"{info.Type}";
            if (!byType.TryGetValue(key, out var set))
            {
                byType[key] = set = [];
            }

            set.Add(SpellPageData.CategoryOfComponent(weenie.ComponentId));
            output.WriteLine($"{weenie.ComponentId,4} {weenie.Name,-24} type={info.Type,-10} dat-category={info.Category} ours={SpellPageData.CategoryOfComponent(weenie.ComponentId)}");
        }

        // Each dat type maps to exactly one of our categories (a type is never split across two), the one retail lists it under (scarabs, herbs, gems = powders, alchemical = potions, talismans, tapers).
        var expected = new Dictionary<string, int> { ["Scarab"] = 0, ["Herb"] = 1, ["Powder"] = 2, ["Potion"] = 3, ["Talisman"] = 4, ["Taper"] = 5 };
        foreach (var (type, categories) in byType)
        {
            Assert.True(categories.Count == 1, $"type {type} is split across categories {string.Join(",", categories)}");
            Assert.True(expected.TryGetValue(type, out var category) && categories.Single() == category, $"type {type} lands in category {categories.Single()}");
        }
    }

    // ------------------------------------------------------------------ the page opens on the spellbook tab

    [RequiresLocalDatsFact]
    public void The_spells_button_opens_the_spell_page_on_the_spellbook_tab_and_the_tab_switch_shows_the_components()
    {
        using var g = Enter();
        Assert.Equal(PanelPageKind.Built, g.Host.KindOf(13));
        Assert.Equal(2, g.Screen.PanelControllers!.ControllersOf(13).Count);
        Assert.Empty(g.Book.ShownSpells); // nothing before the page opens
        g.Open();
        var page = g.Host.ElementFor(13)!;
        Assert.True(page.GetChildRecursive(GameSpellbookPage.TabId)!.Visible); // retail's default tab
        Assert.False(page.GetChildRecursive(GameComponentsPage.TabId)!.Visible);
        Assert.True(g.Panel.OpenTab(ComponentsTab));
        g.Frames(2);
        Assert.False(page.GetChildRecursive(GameSpellbookPage.TabId)!.Visible);
        Assert.True(page.GetChildRecursive(GameComponentsPage.TabId)!.Visible);
        g.Close();
        Assert.False(g.Host.IsOpen);
    }

    // ------------------------------------------------------------------ the spellbook

    [RequiresLocalDatsFact]
    public void The_list_shows_the_known_spells_in_display_order_with_the_spells_icons_and_names()
    {
        var listable = Listable();
        var chosen = listable.Where(static (s, i) => i % 7 == 0).Take(40).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id).OrderByDescending(static id => id));
        g.Open();
        g.Frames(12);
        var book = g.Book;
        Assert.False(book.IsFilling);
        var expected = ExpectedOrder(chosen, 0x3FFF);
        Assert.Equal(expected, [.. book.ShownSpells]);
        Assert.Equal(chosen.Count, book.List.CellCount); // no empty cells beyond the spells
        var first = Assert.IsType<UiItem>(book.List.CellAt(0));
        var info = Table.Spells[expected[0]];
        Assert.Equal(expected[0], first.SpellId);
        Assert.False(first.IsEmpty);
        Assert.Equal(UiImageLookup.Ready, g.Rig.Manager.SpellIcons.TryGetSpell(UiSpellIcon.Of(info), out var picture));
        Assert.Same(picture, first.ComposedIcon); // the composed picture (GetSpellIcon, M5 D147), drawn with three-channel alpha
        Assert.Same(picture, first.IconElement!.GeneratedImage);
        Assert.Equal(UiBlitMode.ThreeChannelAlpha, first.IconElement.Image.Mode);
        Assert.Equal(info.Name, g.Rig.Session.Spell(expected[0])!.Name);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i], book.List.CellAt(i)!.SpellId);
        }
    }

    [RequiresLocalDatsFact]
    public void The_filter_buttons_show_the_books_word_and_a_click_sends_the_word_and_the_list_follows()
    {
        var listable = Listable();
        var chosen = listable.GroupBy(static s => s.School).SelectMany(static g => g.Take(12)).ToList();
        Assert.Contains(chosen, static s => (uint)s.School == 1);
        Assert.Contains(chosen, static s => (uint)s.School == 4);
        using var g = Enter(spells: chosen.Select(static s => s.Id), filters: 0x3FF7); // war off
        g.Open();
        g.Frames(10);
        var book = g.Book;
        Assert.Equal(0x3FF7u, book.Filters);
        Assert.Equal(UiStateIds.Normal, book.ButtonFor(0x8)!.State); // ResetFilterButtons: bit clear is state 1
        Assert.Equal(UiStateIds.Highlight, book.ButtonFor(0x1)!.State); // bit set is state 6
        Assert.Equal(UiStateIds.Highlight, book.ButtonFor(0x2000)!.State);
        Assert.Equal(UiStateIds.Highlight, book.ButtonFor(0x800)!.State);
        Assert.Equal(ExpectedOrder(chosen, 0x3FF7), [.. book.ShownSpells]);
        Assert.DoesNotContain(book.ShownSpells, id => (uint)Table.Spells[id].School == 1);

        // Clicking the war button sets its bit again (retail gap S09: UpdateFilter 0x0048B8C0 stores the word in the session and sends GameAction 0x0286): the war spells are back, in sorted place.
        var plans = book.Plans;
        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Host.ElementFor(13)!.GetChildRecursive(WarButton))));
        g.Frames(10);
        Assert.Equal(0x3FFFu, book.Filters);
        Assert.Equal(0x3FFFu, g.Rig.Session.State.Self.Spellbook.Filters);
        Assert.Equal(ActionOutcomeKind.Sent, book.LastFilterAction!.Outcome!.Value.Kind);
        Assert.Equal((Lifestone.Net.Messages.GameActionTypes.SpellbookFilter, 0x3FFFu, 0), StandInSessions.Server(g.Handler).SpellbookSends[^1]);
        Assert.True(book.Plans > plans);
        Assert.Equal(ExpectedOrder(chosen, 0x3FFF), [.. book.ShownSpells]);

        // Clicking creature off removes its spells and trims the surplus cells.
        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Host.ElementFor(13)!.GetChildRecursive(CreatureButton))));
        g.Frames(10);
        Assert.Equal(0x3FFEu, book.Filters);
        var expected = ExpectedOrder(chosen, 0x3FFE);
        Assert.Equal(expected, [.. book.ShownSpells]);
        Assert.Equal(expected.Count, book.List.CellCount);
        Assert.DoesNotContain(book.ShownSpells, id => (uint)Table.Spells[id].School == 4);
        Assert.Equal(PanelPageKind.Built, g.Host.KindOf(13));
        Assert.Equal(2, StandInSessions.Server(g.Handler).SpellbookSends.Count); // one send a changed word
    }

    [RequiresLocalDatsFact]
    public void A_filter_click_keeps_the_level_9_bit_no_button_sets()
    {
        // IsFilteredOut (0x0048B190) reads bit 0x1000 for level 9, which no button of UpdateFilter sets: only the pressed button's bit changes, so the sent word keeps it as the book holds it.
        var chosen = Listable().Take(40).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id), filters: 0x3FFF);
        g.Open();
        g.Frames(8);
        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Host.ElementFor(13)!.GetChildRecursive(WarButton))));
        g.Frames(4);
        Assert.Equal(0x3FF7u, g.Rig.Session.State.Self.Spellbook.Filters);
        Assert.Equal(0x1000u, g.Book.Filters & 0x1000u);
        Assert.Equal((Lifestone.Net.Messages.GameActionTypes.SpellbookFilter, 0x3FF7u, 0), StandInSessions.Server(g.Handler).SpellbookSends[^1]);
    }

    [RequiresLocalDatsFact]
    public void A_filter_click_outside_the_world_is_refused_and_the_buttons_show_the_books_word_again()
    {
        var chosen = Listable().Take(20).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id), filters: 0x3FFF, world: false);
        g.Open();
        g.Frames(8);
        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Host.ElementFor(13)!.GetChildRecursive(WarButton))));
        g.Frames(4);
        Assert.Equal(ActionOutcomeKind.Refused, g.Book.LastFilterAction!.Outcome!.Value.Kind);
        Assert.Equal(0x3FFFu, g.Rig.Session.State.Self.Spellbook.Filters);
        Assert.Equal(0x3FFFu, g.Book.Filters);
        Assert.Equal(UiStateIds.Highlight, g.Book.ButtonFor(0x8)!.State); // the war button shows the book's set bit again
        Assert.Equal(ExpectedOrder(chosen, 0x3FFF), [.. g.Book.ShownSpells]);
        Assert.Contains(g.Rig.Log.Lines, static l => l.Contains("the filter change was refused", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_level_filter_hides_a_level()
    {
        var listable = Listable();
        var chosen = listable.Take(120).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id));
        g.Open();
        g.Frames(20);
        var book = g.Book;
        var level1 = chosen.Where(static s => SpellFormulaRules.LevelByRoughHeuristic(s.Formula) == 1).Select(static s => s.Id).ToList();
        Assert.NotEmpty(level1);
        Assert.True(g.Rig.Click(Assert.IsAssignableFrom<UiButton>(g.Host.ElementFor(13)!.GetChildRecursive(Level1Button))));
        g.Frames(20);
        Assert.Equal(0x3FEFu, book.Filters);
        Assert.Empty(book.ShownSpells.Intersect(level1));
        Assert.Equal(ExpectedOrder(chosen, 0x3FEF), [.. book.ShownSpells]);
    }

    /// <summary>M3 2.2 fix B (2.2-R9): a bound on the bytes one fill unit allocates (eight cells' worth of cells, texts and icons; about 100 KB measured, 2.5 times that allowed); measured with <see cref="GC.GetAllocatedBytesForCurrentThread"/>, which a parallel run does not disturb.</summary>
    private const long FillUnitAllocationBound = 250_000;

    [RequiresLocalDatsFact]
    public void A_book_of_247_spells_is_written_over_frames_in_bounded_units_of_work()
    {
        // M3 2.2 fix B (2.2-R9): the work is judged, not the clock. Every unit writes at most SpellsPerFrame spells and creates at most the cells those need; the fill takes ceil(247 / SpellsPerFrame) units give or take one; a unit
        // allocates under a byte bound. The times are printed, report-only (a collector pause under a parallel run made them flaky).
        var listable = Listable();
        Assert.True(listable.Count >= 247, $"the table lists {listable.Count} spells the default filter shows");
        var chosen = listable.Take(247).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id));
        var book = g.Book;
        Assert.Equal(0, book.List.CellCount); // the controller's construction made nothing

        // Open it and look at the first frame: some of the spells, not all (that frame is the first unit).
        Assert.True(g.Rig.Click(g.Button));
        g.Rig.Frame();
        var early = book.ShownSpells.Count();
        Assert.InRange(early, 1, GameSpellbookPage.SpellsPerFrame);
        Assert.True(book.IsFilling);
        var units = 1;
        var occupied = book.List.OccupiedCount;
        var cells = book.List.CellCount;
        Assert.True(occupied <= GameSpellbookPage.SpellsPerFrame && cells <= occupied + GameSpellbookPage.SpellsPerFrame, $"first unit: {occupied} written, {cells} cells");

        // Three whole shell frames, then each unit by itself: the page's fill step, called directly so only it is measured.
        var worst = 0.0;
        var worstFrame = 0.0;
        var worstBytes = 0L;
        var times = new List<double>();
        while (book.IsFilling && units < 200)
        {
            var wholeFrame = units < 4;
            var bytesBefore = GC.GetAllocatedBytesForCurrentThread();
            var sw = Stopwatch.StartNew();
            if (wholeFrame)
            {
                g.Rig.Frame();
            }
            else
            {
                book.FillSome();
            }

            var ms = sw.Elapsed.TotalMilliseconds;
            var bytes = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
            units++;
            if (wholeFrame)
            {
                worstFrame = Math.Max(worstFrame, ms);
            }
            else
            {
                worst = Math.Max(worst, ms);
                worstBytes = Math.Max(worstBytes, bytes);
                times.Add(ms);
                Assert.True(bytes < FillUnitAllocationBound, $"unit {units} allocated {bytes} bytes (bound {FillUnitAllocationBound})");
            }

            var written = book.List.OccupiedCount - occupied;
            var created = book.List.CellCount - cells;
            Assert.InRange(written, 0, GameSpellbookPage.SpellsPerFrame); // at most SpellsPerFrame spells a unit
            Assert.InRange(created, 0, Math.Max(written, GameSpellbookPage.SpellsPerFrame)); // and no more cells than it needs: the cells it made hold what it wrote
            occupied = book.List.OccupiedCount;
            cells = book.List.CellCount;
        }

        times.Sort();
        output.WriteLine($"247 spells: first frame {early}, then {units} units in all (expected {(247 + GameSpellbookPage.SpellsPerFrame - 1) / GameSpellbookPage.SpellsPerFrame} give or take one), the most written in one unit {book.MostWrittenInAFrame}; report-only: the longest fill unit {worst:0.00} ms, median {(times.Count > 0 ? times[times.Count / 2] : 0):0.00} ms, the longest whole shell frame while filling {worstFrame:0.00} ms, the most one unit allocated {worstBytes} bytes");
        Assert.False(book.IsFilling);
        Assert.InRange(units, ((247 + GameSpellbookPage.SpellsPerFrame - 1) / GameSpellbookPage.SpellsPerFrame) - 1, ((247 + GameSpellbookPage.SpellsPerFrame - 1) / GameSpellbookPage.SpellsPerFrame) + 1);
        Assert.True(book.MostWrittenInAFrame <= GameSpellbookPage.SpellsPerFrame);
        Assert.Equal(ExpectedOrder(chosen, 0x3FFF), [.. book.ShownSpells]);
        Assert.Equal(247, book.List.OccupiedCount);
        Assert.Equal(247, book.List.CellCount); // no cell beyond the 247 the book needs
    }

    /// <summary>The game's image source decodes on a worker: every DID in <see cref="Held"/> answers pending until it is released.</summary>
    private sealed class HoldingImages(IUiImageSource inner) : IUiImageSource
    {
        public HashSet<uint> Held { get; } = [];

        public UiImageLookup TryGetImage(uint did, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UiImage? image)
        {
            if (Held.Contains(did))
            {
                image = null;
                return UiImageLookup.Pending;
            }

            return inner.TryGetImage(did, out image);
        }
    }

    [RequiresLocalDatsFact]
    public void The_first_frame_after_open_paints_the_page_and_no_cell_is_written_ahead_of_its_icon()
    {
        // m3-spellbook-first-paint: the compositor withholds a surface while an image in its dirty area is pending, so a cell written before its icon decoded left the previous page on screen.
        // The fill now writes a cell only when its icon is ready: with every icon still decoding, the page is open and its frame is built (the list is there, shown, empty) and no cell holds an undecoded icon.
        var chosen = Listable().Take(60).ToList();
        HoldingImages? images = null;
        using var g = Enter(spells: chosen.Select(static s => s.Id), wrapImages: inner => images = new HoldingImages(inner));
        Assert.NotNull(images);
        foreach (var spell in chosen)
        {
            images.Held.Add(spell.IconId);
        }

        Assert.True(g.Rig.Click(g.Button));
        g.Rig.Frame();
        Assert.Equal(13u, g.Host.CurrentPanel);
        Assert.True(g.Panel.Visible); // the page area shows the spellbook's frame from the first frame
        Assert.True(g.Book.List.Visible);
        Assert.True(g.Book.IsFilling);
        g.Frames(5);
        Assert.Equal(0, g.Book.List.OccupiedCount); // nothing is written while its icon is pending
        Assert.Equal(0, g.Book.List.CellCount);

        // The icons decode a few at a time: the fill follows them, never ahead.
        var released = 0;
        while (released < chosen.Count)
        {
            for (var i = 0; i < 5 && released < chosen.Count; i++)
            {
                images.Held.Remove(chosen[released++].IconId);
            }

            g.Frames(1);
            foreach (var shown in g.Book.ShownSpells)
            {
                var icon = chosen.First(c => c.Id == shown).IconId;
                Assert.DoesNotContain(icon, images.Held);
            }
        }

        g.Frames(20);
        Assert.False(g.Book.IsFilling);
        Assert.Equal(ExpectedOrder(chosen, 0x3FFF), [.. g.Book.ShownSpells]);
    }

    [RequiresLocalDatsFact]
    public void The_list_waits_for_the_SpellTable_and_fills_when_it_arrives_without_a_guess()
    {
        var chosen = Listable().Take(30).ToList();
        using var g = Enter(tables: false, spells: chosen.Select(static s => s.Id));
        g.Open();
        g.Frames(6);
        var book = g.Book;
        Assert.True(book.AwaitingSpellTable);
        Assert.Empty(book.ShownSpells); // the table has not loaded: no cell, no placeholder name
        Assert.Equal(0, book.List.OccupiedCount);

        g.Rig.Session.UseSpellsFrom(fixture.Dats);
        g.Rig.Session.SpellTableLoaded.Wait();
        g.Frames(10);
        Assert.False(book.AwaitingSpellTable);
        Assert.Equal(ExpectedOrder(chosen, 0x3FFF), [.. book.ShownSpells]);
    }

    [RequiresLocalDatsFact]
    public void A_learned_spell_joins_in_place_selected_and_a_click_selects_a_cell()
    {
        var chosen = Listable().Take(30).ToList();
        var known = chosen.Take(29).ToList();
        using var g = Enter(spells: known.Select(static s => s.Id));
        g.Open();
        g.Frames(10);
        var book = g.Book;
        Assert.Equal(29, book.List.OccupiedCount);

        var learned = chosen[29];
        g.Learn(learned.Id);
        g.Frames(10);
        Assert.Equal(ExpectedOrder(chosen, 0x3FFF), [.. book.ShownSpells]);
        Assert.Equal(learned.Id, book.SelectedSpell); // RecvNotice_SpellAdded selects it
        var cell = book.List.Items.OfType<UiItem>().Single(c => c.SpellId == learned.Id);
        Assert.True(cell.IsSelected);

        // A click on another cell moves the selection (SetSelected).
        var at = book.List.Items.ToList().IndexOf(cell); // the list scrolled to the new spell: its neighbour is in view
        var other = Assert.IsType<UiItem>(book.List.CellAt(at + 1) ?? book.List.CellAt(at - 1));
        Assert.True(g.Rig.Click(other));
        g.Frames(2);
        Assert.Equal(other.SpellId, book.SelectedSpell);
        Assert.True(other.IsSelected);
        Assert.False(cell.IsSelected);
    }

    private UiButton DeleteButton(Game g) => Assert.IsAssignableFrom<UiButton>(g.Host.ElementFor(13)!.GetChildRecursive(GameSpellbookPage.DeleteButtonId));

    private static UiItem CellOf(Game g, uint spell) => g.Book.List.Items.OfType<UiItem>().Single(c => c.SpellId == spell);

    [RequiresLocalDatsFact]
    public void A_right_press_on_a_spell_shows_retails_spell_window_from_the_spell_table()
    {
        // UIElement_ItemList::ListenToElementMessage (0x004E59E0) param 8 on a cell with a spell and no object: ClientUISystem::ExamineSpell (0x00565810) -> gmExaminationUI::RecvNotice_ExamineSpell (0x004B75A0): the spell
        // window (SpellExamineUI::ExamineSpell 0x004B6E30) is filled from the SpellTable and shown, with no server answer.
        var spell = Listable().First(static s => (uint)s.School == 1 && s.Description.Length > 0 && s.Duration <= 0.0);
        using var g = Enter(spells: [spell.Id]);
        g.Open();
        g.Frames(8);
        Assert.True(g.Rig.Click(CellOf(g, spell.Id), UiMouseButton.Right));
        g.Frames(2);

        Assert.Equal(spell.Id, g.Book.SelectedSpell); // the page's own half of the press (gmSpellbookUI 0x0048C2B0) still selects
        var examine = Assert.IsType<GameExaminePanel>(g.Screen.PanelHost!.Examine);
        Assert.True(examine.IsOpen);
        Assert.Equal(ExamineKind.Spell, examine.Kind);
        Assert.Equal(spell.Id, examine.ShownSpell);
        Assert.Equal(spell.Name, examine.Title);
        var field = examine.Window.GetChildRecursive(GameExaminePanel.SpellFieldId)!;
        Assert.True(field.Visible); // SetActiveExamineUI shows the spell window alone
        Assert.False(examine.Window.GetChildRecursive(GameExaminePanel.ItemFieldId)!.Visible);
        Assert.False(examine.Window.GetChildRecursive(GameExaminePanel.CreatureFieldId)!.Visible);

        var page = examine.SpellPage!;
        string Text(uint id) => Assert.IsType<UiTextElement>(field.GetChildRecursive(id)).Text;
        Assert.Equal("School: War Magic", Text(GameExaminePanel.SpellSchoolTextId));
        Assert.Equal(page.Mana, Text(GameExaminePanel.SpellManaTextId));
        Assert.StartsWith("Mana: " + spell.BaseMana.ToString("N0", System.Globalization.CultureInfo.InvariantCulture), page.Mana, StringComparison.Ordinal);
        Assert.Equal(string.Empty, Text(GameExaminePanel.SpellDurationTextId)); // a bolt does not last
        Assert.Equal(page.Range ?? string.Empty, Text(GameExaminePanel.SpellRangeTextId));
        Assert.Equal(spell.Description, page.Lines[0]);

        // The player holds no War focus and the window has no account name: the components are not named, loudly.
        Assert.Empty(page.Components);
        Assert.Contains(g.Rig.Log.Lines, static l => l.Contains("TODO(spell-examine-account-formula)", StringComparison.Ordinal));

        // Given the account, the components are its customised formula (CSpellBase::InqCustomizedSpellFormula 0x00597F70): one line and one icon cell each, under "COMPONENTS:".
        examine.FormulaAccount = static () => "test";
        Assert.True(g.Rig.Click(CellOf(g, spell.Id), UiMouseButton.Right));
        g.Frames(2);
        page = examine.SpellPage!;
        var formula = SpellFormulaRules.CustomizeForAccount(spell.Formula, spell.FormulaVersion, "test").Where(static c => c != 0).ToList();
        var components = SpellComponentTableData.Load(fixture.Dats).Components;
        Assert.Equal(formula, page.Components.Select(static c => c.Id));
        Assert.Equal(["", "COMPONENTS:", .. formula.Select(c => "     " + components[c].Name)], page.Lines.Skip(1));
        var list = Assert.IsAssignableFrom<UiListBox>(field.GetChildRecursive(GameExaminePanel.SpellFormulaListId));
        Assert.Equal(formula.Count, list.Items.Count);
        Assert.All(list.Items, static cell => Assert.True(cell.GetChildRecursive(GameExaminePanel.SpellComponentMissingId)?.Visible ?? true)); // none carried: every mark shows (UpdateComponents)
    }

    [RequiresLocalDatsFact]
    public void The_examine_target_mode_examines_a_spell_clicked_in_the_book()
    {
        // UIElement_ItemList::HandleTargetedUseLeftClick (0x004E3160): a spell cell in the examine mode runs ClientUISystem::ExecuteTargetModeForSpell (0x00565910), which examines it.
        var spell = Listable().First();
        using var g = Enter(spells: [spell.Id]);
        g.Open();
        g.Frames(8);
        g.Rig.Manager.TargetMode.Set(UiTargetModeKind.Examine);
        Assert.True(g.Rig.Click(CellOf(g, spell.Id)));
        g.Frames(2);
        var examine = Assert.IsType<GameExaminePanel>(g.Screen.PanelHost!.Examine);
        Assert.Equal(ExamineKind.Spell, examine.Kind);
        Assert.Equal(spell.Id, examine.ShownSpell);
        Assert.Equal(UiTargetModeKind.None, g.Rig.Manager.TargetMode.Mode); // the press ends the mode
    }

    [RequiresLocalDatsFact]
    public void The_shells_login_account_names_the_components_lower_cased_and_the_marks_follow_the_pack()
    {
        // ClientMagicSystem::GetAppropriateSpellFormula (0x00568AF0) falls back to the account's formula with the player system's account; the shell's login account fills it (hashed lower-case, as ACE stores it).
        var spell = Listable().First(static s => (uint)s.School == 1 && s.Description.Length > 0);
        using var g = Enter(spells: [spell.Id], loginAccount: static () => "Test");
        g.Open();
        g.Frames(8);
        Assert.True(g.Rig.Click(CellOf(g, spell.Id), UiMouseButton.Right));
        g.Frames(2);
        var examine = Assert.IsType<GameExaminePanel>(g.Screen.PanelHost!.Examine);
        Assert.Null(examine.FormulaAccount); // nothing set by hand: the shell's account
        var page = examine.SpellPage!;
        var formula = SpellFormulaRules.CustomizeForAccount(spell.Formula, spell.FormulaVersion, "test").Where(static c => c != 0).ToList();
        Assert.Equal(formula, page.Components.Select(static c => c.Id));
        Assert.Equal(formula.Count, page.FormulaCount);
        Assert.DoesNotContain(g.Rig.Log.Lines, static l => l.Contains("TODO(spell-examine-account-formula)", StringComparison.Ordinal));

        // SpellExamineUI::UpdateComponents (0x004AC1A0) on a component tracker change (gmExaminationUI::RecvNotice_UpdateSpellComponents 0x004AC3C0): the window stays open while one component is put in the pack.
        var field = examine.Window.GetChildRecursive(GameExaminePanel.SpellFieldId)!;
        var list = Assert.IsAssignableFrom<UiListBox>(field.GetChildRecursive(GameExaminePanel.SpellFormulaListId));
        var cells = list.Items.ToList();
        var bought = formula[0];
        UiElement Mark(int i) => Assert.IsAssignableFrom<UiElement>(cells[i].GetChildRecursive(GameExaminePanel.SpellComponentMissingId));
        Assert.All(Enumerable.Range(0, cells.Count), i => Assert.True(Mark(i).Visible));
        g.Create(Component(0x80000241, WcidOf(bought), "Bought", 3));
        g.Put(0x80000241, Player, 0);
        g.Frames(2);
        Assert.True(examine.IsOpen);
        Assert.All(Enumerable.Range(0, cells.Count), i => Assert.Equal(formula[i] != bought, Mark(i).Visible));
    }

    [RequiresLocalDatsFact]
    public void The_spell_windows_duration_is_the_spell_types_own()
    {
        // CSpellBase::InqDuration through MetaSpell::InqDuration: an enchantment's duration, a portal summon's lifetime (the one body at 11.4186 0x00598C30), -1 for any other type (Spell::InqDuration).
        var log = new RecordingLogSink();
        static string Expected(double seconds) => seconds >= 60.0
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Duration: {(ulong)(seconds / 60.0)} min.")
            : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Duration: {(ulong)seconds} sec.");
        var portal = Table.Spells[157]; // Summon Primary Portal I
        Assert.Equal(DatReaderWriter.Enums.SpellType.PortalSummon, portal.MetaSpellType);
        Assert.Equal(0.0, portal.Duration);
        Assert.True(portal.PortalLifetime > 0.0);
        var enchantment = Table.Spells.Values.First(static s => s.MetaSpellType == DatReaderWriter.Enums.SpellType.Enchantment && s.Duration > 0.0);
        var projectile = Table.Spells.Values.First(static s => s.MetaSpellType == DatReaderWriter.Enums.SpellType.Projectile);
        foreach (var (spell, expected) in new (SpellInfo, string?)[] { (portal, Expected(portal.PortalLifetime)), (enchantment, Expected(enchantment.Duration)), (projectile, null) })
        {
            Assert.Equal(expected, GameExaminePanel.SpellPageOf(spell, 0, null, null, log).Duration);
        }
    }

    [RequiresLocalDatsFact]
    public void The_icon_row_counts_the_formula_and_a_component_the_table_lacks_has_no_line_or_cell()
    {
        // SpellExamineUI::ExamineSpell sizes and centres the list on GetNumSpellComponents before its loop skips a component with no table entry or no icon.
        var log = new RecordingLogSink();
        var info = Table.Spells.Values.First(static s => s.Description.Length > 0);
        SpellComponentInfo Entry(uint id, uint icon) => new(id, "Component " + id, 0, icon, default, 0, 0f, string.Empty, 0f);
        SpellComponentInfo? Lookup(uint id) => id switch { 1 => Entry(1, 0x06001000), 2 => null, 3 => Entry(3, 0), _ => Entry(id, 0x06001004) };
        var page = GameExaminePanel.SpellPageOf(info, 0, [1, 2, 3, 4], Lookup, log);
        Assert.Equal(4, page.FormulaCount);
        Assert.Equal([1u, 4u], page.Components.Select(static c => c.Id));
        Assert.Equal([info.Description, string.Empty, "COMPONENTS:", "     Component 1", "     Component 4"], page.Lines);
    }

    [RequiresLocalDatsFact]
    public void The_spell_windows_focus_is_the_dats_school_map_and_agrees_with_aces_foci()
    {
        // SpellComponentTable::SchoolOfMagic2WCID (0x005BD2C0) reads the same record as the component packs; ACE's foci (GearKit.FociWcids, pinned from the world database) are the same five weenies.
        var maps = ItemEnumMaps.Load(fixture.Dats);
        Assert.Equal(Lifestone.Client.Session.Mage.LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.WarMagic), maps.SchoolFocus(1));
        Assert.Equal(Lifestone.Client.Session.Mage.LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.LifeMagic), maps.SchoolFocus(2));
        Assert.Equal(Lifestone.Client.Session.Mage.LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.ItemEnchantment), maps.SchoolFocus(3));
        Assert.Equal(Lifestone.Client.Session.Mage.LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.CreatureEnchantment), maps.SchoolFocus(4));
        Assert.Equal(Lifestone.Client.Session.Mage.LevelFloor.FocusOf(DatReaderWriter.Enums.MagicSchool.VoidMagic), maps.SchoolFocus(5));
    }

    // SpellExamineUI::ExamineSpell's texts over the dats' SpellTable: the duration in minutes from a minute, the range from the skill with the radar's 75 m cap, the mana per further target.
    [RequiresLocalDatsFact]
    public void The_spell_windows_texts_follow_SpellExamineUI()
    {
        var log = new RecordingLogSink();
        var lasting = Table.Spells.Values.First(static s => s.Duration >= 60.0 && s.ManaMod > 0 && s.BaseRangeMod > 0f);
        var page = GameExaminePanel.SpellPageOf(lasting, 0, null, null, log);
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Duration: {(ulong)(lasting.Duration / 60.0)} min."), page.Duration);
        Assert.EndsWith(string.Create(System.Globalization.CultureInfo.InvariantCulture, $" + {lasting.ManaMod} per target"), page.Mana, StringComparison.Ordinal);
        var range = (lasting.BaseRangeMod * 0) + lasting.BaseRangeConstant;
        Assert.Equal(range == 0f ? null : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Range: {(Math.Min(range, 75.0) / 0.9144).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} yds."), page.Range);
        var far = GameExaminePanel.SpellPageOf(lasting, 100_000, null, null, log);
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Range: {(75.0 / 0.9144).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)} yds."), far.Range); // RADAR_OUTDOOR_RADIUS above 75 m
        Assert.Equal([lasting.Description], page.Lines); // no formula: no components

        var brief = Table.Spells.Values.First(static s => s.Duration is > 0.0 and < 60.0);
        Assert.Equal(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Duration: {(ulong)brief.Duration} sec."), GameExaminePanel.SpellPageOf(brief, 0, null, null, log).Duration);
        Assert.Equal("None", GameExaminePanel.SchoolName(0));
    }

    [RequiresLocalDatsFact]
    public void Delete_asks_retails_question_naming_the_spell_and_yes_removes_it_from_the_book_and_the_list()
    {
        // gmSpellbookUI::DeleteSpell (0x0048C030): a Confirmation naming the spell; DeleteSpellDialogCallback (0x0048BEF0): Yes sends GameAction 0x01A8; ACE's GameEvent 0x01A8 answer takes it out of the book (the stand-in answers as ACE).
        var chosen = Listable().Take(12).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id));
        g.Open();
        g.Frames(8);
        var first = Assert.IsType<UiItem>(g.Book.List.CellAt(1)); // in view
        Assert.True(g.Rig.Click(first));
        g.Frames(2);
        var target = Table.Spells[first.SpellId];
        Assert.Equal(target.Id, g.Book.SelectedSpell);

        Assert.True(g.Rig.Click(DeleteButton(g)));
        g.Frames(2);
        var dialog = Assert.IsType<UiConfirmationDialog>(Assert.Single(g.Rig.Manager.Dialogs.OpenDialogs));
        Assert.Equal(SpellPageRules.DeleteQuestion(target.Name), Assert.IsType<UiTextElement>(dialog.GetChildRecursive(UiDialog.TextElement)).Text);
        Assert.Contains(target.Name, SpellPageRules.DeleteQuestion(target.Name), StringComparison.Ordinal);

        // A second click while the question shows asks nothing more.
        Assert.False(g.Book.DeleteSpell());
        Assert.Single(g.Rig.Manager.Dialogs.OpenDialogs);

        Assert.True(g.Rig.Click(dialog.GetChildRecursive(UiConfirmationDialog.YesButton)!));
        g.Frames(2);
        Assert.Equal(ActionOutcomeKind.Sent, g.Book.LastDeleteAction!.Outcome!.Value.Kind);
        Assert.Equal((Lifestone.Net.Messages.GameActionTypes.RemoveSpell, target.Id, 0), StandInSessions.Server(g.Handler).SpellbookSends[^1]);
        g.Rig.Run(0.5); // the stand-in's answer
        g.Frames(8);
        Assert.False(g.Rig.Session.State.Self.Spellbook.Knows(target.Id));
        Assert.DoesNotContain(target.Id, g.Book.ShownSpells);
        Assert.Equal(0u, g.Book.SelectedSpell); // Lifestone lets go of the removed spell
        Assert.False(g.Book.DeleteSpell()); // nothing selected: nothing asked
        Assert.Empty(g.Rig.Manager.Dialogs.OpenDialogs);
    }

    [RequiresLocalDatsFact]
    public void No_to_the_delete_question_keeps_the_spell_and_sends_nothing()
    {
        var chosen = Listable().Take(8).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id));
        g.Open();
        g.Frames(8);
        var cell = Assert.IsType<UiItem>(g.Book.List.CellAt(0));
        Assert.True(g.Rig.Click(cell));
        g.Frames(2);
        Assert.True(g.Rig.Click(DeleteButton(g)));
        g.Frames(2);
        var dialog = Assert.Single(g.Rig.Manager.Dialogs.OpenDialogs);
        Assert.True(g.Rig.Click(dialog.GetChildRecursive(UiConfirmationDialog.NoButton)!));
        g.Frames(4);
        Assert.Null(g.Book.LastDeleteAction);
        Assert.Empty(StandInSessions.Server(g.Handler).SpellbookSends);
        Assert.True(g.Rig.Session.State.Self.Spellbook.Knows(cell.SpellId));
        Assert.Equal(cell.SpellId, g.Book.SelectedSpell);
    }

    [RequiresLocalDatsFact]
    public void A_selection_a_filter_hides_is_not_asked_about_and_the_rebuilt_list_keeps_its_highlight()
    {
        var chosen = Listable().GroupBy(static s => s.School).SelectMany(static x => x.Take(6)).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id));
        g.Open();
        g.Frames(10);
        var (spell, own, other) = SelectFirstShown(g);

        // Another school's filter off rebuilds the list: the selected spell is still shown and still highlighted (retail's AddSpell highlights nothing).
        Assert.True(g.Rig.Click(other));
        g.Frames(10);
        Assert.True(CellOf(g, spell.Id).IsSelected);

        // Its own school off hides it: Delete asks nothing about a spell no cell shows.
        Assert.True(g.Rig.Click(own));
        g.Frames(10);
        Assert.DoesNotContain(spell.Id, g.Book.ShownSpells);
        Assert.Equal(spell.Id, g.Book.SelectedSpell);
        Assert.False(g.Book.DeleteSpell());
        Assert.Empty(g.Rig.Manager.Dialogs.OpenDialogs);
    }

    /// <summary>Selects the first listed spell by a click; returns it, its school's filter button and another school's that the book also lists.</summary>
    private (SpellInfo Spell, UiButton Own, UiButton Other) SelectFirstShown(Game g)
    {
        var cell = Assert.IsType<UiItem>(g.Book.List.CellAt(0));
        Assert.True(g.Rig.Click(cell));
        g.Frames(2);
        var spell = Table.Spells[cell.SpellId];
        Assert.Equal(spell.Id, g.Book.SelectedSpell);
        static uint BitOf(uint school) => school switch { 4 => 0x1u, 3 => 0x2u, 2 => 0x4u, 1 => 0x8u, _ => 0x2000u };
        var otherSchool = g.Book.ShownSpells.Select(id => (uint)Table.Spells[id].School).First(s => s != (uint)spell.School);
        return (spell, g.Book.ButtonFor(BitOf((uint)spell.School))!, g.Book.ButtonFor(BitOf(otherSchool))!);
    }

    [RequiresLocalDatsFact]
    public void Under_the_retail_flag_the_hidden_selection_is_asked_about_and_a_rebuild_leaves_no_highlight()
    {
        // --retail-spellbook-delete: retail's AddSpell (0x0048BA80) highlights no cell after a rebuild and DeleteSpell asks about the stored id, shown or not, a question per click.
        var chosen = Listable().GroupBy(static s => s.School).SelectMany(static x => x.Take(6)).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id), glitches: UiRetailGlitches.SpellbookDelete);
        g.Open();
        g.Frames(10);
        var (war, own, other) = SelectFirstShown(g);
        Assert.True(g.Rig.Click(other));
        g.Frames(10);
        Assert.False(CellOf(g, war.Id).IsSelected);
        Assert.True(g.Rig.Click(own));
        g.Frames(10);
        Assert.DoesNotContain(war.Id, g.Book.ShownSpells);
        Assert.True(g.Book.DeleteSpell());
        Assert.True(g.Book.DeleteSpell()); // a second question queues behind the first
        g.Frames(2);
        var first = Assert.Single(g.Rig.Manager.Dialogs.OpenDialogs);
        Assert.True(g.Rig.Click(first.GetChildRecursive(UiConfirmationDialog.NoButton)!));
        g.Frames(2);
        var second = Assert.Single(g.Rig.Manager.Dialogs.OpenDialogs);
        Assert.NotSame(first, second);
        Assert.Equal(SpellPageRules.DeleteQuestion(war.Name), Assert.IsType<UiTextElement>(second.GetChildRecursive(UiDialog.TextElement)).Text);
    }

    [RequiresLocalDatsFact]
    public void A_learned_spell_the_filter_hides_is_not_selected_and_under_the_retail_flag_a_shown_one_is_highlighted()
    {
        // gmSpellbookUI::RecvNotice_SpellAdded (0x0048BBB0): SetSelected (0x0048B820, a highlight) only when !IsFilteredOut.
        var listable = Listable();
        var war = listable.Where(static s => (uint)s.School == 1).Take(2).ToList();
        var creature = listable.Where(static s => (uint)s.School == 4).Take(2).ToList();
        foreach (var retail in new[] { false, true })
        {
            using var g = Enter(spells: [war[0].Id, creature[0].Id], filters: 0x3FF7, glitches: retail ? UiRetailGlitches.SpellbookDelete : UiRetailGlitches.None); // war off
            g.Open();
            g.Frames(8);
            g.Learn(war[1].Id);
            g.Frames(8);
            Assert.Equal(0u, g.Book.SelectedSpell);
            Assert.DoesNotContain(war[1].Id, g.Book.ShownSpells);

            g.Learn(creature[1].Id);
            g.Frames(8);
            Assert.Equal(creature[1].Id, g.Book.SelectedSpell);
            Assert.True(CellOf(g, creature[1].Id).IsSelected);
            Assert.False(CellOf(g, creature[0].Id).IsSelected);
        }
    }

    [RequiresLocalDatsFact]
    public void A_spell_bar_change_does_not_rebuild_the_book_and_under_the_retail_flag_a_clicked_highlight_survives_it()
    {
        // Retail rebuilds the list only in UpdateFromPlayerDesc (0x0048BDD0: a description, a removal, a filter click) and adds in RecvNotice_SpellAdded; a favourite or a buy rate is not the book's.
        var chosen = Listable().Take(10).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id), glitches: UiRetailGlitches.SpellbookDelete);
        g.Open();
        g.Frames(8);
        var cell = Assert.IsType<UiItem>(g.Book.List.CellAt(1));
        Assert.True(g.Rig.Click(cell));
        g.Frames(2);
        Assert.True(cell.IsSelected);
        var plans = g.Book.Plans;
        g.Rig.Session.Actions.AddSpellFavorite(cell.SpellId, 0, 0, ActionSource.Ui);
        g.Rig.Session.Actions.SetDesiredComponentLevel(WcidOf(1), 25, ActionSource.Ui);
        g.Frames(4);
        Assert.Equal(plans, g.Book.Plans);
        Assert.True(cell.IsSelected);
    }

    [RequiresLocalDatsFact]
    public void Two_filter_clicks_before_the_first_send_lands_keep_both_bits()
    {
        // UpdateFilter (0x0048B8C0) stores the word in the player module before it sends, so the second click reads the first click's word; here the first send waits for the next pump.
        var chosen = Listable().GroupBy(static s => s.School).SelectMany(static x => x.Take(4)).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id), filters: 0x3FFF);
        g.Open();
        g.Frames(8);
        var book = g.Book;
        book.ButtonFor(0x8)!.SetState(UiStateIds.Normal);
        book.FilterClicked(WarButton);
        Assert.Equal(0x3FFFu, g.Rig.Session.State.Self.Spellbook.Filters); // queued: the book takes it at the send
        book.ButtonFor(0x1)!.SetState(UiStateIds.Normal);
        book.FilterClicked(CreatureButton);
        g.Frames(10);
        Assert.Equal(0x3FF6u, g.Rig.Session.State.Self.Spellbook.Filters);
        Assert.Equal(0x3FF6u, book.Filters);
        Assert.Equal((Lifestone.Net.Messages.GameActionTypes.SpellbookFilter, 0x3FF6u, 0), StandInSessions.Server(g.Handler).SpellbookSends[^1]);
        Assert.Equal(ExpectedOrder(chosen, 0x3FF6), [.. book.ShownSpells]);
        Assert.Equal(UiStateIds.Normal, book.ButtonFor(0x8)!.State);
    }

    [RequiresLocalDatsFact]
    public void A_right_press_selects_a_spell_and_a_double_click_offers_it_to_the_spell_bar()
    {
        var chosen = Listable().Take(10).ToList();
        using var g = Enter(spells: chosen.Select(static s => s.Id));
        var offered = new List<uint>();
        g.Book.AddToSpellBar = offered.Add;
        g.Open();
        g.Frames(8);
        var pressed = Assert.IsType<UiItem>(g.Book.List.CellAt(1)); // in view
        g.Rig.Click(pressed, UiMouseButton.Right);
        g.Frames(2);
        Assert.Equal(pressed.SpellId, g.Book.SelectedSpell); // ListenToElementMessage param 8: the right press selects too
        Assert.Empty(offered);

        var activated = Assert.IsType<UiItem>(g.Book.List.CellAt(2));
        var box = activated.ScreenBox;
        g.Rig.Run(1.0); // apart from the right press: no double click across buttons
        g.Rig.Manager.Input.MouseMove((box.X0 + box.X1) / 2, (box.Y0 + box.Y1) / 2);
        g.Rig.Manager.Input.MouseButton(UiMouseButton.Left, down: true, doubleClick: true);
        g.Rig.Manager.Input.MouseButton(UiMouseButton.Left, down: false);
        g.Frames(2);
        Assert.Equal([activated.SpellId], offered); // param 10: SendNotice_AddSpellShortcut
        Assert.Equal(activated.SpellId, g.Book.SelectedSpell);
    }

    [RequiresLocalDatsFact]
    public void Nothing_is_listed_before_the_description_and_a_closed_page_does_nothing()
    {
        using var g = Enter(describe: false);
        g.Open();
        g.Frames(4);
        Assert.Empty(g.Book.ShownSpells);
        Assert.False(g.Book.AwaitingSpellTable);
        g.Close();
        var plans = g.Book.Plans;
        g.Frames(10);
        Assert.Equal(plans, g.Book.Plans);
    }

    // ------------------------------------------------------------------ the components

    [RequiresLocalDatsFact]
    public void The_components_tab_lists_the_packs_components_by_category_with_summed_counts_and_the_desired_amounts()
    {
        var scarab = WcidOf(1);
        var herb = WcidOf(7);
        var taper = WcidOf(63);
        uint[] guids = [0x80000201, 0x80000202, 0x80000203, 0x80000204];
        using var g = Enter(desired: [new DesiredComponentDesc(scarab, 50), new DesiredComponentDesc(taper, 200)], packed: guids);
        g.Create(Component(guids[0], scarab, "Lead Scarab", 30));
        g.Create(Component(guids[1], scarab, "Lead Scarab", 12));
        g.Create(Component(guids[2], herb, "Hyssop", 5));
        g.Create(Component(guids[3], taper, "Red Taper", 100));
        g.Frames(2);
        g.Open();
        Assert.True(g.Panel.OpenTab(ComponentsTab));
        g.Frames(14);
        var page = g.Components;
        Assert.False(page.IsBuilding);
        var rows = page.Rows.ToList();
        Assert.Equal(
            [(true, 0, 0u), (false, 0, scarab), (true, 1, 0u), (false, 1, herb), (true, 5, 0u), (false, 5, taper)],
            rows.Select(static r => (r.IsTitle, r.Category, r.Wcid)).ToList());
        Assert.All(rows.Where(static r => r.IsTitle), r => Assert.False(string.IsNullOrEmpty(r.Name)));
        output.WriteLine("titles: " + string.Join(" | ", rows.Where(static r => r.IsTitle).Select(static r => r.Name)));
        var scarabRow = rows.Single(r => r.Wcid == scarab);
        Assert.Equal(("Lead Scarab", "42", "50"), (scarabRow.Name, scarabRow.Count, scarabRow.BuyRate)); // 30 + 12 in one row
        var herbRow = rows.Single(r => r.Wcid == herb);
        Assert.Equal(("Hyssop", "5", "0"), (herbRow.Name, herbRow.Count, herbRow.BuyRate));
        var taperRow = rows.Single(r => r.Wcid == taper);
        Assert.Equal(("Red Taper", "100", "200"), (taperRow.Name, taperRow.Count, taperRow.BuyRate));
    }

    [RequiresLocalDatsFact]
    public void A_row_draws_the_SpellComponentTables_icon_through_the_session_and_logs_no_TODO()
    {
        // M4 4.1 fix (review R9): GameSession implements ISpellComponentIcons (the table is loaded where the stat tables are), so gmSpellComponentUI::MakeIcon (0x0048A250) draws the table's icon and not the pack object's.
        var herb = WcidOf(7);
        using var g = Enter(packed: [0x80000221, 0x80000222]);
        g.Create(Component(0x80000221, herb, "Hyssop", 5, icon: 0x060011D7));
        g.Create(Component(0x80000222, WcidOf(8), "Mandrake", 3, icon: 0x060011D8));
        g.Frames(2);
        g.Open();
        Assert.True(g.Panel.OpenTab(ComponentsTab));
        g.Frames(14);
        var first = g.Components.Rows.First(static r => !r.IsTitle);
        Lifestone.Client.Session.Contracts.SpellPageData.CategoryOf(first.Wcid, out var componentId, out var known);
        Assert.True(known);
        var expected = Lifestone.Data.Magic.SpellComponentTableData.Load(fixture.Dats).Components[componentId].IconId;
        Assert.NotEqual(0u, expected);
        Assert.NotEqual(0x060011D7u, expected); // the table's icon, not the pack object's
        var icon = g.Screen.Root!.GetChildRecursive(GameComponentsPage.RowIconId);
        Assert.NotNull(icon);
        Assert.Equal(UiImageLookup.Ready, g.Rig.Manager.SpellIcons.TryGetComponent(expected, out var picture));
        Assert.Same(picture, icon!.GeneratedImage); // MakeIcon over CompositeSpellComponentIcon (0x005684C0): the table's icon with its white made black (M5 D147)
        Assert.Equal(UiBlitMode.ThreeChannelAlpha, icon.Image.Mode);
        Assert.DoesNotContain(Enumerable.Range(0, 1024), p => picture!.Pixels[p * 4] == 255 && picture.Pixels[(p * 4) + 1] == 255 && picture.Pixels[(p * 4) + 2] == 255 && picture.Pixels[(p * 4) + 3] == 255);
        Assert.DoesNotContain(g.Rig.Log.Entries, static e => e.Message.Contains("TODO(m3-component-icon)", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void The_components_follow_the_pack_live_a_count_rewrites_its_text_and_a_new_class_builds_the_rows_again()
    {
        var herb = WcidOf(7);
        var powder = WcidOf(25);
        using var g = Enter(packed: [0x80000211]);
        g.Create(Component(0x80000211, herb, "Hyssop", 5));
        g.Frames(2);
        g.Open();
        Assert.True(g.Panel.OpenTab(ComponentsTab));
        g.Frames(10);
        var page = g.Components;
        Assert.Equal([(true, 1, 0u), (false, 1, herb)], page.Rows.Select(static r => (r.IsTitle, r.Category, r.Wcid)).ToList());
        var rebuilds = page.Rebuilds;
        var redraws = page.Redraws;

        // Another stack of the same herb: the count changes, the rows do not.
        g.Create(Component(0x80000212, herb, "Hyssop", 4));
        g.Put(0x80000212, Player, 1);
        g.Frames(4);
        Assert.True(page.Redraws > redraws);
        Assert.Equal(rebuilds, page.Rebuilds);
        Assert.Equal("9", page.Rows.Single(static r => !r.IsTitle).Count);

        // A powder: a new category and a new row.
        g.Create(Component(0x80000213, powder, "Powdered Agate", 7));
        g.Put(0x80000213, Player, 2);
        g.Frames(8);
        Assert.Equal(rebuilds + 1, page.Rebuilds);
        Assert.Equal([(true, 1, 0u), (false, 1, herb), (true, 2, 0u), (false, 2, powder)], page.Rows.Select(static r => (r.IsTitle, r.Category, r.Wcid)).ToList());
        Assert.Equal("7", page.Rows.Single(r => r.Wcid == powder).Count);

        // A closed page redraws nothing.
        g.Close();
        var closed = page.Redraws;
        g.Create(Component(0x80000214, herb, "Hyssop", 1));
        g.Put(0x80000214, Player, 3);
        g.Frames(6);
        Assert.Equal(closed, page.Redraws);
        Assert.Equal("9", page.Rows.Single(r => r.Wcid == herb).Count); // still the old count: drawn when it shows again
    }

    private (Game G, UiTextElement Box, uint Wcid) BuyRateRig(int desired, UiRetailGlitches glitches = UiRetailGlitches.None, bool world = true)
    {
        var scarab = WcidOf(1);
        var g = Enter(desired: [new DesiredComponentDesc(scarab, desired)], packed: [0x80000221], glitches: glitches, world: world);
        g.Create(Component(0x80000221, scarab, "Lead Scarab", 3));
        g.Frames(2);
        g.Open();
        Assert.True(g.Panel.OpenTab(ComponentsTab));
        g.Frames(10);
        var row = Assert.IsAssignableFrom<UiElement>(g.Components.RowOf(scarab));
        return (g, Assert.IsType<UiTextElement>(row.GetChildRecursive(GameComponentsPage.RowBuyRateId)), scarab);
    }

    [RequiresLocalDatsFact]
    public void A_typed_buy_rate_is_sent_on_every_focus_loss_and_the_book_keeps_it()
    {
        // gmSpellComponentUI::ListenToElementMessage (0x0048A700): a number 0 to 5000 sends GameAction 0x0224 (changed or not) and PlayerModule::SetDesiredCompLevel stores it.
        var (g, box, scarab) = BuyRateRig(50);
        using var _ = g;
        Assert.Equal("50", box.Text);
        // UpdateComponents (0x0048ABF0) puts NumberInputFilter (0x00466520, isdigit) on the box: a letter, a sign or a space cannot be typed.
        var filter = Assert.IsType<Func<char, bool>>(box.Filter);
        Assert.True(filter('7'));
        Assert.False(filter('x') || filter('-') || filter('+') || filter(' '));
        var sends = StandInSessions.Server(g.Handler).SpellbookSends;
        box.SetText("75");
        Assert.True(g.Components.BuyRateEdited(scarab, box.Text));
        g.Frames(2);
        Assert.Equal("75", box.Text);
        Assert.Equal(75, g.Rig.Session.State.Self.Spellbook.DesiredComponentAmount(scarab));
        Assert.Equal((Lifestone.Net.Messages.GameActionTypes.SetDesiredComponentLevel, scarab, 75), sends[^1]);
        Assert.Empty(g.Rig.Manager.Dialogs.OpenDialogs); // no NotInM3 any more

        Assert.True(g.Components.BuyRateEdited(scarab, "75")); // unchanged: retail sends again
        g.Frames(2);
        Assert.Equal(2, sends.Count);

        box.SetText("0");
        Assert.True(g.Components.BuyRateEdited(scarab, box.Text));
        g.Frames(2);
        Assert.Equal("0", box.Text);
        Assert.Equal((Lifestone.Net.Messages.GameActionTypes.SetDesiredComponentLevel, scarab, 0), sends[^1]);
        Assert.Equal(0, g.Rig.Session.State.Self.Spellbook.DesiredComponentAmount(scarab)); // 0 removes the row, as ACE does
    }

    [RequiresLocalDatsTheory]
    [InlineData("5001")]
    [InlineData("-1")]
    [InlineData("99999999999")]
    public void A_buy_rate_outside_0_to_5000_puts_the_kept_amount_back_and_sends_nothing(string typed)
    {
        var (g, box, scarab) = BuyRateRig(50);
        using var _ = g;
        box.SetText(typed);
        Assert.False(g.Components.BuyRateEdited(scarab, typed));
        Assert.Equal("50", box.Text);
        Assert.Empty(StandInSessions.Server(g.Handler).SpellbookSends);
        Assert.Equal(50, g.Rig.Session.State.Self.Spellbook.DesiredComponentAmount(scarab));
    }

    [RequiresLocalDatsFact]
    public void A_leading_zero_reads_decimal_by_default_and_octal_under_the_retail_flag()
    {
        var (g, box, scarab) = BuyRateRig(50);
        using (g)
        {
            box.SetText("050");
            Assert.True(g.Components.BuyRateEdited(scarab, "050"));
            g.Frames(2);
            Assert.Equal(50, StandInSessions.Server(g.Handler).SpellbookSends[^1].Second);
            Assert.Equal("50", box.Text);
        }

        var (r, rbox, rscarab) = BuyRateRig(50, UiRetailGlitches.BuyRateParse);
        using (r)
        {
            rbox.SetText("050");
            Assert.True(r.Components.BuyRateEdited(rscarab, "050"));
            r.Frames(2);
            Assert.Equal(40, StandInSessions.Server(r.Handler).SpellbookSends[^1].Second); // wcstol base 0: octal
            Assert.Equal("050", rbox.Text); // retail leaves the typed text
        }
    }

    [RequiresLocalDatsFact]
    public void A_refused_buy_rate_outside_the_world_puts_the_kept_amount_back()
    {
        var (g, box, scarab) = BuyRateRig(50, world: false);
        using var _ = g;
        box.SetText("60");
        Assert.False(g.Components.BuyRateEdited(scarab, "60"));
        Assert.Equal(ActionOutcomeKind.Refused, g.Components.LastBuyRateAction!.Outcome!.Value.Kind);
        Assert.Equal("50", box.Text);
        Assert.Contains(g.Rig.Log.Lines, static l => l.Contains("the buy rate was refused", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void A_buy_rate_outside_0_to_5000_shows_as_0_and_an_empty_pack_lists_nothing()
    {
        var scarab = WcidOf(1);
        using var g = Enter(desired: [new DesiredComponentDesc(scarab, 9000)], packed: [0x80000231]);
        g.Create(Component(0x80000231, scarab, "Lead Scarab", 3));
        g.Frames(2);
        g.Open();
        Assert.True(g.Panel.OpenTab(ComponentsTab));
        g.Frames(10);
        Assert.Equal("0", g.Components.Rows.Single(static r => !r.IsTitle).BuyRate);

        // UpdateBuyRates (0x0048A310) repairs the stored level: one send of 0, once per description, however often the page redraws.
        var sends = StandInSessions.Server(g.Handler).SpellbookSends;
        Assert.Equal([(Lifestone.Net.Messages.GameActionTypes.SetDesiredComponentLevel, scarab, 0)], sends);
        g.Components.Refresh();
        g.Frames(4);
        Assert.Single(sends);

        using var empty = Enter();
        empty.Open();
        Assert.True(empty.Panel.OpenTab(ComponentsTab));
        empty.Frames(6);
        Assert.Empty(empty.Components.Rows);
    }

    [RequiresLocalDatsFact]
    [Trait("Tier", "Timing")] // m5-spellpage-timing-flake, m4-timing-tier-candidates: an 8 ms wall-clock bound (45 ms twice under load)
    public void The_controllers_are_built_in_staged_units_under_8_ms()
    {
        var sw = Stopwatch.StartNew();
        using var g = Enter(describe: false);
        output.WriteLine($"shell with both controllers entered in {sw.ElapsedMilliseconds} ms");
        Assert.Equal(PanelPageKind.Built, g.Host.KindOf(13));

        // A controller's construction alone: finds its elements, subscribes, builds no cell and no row.
        var context = g.Screen.PanelControllers!.Context;
        var samples = new double[8];
        for (var i = 0; i < samples.Length; i++)
        {
            var one = Stopwatch.StartNew();
            using var book = GameSpellbookPage.Create(context, g.Host);
            using var components = GameComponentsPage.Create(context, g.Host);
            samples[i] = one.Elapsed.TotalMilliseconds;
            Assert.NotNull(book);
            Assert.NotNull(components);
        }

        output.WriteLine($"both controllers constructed: {string.Join(", ", samples.Select(static s => s.ToString("0.00")))} ms");
        Assert.True(samples.Skip(1).Max() < 8.0);
    }
}
