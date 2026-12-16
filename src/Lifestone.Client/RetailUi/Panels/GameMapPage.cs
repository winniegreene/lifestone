using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Scheduling;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;
using Lifestone.Data.World;
using Lifestone.Data.World.Sky;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The map tab of the map page (panel 16; <c>gmMapUI</c>, class 0x10000026, tab page 0x100001F6; 11.6096 0x004A1BA0 to 0x004A2680; docs/retail-ui.md section 23.15): the dats' picture of Dereth with a
/// marker where the player stands and one where the player's house is, the date and time of Dereth above it and the player's map coordinates below it, and a note on each town whose tooltip names it.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x004A1FA0): the date and time text 0x100001EB, the coordinates text 0x100001EF, the player marker 0x100001ED and the house marker 0x100001EE inside the map button 0x100001EC,
/// whose integer properties 0x1000004E, 0x1000004F, 0x10000050 and 0x10000051 are the marker area's x0, x1, y0 and y1. Each town note is an instance of the map's tooltip template (the map's enum property 0x47,
/// element 0x100001F0, of the layout in its property 0x48, 0x21000026), moved to the row's box, sized to it and given the row's name as its tooltip (<c>AddMapNote</c> 0x004A1EE0). The rows come from the user's
/// own <c>acclient.exe</c> (<see cref="RetailMapNotes"/>): read on a thread of its own (<see cref="LowPriorityWork"/>) when the controller is made, the notes are added in <see cref="Step"/> once it has finished.</para>
/// <para><b>Updates</b> (<c>Update</c> 0x004A21E0): each time the tab shows (its own visibility message) and every <see cref="UpdateSeconds"/> while it shows (<c>ListenToGlobalMessage</c> 0x004A2650 on the
/// frame message). The date text is rewritten only when it changed. Outside (<see cref="MapRules.IsOutside"/> of the body the screen draws) the coordinates text is <see cref="MapCoordinateText"/> of the
/// player's cell (<c>CPlayerSystem::InqPlayerCoords</c> 0x00560E00, <see cref="JournalRules.TryGetMapLocation"/>) and the player marker goes to that point; inside, the text is empty and the marker hides. The
/// house marker follows <see cref="MapRules.HouseMarker"/> over the session's owned house (<c>RecvNotice_UpdateHouseData</c> 0x004A1BA0 keeps no apartment; <c>RecvNotice_FailedHouseTransaction</c> 0x004A1BD0
/// clears it).</para>
/// <para><b>Not built.</b> The map's click teleports a PSR (an administrator) to the cell clicked (<c>ListenToElementMessage</c> 0x004A2680); a player's click does nothing, and Lifestone builds no admin
/// tools. The house tab (<c>gmHouseUI</c>, class 0x10000025, tab page 0x100001F7) is <see cref="GameHouseTab"/>'s.</para>
/// </remarks>
public sealed class GameMapPage : IGamePanel, IUiElementListener, IDisposable
{
    /// <summary>The panel id of the map page.</summary>
    public const uint Page = 16;

    /// <summary>The class id of <c>gmMapUI</c>.</summary>
    public const uint ClassId = 0x10000026;

    /// <summary>The class id of <c>gmHouseUI</c>, the page's second tab.</summary>
    public const uint HouseClassId = 0x10000025;

    /// <summary>The map tab's page element (class <c>gmMapUI</c>).</summary>
    public const uint MapTabPageId = 0x100001F6;

    /// <summary>The house tab's page element (class <c>gmHouseUI</c>).</summary>
    public const uint HouseTabPageId = 0x100001F7;

    /// <summary>The map tab's header.</summary>
    public const uint MapTabId = 0x100001F3;

    /// <summary>The house tab's header.</summary>
    public const uint HouseTabId = 0x100001F4;

    /// <summary>The date and time text.</summary>
    public const uint DateTimeTextId = 0x100001EB;

    /// <summary>The map button: the picture, the markers and the notes.</summary>
    public const uint MapId = 0x100001EC;

    /// <summary>The player marker, a child of the map.</summary>
    public const uint PlayerMarkerId = 0x100001ED;

