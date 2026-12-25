using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Client.World;
using Lifestone.Data.World;

namespace Lifestone.Client.Session.Scenarios;

/// <summary>
/// The fight's half of the way out (<see cref="ManaWayOut"/>): the drink before Lifestone Recall and the idle watch. There is no mana reserve (docs/autopilot-rules.md, "The way out has no mana reserve"): no fight path refuses a bolt, a heal or a buff for the way out's mana.
/// </summary>
public sealed partial class FightScenario
{
    private uint? _recallNeed;
    private readonly List<uint> _potionScratch = []; // the potion reads of the way out and of the rest rule: their own list, so a caller's scratch list is never refilled under it

    /// <summary>M6 8: true when a Mana Potion is held and the potions are not set aside for the fight.</summary>
    private bool PotionsInUse(IGameSessionView session) => !_potionsAside && VitalsMeans.FindManaPotions(session.State, _potionScratch, out _, out _);

    /// <summary>The seconds of nothing started, with an attacker on her, after which the fight says what it waits for (and again each <see cref="StillAgainSeconds"/>).</summary>
    public const double StillSeconds = 2;

    /// <summary>See <see cref="StillSeconds"/>.</summary>
    public const double StillAgainSeconds = 3;

    /// <summary>The bound while something is under way (a cast, a bolt in flight, a walk, a press, a drink): longer than any of them takes when it works.</summary>
    public const double StillBusySeconds = 8;

    private Phase _stillPhase;
    private ManaPhase _stillManaPhase;
    private uint _stillMana;
    private int _stillPotions;
    private int _stillSwings;
    private double _stillSince = double.NaN;
    private double _stillSaidAt;

    /// <summary>The lines the idle watch wrote in this fight.</summary>
    public int IdleLines { get; private set; }

