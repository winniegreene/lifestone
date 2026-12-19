using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

internal sealed partial class Skirmish
{
    private double _fireSeconds;

    internal int FireDanceCasts { get; private set; }

    // The route advances the same actions and checks as a hunt. Only the route's accounting
    // and the handoff when no resource action is possible belong here.
    private IEnumerable<ActionHandle?> Recover(FightScenario recovery, SpellInfo spell, uint mana)
    {
        var start = S.Clock.Now;
        while (recovery.Recovering && !recovery.RecoveryWaiting)
        {
            var casting = recovery.RecoveryCasting;
            var status = recovery.RecoveringHealth
                ? recovery.DrainStep(S, S.Clock.Now)
                : recovery.ManaOrderStep(S, S.Clock.Now);
            if (status != ScenarioStatus.Running)
            {
                host.Fail("fight-back:recovery", recovery.Failure ?? "combat recovery stopped");
                yield break;
            }

            if (casting && !recovery.RecoveryCasting)
            {
                FireDanceCasts++;
                var after = ManaNow() ?? mana;
                host.Counted(SkirmishTally.DanceCast, (double)after - mana);
                Log($"fight-back: recovery for {spell.Name}: mana {mana} -> {after}, stamina {VitalWord(MageTemplate.MaxStamina)}");
            }

            if (recovery.RecoveryDeciding)
            {
                break; // Another action would need a fresh target, threat and price check.
            }

            if (recovery.Recovering && !recovery.RecoveryWaiting)
            {
                yield return null;
            }
        }

        _fireSeconds += S.Clock.Now - start;
    }
}
