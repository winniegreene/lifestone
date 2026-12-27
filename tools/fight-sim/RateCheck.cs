using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ACE.Common;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using ACE.Server.Managers;
using ACE.Server.WorldObjects;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

using ClientBestiary = Lifestone.Client.Session.Creatures.Bestiary;

namespace Lifestone.FightSim;

/// <summary>
/// The rating's accuracy check (docs/rating.md, "Accuracy"): the client's closed-form rating (<c>Lifestone.Client.Session.Rating</c>) beside ACE's own functions and the simulator's files, in one process, on one pinned
/// dungeon-fit run (its <c>sheet.json</c>, <c>kills.json</c>, <c>packs.json</c> and a level's <c>fit.tsv</c>). It changes no formula and writes one report, with the cases the rating calls safe and the simulator does not
/// beside it. The levels:
/// <list type="bullet">
/// <item>L0: the formula's pieces against ACE's functions on the real objects.</item>
/// <item>L1: a kind's kill against the run's <c>kills.json</c>, beside the simulator's own spread between two seeds.</item>
/// <item>L2: survival, against <see cref="SpotRanking.MostAtOnce"/> on the simulator's death chances and against <c>packs.json</c>.</item>
/// <item>L3: the grounds, <see cref="SpotRanking"/> fed by <see cref="RatedSpotHer"/> against the run's <c>fit.tsv</c>.</item>
/// <item>L4: the climbs' logs on the sheet nearest her level, the sibling verb <c>climb-check</c> (<see cref="RateCheckClimb"/>).</item>
/// <item>L5: a live run's log (<see cref="RateCheckLive"/>) against the rating and the simulator on that character's own sheet.</item>
/// </list>
/// </summary>
internal static partial class RateCheck
{
    /// <summary>The kinds sampled through ACE for the pieces that need a sample (the mean hit, the attack interval, the damage a second), spread evenly over the kinds fought.</summary>
    public const int DefaultAceKinds = 40;

    /// <summary>The kinds sampled a second time from another seed, for the simulator's own spread.</summary>
    public const int DefaultNoiseKinds = 12;

    /// <summary>The casts of one bolt sampled through ACE for its mean hit: the mean of 4,000 is known to about 1 % of a bolt whose hits spread by half their mean.</summary>
    private const int HitCasts = 4000;

    /// <summary>The worst kinds named at L1.</summary>
    private const int Worst = 20;

    private sealed record SimRow(uint Wcid, string Name, bool Attackable, int Tactic, string? Error, double? Seconds, double? Mana, double? Loss, double? Land, string? Spell, double[] Death, double[] Dies, double[] OutOfMana);

    /// <summary>One sampled kind as ACE played it from one seed.</summary>
    /// <summary><c>rate-check --weenie a,b</c>: what the rating reads of each kind on the run's sheet, and nothing else: each outcome of its arms with its attack and its rates, its damage on her, and her chance of dying with one to six on her.</summary>
    private static int Explain(HerSheet her, CreatureAttackTimes times, CreaturePaces paces, string asked)
    {
        foreach (var token in asked.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!uint.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var wcid) || ClientBestiary.Find(wcid) is not { } kind)
            {
                Console.WriteLine(Line($"weenie {token}: no kind of the bestiary"));
                continue;
            }

            Console.WriteLine(Line($"{kind.Identity.Name} ({wcid}): health {kind.Vitals.MaxHealth}, Magic Defense {kind.Defence.MagicDefence}, passes her life magic {kind.Defence.IgnoresMagicResist}, her armour's magic {kind.Defence.IgnoresMagicArmour}"));
            foreach (var (attack, timing) in times.ArmedOf(kind))
            {
                var hitter = attack.Attack?.Hitter;
                Console.WriteLine(Line($"  {attack.Chance:0.####}: {attack.Attack?.Kind ?? "nothing that attacks"}, hit {(hitter is null ? 0 : FightLines.MaxHit(hitter) * (1 - hitter.DVar)):0.#} to {(hitter is null ? 0 : FightLines.MaxHit(hitter)):0.#}, types 0x{attack.Attack?.DamageType ?? 0:X}; {timing.HitsPerSecond:0.###} attacks a second, lands {timing.StrikesLand(timing.Ranged ? her.Defence.Missile : her.EffectiveMeleeDefence is { } m ? Math.Round(m) : null):0.###}, skill {timing.AttackSkill}{(timing.Ranged ? ", ranged" : string.Empty)}{(timing.Derived ? string.Empty : ", NOT DERIVED")}"));
            }

            var incoming = Incoming.Of(her, kind, times, paces);
            Console.WriteLine(Line($"  on her: {incoming.PerSecond:0.###} a second ({incoming.Melee.PerSecond:0.###} strikes: {incoming.Melee.HitsPerSecond:0.###} land a second at a mean of {incoming.Melee.MeanHit:0.##}, largest {incoming.Melee.LargestHit:0.#}; {incoming.Spells.PerSecond:0.###} spells: {incoming.Spells.HitsPerSecond:0.###} a second at {incoming.Spells.MeanHit:0.##}, largest {incoming.Spells.LargestHit:0.#}); p95 hit {incoming.P95Hit:0.#}; type 0x{incoming.DamageType:X}"));
            if (incoming.Todo is { } todo)
            {
                Console.WriteLine("  " + todo);
            }

            var member = GroupMember.Of(her, kind, times, paces) with { Incoming = incoming };
            var deaths = new List<string>();
            for (var n = 1; n <= RatedSpotHer.MostOfOneKind; n++)
            {
                GroupMember[] pack = [member with { Count = n }];
                RatedSpotHer.ForFight(her, pack, times, paces);
                var group = GroupRating.Of(her, pack, FightStart.Full(her, RatedSpotHer.RetreatShare), 0.01);
                deaths.Add(Line($"{n}: {group.Verdict} tail {group.DeathTail:0.####} healed {group.DeathTailHealed:0.####}"));
            }

