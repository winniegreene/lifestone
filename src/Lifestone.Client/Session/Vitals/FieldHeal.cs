using System.Globalization;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Threat;

namespace Lifestone.Client.Session.Vitals;

/// <summary>What <see cref="FieldHeal.Choose"/> reads of him.</summary>
/// <param name="Health">His health now, or the other vital that is short.</param>
/// <param name="HealthMax">His maximum health.</param>
/// <param name="Stamina">His stamina now: a kit spends it.</param>
/// <param name="Healing">His Healing skill now.</param>
/// <param name="Specialised">Healing is specialised.</param>
/// <param name="Mode">His combat mode.</param>
/// <param name="Read">What hits him.</param>
/// <param name="KitChance">The least chance at which a kit goes while a drink is held (<see cref="FieldHeal.KitChance"/>).</param>
/// <param name="KitFloor">The least chance at which a kit goes at all.</param>
public readonly record struct FieldHealInput(uint Health, uint HealthMax, uint Stamina, int Healing, bool Specialised, int Mode, IncomingRead Read, double KitChance = 0, double KitFloor = 0)
{
    /// <summary>He is under attack: a kit that would leave him no stamina is kept back, as his defence goes with it.</summary>
    public bool KeepsStamina { get; init; }
}

/// <summary>The heal chosen, and what it was chosen from.</summary>
/// <param name="Use">What to use, or null when nothing held heals him.</param>
/// <param name="Kit">The best kit's candidate; its name is empty with none.</param>
/// <param name="Drink">The drink's candidate; its name is empty with none.</param>
/// <param name="Call">Why the drink goes, or is kept.</param>
public readonly record struct FieldHealPick(Remedy? Use, HealCandidate Kit, HealCandidate Drink, HealthDrinkCall Call)
{
    /// <summary>The kit would take the last of his stamina, and is kept back for it (<see cref="FieldHealInput.KeepsStamina"/>).</summary>
    public bool StaminaShort { get; init; }

    /// <summary>What goes now is a drink of stamina, and the kit after it. <see cref="Kit"/> is then the two together.</summary>
    public bool StaminaFirst { get; init; }

    /// <summary>The choice in the log's words.</summary>
    public string Words
    {
        get
        {
            var c = CultureInfo.InvariantCulture;
            string Of(in HealCandidate x) => x.Name.Length == 0 ? "none" : string.Create(c, $"{x.Name} ({x.Chance:P0} for {x.Heal:0.#} in {x.CastSeconds:0.0} s, {HealPick.Sustained(in x):0.0} a second)");
            var why = Call switch
            {
                _ when StaminaFirst => "a kit would take the last of his stamina, so a drink of stamina goes before it",
                HealthDrinkCall.NoneHeld or HealthDrinkCall.NoHealPaid when StaminaShort => "a kit would take the last of his stamina, and his defence with it",
                HealthDrinkCall.NoneHeld => Use is null ? "nothing to heal with" : "no drink is held",
                HealthDrinkCall.NextHitKills => "the next hit kills, and a drink is quicker and never fails",
                HealthDrinkCall.Desperate => "he would not live through the kit's motion",
                HealthDrinkCall.NoHealPaid => Kit.Heal > 0 ? "the kit's chance is too low" : "no kit heals him now",
                _ => "the kit goes first, the drinks are kept",
            };
            return $"kit {Of(Kit)}, drink {Of(Drink)}: {why}";
        }
    }
}

/// <summary>
/// The heal of a role that casts nothing in the field: a healing kit or a health drink of the pack. The fight's emergency and the guard both ask it. The kit stands where a mage's heal stands, and the drinks are kept back by the
/// same rule (<see cref="HealthDrinks.Reserve"/>). See docs/hazzard.md, "How he stays alive".
/// </summary>
/// <param name="log">Where it says what it uses.</param>
/// <param name="category">The log's category.</param>
/// <param name="vital">What it restores, <see cref="Remedies.Health"/> or <see cref="Remedies.Stamina"/>.</param>
public sealed class FieldHeal(ILogSink log, string category, int vital = Remedies.Health)
{
    /// <summary>The uses in a row that the server refused, after which the pack is set aside for <see cref="AsideSeconds"/>. A kit's lost roll is no refusal.</summary>
    public const int MaxRefusals = 2;

