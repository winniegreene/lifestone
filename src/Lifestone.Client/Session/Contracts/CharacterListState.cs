namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// The account's characters (<see cref="GameState.Characters"/>), kept in the server's order because a delete names a
/// character by its index in that order. F658 replaces the list; an F643 <c>Ok</c> appends the new character locally
/// (ACE does not resend F658 after a create); a restore clears the pending deletion.
/// </summary>
public sealed class CharacterListState
{
    private readonly List<CharacterSlot> _entries = [];

    /// <summary>An empty list. Only the session creates one.</summary>
    internal CharacterListState()
    {
    }

    /// <summary>The characters, in server order.</summary>
    public IReadOnlyList<CharacterSlot> Entries => _entries;

    /// <summary>How many characters the account may have (F658's slot count).</summary>
    public uint SlotCount { get; internal set; }

    /// <summary>The selected character (<see cref="IActionApi.SelectCharacter"/>), or 0 for none.</summary>
    public uint SelectedGuid { get; internal set; }

    /// <summary>
    /// S05: true when the last F658 said TurbineChat is in use (its <c>UseTurbineChat</c> word nonzero; ACE sends 1 while <c>use_turbine_chat</c> is on). Retail's
    /// <c>CPlayerSystem::Handle_Login__CharacterSet</c> (11.6096 0x00560440) starts the chat rooms from it and <c>CCommunicationSystem::IsUsingTurbineChat</c> (11.6096 0x00556ED0) reads it.
    /// </summary>
    public bool UseTurbineChat { get; internal set; }

    /// <summary>Rises by one with every change; 0 until the first F658 arrived.</summary>
    public int Version { get; internal set; }

    /// <summary>The reducer's list.</summary>
    internal List<CharacterSlot> Mutable => _entries;

    /// <summary>The index of <paramref name="guid"/> in <see cref="Entries"/>, or -1.</summary>
    /// <param name="guid">The character.</param>
    /// <returns>Its index in server order, or -1 when it is not in the list.</returns>
    public int IndexOf(uint guid)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Guid == guid)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>
    /// The character of a name (any case): the living one, else the first that is pending deletion, else null. A character made again shares the list with its old copy until the server drops that, and ACE lists the one that entered the world last
    /// first (AuthenticationHandler.SendConnectResponse), so a new copy that has not entered yet stands below the old one.
    /// </summary>
    /// <param name="name">The character's name.</param>
    public CharacterSlot? Named(string name)
    {
        CharacterSlot? pending = null;
        foreach (var slot in _entries)
        {
            if (string.Equals(slot.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                if (!slot.PendingDeletion)
                {
                    return slot;
                }

                pending ??= slot;
            }
        }

        return pending;
    }
}

/// <summary>One character of the list (F658's entry).</summary>
/// <param name="Guid">The character's object id.</param>
/// <param name="Name">The character's name.</param>
/// <param name="DeleteTimeout">The server's deletion field, raw: 0 for a normal character; anything else means pending
/// deletion (ACE always reports at least 1, so retail shows no countdown; owner decision D52).</param>
public readonly record struct CharacterSlot(uint Guid, string Name, uint DeleteTimeout)
{
    /// <summary>True when the character is pending deletion: it can be restored, not entered.</summary>
    public bool PendingDeletion => DeleteTimeout != 0;
}
