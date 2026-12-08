using System.Globalization;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Magic;

namespace Lifestone.Client.Session.Scenarios.Journey;

/// <summary>
/// Two answers of a quest's walk and fight that once ended the quest (docs/session.md section 80, "A hostile in the lane" and "No mana in a quest's fight"):
/// <list type="bullet">
/// <item><b>A hostile creature in the lane.</b> The walker's <c>npc-in-lane</c> failure names a living hostile creature (a fight-back left it standing, so it is a body on the plan, section 196.5): she fights it, as a travel leg fights one
/// in her way (docs/autopilot-rules.md, "Travel legs"), then walks the same walk again. A peaceful NPC keeps the walker's wait. Each creature is fought once a walk.</item>
/// <item><b>No mana in a fight.</b> A kill, a defence or a fight in the lane short of its cast's mana, with the dance unable to pay: a mana drink first (the skirmish's own drink rule, <see cref="ManaDrinks.Find"/>, the recall's kept
/// potion held back); with none, one rest for the mana (<c>recovery=rest-for-mana</c>) where the rest rule lets her rest and nothing attacks her, then the fight goes on. With that rest taken or refused, the skirmish leaves the
/// creature and she goes on (no fight path leaves on a mana line); only the kill step's own creature ends the step <c>kill: no mana</c>.</item>
/// </list>
/// </summary>
public abstract partial class QuestStepLeg
{
    /// <summary>The walker's failure words before the guid of the body in the lane (<c>NavRunner</c>'s <c>no path: npc-in-lane:0x&lt;guid&gt;</c>).</summary>
    private const string LaneMarker = "npc-in-lane:0x";

    /// <summary>The mana drinks one kill or defence takes outside the skirmish (the skirmish's own bound on its drinks, <c>Skirmish.NoManaDrinksBound</c>).</summary>
    private const int DrinksBound = 8;

    /// <summary>The seconds a drink's answer and the mana's rise are waited for (the skirmish's: ACE's drink motion is 2.5 s from the magic stance).</summary>
    private const double DrinkSeconds = 6;

    private readonly HashSet<uint> _laneFought = [];
    private readonly List<uint> _drinkScratch = [];
    private uint _laneTarget;

    /// <summary>The one rest for mana a kill or a defence may take, and what came of the last ask.</summary>
    private sealed class ManaRest
    {
        public bool Taken { get; set; }

        public int Drinks { get; set; }

        public bool Recovered { get; set; }

        public string Why { get; set; } = "no rest for mana was taken";
    }

    /// <summary>The guid of the body the walker's <paramref name="failure"/> names in the lane, or 0 for any other failure.</summary>
    /// <param name="failure">The travel's failure text, or null.</param>
    public static uint LaneBlockerIn(string? failure)
    {
        var at = failure?.IndexOf(LaneMarker, StringComparison.Ordinal) ?? -1;
        if (at < 0 || failure!.Length < at + LaneMarker.Length + 8)
        {
            return 0;
        }

        return uint.TryParse(failure.AsSpan(at + LaneMarker.Length, 8), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var guid) ? guid : 0;
    }

    /// <summary>
    /// Why a quest's fight short of mana takes no rest for it, or null when it does: one rest a fight, never with an attacker on her, never while a mana drink is held (the drink comes first), and only where the rest rule lets her rest
    /// (docs/autopilot-rules.md, "Her rest to recharge": under the vitals policy, under level 36 with Mana Conversion untrained; a character the policy does not hold rests as the quest's kill always did).
    /// </summary>
    /// <param name="taken">The fight's rest was taken already.</param>
    /// <param name="attacked">A living creature is heard attacking her.</param>
    /// <param name="drinkHeld">A mana drink besides the recall's kept potion is held.</param>
    /// <param name="policy">The rest policy is hers (<see cref="RestPolicy.Applies"/>).</param>
    /// <param name="mayLieDown">She may rest by it (<see cref="RestPolicy.MayLieDown"/>).</param>
    public static string? ManaRestRefusal(bool taken, bool attacked, bool drinkHeld, bool policy, bool mayLieDown) =>
        taken ? "the one rest for mana of this fight was taken"
        : drinkHeld ? "a mana drink is held: the drink comes first"
        : attacked ? "a creature attacks her: no rest under attack"
        : policy && !mayLieDown ? $"from level {RestPolicy.LieDownUnderLevel}, or with Mana Conversion trained, she does not rest for mana"
        : null;

