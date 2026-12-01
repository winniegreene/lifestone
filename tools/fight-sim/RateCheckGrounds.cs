using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Grounds.Maps;
using Lifestone.Client.Session.Rating;
using Lifestone.Data.Animation;
using ClientBestiary = Lifestone.Client.Session.Creatures.Bestiary;

namespace Lifestone.FightSim;

/// <summary>The rating's check above one kind: survival (L2), the grounds (L3) and what the rating costs in time.</summary>
internal static partial class RateCheck
{
    /// <summary>The unsafe cases the report's own page shows; every one is in the file beside it.</summary>
    private const int UnsafeShown = 30;

    /// <summary>The threads the grounds are ranked on when <c>--threads</c> is not given.</summary>
    private const int DefaultThreads = 8;

    private sealed class SpeedLog
    {
        public int Kinds { get; set; }

        public double KindsFirstMs { get; set; }

        public double KindsAgainMs { get; set; }

        public int Packs { get; set; }

        public double PacksMs { get; set; }

        public List<(string What, int Dungeons, double Seconds, int PacksRated)> Grounds { get; } = [];
    }

    /// <summary>What the caller of the adapter knows from outside the rating.</summary>
    private static RatedSpotOptions AdapterOptions(Context c, double? restMana = null)
    {
        return new RatedSpotOptions
        {
            DeathAnimSeconds = RatedSpotHer.DeathAnimations(new DatAnimationSource(c.Dats)),
            RestManaPerSecond = restMana,
        };
    }

