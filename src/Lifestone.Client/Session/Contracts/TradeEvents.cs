namespace Lifestone.Client.Session.Contracts;

/// <summary>A RegisterTrade (0x01FD) opened a trade. Read <see cref="GameState.Trade"/>.</summary>
/// <param name="Partner">The trade partner.</param>
/// <param name="Initiator">Who asked for it.</param>
public readonly record struct TradeRegistered(uint Partner, uint Initiator) : IGameEvent;

/// <summary>An OpenTrade (0x01FE) arrived (ACE never sends it; retail's window does nothing with it).</summary>
/// <param name="Source">The guid it named.</param>
public readonly record struct TradeOpenRequested(uint Source) : IGameEvent;

/// <summary>An AddToTrade (0x0200) put an item on one side.</summary>
/// <param name="Item">The item.</param>
/// <param name="Mine">True for the player's own list.</param>
/// <param name="Slot">Where the server put it.</param>
public readonly record struct TradeItemAdded(uint Item, bool Mine, int Slot) : IGameEvent;

/// <summary>A RemoveFromTrade (0x0201) took an item off one side (ACE never sends it).</summary>
/// <param name="Item">The item.</param>
/// <param name="Mine">True for the player's own list.</param>
public readonly record struct TradeItemRemoved(uint Item, bool Mine) : IGameEvent;

/// <summary>An AcceptTrade (0x0202): <paramref name="Source"/> accepted (0 clears the player's own acceptance).</summary>
/// <param name="Source">Who accepted.</param>
public readonly record struct TradeAccepted(uint Source) : IGameEvent;

/// <summary>A DeclineTrade (0x0203): <paramref name="Source"/> withdrew its acceptance.</summary>
/// <param name="Source">Who declined.</param>
public readonly record struct TradeDeclined(uint Source) : IGameEvent;

/// <summary>A ResetTrade (0x0205): both lists emptied, the trade stays open.</summary>
/// <param name="Source">Who reset it.</param>
public readonly record struct TradeReset(uint Source) : IGameEvent;

/// <summary>A ClearTradeAcceptance (0x0208): both lists and both acceptances cleared, the trade stays open.</summary>
public readonly record struct TradeAcceptanceCleared : IGameEvent;

/// <summary>A TradeFailure (0x0207): the server refused to add an item.</summary>
/// <param name="Item">The item.</param>
/// <param name="Reason">ACE's WeenieError.</param>
public readonly record struct TradeFailed(uint Item, uint Reason) : IGameEvent;

/// <summary>The trade closed: a CloseTrade (0x01FF), or the world's end (reason 0; retail <c>ClientTradeSystem::OnEndCharacterSession</c> 0x0056E850).</summary>
/// <param name="Reason">The EndTradeReason (0 for the world's end).</param>
/// <param name="Partner">The former partner.</param>
public readonly record struct TradeClosed(uint Reason, uint Partner) : IGameEvent;

/// <summary>An object's client-side trade state changed (<see cref="GameState.TradeStates"/>; <see cref="IActionApi.SetTradeState"/>).</summary>
/// <param name="Item">The object.</param>
/// <param name="State">Its new state.</param>
public readonly record struct TradeStateChanged(uint Item, int State) : IGameEvent;