    /// <summary>The living hostile creature <paramref name="failure"/> names in the lane and this walk has not fought, or 0 (a peaceful NPC, a gone or dead creature, any other failure).</summary>
    private uint HostileInLane(string? failure)
    {
        var guid = LaneBlockerIn(failure);
        return guid != 0 && !_laneFought.Contains(guid) && S.State.Objects.TryGet(guid, out var o) && HostileCreatureFeed.IsHostile(o, S.State.Self.Guid) ? guid : 0;
    }

    /// <summary>The fight with the creature in the lane (see the class): one line before, the fight, the check that the server did not move her, one line after; a failed fight is a failed walk.</summary>
    private IEnumerable<ActionHandle?> FightInLane(uint guid, string what, int fights)
    {
        var c = CultureInfo.InvariantCulture;
        _laneFought.Add(guid);
        WalkFightBacks++;
        var teleportsBefore = Teleports;
        var name = NameOf(guid);
        Log(string.Create(c, $"walk fight-back {fights + 1}: check before: the walk to {what} is blocked by '{name}' 0x{guid:X8}, a hostile creature standing where the plan cannot go round ({Distance(guid):0.0} m away; {LastTravelFailure}): she fights it, as a travel leg fights one in her way, then walks on; health {(S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxHealth, out var hp, out var hpMax) ? $"{hp}/{hpMax}" : "?")}, mana {Mana()}, cell 0x{S.State.Self.Position?.CellId ?? 0:X8}"));
        Say(AutopilotPlain.FightsInTheWay(name, what));
        foreach (var h in AsWalkFailure(LaneFight(guid))) { yield return h; }

        Require(Verify(Teleports == teleportsBefore, $"walk: moved-in-fight: the server moved the player during the fight in the lane on the walk to {what} (a death's respawn or a portal): the walk is not resumed from there"), "walk: moved in the fight");
        Log(string.Create(c, $"walk fight-back {fights + 1}: '{name}' 0x{guid:X8} {(Alive(guid) ? "still stands (the fight left it)" : "is dead")}; the same walk to {what} goes on from cell 0x{S.State.Self.Position?.CellId ?? 0:X8}"));
    }

    /// <summary>
    /// The creature in the lane handed to the skirmish, as a pull's waker is (<see cref="PullFight"/>); a way out it sets due ends the walk by name. Short of a cast's mana it takes the fight's one rest, then the fight goes on;
    /// still short, the skirmish leaves the creature and the walk goes on.
    /// </summary>
    private IEnumerable<ActionHandle?> LaneFight(uint guid)
    {
        _killing++;
        var (killWcid, victim, killRest) = (_killWcid, _victim, _fightRest); // a kill's own walk can meet a creature in the lane: the kill's step creature and its rest are its own again after this fight
        try
        {
            foreach (var h in ReadyMagic()) { yield return h; }

            var rest = new ManaRest();
            _fightRest = rest;
            while (true)
            {
                (_killWcid, _victim, _armed, _armedSeen, _laneTarget) = (0, null, guid, false, guid);
                (_retreatWhy, _retreatDetail, _short) = (null, string.Empty, null);
                foreach (var h in Skirmish.Run(SkirmishLeg, retreating: false, TravelLeg.NoReserveWords)) { yield return h; }

                if (_short is { } handedBack)
                {
                    // handed back short of its cast's mana with nothing on her (WaitsForMana): the rest until that cast is paid, then the fight again; the rest is taken, so a shortfall after it leaves the creature
                    _short = null;
                    foreach (var h in RestForMana(handedBack.Spell, handedBack.Lacking, rest)) { yield return h; }

                    if (Alive(guid))
                    {
                        continue;
                    }
                }

                if (_retreatWhy is { } why)
                {
                    Require(Verify(false, $"kill: the skirmish's way out is due in the fight in the lane (why={why}): {_retreatDetail}"), KillFailure(why));
                }

                break;
            }
        }
        finally
        {
            _killing--;
            (_armed, _laneTarget, _short) = (0, 0, null);
            (_killWcid, _victim, _fightRest) = (killWcid, victim, killRest);
        }

        foreach (var h in PeaceMode()) { yield return h; }
    }

