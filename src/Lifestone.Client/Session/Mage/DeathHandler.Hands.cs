using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Session.Mage;

/// <summary>
/// The rearm of a role that swings (docs/hazzard.md, "What his hands hold"): its weapon and shield go back into the hands by their one rule (<see cref="HandsRun"/>); nothing is bought. Under level 35 a death takes neither from the hands,
/// and a bonded weapon never (Player_Death.cs 487-502 @95ef426d), so the packs are short of them only after a higher death.
/// </summary>
public sealed partial class DeathHandler
{
    private HandsRun? _hands;

    private ScenarioStatus BeginHands(double now)
    {
        _hands = new HandsRun();
        return Enter("rearm", now);
    }

    private ScenarioStatus HandsStep(IGameSessionView session, double now, HandsRun hands)
    {
        var status = hands.Step(session, now);
        if (status == HandsStatus.Running)
        {
            return ScenarioStatus.Running;
        }

        _hands = null;
        if (status == HandsStatus.Done)
        {
            Rearm = hands.Changed ? DeathRearm.Pack : DeathRearm.None;
            _log.Info(LogCategory, $"handler: rearm={Rearm}: {hands.Why}");
            if (hands.Gap is { } gap)
            {
                _log.Warn(LogCategory, $"handler: rearm: a piece is missing from the hands: {gap}; the handling goes on");
            }
        }
        else if (RoleHands.HoldsWeapon(session.State))
        {
            return RearmFailed(hands.Why);
        }
        else
        {
            Rearm = DeathRearm.Corpse;
            _log.Warn(LogCategory, $"handler: rearm=corpse: {hands.Why}: the corpse trip goes with bare hands, and the wear step fills them from what the corpse gives back");
        }

        return EnterRewear(session, now, "rebuff"); // the buff bot's round asks for no caster
    }
}
