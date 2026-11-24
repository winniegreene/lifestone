namespace Lifestone.Client.Session.Contracts;

/// <summary>
/// GameEvent 0x01EA PingResponse arrived: the answer to the link status page's PingRequest (retail <c>CM_Character::DispatchUI_ReturnPing</c>, 11.6096 0x006A1CA0,
/// raises the ping notice <c>gmLinkStatusUI::RecvNotice_Ping</c> 0x004AB4D0 hears). It carries nothing; the page times it on its own clock.
/// </summary>
public readonly record struct PingReturned : IGameEvent;

/// <summary>The four stages of a portal storm (GameEvent 0x02C9 to 0x02CC).</summary>
public enum PortalStormNotice
{
    /// <summary>0x02C9: a storm is brewing (an extent above 0).</summary>
    Brewing,

    /// <summary>0x02CA: a storm is imminent (an extent above 0).</summary>
    Imminent,

    /// <summary>0x02CB: the storm teleported the player away (extent 0).</summary>
    Stormed,

    /// <summary>0x02CC: the storm subsided (extent 0).</summary>
    Subsided,
}

/// <summary>
/// A portal storm's stage and the level retail's <c>CM_Misc::SendNotice_PortalStormLevel</c> (11.6096 0x006B04C0) passes on: the event's extent for Brewing and
/// Imminent, 0 for the others. The session adds the stage's chat line and plays the player's script before it raises this (docs/retail-ui.md section 23.23).
/// </summary>
public readonly record struct PortalStormChanged(PortalStormNotice Notice, float Extent) : IGameEvent;
