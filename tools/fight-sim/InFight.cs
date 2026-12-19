// Follows ACEmulator/ACE@95ef426d Source/ACE.Server/WorldObjects/Player_Magic.cs (CalculateManaUsage: a fizzle costs 5 and a cast whose rolled cost is over the mana held is refused, 566-588; the effect at the cast's end),
// Player_Combat.cs (the stamina an attack thrown at her costs in a combat mode: an evade 302-334 with Endurance's chance to spare it when the defence is trained, a hit 512-518) and Creature_Vitals.cs (VitalHeartBeat) (AGPL-3.0):
// her fight's sequence re-expressed around calls into ACE's own functions on the real objects. No ACE source is copied (docs/third-party/fight-sim.md).
//
// Her in-fight policy (docs/fight-sim.md, "With her heals"): one to N creatures on her at once, every cast chosen by the client's own rules (InFightRules.cs) and played through ACE: her bolt's damage drawn from ACE's sampled
// strikes (as Commands.Kills draws it), each heal, drain and press cast by ACE's TryCastSpell on her and the creature with their vitals as the fight has left them (a drain takes its share of what the creature holds NOW), each
// cast's mana rolled by ACE's CalculateManaUsage, her regeneration ACE's VitalHeartBeat on her every 5 s, the creatures' attacks the race's sampled fights (Blows.Sample) landing at their own times until the creature falls.

using System.Globalization;
using System.Text;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Entity;
using ACE.Server.WorldObjects;
using ACE.Server.WorldObjects.Entity;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.FightSim;

/// <summary>Her side of the fight: the player object and the spells the rules may choose, each with its ACE spell.</summary>
internal sealed class HerFight
{
    private readonly Dictionary<uint, Spell> _ace = [];

    private HerFight(Player her) => Her = her;

    /// <summary>The player.</summary>
    public Player Her { get; }

    /// <summary>The Heal Self level the fight casts (the highest known whose cast chance reaches <see cref="BuffOptions.DefaultCastChance"/>, VitalsMeans.Pick), or null.</summary>
    public FightSpell? HealSelf { get; private set; }

    /// <summary>The Drain Health Other levels she knows, lowest first.</summary>
    public IReadOnlyList<FightSpell> HealthDrains { get; private set; } = [];

    /// <summary>The Stamina to Mana Self levels she knows, lowest first.</summary>
    public IReadOnlyList<FightSpell> Presses { get; private set; } = [];

    /// <summary>The Drain Stamina Other level the fight casts (the highest known whose cast chance reaches <see cref="BuffOptions.DefaultCastChance"/>), or null.</summary>
    public FightSpell? StaminaDrain { get; private set; }

    /// <summary>
    /// The Revitalize Self levels she knows (I to VII, <see cref="VitalsMeans.RevitalizeSelf"/>, the live refill's list: <c>FightRefill.Fill</c>) whose cast chance reaches <see cref="BuffOptions.DefaultCastChance"/>,
    /// lowest first, each with its boost row: the policy prices the stamina a press takes by them (<see cref="VitalsPolicy.RefillPrice"/>) and casts them (<see cref="VitalsMove.Revitalize"/>).
    /// </summary>
    public IReadOnlyList<(FightSpell Spell, BoostRow Row)> Revitalizes { get; private set; } = [];

    /// <summary>Her regeneration a second in magic stance (ACE's heartbeat on her, from empty: <see cref="Economy.RegenPerTick"/>).</summary>
    public (double Health, double Stamina, double Mana) Regen { get; private set; }

    /// <summary>Her Mana Conversion as the rules read it (0: untrained).</summary>
    public uint ManaConversion { get; private set; }

    /// <summary>The chance an evaded attack costs her no stamina (Player_Combat.cs:302-334: her base Endurance's curve, only with the defence trained), melee and missile.</summary>
    public (double Melee, double Missile) SparedOnEvade { get; private set; }

    /// <summary>The seconds the client's loop adds to each cast (<c>--cast-overhead</c>).</summary>
    public double Overhead { get; private set; }

    /// <summary>The spells the fight treats as known though her book lacks them (<c>--with</c>), marked <c>*</c> in the report.</summary>
    public IReadOnlySet<uint> Tried { get; private set; } = new HashSet<uint>();

    /// <summary>The levels left out by the level floor: her pack lacks a component of their formula (<see cref="PackFloor"/>), each with the first component it lacks.</summary>
    public IReadOnlyList<string> Unpaid { get; private set; } = [];

    /// <summary>Her vitals at a fight's first try: her maxima, or what <see cref="Playing"/> was given (<c>--start-health</c>, <c>--start-stamina</c>, <c>--start-mana</c>), each at most its maximum.</summary>
    public (uint Health, uint Stamina, uint Mana) Start { get; private set; }

    /// <summary>
    /// Her vitals at the first try of each fight in turn (<c>--starts</c>: a live log's pulls, one a kill), each at most its maximum; empty: every fight from <see cref="Start"/>. Her vitals rules are not
    /// linear in her vitals (an emergency's line, a press whose whole give must fit), so a list of the pulls a live log gives is played, not their mean.
    /// </summary>
    public IReadOnlyList<(uint Health, uint Stamina, uint Mana)> Starts { get; private set; } = [];

    /// <summary>Her vitals at the first try of fight <paramref name="fight"/> (0 first): the next of <see cref="Starts"/> in turn, else <see cref="Start"/>.</summary>
    public (uint Health, uint Stamina, uint Mana) StartOf(int fight) => Starts.Count > 0 ? Starts[fight % Starts.Count] : Start;

    /// <summary>The fight's first-cast waits and turns (<c>--hands-wait</c>, <c>--send-wait</c>, <c>--turn-degrees</c>, <c>--switch-degrees</c>) and the distance of every cast (<c>--distance</c>).</summary>
    public KillEnds Ends { get; private set; } = KillEnds.Contact;

    /// <summary>ACE's turn before her first cast at a creature (<see cref="Strikes.TurnSeconds"/> of <see cref="KillEnds.TurnDegrees"/>).</summary>
    public double FirstTurn { get; private set; }

