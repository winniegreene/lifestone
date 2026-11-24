using Lifestone.Client.Camera;
using Lifestone.Client.RetailUi.Options;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Play;

/// <summary>
/// The ViewCombatTarget option's camera (docs/retail-ui.md section 23.8): <c>ClientCombatSystem::UpdateTargetTracking</c> (11.6096 0x0056B690) tracks the attack target when the option is on, the combat
/// mode is melee or missile and the attack target (<see cref="AutoTargetTriggers.AttackTarget"/>: a selected part gives its owner) can be attacked (<see cref="AutoTargetTriggers.IsAttackable(GameState, uint)"/>), and stops otherwise (<see cref="ChaseCameraModel.TrackTarget"/>). It runs on the option's
/// change, the combat mode's and each selection change, as retail's three callers do.
/// </summary>
public sealed class CombatTargetTracking : IDisposable
{
    private readonly IGameSessionView _session;
    private readonly ObjectSelection _selection;
    private readonly ChaseCameraModel _camera;
    private readonly SubscriptionSet _subscriptions = new();
    private bool _attached;

    /// <summary>The tracking over the play host's <paramref name="selection"/> and the rig's <paramref name="camera"/>.</summary>
    public CombatTargetTracking(IGameSessionView session, ObjectSelection selection, ChaseCameraModel camera)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _selection = selection ?? throw new ArgumentNullException(nameof(selection));
        _camera = camera ?? throw new ArgumentNullException(nameof(camera));
    }

    /// <summary>The object tracked now, 0 for none.</summary>
    public uint Tracked => _camera.TrackedTarget;

    /// <summary>Subscribes and applies the rule once.</summary>
    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _attached = true;
        _subscriptions.Add(_session.Events.Subscribe<QualitiesChanged>(OnQualities));
        _subscriptions.Add(_session.Events.Subscribe<CombatModeChanged>(OnCombatMode));
        _selection.Changed += OnSelection;
        Update();
    }

    /// <summary><c>UpdateTargetTracking</c>: the rule applied to the state now.</summary>
    public void Update()
    {
        var state = _session.State;
        var q = state.Self.Qualities;
        var on = (q.CharacterOptions1 & PlayerOptionTable.ViewCombatTarget.Mask) != 0;
        var target = AutoTargetTriggers.AttackTarget(state, _selection.Selected); // UpdateTargetTracking tracks GetAttackTarget (0x0056B630): a selected part's owner
        var tracked = on && q.CombatMode is CombatModes.Melee or CombatModes.Missile && AutoTargetTriggers.IsAttackable(state, target) ? target : 0u;
        _camera.TrackTarget(tracked);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        if (_attached)
        {
            _selection.Changed -= OnSelection;
            _attached = false;
        }

        _camera.TrackTarget(0);
    }

    private void OnQualities(in QualitiesChanged e)
    {
        if (e.Change is QualityChange.Options or QualityChange.Description)
        {
            Update();
        }
    }

    private void OnCombatMode(in CombatModeChanged e) => Update();

    private void OnSelection(uint previous, uint current) => Update();
}