    /// <summary>The share of what a healing kit gives that it takes of his stamina (<c>Healer.GetHealAmount</c>).</summary>
    public const double StaminaShare = 1 / 5.0;

    /// <summary>The seconds the pack is set aside.</summary>
    public const double AsideSeconds = 10;

    /// <summary>The seconds between two looks for a kit or a drink that was never appraised.</summary>
    private const double LearnEverySeconds = 1;

    private readonly uint _max = vital == Remedies.Stamina ? MageTemplate.MaxStamina : MageTemplate.MaxHealth;
    private readonly string _word = vital == Remedies.Stamina ? "stamina" : "health";
    private readonly List<uint> _scratch = [];
    private readonly List<Remedy> _held = [];
    private readonly HashSet<uint> _unreadable = [];
    private readonly FieldHeal? _stamina = vital == Remedies.Health ? new FieldHeal(log, category, Remedies.Stamina) : null; // for a kit that waits for stamina
    private IdentifyHandle? _ask;
    private uint _asked;
    private double _learnAt = double.NegativeInfinity;
    private HealHandle? _action;
    private Remedy _used;
    private double _sentAt;
    private double _waitUntil;
    private uint _healthThen;
    private int _refusals;
    private double _asideUntil = double.NegativeInfinity;
    private bool _nothingSaid;

    /// <summary>True while a kit or a drink is being used: he can not swing, and a second one would be refused.</summary>
    public bool Pending => _action is not null || _stamina is { Pending: true };

    /// <summary>True while the pack is set aside after <see cref="MaxRefusals"/> refusals: nothing of it can be used now, whatever <see cref="Look"/> names.</summary>
    public bool Aside(double clock) => clock < _asideUntil;

    /// <summary>True while the server is asked what a thing of the pack gives back.</summary>
    public bool Asking => _ask is { IsCompleted: false };

    /// <summary>The line these heals answer, in a fight or on a walk: told what a kit takes, and each use's end. Null for the keeper's, which has no such line.</summary>
    public FightEmergency? Line
    {
        get => _line;
        init
        {
            _line = value;
            _line?.HealTakes(RemedyTimes.KitInCombat);
        }
    }

    private readonly FightEmergency? _line;

    /// <summary>
    /// The least chance at which a kit goes while a drink is held, and the least at which it goes at all: the vitals keeper's <see cref="RecoveryOptions.Chance"/> and <see cref="RecoveryOptions.FloorChance"/>. 0 in a fight, where a
    /// poor chance is better than none.
    /// </summary>
    public (double Wanted, double Floor) KitChance { get; init; }

    /// <summary>The uses asked of the server, refused ones included.</summary>
    public int Sent { get; private set; }

    /// <summary>The kits' uses that healed him and the drinks that did.</summary>
    public int Heals { get; private set; }

    /// <summary>The health they gave back, by the server's own lines.</summary>
    public long Restored { get; private set; }

    /// <summary>True when a use that gives <paramref name="gift"/> leaves him some of his stamina. At none every attack lands, and that takes more than the next uses give back (docs/hazzard.md, "How he stays alive").</summary>
    public static bool Spares(double stamina, double gift) => stamina >= StaminaKept(gift);

    /// <summary>The least stamina for a use that gives <paramref name="gift"/>.</summary>
    public static double StaminaKept(double gift) => (gift * StaminaShare) + 1;

    /// <summary>The kit's candidate at <paramref name="i"/>: ACE's chance, the mean of its roll, and its motion's length.</summary>
    public static HealCandidate Kit(in Remedy kit, in FieldHealInput i)
    {
        // Healer.GetHealAmount, Healer.cs:253-298 @95ef426d: 0.2 to 0.5 of (Healing x HealkitMod), twice that in 10 % of the uses, cut to the missing health and to five times his stamina.
        var missing = Missing(in i);
        var whole = i.Healing * kit.Mod;
        var cap = Math.Min(missing, i.Stamina * 5.0);
        var heal = (0.9 * MeanUnder(0.2 * whole, 0.5 * whole, cap)) + (0.1 * MeanUnder(0.4 * whole, whole, cap));
        return new HealCandidate(kit.Name, kit.Guid, heal, 0, HealChance.Estimate(i.Healing, kit.Boost, i.Specialised, (int)missing, RemedyTimes.InCombat(i.Mode)), 0, RemedyTimes.Kit(i.Mode));
    }

