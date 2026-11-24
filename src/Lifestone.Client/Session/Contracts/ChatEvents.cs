namespace Lifestone.Client.Session.Contracts;

/// <summary>S05: the TurbineChat room ids changed (GameEvent 0x0295 kept in <see cref="GameState.ChatRooms"/>, or cleared at a world entry).</summary>
/// <param name="Known">True when the rooms are known.</param>
public readonly record struct ChatRoomsChanged(bool Known) : IGameEvent;

/// <summary>S05: the squelch database changed (GameEvent 0x01F4 kept in <see cref="GameState.Squelches"/>, or cleared at a world entry); retail's UpdateSquelchPanel notice (0x004DD27C).</summary>
/// <param name="Count">The squelched characters now.</param>
public readonly record struct SquelchesChanged(int Count) : IGameEvent;

/// <summary>S05: the server answered a TurbineChat request (the RESPONSE blob of 0xF7DE).</summary>
/// <param name="ContextId">The request's context id.</param>
/// <param name="HResult">0 for success.</param>
public readonly record struct TurbineChatAnswered(uint ContextId, int HResult) : IGameEvent;
