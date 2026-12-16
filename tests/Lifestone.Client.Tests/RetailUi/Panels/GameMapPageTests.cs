using System.Collections.Immutable;
using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.Screens;
using Lifestone.Data.Animation;
using Lifestone.Data.Tests;
using Lifestone.Data.Ui;
using Lifestone.Data.World;
using Lifestone.Data.World.Sky;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The map page over the real layout (<see cref="GameMapPage"/>; docs/retail-ui.md section 23.15), through the shell the game builds (the seam <c>GamePanels.F1.cs</c>): the page is built and opens on its map
/// tab, the coordinates and the player marker follow the body outside and clear inside, the date line, the five-second update while shown, the house marker, the town notes made from the map's tooltip
/// template (made-up rows: the real ones come from the user's exe, <see cref="The_users_exe_holds_53_town_notes_on_the_map_and_one_is_where_the_markers_put_Holtburg"/>). The house tab is <see cref="GameHouseTabTests"/>'.
/// </summary>
public sealed class GameMapPageTests(DatSetFixture fixture) : IClassFixture<DatSetFixture>
{
    /// <summary>Three made-up notes (not retail's rows).</summary>
    private static readonly MapNote[] MadeUpNotes = [new(10, 20, 5, 6, "First Place"), new(100, 120, 9, 8, "Second Place"), new(200, 40, 7, 7, "Third Place")];

    /// <summary>The longest a test waits, in real time, for the notes' read: it takes milliseconds, so the bound only decides when a read that never finishes is reported.</summary>
    private static readonly TimeSpan NotesReadBound = TimeSpan.FromSeconds(120);

    private sealed class Map(LoginRig rig, GamePlayScreen screen) : IDisposable
    {
        public LoginRig Rig { get; } = rig;

        public GamePlayScreen Screen { get; } = screen;

        public CellFrame? Player { get; set; }

        public GameMapPage Page => Assert.Single(Screen.PanelControllers!.ControllersOf(GameMapPage.Page).OfType<GameMapPage>());

        public UiPanel Panel => Assert.IsType<UiPanel>(Screen.PanelHost!.ElementFor(GameMapPage.Page));

        public void Dispose() => Rig.Dispose();

        public void Open()
        {
            Assert.True(Screen.PanelHost!.Toggle(GameMapPage.Page));
            Rig.Frame();
            Assert.True(Panel.IsShown);
        }

        public void Close()
        {
            Assert.True(Screen.PanelHost!.Toggle(GameMapPage.Page));
            Rig.Frame();
            Assert.False(Panel.IsShown);
        }
    }

    private Map Enter(Func<RetailMapNotes>? notes = null)
    {
        var rig = new LoginRig(fixture, liveGame: true, mapNotes: notes);
        rig.Run(2.5);
        rig.Flow.QueueUIMode(Lifestone.Client.RetailUi.Flow.UiModes.GamePlay);
        rig.Frame();
        var screen = Assert.IsType<GamePlayScreen>(rig.Flow.CurrentScreen);
        Assert.True(rig.RunUntil(() => screen.PanelControllers?.ControllersOf(GameMapPage.Page).OfType<GameMapPage>().Any() == true, 5), "the map page was not built");
        var map = new Map(rig, screen);
        screen.RadarUi!.PlayerProvider = () => map.Player; // the host's live body (PlayMode wires the radar's provider); the map reads it through the radar
        return map;
    }

    private static CellFrame At(uint cell, float x, float y) => new(cell, new AcFrame(new Vector3(x, y, 0), Quaternion.Identity));

    [RequiresLocalDatsFact]
    public void The_map_page_is_built_and_opens_on_its_map_tab_with_no_not_in_m3_dialog()
    {
        using var map = Enter();
        Assert.Equal(PanelPageKind.Built, map.Screen.PanelHost!.KindOf(GameMapPage.Page));
        map.Open();
        Assert.True(map.Panel.GetChildRecursive(GameMapPage.MapTabPageId)!.IsShown);
        Assert.False(map.Panel.GetChildRecursive(GameMapPage.HouseTabPageId)!.IsShown);
        Assert.NotNull(map.Page.Map);
        Assert.DoesNotContain(map.Rig.Log.Lines, static l => l.Contains("Not in Lifestone", StringComparison.Ordinal) && l.Contains("Map", StringComparison.Ordinal));
    }