    /// <summary>ACE's turn before a cast at another creature than the one she faces (<see cref="Strikes.TurnSeconds"/> of <see cref="KillEnds.SwitchDegrees"/>).</summary>
    public double SwitchTurn { get; private set; }

    /// <summary>The fights played from <paramref name="ends"/>' waits and turns and her vitals at their start (null: her maximum).</summary>
    /// <param name="ends">The waits, turns and distance.</param>
    /// <param name="health">Her health at the first try.</param>
    /// <param name="stamina">Her stamina at the first try.</param>
    /// <param name="mana">Her mana at the first try.</param>
    /// <param name="starts">Her vitals at the first try of each fight in turn (<see cref="Starts"/>), or null.</param>
    public HerFight Playing(KillEnds ends, uint? health = null, uint? stamina = null, uint? mana = null, IReadOnlyList<(uint Health, uint Stamina, uint Mana)>? starts = null)
    {
        ArgumentNullException.ThrowIfNull(ends);
        Ends = ends;
        (FirstTurn, SwitchTurn) = (Strikes.TurnSeconds(Her, ends.TurnDegrees), Strikes.TurnSeconds(Her, ends.SwitchDegrees));
        Start = (Capped(health, Her.Health), Capped(stamina, Her.Stamina), Capped(mana, Her.Mana));
        Starts = [.. (starts ?? []).Select(s => (Capped(s.Health, Her.Health), Capped(s.Stamina, Her.Stamina), Capped(s.Mana, Her.Mana)))];
        return this;
    }

    private static uint Capped(uint? value, CreatureVital vital) => Math.Min(value ?? vital.MaxValue, vital.MaxValue);

    /// <summary>The rules' figures of a cast the fight's decider throws (an opener or a war shape): its seconds as given, ACE's level, base mana and power.</summary>
    /// <param name="spell">The spell.</param>
    /// <param name="seconds">Its whole cast, the overhead in.</param>
    /// <param name="castChance">Her chance it does not fizzle.</param>
    /// <param name="recoil">The part after its effect.</param>
    public static FightSpell Thrown(Spell spell, double seconds, double castChance, double recoil) =>
        new(spell.Id, spell.Name, (int)spell.Level, spell.BaseMana, spell.Power, seconds, castChance, default) { Recoil = recoil };

    /// <summary>The ACE spell of <paramref name="spell"/>.</summary>
    /// <param name="spell">The rules' spell.</param>
    public Spell Ace(FightSpell spell) => _ace[spell.Id];

    /// <summary>
    /// The rules' figures of one of her spells: ACE's cast seconds (Strikes.CastSeconds) and cast chance; its level and transfer row the client's own when given (<paramref name="level"/>, <paramref name="row"/>), else the spell
    /// table's.
    /// </summary>
    public FightSpell Rule(Spell spell, int level = 0, TransferRow? row = null)
    {
        _ace[spell.Id] = spell;
        var transfer = row ?? (spell.MetaSpellType == SpellType.Transfer
            ? new TransferRow(spell.Id, (uint)spell.Source, (uint)spell.Destination, spell.Proportion, spell.LossPercent, spell.TransferCap)
            : default);
        return new FightSpell(spell.Id, spell.Name, level > 0 ? level : (int)spell.Level, spell.BaseMana, spell.Power, Strikes.CastSeconds(Her, spell) + Overhead, Strikes.CastChance(Her, spell), transfer) { Recoil = Strikes.RecoilSeconds(Her, spell) };
    }

    /// <summary>
    /// Her spells and figures, read once from the player. The levels the fight offers are the client's own lists, each level's number its place in the list: Drain Health Other I to VII (<see cref="DrainPicker.Ids"/>, its rows;
    /// the incantation is a name-only row and is not offered), Stamina to Mana Self I to VIII (<see cref="BuffStatMods.StaminaToMana"/>), Heal Self I to VII (<see cref="VitalsMeans.HealSelf"/>, the highest
    /// cast at <see cref="BuffOptions.DefaultCastChance"/>, as <c>FightDrain.Fill</c> reads it); Drain Stamina Other by the spell table (a target source and a caster destination, stamina to stamina), the highest cast at that chance.
    /// </summary>
    /// <param name="her">The player.</param>
    /// <param name="castOverhead">The client's loop overhead a cast.</param>
    /// <param name="tried">
    /// Spells to treat as known though her book lacks them (<c>--with</c>, "what would a scroll buy"): a Stamina to Mana Self, Drain Health Other, Heal Self or Drain Stamina Other level joins the levels the rules may
    /// choose, cast through ACE with her own skill exactly as a learned one (the book is not changed). Other spells in the list change nothing here (the bolt is the race's).
    /// </param>
    public static HerFight Of(Player her, double castOverhead, IReadOnlyCollection<uint>? tried = null)
    {
        var fight = new HerFight(her) { Overhead = castOverhead, Start = (her.Health.MaxValue, her.Stamina.MaxValue, her.Mana.MaxValue) };
        var known = (her.Biota.PropertiesSpellBook?.Keys ?? []).Select(id => (uint)id).ToHashSet();
        fight.Tried = (tried ?? []).Where(id => !known.Contains(id)).ToHashSet();
        known.UnionWith(fight.Tried);
        var shortOf = PackFloor.Of(her);
        var skipped = new List<string>();
        bool Paid(uint id)
        {
            // The level floor (FightDrain.Fill's payable, VitalsMeans.Pick's held, ChooseOpenerLevel's shortOf, the dance's levels): a level whose components her pack lacks is not offered.
            if (!Build.ClientSpells.TryGetValue(id, out var info) || shortOf(info) is not { } need)
            {
                return true;
            }

            skipped.Add(info.Name + " needs " + need);
            return false;
        }

        IEnumerable<(Spell Spell, int Level)> Listed(IEnumerable<uint> ids) => ids.Select((id, i) => (Id: id, Level: i + 1)).Where(x => known.Contains(x.Id) && Paid(x.Id)).Select(x => (new Spell(x.Id), x.Level)).Where(x => !x.Item1.NotFound);
        fight.HealthDrains = [.. Listed(DrainPicker.Ids).Select(x => fight.Rule(x.Spell, x.Level, DrainPicker.RowOf(x.Spell.Id)))];
        fight.Presses = [.. Listed(BuffStatMods.StaminaToMana.Select(r => r.Id)).Select(x => fight.Rule(x.Spell, x.Level, BuffStatMods.StaminaToMana[x.Level - 1]))];
        fight.HealSelf = Listed(VitalsMeans.HealSelf).Select(x => fight.Rule(x.Spell, x.Level)).LastOrDefault(s => s.CastChance >= BuffOptions.DefaultCastChance);
        fight.Revitalizes = [.. Listed(VitalsMeans.RevitalizeSelf).Where(x => BuffStatMods.BoostOf(x.Spell.Id) is not null).Select(x => (Spell: fight.Rule(x.Spell, x.Level), Row: BuffStatMods.BoostOf(x.Spell.Id)!.Value)).Where(r => r.Spell.CastChance >= BuffOptions.DefaultCastChance)];
        var book = known.Select(id => new Spell(id)).Where(s => !s.NotFound && s.School == MagicSchool.LifeMagic).OrderBy(s => s.Power).ToList();
        fight.StaminaDrain = book.Where(s => s.MetaSpellType == SpellType.Transfer && !s.IsSelfTargeted && s.Source == PropertyAttribute2nd.Stamina && s.Destination == PropertyAttribute2nd.Stamina
            && s.TransferFlags.HasFlag(TransferFlags.TargetSource) && s.TransferFlags.HasFlag(TransferFlags.CasterDestination) && Paid(s.Id)).Select(s => fight.Rule(s)).LastOrDefault(s => s.CastChance >= BuffOptions.DefaultCastChance);
        fight.Regen = (Economy.RegenPerTick(her, her.Health) / 5, Economy.RegenPerTick(her, her.Stamina) / 5, Economy.RegenPerTick(her, her.Mana) / 5);
        var conversion = her.GetCreatureSkill(Skill.ManaConversion);
        fight.ManaConversion = conversion.AdvancementClass >= SkillAdvancementClass.Trained ? conversion.Current : 0;
        fight.SparedOnEvade = (Spared(her, Skill.MeleeDefense), Spared(her, Skill.MissileDefense));
        fight.Unpaid = [.. skipped.Distinct(StringComparer.Ordinal)];
        return fight;
    }

