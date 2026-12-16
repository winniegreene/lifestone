using System.Globalization;
using System.Text;
using ACE.Entity.Enum;
using ACE.Server.Entity;
using Lifestone.Client.Session.Casting;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Dat;

using ClientBestiary = Lifestone.Client.Session.Creatures.Bestiary;

namespace Lifestone.FightSim;

/// <summary>
/// L5 of the rating's check (docs/rating.md, "Accuracy"): what a live run's log says a kill took and a creature dealt, beside the rating and the simulator on that character's own sheet. The log's lines are the fight's own
/// (<c>[cast] fight bolt: try</c>, <c>[fight] kill</c>, <c>[fight] hit:</c>, <c>[fight] vitals policy:</c>); nothing is read from the screen.
/// </summary>
internal static class RateCheckLive
{
    /// <summary>The bar's sample (m6-plan.md D146, ruling 8): a kind fought at least this many times.</summary>
    public const int BarKills = 20;

    /// <summary>The bar: seconds a kill within this share of live play.</summary>
    public const double BarSeconds = 0.10;

    /// <summary>The bar: damage taken a second within this share of live play.</summary>
    public const double BarDamage = 0.15;

    /// <summary>L5: the live run of <c>--live-run</c> beside the rating and the simulator on the sheet of <c>--live-sheet</c>.</summary>
    public static void Run(Options options, DatSet dats, CreatureAttackTimes times, CreaturePaces paces, StringBuilder md, List<string> findings)
    {
        var folder = options.LiveRun!;
        var logPath = Path.Combine(folder, "game-logs", "lifestone.log");
        var sheetPath = options.LiveSheet ?? throw new ArgumentException("rate-check --live-run needs --live-sheet FILE: that character's sheet.json (tools\\fight-sim.ps1 sheet --her NAME --sheet-file FILE)");
        if (!File.Exists(logPath) || !File.Exists(sheetPath))
        {
            throw new ArgumentException($"rate-check: {(File.Exists(logPath) ? sheetPath : logPath)} is not there");
        }

        var live = LiveLogReader.Parse(File.ReadLines(logPath));
        var (her, _, tables) = RateCheck.ReadSheet(sheetPath, dats);
        Saves.SheetFile = sheetPath;
        AceOffline.ForgetSavedRows();
        var sheetOptions = options with { HerSheet = sheetPath, Her = null };
        var aceHer = World.RestoreHer(sheetOptions);

        md.AppendLine("## L5. Live play");
        md.AppendLine();
        md.AppendLine(Line($"The log `{RateCheck.Shown(logPath)}`; her sheet `{RateCheck.Shown(sheetPath)}` ({her.Name}, level {her.Level}: War Magic {her.WarMagic}, Life Magic {her.LifeMagic}, {her.Defence.Words()}, health {her.HealthMax}). The rating and the simulator are both asked about exactly that sheet, with no in-play calibration: the rating's seconds a cast are the server's, and the client loop's are 0 ({HerSheet.LoopSecondsTodo})."));
        md.AppendLine();
        md.AppendLine(Line($"- **Kills:** {live.KillLines} kill lines; {live.Kills.Count} tied to the creature her last bolt was aimed at, {live.Unattributed} not. The fight's own count is {(live.KillLines > 0 ? live.LineCasts / live.KillLines : 0):0.00} casts a kill (`kill N: casts=`), beside {(live.Kills.Count > 0 ? live.Kills.Average(k => (double)k.Bolts) : 0):0.00} bolts read from the cast lines."));
        md.AppendLine(Line($"- **A kill's seconds** are the seconds of her casts at that creature (bolts and the vulnerability that opens): each from its `try` line to her next cast's, to the kill line, or to the loot step or the walk the fight began instead (`loot: the corpse ... is N m away`, `walking:`). {live.CutShort} casts ended at such a step, {live.CutSeconds:0} s before her next cast: seconds of looting and walking, which are no cast's. Her heals, drains and mana presses between her casts are not in it, as they are in neither model."));
        md.AppendLine(Line($"- **The crowd on her** over a kill is the mean of the attackers the fight's `vitals policy` line read as she began each cast at that creature: one (under 1.5), two (under 2.5), three and more. The bar applies to each crowd with at least {BarKills} kills."));
        md.AppendLine(Line($"- **Damage taken a second** is one creature's: the damage of the `hit:` lines over the attacker-seconds, where a window between two `vitals policy` lines (at most {LiveLogReader.PolicyGapSeconds:0} s apart) counts its seconds times the attackers that line read. {live.MixedWindows} windows with two kinds hitting her were left out."));
        if (live.SingleTry.Count > 0)
        {
            md.AppendLine("- **A cast's seconds live**, from its `try` line to the fight's `landed` line, the casts that landed on their first try: " + string.Join("; ", live.SingleTry.OrderByDescending(p => p.Value.Casts).Select(p => Line($"{p.Key} {p.Value.Seconds / p.Value.Casts:0.00} s ({p.Value.Casts} casts)"))) + ". A bolt's is to its projectile's creation, before her hands are back; a vulnerability's is to its proof on the target.");
        }

        md.AppendLine(Line($"- **The bar** (ruling 8) is for kinds fought at least {BarKills} times: seconds a kill within {BarSeconds:P0} and damage taken a second within {BarDamage:P0} of live, and never further from live than the simulator."));
        md.AppendLine();

        foreach (var group in live.Kills.GroupBy(k => k.Kind, StringComparer.Ordinal).OrderByDescending(g => g.Count()))
        {
            var name = group.Key;
            var n = group.Count();
            var bolt = live.Bolts.GetValueOrDefault(name)?.OrderByDescending(p => p.Value).Select(p => p.Key).Cast<(uint Id, string Name)?>().FirstOrDefault();
            var opener = live.Openers.GetValueOrDefault(name)?.OrderByDescending(p => p.Value).Select(p => p.Key).Cast<(uint Id, string Name)?>().FirstOrDefault();
            var openersPerKill = group.Average(k => (double)k.Openers);
            var liveBolts = group.Average(k => (double)k.Bolts);
            var liveSeconds = group.Average(k => k.CastSeconds);
            var liveMedian = RateCheck.Median(group.Select(k => k.CastSeconds));
            var liveWall = group.Average(k => k.WallSeconds);
            var casts = group.Sum(k => k.Bolts + k.Openers);
            var liveCycle = casts > 0 ? group.Sum(k => k.CastSeconds) / casts : double.NaN;
            var taken = live.Hits.GetValueOrDefault(name);
            var all = live.EveryHit.GetValueOrDefault(name);
            md.AppendLine(Line($"### {name}: {n} kills{(n >= BarKills ? string.Empty : Line($" (under {BarKills}: the bar does not apply)"))}"));
            md.AppendLine();
            if (bolt is not { } cast)
            {
                md.AppendLine("No bolt of hers was read at it.");
                md.AppendLine();
                continue;
            }

            md.AppendLine(Line($"She cast {cast.Name} ({live.Bolts[name].GetValueOrDefault(cast)} of {live.Bolts[name].Values.Sum()} war casts){(opener is { } o ? Line($", opened by {o.Name} ({openersPerKill:0.00} a kill)") : ", with no vulnerability")}. A kill took {liveWall:0.0} s from her first cast at it to its death, {liveSeconds:0.0} s of that her casts at it (median {liveMedian:0.0} s), {liveCycle:0.00} s a cast. It hit her {all.Hits} times for {all.Damage:0} in all; {taken?.Hits ?? 0} of those hits fell in {taken?.Seconds ?? 0:0} s of read fight, {taken?.AttackerSeconds ?? 0:0} attacker-seconds."));
            md.AppendLine();
            var kinds = ClientBestiary.All.Where(k => k.Identity.Name == name).OrderBy(k => k.Wcid).ToList();
            if (kinds.Count == 0)
            {
                md.AppendLine("The bestiary holds no kind of that name.");
                md.AppendLine();
                findings.Add(Line($"L5: the bestiary holds no kind named {name}."));
                continue;
            }

            if (her.Bolts.Where(b => b.SpellId == cast.Id).Cast<BoltLine?>().FirstOrDefault() is not { } line)
            {
                md.AppendLine(Line($"Her sheet holds no bolt {cast.Name} ({cast.Id}): the rating has no line for what she cast."));
                md.AppendLine();
                findings.Add(Line($"L5 {name}: the sheet holds no bolt {cast.Name} ({cast.Id}), so the rating has no line for what she cast."));
                continue;
            }

            // The vulnerability she cast, as a line of the rating's: its size, power and mana are the world database's through ACE's Spell, because the sheet's reader holds a line only for levels VI and VII
            // (FightDebuffs.Spells); the chance, the mana and the seconds are worked out as HerSheet.Build works them out.
            VulnerabilityLine? vulnerability = null;
            if (opener is { } opened && new Spell(opened.Id) is { NotFound: false, StatModVal: > 1 } v && GearCasts.Chance(her.LifeMagic, v.Power) is > 0 and var chance)
            {
                vulnerability = new VulnerabilityLine(line.Element, (int)v.Level, v.Id, v.Name, v.StatModVal, v.Power, chance, ManaConversionModel.ExpectedCost(v.BaseMana, v.Power, her.ManaConversion), tables.CastSeconds?.Invoke(v.Id) ?? KillRate.DerivedBoltSeconds);
                if (her.Vulnerabilities.All(held => held.SpellId != v.Id))
                {
                    md.AppendLine(Line($"Her sheet as the rating reads it holds no line for {v.Name} ({(her.Vulnerabilities.Where(h => h.Element == line.Element).Select(h => h.Name).FirstOrDefault() is { } held ? "it holds " + held : "it holds none of that element")}): the row below builds the line she cast from the world database's spell ({v.StatModVal:0.##} times the resistance, power {v.Power})."));
                    md.AppendLine();
                    findings.Add(Line($"L5 {name}: the rating's sheet holds no line for the vulnerability she cast, {v.Name}: HerSheet keeps the strongest she can cast at any chance, of levels VI and VII only (FightDebuffs.Spells), where the fight casts the level its own cap allows."));
                }
            }

            Crowds(md, findings, her, name, group.ToList(), kinds, in line, vulnerability);
            md.AppendLine("| Kind | What | Live | Rating | Error | Simulator | Error |");
            md.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var kind in kinds)
            {
                if (kind.Vitals.MaxHealth is not { } health || kind.Defence.MagicDefence is not { } defence)
                {
                    continue;
                }

                // the rating: the line she cast, and what the creature does to her
                var rated = KindRating.Line(her, kind, health, defence, in line, vulnerability);
                var best = KindRating.Of(her, kind).Best;
                var incoming = Incoming.Of(her, kind, times, paces);

                // the simulator: ACE's bolt on the creature with her vulnerability on it, the opener's tries before it, and its attacks on her
                var monster = World.BuildCreature(kind.Wcid);
                var spell = new Spell(cast.Id);
                var element = Enum.Parse<ResistanceType>(RatingElements.Names[line.Element], ignoreCase: true);
                var before = monster.GetResistanceMod(element, aceHer, null, 1.0f);
                var openerSeconds = 0.0;
                if (opener is { } op && vulnerability is not null)
                {
                    var life = new Spell(op.Id);
                    var lands = Strikes.CastChance(aceHer, life) * Strikes.LandChance(aceHer, monster, life);
                    openerSeconds = lands > 0 ? Strikes.CastSeconds(aceHer, life) / lands : double.PositiveInfinity;
                    aceHer.TryCastSpell(life, monster, tryResist: false);
                }

                var after = monster.GetResistanceMod(element, aceHer, null, 1.0f);
                var strike = Strikes.Of(aceHer, monster, spell, options.Casts);
                var kill = Commands.Kills(strike, (int)monster.Health.MaxValue, Commands.RegenPerTick(monster), options.CastOverhead, KillEndsOn.Of(aceHer, monster, options.Ends));
                monster.Destroy(false);
                var attacker = World.BuildCreature(kind.Wcid);
                var blows = Blows.Sample(attacker, aceHer, options.Fights, options.FightSeconds, applyDebuffs: true);
                attacker.Destroy(false);
                var landed = blows.Blows.Where(b => b.Kind is BlowKind.Melee or BlowKind.Missile && b.Landed).ToList();
                var (simSeconds, simBolts, simCycle) = (kill.MeanSeconds + openerSeconds, kill.MeanCasts, strike.CastSeconds + options.CastOverhead);
                var (simHits, simMean, simDamage) = (landed.Count / blows.Seconds, landed.Count == 0 ? double.NaN : landed.Average(b => (double)b.Damage), blows.DamagePerSecond);

                var who = Line($"{name} ({kind.Wcid})");
                void Row(string what, double liveValue, double ratingValue, double simValue, string format) =>
                    md.AppendLine(Line($"| {who} | {what} | {liveValue.ToString(format, CultureInfo.InvariantCulture)} | {ratingValue.ToString(format, CultureInfo.InvariantCulture)} | {RateCheck.Signed(RateCheck.Relative(ratingValue, liveValue))} | {simValue.ToString(format, CultureInfo.InvariantCulture)} | {RateCheck.Signed(RateCheck.Relative(simValue, liveValue))} |"));
                Row("seconds a kill, her casts at it", liveSeconds, rated.SecondsPerKill, simSeconds, "0.0");
                var crowds = new StringBuilder();
                foreach (var crowd in group.GroupBy(k => k.Crowd).OrderBy(g => g.Key == 0 ? int.MaxValue : g.Key))
                {
                    var (kills, seconds) = (crowd.Count(), crowd.Average(k => k.CastSeconds));
                    Row(Line($"seconds a kill, {CrowdWords(crowd.Key)}: {kills} kills"), seconds, rated.SecondsPerKill, simSeconds, "0.0");
                    var (error, simError) = (RateCheck.Relative(rated.SecondsPerKill, seconds), RateCheck.Relative(simSeconds, seconds));
                    crowds.Append(Line($"; {CrowdWords(crowd.Key)} ({kills} kills) live {seconds:0.0}, rating {RateCheck.Signed(error)}, simulator {RateCheck.Signed(simError)}"));
                    crowds.Append(kills >= BarKills ? Line($": the bar {(Math.Abs(error) <= BarSeconds ? "met" : "MISSED")}, {(Math.Abs(error) <= Math.Abs(simError) ? "no worse than" : "WORSE than")} the simulator") : Line($" (under {BarKills} kills: no bar)"));
                }

                findings.Add(Line($"L5 {who}, seconds a kill by the crowd on her (rating {rated.SecondsPerKill:0.0}, simulator {simSeconds:0.0}){crowds}."));
                Row("bolts a kill", liveBolts, rated.CastsToKill, simBolts, "0.00");
                Row("seconds a cast: live over her bolts and openers at it, try to next try; the models' is the bolt's", liveCycle, line.CastSeconds + her.LoopSeconds, simCycle, "0.00");
                if (vulnerability is { } rv && opener is { } lo)
                {
                    md.AppendLine(Line($"| {who} | seconds a cast of the vulnerability | {(live.SingleTry.TryGetValue(lo.Name, out var st) ? (st.Seconds / st.Casts).ToString("0.00", CultureInfo.InvariantCulture) + " to its proof" : string.Empty)} | {rv.CastSeconds + her.LoopSeconds:0.00} | | {Strikes.CastSeconds(aceHer, new Spell(lo.Id)):0.00} | |"));
                }

                if (taken is { AttackerSeconds: > 0 } t)
                {
                    Row("damage taken a second, one on her", t.Damage / t.AttackerSeconds, incoming.PerSecond, simDamage, "0.00");
                    Row("hits that land a second, one on her", t.Hits / t.AttackerSeconds, incoming.Melee.HitsPerSecond, simHits, "0.000");
                    Row("the mean hit that lands", all.Damage / Math.Max(1, all.Hits), incoming.Melee.MeanHit, simMean, "0.00");
                }

                md.AppendLine(Line($"| {who} | the rating's own best line | | {best.Bolt.Name}{(best.Vulnerable ? " after her vulnerability" : string.Empty)}: {best.SecondsPerKill:0.0} s, {best.CastsToKill:0.00} bolts at a cast chance of {best.CastChance:P0} | | | |"));
                md.AppendLine(Line($"| {who} | ACE's resistance of it to her bolt | | {rated.Resist:0.###} | | {before:0.###} before her vulnerability, {after:0.###} with it | |"));

                var secondsError = RateCheck.Relative(rated.SecondsPerKill, liveSeconds);
                var simSecondsError = RateCheck.Relative(simSeconds, liveSeconds);
                var verdict = new StringBuilder(Line($"L5 {who}, {n} kills: seconds a kill live {liveSeconds:0.0}, rating {rated.SecondsPerKill:0.0} ({RateCheck.Signed(secondsError)}), simulator {simSeconds:0.0} ({RateCheck.Signed(simSecondsError)})"));
                if (taken is { AttackerSeconds: > 0 } d)
                {
                    var liveDamage = d.Damage / d.AttackerSeconds;
                    var (damageError, simDamageError) = (RateCheck.Relative(incoming.PerSecond, liveDamage), RateCheck.Relative(simDamage, liveDamage));
                    verdict.Append(Line($"; damage taken a second live {liveDamage:0.00}, rating {incoming.PerSecond:0.00} ({RateCheck.Signed(damageError)}), simulator {simDamage:0.00} ({RateCheck.Signed(simDamageError)})"));
                    if (n >= BarKills)
                    {
                        verdict.Append(Line($". The bar: seconds {(Math.Abs(secondsError) <= BarSeconds ? "met" : "MISSED")} (within {BarSeconds:P0}), {(Math.Abs(secondsError) <= Math.Abs(simSecondsError) ? "no worse than" : "WORSE than")} the simulator; damage {(Math.Abs(damageError) <= BarDamage ? "met" : "MISSED")} (within {BarDamage:P0}), {(Math.Abs(damageError) <= Math.Abs(simDamageError) ? "no worse than" : "WORSE than")} the simulator"));
                    }
                }

                findings.Add(verdict.Append('.').ToString());
            }

            md.AppendLine();
        }