    /// <summary>The house marker, a child of the map.</summary>
    public const uint HouseMarkerId = 0x100001EE;

    /// <summary>The coordinates text.</summary>
    public const uint CoordinateTextId = 0x100001EF;

    /// <summary>The map's integer property: the marker area's first column.</summary>
    public const uint MarkerAreaX0Property = 0x1000004E;

    /// <summary>The map's integer property: the marker area's last column.</summary>
    public const uint MarkerAreaX1Property = 0x1000004F;

    /// <summary>The map's integer property: the marker area's first row.</summary>
    public const uint MarkerAreaY0Property = 0x10000050;

    /// <summary>The map's integer property: the marker area's last row.</summary>
    public const uint MarkerAreaY1Property = 0x10000051;

    /// <summary>The seconds between updates while the tab shows (<c>Update</c> sets the next one five seconds on).</summary>
    public const double UpdateSeconds = 5.0;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly Func<CellFrame?> _player;
    private readonly UiElement _tab;
    private readonly UiTextElement? _dateTime;
    private readonly UiTextElement? _coordinates;
    private readonly UiElement? _map;
    private readonly UiElement? _playerMarker;
    private readonly UiElement? _houseMarker;
    private readonly int _x0;
    private readonly int _x1;
    private readonly int _y0;
    private readonly int _y1;
    private readonly uint _noteLayout;
    private readonly uint _noteElement;
    private readonly List<UiElement> _notes = new(RetailMapNotes.RowCount);
    private Task<RetailMapNotes>? _notesRead;
    private bool _shown;
    private double _nextUpdate;

    private GameMapPage(UiElementManager manager, IGameSessionView session, UiElement tab, Func<CellFrame?> player, Func<RetailMapNotes>? notes)
    {
        _manager = manager;
        _session = session;
        _tab = tab;
        _player = player;

        // gmMapUI::PostInit (11.6096 0x004A1FA0): the texts, the two markers and the map by id; the marker area and the note template from the map's properties.
        _dateTime = tab.GetChildRecursive(DateTimeTextId) as UiTextElement;
        _coordinates = tab.GetChildRecursive(CoordinateTextId) as UiTextElement;
        _playerMarker = tab.GetChildRecursive(PlayerMarkerId);
        _houseMarker = tab.GetChildRecursive(HouseMarkerId);
        _map = tab.GetChildRecursive(MapId);
        var missing = new List<string>();
        foreach (var (id, element) in (ReadOnlySpan<(uint, UiElement?)>)[(DateTimeTextId, _dateTime), (CoordinateTextId, _coordinates), (PlayerMarkerId, _playerMarker), (HouseMarkerId, _houseMarker), (MapId, _map)])
        {
            if (element is null)
            {
                missing.Add($"0x{id:X8}");
            }
        }

        if (missing.Count > 0)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmMapUI: the map tab lacks {string.Join(", ", missing)}; those parts do nothing (TODO(map-layout))");
        }

        if (_map is { } map)
        {
            var area = map.TryGetIntegerProperty(MarkerAreaX0Property, out _x0)
                & map.TryGetIntegerProperty(MarkerAreaX1Property, out _x1)
                & map.TryGetIntegerProperty(MarkerAreaY0Property, out _y0)
                & map.TryGetIntegerProperty(MarkerAreaY1Property, out _y1);
            if (!area)
            {
                manager.Services.Log.Error(UiElementManager.Category, $"gmMapUI: the map lacks a marker area property (0x1000004E to 0x10000051); the markers sit by the zeros (TODO(map-layout))");
            }

            // The note template is the map's tooltip template: GetAttribute_Enum 0x47 and GetAttribute_DataID 0x48, made with UIElementManager::CreateChildElement.
            map.TryGetEnumProperty(UiPropertyIds.ElementTooltipId, out _noteElement);
            map.TryGetDataIdProperty(UiPropertyIds.ElementTooltipLayout, out _noteLayout);
        }