    /// <summary>
    /// M6 8 (live 2026-11-11 19:37:34 UTC: eight seconds with a tusker on her, mana 5, and not one line of the log; she died half a minute later and the cause is still not known): the fight says what it waits for.
    /// With an attacker on her, when the phase, the mana order's phase, the potions drunk, the mana spent and the swings made have all stood still and he walks to no target for <see cref="StillSeconds"/> while she is choosing or waiting (<see cref="StillBusySeconds"/> while something is under way), one line names them, and again each
    /// <see cref="StillAgainSeconds"/> (m6-fight-idle). Report-only: it changes nothing she does.
    /// </summary>
    private void IdleWatch(IGameSessionView session, double clock)
    {
        var q = session.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        var moved = _phase != _stillPhase || _manaPhase != _stillManaPhase || mana < _stillMana || _potionsDrunk != _stillPotions || SwingsMade != _stillSwings || ClosesIn || RemedyInHand;
        (_stillPhase, _stillManaPhase, _stillMana, _stillPotions, _stillSwings) = (_phase, _manaPhase, mana, _potionsDrunk, SwingsMade);
        if (moved || double.IsNaN(_stillSince) || !AttackerOn(session, clock))
        {
            (_stillSince, _stillSaidAt) = (clock, 0);
            return;
        }

        // A cast, a bolt in flight, a walk, a press or a drink under way is something started: those phases get the longer bound (live 2026-11-11 23:25 UTC: the first cut said "idle" two seconds into every cast).
        var deciding = _phase == Phase.Choose || (_phase == Phase.Mana && _manaPhase is ManaPhase.Decide or ManaPhase.Waiting);
        var still = clock - _stillSince;
        if (still < (deciding ? StillSeconds : StillBusySeconds) || (_stillSaidAt > 0 && clock - _stillSaidAt < StillAgainSeconds))
        {
            return;
        }

        _stillSaidAt = clock;
        IdleLines++;
        q.TryGetVitalLevels(MageTemplate.MaxHealth, out var health, out var healthMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"idle: an attacker is on her and nothing has started for {still:0.0} s: phase={_phase} mana_phase={_manaPhase} mana_pending={(_manaPending is null ? "none" : _manaPending.Outcome is null ? "waiting" : "answered")} target=0x{_target:X8} health {health}/{healthMax} mana {mana}/{manaMax} stamina {stamina}/{staminaMax} (m6-fight-idle)"));
    }

    private bool _recallFirst; // the autopilot's retreat waits for the recall's mana: the potions come before the emergency's heal until it is paid
    private bool _reserveNoted;

    /// <summary>The potions drunk for the reserve in this fight (<see cref="RecallDrinkStep"/>).</summary>
    public int ReservePotions { get; private set; }

    /// <summary>
    /// The way out's drink (the owner's ruling of 2026-11-24, docs/autopilot-rules.md "The way out": short of the recall's mana she drinks, then casts; M6 8, the climb's sixth death, 2026-11-11 21:07 UTC: the retreat found the recall not paid for, mana 1 of the 57 it needs, and she was killed standing).
    /// True when the mana does not pay what the recall station starts at (<see cref="ArmRecall"/>; its share holds under the pound rule too, so the pound's recasts never start under it) and a mana drink is held (<see cref="ManaDrinks.FindForRecall"/>,
    /// the kept potion included): the fight drinks before anything else, its heal included, until it does (<see cref="RecallDrinkStep"/>), and the autopilot asks the stop when it is paid. False with no need armed, the recall paid, or no
    /// drink held: the autopilot's retreat decides (<c>AutopilotScenario.RetreatLeavesNow</c>).
    /// </summary>
    /// <param name="session">The session.</param>
    public bool DrinkForRecall(IGameSessionView session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var held = !_potionsAside && ManaDrinks.FindForRecall(session.State, _potionScratch, out _, out _, out _);
        if (_recallNeed is not { } need || !session.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax)
            || ManaWayOut.ForStart(mana, need, held) != RecallMana.Drink)
        {
            _recallFirst = false;
            return false;
        }

        if (!_recallFirst)
        {
            _recallFirst = true;
            _log.Warn(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the retreat waits for the recall's mana: mana {mana} of {manaMax}, the recall station starts at {need} ({ManaWayOut.RuleOf(session.State)} rule); a mana drink is held (the kept Mana Potion included): drunk before anything else until the recall is paid ({ManaWayOut.RecallTag})"));
        }

        return true;
    }

    /// <summary>Gives the fight what Lifestone Recall needs on the way out (<see cref="ManaWayOut.RecallNeed"/>), or null when the recall is not ready.</summary>
    /// <param name="need">The mana.</param>
    public void ArmRecall(uint? need) => _recallNeed = need;

    /// <summary>
    /// The retreat's drink for the recall (M6 8, the climb's sixth death, 2026-11-11: the retreat found the recall not paid for and she was killed standing): while <see cref="DrinkForRecall"/> holds the retreat, a mana drink is drunk
    /// before the emergency's heal until the recall station's start share is paid (the mana order's own drink step). Asked in <c>Choose</c>; it ends when the mana pays the need, or when no drink is held.
    /// </summary>
    private bool RecallDrinkStep(IGameSessionView session)
    {
        if (!_recallFirst || _recallNeed is not { } want)
        {
            return false;
        }

        var q = session.State.Self.Qualities;
        if (!q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax))
        {
            return false;
        }

        if (mana >= want)
        {
            _recallFirst = false;
            _reserveNoted = false;
            return false;
        }

        if (_potionsAside || !ManaDrinks.FindForRecall(session.State, _potionScratch, out var potion, out _, out var held))
        {
            _recallFirst = false; // none in use: the old order (the press, the leaving) decides
            return false;
        }

        if (!_reserveNoted)
        {
            _reserveNoted = true; // one line a run of potions: the mana order's own lines name each drink
            _log.Info(LogCategory, string.Create(CultureInfo.InvariantCulture, $"way out: the reserve: mana {mana} of {manaMax} is under {want} (the recall, before the retreat); {held} mana drink(s) held: they are drunk before the next cast ({ManaWayOut.RecallTag})"));
        }

        ReservePotions++;
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out _);
        BeginManaDrink(session, potion, mana, stamina);
        return true;
    }

    /// <summary>The window of <see cref="AttackerOn"/>: just under <see cref="RebuffDriver.FightQuietSeconds"/>, because the board's windows are closed (an attack exactly that old counts) where this one is open.</summary>
    private static readonly double OnHerSeconds = Math.BitDecrement(RebuffDriver.FightQuietSeconds);

    /// <summary>
    /// True when a creature still alive attacked her in the last <see cref="RebuffDriver.FightQuietSeconds"/>: the attack notice alone cannot say, because it outlives the attacker the last bolt killed. The threat board answers
    /// (<see cref="AttackingHer"/>); the fight's own forgetting bound (<see cref="FightOptions.DefendForgetSeconds"/>) still ends it sooner when it is the shorter.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    public bool AttackerOn(IGameSessionView session, double clock) =>
        AttackingHer(session, clock, Math.Min(OnHerSeconds, _options.DefendForgetSeconds)).Any;
}
