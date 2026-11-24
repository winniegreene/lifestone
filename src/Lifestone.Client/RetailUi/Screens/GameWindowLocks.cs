using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.RetailUi.Core;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Radar;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.RetailUi.Screens;

/// <summary>
/// The UI lock (<c>PlayerModule::LockUI</c>, 11.6096 0x005D4330; docs/retail-ui.md section 21.4, "The lock"): applies each lockable window's <c>UpdateLockedStatus</c> when the player description
/// arrives and whenever the lock changes, and toggles the lock for the radar's lock button (and for the <c>@lockui</c> command, <c>ClientCommunicationSystem::DoLockUI</c> 0x00571180).
/// </summary>
/// <remarks>
/// The lock lives in the character's options word 2 (<see cref="WindowLockRules.LockUiMask"/>), which the server stores, so a lock set in one login is set in the next. The look is polled at the
/// radar's update (<see cref="GameRadar.Updated"/>): a bit test while nothing changed. The lock is sent alone at once, as retail sends it (GameAction 0x0005 {0x33, value}, through
/// <see cref="GameOptions.TrySet"/>: the option is auto-save).
/// </remarks>
public sealed class GameWindowLocks : IUiLockCommands
{
    private const string Category = "retailui";

    private readonly UiElementManager _manager;
    private readonly IGameSessionView _session;
    private readonly GameOptions _options;
    private readonly GameRadar? _radar;
    private readonly List<(WindowLockSet Set, UiElement Window)> _found = [];
    private readonly List<(UiElement?[] Bars, UiElement?[] Fields)> _elements = [];

    /// <summary>The lock over the windows of <paramref name="root"/> (the gameplay root) and <paramref name="radar"/>.</summary>
    public GameWindowLocks(UiElementManager manager, IGameSessionView session, GameOptions options, UiElement root, GameRadar? radar)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(root);
        _manager = manager;
        _session = session;
        _options = options;
        _radar = radar;
        foreach (var set in WindowLockRules.Windows)
        {
            var window = root.GetChildRecursive(set.WindowId);
            if (window is null || window.ClassId != set.ClassId)
            {
                manager.LogOnce($"locks:window:{set.WindowId:X8}", LogSeverity.Error,
                    $"TODO(s18-window-lock-layout): {set.RetailClass} window {set.WindowId:X8} is {(window is null ? "missing from the layout" : $"class {window.ClassId:X8}, not {set.ClassId:X8}")}; the UI lock leaves it as it is");
                continue;
            }

            _found.Add((set, window));
            _elements.Add((Children(window, set, set.Bars), Children(window, set, set.LockedFields)));
        }

        if (radar is not null)
        {
            radar.LockClicked += OnLockClicked;
            radar.Updated += Refresh;
        }
    }

    /// <summary>The look applied now: true when the windows show their locked borders.</summary>
    public bool Locked { get; private set; }

    /// <summary>True once the look was applied from the player's options (the description's, or a toggle's pending word).</summary>
    public bool Applied { get; private set; }

    /// <summary>How many times the look was applied.</summary>
    public int Applies { get; private set; }

    /// <summary>How many times the lock was toggled.</summary>
    public int Toggles { get; private set; }

    /// <summary>The windows of <see cref="WindowLockRules.Windows"/> the layout has.</summary>
    public IReadOnlyList<(WindowLockSet Set, UiElement Window)> Found => _found;

    /// <summary>
    /// Each window's <c>UpdateLockedStatus</c> as retail runs it at <c>UpdateFromPlayerModule</c> and on global message 13: once the description is known, when nothing was applied yet or the
    /// option differs from the look, the look follows the option.
    /// </summary>
    public void Refresh()
    {
        if (_session.State.Self.Qualities.IsKnown)
        {
            Follow();
        }
    }

    /// <summary>
    /// <c>PlayerModule::SetLockUI(!LockUI)</c> (0x005D4340) and the broadcast of message 13: the lock flips, is sent, and every window's look follows at once. Before the description the toggle is
    /// sent as well, as retail's radar sends it whenever a player system exists (<c>gmRadarUI::ListenToElementMessage</c> 0x004D8210), and the windows follow it at once, as each window's
    /// <c>UpdateLockedStatus</c> reads <c>PlayerModule::LockUI</c> with no test of the description (<c>gmRadarUI::UpdateLockedStatus</c> 0x004D82E0); the description then replaces the word. False,
    /// with nothing changed, when the send is refused.
    /// </summary>
    public bool ToggleLock()
    {
        var next = !_options.Get(WindowLockRules.LockUi);
        if (!SendLock(next))
        {
            return false;
        }

        Toggles++;
        Follow(); // the options' pending words already read the new value
        return true;
    }

    private void Follow()
    {
        var locked = _options.Get(WindowLockRules.LockUi);
        if (Applied && locked == Locked)
        {
            return;
        }

        Apply(locked);
    }

    // The button's release left it in its pressed state, which has no image (it has no Normal state); a toggle that changed nothing puts the lock's look back.
    private void OnLockClicked()
    {
        if (!ToggleLock() && _radar?.LockedLook is { } look)
        {
            _radar.UpdateLockedStatus(look);
        }
    }

    // CPlayerModule::OnChanged (0x0059B8F0) finds option 0x33 auto-saved (IsAutoSaveOption 0x0059B600) and sends Event_PlayerOptionChangedEvent (0x006A2330): GameAction 0x0005 {0x33, value}.
    private bool SendLock(bool locked) => _options.TrySet(WindowLockRules.LockUi, locked);

    private void Apply(bool locked)
    {
        for (var i = 0; i < _found.Count; i++)
        {
            if (_found[i].Window is UiFloatyExamination examination)
            {
                examination.UpdateLockedStatus(locked);
                continue;
            }

            if (_found[i].Window is UiFloatyPowerBar powerBar)
            {
                powerBar.UpdateLockedStatus(locked);
                continue;
            }

            var (bars, fields) = _elements[i];
            foreach (var bar in bars)
            {
                bar?.SetVisible(!locked);
            }

            foreach (var field in fields)
            {
                field?.SetVisible(locked);
            }
        }

        _radar?.UpdateLockedStatus(locked);
        Locked = locked;
        Applied = true;
        Applies++;
        _manager.Services.Log.Info(Category, $"the UI is {(locked ? "locked" : "unlocked")}: {_found.Count} windows");
        _manager.BroadcastGlobalMessage(UiGlobalMessageIds.LockUiChanged, 0);
    }

    private UiElement?[] Children(UiElement window, WindowLockSet set, IReadOnlyList<uint> ids)
    {
        var found = new UiElement?[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            found[i] = window.GetChildRecursive(ids[i]);
            if (found[i] is null)
            {
                _manager.LogOnce($"locks:border:{ids[i]:X8}", LogSeverity.Error, $"TODO(s18-window-lock-layout): {set.RetailClass} window {set.WindowId:X8} has no border {ids[i]:X8}; the UI lock skips it");
            }
        }

        return found;
    }
}