    /// <summary>The drink's candidate: it gives its whole boost and never fails (<c>Food.BoostVital</c>, Food.cs @95ef426d).</summary>
    public static HealCandidate Drink(in Remedy drink, in FieldHealInput i) => new(drink.Name, drink.Guid, Math.Min(drink.Boost, Missing(in i)), 0, 1, 0, RemedyTimes.Drink(i.Mode).Whole);

    /// <summary>
    /// Which one to use. Of the kits, the one that heals the most a second and leaves him some stamina under attack. Of the drinks, the biggest that is not wasted in part, or the smallest when every one is. Between them the drink goes when no kit heals him, when the next hit
    /// kills or when he would not live through the kit's motion; but not where only the kit lifts him over the next hit. A kit that waits for stamina has a drink of stamina go first, where he lives through its motion: with none left every
    /// attack on him lands, and a pack then takes more than a drink of health gives.
    /// </summary>
    /// <param name="held">The health kits and drinks held.</param>
    /// <param name="i">What is read of him.</param>
    /// <param name="stamina">The drink of stamina he would use now, or null.</param>
    public static FieldHealPick Choose(IReadOnlyList<Remedy> held, in FieldHealInput i, Remedy? stamina = null)
    {
        var missing = Missing(in i);
        Remedy? kit = null, drink = null;
        var spends = false; // the kit would take the last of his stamina
        HealCandidate kitCandidate = new(string.Empty, 0, 0, 0, 0, 0, 0), drinkCandidate = kitCandidate;
        var drinks = 0;
        for (var n = 0; n < held.Count; n++)
        {
            var one = held[n];
            if (one.IsKit)
            {
                var candidate = Kit(in one, in i);
                var last = i.KeepsStamina && !Spares(i.Stamina, candidate.Heal);
                if (kit is null || (last == spends ? HealPick.Sustained(in candidate) > HealPick.Sustained(in kitCandidate) : spends))
                {
                    (kit, kitCandidate, spends) = (one, candidate, last);
                }

                continue;
            }

            drinks += one.Left;
            if (drink is not { } best || (one.Boost <= missing ? best.Boost > missing || one.Boost > best.Boost : one.Boost < best.Boost))
            {
                drink = one;
            }
        }

        if (drink is { } chosen)
        {
            drinkCandidate = Drink(in chosen, in i);
        }

        if (missing <= 0)
        {
            return new FieldHealPick(null, kitCandidate, drinkCandidate, HealthDrinkCall.HealFirst);
        }

        var motion = RemedyTimes.Drink(i.Mode).Whole;
        if (spends && kit is { } waits && stamina is not null && kitCandidate.Chance > 0 && kitCandidate.Chance >= i.KitFloor && i.Read.Survives(i.Health, motion))
        {
            var rested = Kit(in waits, i with { Stamina = uint.MaxValue });
            return new FieldHealPick(stamina, rested with { CastSeconds = rested.CastSeconds + motion }, drinkCandidate, HealthDrinkCall.HealFirst) { StaminaShort = true, StaminaFirst = true };
        }

        var heals = kit is not null && !spends && HealPick.Sustained(in kitCandidate) > 0 && kitCandidate.Chance >= i.KitFloor;
        var call = HealthDrinks.Reserve(drinks, drinks > 0, heals && kitCandidate.Chance >= i.KitChance, i.Read.NextHitKills(i.Health), heals && !i.Read.Survives(i.Health, kitCandidate.CastSeconds));
        var drinkNow = HealthDrinks.Drinks(call);
        if (heals && call is (HealthDrinkCall.NextHitKills or HealthDrinkCall.Desperate))
        {
            var quick = drinkCandidate with { CastSeconds = RemedyTimes.Drink(i.Mode).Effect };
            drinkNow = FightHealPick.SaveChance(in quick, i.Read, i.Health) >= FightHealPick.SaveChance(in kitCandidate, i.Read, i.Health);
            call = drinkNow ? call : HealthDrinkCall.HealFirst;
        }

        return new FieldHealPick(drinkNow ? drink : heals ? kit : null, kitCandidate, drinkCandidate, call) { StaminaShort = spends };
    }

