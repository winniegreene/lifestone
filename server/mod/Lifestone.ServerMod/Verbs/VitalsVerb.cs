// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/Command/Handlers/AdminCommands.cs HandleHeal (AGPL-3.0)
// with changes: the call (Player.SetMaxVitals) only, for the requesting player only, never a selected object; run on the player's
// action queue, with the vitals read just before and just after in the same action; one machine-readable reply.
using ACE.Server.Entity.Actions;
using ACE.Server.WorldObjects;
using Lifestone.ServerTools;

namespace Lifestone.ServerMod;

/// <summary><c>@lifestone vitals</c>: sets the player's own health, stamina and mana to their maximums (<see cref="VitalsData"/>).</summary>
/// <remarks>
/// <para>ACE's <c>@heal</c> (AdminCommands.cs:3344-3380) picks the player's health, mana or appraisal target when one is set and else the player
/// (:3354-3364), and calls Player.SetMaxVitals on it when it is a player (:3372-3375). The mod never reads a target: it acts on the requesting player
/// alone. Player.SetMaxVitals (Player_Vitals.cs:112-124) calls Creature.SetMaxVitals (Creature_Vitals.cs:19-28), which sets each vital's
/// <c>Current</c> to its <c>MaxValue</c> (enchantments included, CreatureVital.cs:125) and tells the damage history of the healing, then sends the
/// three GameMessagePrivateUpdateAttribute2ndLevel updates to the player and flags the fellowship's vitals update.</para>
/// <para>The command runs on ACE's world thread; the player's vitals are otherwise changed from the player's own action queue (its heartbeat's
/// regeneration among them), so the mod queues one action there, as <see cref="XpVerb"/> does, and reads, sets, reads again and answers inside it:
/// nothing runs between the three. A player who is logging out is refused as busy: ACE may never run the queued action.</para>
/// </remarks>
internal static class VitalsVerb
{
    /// <summary>Fills <paramref name="player"/>'s vitals on its action queue and answers from there.</summary>
    public static void Run(ToolCall call, Player player, VitalsRequest request)
    {
        if (player.IsLoggingOut)
        {
            call.Fail(ToolErrors.Busy, "you are logging out");
            return;
        }

        player.EnqueueAction(new ActionEventDelegate(() =>
        {
            try
            {
                var (healthBefore, staminaBefore, manaBefore) = (player.Health.Current, player.Stamina.Current, player.Mana.Current);
                player.SetMaxVitals();
                var data = new VitalsData(
                    healthBefore,
                    staminaBefore,
                    manaBefore,
                    player.Health.Current,
                    player.Stamina.Current,
                    player.Mana.Current,
                    player.Health.MaxValue,
                    player.Stamina.MaxValue,
                    player.Mana.MaxValue);
                call.Succeed(request, data, data.Describe());
            }
            catch (Exception e)
            {
                call.Crashed(e);
            }
        }));
    }
}
