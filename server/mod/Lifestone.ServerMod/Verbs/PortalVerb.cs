// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/WorldObject_Magic.cs HandleCastSpell_PortalLink (AGPL-3.0)
// with changes: the tie is set by the verb, with no cast and no target object, for the buff bot only; the portal is the weenie's own object as ACE's GetPortal makes it, refused when its NoTie bit says so
// (CheckUseRequirements, the portal's level and quest gates, is not asked); the ties are read from the player's LinkedPortalOneDID and LinkedPortalTwoDID; one machine-readable reply.
using ACE.Database;
using ACE.Entity;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Factories;
using ACE.Server.WorldObjects;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary><c>@lifestone portal tie primary|secondary &lt;wcid&gt;</c> and <c>@lifestone portal ties</c>: the buff bot's portal kit (<see cref="PortalData"/>).</summary>
/// <remarks>
/// <para><c>ties</c> reads the player's own PropertyDataId LinkedPortalOne and LinkedPortalTwo (WorldObject_Properties.cs:2504-2514 @95ef426d): what Primary Portal Tie and Secondary Portal Tie set, the
/// tied portal's weenie (WorldObject_Magic.cs:1013-1025). The client's player description does not carry them, so this is how the kit checks a tie.</para>
/// <para><c>tie</c> sets one of them to the weenie, as the tie spell does: it refuses a weenie that is not a portal in the world database, and a portal whose <c>NoTie</c> is set (PortalRestrictions NoRecall,
/// Portal_Properties.cs:14-16), the two checks of the spell's own decision, and sets the summoned flag false as a tie to a placed portal does (WorldObject_Magic.cs:984-1013). It never teleports the caller.</para>
/// </remarks>
internal static class PortalVerb
{
    /// <summary>Answers <paramref name="request"/> for <paramref name="player"/>.</summary>
    public static void Run(ToolCall call, Player player, PortalRequest request)
    {
        if (request.Action == PortalAction.Ties)
        {
            var data = new PortalData(ToolVerbs.PortalTies, player.LinkedPortalOneDID ?? 0, player.LinkedPortalTwoDID ?? 0);
            call.Succeed(request, data, data.Describe());
            return;
        }

        if (PortalTieRules.CallerRefusal(player.Name) is { } refused)
        {
            call.Fail(refused);
            return;
        }

        var weenie = DatabaseManager.World.GetCachedWeenie(request.Wcid);
        if (weenie is null || weenie.WeenieType != WeenieType.Portal)
        {
            call.Fail(ToolErrors.NotFound, "weenie " + request.Wcid + (weenie is null ? " is not in the world database" : " is a " + weenie.WeenieType + ", not a portal"));
            return;
        }

        if (WorldObjectFactory.CreateWorldObject(weenie, new ObjectGuid(request.Wcid)) is not Portal portal || portal.NoTie)
        {
            call.Fail(ToolErrors.Failed, "portal weenie " + request.Wcid + " cannot be tied (its NoTie is set)");
            return;
        }

        if (request.Action == PortalAction.TiePrimary)
        {
            player.LinkedPortalOneDID = request.Wcid;
            player.SetProperty(PropertyBool.LinkedPortalOneSummon, false);
        }
        else
        {
            player.LinkedPortalTwoDID = request.Wcid;
            player.SetProperty(PropertyBool.LinkedPortalTwoSummon, false);
        }

        var after = new PortalData(ToolVerbs.PortalTie, player.LinkedPortalOneDID ?? 0, player.LinkedPortalTwoDID ?? 0);
        call.Succeed(request, after, after.Describe());
    }
}