    /// <summary>Player_Combat.cs:302-334: with the defence trained, an evade costs no stamina at (E² x 0.000005 + E x 0.00124 - 0.07) on her base Endurance E, from 0 to 0.75; untrained, it always costs one.</summary>
    private static double Spared(Player her, Skill defence)
    {
        if (her.GetCreatureSkill(defence).AdvancementClass < SkillAdvancementClass.Trained)
        {
            return 0;
        }

        double e = her.Endurance.Base;
        return Math.Clamp((e * e * 0.000005) + (e * 0.00124) - 0.07, 0, 0.75);
    }

    /// <summary>Her spells in words, for the report.</summary>
    public string Describe()
    {
        var tried = Tried;
        string Of(FightSpell s) => string.Create(CultureInfo.InvariantCulture, $"{s.Name}{(tried.Contains(s.Id) ? " *" : string.Empty)} ({s.CastChance:P0}, {s.Seconds:0.00} s, base mana {s.BaseMana})");
        return string.Create(CultureInfo.InvariantCulture,
            $"Heal Self: {(HealSelf is null ? "none at a cast chance of " + BuffOptions.DefaultCastChance.ToString("P0", CultureInfo.InvariantCulture) : Of(HealSelf))}; Drain Health Other: {(HealthDrains.Count == 0 ? "none" : string.Join(", ", HealthDrains.Select(Of)))}; Stamina to Mana: {(Presses.Count == 0 ? "none" : string.Join(", ", Presses.Select(Of)))}; Drain Stamina Other: {(StaminaDrain is null ? "none" : Of(StaminaDrain))}; Revitalize Self (the policy casts it for the press after it): {(Revitalizes.Count == 0 ? "none" : string.Join(", ", Revitalizes.Select(r => Of(r.Spell))))}; Mana Conversion {ManaConversion}; regeneration a second health {Regen.Health:0.00}, stamina {Regen.Stamina:0.00}, mana {Regen.Mana:0.00}; left out by the level floor (her pack's components, LevelFloor.ShortOf): {(Unpaid.Count == 0 ? "none" : string.Join(", ", Unpaid))}");
    }
}

/// <summary>A kind of creature in the fight: the object, her bolt on it, its sampled attacks, its regeneration, and the rules' figures.</summary>
internal sealed class FoeFight
{
    /// <summary>The creature object (one a kind: its vitals are set to the fight's before each of her casts on it).</summary>
    public required Creature Monster { get; init; }

    /// <summary>The rules' figures.</summary>
    public required FoeKind Rules { get; init; }

    /// <summary>Her bolt on it, sampled through ACE.</summary>
    public required Strike Strike { get; init; }

    /// <summary>Its attacks on her, by sampled fight.</summary>
    public required BlowLog Log { get; init; }

    /// <summary>Its health regained each 5 s heartbeat (Commands.RegenPerTick).</summary>
    public required double HealthPerTick { get; init; }

    /// <summary>Its stamina regained each heartbeat (ACE's VitalHeartBeat on it, from empty).</summary>
    public required double StaminaPerTick { get; init; }

    /// <summary>Her casts' flights to it from <see cref="KillEnds.Distance"/>.</summary>
    public required KillEndsOn Ends { get; init; }

    /// <summary>The fight's decider before and among her bolts at it (the opener and the war shapes, <see cref="Openers.PlanFor"/>), or null: the bolt alone.</summary>
    public FightPlan? Plan { get; init; }