    [RequiresLocalDatsFact]
    public void Outside_the_coordinates_and_the_player_marker_follow_the_body_and_inside_they_clear()
    {
        using var map = Enter();
        var cell = LandDefs.LandCoordToCellId(1355, 1440); // 33.6E, 42.1N by (lcoord - 1024) x 0.1 + 0.5
        map.Player = At(cell, 12, 12);
        map.Open();
        var page = map.Page;
        JournalRules.TryGetMapLocation(cell, out var eastWest, out var northSouth);
        Assert.Equal(MapCoordinateText.Format(eastWest, northSouth), page.CoordinateText);
        Assert.Equal("42.1N, 33.6E", page.CoordinateText);
        var marker = Assert.IsAssignableFrom<Lifestone.Client.RetailUi.Core.UiElement>(page.PlayerMarker);
        Assert.True(marker.IsShown);
        var (x0, x1, y0, y1) = page.MarkerArea;
        Assert.Equal(MapRules.MarkerPosition(x0, x1, y0, y1, marker.Box.Width, marker.Box.Height, eastWest, northSouth), (marker.Box.X0, marker.Box.Y0));
        Assert.True(x1 > x0 && y1 > y0, $"the marker area {x0}..{x1} x {y0}..{y1} is read from the map's properties");

        map.Player = At(0x7F7F0105, 12, 12); // an EnvCell
        page.Update();
        Assert.Equal(string.Empty, page.CoordinateText);
        Assert.False(marker.IsShown);
    }

    [RequiresLocalDatsFact]
    public void The_date_line_is_the_providers_and_updates_every_five_seconds_while_shown_only()
    {
        using var map = Enter();
        map.Player = At(LandDefs.LandCoordToCellId(1024, 1024), 1, 1);
        map.Open();
        var page = map.Page;
        Assert.Equal("Date:  \nTime:  ", page.DateTimeText); // no provider yet: retail's blank date
        var date = new DerethDate(0, 10, 0, 0, "Season", 1, 0, "Hour", false, 0, 0, 0, 0, 0, "Season 1, 10 P.Y.", "Hour");
        page.DateProvider = () => date;
        var before = page.Updates;
        map.Rig.Run(4.0);
        Assert.Equal(before, page.Updates); // not yet five seconds since the show
        map.Rig.Run(1.5);
        Assert.Equal(before + 1, page.Updates);
        Assert.Equal("Date: Season 1, 10 P.Y.\nTime: Hour", page.DateTimeText);

        map.Close();
        var hidden = page.Updates;
        map.Rig.Run(11.0);
        Assert.Equal(hidden, page.Updates); // a hidden tab is not updated
        map.Open();
        Assert.Equal(hidden + 1, page.Updates); // the show updates at once
    }

    [RequiresLocalDatsFact]
    public void The_house_marker_shows_for_an_owned_house_and_not_for_an_apartment_or_none()
    {
        using var map = Enter();
        map.Player = At(LandDefs.LandCoordToCellId(1024, 1024), 1, 1);
        map.Open();
        var page = map.Page;
        var marker = Assert.IsAssignableFrom<Lifestone.Client.RetailUi.Core.UiElement>(page.HouseMarker);
        Assert.False(marker.IsShown);

        var villa = new AcPosition(LandDefs.LandCoordToCellId(1300, 1400), new Vector3((1300 % 8 * 24) + 10, (1400 % 8 * 24) + 10, 0), Quaternion.Identity); // the origin is landblock-local: inside lcoord 1300, 1400
        map.Rig.Session.State.House = new OwnedHouse(new HouseDataMsg(1, 1, (uint)HouseType.Villa, false, ImmutableArray<HousePayment>.Empty, ImmutableArray<HousePayment>.Empty, villa), 0);
        page.Update();
        Assert.True(marker.IsShown);
        var (x0, x1, y0, y1) = page.MarkerArea;
        Assert.Equal(MapRules.MarkerPosition(x0, x1, y0, y1, marker.Box.Width, marker.Box.Height, ((1300 - 1024) * 0.1) + 0.5, ((1400 - 1024) * 0.1) + 0.5), (marker.Box.X0, marker.Box.Y0));

        map.Rig.Session.State.House = new OwnedHouse(new HouseDataMsg(0, 1, (uint)HouseType.Apartment, false, ImmutableArray<HousePayment>.Empty, ImmutableArray<HousePayment>.Empty, villa), 0);
        page.Update();
        Assert.False(marker.IsShown);
    }