        if (_map is not null && (_noteElement == 0 || _noteLayout == 0))
        {
            manager.Services.Log.Error(UiElementManager.Category, "gmMapUI: the map has no tooltip template (properties 0x47 and 0x48); no town notes (TODO(map-town-notes))");
        }
        else if (_map is not null && notes is null)
        {
            manager.LogOnce("map:notes", LogSeverity.Warning, $"gmMapUI: no {RetailMapNotes.ExeFileName} beside the dats, so the map has no town notes (their names and boxes are in the exe, not the dats; TODO(map-town-notes))");
        }
        else if (_map is not null && notes is not null)
        {
            _notesRead = LowPriorityWork.Run("map-notes", notes); // its own thread: a read queued on the thread pool waits as long as the pool is busy
        }

        _shown = tab.IsShown;
        tab.RegisterForElementMessages(this);
    }

    /// <summary>Makes the controller for the map page's map tab (the factory <c>GamePanels.F1.cs</c> queues); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameMapPage? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(Page) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmMapUI: the map page (panel {Page}) is missing from the layout; the map is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(MapTabPageId) is not { } tab)
        {
            log.Error(UiElementManager.Category, $"gmMapUI: the map tab 0x{MapTabPageId:X8} is missing from the map page; the map is not built (TODO(map-layout))");
            return null;
        }

        var session = panels.Context.Session;
        var screen = panels.Screen;
        return new GameMapPage(
            panels.Context.Manager,
            session,
            tab,
            () => screen.RadarUi is { } radar ? radar.PlayerProvider() : session.State.Self.Position,
            panels.Context.Manager.Services.MapNotes);
    }

    /// <summary>The controller over the map tab <paramref name="tab"/> (tests build it over the real layout); <paramref name="player"/> gives the body the screen draws, <paramref name="notes"/> the town notes.</summary>
    public static GameMapPage Over(UiElementManager manager, IGameSessionView session, UiElement tab, Func<CellFrame?> player, Func<RetailMapNotes>? notes)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(tab);
        ArgumentNullException.ThrowIfNull(player);
        return new GameMapPage(manager, session, tab, player, notes);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>
    /// The game date the page shows (<c>GameTime::current_game_time</c>): the host sets it to the sky's clock, so the page and the sky tell the same time. Null, or a provider that answers null, shows retail's
    /// blank date.
    /// </summary>
    public Func<DerethDate?>? DateProvider { get; set; }

    /// <summary>The date and time text now.</summary>
    public string DateTimeText => _dateTime?.Text ?? string.Empty;

    /// <summary>The coordinates text now.</summary>
    public string CoordinateText => _coordinates?.Text ?? string.Empty;

    /// <summary>The player marker (null when the layout lacks it).</summary>
    public UiElement? PlayerMarker => _playerMarker;

    /// <summary>The house marker (null when the layout lacks it).</summary>
    public UiElement? HouseMarker => _houseMarker;

    /// <summary>The map button.</summary>
    public UiElement? Map => _map;

    /// <summary>The town notes made so far, in the table's order.</summary>
    public IReadOnlyList<UiElement> Notes => _notes;

    /// <summary>True once the town notes' read has finished (whether or not it found any).</summary>
    public bool NotesSettled => _notesRead is null || _notesRead.IsCompleted;

    /// <summary>The marker area's x0, x1, y0 and y1.</summary>
    public (int X0, int X1, int Y0, int Y1) MarkerArea => (_x0, _x1, _y0, _y1);

    /// <summary>How many times <see cref="Update"/> ran.</summary>
    public int Updates { get; private set; }

    /// <inheritdoc/>
    public void OnShown() => SyncVisibility();

    /// <inheritdoc/>
    public void OnHidden() => SyncVisibility();

    /// <inheritdoc/>
    public void Step(double now)
    {
        TakeNotes();
        SyncVisibility();
        if (_shown && now >= _nextUpdate)
        {
            Update();
        }
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.VisibilityChanged)
        {
            if (ReferenceEquals(message.Element, _tab))
            {
                SyncVisibility(); // gmMapUI::ListenToElementMessage (0x004A2680): its own visibility message, shown, registers for the frame message and runs Update
            }
        }

        return UiListenResult.Default;
    }

    /// <summary>
    /// <c>gmMapUI::Update</c> (11.6096 0x004A21E0): the date and time, the coordinates and the player marker, then the house marker; the next update is <see cref="UpdateSeconds"/> on. Runs when the tab shows
    /// and from <see cref="Step"/>; tests call it.
    /// </summary>
    public void Update()
    {
        Updates++;
        _nextUpdate = _manager.Now + UpdateSeconds;
        if (_dateTime is { } dateTime)
        {
            var text = MapRules.DateTimeText(DateProvider?.Invoke());
            if (dateTime.Text != text)
            {
                dateTime.SetText(text);
            }
        }

        if (_coordinates is { } coordinates && _playerMarker is { } playerMarker)
        {
            var player = _player();
            if (player is { } at && MapRules.IsOutside(at.CellId))
            {
                JournalRules.TryGetMapLocation(at.CellId, out var eastWest, out var northSouth);
                var text = MapCoordinateText.Format(eastWest, northSouth);
                if (coordinates.Text != text)
                {
                    coordinates.SetText(text);
                }

                Place(playerMarker, eastWest, northSouth);
            }
            else
            {
                // Inside (or, in Lifestone, before a body exists: retail's player system then makes Update return early and change nothing; a shell always has a player here): no text, no marker.
                coordinates.SetText(string.Empty);
                playerMarker.SetVisible(false);
            }
        }

        if (_houseMarker is { } houseMarker)
        {
            var house = _session.State.House is { IsApartment: false } owned ? owned.Location : (CellFrame?)null;
            switch (MapRules.HouseMarker(house, out var eastWest, out var northSouth))
            {
                case HouseMarkerAction.Hide:
                    houseMarker.SetVisible(false);
                    break;
                case HouseMarkerAction.Place:
                    Place(houseMarker, eastWest, northSouth);
                    break;
            }
        }
    }

    /// <summary><c>gmMapUI::PlaceMarkerOnMap</c> (11.6096 0x004A1BE0): the marker moves to its place in the map button (<see cref="MapRules.MarkerPosition"/>) and shows.</summary>
    private void Place(UiElement marker, double eastWest, double northSouth)
    {
        var (x, y) = MapRules.MarkerPosition(_x0, _x1, _y0, _y1, marker.Box.Width, marker.Box.Height, eastWest, northSouth);
        marker.MoveTo(x, y);
        marker.SetVisible(true);
    }

    private void SyncVisibility()
    {
        var shown = _tab.IsShown;
        if (shown == _shown)
        {
            return;
        }

        _shown = shown;
        if (shown)
        {
            TakeNotes();
            Update();
        }
    }

    // gmMapUI::AddMapNote (11.6096 0x004A1EE0), once the read has finished: a note per row, made from the template as a child of the map, moved to the row's box, sized to it, its tooltip the row's name.
    private void TakeNotes()
    {
        if (_notesRead is not { IsCompleted: true } read || _map is not { } map)
        {
            return;
        }

        // The reader turns every file problem into a reason (RetailMapNotes.Problem); a worker that still faulted is reported the same way. The retail UI does no I/O of its own.
        _notesRead = null;
        var result = read.IsCompletedSuccessfully ? read.Result : RetailMapNotes.Missing("the read failed: " + (read.Exception?.GetBaseException().Message ?? "cancelled"));

        if (result.Problem is { } problem)
        {
            _manager.LogOnce("map:notes", LogSeverity.Warning, $"gmMapUI: the map has no town notes: {problem} (TODO(map-town-notes))");
            return;
        }

        foreach (var note in result.Notes)
        {
            if (_manager.CreateChildElement(map, _noteLayout, _noteElement) is not { } element)
            {
                _manager.LogOnce("map:note-template", LogSeverity.Error, $"gmMapUI: the note template 0x{_noteElement:X8} is not a top-level element of layout 0x{_noteLayout:X8}; no town notes (TODO(map-town-notes))");
                return;
            }

            element.MoveTo(note.X, note.Y);
            element.ResizeTo(note.Width, note.Height);
            element.SetTooltip(UiStringRef.FromLiteral(note.Name));
            _notes.Add(element);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _tab.UnregisterForElementMessages(this);
    }
}