            Console.WriteLine("  her line: " + (Line($"{member.Rating.Best.SecondsPerKill:0.#} s a kill")) + "; with n on her: " + string.Join("; ", deaths));
        }

        return 0;
    }

    private sealed record AceSample(uint Wcid, string Spell, double Seconds, double Mana, double Loss, double Land, double Incoming, double StrikesPerSecond, double StrikesLand, double MeanStrike, double SpellPerSecond);

    private sealed record Context(Options Options, string RunDir, string SheetPath, HerSheet Her, RatedBody Body, HerTables Tables, CreatureAttackTimes Times, CreaturePaces Paces, DatSet Dats, IReadOnlyList<SimRow> Sim, SpotHer SimHer, StringBuilder Md, List<string> Findings);

    public static int Run(Options options)
    {
        var total = Stopwatch.StartNew();
        var runDir = options.RunDir ?? throw new ArgumentException("rate-check needs --run-dir DIR: a dungeon-fit run's folder (cache\\dungeon-fit\\runs\\<her>\\<key>) with its sheet.json, kills.json and packs.json");
        var sheetPath = Path.Combine(runDir, "sheet.json");
        var killsPath = Path.Combine(runDir, "kills.json");
        var packsPath = Path.Combine(runDir, "packs.json");
        foreach (var needed in new[] { sheetPath, killsPath })
        {
            if (!File.Exists(needed))
            {
                throw new ArgumentException($"rate-check: {needed} is not there");
            }
        }

        var utc = DateTime.UtcNow;
        var reportPath = options.Report ?? Path.Combine(MainCheckout(), "cache", "rating", string.Create(CultureInfo.InvariantCulture, $"check-{utc:yyyyMMddTHHmmssZ}.md"));
        Directory.CreateDirectory(Path.GetDirectoryName(reportPath)!);

        // ---- her, twice from the one file: ACE's restore of the sheet's save, and the client's reader of the same text
        Saves.SheetFile = sheetPath;
        AceOffline.ForgetSavedRows();
        var sheetOptions = options with { HerSheet = sheetPath, Her = null };
        var aceHer = World.RestoreHer(sheetOptions);
        var dats = DatSet.Open(ConfigManager.Config.Server.DatFilesDirectory);
        var (her, body, tables) = ReadSheet(sheetPath, dats);
        var times = CreatureAttackTimes.For(dats);
        var paces = CreaturePaces.For(dats);

        if (options.Pack is { } packed)
        {
            // rate-check --pack "A x N,B x M": what the rating reads of one mixed pack on the run's sheet
            var pack = packed.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => p.Split('x', StringSplitOptions.TrimEntries))
                .Select(p => GroupMember.Of(her, ClientBestiary.Find(uint.Parse(p[0], CultureInfo.InvariantCulture))!, times, paces, p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : 1))
                .ToArray();
            RatedSpotHer.ForFight(her, pack, times, paces);
            foreach (var m in pack)
            {
                Console.WriteLine(Line($"{m.Count} x {m.Kind.Identity.Name} ({m.Kind.Wcid}): {m.Rating.Best.SecondsPerKill:0.##} s a kill (spread {Math.Sqrt(m.Rating.Best.SecondsVariance):0.##} s), {m.Rating.Best.ManaPerKill:0.#} mana; on her {m.Incoming.PerSecond:0.###} a second (strikes {m.Incoming.Melee.PerSecond:0.###}, spells {m.Incoming.Spells.PerSecond:0.###}), spread over spawns {Math.Sqrt(m.Incoming.SpawnVariance):0.###}; heals itself {m.Magic.HealPerSecond:0.###} a second, wards {m.Magic.Wards}"));
            }

            var fight = GroupRating.Of(her, pack, FightStart.Full(her, RatedSpotHer.RetreatShare), 0.01);
            Console.WriteLine(Line($"{fight.Verdict}: {fight.ReasonFor(her)}; {fight.Seconds:0.#} s, loss {fight.HealthLost:0.#} (spread {Math.Sqrt(fight.HealthLostVariance):0.#}) of her {her.HealthMax}, tail {fight.DeathTail:0.####}, healed {fight.DeathTailHealed:0.####}, heal casts {fight.HealCasts:0.##} at {her.Heal.Mana:0.#} mana, mana for kills {fight.ManaForKills:0.#}, left {fight.ManaLeft:0.#} of {her.ManaMax}"));
            return 0;
        }

        if (options.Weenie is { } asked)
        {
            return Explain(her, times, paces, asked);
        }

        var killsText = File.ReadAllText(killsPath);
        var sim = ReadKills(killsText);
        var simHer = SpotHer.FromJson(killsText);
        if (File.Exists(packsPath))
        {
            simHer = simHer with { PackDeaths = SpotHer.PacksFromJson(File.ReadAllText(packsPath)) };
        }

        var md = new StringBuilder();
        var findings = new List<string>();
        var c = new Context(options, runDir, sheetPath, her, body, tables, times, paces, dats, sim, simHer, md, findings);
        var run = File.Exists(Path.Combine(runDir, "run.json")) ? JsonDocument.Parse(File.ReadAllText(Path.Combine(runDir, "run.json"))).RootElement : default;
        string RunField(string name) => run.ValueKind == JsonValueKind.Object && run.TryGetProperty(name, out var v) ? v.ToString() : "not recorded";
        md.AppendLine(Line($"# The rating against the simulator and live play ({utc:yyyy-MM-dd HH:mm} UTC)"));
        md.AppendLine();
        md.AppendLine(Line($"Written by `tools\\fight-sim.ps1 rate-check` (docs/rating.md, \"Accuracy\"). One process: ACE's own functions (95ef426d) and the client's rating on the same sheet file."));
        md.AppendLine();
        md.AppendLine(Line($"- **The run:** `{Shown(runDir)}`, character {RunField("character")} at level {RunField("sheet_level")}, model {RunField("model")}, fight code `{RunField("fight_code")}`, her numbers of {RunField("kills_utc")}."));
        md.AppendLine(Line($"- **Her, as the rating reads the sheet:** War Magic {her.WarMagic}, Life Magic {her.LifeMagic}, Mana Conversion {her.ManaConversion}; {her.Defence.Words()}; health {her.HealthMax}, stamina {her.StaminaMax}, mana {her.ManaMax}; {her.Bolts.Length} bolts, {her.Vulnerabilities.Length} vulnerabilities; her heal {her.Heal.Name}."));
        md.AppendLine(Line($"- **The simulator's file:** {sim.Count} kinds: {sim.Count(r => r.Seconds is not null)} fought, {sim.Count(r => !r.Attackable)} ACE does not let be attacked, {sim.Count(r => r.Error is not null)} it could not fight; the bar is a death chance of {simHer.DeathBar:0.###}."));
        md.AppendLine(Line($"- **The samples:** {options.AceKinds ?? DefaultAceKinds} kinds through ACE at seed {options.Seed} ({options.Fights} fights of {options.FightSeconds:0} s each, {options.Casts} casts a bolt), {options.NoiseKinds ?? DefaultNoiseKinds} of them again at seed {options.Seed + 1}."));
        foreach (var todo in her.Todos)
        {
            md.AppendLine(Line($"- {todo}"));
        }

        using (var header = JsonDocument.Parse(killsText))
        {
            double? Of(string field) => header.RootElement.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            var apart = new List<string>();
            foreach (var (what, file, sheetValue) in new[] { ("Run", Of("run_skill"), (double?)body.RunSkill), ("Jump", Of("jump_skill"), body.JumpSkill), ("maximum health", Of("max_health"), her.HealthMax) })
            {
                if (file is { } f && sheetValue is { } s && f != s)
                {
                    apart.Add(Line($"{what} {f:0} in kills.json against {s:0} in sheet.json"));
                }
            }

            if (apart.Count > 0)
            {
                var drift = "The run's kills.json was fought on a her that is not quite its sheet.json's (" + string.Join(", ", apart) + "): dungeon-fit reads the shard once for the sheet and again in each kills worker, and a character playing live is saved in between. L1's rows against kills.json, L2 and L3 hold up to that drift; L0, and L1's rows against this process's simulator, are on the sheet exactly.";
                md.AppendLine("- **Drift:** " + drift);
                findings.Add(drift);
            }
        }

        md.AppendLine();

        Console.Error.WriteLine("rate-check: L0, the formula's pieces against ACE...");
        var samples = Pieces(c, aceHer, sheetOptions);
        Console.Error.WriteLine("rate-check: L1, the kinds against kills.json...");
        Kinds(c, samples);
        Console.Error.WriteLine("rate-check: L2, survival...");
        var (rated, speed) = Survival(c, reportPath);
        if (!options.NoGrounds)
        {
            Console.Error.WriteLine("rate-check: L3, the grounds...");
            Grounds(c, rated, speed, reportPath);
        }

        Speed(c, speed);
        if (options.LiveRun is not null)
        {
            Console.Error.WriteLine("rate-check: L5, the live run...");
            RateCheckLive.Run(c.Options, c.Dats, c.Times, c.Paces, md, findings);
        }

        md.AppendLine("## Findings");
        md.AppendLine();
        foreach (var finding in findings)
        {
            md.AppendLine("- " + finding);
        }

        md.AppendLine();
        md.AppendLine(Line($"The whole check took {total.Elapsed.TotalSeconds:0} s."));
        File.WriteAllText(reportPath, md.ToString());
        Console.WriteLine(Line($"rate-check: report {reportPath} ({total.Elapsed.TotalSeconds:0} s)"));
        return 0;
    }

    /// <summary>The client's read of a sheet file: her sheet with the dats' tables, timed for the account the file records.</summary>
    /// <summary>The offsets from ResistSlash 64 of the PropertyFloat each of <see cref="RatingElements.Names"/> multiplies (ResistFire 67, ResistCold 68, ResistAcid 69, ResistElectric 70, ResistPierce 65, ResistBludgeon 66, ResistSlash 64).</summary>
    private static readonly int[] ResistOrder = [.. RatingElements.Names.Select(n => n.ToLowerInvariant() switch { "slash" => 0, "pierce" => 1, "bludgeon" => 2, "fire" => 3, "cold" => 4, "acid" => 5, _ => 6 })];

    /// <summary>The outcome of the bestiary's <c>worn</c> row that <paramref name="monster"/> is: its arms, and every spell of the outcome on it; null for a kind with no row, or when no outcome is this build.</summary>
    private static ArmsOutcome? SpawnOf(CreatureCapabilities kind, Creature monster)
    {
        var worn = CreatureArms.WornOf(kind.Wcid);
        if (worn.Count == 0)
        {
            return null;
        }

        var on = (monster.Biota.PropertiesEnchantmentRegistry ?? []).Select(e => e.SpellId).ToHashSet();
        var offHand = monster.EquippedObjects.Values.FirstOrDefault(e => e.CurrentWieldedLocation == EquipMask.Shield && !e.IsShield);
        var arms = (monster.GetEquippedMeleeWeapon(true)?.WeenieClassId ?? 0, monster.GetEquippedMissileWeapon()?.WeenieClassId ?? 0, monster.GetEquippedAmmo()?.WeenieClassId ?? 0, offHand?.WeenieClassId ?? 0, monster.GetEquippedShield()?.WeenieClassId ?? 0);
        var known = on.Where(s => CreatureArms.WornSpellOf(s) is not null).ToHashSet();
        var wards = monster.EquippedObjects.Values.Count(i => i.ImbuedEffect.HasFlag(ImbuedEffectType.MagicDefense));
        return worn.Where(o => (o.Melee, o.Missile, o.Ammunition, o.OffHand, o.Shield) == arms && o.MagicWards == wards && o.Spells.All(on.Contains) && known.Count >= o.Spells.Count)
            .OrderByDescending(o => o.Spells.Count).Cast<ArmsOutcome?>().FirstOrDefault();
    }

    public static (HerSheet Her, RatedBody Body, HerTables Tables) ReadSheet(string path, DatSet dats)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        var account = doc.RootElement.TryGetProperty("save", out var save) && save.ValueKind == JsonValueKind.Object ? save.GetProperty("account_name").GetString() ?? string.Empty : string.Empty;
        var tables = HerTables.FromDats(dats, account);
        return (HerSheetFile.FromJson(json, tables), RatedBody.FromSheetJson(json), tables);
    }

    private static List<SimRow> ReadKills(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var rows = new List<SimRow>();
        foreach (var e in doc.RootElement.GetProperty("creatures").EnumerateArray())
        {
            double? Maybe(string field) => e.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
            double[] Array(string field) => e.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Array ? [.. v.EnumerateArray().Select(d => d.GetDouble())] : [];
            var attackable = !(e.TryGetProperty("attackable", out var a) && a.ValueKind == JsonValueKind.False);
            rows.Add(new SimRow(
                e.GetProperty("wcid").GetUInt32(),
                e.TryGetProperty("name", out var n) ? n.GetString() ?? "(no name)" : "(no name)",
                attackable,
                (int)(Maybe("targeting_tactic") ?? 0),
                e.TryGetProperty("error", out var error) ? error.GetString() : null,
                Maybe("seconds_per_kill"),
                Maybe("mana_per_kill"),
                Maybe("loss_per_kill"),
                Maybe("land"),
                e.TryGetProperty("spell", out var spell) ? spell.GetString() : null,
                Array("death"),
                Array("dies_healed"),
                Array("out_of_mana_healed")));
        }

        return rows;
    }

    // ---- L0 ---------------------------------------------------------------------------------------------------------------------------------------------------

    /// <summary>One piece's pairs: the rating's number and ACE's, by what they are about.</summary>
    private sealed class Piece(string name, string ace, bool sampled = false)
    {
        public string Name { get; } = name;

        public string Ace { get; } = ace;

        public bool Sampled { get; } = sampled;

        public List<(string About, double Rating, double Ace)> Pairs { get; } = [];

        public void Add(string about, double rating, double aceValue)
        {
            if (double.IsFinite(rating) && double.IsFinite(aceValue))
            {
                Pairs.Add((about, rating, aceValue));
            }
        }
    }

    /// <summary>L0, and the sampled kinds' ACE numbers at both seeds for L1.</summary>
    private static Dictionary<int, Dictionary<uint, AceSample>> Pieces(Context c, Player aceHer, Options sheetOptions)
    {
        var (her, md) = (c.Her, c.Md);
        var castChance = new Piece("her cast chance", "Strikes.CastChance: SkillCheck.GetMagicSkillChance (Player_Magic.cs GetCastingPreCheckStatus)");
        var castSeconds = new Piece("her cast seconds", "Strikes.CastSeconds: SpellFormula.GetCastTime and MotionTable.GetAnimationLength (Player_Magic.cs)");
        var mana = new Piece("her mean mana a cast", "Player.CalculateManaUsage, the mean of 2,000 rolls", sampled: true);
        var land = new Piece("her land chance", "WorldObject.MagicDefenseCheck on Creature.GetEffectiveMagicDefense (WorldObject_Magic.cs:104-168)");
        var health = new Piece("the kind's health", "Creature.Health.MaxValue");
        var defence = new Piece("the kind's Magic Defense", "Creature.GetEffectiveMagicDefense");
        var resist = new Piece("the kind's resistance by element", "Creature.GetResistanceMod(ResistanceType) (Creature_Properties.cs:185-205), no weapon");
        var xp = new Piece("the experience a kill", "Creature.XpOverride times GetXPAndLuminanceModifier and the server's xp_modifier");
        var strikesLand = new Piece("the kind's hit chance", "1 - DamageEvent.GetEvadeChance (DamageEvent.cs:386-397)");
        var armour = new Piece("her armour factor by damage type and body part", "Creature.GetArmorMod over Creature.GetArmorLayers (Monster_Melee.cs:409-460)");
        var resistance = new Piece("her resistance by damage type", "Creature.GetResistanceMod on her (Creature_Properties.cs:100-152)");
        var meanHit = new Piece("her mean hit by element", $"SpellProjectile.CalculateDamage and DamageTarget's ratings, the mean of the hits that land of {HitCasts} casts", sampled: true);
        var interval = new Piece("the kind's strikes a second", "the monster loop played by Blows.Sample (Monster_Tick.cs, Monster_Combat.cs)", sampled: true);
        var meanStrike = new Piece("the kind's mean strike that lands", "DamageEvent.CalculateDamage, the mean over Blows.Sample", sampled: true);
        var perSecond = new Piece("the kind's damage a second on her", "Blows.Sample: every attack ACE resolved over the fights", sampled: true);

        // her casts: every bolt, every vulnerability and her heal
        Spell? aWarBolt = null;
        foreach (var bolt in her.Bolts)
        {
            var spell = new Spell(bolt.SpellId);
            aWarBolt ??= spell;
            castChance.Add(bolt.Name, bolt.CastChance, Strikes.CastChance(aceHer, spell));
            castSeconds.Add(bolt.Name, bolt.CastSeconds, Strikes.CastSeconds(aceHer, spell));
        }

        foreach (var v in her.Vulnerabilities)
        {
            var spell = new Spell(v.SpellId);
            castChance.Add(v.Name, v.CastChance, Strikes.CastChance(aceHer, spell));
            castSeconds.Add(v.Name, v.CastSeconds, Strikes.CastSeconds(aceHer, spell));
        }

        if (her.Heal.Heal > 0 && World.SpellsNamed(her.Heal.Name) is [var healSpell, ..])
        {
            castChance.Add(her.Heal.Name, her.Heal.CastChance, Strikes.CastChance(aceHer, healSpell));
            castSeconds.Add(her.Heal.Name, her.Heal.CastSeconds, Strikes.CastSeconds(aceHer, healSpell));
        }

        if (aWarBolt is null)
        {
            throw new ArgumentException("rate-check: the sheet holds no bolt she can cast");
        }

        // every kind the simulator fought: what needs no sample
        var xpModifier = aceHer.GetXPAndLuminanceModifier(XpType.Kill) * PropertyManager.GetDouble("xp_modifier").Item;
        var fought = c.Sim.Where(r => r.Seconds is not null).ToList();
        var unknown = new List<SimRow>();
        var (underived, noAttackSkill, wornKinds) = (0, 0, 0);
        var unmatchedBuilds = new List<string>();
        var herDefence = new DefenceRead(her.EffectiveMeleeDefence is { } effective ? Math.Round(effective) : null, her.Defence.Missile, her.Defence.Magic); // rounded as Incoming rounds it (Creature_Combat.cs:495)
        var armourDone = false;
        foreach (var row in fought)
        {
            if (ClientBestiary.Find(row.Wcid) is not { } kind)
            {
                unknown.Add(row);
                continue;
            }

            Creature monster;
            try
            {
                monster = World.BuildCreature(row.Wcid);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                continue;
            }

            var about = Line($"{row.Name} ({row.Wcid})");

            // a kind whose items cast spells on it: this build is one spawn, and the rating's numbers of that spawn are set beside it (the kind's own are the mean over its spawns)
            var spawn = SpawnOf(kind, monster);
            wornKinds += CreatureArms.WornOf(row.Wcid).Count > 0 ? 1 : 0;
            if (CreatureArms.WornOf(row.Wcid).Count > 0 && spawn is null)
            {
                unmatchedBuilds.Add(about);
            }

            var onSpawn = spawn is { } built ? Lifestone.Client.Session.Grounds.CreatureTable.OnSpawn(row.Wcid, built) : null;
            if (kind.Vitals.MaxHealth is { } h)
            {
                health.Add(about, onSpawn?.Health ?? h, monster.Health.MaxValue);
            }

            if (kind.Defence.MagicDefence is { } md0)
            {
                defence.Add(about, onSpawn?.MagicDefence ?? md0, monster.GetEffectiveMagicDefense());
                land.Add(about, ResistRoll.LandChance(her.WarMagic, (uint)Math.Max(0, onSpawn?.MagicDefence ?? md0)), Strikes.LandChance(aceHer, monster, aWarBolt));
            }

            for (var e = 0; e < RatingElements.Count; e++)
            {
                var rated = spawn is { } s ? Lifestone.Client.Session.Grounds.CreatureResists.Stated(row.Wcid, RatingElements.Names[e]) * CreatureArms.WornResist(s.Spells, SpellFact.ResistSlash + (uint)ResistOrder[e]) : RatingElements.ResistOf(row.Wcid, e);
                resist.Add(Line($"{about} {RatingElements.Names[e]}"), rated, monster.GetResistanceMod(Enum.Parse<ResistanceType>(RatingElements.Names[e], ignoreCase: true), null, null, 1.0f));
            }

            xp.Add(about, (kind.Reward.Xp ?? 0) * her.XpModifier, (monster.XpOverride ?? 0) * xpModifier);
            // the timing of what this build holds: ACE rolled its arms as it built it, and the rating holds a timing for each outcome
            var timing = c.Times.Of(row.Wcid, kind.Identity.Name);
            var holds = monster.GetEquippedMissileWeapon()?.WeenieClassId ?? monster.GetEquippedMeleeWeapon(true)?.WeenieClassId ?? 0;
            foreach (var (attack, armed) in c.Times.ArmedOf(kind))
            {
                if (attack.Facts.AttackWeapon == holds && (spawn is not { } held || attack.Facts.WornSpells.SequenceEqual(held.Spells) || attack.Facts.WornSpells.Count == 0))
                {
                    timing = armed;
                    break;
                }
            }

            underived += timing.Derived ? 0 : 1;
            // what ACE's monster loop attacks with: a missile when it wields a launcher or a thrown weapon (Monster_Combat.GetNextAttackType, Monster_Missile.IsRanged). Creature.GetCombatType reads CurrentAttack, which no
            // attack has set on a creature just built, and answered Melee for the 22 kinds that throw: their strikes were checked against her Melee Defense
            var combat = monster.IsRanged ? CombatType.Missile : CombatType.Melee;

            // in its combat stance, as it attacks: ACE gives a creature its weapon's attack modifier there alone (GetWeaponOffenseModifier, WorldObject_Weapon.cs:184-190)
            monster.SetCombatMode(monster.IsRanged ? CombatMode.Missile : CombatMode.Melee);
            if (timing.AttackSkill is null)
            {
                noAttackSkill++;
            }
            else if (combat != CombatType.Magic)
            {
                strikesLand.Add(about, timing.StrikesLand(timing.Ranged ? herDefence.Missile : herDefence.Melee), 1.0 - new DamageEvent { CombatType = combat }.GetEvadeChance(monster, aceHer));
            }

            if (!armourDone)
            {
                // her armour and resistance do not depend on the attacker: once, by the first creature
                armourDone = true;
                for (var e = 0; e < RatingElements.Count; e++)
                {
                    var type = (DamageType)RatingElements.BitOf(e);
                    resistance.Add(RatingElements.Names[e], her.Resistance[e], aceHer.GetResistanceMod(type, monster, null, 1.0f));
                    for (var j = 0; j < ArmorReport.HitShares.Count; j++)
                    {
                        var part = Enum.Parse<ACE.Server.Entity.BodyPart>(ArmorReport.HitShares[j].Part.Replace(" ", string.Empty, StringComparison.Ordinal), ignoreCase: true);
                        armour.Add(Line($"{RatingElements.Names[e]} on her {ArmorReport.HitShares[j].Part}"), her.ArmourOn(e, j), monster.GetArmorMod(aceHer, type, monster.GetArmorLayers(aceHer, part), null));
                    }
                }
            }

            monster.Destroy(false);
        }

        // the sampled kinds, at this seed and the next
        var rateable = fought.Where(r => ClientBestiary.Find(r.Wcid) is not null).ToList();
        var wanted = Math.Clamp(c.Options.AceKinds ?? DefaultAceKinds, 0, rateable.Count);
        var sampled = Enumerable.Range(0, wanted).Select(i => rateable[(int)((long)i * rateable.Count / Math.Max(1, wanted))]).ToList();
        foreach (var named in c.Options.Kinds ?? [])
        {
            if (rateable.FirstOrDefault(r => r.Wcid == named) is { } row && !sampled.Contains(row))
            {
                sampled.Add(row);
            }
        }

        var again = sampled.Take(Math.Clamp(c.Options.NoiseKinds ?? DefaultNoiseKinds, 0, sampled.Count)).ToList();
        var bySeed = new Dictionary<int, Dictionary<uint, AceSample>>();
        var unsampled = new List<string>();
        Span<BoltRating> lines = new BoltRating[KindRating.MostLines];
        var seed0 = c.Options.Seed;
        foreach (var (seed, list) in new[] { (seed0, sampled), (seed0 + 1, again) })
        {
            AceRandom.Start(seed);
            var at = bySeed[seed] = [];
            foreach (var row in list)
            {
                var kind = ClientBestiary.Find(row.Wcid)!;
                var fresh = World.RestoreHer(sheetOptions with { Seed = seed });
                var bolts = Strikes.BoltsOf(fresh, null);
                var monster = World.BuildCreature(row.Wcid);
                (Strike Strike, KillStats Kill)? choice;
                BlowReport blows;
                try
                {
                    choice = Ranking.Choose(fresh, monster, bolts, c.Options);
                    blows = Blows.Sample(monster, fresh, c.Options.Fights, c.Options.FightSeconds, applyDebuffs: true);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    unsampled.Add(Line($"{row.Name} ({row.Wcid}) at seed {seed} ({e.GetType().Name})"));
                    monster.Destroy(false);
                    continue;
                }

                var physical = blows.Blows.Where(b => b.Kind is BlowKind.Melee or BlowKind.Missile).ToList();
                var landed = physical.Where(b => b.Landed).ToList();
                var lossOne = choice is { } chosen ? Commands.DeathChance(chosen.Strike, (int)monster.Health.MaxValue, Commands.RegenPerTick(monster), c.Options.CastOverhead, blows, (int)fresh.Health.MaxValue, 1, 1000).MeanLoss : double.NaN;
                var sample = new AceSample(
                    row.Wcid,
                    choice?.Strike.Spell.Name ?? "none",
                    choice?.Kill.MeanSeconds ?? double.NaN,
                    choice?.Kill.MeanMana ?? double.NaN,
                    lossOne,
                    choice?.Strike.LandChance ?? double.NaN,
                    blows.DamagePerSecond,
                    physical.Count / blows.Seconds,
                    physical.Count == 0 ? double.NaN : landed.Count / (double)physical.Count,
                    landed.Count == 0 ? double.NaN : landed.Average(b => (double)b.Damage),
                    blows.Blows.Where(b => b.Kind is not (BlowKind.Melee or BlowKind.Missile)).Sum(b => (double)b.Damage) / blows.Seconds);
                at[row.Wcid] = sample;
                if (seed == seed0)
                {
                    var about = Line($"{row.Name} ({row.Wcid})");
                    // the sample's fights keep a debuff on her from the cast that lands it to the fight's end: the rating is asked over the same seconds
                    var incoming = Incoming.Of(her, kind, c.Times, c.Paces, new FightExposure(c.Options.FightSeconds, 1));
                    interval.Add(about, incoming.AttacksPerSecond, sample.StrikesPerSecond);
                    meanStrike.Add(about, incoming.Melee.MeanHit, sample.MeanStrike);
                    perSecond.Add(about, incoming.PerSecond, sample.Incoming);

                    // her mean hit by element: her highest bolt of each, with no vulnerability
                    if (kind.Vitals.MaxHealth is { } hp && kind.Defence.MagicDefence is { } md1)
                    {
                        for (var e = 0; e < RatingElements.Count; e++)
                        {
                            var top = her.Bolts.Where(b => b.Element == e).OrderByDescending(b => b.Level).Cast<BoltLine?>().FirstOrDefault();
                            if (top is not { } bolt)
                            {
                                continue;
                            }

                            var spell = new Spell(bolt.SpellId);
                            int[] damage;
                            try
                            {
                                (damage, _) = Strikes.SampleProjectile(fresh, monster, spell, HitCasts);
                            }
                            catch (Exception failed) when (failed is not OutOfMemoryException)
                            {
                                // a spawn that rolled a shield: ACE's shield angle needs a place in the world (SpellProjectile.GetShieldMod), which an offline object has not
                                unsampled.Add(Line($"{bolt.Name} on {about} ({failed.GetType().Name})"));
                                continue;
                            }

                            var hits = damage.Where(d => d > 0).ToList();
                            if (hits.Count > 0)
                            {
                                meanHit.Add(Line($"{bolt.Name} on {about}"), KindRating.Line(her, kind, hp, md1, in bolt, null).MeanHit, hits.Average());
                            }

                            if (e == 0 && row == sampled[0])
                            {
                                double sum = 0;
                                for (var i = 0; i < 2000; i++)
                                {
                                    sum += fresh.CalculateManaUsage(fresh, spell, monster);
                                }

                                mana.Add(bolt.Name, bolt.Mana, sum / 2000);
                            }
                        }
                    }
                }

                monster.Destroy(false);
            }
        }

        AceRandom.Start(seed0);
        _ = lines;

        md.AppendLine("## L0. The formula's pieces against ACE's own functions");
        md.AppendLine();
        md.AppendLine(Line($"Every kind the simulator fought that the bestiary holds ({fought.Count - unknown.Count} of {fought.Count}) for the exact pieces; {sampled.Count} kinds for the sampled ones. A difference is the rating's number less ACE's."));
        md.AppendLine();
        md.AppendLine("| Piece | Pairs | Median difference | p90 | Largest difference | Where it is largest | ACE's function |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var piece in new[] { castChance, castSeconds, mana, land, meanHit, health, defence, resist, xp, armour, resistance, strikesLand, interval, meanStrike, perSecond })
        {
            if (piece.Pairs.Count == 0)
            {
                md.AppendLine(Line($"| {piece.Name} | 0 | | | | | {piece.Ace} |"));
                continue;
            }

            // a pair whose ACE number is 0 has no ratio: counted, and left out of the row
            var every = piece.Pairs.Select(p => (p.About, p.Rating, p.Ace, Error: Relative(p.Rating, p.Ace))).ToList();
            var relative = every.Where(p => double.IsFinite(p.Error)).ToList();
            if (relative.Count == 0)
            {
                md.AppendLine(Line($"| {piece.Name} | {every.Count}, none with a ratio | | | | | {piece.Ace} |"));
                continue;
            }

            var worst = relative.OrderByDescending(p => Math.Abs(p.Error)).First();
            var sizes = relative.Select(p => Math.Abs(p.Error)).ToList();
            md.AppendLine(Line($"| {piece.Name}{(piece.Sampled ? " (sampled)" : string.Empty)} | {relative.Count}{(every.Count > relative.Count ? Line($" ({every.Count - relative.Count} more where ACE's is 0)") : string.Empty)} | {Pct(Median(sizes))} | {Pct(Quantile(sizes, 0.9))} | {Signed(worst.Error)} | {worst.About}: {Num(worst.Rating)} against {Num(worst.Ace)} | {piece.Ace} |"));
            if (piece.Sampled && piece.Pairs.Count > 3)
            {
                c.Findings.Add(Line($"L0 {piece.Name} (sampled, {relative.Count} pairs): median {Pct(Median(sizes))}, p90 {Pct(Quantile(sizes, 0.9))} from ACE; the largest is {worst.About}, {Num(worst.Rating)} against {Num(worst.Ace)}."));
            }

            if (!piece.Sampled && Math.Abs(worst.Error) > 0.005)
            {
                var off = relative.Count(p => Math.Abs(p.Error) > 0.005);
                var others = string.Join("; ", relative.Where(p => Math.Abs(p.Error) > 0.005).OrderByDescending(p => Math.Abs(p.Error)).Skip(1).Take(7).Select(p => Line($"{p.About} {Num(p.Rating)} against {Num(p.Ace)}")));
                c.Findings.Add(Line($"L0 {piece.Name}: {off} of {relative.Count} differ from ACE by more than 0.5 %; the largest is {worst.About}, {Num(worst.Rating)} against ACE's {Num(worst.Ace)} ({Signed(worst.Error)})") + (others.Length > 0 ? "; then " + others : string.Empty) + ".");
            }
        }

        md.AppendLine();
        if (unknown.Count > 0)
        {
            c.Findings.Add(Line($"L0: the bestiary holds no kind for {unknown.Count} of the {fought.Count} kinds the simulator fought (the first: {string.Join(", ", unknown.Take(8).Select(r => Line($"{r.Name} ({r.Wcid})")))}); a pack with one is never rated safe."));
        }

        if (unsampled.Count > 0)
        {
            c.Findings.Add(Line($"L0: ACE could not sample {unsampled.Count} of the asked samples offline (") + string.Join("; ", unsampled.Take(6)) + ").");
        }

        c.Findings.Add(Line($"L0: {wornKinds} of the kinds fought have spells cast on them by their items as ACE builds them (creature-arms.json, worn); each is checked as the spawn ACE built here, with the spells of the weapons it wields cast as the server casts them. {unmatchedBuilds.Count} builds are no outcome of the table{(unmatchedBuilds.Count > 0 ? ": " + string.Join(", ", unmatchedBuilds.Take(12)) : string.Empty)}."));
        if (noAttackSkill > 0)
        {
            c.Findings.Add(Line($"L0: for {noAttackSkill} of the kinds fought the rating reads no attack skill, so every strike of theirs lands (the safe side); they are left out of the hit chance's row."));
        }

        if (underived > 0)
        {
            c.Findings.Add(Line($"L0: {underived} of the kinds fought have no derived attack timing (the 2.75 s fallback stands for them)."));
        }

        return bySeed;
    }

    // ---- L1 ---------------------------------------------------------------------------------------------------------------------------------------------------

    private static void Kinds(Context c, Dictionary<int, Dictionary<uint, AceSample>> samples)
    {
        var (her, md) = (c.Her, c.Md);
        var lines = new BoltRating[KindRating.MostLines];
        var rows = new List<(SimRow Sim, BoltRating Same, bool SameBolt, BoltRating Best, Incoming Incoming, BoltRating? Screened)>();
        var (unrated, otherSpell) = (0, 0);
        foreach (var row in c.Sim.Where(r => r.Seconds is not null))
        {
            if (ClientBestiary.Find(row.Wcid) is not { } kind)
            {
                continue;
            }

            var rating = KindRating.Of(her, kind);
            if (!rating.Rated)
            {
                unrated++;
                continue;
            }

            var count = Math.Min(KindRating.AllLines(her, kind, lines), lines.Length);
            var plain = lines[..count].Where(l => !l.Vulnerable && l.Kills).ToList();
            var same = plain.Where(l => l.Bolt.Name == row.Spell).Cast<BoltRating?>().FirstOrDefault();
            otherSpell += same is null ? 1 : 0;
            var like = same ?? plain.OrderBy(l => l.SecondsPerKill).Cast<BoltRating?>().FirstOrDefault() ?? rating.Best;
            // the rating's own choice with no opener, by the simulator's rule (Ranking.Bolts): of the two that do the most damage a second, the faster kill
            var screened = plain.OrderByDescending(l => l.DamagePerSecond(her.LoopSeconds)).Take(2).OrderBy(l => l.SecondsPerKill).Cast<BoltRating?>().FirstOrDefault();
            rows.Add((row, like, same is not null, rating.Best, Incoming.Of(her, kind, c.Times, c.Paces, like.Kills ? new FightExposure(like.SecondsPerKill, 1) : null), screened));
        }

        md.AppendLine("## L1. A kind against the simulator's kills.json");
        md.AppendLine();
        md.AppendLine(Line($"{rows.Count} kinds the simulator fought and the rating rates ({unrated} it does not rate). The simulator's kill is its fastest bolt with no vulnerability cast first, so the like-for-like row is the rating's line for the **same bolt with no opener** ({rows.Count - otherSpell} kinds; for the other {otherSpell} the rating holds no line that kills with the simulator's spell, and the rating's fastest plain line stands). The rating's own line, chosen as the simulator chooses and then opened by a vulnerability when that is faster, is the row the ranking reads."));
        md.AppendLine();
        md.AppendLine("An error is the rating's number less the simulator's, over the simulator's.");
        var strangers = rows.Where(r => !r.SameBolt).GroupBy(r => r.Sim.Spell ?? "none", StringComparer.Ordinal).OrderByDescending(g => g.Count()).Take(8).Select(g => Line($"{g.Key} ({g.Count()})")).ToList();
        if (strangers.Count > 0)
        {
            md.AppendLine();
            md.AppendLine("The simulator's spells the rating holds no line for, by kinds: " + string.Join(", ", strangers) + ".");
            c.Findings.Add(Line($"L1: for {otherSpell} of {rows.Count} kinds the rating holds no line that kills with the simulator's spell (") + string.Join(", ", strangers.Take(4)) + ").");
        }
        md.AppendLine();
        md.AppendLine("| What | Kinds | Median error (signed) | Median error (size) | p90 error (size) | Within 10 % |");
        md.AppendLine("|---|---|---|---|---|---|");
        void Row(string what, IEnumerable<double> errors)
        {
            var list = errors.Where(double.IsFinite).ToList();
            if (list.Count == 0)
            {
                md.AppendLine(Line($"| {what} | 0 | | | | |"));
                return;
            }

            var sizes = list.Select(Math.Abs).ToList();
            md.AppendLine(Line($"| {what} | {list.Count} | {Signed(Median(list))} | {Pct(Median(sizes))} | {Pct(Quantile(sizes, 0.9))} | {Pct(sizes.Count(s => s <= 0.10) / (double)sizes.Count)} |"));
        }

        // a kind is "within a fight" when the simulator kills it inside one of its sampled fights: past that its loss is the record's whole damage, and a kill of thousands of casts is no kind she hunts
        var within = c.Options.FightSeconds;
        var everySame = rows.Where(r => r.SameBolt).ToList();
        var sameBolt = everySame.Where(r => r.Sim.Seconds <= within).ToList();
        Row(Line($"seconds a kill, the same bolt, kills within {within:0} s"), sameBolt.Select(r => Relative(r.Same.SecondsPerKill, r.Sim.Seconds!.Value)));
        Row("seconds a kill, the same bolt, every kind", everySame.Select(r => Relative(r.Same.SecondsPerKill, r.Sim.Seconds!.Value)));
        Row(Line($"mana a kill, the same bolt, kills within {within:0} s"), sameBolt.Where(r => r.Sim.Mana is > 0).Select(r => Relative(r.Same.ManaPerKill, r.Sim.Mana!.Value)));
        Row("her land chance", rows.Where(r => r.Sim.Land is > 0).Select(r => Relative(r.Same.LandChance, r.Sim.Land!.Value)));
        Row(Line($"health lost a kill with one on her, the same bolt, kills within {within:0} s"), sameBolt.Where(r => r.Sim.Loss is > 0.5).Select(r => Relative(r.Incoming.PerSecond * r.Same.SecondsPerKill, r.Sim.Loss!.Value)));
        var own = rows.Where(r => r.Screened is not null && r.Sim.Seconds <= within).ToList();
        Row(Line($"seconds a kill, the rating's own spell with no opener (the same spell as the simulator's for {own.Count(r => r.Screened!.Value.Bolt.Name == r.Sim.Spell)}), kills within {within:0} s"), own.Select(r => Relative(r.Screened!.Value.SecondsPerKill, r.Sim.Seconds!.Value)));
        Row(Line($"mana a kill, the rating's own spell with no opener, kills within {within:0} s"), own.Where(r => r.Sim.Mana is > 0).Select(r => Relative(r.Screened!.Value.ManaPerKill, r.Sim.Mana!.Value)));
        Row(Line($"seconds a kill, the rating's best line (openers in), kills within {within:0} s"), rows.Where(r => r.Sim.Seconds <= within).Select(r => Relative(r.Best.SecondsPerKill, r.Sim.Seconds!.Value)));
        Row(Line($"mana a kill, the rating's best line (openers in), kills within {within:0} s"), rows.Where(r => r.Sim.Seconds <= within && r.Sim.Mana is > 0).Select(r => Relative(r.Best.ManaPerKill, r.Sim.Mana!.Value)));
        var seed0 = samples[c.Options.Seed];
        var seed1 = samples[c.Options.Seed + 1];
        var sampled = rows.Where(r => seed0.ContainsKey(r.Sim.Wcid)).ToList();
        Row(Line($"health a second with one on her ({sampled.Count} sampled kinds; kills.json does not hold it)"), sampled.Where(r => seed0[r.Sim.Wcid].Incoming > 0.05).Select(r => Relative(r.Incoming.PerSecond, seed0[r.Sim.Wcid].Incoming)));

        // the same kinds against this process's simulator, which fights on the sheet file itself
        var exact = new List<(AceSample Ace, BoltRating Line, Incoming Incoming)>();
        foreach (var r in sampled)
        {
            var ace = seed0[r.Sim.Wcid];
            var count = Math.Min(KindRating.AllLines(her, ClientBestiary.Find(r.Sim.Wcid)!, lines), lines.Length);
            if (double.IsFinite(ace.Seconds) && lines[..count].Where(l => !l.Vulnerable && l.Kills && l.Bolt.Name == ace.Spell).Cast<BoltRating?>().FirstOrDefault() is { } line)
            {
                exact.Add((ace, line, r.Incoming));
            }
        }

        Row(Line($"seconds a kill, the same bolt, against this process's simulator on the sheet ({exact.Count} sampled kinds)"), exact.Select(x => Relative(x.Line.SecondsPerKill, x.Ace.Seconds)));
        Row("mana a kill, the same", exact.Select(x => Relative(x.Line.ManaPerKill, x.Ace.Mana)));
        Row("her land chance, the same", exact.Select(x => Relative(x.Line.LandChance, x.Ace.Land)));
        Row(Line($"health lost a kill, the same, kills within {within:0} s"), exact.Where(x => x.Ace.Seconds <= within && x.Ace.Loss > 0.5).Select(x => Relative(x.Incoming.PerSecond * x.Line.SecondsPerKill, x.Ace.Loss)));
        var exactSeconds = exact.Select(x => Math.Abs(Relative(x.Line.SecondsPerKill, x.Ace.Seconds))).ToList();
        if (exactSeconds.Count > 0)
        {
            c.Findings.Add(Line($"L1 seconds a kill, the same bolt, against this process's simulator on the sheet itself: median {Pct(Median(exactSeconds))}, p90 {Pct(Quantile(exactSeconds, 0.9))}, largest {Pct(exactSeconds.Max())} over {exactSeconds.Count} sampled kinds."));
        }
        md.AppendLine();
        md.AppendLine("The health lost a kill is counted only where the simulator's is over half a point, and the health a second only where ACE's is over 0.05: under those a difference of a rounded point is the whole number.");
        md.AppendLine();

        // the simulator's own spread: the same kinds from another seed
        md.AppendLine(Line($"**The simulator's own spread** between seed {c.Options.Seed} and seed {c.Options.Seed + 1}, {seed1.Count} kinds (the second less the first, over the first):"));
        md.AppendLine();
        md.AppendLine("| What | Kinds | Median (size) | Largest (size) |");
        md.AppendLine("|---|---|---|---|");
        void Noise(string what, Func<AceSample, double> of, double floor)
        {
            var list = seed1.Values.Where(s => seed0.ContainsKey(s.Wcid) && of(seed0[s.Wcid]) > floor).Select(s => Math.Abs(Relative(of(s), of(seed0[s.Wcid])))).Where(double.IsFinite).ToList();
            md.AppendLine(list.Count == 0 ? Line($"| {what} | 0 | | |") : Line($"| {what} | {list.Count} | {Pct(Median(list))} | {Pct(list.Max())} |"));
        }

        Noise("seconds a kill", s => s.Seconds, 0);
        Noise("mana a kill", s => s.Mana, 0);
        Noise("health lost a kill", s => s.Loss, 0.5);
        Noise("health a second", s => s.Incoming, 0.05);
        md.AppendLine();
        var reproduced = sampled.Where(r => double.IsFinite(seed0[r.Sim.Wcid].Seconds)).Select(r => Math.Abs(Relative(seed0[r.Sim.Wcid].Seconds, r.Sim.Seconds!.Value))).ToList();
        if (reproduced.Count > 0)
        {
            md.AppendLine(Line($"This process against the run's kills.json, seconds a kill on the {reproduced.Count} sampled kinds: median {Pct(Median(reproduced))} apart, largest {Pct(reproduced.Max())} (0 when the run's simulator code and this one agree to the roll)."));
            md.AppendLine();
        }

        md.AppendLine(Line($"**The {Worst} kinds furthest apart in seconds a kill, the same bolt:**"));
        md.AppendLine();
        md.AppendLine("| Kind | The simulator's bolt | Seconds: rating | simulator | Error | Casts a kill (rating) | Lands: rating | simulator |");
        md.AppendLine("|---|---|---|---|---|---|---|---|");
        foreach (var r in sameBolt.OrderByDescending(r => Math.Abs(Relative(r.Same.SecondsPerKill, r.Sim.Seconds!.Value))).Take(Worst))
        {
            md.AppendLine(Line($"| {r.Sim.Name} ({r.Sim.Wcid}) | {r.Sim.Spell} | {r.Same.SecondsPerKill:0.0} | {r.Sim.Seconds:0.0} | {Signed(Relative(r.Same.SecondsPerKill, r.Sim.Seconds!.Value))} | {r.Same.CastsToKill:0.00} | {r.Same.LandChance:P1} | {r.Sim.Land:P1} |"));
        }

        md.AppendLine();
        md.AppendLine(Line($"**The {Worst} kinds furthest apart in health lost a kill** (the simulator's over half a point):"));
        md.AppendLine();
        md.AppendLine("| Kind | Loss a kill: rating | simulator | Error | The rating's damage a second | Strikes | Spells |");
        md.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var r in sameBolt.Where(r => r.Sim.Loss is > 0.5).OrderByDescending(r => Math.Abs(Relative(r.Incoming.PerSecond * r.Same.SecondsPerKill, r.Sim.Loss!.Value))).Take(Worst))
        {
            md.AppendLine(Line($"| {r.Sim.Name} ({r.Sim.Wcid}) | {r.Incoming.PerSecond * r.Same.SecondsPerKill:0.0} | {r.Sim.Loss:0.0} | {Signed(Relative(r.Incoming.PerSecond * r.Same.SecondsPerKill, r.Sim.Loss!.Value))} | {r.Incoming.PerSecond:0.00} | {r.Incoming.Melee.PerSecond:0.00} | {r.Incoming.Spells.PerSecond:0.00} |"));
        }

        md.AppendLine();
        var seconds = sameBolt.Select(r => Math.Abs(Relative(r.Same.SecondsPerKill, r.Sim.Seconds!.Value))).ToList();
        var losses = sameBolt.Where(r => r.Sim.Loss is > 0.5).Select(r => Relative(r.Incoming.PerSecond * r.Same.SecondsPerKill, r.Sim.Loss!.Value)).ToList();
        if (seconds.Count > 0)
        {
            c.Findings.Add(Line($"L1 seconds a kill, the same bolt, kills within {within:0} s: median {Pct(Median(seconds))}, p90 {Pct(Quantile(seconds, 0.9))} from the simulator over {seconds.Count} kinds."));
        }

        if (losses.Count > 0)
        {
            c.Findings.Add(Line($"L1 health lost a kill: median error {Signed(Median(losses))} (size {Pct(Median(losses.Select(Math.Abs)))}, p90 {Pct(Quantile([.. losses.Select(Math.Abs)], 0.9))}) over {losses.Count} kinds: the simulator's loss counts a creature's opening spells in full and the debuffs it lays on her; the rating's rate is a fight's steady mean on her as saved."));
        }
    }

    // ---- the arithmetic ---------------------------------------------------------------------------------------------------------------------------------------

    internal static double Relative(double value, double reference) => reference == 0 ? (value == 0 ? 0 : double.PositiveInfinity) : (value - reference) / Math.Abs(reference);

    internal static double Median(IEnumerable<double> values) => Quantile([.. values], 0.5);

    internal static double Quantile(List<double> values, double q)
    {
        if (values.Count == 0)
        {
            return double.NaN;
        }

        var sorted = values.Order().ToList();
        var at = q * (sorted.Count - 1);
        var low = (int)Math.Floor(at);
        var high = Math.Min(sorted.Count - 1, low + 1);
        return sorted[low] + ((sorted[high] - sorted[low]) * (at - low));
    }

    internal static string Pct(double share) => double.IsFinite(share) ? share.ToString("0.0 %", CultureInfo.InvariantCulture) : "not a number";

    internal static string Signed(double share) => double.IsFinite(share) ? share.ToString("+0.0 %;-0.0 %;0.0 %", CultureInfo.InvariantCulture) : "no finite ratio";

    internal static string Num(double value) => Math.Abs(value) >= 100 ? value.ToString("0.#", CultureInfo.InvariantCulture) : value.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>A path as the report shows it: under the outermost checkout as <c>&lt;repo&gt;</c>.</summary>
    internal static string Shown(string path)
    {
        var root = MainCheckout();
        var full = Path.GetFullPath(path);
        return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? "<repo>" + full[root.Length..] : full;
    }

    /// <summary>The outermost enclosing folder that holds Lifestone.slnx: the main checkout, whose <c>cache</c> folder a worktree's tools share.</summary>
    internal static string MainCheckout()
    {
        string? found = null;
        for (var dir = new DirectoryInfo(Environment.CurrentDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Lifestone.slnx")))
            {
                found = dir.FullName;
            }
        }

        return found ?? throw new ArgumentException("run it from inside a Lifestone checkout, or pass --report");
    }

    internal static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
