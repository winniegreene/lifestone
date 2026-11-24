using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Dispatch;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;

namespace Lifestone.Client.Session.State;

/// <summary>
/// The support pages' events (docs/retail-ui.md section 23.23): the ping answer (GameEvent 0x01EA) and the portal storm (0x02C9 to 0x02CC). Retail's four storm
/// handlers belong to <c>ClientUISystem</c>, a client system that lives for the session, so their chat lines and the player's script are the session's here, not a window's.
/// </summary>
internal sealed partial class GameStateReducer
{
    /// <summary>
    /// <c>ClientUISystem::Handle_Misc__PortalStormBrewing</c> (11.6096 0x00565D70)'s line, a client string held in the exe.
    /// </summary>
    internal const string PortalStormBrewingLine = "This area is getting too crowded - a Portal Storm is brewing.";

    /// <summary><c>ClientUISystem::Handle_Misc__PortalStormImminent</c> (11.6096 0x00565E40)'s line, a client string held in the exe.</summary>
    internal const string PortalStormImminentLine = "A Portal Storm is imminent - leave this crowded area!";

    /// <summary><c>ClientUISystem::Handle_Misc__PortalStorm</c> (11.4186 0x00565170; no 11.6096 row in the symbol map)'s line, a client string held in the exe; retail adds a newline.</summary>
    internal const string PortalStormedLine = "The Portal Storm has teleported you away from the crowded area!";

    /// <summary><c>ClientUISystem::Handle_Misc__PortalStormSubsided</c> (11.6096 0x00565CD0)'s line, a client string held in the exe.</summary>
    internal const string PortalStormSubsidedLine = "The Portal Storm has subsided";

    /// <summary>The DisplayStringInfo notices' text type, the spew box (retail's 0x1A for three of the four lines).</summary>
    private const uint SpewTextType = 0x1A;

    /// <summary>GameEvent 0x01EA PingResponse: the ping notice (<c>CM_Character::DispatchUI_ReturnPing</c>, 11.6096 0x006A1CA0).</summary>
    public void OnPingResponse(in InboundContext context, in GameEventHeader header)
    {
        _log.Debug(SessionLog.Category, "the server answered a ping (GameEvent 0x01EA)");
        Publish(new PingReturned());
    }

    /// <summary>
    /// GameEvent 0x02C9 to 0x02CC: in retail's order, the stage's line (type 0x1A to the spew box, the storm's own line type 0 to the chat), the player's
    /// <c>PS_PortalStorm</c> script for Brewing (mod 0.0) and Imminent (mod 1.0) when the player is known, then the level notice.
    /// </summary>
    public void OnPortalStorm(in InboundContext context, in GameEventHeader header, in PortalStormEvent storm)
    {
        var notice = storm.Stage switch
        {
            PortalStormStage.Brewing => PortalStormNotice.Brewing,
            PortalStormStage.Imminent => PortalStormNotice.Imminent,
            PortalStormStage.Stormed => PortalStormNotice.Stormed,
            _ => PortalStormNotice.Subsided,
        };
        _log.Info(SessionLog.Category, "a portal storm event", new LogField("stage", notice.ToString()), new LogField("extent", storm.Extent));
        // The storm's own line is AddTextToScroll's log text type 0 (Handle_Misc__PortalStorm), so it is a System line: a Notice with type 0 would show as type 5.
        var (kind, type, line) = notice switch
        {
            PortalStormNotice.Brewing => (ChatKind.Notice, SpewTextType, PortalStormBrewingLine),
            PortalStormNotice.Imminent => (ChatKind.Notice, SpewTextType, PortalStormImminentLine),
            PortalStormNotice.Stormed => (ChatKind.System, 0u, PortalStormedLine),
            _ => (ChatKind.Notice, SpewTextType, PortalStormSubsidedLine),
        };
        AddChat(new ChatLine(_clock.Now, kind, type, null, 0, line));

        // CPhysicsObj::play_script on the player's physics object, only when GetPhysicsObject finds the player.
        if (notice is PortalStormNotice.Brewing or PortalStormNotice.Imminent && _state.Self.Guid != 0)
        {
            Publish(new ObjectScriptPlayed(_state.Self.Guid, (uint)DatReaderWriter.Enums.PlayScript.PortalStorm, notice == PortalStormNotice.Brewing ? 0f : 1f));
        }

        if (notice == PortalStormNotice.Stormed)
        {
            // CM_Misc::SendNotice_PlayerPortalStormed (11.6096 0x006B0470): no listener of it was found in the 11.4186 decompile.
            _log.Debug(SessionLog.Category, "the player-portal-stormed notice has no retail listener");
        }

        Publish(new PortalStormChanged(notice, notice is PortalStormNotice.Brewing or PortalStormNotice.Imminent ? storm.Extent : 0f));
    }
}
