using Lifestone.Client.Diagnostics;

namespace Lifestone.Client.RetailUi.Chat;

/// <summary>
/// A chat window's opacities (<c>ChatInterface</c>'s default, current and active opacity; docs/retail-ui.md section 21.2.1): the window fades toward the active opacity while it is active (the mouse
/// over it, or its entry focused) and toward the default (idle) opacity otherwise, by <see cref="FadeStep"/> of the gap between the two each frame.
/// </summary>
public struct ChatWindowOpacity
{
    /// <summary>
    /// The fade's step, a fraction of |active - default| per frame (<c>ChatInterface::ListenToGlobalMessage</c>, 11.6096 0x004F44A0; the 11.4186 decompile's float constant 0.050000001, the
    /// float nearest 0.05). The step is per frame, as retail's, so the fade's length follows the frame rate.
    /// </summary>
    public const float FadeStep = 0.05f;

    /// <summary>The idle opacity (<c>m_fDefaultOpacity</c>).</summary>
    public float Default { get; private set; }

    /// <summary>The active opacity (<c>m_fActiveOpacity</c>).</summary>
    public float Active { get; private set; }

    /// <summary>The opacity now (<c>m_fCurrentOpacity</c>).</summary>
    public float Current { get; private set; }

    /// <summary>
    /// A window's start (<c>ChatInterface::ChatInterface</c>, 11.6096 0x004F51B0: default and current 0.5, active 1.0, read from the exe in D55; <c>gmMainChatUI::gmMainChatUI</c>, 0x004CDD60, sets the main
    /// chat's default and current to 1.0): the main chat (ids 1 and 8) stays opaque until an opacity is applied.
    /// </summary>
    public static ChatWindowOpacity Start(uint windowId)
    {
        var idle = windowId is 1 or 8 ? GameChatWindow.ActiveOpacity : GameChatWindow.DefaultOpacity;
        return new ChatWindowOpacity { Default = idle, Current = idle, Active = GameChatWindow.ActiveOpacity };
    }

    /// <summary>
    /// <c>ChatInterface::SetDefaultOpacity</c> (11.6096 0x004F4820): store it; a lower active opacity is raised to it; an idle window shows it now. True when the current opacity changed.
    /// </summary>
    public bool SetDefault(float value, bool active)
    {
        Default = value;
        if (Active < value)
        {
            Active = value;
        }

        return !active && Set(value);
    }

    /// <summary>
    /// <c>ChatInterface::SetActiveOpacity</c> (11.6096 0x004F48A0): store it; a higher default opacity is lowered to it; an active window shows it now. True when the current opacity changed.
    /// </summary>
    public bool SetActive(float value, bool active)
    {
        Active = value;
        if (Default > value)
        {
            Default = value;
        }

        return active && Set(value);
    }

    /// <summary>
    /// One frame of <c>ChatInterface::ListenToGlobalMessage</c>: active, the current opacity rises by the step and stops at the active opacity once at or above it; idle, it falls by the step and
    /// stops at the default once at or below it. True when it changed.
    /// </summary>
    public bool Step(bool active)
    {
        var step = FadeStep * Math.Abs(Active - Default);
        var next = active ? Current + step : Current - step;
        if (active && next >= Active)
        {
            next = Active;
        }
        else if (!active && next <= Default)
        {
            next = Default;
        }

        return Set(next);
    }

    private bool Set(float value)
    {
        if (value == Current)
        {
            return false;
        }

        Current = value;
        return true;
    }
}

// The window's side of the fade: ChatInterface::SetOpacity (11.6096 0x004F3D80) gives the window's own surface the opacity (UISurfaceObject::SetMaterialOpacity, 0x00695040: that surface alone, so
// a child with its own surface, the log, keeps its own).
public sealed partial class GameChatWindow
{
    private ChatWindowOpacity _opacity;
    private bool _opacityShown;

    /// <summary>The window's opacities now.</summary>
    public ChatWindowOpacity Opacity => _opacity;

    /// <summary>True while the window is active for the fade: the mouse over it or a descendant (the UIRegion flag bit 4), or its entry focused (<c>IsTextEntryFocused</c>).</summary>
    public bool IsFadeActive => Window.IsMouseOver || IsTextEntryFocused;

    /// <summary><c>ChatInterface::SetDefaultOpacity</c>: the idle opacity.</summary>
    public void SetDefaultOpacity(float value)
    {
        if (_opacity.SetDefault(value, IsFadeActive))
        {
            ShowOpacity();
        }
    }

    /// <summary><c>ChatInterface::SetActiveOpacity</c>: the active opacity.</summary>
    public void SetActiveOpacity(float value)
    {
        if (_opacity.SetActive(value, IsFadeActive))
        {
            ShowOpacity();
        }
    }

    /// <summary>Once per frame (<see cref="GameChat.Update"/>): the fade's step. Evaluating every frame gives retail's values: its target changes only when a mouse or focus message would have registered it.</summary>
    public void UseTime()
    {
        if (_opacity.Step(IsFadeActive) || !_opacityShown)
        {
            ShowOpacity();
        }
    }

    private void ShowOpacity()
    {
        _opacityShown = true;
        if (!Window.OwnsSurface)
        {
            _manager.LogOnce($"chat:opacity:{Window.ElementId:X8}", LogSeverity.Error, $"TODO(chat-opacity-surface): chat window 0x{Window.ElementId:X8} has no surface of its own; its opacity is not shown (retail's chat windows all own one)");
            return;
        }

        Window.SetSurfaceAlpha(_opacity.Current);
    }
}
