namespace Lifestone.Client.Session.Actions;

/// <summary>Her hands committed to a cast ACE was sent and has not ended (<see cref="ActionApi.CastHandsNow"/>); default when none is out.</summary>
/// <param name="SpellId">The spell in flight, 0 when none.</param>
/// <param name="SinceSend">The seconds since its send.</param>
/// <param name="Seconds">The seconds her hands stay on it, through its recoil back to Ready.</param>
/// <param name="Source">Where the cast's length came from, for the lines.</param>
/// <param name="Target">The actual destination of this cast, independent of later selection changes.</param>
internal readonly record struct CastHands(uint SpellId, double SinceSend, double Seconds, string? Source, uint Target);