    /// <summary>The kind, from her bolt on it and its attacks: every figure ACE's.</summary>
    /// <param name="her">Her side (its <see cref="HerFight.Ends"/> give the flights).</param>
    /// <param name="monster">The creature.</param>
    /// <param name="strike">Her bolt on it: the client's war pick.</param>
    /// <param name="blows">Its attacks on her (the race's: its debuffs staying on her when it has any).</param>
    /// <param name="plan">The fight's decider at it, made on <paramref name="strike"/>, or null.</param>
    public static FoeFight Of(HerFight her, Creature monster, Strike strike, BlowReport blows, FightPlan? plan = null)
    {
        var plain = strike.Plain.DefaultIfEmpty(0).ToList();
        WorldObject.MagicDefenseCheck(her.Her.GetCreatureSkill(Skill.LifeMagic).Current, monster.GetEffectiveMagicDefense(), out var resist);
        var seconds = strike.CastSeconds + her.Overhead;
        var bolt = HerFight.Thrown(strike.Spell, seconds, strike.CastChance, strike.RecoilSeconds);
        var rules = new FoeKind(monster.Name, monster.Health.MaxValue, monster.Stamina.MaxValue, blows.DamagePerSecond, bolt, strike.MeanLanded, plain.Max() - plain.Min(), strike.CastChance * strike.LandChance,
            seconds > 0 ? strike.MeanPerCast * strike.CastChance / seconds : 0, 1 - resist, monster.GetResistanceMod(ResistanceType.HealthDrain), monster.GetResistanceMod(ResistanceType.StaminaDrain));
        return new FoeFight
        {
            Monster = monster, Rules = rules, Strike = strike, Log = BlowLog.Of(blows), HealthPerTick = Commands.RegenPerTick(monster), StaminaPerTick = PerTick(monster, monster.Stamina),
            Ends = KillEndsOn.Of(her.Her, monster, her.Ends), Plan = plan,
        };
    }

    private static double PerTick(Creature monster, CreatureVital vital)
    {
        var saved = vital.Current;
        monster.UpdateVital(vital, 1);
        const int Ticks = 12;
        for (var i = 0; i < Ticks; i++)
        {
            monster.VitalHeartBeat(vital);
        }

        var gained = (double)(vital.Current - 1) / Ticks;
        monster.UpdateVital(vital, saved);
        return gained;
    }
}

/// <summary>A creature's sampled attacks, fight by fight, in time order (from <see cref="BlowReport"/>).</summary>
internal sealed class BlowLog
{
    private BlowLog(double length, double[][] times, int[][] damage, byte[][] kinds, int[] secondHalf)
    {
        (Length, Times, Damage, Kinds, SecondHalf) = (length, times, damage, kinds, secondHalf);
    }

    /// <summary>A blow that is a melee swing.</summary>
    public const byte Melee = 1;

    /// <summary>A blow that is a missile.</summary>
    public const byte Missile = 2;

    /// <summary>A blow that is a spell.</summary>
    public const byte SpellBlow = 3;

    /// <summary>Each sampled fight's length, seconds.</summary>
    public double Length { get; }

    /// <summary>The fights: each blow's time.</summary>
    public double[][] Times { get; }

    /// <summary>Each blow's damage to her.</summary>
    public int[][] Damage { get; }

    /// <summary>Each blow's kind (<see cref="Melee"/>, <see cref="Missile"/>, <see cref="SpellBlow"/>).</summary>
    public byte[][] Kinds { get; }

    /// <summary>Each fight's first blow at or after half its length (where a chained segment starts).</summary>
    public int[] SecondHalf { get; }

    /// <summary>The log of <paramref name="report"/>: every melee and missile attack (a hit or an evade: each costs her stamina) and every spell that took health.</summary>
    /// <param name="report">The sampled attacks.</param>
    public static BlowLog Of(BlowReport report)
    {
        var fights = Math.Max(1, report.Fights);
        var times = new double[fights][];
        var damage = new int[fights][];
        var kinds = new byte[fights][];
        var half = new int[fights];
        var byFight = report.Blows.Where(b => b.Kind is BlowKind.Melee or BlowKind.Missile || (b.Damage > 0 && b.Kind is BlowKind.SpellProjectile or BlowKind.SpellDirect)).GroupBy(b => b.Fight).ToDictionary(g => g.Key, g => g.OrderBy(b => b.Seconds).ToArray());
        for (var f = 0; f < fights; f++)
        {
            var blows = byFight.GetValueOrDefault(f, []);
            times[f] = [.. blows.Select(b => b.Seconds)];
            damage[f] = [.. blows.Select(b => b.Damage)];
            kinds[f] = [.. blows.Select(b => b.Kind switch { BlowKind.Melee => Melee, BlowKind.Missile => Missile, _ => SpellBlow })];
            var at = Array.BinarySearch(times[f], report.FightSeconds / 2);
            half[f] = at < 0 ? ~at : at;
            while (half[f] > 0 && times[f][half[f] - 1] >= report.FightSeconds / 2)
            {
                half[f]--;
            }
        }

        return new BlowLog(report.FightSeconds, times, damage, kinds, half);
    }
}

/// <summary>
/// One creature's attacks through a fight: a sampled fight drawn at random from its start; past that fight's end, the second half of another drawn fight, and so on (the creature's steady state: its opening, a caster's mana among
/// it, is not played again).
/// </summary>
internal sealed class BlowCursor
{
    private readonly BlowLog _log;
    private readonly Random _random;
    private int _fight;
    private int _index;
    private double _offset;
    private double _segmentEnd;

    /// <summary>A cursor at the fight's start.</summary>
    /// <param name="log">The creature's log.</param>
    /// <param name="random">The fight's random source.</param>
    public BlowCursor(BlowLog log, Random random)
    {
        (_log, _random) = (log, random);
        _fight = random.Next(log.Times.Length);
        _segmentEnd = log.Length;
    }

