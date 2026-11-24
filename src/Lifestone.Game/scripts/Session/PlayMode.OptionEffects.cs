using Lifestone.Client.Play;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.RetailUi.Screens;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Sky;
using Lifestone.Data.World;
using Lifestone.Game.Core;
using Lifestone.Game.Player;

namespace Lifestone.Game.Sessions;

/// <summary>
/// The character options' effects that live in play mode (docs/retail-ui.md sections 21.8 and 23.8): run by default followed live (<c>ACCmdInterp::RecvNotice_PlayerOptionChanged</c> 11.6096 0x0058C100),
/// the sky's three options (<c>CPlayerModule::OnInitialize</c> 0x0059B6A0 and <c>OnChanged</c> 0x0059B8F0), AutoTarget's triggers, ViewCombatTarget's camera, and the combat window's selection-change
/// cancel of a repeating run (<c>ClientCombatSystem::RecvNotice_SelectionChanged</c> 0x0056CAD0). Attached when the player is built, detached when it is torn down.
/// </summary>
public sealed partial class PlayMode
{
    private IDisposable? _optionEffectsSubscription;
    private string? _skyOptionsDescribed;
    private Action<uint, uint>? _selectionCancel;

    /// <summary>The sky (for the play checks).</summary>
    internal Lifestone.Game.World.Sky.SkyController? Sky => _sky;

    /// <summary>AutoTarget's triggers over the current player; null while there is none.</summary>
    internal AutoTargetTriggers? AutoTargets { get; private set; }

    /// <summary>ViewCombatTarget's camera tracking over the current player; null while there is none.</summary>
    internal CombatTargetTracking? TargetTracking { get; private set; }

    // FinishPlayerBuild: the effects over the new rig.
    private void AttachOptionEffects(PlayerRig rig)
    {
        DetachOptionEffects();
        var session = _host.Session!;
        _optionEffectsSubscription = session.Events.Subscribe<QualitiesChanged>(OnOptionEffectsQualities);
        ApplyRunByDefault(rig);
        ApplySkyOptions();

        AutoTargets = new AutoTargetTriggers(session, Selection, () => session.Clock.Now, GodotLogSink.Instance)
        {
            ClosestCompassItem = () => ShellWorldKeys()?.ClosestCompassItem() ?? 0, // the shell of the moment: it is built again at each world entry
        };
        AutoTargets.Attach();

        var camera = rig.Controller.CameraModel;
        camera.TargetFrame = TrackedTargetFrame;
        TargetTracking = new CombatTargetTracking(session, Selection, camera);
        TargetTracking.Attach();

        // RecvNotice_SelectionChanged reaches the combat window's driver at once, also between two swings when its tick is not registered.
        _selectionCancel = (_, _) => CombatWindow()?.Attacks?.OnSelectionChanged();
        Selection.Changed += _selectionCancel;
    }

    // TearDown: before the rig goes.
    private void DetachOptionEffects()
    {
        _optionEffectsSubscription?.Dispose();
        _optionEffectsSubscription = null;
        AutoTargets?.Dispose();
        AutoTargets = null;
        TargetTracking?.Dispose();
        TargetTracking = null;
        if (_selectionCancel is not null)
        {
            Selection.Changed -= _selectionCancel;
            _selectionCancel = null;
        }
    }

    // The tracked target's place: the body the avatar set draws (retail reads the physics object's position).
    private bool TrackedTargetFrame(uint guid, out CellFrame frame)
    {
        if (_avatars is { } avatars && avatars.TryGetBody(guid, out var body) && body.InWorld)
        {
            frame = body.Position;
            return true;
        }

        frame = default;
        return false;
    }

    private GameWorldKeys? ShellWorldKeys() => (_ui?.Screens?.Flow.CurrentScreen as GamePlayScreen)?.PanelControllers?.WorldKeys;

    private GameCombatPanel? CombatWindow() =>
        (_ui?.Screens?.Flow.CurrentScreen as GamePlayScreen)?.Root?.GetChildRecursive(GameCombatPanel.WindowId) as GameCombatPanel;

    private void OnOptionEffectsQualities(in QualitiesChanged change)
    {
        if (change.Change is not (QualityChange.Options or QualityChange.Description))
        {
            return;
        }

        if (_rig is { } rig)
        {
            ApplyRunByDefault(rig);
        }

        ApplySkyOptions();
    }

    /// <summary>The character's ToggleRun option to the rig's controller and the scripted movement's binding, when it changed.</summary>
    private void ApplyRunByDefault(PlayerRig rig)
    {
        var on = RunByDefaultOf(_host.Session!.State.Self.Qualities);
        var controller = rig.Controller.Walker.Controller;
        if (controller.Options.RunByDefault == on)
        {
            return;
        }

        controller.SetRunByDefault(on);
        if (_boundMove is { } move && !move.UpdateRunByDefault(controller, on))
        {
            Log.Info(LogCategory, move.IsBound
                ? "the ToggleRun option changed while another walker holds the movement: the player's controller has it now, and a lease over it gives the movement back with it"
                : "the ToggleRun option changed while no walker holds the movement: the player's controller has it now");
        }

        Log.Info(LogCategory, $"run by default is now {(on ? "on" : "off")} (the character's {PlayerOptionTable.ToggleRun.Name} option)");
    }

    /// <summary>The sky's three options from the character's words (the description's; the offline player keeps the defaults); <c>--weather=off</c> still wins.</summary>
    private void ApplySkyOptions()
    {
        if (_sky is not { Director: { } director } sky || _host?.Session is not { } session || !session.State.Self.Qualities.IsKnown)
        {
            return;
        }

        var q = session.State.Self.Qualities;
        WorldOptionEffects.Apply(director, q.CharacterOptions1, q.CharacterOptions2, sky.Options.Weather);
        var described = WorldOptionEffects.Describe(director);
        if (described != _skyOptionsDescribed)
        {
            _skyOptionsDescribed = described;
            Log.Info(LogCategory, "the sky follows the character's options: " + described);
        }
    }
}
