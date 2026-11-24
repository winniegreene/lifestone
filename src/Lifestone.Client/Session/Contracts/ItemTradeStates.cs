namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The client-side trade state of objects (<see cref="GameState.TradeStates"/>): retail's <c>ACCWeenieObject</c> trade state, set by
/// <c>ACCWeenieObject::SetTradeState</c> (11.6096 0x0058CF70), which the client keeps and the server never sends. The salvage window sets state 1 on
/// each item it lists (<c>gmSalvageUI::_AddItem</c> 0x004CBEC0) and 0 when the item leaves the list; retail's secure trade window sets the same
/// state, so the store is shared with it.
/// </summary>
/// <remarks>
/// <para><b>A lock.</b> While an object's trade state is set, retail refuses to drop it, give it, move it into a container, merge it, use a tool on
/// it or use it (<c>ItemHolder::AttemptPlaceIn3D</c> 0x00589430, <c>AttemptToPlaceInContainer_IsContainerLegal</c> 0x005887E0,
/// <c>IsMergeAttemptLegal</c> 0x00587D60, <c>TargetCompatibleWithObject</c> 0x00588350, <c>UseObject</c> 0x005898B0). The Action API applies
/// those refusals (<see cref="TradeLockText"/>), so every path (the UI, shortcuts, the automation) has them.</para>
/// <para>Writes go only through <see cref="IActionApi.SetTradeState"/>; the store is emptied when the world is left, and an object the server
/// deletes loses its entry. Game thread only.</para>
/// </remarks>
public sealed class ItemTradeStates
{
    /// <summary>The state the salvage window (and a secure trade) sets: the item is being traded.</summary>
    public const int Trading = 1;

    private readonly Dictionary<uint, int> _states = [];

    /// <summary>An empty store. Only the session creates one.</summary>
    internal ItemTradeStates()
    {
    }

    /// <summary>Rises with every change: a cheap "did anything change" check for the UI's mark sweeps.</summary>
    public long Revision { get; private set; }

    /// <summary>How many objects have a state other than 0.</summary>
    public int Count => _states.Count;

    /// <summary>The objects whose state is not 0.</summary>
    public IEnumerable<uint> Objects => _states.Keys;

    /// <summary>The trade state of <paramref name="guid"/> (0: none).</summary>
    public int Get(uint guid) => _states.TryGetValue(guid, out var state) ? state : 0;

    /// <summary>True when <paramref name="guid"/>'s trade state is <see cref="Trading"/> (what most of retail's refusals test).</summary>
    public bool IsTrading(uint guid) => Get(guid) == Trading;

    /// <summary>True when <paramref name="guid"/> has any trade state (what the drop refusal tests).</summary>
    public bool Any(uint guid) => Get(guid) != 0;

    /// <summary>Sets <paramref name="guid"/>'s state (0 removes it). Returns true when it changed.</summary>
    internal bool Set(uint guid, int state)
    {
        if (guid == 0)
        {
            return false;
        }

        if (state == 0 ? !_states.Remove(guid) : _states.TryGetValue(guid, out var was) && was == state)
        {
            return false;
        }

        if (state != 0)
        {
            _states[guid] = state;
        }

        Revision++;
        return true;
    }

    /// <summary>Forgets every state (the world was left).</summary>
    internal void Clear()
    {
        if (_states.Count > 0)
        {
            _states.Clear();
            Revision++;
        }
    }
}

/// <summary>
/// Retail's refusal lines for an object whose trade state is set, and the two of the inventory-request check, each shown on the spew box (text type 0x1A) with the object's
/// name. The literals are retail's client strings; <c>%s</c> is the object's name.
/// </summary>
public static class TradeLockText
{
    /// <summary><c>ItemHolder::AttemptPlaceIn3D</c> (11.6096 0x00589430): a drop on the ground or a give, any trade state.</summary>
    public const string DropFormat = "You are trading the {0}, it cannot be dropped";

    /// <summary><c>ItemHolder::AttemptToPlaceInContainer_IsContainerLegal</c> (0x005887E0): a move into a container being traded; the name is the container's.</summary>
    public const string MoveFormat = "The {0} is being traded";

    /// <summary><c>ItemHolder::IsMergeAttemptLegal</c> (0x00587D60): a stack merge, either stack.</summary>
    public const string Merge = "You cannot merge items while they are being traded.";

    /// <summary><c>ItemHolder::TargetCompatibleWithObject</c> (0x00588350): a tool or a stone used on an object being traded; the name is the tool's.</summary>
    public const string TargetFormat = "You can't use the {0} on an item you are trading";

    /// <summary><c>ItemHolder::UseObject</c> (0x005898B0): a use of the object itself (a plain use, or a tool, stone or bag used on a target).</summary>
    public const string UseFormat = "You cannot use the {0} because you are trading it";

    /// <summary><c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c> (0x0058DE80): a use or a move while an attack is in progress.</summary>
    public const string WhileAttacking = "You cannot move or use an item while attacking";

    /// <summary><c>ACCWeenieObject::IsPlayerReadyToMakeInventoryRequest</c> (0x0058DE80): a use or a move while another inventory request is pending.</summary>
    public const string OneAtATime = "You can only move or use one item at a time";

    /// <summary>The line of <paramref name="format"/> for the object named <paramref name="name"/>.</summary>
    public static string For(string format, string name) => string.Format(System.Globalization.CultureInfo.InvariantCulture, format, name);
}