    /// <summary>The fight time of its next blow at or before <paramref name="until"/>, or +infinity.</summary>
    /// <param name="until">The latest time asked.</param>
    public double Next(double until)
    {
        while (true)
        {
            var times = _log.Times[_fight];
            if (_index < times.Length && times[_index] + _offset < _segmentEnd)
            {
                var at = times[_index] + _offset;
                return at <= until ? at : double.PositiveInfinity;
            }

            if (_segmentEnd > until || _log.Length <= 0)
            {
                return double.PositiveInfinity;
            }

            // The segment is spent: the second half of another sampled fight follows it.
            _fight = _random.Next(_log.Times.Length);
            _offset = _segmentEnd - (_log.Length / 2);
            _index = _log.SecondHalf[_fight];
            _segmentEnd += _log.Length / 2;
        }
    }

    /// <summary>The blow <see cref="Next"/> found, consumed.</summary>
    public (int Damage, byte Kind) Take()
    {
        var blow = (_log.Damage[_fight][_index], _log.Kinds[_fight][_index]);
        _index++;
        return blow;
    }
}

/// <summary>The fights.</summary>
internal static class InFight
{
    /// <summary>The longest fight played: past it a fight neither side has won is counted stalled (Lifestone's own bound, fifteen minutes).</summary>
    public const double LongestFight = 900;

    /// <summary>ACE's vital heartbeat for her and for a creature with no HeartbeatInterval (WorldObject_Tick.cs:47-48).</summary>
    private const double Heartbeat = Commands.DefaultHeartbeat;

    /// <summary>Refusals in a row (a rolled cost over the mana held: ACE refuses the cast, Player_Magic.cs:581-585) after which she is out of mana (Lifestone's own bound: at the try chance of 0.25 a row of 20 is 0.3%).</summary>
    private const int MaxRefusals = 20;

    /// <summary>What the fights do not play, said under every table of them.</summary>
    public const string Gaps =
        "not played: the finishing bolt over the emergency's heal (FightScenario.Emergency.cs FinishStep: one attacker, about to die; TODO(fight-sim-finishing-bolt)), the drain rule behind an emergency set aside after five casts "
        + "that did not land, health and mana potions, the Mana Potion rule (ManaPotionRule) and the leave, the buffs' upkeep, the components' level floor, the mana order's "
        + "own steps after a Revitalize Self and at the vitals policy's hand-over under the mana floor (ManaOrder.Decide: its refill at --fight-stamina-full and its dance; here the next step is the policy's again, and its "
        + "hand-over is the bolt), the fight picker's debuffs and its Drain Health Other as an attack "
        + "(FightPicker; the drain only when its whole give fits her missing health, docs/session.md section 126), walking and arrival "
        + "(every creature attacks from the first second, so the doomed skip's switch to a creature not yet attacking her is not played: FightScenario.OneTarget.cs), war shapes of several projectiles "
        + "(TODO(fight-sim-multi-projectile))";

    /// <summary>Plays <paramref name="fights"/> fights of <paramref name="pack"/> on her and sums them up. Her vitals and the creatures' are put back afterwards.</summary>
    /// <param name="her">Her side.</param>
    /// <param name="pack">The creatures on her at once (a kind may appear several times).</param>
    /// <param name="mode">How the fight is played.</param>
    /// <param name="fights">How many fights.</param>
    /// <param name="seed">The random seed.</param>
    /// <param name="trace">When given, every step of the first fight is written to it (<c>--trace</c>).</param>
    public static PackVerdict Run(HerFight her, IReadOnlyList<FoeFight> pack, FightMode mode, int fights, int seed, Action<string>? trace = null)
    {
        var player = her.Her;
        var saved = (player.Health.Current, player.Stamina.Current, player.Mana.Current);
        var monsters = pack.Select(p => p.Monster).Distinct().Select(m => (m, m.Health.Current, m.Stamina.Current, m.Mana.Current)).ToList();
        var random = new Random(AceRandom.Mixed(seed));
        AceRandom.Seed(~(long)seed); // apart from the fights' own draws above; ACE's own rolls in her casts (cast chance, Mana Conversion, resists, heartbeats), the same in every process
        var results = new FightResult[fights];
        for (var f = 0; f < fights; f++)
        {
            results[f] = Fight(her, her.StartOf(f), pack, mode, random, f == 0 ? trace : null);
        }

        player.UpdateVital(player.Health, saved.Item1);
        player.UpdateVital(player.Stamina, saved.Item2);
        player.UpdateVital(player.Mana, saved.Item3);
        foreach (var (m, health, stamina, mana) in monsters)
        {
            m.UpdateVital(m.Health, health);
            m.UpdateVital(m.Stamina, stamina);
            m.UpdateVital(m.Mana, mana);
        }

        return PackVerdict.Of(results);
    }