        if (live.Kills.Count == 0)
        {
            md.AppendLine("The log holds no kill tied to a creature.");
            md.AppendLine();
            findings.Add("L5: the live log holds no kill tied to a creature.");
        }
    }

    /// <summary>Live, a vulnerability's cast takes longer than ACE's seconds for it: about a second passes from the fight's try to her words, and her words to the proof on the target take longer than the gesture.</summary>
    public const string OpenerSecondsTodo = "TODO(rating-opener-seconds): the seconds from the fight's try to her words, and from the gesture's end to the proof, are not in the rating's cast";

    private static string CrowdWords(int crowd) => crowd switch { 0 => "no attacker read", 1 => "one on her", 2 => "two on her", _ => "three and more on her" };

    /// <summary>
    /// The kills of one kind split by the crowd on her, and why a kill is not the models' kill: the opener the fight's picker left out and what made it do so, the bolts she then needed, the bolts answered by no damage.
    /// The rating's two lines stand beside them: the bolt behind her vulnerability, and the bolt alone.
    /// </summary>
    private static void Crowds(StringBuilder md, List<string> findings, HerSheet her, string name, List<LiveKill> kills, List<CreatureCapabilities> kinds, in BoltLine line, VulnerabilityLine? vulnerability)
    {
        static string Mean(IEnumerable<LiveKill> of, Func<LiveKill, double> what) => of.Any() ? of.Average(what).ToString("0.00", CultureInfo.InvariantCulture) : string.Empty;
        static string Share(int part, int whole) => whole > 0 ? (part / (double)whole).ToString("P0", CultureInfo.InvariantCulture) : string.Empty;
        md.AppendLine("| The crowd on her | Kills | Seconds a kill | Opened | Bolts a kill | Opened: bolts, seconds | Not opened: bolts, seconds | Seconds a bolt | Seconds an opener | Bolts answered by no damage |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        var rows = kills.GroupBy(k => k.Crowd).OrderBy(g => g.Key == 0 ? int.MaxValue : g.Key).Select(g => (Words: CrowdWords(g.Key), Kills: g.ToList())).Prepend((Words: "all", Kills: kills));
        foreach (var (words, of) in rows)
        {
            var (opened, plain) = (of.Where(k => k.Openers > 0).ToList(), of.Where(k => k.Openers == 0).ToList());
            var (bolts, openerCasts) = (of.Sum(k => k.Bolts), of.Sum(k => k.Openers));
            md.AppendLine(Line($"| {words} | {of.Count} | {Mean(of, k => k.CastSeconds)} | {Share(opened.Count, of.Count)} | {Mean(of, k => k.Bolts)} | {Mean(opened, k => k.Bolts)}, {Mean(opened, k => k.CastSeconds)} | {Mean(plain, k => k.Bolts)}, {Mean(plain, k => k.CastSeconds)} | {(bolts > 0 ? of.Sum(k => k.CastSeconds - k.OpenerSeconds) / bolts : double.NaN):0.00} | {(openerCasts > 0 ? of.Sum(k => k.OpenerSeconds) / openerCasts : double.NaN):0.00} | {Share(of.Sum(k => k.Unanswered), bolts)} |"));
        }

        md.AppendLine();
        var notOpened = kills.Where(k => k.Openers == 0).ToList();
        var (drained, credited) = (notOpened.Count(k => k.DrainsBefore > 0), notOpened.Count(k => k.DrainsBefore == 0 && k.HurtUncast));
        var hurt = kills.Where(k => k.HurtUncast).ToList();
        var others = kills.Where(k => !k.HurtUncast).ToList();
        md.AppendLine(Line($"- **The opener** is the picker's choice at each decision (`FightPicker.Decide`: a vulnerability is cast when `FightDebuffs.Evaluate` says the bolts it saves on the health the target has left take longer than its own cast). It was left out of {notOpened.Count} of {kills.Count} kills. {drained} of those began after her own Drain Health at that creature (the emergency drains the fullest in reach, `FightScenario.Drain`), so it had less health left. {credited} more began on a health the fight's own model had lowered with no cast of hers at the creature: the fight credits a damage line, which names no guid, to the nearest living creature of that name (`FightScenario.Emergency`, `NearestLivingCreatureNamed`), so a bolt's hit on a farther one is taken off a nearer one.{(notOpened.Count - drained - credited is > 0 and var rest ? Line($" The other {rest} had her bolts at them before the decision.") : string.Empty)}"));
        if (hurt.Count > 0)
        {
            md.AppendLine(Line($"- **The {hurt.Count} kills begun on such a credited health** ({hurt.Count(k => k.Openers == 0)} with no opener, {hurt.Count(k => k.Openers > 0)} opened after a bolt) took {Mean(hurt, k => k.CastSeconds)} s and {Mean(hurt, k => k.Bolts)} bolts; the other {others.Count} took {Mean(others, k => k.CastSeconds)} s and {Mean(others, k => k.Bolts)} bolts. Over all kills that is {(kills.Average(k => k.CastSeconds) - (others.Count > 0 ? others.Average(k => k.CastSeconds) : 0)):0.00} s a kill (the fight's, not the rating's: the nearest-of-name credit, closed as m6-dealt-by-name in a6c8c14c6)."));
        }

        if (kinds.FirstOrDefault(k => k.Vitals.MaxHealth is not null && k.Defence.MagicDefence is not null) is { } kind)
        {
            var (health, defence) = (kind.Vitals.MaxHealth!.Value, kind.Defence.MagicDefence!.Value);
            var plain = KindRating.Line(her, kind, health, defence, in line, null);
            var opened = vulnerability is null ? (BoltRating?)null : KindRating.Line(her, kind, health, defence, in line, vulnerability);
            var live = kills.Sum(k => k.Bolts) is > 0 and var all ? kills.Sum(k => k.Unanswered) / (double)all : double.NaN;
            md.AppendLine(Line($"- **The rating's two lines** on {name} ({kind.Wcid}) at full health: {(opened is { } o ? Line($"behind the vulnerability {o.SecondsPerKill:0.0} s and {o.CastsToKill:0.00} bolts; ") : string.Empty)}the bolt alone {plain.SecondsPerKill:0.0} s and {plain.CastsToKill:0.00} bolts. A bolt is resisted {1 - plain.LandChance:P0} of the time by the rating; live {live:P0} of her bolts were answered by no damage."));
            var (boltCasts, openerCasts) = (kills.Sum(k => k.Bolts), kills.Sum(k => k.Openers));
            if (boltCasts > 0)
            {
                md.AppendLine(Line($"- **Between her casts:** a bolt took {kills.Sum(k => k.CastSeconds - k.OpenerSeconds) / boltCasts:0.00} s live against the rating's {line.CastSeconds + her.LoopSeconds:0.00} s (a kill's last bolt ends at the kill){(openerCasts > 0 && vulnerability is { } held ? Line($"; a vulnerability took {kills.Sum(k => k.OpenerSeconds) / openerCasts:0.00} s against {held.CastSeconds + her.LoopSeconds:0.00} s ({OpenerSecondsTodo})") : string.Empty)}."));
            }

            findings.Add(Line($"L5 {name}: the opener was left out of {notOpened.Count} of {kills.Count} kills ({drained} after her own drain at the creature, {credited} on a health credited from another creature's hit, {notOpened.Count - drained - credited} after her own bolts at it); opened kills took {Mean(kills.Where(k => k.Openers > 0), k => k.CastSeconds)} s, the others {Mean(notOpened, k => k.CastSeconds)} s; the rating's line behind the vulnerability is {(opened is { } r ? r.SecondsPerKill : double.NaN):0.0} s, the bolt alone {plain.SecondsPerKill:0.0} s."));
        }

        md.AppendLine();
    }

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
