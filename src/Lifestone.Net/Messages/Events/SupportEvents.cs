using Lifestone.Net.Wire;

namespace Lifestone.Net.Messages;

/// <summary>The four stages of a portal storm, one per GameEvent 0x02C9 to 0x02CC.</summary>
public enum PortalStormStage
{
    /// <summary>0x02C9 PortalStormBrewing {f32 extent}.</summary>
    Brewing,

    /// <summary>0x02CA PortalStormImminent {f32 extent}.</summary>
    Imminent,

    /// <summary>0x02CB PortalStorm, no payload: the player was teleported away.</summary>
    Stormed,

    /// <summary>0x02CC PortalStormSubsided, no payload.</summary>
    Subsided,
}

/// <summary>
/// A portal storm event (ACE <c>GameEventPortalStormBrewing</c>, <c>...Imminent</c>, <c>GameEventPortalStorm</c>, <c>...Subsided</c>; retail
/// <c>CM_Misc::DispatchUI_PortalStormBrewing</c> 11.6096 0x006B03E0 and its neighbours). ACE sends them only from the developer command
/// <c>/portalstorm</c>.
/// </summary>
/// <param name="Stage">Which of the four.</param>
/// <param name="Extent">The storm's extent for Brewing and Imminent (ACE's defaults 0.4 and 0.6), 0 for the others.</param>
public readonly record struct PortalStormEvent(PortalStormStage Stage, float Extent);

/// <summary>The support pages' events: 0x01EA PingResponse and the portal storm's 0x02C9 to 0x02CC.</summary>
internal static class SupportEventCodecs
{
    /// <summary>0x01EA PingResponse (ACE <c>GameEventPingResponse</c>): the event header and nothing after it.</summary>
    public static bool TryParsePingResponse(ReadOnlySpan<byte> message) => message.Length == GameEventEnvelope.HeaderSize;

    /// <summary>0x02C9 and 0x02CA carry exactly one f32 extent; 0x02CB and 0x02CC carry nothing.</summary>
    public static bool TryParsePortalStorm(uint eventType, ReadOnlySpan<byte> message, out PortalStormEvent storm)
    {
        storm = default;
        if (message.Length < GameEventEnvelope.HeaderSize)
        {
            return false;
        }

        switch (eventType)
        {
            case GameEventTypes.PortalStormBrewing:
            case GameEventTypes.PortalStormImminent:
                var reader = new WireReader(message, GameEventEnvelope.HeaderSize);
                if (!reader.TryReadF32(out var extent) || !reader.IsAtEnd)
                {
                    return false;
                }

                storm = new PortalStormEvent(eventType == GameEventTypes.PortalStormBrewing ? PortalStormStage.Brewing : PortalStormStage.Imminent, extent);
                return true;
            case GameEventTypes.PortalStorm:
            case GameEventTypes.PortalStormSubsided:
                if (message.Length != GameEventEnvelope.HeaderSize)
                {
                    return false;
                }

                storm = new PortalStormEvent(eventType == GameEventTypes.PortalStorm ? PortalStormStage.Stormed : PortalStormStage.Subsided, 0f);
                return true;
            default:
                return false;
        }
    }
}
