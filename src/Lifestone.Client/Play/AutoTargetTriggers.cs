using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Play;

/// <summary>
/// The AutoTarget option's three triggers (docs/retail-ui.md section 23.8): <c>ClientCombatSystem::AutoTarget</c> (11.6096 0x0056C9D0) selects the player's attacker when it hit or was evaded less
/// than 15 s ago, else the closest compass item (<c>CPlayerSystem::SelectNext</c> 0x00560710, the world keys' search, through <see cref="ClosestCompassItem"/>). Its callers, all in melee or missile mode
/// with the option on: a defender notice (0x01B2, 0x01B4) with nothing selected, entering melee or missile with no attackable selection (<c>SetCombatMode</c> 0x0056CB80), and the selection becoming
/// nothing (<c>RecvNotice_SelectionChanged</c> 0x0056CAD0) unless the player let it go on purpose (<see cref="NoteWillinglyLost"/>: Escape's deselect). Entering melee or missile also lets go of a
/// selection that is not an attack target, or moves it to the owner of the part selected, whatever the option says (<see cref="AttackTarget"/>).
/// </summary>
/// <remarks>
/// Lifestone choices: a clear while the player is not present (a teleport, the log off, portal space) never auto-targets (retail would auto-target into the world being replaced as the old one's objects
/// leave range); retail's own log-off flag (<c>ClientUISystem::CleanUpGameUI</c> 0x00565640) is covered by that. Not built: the flag test on the attacker (<c>TODO(m3-autotarget-attacker-flag)</c>)
/// and the player-killer branch of the attackable rule (<c>TODO(m3-attackable-rule)</c>).
/// </remarks>
public sealed class AutoTargetTriggers : IDisposable
{
    /// <summary>The seconds a defender notice keeps the attacker the auto-target's choice (the literal in <c>ClientCombatSystem::AutoTarget</c> 0x0056C9D0).</summary>
    public const double AttackerWindowSeconds = 15.0;

    /// <summary>The player's instance id that holds the attacker (CurrentAttacker; ACE sends it in a 0x02D9 from <c>Player_Combat.cs</c>).</summary>
    public const uint CurrentAttackerKey = 11;

    /// <summary>The ObjectDescriptionFlags bit of a free player killer (<c>BF_FREE_PKSTATUS</c>; ACE <c>ObjectDescriptionFlag.FreePkStatus</c> 0x200000), read by <c>ObjectIsAttackable</c>.</summary>
    public const uint FreePkStatusFlag = 0x200000;

    // ItemType's creature bit (ACE ItemType.Creature 0x10).
    private const uint CreatureItemType = ItemTypeIds.Creature;

    private readonly IGameSessionView _session;
    private readonly ObjectSelection _selection;
    private readonly Func<double> _clock;
    private readonly ILogSink _log;
    private readonly SubscriptionSet _subscriptions = new();
    private bool _willinglyLost;
    private bool _attached;
    private bool _selectNextLogged;
    private bool _attackerFlagLogged;
    private bool _playerRuleLogged;

    /// <summary>The triggers over <paramref name="session"/> and the play host's <paramref name="selection"/>; <paramref name="clock"/> is the session's time in seconds.</summary>
    public AutoTargetTriggers(IGameSessionView session, ObjectSelection selection, Func<double> clock, ILogSink log)
    {
        _session = session ?? throw new ArgumentNullException(nameof(session));
        _selection = selection ?? throw new ArgumentNullException(nameof(selection));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _log = log ?? throw new ArgumentNullException(nameof(log));
    }

    /// <summary>
    /// The closest compass item (<c>CPlayerSystem::SelectNext(closer, extreme, compass item)</c> 0x00560710): the object to select, 0 for none. The play host sets it to the shell's world keys'
    /// <see cref="RetailUi.Panels.GameWorldKeys.ClosestCompassItem"/>; null (no shell) selects nothing and says so once.
    /// </summary>
    public Func<uint>? ClosestCompassItem { get; set; }

    /// <summary>How many times an auto-target selected something.</summary>
    public int Selections { get; private set; }

