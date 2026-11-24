using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Indicators;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Panels;

/// <summary>
/// The link status page (panel 8; <c>gmLinkStatusUI</c>, class 0x1000001D, 11.6096 0x004AB090 to 0x004AB4D0; docs/retail-ui.md section 23.23): retail's explanation
/// of the link indicator, the packet loss of Lifestone's link and the round trip of a real ping. It opens from the link indicator (action 0x10000009).
/// </summary>
/// <remarks>
/// <para><b>Timing</b> (<see cref="LinkPageClock"/>): shown, it updates at once and asks for a ping; while shown it updates every 5 s, each update showing the round trip of the
/// previous ping and asking for the next. Hidden, nothing runs.</para>
/// <para><b>Offline.</b> The stand-in is in process: no datagram is sent, so none is lost and the loss reads 0.00, a true zero (retail has no offline session to compare); its ping is answered by the stand-in.</para>
/// <para>The controller also owns the shell's <see cref="PortalStormNotices"/>, so it is disposed with the shell; the end-of-retail layout has no storm indicator for it to drive.</para>
/// </remarks>
public sealed class GameLinkStatusPage : IGamePanel, IDisposable
{
    /// <summary>The panel id.</summary>
    public const uint Page = 8;

    /// <summary>The UI class.</summary>
    public const uint ClassId = 0x1000001D;

    /// <summary>The page's text (<c>PostInit</c> 0x004AB130 finds it).</summary>
    public const uint TextId = 0x10000169;

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly UiElement _page;
    private readonly UiTextElement? _text;
    private readonly IDisposable _subscription;
    private readonly PortalStormNotices _storm;
    private readonly LinkPageClock _clock = new();
    private bool _shown;
    private bool _disposed;

    private GameLinkStatusPage(UiElementManager manager, IGameSessionView session, UiElement page, PortalStormNotices storm)
    {
        _manager = manager;
        _session = session;
        _page = page;
        _storm = storm;
        _text = page.GetChildRecursive(TextId) as UiTextElement;
        if (_text is null)
        {
            manager.Services.Log.Error(UiElementManager.Category, $"gmLinkStatusUI: the page lacks its text 0x{TextId:X8}; it shows its art only (TODO(s21-link-layout))");
        }

        _subscription = session.Events.Subscribe<PingReturned>(OnPing);
    }

    /// <summary>Makes the controller of page 8 (the factory <c>GamePanels.S21.cs</c> queues) and the shell's storm driver; null, with the reason logged, when the page is missing.</summary>
    public static GameLinkStatusPage? Create(GamePanels panels)
    {
        ArgumentNullException.ThrowIfNull(panels);
        var storm = PortalStormNotices.For(panels.Context, panels.Screen);
        if (panels.Host.ElementFor(Page) is not { } page)
        {
            storm.Dispose();
            panels.Context.Manager.Services.Log.Error(UiElementManager.Category, $"gmLinkStatusUI: the link status page (panel {Page}) is missing from the layout; it is not built (TODO(g4-panel-page))");
            return null;
        }

        return new GameLinkStatusPage(panels.Context.Manager, panels.Context.Session, page, storm);
    }

    /// <inheritdoc/>
    public uint PanelId => Page;

    /// <summary>The page's text now.</summary>
    public string Text => _text?.Text ?? string.Empty;

    /// <summary>How many times <see cref="Update"/> ran.</summary>
    public int Updates { get; private set; }

    /// <summary>How many pings the page asked for.</summary>
    public int PingsRequested { get; private set; }

    /// <summary>The last ping's round trip in seconds (-1 before any answer).</summary>
    public double RoundTripSeconds => _clock.RoundTrip;

    /// <summary>When the next update is due (UI clock seconds).</summary>
    public double NextUpdate => _clock.NextUpdate;

    /// <summary>The shell's storm driver.</summary>
    public PortalStormNotices Storm => _storm;