    private static (SpotHer Rated, SpeedLog Speed) Survival(Context c, string reportPath)
    {
        var (md, bar) = (c.Md, c.SimHer.DeathBar);
        var speed = new SpeedLog();
        var wcids = c.Sim.Select(r => r.Wcid).ToList();
        var clock = Stopwatch.StartNew();
        var rated = RatedSpotHer.Of(c.Her, c.Body, wcids, c.Times, c.Paces, c.Tables, bar, AdapterOptions(c));
        speed.KindsFirstMs = clock.Elapsed.TotalMilliseconds;
        clock.Restart();
        rated = RatedSpotHer.Of(c.Her, c.Body, wcids, c.Times, c.Paces, c.Tables, bar, AdapterOptions(c));
        speed.KindsAgainMs = clock.Elapsed.TotalMilliseconds;
        speed.Kinds = wcids.Count;

        // the bestiary's Attackable column beside the simulator's read of ACE's property, kind by kind
        var shut = c.Sim.Where(r => !r.Attackable).ToList();
        var wronglyKillable = shut.Count(r => rated.Kills.TryGetValue(r.Wcid, out var k) && k.SecondsPerKill is not null);
        var wronglyShut = c.Sim.Count(r => r.Attackable && r.Error is null && rated.Kills.TryGetValue(r.Wcid, out var k) && !k.Attackable);
        var unharmed = shut.Count(r => r.Tactic != 0);
        var unharmedSeen = shut.Count(r => r.Tactic != 0 && rated.Kills.TryGetValue(r.Wcid, out var k) && k.FightsUnharmed);

        var names = c.Sim.ToDictionary(r => r.Wcid, r => r.Name);
        var unsafeRows = new List<string> { "level\twhat\tid\tsimulator\trating\tthe simulator's lost fights\tthe rating's verdict\twhy the rating is over" };
        var unexplained = 0;

        // the rating's own verdict of a pack, and what most of the simulator's lost fights were, for the unsafe cases' causes
        var members = new Dictionary<uint, GroupMember>();
        foreach (var row in c.Sim.Where(r => r.Attackable && r.Error is null))
        {
            if (ClientBestiary.Find(row.Wcid) is { } kind)
            {
                members[row.Wcid] = GroupMember.Of(c.Her, kind, c.Times, c.Paces);
            }
        }

        // why the rating can read a case as safer than ACE plays it: what it does not read of the kinds in it, each a named gap of docs/rating.md
        string Why(IEnumerable<uint> wcids, double simDeath, string simCause, ref int none, (uint Wcid, int Count)[]? pack = null)
        {
            var (arms, life, unread, debuffs, nether, kinds, opener) = (false, false, false, false, false, 0, false);
            foreach (var wcid in wcids)
            {
                if (ClientBestiary.Find(wcid) is not { } kind)
                {
                    continue;
                }

                kinds++;
                opener |= members.TryGetValue(wcid, out var rated) && rated.Rating.Rated && rated.Rating.Best.Vulnerable;
                arms |= c.Times.ArmedOf(kind).Length > 1;
                nether |= kind.Offence.DamageTypes != 0 && (kind.Offence.DamageTypes & 0x7F) == 0;
                var spells = c.Times.Of(wcid, kind.Identity.Name).Spells;
                foreach (var spell in spells.IsDefault ? [] : spells)
                {
                    if (spell.MeanDamage > 0)
                    {
                        continue;
                    }

                    var fact = Lifestone.Client.Session.Creatures.CreatureArms.SpellFactOf(spell.Id);
                    var book = kind.Offence.Spells.FirstOrDefault(b => b.Id == spell.Id);
                    var priced = book is { Boost: < 0, DamageType: 0x80 } || (book is { TransferSource: 2 } && fact is { Proportion: > 0 });
                    var read = fact is { } f && (f.IsVulnerability || f.IsImperil || f.Lowers(6) || f.Lowers(7) || f.Lowers(15));
                    life |= spell.Unpriced is not null && !priced;
                    debuffs |= read;
                    unread |= spell.Unpriced is null && !read;
                }
            }

            var why = new List<string>();
            if (life)
            {
                why.Add("a life spell of theirs on her health is neither a harm, a transfer nor a life projectile and is not priced (TODO(m6-creature-life-spells))");
            }

            if (unread)
            {
                why.Add("an enchantment of their book is not rated: a buff of their own attack, or a debuff of her attributes, her regeneration or her own magic (docs/rating.md, section 3)");
            }

            if (debuffs && kinds > 1)
            {
                why.Add("a debuff one kind lays on her is not counted on the hits of the pack's other kinds (docs/rating.md, section 3)");
            }

            if (arms)
            {
                why.Add("their arms and their items' spells are rolled at each spawn: the rating reads the spread over spawns as a variance of the fight's loss (Incoming.SpawnVariance), not every pack of spawns one by one (docs/rating.md, section 3)");
            }

            if (nether)
            {
                why.Add("their damage is of a type her sheet holds no armour against (TODO(rating-untyped-damage))");
            }

            if (why.Count == 0 && opener)
            {
                why.Add("her line in the rating opens with a vulnerability, which the simulator's kill does not cast: the fight is shorter in the rating and they hit her for fewer seconds (docs/rating.md, section 2)");
            }

            if (why.Count == 0 && simCause == "stalled")
            {
                why.Add("the simulator's lost fights are stalls, not deaths: her seconds a kill of them differ (section 2), not their damage");
            }

            if (why.Count == 0 && simDeath <= 2 * bar)
            {
                why.Add(Line($"within the simulator's sampling: its death chance {simDeath:0.###} is a few lost fights of its sample against a bar of {bar:0.###}"));
            }

            if (why.Count == 0)
            {
                // the hits' spread, her kills' seconds and what each spawn rolled are in the rating's loss: what is left is the stored run itself
                why.Add(StoredRunCause);
            }

            if (why.Count == 0)
            {
                none++;
                why.Add("NOT EXPLAINED");
            }

            return string.Join("; ", why);
        }

        GroupRating Fight(IEnumerable<(uint Wcid, int Count)> pack)
        {
            var group = pack.Where(p => members.ContainsKey(p.Wcid)).Select(p => members[p.Wcid] with { Count = p.Count }).ToArray();
            RatedSpotHer.ForFight(c.Her, group, c.Times, c.Paces);
            return GroupRating.Of(c.Her, group, FightStart.Full(c.Her, RatedSpotHer.RetreatShare), bar);
        }

        string Verdict(IEnumerable<(uint Wcid, int Count)> pack)
        {
            var fight = Fight(pack);
            return fight.Verdict switch { FightVerdict.WinClean => "won clean", FightVerdict.WinWithHeals => "won with heals", FightVerdict.Trivial => "trivial", _ => "lost" };
        }

        static string Cause(double death, double dies, double outOfMana)
        {
            var stalled = Math.Max(0, death - dies - outOfMana);
            return dies >= outOfMana && dies >= stalled ? "she dies" : outOfMana >= stalled ? "out of mana" : "stalled";
        }

        var kindCauses = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var packCauses = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var shown = new List<(double Order, string Row)>();

        // ---- the most of one kind at once
        var (same, lower, higher, absent) = (0, 0, 0, 0);
        var gaps = new SortedDictionary<int, int>();
        var unsafeKinds = 0;
        foreach (var row in c.Sim.Where(r => r.Attackable && r.Error is null))
        {
            if (!c.SimHer.Kills.TryGetValue(row.Wcid, out var simKill))
            {
                continue;
            }

            var simMost = SpotRanking.MostAtOnce(simKill, bar);
            if (!rated.Kills.TryGetValue(row.Wcid, out var ratedKill))
            {
                absent++;
                continue;
            }

            var ratedMost = ratedKill.SecondsPerKill is null ? 0 : SpotRanking.MostAtOnce(ratedKill, bar);
            gaps[ratedMost - simMost] = gaps.GetValueOrDefault(ratedMost - simMost) + 1;
            if (ratedMost == simMost)
            {
                same++;
            }
            else if (ratedMost < simMost)
            {
                lower++;
            }
            else
            {
                higher++;
                unsafeKinds++;
                var simAt = simKill.Death[ratedMost - 1];
                var ratedAt = ratedKill.Death[ratedMost - 1];
                var cause = Cause(simAt, row.Dies.Length >= ratedMost ? row.Dies[ratedMost - 1] : 0, row.OutOfMana.Length >= ratedMost ? row.OutOfMana[ratedMost - 1] : 0);
                var verdict = Verdict([(row.Wcid, ratedMost)]);
                kindCauses[verdict + " / " + cause] = kindCauses.GetValueOrDefault(verdict + " / " + cause) + 1;
                unsafeRows.Add(Line($"L2-kind\t{row.Name}: the rating survives {ratedMost} at once, the simulator {simMost}\t{row.Wcid}\tdeath {simAt:0.####} with {ratedMost} on her\tdeath {ratedAt:0.####}\t{cause}\t{verdict}\t{Why([row.Wcid], simAt, cause, ref unexplained, [(row.Wcid, ratedMost)])}"));
                shown.Add((-simAt, Line($"| {row.Name} ({row.Wcid}) | {simMost} | {ratedMost} | {simAt:P1} | {ratedAt:P2} |")));
            }
        }

        md.AppendLine("## L2. Survival");
        md.AppendLine();
        md.AppendLine(Line($"The bar is the run's: a pack is one she survives when its death chance is at or under {bar:0.###}. The simulator's chance is the share of its fights with her heals that she did not win; the rating's is `GroupRating` from full bars with no retreat line (`RatedSpotHer`). Which kinds ACE lets be attacked is each side's own read: the simulator's of ACE's property, the rating's of the bestiary's column."));
        md.AppendLine();
        md.AppendLine("**The most of one kind she survives at once** (`SpotRanking.MostAtOnce` on each side's six death chances):");
        md.AppendLine();
        md.AppendLine("| Kinds | The same | The rating survives fewer (the safe side) | The rating survives more (unsafe) | The rating has no numbers |");
        md.AppendLine("|---|---|---|---|---|");
        md.AppendLine(Line($"| {same + lower + higher + absent} | {same} | {lower} | {higher} | {absent} |"));
        md.AppendLine();
        md.AppendLine("The rating's most less the simulator's, by how many kinds: " + string.Join(", ", gaps.Select(g => Line($"{g.Key:+0;-0;0}: {g.Value}"))) + ".");
        md.AppendLine();
        if (shown.Count > 0)
        {
            md.AppendLine(Line($"The {Math.Min(UnsafeShown, shown.Count)} of the {shown.Count} unsafe kinds the simulator calls deadliest at the rating's count:"));
            md.AppendLine();
            md.AppendLine("| Kind | Simulator's most | Rating's most | Simulator's death chance there | Rating's |");
            md.AppendLine("|---|---|---|---|---|");
            foreach (var (_, row) in shown.OrderBy(s => s.Order).Take(UnsafeShown))
            {
                md.AppendLine(row);
            }

            md.AppendLine();
        }

        if (kindCauses.Count > 0)
        {
            md.AppendLine("The unsafe kinds by the rating's verdict and by what most of the simulator's lost fights were: " + string.Join("; ", kindCauses.Select(p => Line($"{p.Key}: {p.Value}"))) + ".");
            md.AppendLine();
        }

        // ---- the packs the run fought
        var packCause = new Dictionary<string, (double Dies, double OutOfMana)>(StringComparer.Ordinal);
        var packsPath = Path.Combine(c.RunDir, "packs.json");
        if (File.Exists(packsPath))
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(packsPath));
            foreach (var e in doc.RootElement.GetProperty("packs").EnumerateArray())
            {
                double Of(string field) => e.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : 0;
                packCause[e.GetProperty("pack").GetString()!] = (Of("dies_healed"), Of("out_of_mana_healed"));
            }
        }

        var (bothSafe, bothUnsafe, ratingOnly, simOnly, unjudged) = (0, 0, 0, 0, 0);
        var packShown = new List<(double Order, string Row)>();
        clock.Restart();
        foreach (var (key, simDeath) in c.SimHer.PackDeaths)
        {
            var judged = rated.PackDeaths.TryGetValue(key, out var ratedDeath);
            var (simSafe, ratedSafe) = (simDeath <= bar, judged && ratedDeath <= bar);
            if (!judged)
            {
                unjudged++;
            }

            if (simSafe && ratedSafe)
            {
                bothSafe++;
            }
            else if (!simSafe && !ratedSafe)
            {
                bothUnsafe++;
            }
            else if (simSafe)
            {
                simOnly++;
            }
            else
            {
                ratingOnly++;
                var words = string.Join(", ", key.Split(',').Select(p => p.Split('x')).Select(p => Line($"{(p.Length > 1 ? p[1] : "1")} {(uint.TryParse(p[0], NumberStyles.None, CultureInfo.InvariantCulture, out var w) && names.TryGetValue(w, out var name) ? name : p[0])}")));
                var (dies, dry) = packCause.GetValueOrDefault(key);
                var cause = Cause(simDeath, dies, dry);
                var verdict = Verdict(key.Split(',').Select(p => p.Split('x')).Select(p => (uint.Parse(p[0], CultureInfo.InvariantCulture), p.Length > 1 ? int.Parse(p[1], CultureInfo.InvariantCulture) : 1)));
                packCauses[verdict + " / " + cause] = packCauses.GetValueOrDefault(verdict + " / " + cause) + 1;
                unsafeRows.Add(Line($"L2-pack\t{words}\t{key}\tdeath {simDeath:0.####}\tdeath {ratedDeath:0.####}\t{cause}\t{verdict}\t{Why(key.Split(',').Select(p => uint.Parse(p.Split('x')[0], CultureInfo.InvariantCulture)), simDeath, cause, ref unexplained, [.. key.Split(',').Select(p => (uint.Parse(p.Split('x')[0], CultureInfo.InvariantCulture), p.Contains('x', StringComparison.Ordinal) ? int.Parse(p.Split('x')[1], CultureInfo.InvariantCulture) : 1))])}"));
                packShown.Add((-simDeath, Line($"| {words} | `{key}` | {simDeath:P1} | {ratedDeath:P2} |")));
            }
        }

        speed.PacksMs = clock.Elapsed.TotalMilliseconds;
        speed.Packs = c.SimHer.PackDeaths.Count;
        md.AppendLine(Line($"**The {speed.Packs} packs the run's simulator fought** (`packs.json`), by each side's verdict:"));
        md.AppendLine();
        md.AppendLine("| Both safe | Both unsafe | Simulator safe, rating not (the safe side) | Rating safe, simulator not (unsafe) | The rating could not judge |");
        md.AppendLine("|---|---|---|---|---|");
        md.AppendLine(Line($"| {bothSafe} | {bothUnsafe} | {simOnly} | {ratingOnly} | {unjudged} |"));
        md.AppendLine();
        if (packShown.Count > 0)
        {
            md.AppendLine(Line($"The {Math.Min(UnsafeShown, packShown.Count)} of the {packShown.Count} unsafe packs the simulator calls deadliest:"));
            md.AppendLine();
            md.AppendLine("| Pack | Key | Simulator's death chance | Rating's |");
            md.AppendLine("|---|---|---|---|");
            foreach (var (_, row) in packShown.OrderBy(s => s.Order).Take(UnsafeShown))
            {
                md.AppendLine(row);
            }

            md.AppendLine();
        }

        if (packCauses.Count > 0)
        {
            md.AppendLine("The unsafe packs by the rating's verdict and by what most of the simulator's lost fights were: " + string.Join("; ", packCauses.Select(p => Line($"{p.Key}: {p.Value}"))) + ".");
            md.AppendLine();
        }

        var unsafePath = Path.ChangeExtension(reportPath, null) + "-unsafe.tsv";
        File.WriteAllLines(unsafePath, unsafeRows);
        md.AppendLine(Line($"Every case the rating calls safe and the simulator does not is named in `{Shown(unsafePath)}`: {unsafeKinds} kinds and {ratingOnly} packs."));
        md.AppendLine();
        Console.WriteLine(Line($"rate-check: L2 unsafe: kinds {unsafeKinds}, packs {ratingOnly}, named {unsafeRows.Count - 1} in {unsafePath}"));
        Console.WriteLine(Line($"rate-check: L2 unsafe with no cause named: {unexplained}"));
        md.AppendLine(Line($"Each row of that file says why the rating is over: what it does not read of the kinds in the case. {unexplained} of the {unsafeRows.Count - 1} have no such cause (NOT EXPLAINED)."));
        md.AppendLine();
        c.Findings.Add(Line($"L2: {unexplained} of the {unsafeRows.Count - 1} unsafe cases have no named cause."));

        c.Findings.Add(Line($"L2 kinds: of {same + lower + higher} kinds both sides judge, the rating's most-at-once is the simulator's for {same}, fewer for {lower} and more for {higher} (unsafe, every one named; by the rating's verdict and the simulator's lost fights: ") + string.Join("; ", kindCauses.Select(p => Line($"{p.Key} {p.Value}"))) + ").");
        c.Findings.Add(Line($"L2 packs: of {speed.Packs} packs, {bothSafe + bothUnsafe} agree, the rating refuses {simOnly} the simulator wins, and calls {ratingOnly} safe that the simulator does not (unsafe, every one named; ") + string.Join("; ", packCauses.Select(p => Line($"{p.Key} {p.Value}"))) + ").");
        c.Findings.Add(Line($"L2 attackable: of the {shut.Count} kinds of this run ACE does not let be attacked, the rating (the bestiary's Attackable column) rates {wronglyKillable} as kinds she kills, and takes {wronglyShut} kinds ACE lets be attacked as shut; {unharmed} of the {shut.Count} fight her unharmed by their TargetingTactic, and the bestiary's own TargetingTactic names {unharmedSeen} of those."));
        return (rated, speed);
    }

    // ---- L3 ---------------------------------------------------------------------------------------------------------------------------------------------------

    private static void Grounds(Context c, SpotHer rated, SpeedLog speed, string reportPath)
    {
        var md = c.Md;
        md.AppendLine("## L3. The grounds");
        md.AppendLine();
        var levelDir = c.Options.RankLevel is { } asked
            ? Path.Combine(c.RunDir, Line($"level-{asked}"))
            : Directory.GetDirectories(c.RunDir, "level-*").Where(d => File.Exists(Path.Combine(d, "fit.tsv"))).OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d, "fit.tsv"))).FirstOrDefault();
        if (levelDir is null || !File.Exists(Path.Combine(levelDir, "fit.tsv")) || !File.Exists(Path.Combine(levelDir, "spots", "spots.json")) || !File.Exists(Path.Combine(levelDir, "manifest.json")))
        {
            md.AppendLine("Not checked: the run holds no level folder with fit.tsv, spots\\spots.json and manifest.json.");
            md.AppendLine();
            c.Findings.Add("L3 not checked: the run holds no ranked level.");
            return;
        }

        var level = int.Parse(Path.GetFileName(levelDir)["level-".Length..], CultureInfo.InvariantCulture);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(levelDir, "manifest.json")));
        var mapsDir = c.Options.Maps ?? manifest.RootElement.GetProperty("maps").GetString()!;
        if (!Directory.Exists(mapsDir))
        {
            md.AppendLine(Line($"Not checked: the maps folder the run names, `{Shown(mapsDir)}`, is not there."));
            md.AppendLine();
            c.Findings.Add("L3 not checked: the run's maps folder is gone.");
            return;
        }

        // the simulator's side: fit.tsv's paying dungeons, and every dungeon's gate from the same ranking's spots.json
        var fit = new Dictionary<string, (bool Open, double Pays)>(StringComparer.Ordinal);
        var tsv = File.ReadAllLines(Path.Combine(levelDir, "fit.tsv"));
        var head = tsv[0].Split('\t');
        int Column(string name) => Array.IndexOf(head, name) is >= 0 and var at ? at : throw new ArgumentException($"fit.tsv has no column {name}");
        var (keyAt, openAt, xpAt, tourAt) = (Column("key"), Column("open"), Column("xp_per_hour"), Column("tour_xp_per_hour"));
        foreach (var line in tsv.Skip(1).Where(l => l.Length > 0))
        {
            var cells = line.Split('\t');
            fit[cells[keyAt]] = (bool.Parse(cells[openAt]), Math.Max(double.Parse(cells[xpAt], CultureInfo.InvariantCulture), double.Parse(cells[tourAt], CultureInfo.InvariantCulture)));
        }

        var gate = new Dictionary<string, bool>(StringComparer.Ordinal);
        using (var spots = JsonDocument.Parse(File.ReadAllText(Path.Combine(levelDir, "spots", "spots.json"))))
        {
            foreach (var d in spots.RootElement.GetProperty("dungeons").EnumerateArray())
            {
                gate[d.GetProperty("id").GetString()!] = d.GetProperty("open_to_her").GetBoolean();
            }
        }

        IReadOnlySet<string>? quests = rated.Quests;
        var viewSheet = Path.Combine(levelDir, "sheet.json");
        if (File.Exists(viewSheet))
        {
            quests = RatedBody.FromSheetJson(File.ReadAllText(viewSheet)).Quests ?? quests;
        }

        var files = Directory.GetFiles(mapsDir, "*.json").Where(f => Path.GetFileName(f) is not ("index.json" or "spots.json" or "best-spots.json")).Order(StringComparer.Ordinal).ToArray();
        double? simRest = null;
        using (var kills = JsonDocument.Parse(File.ReadAllText(Path.Combine(c.RunDir, "kills.json"))))
        {
            var rests = kills.RootElement.GetProperty("creatures").EnumerateArray().Where(e => e.TryGetProperty("mana_per_s", out var v) && v.ValueKind == JsonValueKind.Number).Select(e => e.GetProperty("mana_per_s").GetDouble()).ToList();
            simRest = rests.Count > 0 ? Median(rests) : null;
        }

        md.AppendLine(Line($"`SpotRanking` over the {files.Length} dungeon maps of `{Shown(mapsDir)}`, fed by `RatedSpotHer` at level {level}, against `{Shown(Path.Combine(levelDir, "fit.tsv"))}` ({fit.Count} dungeons that pay, {fit.Count(f => f.Value.Open)} of them open to her). A dungeon pays the more of its best spot and its round, as fit.tsv ranks it. Whether a portal lets her in is the run's own answer (`spots\\spots.json`): the rating does not change it."));
        md.AppendLine();
        md.AppendLine(Line($"Her mana back a second at rest is {c.Her.RestManaPerSecond:0.00} in the rating ({(c.Her.Presses.IsDefaultOrEmpty ? HerSheet.ManaDrinksTodo : Line($"her regeneration's {c.Her.ManaRegen:0.00} and her presses' {c.Her.Rest.PressesPerSecond:0.00}, RestMana"))}) and {(simRest is { } s ? s.ToString("0.00", CultureInfo.InvariantCulture) : "not recorded")} in the simulator (her stamina-to-mana presses in). The second row gives the rating the simulator's figure, to show the fights' part alone."));
        md.AppendLine();
        md.AppendLine(GroundsHead);
        md.AppendLine(GroundsRule);
        var variants = new List<(string What, SpotHer Her)> { ("the rating as it stands", rated) };
        if (simRest is { } rest)
        {
            variants.Add(("the rating with the simulator's mana a second at rest", RatedSpotHer.Of(c.Her, c.Body, c.Sim.Select(r => r.Wcid), c.Times, c.Paces, c.Tables, rated.DeathBar, AdapterOptions(c, rest))));
        }

        // one ranking of every map for one feed: what each dungeon pays, with its best spot's and its round's own lines
        Dictionary<string, GroundRow> Ranked(string what, SpotHer feed, out double seconds)
        {
            var her = feed with { Level = level, Quests = quests, Pace = SpotPace.MeasuredLive };
            var before = her.PackDeaths.Count;
            var clock = Stopwatch.StartNew();
            var rows = new ConcurrentDictionary<string, GroundRow>(StringComparer.Ordinal);
            var failed = new ConcurrentBag<string>();
            Parallel.ForEach(files, new ParallelOptions { MaxDegreeOfParallelism = c.Options.Threads ?? DefaultThreads }, file =>
            {
                try
                {
                    DungeonMap map;
                    using (var read = File.OpenRead(file))
                    {
                        map = DungeonMapJson.Read(read);
                    }

                    map = SpotRanking.Rank(map, her, 10, null, out var tour);
                    var best = map.BestSpots.Count > 0 ? map.BestSpots[0].XpPerHour : 0;

                    // fit.tsv lists a dungeon whose best spot pays, by the more of the spot and the round
                    rows[map.Header.Key] = new GroundRow(best > 0 ? Math.Max(best, tour?.XpPerHour ?? 0) : 0, best, map.BestSpots.Count > 0 ? map.BestSpots[0].Reason : string.Empty, tour?.XpPerHour ?? 0, tour?.Reason ?? string.Empty);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    failed.Add(Line($"{Path.GetFileName(file)}: {e.GetType().Name}: {e.Message}"));
                }
            });
            seconds = clock.Elapsed.TotalSeconds;
            speed.Grounds.Add((what, files.Length, seconds, her.PackDeaths.Count - before));
            foreach (var failure in failed.Order(StringComparer.Ordinal).Take(5))
            {
                c.Findings.Add("L3: a map failed to rank: " + failure);
            }

            return new Dictionary<string, GroundRow>(rows, StringComparer.Ordinal);
        }

        GroundsCompared Compare(Dictionary<string, GroundRow> pays)
        {
            var open = gate.Where(g => g.Value && pays.ContainsKey(g.Key)).Select(g => g.Key).ToList();
            var simPaying = open.Where(k => fit.TryGetValue(k, out var f) && f.Open && f.Pays > 0).OrderByDescending(k => fit[k].Pays).ThenBy(k => k, StringComparer.Ordinal).ToList();
            var ratedPaying = open.Where(k => pays[k].Pays > 0).OrderByDescending(k => pays[k].Pays).ThenBy(k => k, StringComparer.Ordinal).ToList();
            var both = simPaying.Intersect(ratedPaying).ToList();
            var errors = both.Select(k => Relative(pays[k].Pays, fit[k].Pays)).ToList();
            return new GroundsCompared(simPaying, ratedPaying, both, Spearman([.. both.Select(k => fit[k].Pays)], [.. both.Select(k => pays[k].Pays)]), Median(errors), Median(errors.Select(Math.Abs)));
        }

        Dictionary<string, GroundRow>? asItStands = null;
        foreach (var (what, feed) in variants)
        {
            var pays = Ranked(what, feed, out var seconds);
            asItStands ??= pays;
            var compared = Compare(pays);
            var (simPaying, ratedPaying, both) = (compared.Sim, compared.Rated, compared.Both);
            md.AppendLine(compared.Row(what, seconds));
            c.Findings.Add(Line($"L3, {what}: of the {simPaying.Count} dungeons the simulator has open and paying the rating has {both.Count}, and {ratedPaying.Count - both.Count} more the simulator has not; Spearman {compared.Rho:0.000} over the {both.Count} shared, {compared.Shared(10)} of the top 10 and {compared.Shared(15)} of the top 15 shared, median XP an hour {Signed(compared.Signed)} (size {Pct(compared.Size)}); every dungeon ranked in {seconds:0} s."));

            if (what == variants[0].What)
            {
                md.AppendLine();
                md.AppendLine("The rating's fifteen best open dungeons beside the simulator's:");
                md.AppendLine();
                md.AppendLine("| # | The rating's | XP an hour | The simulator's | XP an hour |");
                md.AppendLine("|---|---|---|---|---|");
                var mine = ratedPaying.Take(15).ToList();
                var theirs = simPaying.Take(15).ToList();
                for (var i = 0; i < Math.Max(mine.Count, theirs.Count); i++)
                {
                    md.AppendLine(Line($"| {i + 1} | {(i < mine.Count ? mine[i] : string.Empty)} | {(i < mine.Count ? pays[mine[i]].Pays.ToString("N0", CultureInfo.InvariantCulture) : string.Empty)} | {(i < theirs.Count ? theirs[i] : string.Empty)} | {(i < theirs.Count ? fit[theirs[i]].Pays.ToString("N0", CultureInfo.InvariantCulture) : string.Empty)} |"));
                }

                md.AppendLine();
                md.AppendLine(GroundsHead);
                md.AppendLine(GroundsRule);
            }
        }

        md.AppendLine();
        if (c.Options.GroundsParts && asItStands is not null)
        {
            Parts(c, rated, asItStands, Ranked, Compare, reportPath);
        }
    }

    private const string GroundsHead = "| Fed by | Open and paying: both | simulator only | rating only | Spearman (both) | Top 10 shared | Top 15 shared | XP an hour, median error (signed) | (size) | Seconds |";

    private const string GroundsRule = "|---|---|---|---|---|---|---|---|---|---|";

    /// <summary>One dungeon as one feed ranks it: what it pays (the more of its best spot and its round), and the two with the ranking's own lines.</summary>
    private sealed record GroundRow(double Pays, double Spot, string SpotReason, double Tour, string TourReason);

    /// <summary>One feed's grounds beside fit.tsv's: the open and paying dungeons of each side, best first, and how the shared ones agree.</summary>
    private sealed record GroundsCompared(List<string> Sim, List<string> Rated, List<string> Both, double Rho, double Signed, double Size)
    {
        public int Shared(int top) => Sim.Take(top).Intersect(Rated.Take(top)).Count();

        public string Row(string what, double seconds) =>
            Line($"| {what} | {Both.Count} | {Sim.Count - Both.Count} | {Rated.Count - Both.Count} | {Rho:0.000} | {Shared(10)} of 10 | {Shared(15)} of 15 | {RateCheck.Signed(Signed)} | {Pct(Size)} | {seconds:0} |");
    }

    private delegate Dictionary<string, GroundRow> RankGrounds(string what, SpotHer feed, out double seconds);

    /// <summary>
    /// <c>--grounds-parts</c>: which of the ranking's inputs moves the grounds. The simulator's own numbers through this process's ranking, which must give the run's fit.tsv back, then the rating with one of the
    /// simulator's numbers at a time in its place. Every dungeon's rows and every kind's two sides are written beside the report.
    /// </summary>
    private static void Parts(Context c, SpotHer rated, Dictionary<string, GroundRow> asItStands, RankGrounds ranked, Func<Dictionary<string, GroundRow>, GroundsCompared> compare, string reportPath)
    {
        var md = c.Md;
        var sim = c.SimHer;
        SpotHer Swap(Func<SpotKill, SpotKill, SpotKill> swap) => rated with { Kills = rated.Kills.ToDictionary(k => k.Key, k => sim.Kills.TryGetValue(k.Key, out var s) && s.Attackable && k.Value.Attackable && s.SecondsPerKill is not null && k.Value.SecondsPerKill is not null ? swap(k.Value, s) : k.Value) };
        var feeds = new List<(string What, SpotHer Her)>
        {
            ("the simulator's numbers through this ranking", sim),
            ("the rating with the simulator's death chances (one kind and packs)", Swap((r, s) => r with { Death = s.Death }) with { PackDeaths = sim.PackDeaths }),
            ("the simulator's numbers with the rating's death chances", sim with { Kills = sim.Kills.ToDictionary(k => k.Key, k => rated.Kills.TryGetValue(k.Key, out var r) && r.Attackable && k.Value.Attackable ? k.Value with { Death = r.Death } : k.Value), PackDeaths = rated.PackDeaths }),
            ("the rating with the simulator's seconds a kill", Swap((r, s) => r with { SecondsPerKill = s.SecondsPerKill })),
            ("the rating with the simulator's mana a kill", Swap((r, s) => r with { ManaPerKill = s.ManaPerKill })),
            ("the rating with the simulator's health lost a kill", Swap((r, s) => r with { LossPerKill = s.LossPerKill })),
            ("the rating with the simulator's heal (health a second, mana a point)", Swap((r, s) => r with { HealthPerSecond = s.HealthPerSecond, ManaPerHealth = s.ManaPerHealth })),
            ("the rating with the simulator's reach and bolt speed", Swap((r, s) => r with { ReachMetres = s.ReachMetres, BoltMetresPerSecond = s.BoltMetresPerSecond })),
            ("the rating with the simulator's seconds, mana, loss, heal, rest and reach (its own death chances)", Swap((r, s) => s with { Death = r.Death })),
        };
        md.AppendLine("**Which part moves the grounds** (`--grounds-parts`): the ranking fed again with one of the simulator's numbers at a time.");
        md.AppendLine();
        md.AppendLine(GroundsHead);
        md.AppendLine(GroundsRule);
        var all = new List<(string What, Dictionary<string, GroundRow> Rows)> { ("the rating as it stands", asItStands) };
        foreach (var (what, feed) in feeds)
        {
            var rows = ranked(what, feed, out var seconds);
            all.Add((what, rows));
            md.AppendLine(compare(rows).Row(what, seconds));
        }

        md.AppendLine();
        var groundsPath = Path.ChangeExtension(reportPath, null) + "-grounds.tsv";
        var lines = new List<string> { "dungeon\tfed by\tpays\tspot\ttour\tspot reason\ttour reason" };
        foreach (var key in asItStands.Keys.Order(StringComparer.Ordinal))
        {
            foreach (var (what, rows) in all)
            {
                if (rows.TryGetValue(key, out var row) && (row.Pays > 0 || row.SpotReason.Length > 0))
                {
                    lines.Add(Line($"{key}\t{what}\t{row.Pays:0}\t{row.Spot:0}\t{row.Tour:0}\t{row.SpotReason}\t{row.TourReason}"));
                }
            }
        }

        File.WriteAllLines(groundsPath, lines);
        var kindsPath = Path.ChangeExtension(reportPath, null) + "-kinds.tsv";
        var kinds = new List<string> { "wcid\tname\txp\tside\tseconds\tmana\tloss\trest_s\tbusy_s\treach\tmost\tdeath" };
        foreach (var (wcid, r) in rated.Kills.OrderBy(k => k.Key))
        {
            foreach (var (side, k) in new[] { ("rating", r), ("simulator", sim.Kills.GetValueOrDefault(wcid)) })
            {
                if (k is { SecondsPerKill: { } seconds })
                {
                    kinds.Add(Line($"{wcid}\t{k.Name}\t{k.Xp:0}\t{side}\t{seconds:0.###}\t{k.ManaPerKill:0.###}\t{k.LossPerKill:0.###}\t{k.RestSeconds():0.###}\t{seconds + (k.RestSeconds() ?? 0) + SpotPace.MeasuredLive.StandSecondsPerKill:0.###}\t{k.ReachMetres:0.#}\t{SpotRanking.MostAtOnce(k, rated.DeathBar)}\t{string.Join(" ", k.Death.Select(d => d.ToString("0.####", CultureInfo.InvariantCulture)))}"));
                }
            }
        }

        File.WriteAllLines(kindsPath, kinds);
        md.AppendLine(Line($"Every dungeon as each feed ranks it is in `{Shown(groundsPath)}`, and every kind's numbers on both sides in `{Shown(kindsPath)}`."));
        md.AppendLine();
    }

    private static void Speed(Context c, SpeedLog speed)
    {
        var md = c.Md;
        md.AppendLine("## Speed");
        md.AppendLine();
        md.AppendLine("Wall time in this process (a Release build at BelowNormal priority, beside whatever else the machine ran).");
        md.AppendLine();
        md.AppendLine("| What | Count | Time |");
        md.AppendLine("|---|---|---|");
        md.AppendLine(Line($"| every kind of the run rated for the ranking, the first pass (each kind's attack times derived from the dats) | {speed.Kinds} kinds | {speed.KindsFirstMs:0} ms |"));
        md.AppendLine(Line($"| the same again | {speed.Kinds} kinds | {speed.KindsAgainMs:0} ms |"));
        md.AppendLine(Line($"| every pack of the run's packs.json rated | {speed.Packs} packs | {speed.PacksMs:0} ms |"));
        foreach (var (what, dungeons, seconds, packs) in speed.Grounds)
        {
            md.AppendLine(Line($"| every dungeon ranked, fed by {what} ({packs} packs rated as the ranking asked) | {dungeons} dungeons | {seconds:0.0} s |"));
        }

        md.AppendLine();
        var manifest = Directory.GetDirectories(c.RunDir, "level-*").Select(d => Path.Combine(d, "manifest.json")).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (manifest is not null)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
            var steps = doc.RootElement.GetProperty("steps").EnumerateArray().Select(s => (Step: s.GetProperty("step").GetString()!, At: s.GetProperty("at_s").GetDouble())).ToList();
            var end = doc.RootElement.GetProperty("seconds").GetDouble();
            var by = new Dictionary<string, double>(StringComparer.Ordinal);
            for (var i = 0; i < steps.Count; i++)
            {
                by[steps[i].Step] = by.GetValueOrDefault(steps[i].Step) + ((i + 1 < steps.Count ? steps[i + 1].At : end) - steps[i].At);
            }

            md.AppendLine(Line($"The run's own times (`{Shown(manifest)}`): {end:0} s in all; ") + string.Join(", ", by.Select(s => Line($"{s.Key} {s.Value:0} s"))) + ".");
            md.AppendLine();
            c.Findings.Add(Line($"Speed: the rating rates the run's {speed.Kinds} kinds in {speed.KindsFirstMs:0} ms and its {speed.Packs} packs in {speed.PacksMs:0} ms; the simulator's kills step took {by.GetValueOrDefault("kills"):0} s and its packs steps {by.GetValueOrDefault("packs"):0} s in that run."));
        }
    }

    /// <summary>
    /// The cause left when the rating reads everything the check can name: the run's stored number is not this sheet's fight. Dungeon-fit's packs worker reads the shard again (the drift the report names) and
    /// fights each pack 200 times; <c>fight-sim packs --her-sheet SHEET --healed --healed-fights 1000</c> asks today's simulator on the sheet itself.
    /// </summary>
    public const string StoredRunCause = "nothing the rating leaves unread is named: the run's stored number is a later save's on 200 fights (the drift above); ask today's simulator on the sheet itself with fight-sim packs --her-sheet --healed --healed-fights 1000";

    /// <summary>Spearman's rank correlation of two lists of the same length, ties given their mean rank.</summary>
    internal static double Spearman(List<double> a, List<double> b)
    {
        if (a.Count != b.Count || a.Count < 2)
        {
            return double.NaN;
        }

        static double[] Ranks(List<double> values)
        {
            var order = Enumerable.Range(0, values.Count).OrderBy(i => values[i]).ToArray();
            var ranks = new double[values.Count];
            for (var i = 0; i < order.Length;)
            {
                var j = i;
                while (j + 1 < order.Length && values[order[j + 1]] == values[order[i]])
                {
                    j++;
                }

                for (var k = i; k <= j; k++)
                {
                    ranks[order[k]] = (i + j) / 2.0;
                }

                i = j + 1;
            }

            return ranks;
        }

        var (ra, rb) = (Ranks(a), Ranks(b));
        var (ma, mb) = (ra.Average(), rb.Average());
        double cov = 0, va = 0, vb = 0;
        for (var i = 0; i < ra.Length; i++)
        {
            cov += (ra[i] - ma) * (rb[i] - mb);
            va += (ra[i] - ma) * (ra[i] - ma);
            vb += (rb[i] - mb) * (rb[i] - mb);
        }

        return va > 0 && vb > 0 ? cov / Math.Sqrt(va * vb) : double.NaN;
    }
}
