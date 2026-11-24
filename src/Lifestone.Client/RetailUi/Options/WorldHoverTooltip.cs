using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Ui;

namespace Lifestone.Client.RetailUi.Options;

/// <summary>
/// The ShowTooltips option's world tooltip (docs/retail-ui.md section 21.8): <c>UIElement_SmartBoxWrapper::RecvNotice_SmartBoxObjectFound</c> (11.6096 0x004E6760) makes the world view's tooltip the
/// name of the object under the pointer when it changes (<see cref="RetailObjectName"/>: <c>ACCWeenieObject::GetObjectName</c> 0x0058F510, name type 2),
/// and clears it otherwise; an unknown or UiHidden object counts as none; with a drag
/// under way and the mouse in the viewport the tooltip is restarted at the mouse at once (<c>UIElementManager::ResetTooltip</c> 0x0045C440, <c>UIElement::StartTooltipAtMouse</c> 0x00460E50).
/// The object under the pointer is S01's hover search (<see cref="FoundObject"/>). Turning the option off clears the tooltip (retail keeps it until the object changes: <c>--retail-option-stale-text</c>).
/// </summary>
internal sealed class WorldHoverTooltip : IUiTickTarget, IDisposable
{
    private readonly UiElementManager _manager;
    private readonly UiElement _viewport;
    private readonly GameOptions _options;
    private readonly IGameSessionView _session;
    private uint _found;
    private bool _on;
    private bool _registered;
    private bool _hoverTodoLogged;

    public WorldHoverTooltip(UiElementManager manager, UiElement viewport, GameOptions options, IGameSessionView session)
    {
        _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        _viewport = viewport ?? throw new ArgumentNullException(nameof(viewport));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _on = options.Get(PlayerOptionTable.ShowTooltips);
        _manager.RegisterTick(this);
        _registered = true;
    }

    /// <summary>The object under the pointer (<see cref="UiCursorState.FoundObject"/>, set by <see cref="OptionEffectsController"/>), 0 for none; null shows no tooltip and logs the TODO once.</summary>
    public Func<uint>? FoundObject { get; set; }

    /// <summary>The tooltip text set last (null: none).</summary>
    public string? Shown { get; private set; }

    /// <inheritdoc/>
    public void Tick(double now)
    {
        if (FoundObject is not { } provider)
        {
            if (!_hoverTodoLogged)
            {
                _hoverTodoLogged = true;
                _manager.Services.Log.Info(UiElementManager.Category, "TODO(s23-world-tooltip-hover): the world tooltip was given no hover object (UiCursorState.FoundObject); the world view shows no name tooltip");
            }

            return;
        }

        var found = provider();
        if (found != 0 && (!_session.State.Objects.TryGet(found, out var hit) || (hit.DescriptionFlags & ItemUseRules.DescUiHidden) != 0))
        {
            found = 0; // RecvNotice_SmartBoxObjectFound sets the smart box's found object to none for an unknown or UiHidden object
        }

        var on = _options.Get(PlayerOptionTable.ShowTooltips);
        var optionOff = _on && !on;
        _on = on;
        if (found == _found && !optionOff)
        {
            return; // RecvNotice_SmartBoxObjectFound runs only when the object changes
        }

        if (optionOff && found == _found && (_manager.Services.RetailGlitches & UiRetailGlitches.OptionStaleText) != 0)
        {
            return; // retail tests the option only on an object change: the name stays
        }

        _found = found;
        if (on && found != 0 && _session.State.Objects.TryGet(found, out var o))
        {
            var name = RetailObjectName.Appropriate(o, _manager.Services.MaterialName);
            Show(name.Length > 0 ? name : null);
            if (_manager.Input.Drag.Phase == UiDragPhase.Dragging && Inside(_manager.Input.MousePosition))
            {
                _manager.Input.StartTooltipAtMouse(_viewport, 0);
            }
        }
        else
        {
            Show(null);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_registered)
        {
            _manager.UnregisterTick(this);
            _registered = false;
        }
    }

    private void Show(string? name)
    {
        if (name == Shown)
        {
            return;
        }

        Shown = name;
        _viewport.SetTooltip(name is null ? null : UiStringRef.FromLiteral(name));
    }

    private bool Inside((int X, int Y) mouse)
    {
        var box = _viewport.ScreenBox;
        return mouse.X >= box.X0 && mouse.X <= box.X1 && mouse.Y >= box.Y0 && mouse.Y <= box.Y1;
    }
}