    /// <summary>Asks the server about a kit or a drink of the pack that was never appraised, one at a time, so that its numbers are known before he needs it.</summary>
    public void Learn(IGameSessionView session, double clock)
    {
        if (_ask is { IsCompleted: false } || clock - _learnAt < LearnEverySeconds)
        {
            return;
        }

        var state = session.State;
        if (_ask is { } done)
        {
            if (!state.Appraisals.TryGet(_asked, out _) && _unreadable.Add(_asked))
            {
                log.Warn(category, $"TODO(remedy-unread): the server did not say what the {NameOf(state, _asked)} 0x{_asked:X8} gives back: it is not used ({done.Outcome?.Detail ?? "no answer"})");
            }

            _ask = null;
        }

        _learnAt = clock;
        Remedies.Held(state, _scratch, vital, _held, out var unread, _unreadable);
        if (unread != 0)
        {
            (_asked, _ask) = (unread, session.Actions.Identify(unread, ActionSource.Automation));
        }
    }

    /// <summary>What he would use now. Nothing is sent.</summary>
    public FieldHealPick Look(IGameSessionView session, uint health, uint healthMax, in IncomingRead read)
    {
        Remedies.Held(session.State, _scratch, vital, _held, out _);
        var input = Read(session, health, healthMax, in read);
        var pick = Choose(_held, in input);
        return pick.StaminaShort && _stamina?.LookNow(session) is { } drink ? Choose(_held, in input, drink) : pick;
    }

    // What of the pack would give him stamina now, or null
    private Remedy? LookNow(IGameSessionView session) =>
        !Aside(session.Clock.Now) && session.State.Self.Qualities.TryGetVitalLevels(_max, out var now, out var most) ? Look(session, now, most, default).Use : null;

    /// <summary>What he would use with stamina to spare, for the race: it counts itself what the uses take of it (<see cref="RaceStamina"/>). Nothing is sent.</summary>
    public FieldHealPick LookRested(IGameSessionView session, uint health, uint healthMax, in IncomingRead read)
    {
        ArgumentNullException.ThrowIfNull(session);
        Remedies.Held(session.State, _scratch, vital, _held, out _);
        return Choose(_held, Read(session, health, healthMax, in read) with { Stamina = uint.MaxValue });
    }

    /// <summary>
    /// All he holds to heal with, as one stock for a fight: the uses left in it, and what one gives and takes on average, used at <paramref name="health"/> in the stance of a fight with stamina to spare. Nothing is sent.
    /// </summary>
    public HealStock Stock(IGameSessionView session, uint health, uint healthMax)
    {
        ArgumentNullException.ThrowIfNull(session);
        Remedies.Held(session.State, _scratch, vital, _held, out _);
        return Stock(_held, Read(session, health, healthMax, default) with { Mode = CombatModes.Melee, Stamina = uint.MaxValue });
    }

    /// <summary>The health at which he takes to them in a fight: the emergency's floor, or what he has under it.</summary>
    internal static uint From(uint health, uint healthMax, int floorPercent) => Math.Min(health, (uint)Math.Ceiling(healthMax * floorPercent / 100.0));

    private static HealStock Stock(List<Remedy> held, in FieldHealInput input)
    {
        var (uses, gift, seconds, kits) = (0, 0.0, 0.0, 0.0);
        foreach (var it in held)
        {
            var one = it.IsKit ? Kit(in it, in input) : Drink(in it, in input);
            var given = HealPick.Sustained(in one) * one.CastSeconds;
            if (given > 0)
            {
                (uses, gift, seconds) = (uses + it.Left, gift + (it.Left * given), seconds + (it.Left * one.CastSeconds));
                kits += it.IsKit ? it.Left * given : 0;
            }
        }

        return uses > 0 ? new HealStock(uses, gift / uses, seconds / uses, input.Health) { KitShare = kits / gift } : default;
    }