    /// <summary>
    /// A fight short of <paramref name="cost"/>'s mana with no dance to pay it (see the class): a mana drink when one is held, checked by the mana's rise; else the fight's one rest (<see cref="ManaRestRefusal"/>), in peace, lying down
    /// where the rest rule says so and nothing is in sight (<see cref="RestPose"/>), until she pays <paramref name="cost"/> or one press of Stamina to Mana Self would (<see cref="PressPays"/>), an attack, or
    /// <see cref="RestSeconds"/>; she stands before the fight goes on. That press is cast once after the rest. <paramref name="rest"/> says whether the mana came back.
    /// </summary>
    private IEnumerable<ActionHandle?> RestForMana(SpellInfo cost, string lacking, ManaRest rest)
    {
        var c = CultureInfo.InvariantCulture;
        rest.Recovered = false;
        var q = S.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        if (rest.Drinks < DrinksBound && ManaDrinks.Find(S.State, _drinkScratch, out var drinkGuid, out var drink, out _, out var held))
        {
            rest.Drinks++;
            Log(string.Create(c, $"kill: {lacking}: a mana drink first: {drink.Name} 0x{drinkGuid:X8} (+{drink.Boost}, {held} drink(s) held besides the recall's kept potion); check after: the mana read again"));
            var sent = S.Actions.Drink(drinkGuid, ActionSource.Automation);
            foreach (var h in Until(() => sent.Outcome is not null, DrinkSeconds)) { yield return h; }

            foreach (var h in Until(() => q.TryGetVitalLevels(MageTemplate.MaxMana, out var after, out _) && after > mana, DrinkSeconds)) { yield return h; }

            rest.Recovered = q.TryGetVitalLevels(MageTemplate.MaxMana, out var drunk, out _) && drunk > mana;
            rest.Why = string.Create(c, $"the mana drink: mana {mana} -> {drunk}");
            Log($"kill: {rest.Why}");
            yield break;
        }

        var policy = RestPolicy.Applies(S.State);
        var mayLie = RestPolicy.MayLieDown(S.State);
        if (RestRefusedNow(rest) is { } refused)
        {
            rest.Why = "recovery=rest-for-mana not taken: " + refused;
            Log($"kill: {lacking}: {rest.Why}");
            yield break;
        }

        rest.Taken = true;
        Recoveries++;
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        var lie = !policy || mayLie;
        Log(string.Create(c, $"recovery=rest-for-mana: {lacking}; no mana drink held besides the recall's kept potion, no dance pays, nothing attacks her: she rests in peace{(lie ? ", lying down where nothing is in sight" : string.Empty)} until she pays {cost.Name}'s {cost.BaseMana} or one press of Stamina to Mana Self would, at most {RestSeconds:0} s; check before: mana {mana}/{manaMax}, stamina {stamina}/{staminaMax}"));
        Say(AutopilotPlain.RestsForManaInFight(lie && HostileReach.CountWithin(S, HostileReach.DefaultMetres) == 0));
        foreach (var h in PeaceMode()) { yield return h; }

        var pose = new RestPose(Context.Log, "station", $"[live {Name} t={S.Clock.Now:0.0}] rest:");
        pose.Begin();
        var started = S.Clock.Now;
        string end;
        while (true)
        {
            if (ManaFor(cost) || PressPays(cost))
            {
                end = "the mana is back";
                break;
            }

            if (AttackedNow())
            {
                end = "a creature attacks her";
                break;
            }

            if (S.Clock.Now - started >= RestSeconds)
            {
                end = string.Create(c, $"{RestSeconds:0} s passed");
                break;
            }

            pose.Step(S.State, S.Actions, S.Clock.Now, quiet: HostileReach.CountWithin(S, HostileReach.DefaultMetres) == 0);
            yield return null;
        }

        while (pose.StandFirst(S.Actions, S.Clock.Now))
        {
            yield return null;
        }

        var pressed = false;
        if (!ManaFor(cost) && PressPays(cost) && StaminaPress.NetNow(S.State, Context.Spells) is var net and > 0)
        {
            // the rest went to a press's mana: the press is the rest's own, as the fight's rest before a pull presses (FightScenario.PullRest.cs)
            foreach (var h in ReadyMagic()) { yield return h; }

            foreach (var h in PressOnce(cost, net)) { yield return h; }

            pressed = true;
        }

        rest.Recovered = ManaFor(cost);
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var manaAfter, out _);
        rest.Why = string.Create(c, $"recovery=rest-for-mana: {end} after {S.Clock.Now - started:0.0} s{(pressed ? ", then one press" : string.Empty)}: mana {mana} -> {manaAfter} of {manaMax}, {cost.Name}'s {cost.BaseMana} {(rest.Recovered ? "paid: the fight goes on" : "still short")}");
        Log("check after: " + rest.Why);
    }

    /// <summary>Why the fight's <paramref name="rest"/> is refused now (<see cref="ManaRestRefusal"/> on her live state; its caller tried a held drink first), or null.</summary>
    private string? RestRefusedNow(ManaRest rest) => ManaRestRefusal(rest.Taken, AttackedNow(), drinkHeld: false, RestPolicy.Applies(S.State), RestPolicy.MayLieDown(S.State));

    /// <summary>
    /// True when a creature attacks her: a live attacker (<see cref="LiveAttacker"/>), or one the skirmish left that is heard attacking her since it was left (a creature left short of the mana still bites, and the live attacker read
    /// sets it aside). No rest for mana begins, or goes on, under either.
    /// </summary>
    private bool AttackedNow()
    {
        if (LiveAttacker() != 0)
        {
            return true;
        }

        foreach (var (guid, left) in _left)
        {
            if (Alive(guid) && _attackers.TryGetValue(left.Name, out var heard) && heard.When > left.At && S.Clock.Now - heard.When <= ForgetSeconds)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when one press of Stamina to Mana Self now (<see cref="StaminaPress.NetNow"/>: the best level's net at the stamina and the mana held) would bring her mana to <paramref name="cost"/>'s.</summary>
    private bool PressPays(SpellInfo cost) =>
        S.State.Self.Qualities.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out _) && StaminaPress.NetNow(S.State, Context.Spells) is var net and > 0 && mana + net >= cost.BaseMana;

    /// <summary>One press of Stamina to Mana Self at the level that nets the most now (<see cref="ManaOrder.BestNetLevel"/>), cast through <see cref="CastAttempt"/> as the kill's dance casts it, checked by the vitals after.</summary>
    private IEnumerable<ActionHandle?> PressOnce(SpellInfo cost, double net)
    {
        var q = S.State.Self.Qualities;
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var mana, out var manaMax);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var stamina, out var staminaMax);
        var presses = StaminaPress.Levels(S.State, Context.Spells);
        ManaOrder.TryManaConversion(q, out var conversion);
        var best = ManaOrder.BestNetLevel(presses, stamina, mana, conversion, ManaOrderOptions.DefaultTryChance, out _);
        if (best < 0)
        {
            Log("kill: the rest's press: no level lands now: none cast");
            yield break;
        }

        var spellId = presses[best].SpellId;
        _danceCast ??= new CastAttempt(S.Actions, S.State, Context.Log, Context.Spells);
        _danceProof ??= new CastChatProof(S.State, Context.Spells);
        _danceCast.Start(new CastRequest { Levels = VitalsMeans.StaminaToManaSelf, Index = LevelIndex(VitalsMeans.StaminaToManaSelf, spellId), Rules = CastRules.ManaDance(1), Purpose = "quest kill rest press", Proof = _danceProof }, S.Clock.Now);
        CastEnd end;
        while ((end = _danceCast.Step(S.Clock.Now)) == CastEnd.Running)
        {
            yield return null;
        }

        DanceCasts++;
        q.TryGetVitalLevels(MageTemplate.MaxMana, out var manaAfter, out _);
        q.TryGetVitalLevels(MageTemplate.MaxStamina, out var staminaAfter, out _);
        var name = Context.Spells.TryGetValue(spellId, out var info) ? info.Name : spellId.ToString(CultureInfo.InvariantCulture);
        Log(string.Create(CultureInfo.InvariantCulture, $"kill: the rest's press for {cost.Name} ({cost.BaseMana} mana): {name} ({end.Name()}), {net:0} net expected; stamina {stamina} -> {staminaAfter} of {staminaMax}, mana {mana} -> {manaAfter} of {manaMax}"));
    }
}
