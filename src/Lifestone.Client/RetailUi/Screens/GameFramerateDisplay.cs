using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Text;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Screens;

/// <summary>
/// The SmartBox's frame-rate display that <c>/framerate</c> toggles (docs/retail-ui.md section 21.2): <c>gmSmartBoxUI::RecvNotice_SetFramerateDisplay</c> (11.6096 0x004D7240) shows the text element
/// <see cref="DisplayId"/> of the SmartBox and <c>UpdateFPSMeter</c> (0x004D7000) writes <see cref="Token"/> into it each frame (<c>gmSmartBoxUI::UseTime</c> 0x004D7A90) with the frame rate and the
/// degrade multiplier, two decimals each. The rate is <c>SceneTool::UpdateFPSCounter</c>'s (11.4186 0x0043E510): 20 over the sum of the last 20 frame times, 0 while that sum is at most 0.0002 s.
/// </summary>
public sealed class GameFramerateDisplay : IFramerateDisplayCommands, IUiGlobalListener, IDisposable
{
    /// <summary>The display's element under the SmartBox (<c>GetChildRecursive(0x10000047)</c>, then its text element).</summary>
    public const uint DisplayId = 0x10000047;

    /// <summary>The display's string (string table enum 0x10000001).</summary>
    public const string Token = "ID_SmartBox_FPS";

    /// <summary>The frames the rate is averaged over (<c>SceneTool::UpdateFPSCounter</c>).</summary>
    public const int FrameWindow = 20;

    /// <summary>The frame-time sum at or below which the rate is 0 (<c>UpdateFPSCounter</c>'s literal).</summary>
    public const double MinFrameTimeSum = 0.00019999999;

    private const uint StringTableEnum = 0x10000001;

    private readonly UiElementManager _manager;
    private readonly UiTextElement? _text;
    private readonly double[] _frameTimes = new double[FrameWindow];
    private readonly UiStringVariables _variables = new();
    private int _next;
    private double _lastFrame = double.NaN;
    private UiStringRef? _string;
    private bool _disposed;

    /// <summary>The display over the SmartBox <paramref name="smartBox"/>'s text element <see cref="DisplayId"/> (none: <c>/framerate</c> shows nothing and says so once). Counts frames from now.</summary>
    public GameFramerateDisplay(UiElementManager manager, UiElement? smartBox)
    {
        ArgumentNullException.ThrowIfNull(manager);
        _manager = manager;
        _text = smartBox?.GetChildRecursive(DisplayId) as UiTextElement;
        _text?.SetVisible(false);
        manager.RegisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
    }

    /// <inheritdoc/>
    public bool Shown { get; private set; }

    /// <summary>The rate now, in frames a second (<c>Render::GetFramerate</c>).</summary>
    public double FramesPerSecond
    {
        get
        {
            var sum = 0.0;
            for (var i = 0; i < _frameTimes.Length; i++)
            {
                sum += _frameTimes[i];
            }

            return sum > MinFrameTimeSum ? FrameWindow / sum : 0.0;
        }
    }

    /// <summary>The display's text now (empty while hidden or without the element).</summary>
    public string Text => Shown && _text is not null ? _text.Text : string.Empty;

    /// <inheritdoc/>
    public void SetFramerateDisplay(bool show)
    {
        Shown = show;
        if (_text is null)
        {
            _manager.LogOnce("smartbox:fps-element", LogSeverity.Warning, $"gmSmartBoxUI: the SmartBox has no text element 0x{DisplayId:X8}, so /framerate shows nothing (TODO(s05-framerate-display))");
            return;
        }

        if (show)
        {
            UpdateMeter();
        }

        _text.SetVisible(show);
    }

    /// <inheritdoc/>
    public void ListenToGlobalMessage(uint messageId, int data)
    {
        if (messageId != UiGlobalMessageIds.Frame)
        {
            return;
        }

        var now = _manager.Now;
        if (!double.IsNaN(_lastFrame))
        {
            _frameTimes[_next] = now - _lastFrame;
            _next = (_next + 1) % _frameTimes.Length;
        }

        _lastFrame = now;
        if (Shown)
        {
            UpdateMeter();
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
        _manager.UnregisterForGlobalMessage(this, UiGlobalMessageIds.Frame);
    }

    // UpdateFPSMeter: the string with fps and deg. The degrade multiplier is Render::deg_mul while degrades follow the frame rate (auto_update_deg_mul), else the user's bias; Lifestone computes no
    // multiplier, so with automatic degrades on the field reads n/a, and the user's bias is the Config tab's preference, saved but not applied (docs/retail-ui.md section 21.8.1).
    private void UpdateMeter()
    {
        if (_text is null)
        {
            return;
        }

        var strings = _manager.Services.Strings;
        if (_string is null && strings is not null && strings.TryReference(StringTableEnum, Token, out var reference))
        {
            _string = reference;
        }

        if (_string is not { } text || strings is null)
        {
            _manager.LogOnce("smartbox:fps-string", LogSeverity.Warning, $"gmSmartBoxUI: the string {Token} did not resolve, so the frame-rate display shows the numbers alone (TODO(s05-framerate-display))");
            _text.SetText(string.Create(CultureInfo.InvariantCulture, $"{FramesPerSecond:F2}"));
            return;
        }

        var language = strings.Language;
        SetNumber("fps", FramesPerSecond, language);
        var prefs = _manager.Services.Preferences;
        if (prefs is null || prefs.GetBool("Render.AutomaticDegrades"))
        {
            _manager.LogOnce("smartbox:fps-degrade", LogSeverity.Warning, "gmSmartBoxUI: TODO(framerate-degrade) the frame-rate display's degrade multiplier (Render::deg_mul) is not computed by Lifestone; it reads n/a while automatic degrades are on");
            _variables.SetText("deg", "n/a");
        }
        else
        {
            SetNumber("deg", prefs.GetFloat("Render.GraphicsPerformance"), language);
        }

        _text.SetStringInfo(text, _variables);
    }

    private void SetNumber(string name, double value, UiLanguageInfo? language)
    {
        if (language is not null)
        {
            _variables.SetFloat(name, value, 2, language);
        }
        else
        {
            _variables.SetText(name, value.ToString("F2", CultureInfo.InvariantCulture));
        }
    }
}