    /// <summary>The seconds until the kit or the drink he would use now gives something back; 0 with nothing to use.</summary>
    public double SecondsToGive(IGameSessionView session, uint now, uint max)
    {
        var mode = session.State.Self.Qualities.CombatMode;
        return Look(session, now, max, default).Use is { } use ? use.IsKit ? RemedyTimes.Kit(mode) : RemedyTimes.Drink(mode).Effect : 0;
    }

    /// <summary>One kit after another until his health is at <paramref name="upTo"/>, with nothing on him; no drink goes for that. True while it goes on.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="upTo">The health to reach.</param>
    /// <param name="place">Who asks, for the log.</param>
    public bool KitsUpTo(IGameSessionView session, double clock, uint upTo, string place)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (Pending)
        {
            _ = Runs(session, clock);
            return true;
        }

        if (Aside(clock) || !session.State.Self.Qualities.TryGetVitalLevels(_max, out var health, out var most) || health >= Math.Min(upTo, most) || Look(session, health, most, default) is not { Use: { IsKit: true } kit } pick)
        {
            return false;
        }

        Take(session, in kit, clock, health, most, default, pick.Words, place);
        return true;
    }

    /// <summary>Uses the kit or the drink <see cref="Choose"/> names, and reads what it did. True while it is in his hands.</summary>
    /// <param name="session">The session.</param>
    /// <param name="clock">The session clock.</param>
    /// <param name="read">What hits him.</param>
    /// <param name="place">Who asks, for the log.</param>
    public bool Step(IGameSessionView session, double clock, in IncomingRead read, string place)
    {
        if (Pending)
        {
            return Runs(session, clock);
        }

        Learn(session, clock);
        var q = session.State.Self.Qualities;
        if (Aside(clock) || !q.TryGetVitalLevels(_max, out var health, out var healthMax) || (health == 0 && vital == Remedies.Health))
        {
            return false;
        }

        var pick = Look(session, health, healthMax, in read);
        if (pick.Use is not { } use)
        {
            if (!_nothingSaid)
            {
                _nothingSaid = true;
                log.Warn(category, string.Create(CultureInfo.InvariantCulture, $"{place}: {_word} {health} of {healthMax}: {pick.Words}"));
            }

            return false;
        }

        if (pick.StaminaFirst)
        {
            log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{place}: {_word} {health} of {healthMax}: {pick.Words}"));
            return _stamina!.Step(session, clock, in read, place);
        }

        Take(session, in use, clock, health, healthMax, in read, pick.Words, place);
        return Pending;
    }

    // True while the one in his hands is on its way; one that got no answer in its time is over
    private bool Runs(IGameSessionView session, double clock)
    {
        if (_action is null)
        {
            return _stamina!.Runs(session, clock);
        }

        if (clock < _waitUntil)
        {
            return true;
        }

        Settle(_action, session);
        return false;
    }

    private void Take(IGameSessionView session, in Remedy use, double clock, uint health, uint healthMax, in IncomingRead read, string why, string place)
    {
        _nothingSaid = false;
        log.Info(category, string.Create(CultureInfo.InvariantCulture, $"{place}: {use.Name} 0x{use.Guid:X8} ({use.Left} left) at {_word} {health} of {healthMax}, incoming {read.PerSecond:0.0} a second, biggest hit {read.BiggestHit:0}: {why}"));
        Send(session, in use, clock, health, healthMax);
    }

    /// <summary>What <see cref="Choose"/> reads, from the live state.</summary>
    private FieldHealInput Read(IGameSessionView session, uint health, uint healthMax, in IncomingRead read)
    {
        var self = session.State.Self;
        var stamina = self.Qualities.TryGetVitalLevels(MageTemplate.MaxStamina, out var now, out _) ? now : 0;
        _ = RecoveryRules.ReadHealingSkill(self.Qualities, out var healing, out var specialised);
        return new FieldHealInput(health, healthMax, stamina, healing, specialised, self.Qualities.CombatMode, read, KitChance.Wanted, KitChance.Floor)
        {
            KeepsStamina = vital == Remedies.Health && session.Clock.Now - ThreatBoard.For(session).LastAttackAt < RebuffDriver.FightQuietSeconds,
        };
    }

    private void Send(IGameSessionView session, in Remedy use, double clock, uint health, uint healthMax)
    {
        var sent = use.IsKit ? session.Actions.UseWithTarget(use.Guid, session.State.Self.Guid, ActionSource.Automation) : session.Actions.Drink(use.Guid, ActionSource.Automation);
        (_action, _used, _sentAt, _healthThen) = (sent, use, clock, health);
        Sent++;
        _waitUntil = clock + RemedyTimes.Wait(use.IsKit, session.State.Self.Qualities.CombatMode);
        if (sent.IsCompleted)
        {
            Settle(sent, session);
            return;
        }

        RemedyUse.Note(session.State, new RemedyUse(use.Name, vital, health, healthMax));
        sent.Completed += _ => Settle(sent, session);
    }

    private void Settle(HealHandle handle, IGameSessionView session)
    {
        if (!ReferenceEquals(handle, _action))
        {
            return;
        }

        _action = null;
        RemedyUse.Note(session.State, null);
        _ = _line?.Ended(handle.Result is { Restored: true }, handle.Result is { Kind: HealResultKind.FailedRoll }, session.Clock.Now - _sentAt, session.Clock.Now);
        var c = CultureInfo.InvariantCulture;
        var state = session.State;
        var now = state.Self.Qualities.TryGetVitalLevels(_max, out var health, out var max) ? string.Create(c, $"{health} of {max}") : "unread";
        if (handle.Outcome is { Kind: ActionOutcomeKind.Confirmed })
        {
            _refusals = 0;
            if (handle.Result is { Restored: true } result)
            {
                Heals++;
                Restored += result.Amount;
            }

            log.Info(category, string.Create(c, $"{_used.Name}: {handle.Outcome?.Detail}; {_word} {_healthThen} then {now}; heals={Heals} restored={Restored}"));
            SayLast(state, handle.Result);
            return;
        }

        var aside = ++_refusals >= MaxRefusals;
        log.Warn(category, string.Create(c, $"{_used.Name}: not used: {handle.Outcome?.Detail ?? "no answer"}; {_word} {_healthThen} then {now}; {_refusals} in a row{(aside ? string.Create(c, $": the kits and drinks are set aside {AsideSeconds:0} s") : string.Empty)}"));
        if (aside)
        {
            (_refusals, _asideUntil) = (0, session.Clock.Now + AsideSeconds);
        }
    }

    private void SayLast(GameState state, HealResult? result)
    {
        var gone = result is { Left: 0 } || !state.Objects.TryGet(_used.Guid, out var o) || Remedies.Of(state, o) is null;
        if (!gone)
        {
            return;
        }

        Remedies.Held(state, _scratch, vital, _held, out _);
        int uses = 0, drinks = 0;
        foreach (var one in _held)
        {
            if (one.Guid != _used.Guid)
            {
                (uses, drinks) = one.IsKit ? (uses + one.Left, drinks) : (uses, drinks + one.Left);
            }
        }

        log.Warn(category, string.Create(CultureInfo.InvariantCulture, $"the last {(_used.IsKit ? "use of the " : string.Empty)}{_used.Name} is gone: {uses} kit use(s) and {drinks} {_word} drink(s) are left"));
    }

    private static uint Missing(in FieldHealInput i) => i.HealthMax > i.Health ? i.HealthMax - i.Health : 0;

    private static string NameOf(GameState state, uint guid) => state.Objects.TryGet(guid, out var o) ? o.Name ?? "item" : "item";

    /// <summary>The mean of a roll that is even from <paramref name="low"/> to <paramref name="high"/> and cut at <paramref name="cap"/>.</summary>
    private static double MeanUnder(double low, double high, double cap) =>
        cap >= high ? (low + high) / 2
        : cap <= low ? cap
        : ((((cap * cap) - (low * low)) / 2) + (cap * (high - cap))) / (high - low);
}