    /// <summary>
    /// One fight, from her vitals at the first try (<paramref name="start"/>: <see cref="HerFight.StartOf"/>) and every creature fresh and attacking. Its clock starts at the client's first try (docs/fight-sim.md, "The clock"): each cast waits as
    /// <see cref="FightFacing"/> says, the server starts it, its effect comes at the end of its gesture (a projectile's at its strike, its flight later), and the server frees her its recoil after; a won fight ends at the strike
    /// that kills the last creature.
    /// </summary>
    private static FightResult Fight(HerFight her, (uint Health, uint Stamina, uint Mana) start, IReadOnlyList<FoeFight> pack, FightMode mode, Random random, Action<string>? trace)
    {
        var player = her.Her;
        var view = new FightView
        {
            Health = start.Health,
            HealthMax = player.Health.MaxValue,
            Stamina = start.Stamina,
            StaminaMax = player.Stamina.MaxValue,
            Mana = start.Mana,
            ManaMax = player.Mana.MaxValue,
            ManaConversion = her.ManaConversion,
            HealthRegen = her.Regen.Health,
            StaminaRegen = her.Regen.Stamina,
            ManaRegen = her.Regen.Mana,
            HealSelf = her.HealSelf,
            HealthDrains = her.HealthDrains,
            Presses = her.Presses,
            StaminaDrain = her.StaminaDrain,
            Revitalizes = her.Revitalizes,
            Foes = [.. pack.Select(p => new Foe(p.Rules))],
        };
        var foes = view.Foes;
        var states = pack.Select(p => new FoeState(p, mode)).ToArray();
        var flights = new List<InFlight>();
        var facing = new FightFacing(her.Ends.HandsWait + her.Ends.SendWait, her.FirstTurn, her.SwitchTurn);
        var cursors = pack.Select(p => new BlowCursor(p.Log, random)).ToArray();
        var beats = pack.Select(_ => random.NextDouble() * Heartbeat).ToArray(); // each creature's heartbeat from a random phase, as Commands.Kills takes it
        var herBeat = random.NextDouble() * Heartbeat;
        var lowest = (double)view.Health;
        var lastKill = 0.0;
        var (spent, heals, bolts, presses, staminaDrains, emergencyHeals, refusals, drains, openers, shapes, revitalizes) = (0.0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        var startMana = (double)view.Mana;
        FightResult End(FightEnd end)
        {
            var at = end == FightEnd.Won ? lastKill : view.Clock;
            trace?.Invoke(Line($"    {at,6:0.00} s  health {view.Health}/{view.HealthMax} stamina {view.Stamina} mana {view.Mana}: the fight ends: {end}{(end == FightEnd.Won ? " (the last strike)" : string.Empty)}"));
            return new(end, at, end == FightEnd.Died ? 0 : lowest, view.Health, spent, startMana - view.Mana, heals, bolts, presses, staminaDrains, emergencyHeals, foes.Count(f => !f.Alive), drains, openers, shapes, revitalizes);
        }

        bool Until(double until)
        {
            if (Advance(view, her, pack, cursors, beats, ref herBeat, flights, until, ref lowest, ref lastKill, random))
            {
                return true;
            }

            view.Clock = Math.Max(view.Clock, until);
            return false;
        }

        while (true)
        {
            if (foes.All(f => !f.Alive))
            {
                return End(FightEnd.Won);
            }

            if (view.Clock >= LongestFight)
            {
                return End(FightEnd.Stalled);
            }

            var move = InFightRules.Decide(view, mode);
            // Let emergency and recovery moves run while a projectile travels. Only a further
            // attack on this foe can be redundant. Never inspect the pre-sampled damage.
            var pending = Pending(view, flights, move.Kind == FightMoveKind.OutOfMana ? view.Target : move.Foe);
            if ((move.Kind == FightMoveKind.Bolt && pending.Hold) || (move.Kind == FightMoveKind.OutOfMana && pending.Count > 0))
            {
                trace?.Invoke(Line($"    {view.Clock,6:0.00} s  waiting for the next shot on this target until {pending.Next:0.00} s"));
                if (Until(pending.Next))
                {
                    return End(FightEnd.Died);
                }

                continue;
            }

            if (move.Kind == FightMoveKind.OutOfMana || move.Spell is null)
            {
                return End(FightEnd.OutOfMana);
            }

            if (trace is not null && mode == FightMode.Heals)
            {
                trace("             " + InFightRules.PolicyLine(view));
            }

            // The bolt step asks the fight's decider (FightScenario.PickerDecide: the opener while the target's is not settled, a war shape, or the bolt in hand), as Commands.Kills asks it.
            var (rule, spell, opener, strike) = (move.Spell, move.Kind == FightMoveKind.Bolt ? states[Math.Max(0, move.Foe)].Strike.Spell : her.Ace(move.Spell), (OpenerCast?)null, (Strike?)null);
            var shaped = false;
            if (move.Kind == FightMoveKind.Bolt)
            {
                var state = states[move.Foe];
                var choice = state.Plan?.At(Math.Max(1, (int)Math.Ceiling(foes[move.Foe].Health - pending.Expected)), state.Settled, state.On) ?? default;
                if (!state.Settled && choice.Opener is { } cast)
                {
                    (opener, spell, rule) = (cast, cast.Spell, HerFight.Thrown(cast.Spell, cast.CastSeconds, cast.CastChance, cast.RecoilSeconds));
                }
                else if (choice.Shape is { } shape)
                {
                    (strike, spell, rule, shaped) = (shape, shape.Spell, HerFight.Thrown(shape.Spell, shape.CastSeconds + her.Overhead, shape.CastChance, shape.RecoilSeconds), true);
                }
                else
                {
                    (strike, spell) = (state.Strike, state.Strike.Spell);
                }
            }

            WorldObject target = move.Foe >= 0 ? pack[move.Foe].Monster : player;
            var fizzled = random.NextDouble() >= rule.CastChance;
            if (mode != FightMode.BoltsOnly)
            {
                // Player_Magic.cs CalculateManaUsage: a fizzle costs 5, a cast its cost rolled by ACE (Mana Conversion); over the mana held the server refuses it and no time passes.
                var cost = fizzled ? 5u : player.CalculateManaUsage(player, spell, target);
                if (cost > view.Mana)
                {
                    if (++refusals > MaxRefusals)
                    {
                        return End(FightEnd.OutOfMana);
                    }

                    continue;
                }

                refusals = 0;
                view.Mana -= cost;
                spent += cost;
            }

            switch (move.Kind)
            {
                case FightMoveKind.Bolt when opener is not null: openers++; break;
                case FightMoveKind.Bolt: bolts++; shapes += shaped ? 1 : 0; break;
                case FightMoveKind.Press: presses++; break;
                case FightMoveKind.DrainStamina: staminaDrains++; break;
                case FightMoveKind.Revitalize: revitalizes++; break;
                default:
                    heals++;
                    drains += move.Kind == FightMoveKind.DrainHealth ? 1 : 0;
                    emergencyHeals += move.Emergency ? 1 : 0;
                    break;
            }

            // The waits before the server starts it, its gesture, its effect, then FinishCast's wait; the creatures attack and everyone regenerates throughout.
            var wait = facing.Before(move.Foe, out var turned);
            var before = trace is null ? string.Empty : Line($"    {view.Clock,6:0.00} s  health {view.Health}/{view.HealthMax} stamina {view.Stamina} mana {view.Mana} (after its cost): {(opener is not null ? "opener " : shaped ? "war shape " : string.Empty)}{spell.Name}{(move.Foe >= 0 ? Line($" at {foes[move.Foe].Kind.Name} #{move.Foe} ({foes[move.Foe].Health:0} health)") : string.Empty)} ({move.Why}){(wait > 0 ? Line($", {wait:0.00} s of waits{(turned ? " and turn" : string.Empty)} first") : string.Empty)}");
            var release = view.Clock + wait + rule.Seconds - rule.Recoil;
            if (Until(release))
            {
                return End(FightEnd.Died);
            }

            var (landed, resisted, outcome) = (false, false, "fizzled");
            if (opener is not null)
            {
                var state = states[move.Foe];
                resisted = !fizzled && random.NextDouble() >= opener.LandChance;
                var (done, on) = OpenerPick.Step(state.Plan!.Rules, ref state.Fizzles, ref state.Resists, fizzled, resisted);
                if (on && foes[move.Foe].Alive)
                {
                    // Laid as ACE lays a cast's (Openers.Through: EnchantmentManager.Add): her bolts after it strike through its resistance mod.
                    (state.Strike, state.On, landed) = (opener.Through, opener.Spell.Id, true);
                }

                state.Settled |= done;
                outcome = fizzled ? "fizzled" : resisted ? "resisted" : "landed";
            }
            else if (strike is not null)
            {
                if (!fizzled)
                {
                    // ACE's sampled strike (0 where it resisted), at the projectile's strike: its flight from the distance given (KillEndsOn.Flight).
                    var hit = strike.Damage[random.Next(strike.Damage.Length)];
                    flights.Add(new InFlight(release + pack[move.Foe].Ends.Flight(strike.Spell), move.Foe, hit, strike.MeanLanded));
                    (landed, resisted, outcome) = (hit > 0, hit == 0, hit > 0 ? Line($"strikes for {hit}") : "resisted");
                }
            }
            else if (!fizzled)
            {
                (landed, resisted) = Effect(view, her, pack, move, spell, random);
                outcome = resisted ? "resisted" : landed ? "landed" : "no effect";
            }

            if (Until(release + rule.Recoil))
            {
                return End(FightEnd.Died);
            }

            trace?.Invoke(before + Line($" -> {outcome} at {release:0.00} s; free at {view.Clock:0.00} s health {view.Health} stamina {view.Stamina} mana {view.Mana}{(move.Foe >= 0 ? Line($", it {foes[move.Foe].Health:0}") : string.Empty)}"));
            if (move.Emergency)
            {
                view.Emergency.Ended(landed, resisted, rule.Seconds, view.Clock);
            }
        }
    }

    private static (int Count, double Expected, double Next, bool Hold) Pending(FightView view, List<InFlight> flights, int target)
    {
        var count = 0;
        var expected = 0.0;
        var next = double.PositiveInfinity;
        foreach (var shot in flights)
        {
            if (shot.Foe == target)
            {
                count++;
                expected += shot.Expected;
                next = Math.Min(next, shot.At);
            }
        }

        return (count, expected, next, count > 0 && (count >= Lifestone.Client.Session.Casting.ShotLedger.WastedBeforeDrop || expected >= view.Foes[target].Health));
    }

    /// <summary>A creature's side of one fight: what her bolt strikes it with now and its opener's state.</summary>
    private sealed class FoeState
    {
        public FoeState(FoeFight foe, FightMode mode)
        {
            Strike = foe.Strike;
            Plan = mode == FightMode.BoltsOnly ? null : foe.Plan; // bolts only is the race's model: no decider
            Settled = Plan is not { Opens: true };
        }

        /// <summary>The decider at it, or null.</summary>
        public FightPlan? Plan { get; }

        /// <summary>Her bolt on it now: the plain strike, or through the opener once it landed.</summary>
        public Strike Strike { get; set; }

        /// <summary>True once its opener is cast or will not be.</summary>
        public bool Settled { get; set; }

        /// <summary>The opener on it (0: none).</summary>
        public uint On { get; set; }

        /// <summary>The opener's fizzles so far.</summary>
        public int Fizzles;

        /// <summary>The opener's resists so far.</summary>
        public int Resists;
    }

    /// <summary>A projectile of hers in flight: when it strikes, at which creature, for how much (0: resisted).</summary>
    private readonly record struct InFlight(double At, int Foe, int Damage, double Expected);

    /// <summary>The effect of a cast that did not fizzle and is not a projectile, at its release: true when it landed, and whether it was resisted.</summary>
    private static (bool Landed, bool Resisted) Effect(FightView view, HerFight her, IReadOnlyList<FoeFight> pack, FightMove move, Spell spell, Random random)
    {
        var player = her.Her;
        var foes = view.Foes;
        switch (move.Kind)
        {
            case FightMoveKind.DrainHealth:
            case FightMoveKind.DrainStamina:
            {
                var foe = foes[move.Foe];
                if (!foe.Alive || random.NextDouble() >= foe.Kind.DrainLand)
                {
                    return (false, foe.Alive); // resisted (WorldObject_Magic.cs MagicDefenseCheck), or the creature fell before the effect
                }

                var monster = pack[move.Foe].Monster;
                monster.UpdateVital(monster.Health, (uint)Math.Max(1, Math.Round(foe.Health)));
                monster.UpdateVital(monster.Stamina, (uint)Math.Max(0, Math.Round(foe.Stamina)));
                Push(player, view);
                player.TryCastSpell(spell, monster, tryResist: false);
                foe.Health = monster.Health.Current;
                foe.Stamina = monster.Stamina.Current;
                Pull(player, view);
                return (true, false);
            }

            default:
                Push(player, view);
                player.TryCastSpell(spell, player, tryResist: false);
                Pull(player, view);
                return (true, false);
        }
    }

    /// <summary>The creatures' blows, her projectiles' strikes and the heartbeats up to <paramref name="until"/>, in time order. True when she died.</summary>
    private static bool Advance(FightView view, HerFight her, IReadOnlyList<FoeFight> pack, BlowCursor[] cursors, double[] beats, ref double herBeat, List<InFlight> flights, double until, ref double lowest, ref double lastKill, Random random)
    {
        var foes = view.Foes;
        while (true)
        {
            // The earliest event: a strike of hers, a living creature's blow, its heartbeat, or hers.
            var at = herBeat <= until ? herBeat : double.PositiveInfinity;
            var who = -1;
            var blow = false;
            var strike = -1;
            for (var i = 0; i < flights.Count; i++)
            {
                if (flights[i].At <= until && flights[i].At <= at)
                {
                    (at, strike) = (flights[i].At, i);
                }
            }

            for (var i = 0; i < foes.Count; i++)
            {
                if (!foes[i].Alive)
                {
                    continue;
                }

                var next = cursors[i].Next(until);
                if (next < at)
                {
                    (at, who, blow, strike) = (next, i, true, -1);
                }

                if (beats[i] <= until && beats[i] < at)
                {
                    (at, who, blow, strike) = (beats[i], i, false, -1);
                }
            }

            if (double.IsPositiveInfinity(at))
            {
                return false;
            }

            if (strike >= 0)
            {
                var flight = flights[strike];
                flights.RemoveAt(strike);
                var struck = foes[flight.Foe];
                if (struck.Alive)
                {
                    struck.Health -= flight.Damage;
                    if (!struck.Alive)
                    {
                        lastKill = Math.Max(lastKill, flight.At);
                    }
                }

                continue;
            }

            if (who < 0)
            {
                // Her heartbeat: ACE's VitalHeartBeat on her (Creature_Vitals.cs: her rates, her attributes, her stance, her enchantments).
                var player = her.Her;
                Push(player, view);
                player.VitalHeartBeat(player.Health);
                player.VitalHeartBeat(player.Stamina);
                player.VitalHeartBeat(player.Mana);
                Pull(player, view);
                herBeat += Heartbeat;
                continue;
            }

            if (!blow)
            {
                var foe = foes[who];
                foe.Health = Math.Min(foe.Kind.HealthMax, foe.Health + pack[who].HealthPerTick);
                foe.Stamina = Math.Min(foe.Kind.StaminaMax, foe.Stamina + pack[who].StaminaPerTick);
                beats[who] += Heartbeat;
                continue;
            }

            var (damage, kind) = cursors[who].Take();
            if (kind != BlowLog.SpellBlow)
            {
                // Player_Combat.cs: in a combat mode every attack thrown at her costs a point of stamina; an evade is spared it at Endurance's chance when her defence is trained.
                view.Attacks++;
                var spared = damage == 0 && random.NextDouble() < (kind == BlowLog.Missile ? her.SparedOnEvade.Missile : her.SparedOnEvade.Melee);
                if (!spared && view.Stamina > 0)
                {
                    view.Stamina--;
                }
            }
            else
            {
                view.Attacks++;
            }

            if (damage > 0)
            {
                view.Hits.Note(at, damage);
                view.Damage += damage;
                view.BiggestHit = Math.Max(view.BiggestHit, damage);
                view.Health = (uint)Math.Max(0, (int)view.Health - damage);
                lowest = Math.Min(lowest, view.Health);
                if (view.Health == 0)
                {
                    view.Clock = at;
                    return true;
                }
            }
        }
    }

    private static void Push(Player player, FightView view)
    {
        player.UpdateVital(player.Health, view.Health);
        player.UpdateVital(player.Stamina, view.Stamina);
        player.UpdateVital(player.Mana, view.Mana);
    }

    private static void Pull(Player player, FightView view)
    {
        view.Health = player.Health.Current;
        view.Stamina = player.Stamina.Current;
        view.Mana = player.Mana.Current;
    }

    /// <summary>The table of <paramref name="verdicts"/>, one row a pack.</summary>
    /// <param name="verdicts">Each pack's label, its fights with her heals, and the same fights with bolts only (null: not played).</param>
    public static string Table(IReadOnlyList<(string Label, PackVerdict Healed, PackVerdict? BoltsOnly)> verdicts)
    {
        var text = new StringBuilder();
        text.AppendLine(Line($"  {"at once",-12} {"dies",7} {"out of mana",12} {"stalled",8} {"lowest health: mean",20} {"10th pct",9} {"heals cast",11} {"mana spent",11} {"s to clear",11} {"bolts only: dies",17}"));
        foreach (var (label, v, bolts) in verdicts)
        {
            text.AppendLine(Line($"  {label,-12} {v.Dies,7:P1} {v.OutOfMana,12:P1} {v.Stalled,8:P1} {v.LowestMean,20:0.0} {v.LowestP10,9:0} {v.HealsMean,11:0.0} {v.ManaSpentMean,11:0.0} {(double.IsNaN(v.ClearSeconds) ? "-" : v.ClearSeconds.ToString("0.0", CultureInfo.InvariantCulture)),11} {(bolts is null ? "-" : bolts.Dies.ToString("P1", CultureInfo.InvariantCulture)),17}"));
        }

        return text.ToString();
    }

    /// <summary>What her casts were, a fight, by pack: the policy's work in numbers.</summary>
    /// <param name="verdicts">Each pack's label and its fights with her heals.</param>
    public static string Casts(IReadOnlyList<(string Label, PackVerdict Healed, PackVerdict? BoltsOnly)> verdicts) =>
        "  her casts a fight (with her heals): " + string.Join("; ", verdicts.Select(v => Line($"{v.Label}: {v.Healed.BoltsMean:0.00} bolts, {v.Healed.HealsMean:0.00} heals ({v.Healed.EmergencyShare:P0} of them the emergency's), {v.Healed.PressesMean:0.00} presses, {v.Healed.StaminaDrainsMean:0.00} stamina drains, {v.Healed.RevitalizesMean:0.00} Revitalize Self, {v.Healed.OpenersMean:0.00} openers; of the bolts {v.Healed.ShapesMean:0.00} war shapes, of the heals {v.Healed.HealthDrainsMean:0.00} health drains{(double.IsNaN(v.Healed.OutOfManaSeconds) ? string.Empty : Line($"; out of mana at {v.Healed.OutOfManaSeconds:0.0} s with {v.Healed.OutOfManaKills:0.0} of {v.Label.Split(' ')[0]} killed"))}")));

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
