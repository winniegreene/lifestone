using System.Diagnostics;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.LifestonePanels;

/// <summary>
/// The autopilot HUD (docs/session.md section 212): a window down the left of the screen, between the indicators and the video timer above and the main chat below. It says in a player's words what the autopilot is
/// doing, why, what comes next, how the run is going, what she carries, and the run's story. Its look is borrowed from retail (the dialog frame and text of <c>autopilot-hud.json</c>, layout 0x7F000004); retail has no
/// such window.
/// </summary>
/// <remarks>
/// It shows while an autopilot is wired and not off, unless the Apps key hid it. It is placed every frame by <see cref="AutopilotHudPlace"/> and refreshed on the dial's change and once a second. A refresh measures
/// each line's wrapped height (cached by text and width), lets <see cref="AutopilotHudFit"/> choose the lines each section keeps, sets only the texts that changed and stacks the sections. Game thread only.
/// </remarks>
public sealed class AutopilotHud : IUiGlobalListener, IUiElementListener, IDisposable
{
    /// <summary>The layout's DID (<c>autopilot-hud.json</c>).</summary>
    public const uint LayoutId = 0x7F000004;

    /// <summary>The window.</summary>
    public const uint WindowId = 0x7F000400;

    /// <summary>The title line.</summary>
    public const uint TitleId = 0x7F000402;

    /// <summary>The rare notice at the right of the title line; a click takes it away.</summary>
    public const uint NoticeId = 0x7F000403;

    /// <summary>The first section's heading; the others follow (0x7F000410-0x7F000415).</summary>
    public const uint FirstHeadingId = 0x7F000410;

    /// <summary>The first section's body; the others follow (0x7F000420-0x7F000425).</summary>
    public const uint FirstBodyId = 0x7F000420;

    /// <summary>The sections, in order: right now, why, up next, progress, supplies, the story (<see cref="AutopilotHudFit"/>'s indices).</summary>
    public const int Sections = AutopilotHudFit.Sections;

    /// <summary>The inner margin, in UI pixels, between the frame and the text.</summary>
    public const int Pad = 12;

    /// <summary>The space between one section and the next heading.</summary>
    public const int SectionGap = 4;

    /// <summary>A heading's height when the font is not known yet.</summary>
    public const int HeadingHeight = 16;

    private const int MeasuredCap = 512; // story lines change their age prefix each minute; the cache is cleared past this many

    private static readonly long RefreshTicks = Stopwatch.Frequency; // once a second

    private readonly UiElementManager _manager;
    private readonly GamePlayScreenParts _parts;
    private readonly UiTextElement?[] _headings = new UiTextElement?[Sections];
    private readonly UiTextElement?[] _bodies = new UiTextElement?[Sections];
    private readonly string?[] _texts = new string?[Sections];
    private readonly int[] _kept = new int[Sections];
    private readonly int[] _bodyHeights = new int[Sections];
    private readonly Dictionary<(string Text, int Width), int> _measured = [];
    private IAutopilotHudFeed? _source;
    private UiElement? _window;
    private UiTextElement? _title;
    private string _titleText = string.Empty;
    private UiTextElement? _notice;
    private int _titleWidth;
    private string _nowHeading = AutopilotHudModel.NowHeading;
    private (int X, int Y, int Width, int Height)? _placed;
    private long _lastRefresh;
    private long _storyVersion = -1;
    private bool _dirty = true;
    private bool _built;
    private bool _disposed;

