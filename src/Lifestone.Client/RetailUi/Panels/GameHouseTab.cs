using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.RetailUi.Widgets;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The house tab of the map page (panel 16; <c>gmHouseUI</c>, class 0x10000025, tab page 0x100001F7; 11.6096 0x004A2A40 to 0x004A3850; docs/retail-ui.md section 23.15.1): a list of lines about the house the
/// player owns (its price, its rent and what is paid, when it was bought, when the maintenance period ends and is next due, where it is, whether the rent is paid) and when the player may buy another.
/// </summary>
/// <remarks>
/// <para><b>Built</b> (<c>PostInit</c> 0x004A2A40): the list box 0x100001E6. Each line is a row of the list's first template (layout 0x21000025, element 0x100001E7, a text element whose colours are white,
/// green and yellow), set to fit its text (attribute 0x29) and given the line in the font's colour of <see cref="HouseTabLine.Color"/> (<c>AddHousePanelText</c> 0x004A2B40). <see cref="HouseRules.Lines"/>
/// gives the lines.</para>
/// <para><b>Updates</b>: the list is rebuilt when the house is known or changes (<c>RecvNotice_UpdateHouseData</c> 0x004A3800 for a HouseData, <c>RecvNotice_FailedHouseTransaction</c> 0x004A3810, which forgets
/// the house, for a HouseStatus; the session's <see cref="HouseInfoChanged"/>), whether or not the tab shows, and at the time of the notice (the purchase line's "now" is then). Until the server has answered,
/// the list is empty, as retail's is before its first notice.</para>
/// <para>The server is asked at the player's setup, as retail asks (<c>CPlayerSystem::InitializePlayer</c>, 11.6096 0x00564310, calls <c>CM_House::Event_QueryHouse</c> 0x006AB960; the Action API's
/// <c>QueryHouseAtSetup</c>), so the answer is normally in before the tab is first opened. <b>Not built:</b> the rent notices <c>RecvNotice_UpdateRentTime</c> (0x004A3820) and
/// <c>RecvNotice_UpdateRentPayment</c> (0x004A3850) are not applied: ACE never sends their messages (0x0227, 0x0228), which the session logs by name.</para>
/// </remarks>
public sealed class GameHouseTab : IGamePanel, IDisposable
{
    /// <summary>The house tab's list box.</summary>
    public const uint ListId = 0x100001E6;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiListBox? _list;
    private readonly IDisposable _subscription;
    private readonly List<HouseTabLine> _lines = new(8);
    private bool _disposed;

    private GameHouseTab(UiElementManager manager, IGameSessionView session, UiElement tab)
    {
        _manager = manager;
        _session = session;
        _list = tab.GetChildRecursive(ListId) as UiListBox;
        if (_list is null)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmHouseUI: the house tab lacks its list box 0x{ListId:X8}; the tab shows its art only (TODO(map-layout))");
        }

        // PostInit registers for the four house notices; the session's HouseInfoChanged stands for the two ACE sends.
        _subscription = session.Events.Subscribe<HouseInfoChanged>(OnHouseInfoChanged);

        // A notice that came before the controller was made (the shell is built after the world entry): the list as it stands.
        if (session.State.HouseStatus != HouseOwnership.Unknown)
        {
            Rebuild();
        }
    }

    /// <summary>Makes the controller for the map page's house tab (the factory <c>GamePanels.F1.cs</c> queues); null, with the reason logged, when the page or the tab is missing.</summary>
    public static GameHouseTab? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var log = panels.Context.Manager.Services.Log;
        if (panels.Host.ElementFor(GameMapPage.Page) is not { } root)
        {
            log.Error(UiElementManager.Category, $"gmHouseUI: the map page (panel {GameMapPage.Page}) is missing from the layout; the house tab is not built (TODO(g4-panel-page))");
            return null;
        }

        if (root.GetChildRecursive(GameMapPage.HouseTabPageId) is not { } tab)
        {
            log.Error(UiElementManager.Category, $"gmHouseUI: the house tab 0x{GameMapPage.HouseTabPageId:X8} is missing from the map page; it is not built (TODO(map-layout))");
            return null;
        }

        return new GameHouseTab(panels.Context.Manager, panels.Context.Session, tab);
    }

    /// <inheritdoc/>
    public uint PanelId => GameMapPage.Page;

    /// <summary>The time now in Unix seconds (<c>Timer::get_real_time</c>, <c>time(0)</c>): the session clock's by default; tests set it.</summary>
    public Func<int>? Now { get; set; }

    /// <summary>The local time zone of the dates (<c>localtime</c>): the session clock's by default; tests set it.</summary>
    public TimeZoneInfo? Zone { get; set; }

    /// <summary>The lines the list shows now, in order (empty before the first notice).</summary>
    public IReadOnlyList<HouseTabLine> Lines => _lines;

    /// <summary>The list's rows now.</summary>
    public IReadOnlyList<UiElement> Rows => _list?.Items ?? [];

    /// <summary>What the session knows of the player's house now.</summary>
    public HouseOwnership Status => _session.State.HouseStatus;

    /// <summary>How many times <see cref="Rebuild"/> ran.</summary>
    public int Rebuilds { get; private set; }

    /// <inheritdoc/>
    public void OnShown()
    {
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
    }

    /// <inheritdoc/>
    public void Step(double now)
    {
    }

    /// <summary>
    /// <c>gmHouseUI::DisplayHouseData</c> (11.6096 0x004A36B0): the list flushed and filled again with <see cref="HouseRules.Lines"/> of the session's house (none when the server says there is none), the
    /// player's purchase timestamp, the time and the zone. Runs on the session's house notices; tests call it.
    /// </summary>
    public void Rebuild()
    {
        var state = _session.State;
        var house = state.HouseStatus == HouseOwnership.Owned ? state.House : null;

        // DisplayPurchaseTimeText reads the player's quality 0xC7 with 0 for none, and writes nothing without the player.
        var qualities = state.Self.Qualities;
        int? purchase = qualities is null ? null : (qualities.TryGetInt(HouseRules.PurchaseTimestampProperty, out var stamp) ? stamp : 0);
        var now = Now?.Invoke() ?? unchecked((int)_session.Clock.Time.GetUtcNow().ToUnixTimeSeconds());
        var zone = Zone ?? _session.Clock.Time.LocalTimeZone;
        var retail = (_manager.Services.RetailGlitches & UiRetailGlitches.HouseTabText) != 0;

        _lines.Clear();
        _lines.AddRange(HouseRules.Lines(house, purchase, now, zone, retail));
        Rebuilds++;
        if (_list is not { } list)
        {
            return;
        }

        list.Flush();
        foreach (var line in _lines)
        {
            // AddHousePanelText (0x004A2B40): a row of template 0 cast to its text, set to fit its text, and the line in font 0 and the line's colour.
            if (list.AddItemFromTemplateList(0) is not UiTextElement row)
            {
                _manager.LogOnce("house:row", LogSeverity.Error, "gmHouseUI: the house tab's row template is missing or is not a text element; the lines are not shown (TODO(map-layout))");
                return;
            }

            row.SetBoolProperty(UiPropertyIds.TextFitToText, true);
            row.SetText(string.Empty);
            row.AppendTextWithFont(line.Text, 0, line.Color);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription.Dispose();
    }

    private void OnHouseInfoChanged(in HouseInfoChanged change) => Rebuild();
}