    [RequiresLocalDatsFact]
    public void Each_note_is_the_maps_tooltip_template_at_its_box_with_its_name_as_the_tooltip()
    {
        using var map = Enter(() => RetailMapNotesFor(MadeUpNotes));
        map.Player = At(LandDefs.LandCoordToCellId(1024, 1024), 1, 1);
        map.Open();

        // The read runs on a thread of its own, which a loaded machine may start late (the frames alone failed it once): wait for it in real time, then let the frames add the notes.
        Assert.True(SpinWait.SpinUntil(() => map.Page.NotesSettled, NotesReadBound), $"the notes' read did not finish in {NotesReadBound.TotalSeconds:0} s");
        Assert.True(map.Rig.RunUntil(() => map.Page.Notes.Count == MadeUpNotes.Length, 5), "the notes were not made");
        var page = map.Page;
        for (var i = 0; i < MadeUpNotes.Length; i++)
        {
            var note = page.Notes[i];
            Assert.Same(page.Map, note.Parent);
            Assert.Equal((MadeUpNotes[i].X, MadeUpNotes[i].Y, MadeUpNotes[i].Width, MadeUpNotes[i].Height), (note.Box.X0, note.Box.Y0, note.Box.Width, note.Box.Height));
            Assert.Equal(MadeUpNotes[i].Name, note.TooltipText?.Literal);
        }
    }

    [RequiresLocalDatsFact]
    public void The_notes_read_runs_on_a_thread_of_its_own_and_never_on_the_thread_pool()
    {
        // A read queued on the thread pool waits as long as the pool is busy.
        (bool OnPool, string? Name)? ranOn = null;
        using var map = Enter(() =>
        {
            ranOn = (Thread.CurrentThread.IsThreadPoolThread, Thread.CurrentThread.Name);
            return RetailMapNotesFor(MadeUpNotes);
        });
        Assert.True(SpinWait.SpinUntil(() => map.Page.NotesSettled, NotesReadBound), $"the notes' read did not finish in {NotesReadBound.TotalSeconds:0} s");
        Assert.Equal((false, "lifestone-map-notes"), ranOn);
    }

    [RequiresLocalDatsFact]
    public void Without_the_exe_the_map_has_no_notes_and_says_so_once()
    {
        using var map = Enter(notes: null);
        map.Open();
        Assert.Empty(map.Page.Notes);
        Assert.Single(map.Rig.Log.Lines, static l => l.Contains("TODO(map-town-notes)", StringComparison.Ordinal));
    }

    /// <summary>
    /// The real table, read from the user's own <c>acclient.exe</c> beside the dats when it is there (only counts, bounds and one name are checked; no row is written here). Without the exe the reader must
    /// say it is missing.
    /// </summary>
    [RequiresLocalDatsFact]
    public void The_users_exe_holds_53_town_notes_on_the_map_and_one_is_where_the_markers_put_Holtburg()
    {
        var exe = Path.Combine(fixture.Dats.Directory, RetailMapNotes.ExeFileName);
        var read = RetailMapNotes.Read(exe);
        if (!File.Exists(exe))
        {
            Assert.Contains("no acclient.exe", read.Problem, StringComparison.Ordinal);
            return;
        }

        Assert.Null(read.Problem);
        Assert.Equal(RetailMapNotes.RowCount, read.Notes.Count);
        Assert.Equal(read.Notes.Count, read.Notes.Select(static n => n.Name).Distinct(StringComparer.Ordinal).Count());

        // Every note inside the map button, and Holtburg's note near the place the player marker takes for a cell in Holtburg: landblock 0xA9B4, whose buildings InteriorLocations names as Holtburg's shop and
        // smithy (LandBlockInfo 0xA9B4). "Near" is within one marker size of the note's box: a test bound, not a game number.
        using var map = Enter(() => read);
        map.Open();
        var page = map.Page;
        var mapBox = Assert.IsAssignableFrom<Lifestone.Client.RetailUi.Core.UiElement>(page.Map).Box;
        Assert.All(read.Notes, n => Assert.True(n.X + n.Width <= mapBox.Width && n.Y + n.Height <= mapBox.Height, $"{n.Name} at {n.X},{n.Y} {n.Width}x{n.Height} is off the {mapBox.Width}x{mapBox.Height} map"));
        var holtburg = Assert.Single(read.Notes, static n => n.Name == "Holtburg");
        var middle = 0xA9B40001u;
        var local = new Vector3(96, 96, 0);
        Assert.True(LandDefs.AdjustToOutside(ref middle, ref local)); // the cell in the middle of landblock 0xA9B4
        map.Player = At(middle, local.X, local.Y);
        page.Update();
        var marker = page.PlayerMarker!.Box;
        var (cx, cy) = (marker.X0 + (marker.Width / 2), marker.Y0 + (marker.Height / 2));
        Assert.True(cx >= holtburg.X - marker.Width && cx <= holtburg.X + holtburg.Width + marker.Width && cy >= holtburg.Y - marker.Height && cy <= holtburg.Y + holtburg.Height + marker.Height,
            $"the player marker's centre {cx},{cy} for landblock 0xA9B4 is not near Holtburg's note {holtburg.X},{holtburg.Y} {holtburg.Width}x{holtburg.Height}");
    }

    private static RetailMapNotes RetailMapNotesFor(IReadOnlyList<MapNote> notes) => RetailMapNotes.From(notes);
}