    /// <summary>The HUD over the game screen's windows; nothing is made until a source is wired.</summary>
    /// <param name="manager">The element manager.</param>
    /// <param name="parts">The game screen's root, indicators and main chat, read every frame.</param>
    public AutopilotHud(UiElementManager manager, GamePlayScreenParts parts)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(parts);
        _manager = manager;
        _parts = parts;
        _manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
    }

    /// <summary>True when the Apps key hid the HUD.</summary>
    public bool HiddenByKey { get; private set; }

    /// <summary>True while the window shows.</summary>
    public bool IsShown => _window is { IsDeleted: false, Visible: true };

    /// <summary>The window, or null before it is made.</summary>
    public UiElement? Window => _window;

    /// <summary>The text now shown, as the model formatted it, or null before the first refresh.</summary>
    public AutopilotHudView? View { get; private set; }

    /// <summary>The height of one line of the HUD's font (its tallest glyph), or <see cref="HeadingHeight"/> before the window is made.</summary>
    public int LineHeight => _title?.CurrentFont?.MaxCharHeight is > 0 and var h ? h : HeadingHeight;

    /// <summary>The story lines that fit at the last layout.</summary>
    public int StoryShown => _kept[AutopilotHudFit.Story];

    /// <summary>The lines each section kept at the last layout, in <see cref="AutopilotHudFit"/>'s order; 0 for a hidden section.</summary>
    public IReadOnlyList<int> Kept => _kept;

    /// <summary>Each section's body height at the last layout, the sum of its kept lines' measured heights; 0 for a hidden section.</summary>
    public IReadOnlyList<int> BodyHeights => _bodyHeights;

    /// <summary>True when the last layout did not fit even with every cut made, so the window clips its last section.</summary>
    public bool Clipped { get; private set; }

    /// <summary>Wires what the HUD reads; null hides it.</summary>
    /// <param name="source">The feed: the dial's (<c>AutopilotHudFeed</c>), or a test's.</param>
    public void Wire(IAutopilotHudFeed? source)
    {
        if (_source is not null)
        {
            _source.Changed -= OnChanged;
        }

        _source = source;
        if (source is not null && !_disposed)
        {
            source.Changed += OnChanged;
        }

        _dirty = true;
    }

    /// <summary>Hides the HUD when it shows and shows it when the key hid it (the Apps key).</summary>
    public void Toggle()
    {
        HiddenByKey = !HiddenByKey;
        _dirty = true;
        Update();
    }

    /// <inheritdoc/>
    public void ListenToGlobalMessage(uint messageId, int data)
    {
        if (messageId == UiGlobalMessageIds.Frame)
        {
            Update();
        }
    }

    /// <summary>One frame: shows or hides the window, places it, and refreshes the text when the dial changed or a second passed. The frame hook calls it; tests call it directly.</summary>
    public void Update()
    {
        if (_disposed)
        {
            return;
        }

        var band = Band();
        var want = _source is { Mode: not AutopilotMode.Off } && !HiddenByKey && band is not null;
        if (!want)
        {
            if (_window is { IsDeleted: false, Visible: true })
            {
                _window.SetVisible(false);
            }

            return;
        }

        if (_window is null && !Build())
        {
            return;
        }

        if (!_window!.Visible)
        {
            _window.SetVisible(true);
            _dirty = true;
        }

        var placed = band!.Value;
        var moved = _placed != placed;
        if (moved)
        {
            _window.ResizeTo(placed.Width, placed.Height);
            _window.MoveTo(placed.X, placed.Y);
            _placed = placed;
        }

        var now = Stopwatch.GetTimestamp();
        var storyMoved = _source!.StoryVersion != _storyVersion;
        if (_dirty || storyMoved || moved || now - _lastRefresh >= RefreshTicks)
        {
            _dirty = false;
            _lastRefresh = now;
            _storyVersion = _source.StoryVersion;
            Refresh(moved);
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
        Wire(null);
        _manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
        if (_window is { IsDeleted: false })
        {
            _manager.DeleteElement(_window);
        }

        _window = null;
    }

    private void OnChanged() => _dirty = true;

    private (int X, int Y, int Width, int Height)? Band()
    {
        if (_parts.Root is not { IsDeleted: false } root)
        {
            return null;
        }

        var indicators = _parts.Indicators is { IsDeleted: false, Visible: true } i ? (i.Box.X0, i.Box.Y0, i.Box.Width, i.Box.Height) : ((int, int, int, int)?)null;
        var chat = _parts.MainChat is { IsDeleted: false, Visible: true } c ? (c.Box.X0, c.Box.Y0, c.Box.Width, c.Box.Height) : ((int, int, int, int)?)null;
        return AutopilotHudPlace.Band(root.Box.Width, root.Box.Height, indicators, chat, AutopilotHudPlace.TimerBottom, AutopilotHudPlace.TimerWidth);
    }

    private bool Build()
    {
        if (_built)
        {
            return false; // a build that failed is not tried every frame; its line is logged once
        }

        _built = true;
        if (!_manager.Services.Descs.TryGetLayout(LayoutId, out _))
        {
            _manager.LogOnce("hud:layout", LogSeverity.Error, $"TODO(hud-layout): the Lifestone layout 0x{LayoutId:X8} (autopilot-hud.json) is not registered with the layouts; the autopilot HUD stays hidden");
            return false;
        }

        _window = _parts.Root is { IsDeleted: false } root ? _manager.CreateChildElement(root, LayoutId, WindowId) : _manager.CreateRootElementByDataId(LayoutId, WindowId);
        if (_window is null)
        {
            _manager.LogOnce("hud:window", LogSeverity.Error, $"TODO(hud-layout): the HUD's window 0x{WindowId:X8} did not build from layout 0x{LayoutId:X8}; it stays hidden");
            return false;
        }

        _title = _window.GetChildRecursive(TitleId) as UiTextElement;
        _notice = _window.GetChildRecursive(NoticeId) as UiTextElement;
        _notice?.SetMouseVisible(true);
        _window.RegisterForElementMessages(this);
        var missing = _title is null || _notice is null;
        for (var i = 0; i < Sections; i++)
        {
            _headings[i] = _window.GetChildRecursive(FirstHeadingId + (uint)i) as UiTextElement;
            _bodies[i] = _window.GetChildRecursive(FirstBodyId + (uint)i) as UiTextElement;
            missing |= _headings[i] is null || _bodies[i] is null;
        }

        if (missing)
        {
            _manager.LogOnce("hud:parts", LogSeverity.Error, $"TODO(hud-layout): a title, heading or body is missing from layout 0x{LayoutId:X8}; the HUD shows what it has");
        }

        return true;
    }

    private void Refresh(bool moved)
    {
        if (_source is null || _placed is not { } placed)
        {
            return;
        }

        var view = AutopilotHudModel.Format(_source.Read());
        View = view;
        if (moved)
        {
            _title?.ResizeTo(placed.Width - (2 * Pad), LineHeight);
        }

        if (!string.Equals(_titleText, view.Title, StringComparison.Ordinal))
        {
            _titleText = view.Title;
            _title?.SetText(view.Title);
            _titleWidth = 0;
        }

        PlaceNotice(view, placed.Width - (2 * Pad));

        if (!string.Equals(_nowHeading, view.NowHeading, StringComparison.Ordinal))
        {
            _nowHeading = view.NowHeading;
            _headings[AutopilotHudFit.Now]?.SetText(view.NowHeading);
        }

        var width = placed.Width - (2 * Pad);
        var bodyWidth = width - 4;
        var top = Pad - 4 + LineHeight + SectionGap;
        var room = placed.Height - Pad - top;
        var heights = new IReadOnlyList<int>[Sections];
        for (var s = 0; s < Sections; s++)
        {
            heights[s] = LineHeights(s, view.Lines(s), bodyWidth, room);
        }

        var fit = AutopilotHudFit.Keep(heights, LineHeight, SectionGap, room);
        Clipped = fit.Clipped;
        if (fit.Clipped)
        {
            _manager.LogOnce("hud:clip", LogSeverity.Warning, $"TODO(hud-fit): the HUD's sections need {fit.Height} px with every cut made and the panel has {room}; the window clips its last section");
        }

        var y = top;
        for (var s = 0; s < Sections; s++)
        {
            var kept = fit.Kept[s];
            _kept[s] = kept;
            var shown = kept > 0 || AutopilotHudFit.AlwaysShown(s);
            var heading = _headings[s];
            var body = _bodies[s];
            if (heading is not null && heading.Visible != shown)
            {
                heading.SetVisible(shown);
            }

            if (body is not null && body.Visible != shown)
            {
                body.SetVisible(shown);
            }

            if (!shown)
            {
                _bodyHeights[s] = 0;
                continue;
            }

            heading?.ResizeTo(width, LineHeight);
            heading?.MoveTo(Pad, y);
            y += LineHeight;

            var height = 0;
            for (var l = 0; l < kept; l++)
            {
                height += heights[s][l];
            }

            _bodyHeights[s] = height;
            var text = string.Join("\n", view.Lines(s).Take(kept));
            if (!string.Equals(_texts[s], text, StringComparison.Ordinal))
            {
                _texts[s] = text;
                body?.SetText(text);
            }

            body?.ResizeTo(bodyWidth, Math.Max(height, 1));
            body?.MoveTo(Pad + 4, y);
            y += height + SectionGap;
        }
    }

    /// <summary>The notice takes the right end of the title line, only as wide as its words, in its short form when the title leaves too little room.</summary>
    private void PlaceNotice(AutopilotHudView view, int width)
    {
        if (_notice is not { } notice || _title is not { } title)
        {
            return;
        }

        if (view.Notice.Length == 0)
        {
            if (notice.Visible)
            {
                notice.SetVisible(false);
            }

            return;
        }

        if (_titleWidth == 0)
        {
            _titleWidth = TextWidth(title, _titleText, width);
            title.ResizeTo(width, LineHeight);
        }

        var room = width - _titleWidth - SectionGap;
        var text = view.Notice;
        var wide = TextWidth(notice, text, width);
        if (wide > room)
        {
            text = view.ShortNotice;
            wide = TextWidth(notice, text, width);
        }

        notice.SetText(text);
        notice.ResizeTo(wide, LineHeight);
        notice.MoveTo(Pad + width - wide, title.Box.Y0);
        notice.SetVisible(true);
    }

    private static int TextWidth(UiTextElement element, string text, int width)
    {
        element.SetText(text);
        element.ResizeTo(width, Math.Max(element.Box.Height, 1));
        element.RecalculateGlyphList();
        return element.Glyphs.Lines.Count > 0 ? Math.Min(element.Glyphs.Lines[0].Width + 1, width) : 0;
    }

    /// <inheritdoc/>
    public UiListenResult ListenToElementMessage(in UiElementMessage message)
    {
        if (message.MessageId == UiMessageIds.Click && _notice is not null && ReferenceEquals(message.Element, _notice))
        {
            _source?.DismissRares();
            _notice.SetVisible(false);
            _dirty = true;
            return UiListenResult.Handled;
        }

        return UiListenResult.Default;
    }

    /// <summary>
    /// The wrapped height of each of <paramref name="lines"/> at <paramref name="width"/>, from the cache or laid out on the section's body. The lines past <paramref name="room"/> are not measured: none of them can
    /// show.
    /// </summary>
    private int[] LineHeights(int section, IReadOnlyList<string> lines, int width, int room)
    {
        var heights = new List<int>(lines.Count);
        var total = 0;
        foreach (var line in lines)
        {
            if (total > room)
            {
                break;
            }

            if (!_measured.TryGetValue((line, width), out var height))
            {
                if (_measured.Count >= MeasuredCap)
                {
                    _measured.Clear();
                }

                height = _bodies[section] is { } body ? Measure(body, line, width) : LineHeight;
                _texts[section] = null; // the body holds the measured line now: its own text is set again
                _measured[(line, width)] = height;
            }

            heights.Add(height);
            total += height;
        }

        return [.. heights];
    }

    /// <summary>Lays <paramref name="text"/> out on <paramref name="body"/> at <paramref name="width"/> and returns its height, at least a line's.</summary>
    private int Measure(UiTextElement body, string text, int width)
    {
        body.SetText(text);
        body.ResizeTo(width, Math.Max(body.Box.Height, 1));
        body.RecalculateGlyphList();
        var height = 0;
        foreach (var line in body.Glyphs.Lines)
        {
            height += line.Height;
        }

        return Math.Max(height, LineHeight);
    }
}

/// <summary>The game screen's windows the HUD reads every frame, as the screen holds them now.</summary>
/// <param name="root">The screen's root.</param>
/// <param name="indicators">The indicators window.</param>
/// <param name="mainChat">The main chat window.</param>
public sealed class GamePlayScreenParts(Func<UiElement?> root, Func<UiElement?> indicators, Func<UiElement?> mainChat)
{
    /// <summary>The screen's root, or null.</summary>
    public UiElement? Root => root();

    /// <summary>The indicators window, or null.</summary>
    public UiElement? Indicators => indicators();

    /// <summary>The main chat window, or null.</summary>
    public UiElement? MainChat => mainChat();
}