    /// <summary>Subscribes to the session and the selection.</summary>
    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _attached = true;
        _subscriptions.Add(_session.Events.Subscribe<AutoTargetRequested>(OnAutoTargetRequested));
        _subscriptions.Add(_session.Events.Subscribe<CombatModeChanged>(OnCombatModeChanged));
        _selection.Changed += OnSelectionChanged;
    }

    /// <summary>
    /// The player let the selection go on purpose (Escape's deselect, <c>ClientUISystem::OnAction</c> 0x00565930, which sets <c>targetWillinglyLost</c> before the clear): the next clear does not
    /// auto-target. The shell's world keys call it just before the clear (<see cref="RetailUi.Panels.GameWorldKeys.SelectionWillinglyLost"/>).
    /// </summary>
    public void NoteWillinglyLost() => _willinglyLost = true;

    /// <inheritdoc/>
    public void Dispose()
    {
        _subscriptions.Dispose();
        if (_attached)
        {
            _selection.Changed -= OnSelectionChanged;
            _attached = false;
        }
    }

    /// <summary>
    /// <c>ClientCombatSystem::GetAttackTarget</c> (0x0056B630) gives a target and <c>ObjectIsAttackable</c> (0x0056B340) passes it: a known creature that is neither the player nor held by the
    /// player, and then the free player-killer bit (<see cref="FreePkStatusFlag"/>) on it or on the player, else, for a creature that is not a player, its attackable bit
    /// (<see cref="WorldObjectTable.AttackableFlag"/>; a town NPC has it clear), which retail reads only when one further weenie field is clear (a field Lifestone does not identify, so the bit
    /// is read always). A player target is refused unless a free player-killer bit is set: retail's player-killer tests are not read
    /// (<paramref name="playerRuleUnread"/>, <c>TODO(m3-attackable-rule)</c>).
    /// </summary>
    public static bool IsAttackable(GameState state, uint guid, out bool playerRuleUnread)
    {
        ArgumentNullException.ThrowIfNull(state);
        playerRuleUnread = false;
        if (guid == 0 || guid == state.Self.Guid || !state.Objects.TryGet(guid, out var o))
        {
            return false;
        }

        if ((o.ItemType & CreatureItemType) == 0 || o.ContainerId == state.Self.Guid || o.WielderId == state.Self.Guid)
        {
            return false;
        }

        var flags = o.DescriptionFlags;
        if ((flags & FreePkStatusFlag) != 0 || (state.Objects.TryGet(state.Self.Guid, out var me) && (me.DescriptionFlags & FreePkStatusFlag) != 0))
        {
            return true;
        }

        if ((flags & WorldObjectTable.PlayerFlag) != 0)
        {
            playerRuleUnread = true;
            return false;
        }

        return (flags & WorldObjectTable.AttackableFlag) != 0;
    }

    /// <inheritdoc cref="IsAttackable(GameState, uint, out bool)"/>
    public static bool IsAttackable(GameState state, uint guid) => IsAttackable(state, guid, out _);

    /// <summary>
    /// <c>ClientCombatSystem::GetAttackTarget</c> (11.6096 0x0056B630): the object an attack on <paramref name="selected"/> aims at. 0 for nothing selected, an unknown object or one the player owns
    /// (<c>ACCWeenieObject::IsOwnedByPlayer</c> 0x0058DF90, the player himself included); the parent's guid for an attached part, or 0 when the parent is unknown; else the selection.
    /// </summary>
    public static uint AttackTarget(GameState state, uint selected)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (selected == 0 || !state.Objects.TryGet(selected, out var o) || RetailUi.Panels.GameWorldKeys.IsOwnedByObject(state, selected, state.Self.Guid))
        {
            return 0;
        }

        if (o.Parent is { } parent)
        {
            return state.Objects.Contains(parent.ParentGuid) ? parent.ParentGuid : 0;
        }

        return selected;
    }

    private bool Attackable(uint guid)
    {
        var attackable = IsAttackable(_session.State, guid, out var playerRuleUnread);
        if (playerRuleUnread && !_playerRuleLogged)
        {
            _playerRuleLogged = true;
            _log.Info(SessionLog.Category, $"TODO(m3-attackable-rule): 0x{guid:X8} is a player; retail's ObjectIsAttackable (0x0056B340) reads both players' player-killer status, which Lifestone does not, so the player counts as not attackable");
        }

        return attackable;
    }

    private bool InMeleeOrMissileWithTheOption()
    {
        var q = _session.State.Self.Qualities;
        return q.CombatMode is CombatModes.Melee or CombatModes.Missile && q.AutoTarget;
    }

    // The reducer tests the mode and the option; the handlers' test of an empty selection is here.
    private void OnAutoTargetRequested(in AutoTargetRequested e)
    {
        if (_selection.Selected == 0)
        {
            AutoTarget();
        }
    }

    private void OnCombatModeChanged(in CombatModeChanged e)
    {
        if (e.Mode is not (CombatModes.Melee or CombatModes.Missile))
        {
            return;
        }

        // ClientCombatSystem::SetCombatMode (11.6096 0x0056CB80), whatever the AutoTarget option says: unless the player has himself selected, a selection that is not an attack target is let
        // go and a part gives way to its owner. The clear is not the player's own, so it may auto-target as any clear does (RecvNotice_SelectionChanged).
        var state = _session.State;
        var selected = _selection.Selected;
        if (selected != state.Self.Guid)
        {
            var target = AttackTarget(state, selected);
            if (!Attackable(target))
            {
                if (selected != 0)
                {
                    _log.Info(SessionLog.Category, $"combat mode: 0x{selected:X8} is not an attack target, so the selection is let go (SetCombatMode)");
                    _selection.Clear();
                }
            }
            else if (selected != target)
            {
                _log.Info(SessionLog.Category, $"combat mode: the part 0x{selected:X8} gives way to its owner 0x{target:X8} (SetCombatMode)");
                _selection.Select(target);
            }
        }

        if (state.Self.Qualities.AutoTarget && !Attackable(AttackTarget(state, _selection.Selected)))
        {
            AutoTarget();
        }
    }

    private void OnSelectionChanged(uint previous, uint current)
    {
        if (current != 0)
        {
            return;
        }

        if (_willinglyLost)
        {
            _willinglyLost = false; // RecvNotice_SelectionChanged reads the flag once and resets it
            return;
        }

        if (_session.State.Self.Travel == SelfTravel.Present && InMeleeOrMissileWithTheOption())
        {
            AutoTarget();
        }
    }

    // ClientCombatSystem::AutoTarget (0x0056C9D0).
    private void AutoTarget()
    {
        var state = _session.State;
        var attacker = state.Self.Qualities.TryGetInstanceId(CurrentAttackerKey, out var id) ? id : 0u;
        if (attacker != 0 && _clock() - state.Self.LastAttackedAt < AttackerWindowSeconds && state.Objects.Contains(attacker)) // both defender handlers write the time (SelfState.LastAttackedAt)
        {
            if (!_attackerFlagLogged)
            {
                _attackerFlagLogged = true;
                _log.Info(SessionLog.Category, "TODO(m3-autotarget-attacker-flag): retail's AutoTarget (0x0056C9D0) also refuses an attacker whose weenie object has one further field set, a field Lifestone does not identify; the attacker is selected without that test");
            }

            Select(attacker, "the attacker");
            return;
        }

        if (ClosestCompassItem is not { } closest)
        {
            if (!_selectNextLogged)
            {
                _selectNextLogged = true;
                _log.Warn(SessionLog.Category, "no attacker in the last 15 s; retail selects the closest compass item (CPlayerSystem::SelectNext 0x00560710), but no shell's world keys search for it here (AutoTargetTriggers.ClosestCompassItem is not set), so nothing is selected");
            }

            return;
        }

        var next = closest();
        if (next != 0)
        {
            Select(next, "the closest compass item");
        }
    }

    private void Select(uint guid, string what)
    {
        if (_selection.Select(guid))
        {
            Selections++;
            _log.Info(SessionLog.Category, $"auto-target: {what} 0x{guid:X8} is selected (the AutoTarget option)");
        }
    }
}