    /// <inheritdoc/>
    public void OnShown()
    {
        _shown = true;
        _clock.OnShown();
        Update();
    }

    /// <inheritdoc/>
    public void OnHidden()
    {
        _shown = false;
        _clock.OnHidden();
    }

    /// <inheritdoc/>
    public void Step(double now)
    {
        if (_clock.Tick(now))
        {
            Update();
        }
    }

    /// <summary>
    /// <c>gmLinkStatusUI::Update</c> (11.6096 0x004AB220): the five strings, the loss with two decimals and the ping in whole milliseconds (or "????"); then the ping request when
    /// one is wanted or the last is 120 s old. A string that does not render is left out and logged once (<c>TODO(s21-link-strings)</c>).
    /// </summary>
    public void Update()
    {
        Updates++;
        if (_text is { } text)
        {
            text.SetText(string.Empty);
            var tokens = LinkStatusPageRules.Tokens;
            for (var i = 0; i < tokens.Count; i++)
            {
                if (Render(i) is { } line)
                {
                    text.AppendText(line);
                }
            }
        }

        var now = _manager.Now;
        if (_clock.ShouldPing(now))
        {
            _clock.Pinged(now);
            PingsRequested++;
            _session.Actions.RequestPing(ActionSource.Client);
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
        _storm.Dispose();
    }

    private string? Render(int line)
    {
        var token = LinkStatusPageRules.Tokens[line];
        var strings = _manager.Services.Strings;
        if (strings is null || !strings.TryReference(UiStringTables.UiEnum, token, out var reference))
        {
            _manager.LogOnce("s21:link-strings:" + token, LogSeverity.Error, $"gmLinkStatusUI: the string {token} of table enum 0x10000001 cannot be found; the line is left out (TODO(s21-link-strings))");
            return null;
        }

        UiStringVariables? variables = null;
        if (line is LinkStatusPageRules.LossLine or LinkStatusPageRules.PingLine)
        {
            if (strings.Language is not { } language)
            {
                _manager.LogOnce("s21:link-language", LogSeverity.Error, "gmLinkStatusUI: the string source has no LanguageInfo to format the numbers; the loss and ping lines are left out (TODO(s21-link-strings))");
                return null;
            }

            var glitches = _manager.Services.RetailGlitches;
            var carry = (glitches & UiRetailGlitches.NumberCarry) != 0;
            variables = new UiStringVariables();
            try
            {
                if (line == LinkStatusPageRules.LossLine)
                {
                    var loss = LinkStatusPageRules.ShownLoss(_session.PacketLossPercent, (glitches & UiRetailGlitches.LinkLossUnits) != 0);
                    variables.SetFloat(LinkStatusPageRules.LossVariable, loss, LinkStatusPageRules.LossPrecision, language, carry);
                }
                else if (LinkStatusPageRules.PingMilliseconds(_clock.RoundTrip) is { } ms)
                {
                    variables.SetFloat(LinkStatusPageRules.PingVariable, ms, LinkStatusPageRules.PingPrecision, language, carry);
                }
                else
                {
                    variables.SetText(LinkStatusPageRules.PingVariable, LinkStatusPageRules.UnknownPing);
                }
            }
            catch (InvalidDataException e)
            {
                // A number NumToString cannot write (not finite, or too long for its buffer): the line is left out, as retail's empty string leaves it blank.
                _manager.LogOnce("s21:link-number:" + token, LogSeverity.Error, $"gmLinkStatusUI: {e.Message} The line {token} is left out.");
                return null;
            }
        }

        if (!strings.TryGetString(reference, variables, out var rendered))
        {
            _manager.LogOnce("s21:link-render:" + token, LogSeverity.Error, $"gmLinkStatusUI: the string {token} does not render ({rendered}); the line is left out (TODO(s21-link-strings))");
            return null;
        }

        return rendered;
    }

    private void OnPing(in PingReturned e)
    {
        if (_clock.OnPing(_manager.Now, _shown && _page.IsShown))
        {
            Update();
        }
    }
}
