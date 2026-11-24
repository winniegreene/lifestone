using System.Globalization;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Game.Sessions;

// The map page (page 16, docs/retail-ui.md section 23.15). This file is the map page's alone: open the page with OpenPanelAsync, assert with Check, close it with ClosePanelAsync; its frames (16a-map, 16b-house) are taken
// afterwards with the other pages' (PlayChecks.Panels.cs).
public sealed partial class PlayChecks
{
    /// <summary>
    /// The map page on the stand-in: it opens on its map tab; the coordinates text and the player marker follow the body the screen draws (outside: the cell's map coordinates and the marker at the rule's
    /// pixel; inside: no text and no marker); the date line is the sky's; the town notes are the 53 of the user's exe beside the dats, or none with the exe missing (the line says which); and the house tab
    /// lists the lines of the answer to the house query asked at the player's setup (the stand-in's: no house).
    /// </summary>
    private async Task PanelF1ChecksAsync(GamePlayScreen shell)
    {
        const string openName = "the-map-page-opens-on-its-map-tab";
        const string whereName = "the-map-shows-the-players-coordinates-and-marker-by-the-body-s-cell";
        const string dateName = "the-map-s-date-line-is-the-sky-s";
        const string notesName = "the-map-has-the-exe-s-town-notes";
        const string houseName = "the-house-tab-lists-the-answer-to-the-login-house-query";
        var page = shell.PanelControllers?.ControllersOf(GameMapPage.Page).OfType<GameMapPage>().FirstOrDefault();
        var house = shell.PanelControllers?.ControllersOf(GameMapPage.Page).OfType<GameHouseTab>().FirstOrDefault();
        if (page is null || house is null || shell.RadarUi is not { } radar)
        {
            foreach (var name in (ReadOnlySpan<string>)[openName, whereName, dateName, notesName, houseName])
            {
                Check(name, false, "the map page or its house tab has no controller, or the shell has no radar");
            }

            return;
        }

        var opened = await OpenPanelAsync(shell, GameMapPage.Page, 8);
        var tab = shell.PanelHost?.ElementFor(GameMapPage.Page)?.GetChildRecursive(GameMapPage.MapTabPageId);
        Check(openName, opened && tab?.IsShown == true && page.Updates > 0, $"opened={opened} map_tab_shown={tab?.IsShown} updates={page.Updates}");

        // The read of the exe runs on a worker: give it up to 2 s of frames.
        for (var i = 0; i < 120 && !page.NotesSettled; i++)
        {
            await Frames(1);
        }

        page.Update();
        var body = radar.PlayerProvider();
        var marker = page.PlayerMarker;
        bool whereOk;
        string whereDetail;
        if (body is { } at && MapRules.IsOutside(at.CellId) && marker is not null)
        {
            JournalRules.TryGetMapLocation(at.CellId, out var eastWest, out var northSouth);
            var (x0, x1, y0, y1) = page.MarkerArea;
            var want = MapRules.MarkerPosition(x0, x1, y0, y1, marker.Box.Width, marker.Box.Height, eastWest, northSouth);
            var text = MapCoordinateText.Format(eastWest, northSouth);
            whereOk = page.CoordinateText == text && marker.IsShown && (marker.Box.X0, marker.Box.Y0) == want;
            whereDetail = string.Create(CultureInfo.InvariantCulture, $"cell=0x{at.CellId:X8} outside text='{page.CoordinateText}' want='{text}' marker={marker.Box.X0},{marker.Box.Y0} want={want.X},{want.Y} shown={marker.IsShown}");
        }
        else
        {
            whereOk = page.CoordinateText.Length == 0 && marker?.IsShown != true;
            whereDetail = string.Create(CultureInfo.InvariantCulture, $"cell=0x{body?.CellId ?? 0:X8} inside text='{page.CoordinateText}' marker_shown={marker?.IsShown}");
        }

        Check(whereName, whereOk, whereDetail);

        var date = page.DateProvider?.Invoke();
        Check(dateName, page.DateProvider is not null && page.DateTimeText == MapRules.DateTimeText(date), $"provider={(page.DateProvider is null ? "none" : "sky")} text='{page.DateTimeText.Replace('\n', '|')}'");

        var exe = _services.Dats is { } dats ? System.IO.Path.Combine(dats.Directory, RetailMapNotes.ExeFileName) : null;
        var exePresent = exe is not null && System.IO.File.Exists(exe);
        Check(
            notesName,
            page.NotesSettled && (exePresent ? page.Notes.Count == RetailMapNotes.RowCount : page.Notes.Count == 0),
            $"exe={(exePresent ? "present" : "missing")} notes={page.Notes.Count} settled={page.NotesSettled}");

        // The house tab (docs/retail-ui.md section 23.15.1): the server was asked at the player's setup (the Action API's QueryHouseAtSetup); once answered the list has one row per line (the stand-in character owns no house).
        var panel = shell.PanelHost?.ElementFor(GameMapPage.Page) as Lifestone.Client.RetailUi.Widgets.UiPanel;
        var openedHouse = panel?.OpenTab(GameMapPage.HouseTabId) == true;
        await Frames(4);
        var houseTab = panel?.GetChildRecursive(GameMapPage.HouseTabPageId);

        // The stand-in answers the setup's HouseQuery as ACE does for a character with no house (HouseStatus 0x0226): give it up to 2 s of frames if it has not yet.
        for (var i = 0; i < 120 && house.Status == HouseOwnership.Unknown; i++)
        {
            await Frames(1);
        }

        await Frames(2);
        var status = house.Status;
        var linesOk = status switch
        {
            HouseOwnership.None => house.Lines.Count > 0 && house.Lines[0].Text == "You do not currently own a house.",
            HouseOwnership.Owned => house.Lines.Count > 0,
            _ => false,
        };
        Check(
            houseName,
            openedHouse && houseTab?.IsShown == true && house.Rows.Count == house.Lines.Count && linesOk,
            string.Create(CultureInfo.InvariantCulture, $"opened={openedHouse} shown={houseTab?.IsShown} status={status} lines={house.Lines.Count} rows={house.Rows.Count} first='{(house.Lines.Count > 0 ? house.Lines[0].Text.Replace('\n', '|') : string.Empty)}'"));
        panel?.OpenTab(GameMapPage.MapTabId);

        await ClosePanelAsync(shell, GameMapPage.Page);
    }
}
