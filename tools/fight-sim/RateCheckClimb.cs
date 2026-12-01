using System.Globalization;
using System.Text;
using System.Text.Json;
using ACE.Common;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Dat;

using ClientBestiary = Lifestone.Client.Session.Creatures.Bestiary;

namespace Lifestone.FightSim;

/// <summary>
/// Two reads of the climbs' logs (docs/rating.md, "The trivial cutoff's history" and "Accuracy", L4), each on the sheet nearest her level then:
/// <c>trivial-history</c>, the walks' fights and the owner's table of cutoffs; <c>climb-check</c>, the hunting grounds' kills against the rating and the simulator's <c>kills.json</c>.
/// Neither asks ACE anything: the rating is the client's, and the simulator's numbers are the ones a dungeon-fit run already wrote.
/// </summary>
internal static class RateCheckClimb
{
    private sealed record SheetRef(string Path, string Character, int Level, DateTime Written, string? KillsPath)
    {
        /// <summary>The sheet in a table's cell: its level and the folder or file that holds it.</summary>
        public string Shown => Line($"{Level} ({(System.IO.Path.GetFileName(Path) == "sheet.json" ? System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(Path)) : System.IO.Path.GetFileName(Path))})");
    }

    /// <summary>A sheet this many levels or fewer from her level then is a near one: the table is shown again for those fights alone. A bound on the reading, not a game number.</summary>
    private const int NearLevels = 2;

    private sealed record SimKill(double Seconds, double? Loss);

    /// <summary>The field of a sheet file that holds the rows she was restored from.</summary>
    private const string SaveField = "\"save\": {";

    /// <summary>The sheets on hand, read when first asked for.</summary>
    private sealed class Sheets
    {
        private readonly List<SheetRef> _index = [];
        private readonly Dictionary<string, HerSheet> _hers = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<uint, SimKill>> _sims = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<(string, uint), Incoming> _incoming = [];
        private readonly DatSet _dats;

        public Sheets(IEnumerable<string> roots, DatSet dats)
        {
            _dats = dats;
            Times = CreatureAttackTimes.For(dats);
            Paces = CreaturePaces.For(dats);
            foreach (var root in roots)
            {
                IEnumerable<string> files = Directory.Exists(root) ? Directory.EnumerateFiles(root, "*sheet.json", SearchOption.AllDirectories) : new[] { root }.Where(File.Exists);
                foreach (var file in files)
                {
                    // a build grown in memory (dungeon-fit's build-* runs) is no character that played; a run's level-N folder holds a copy of its sheet
                    if (Path.GetRelativePath(root, file).Split(Path.DirectorySeparatorChar).Any(part => part.StartsWith("build-", StringComparison.OrdinalIgnoreCase) || part.StartsWith("level-", StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    try
                    {
                        var text = File.ReadAllText(file);
                        if (!text.Contains(SaveField, StringComparison.Ordinal))
                        {
                            NoSave++; // HerSheetFile.NoSaveTodo: her armour, her caster and her untrained defences are not in it
                            continue;
                        }

                        var body = RatedBody.FromSheetJson(text);
                        var folder = Path.GetDirectoryName(file)!;
                        var kills = Path.Combine(folder, "kills.json");
                        var run = Path.Combine(folder, "run.json");

                        var simulated = File.Exists(kills) && File.Exists(run) && Simulated(run);
                        _index.Add(new SheetRef(file, body.Character, body.Level, File.GetLastWriteTimeUtc(file), simulated ? kills : null));
                    }
                    catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
                    {
                        Console.Error.WriteLine($"sheet {file} is not read: {e.Message}");
                    }
                }
            }
        }

        /// <summary>A run whose model is the rating wrote its kills.json from the rating: it is no simulator's file.</summary>
        private static bool Simulated(string runJson)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(runJson));
            return doc.RootElement.TryGetProperty("model", out var model) && model.GetString() != "rating";
        }

        public CreatureAttackTimes Times { get; }

        public CreaturePaces Paces { get; }

        public int Count => _index.Count;

        /// <summary>The sheets left out for recording no save.</summary>
        public int NoSave { get; private set; }

        public string LeftOut => NoSave == 0 ? string.Empty : Line($" {NoSave} sheet files written before fight-sim kept her save were left out: the rating reads her armour, her caster and her untrained defences from the save (`{HerSheetFile.NoSaveTodo[..HerSheetFile.NoSaveTodo.IndexOf(':')]}`).");

        /// <summary>The sheet of <paramref name="character"/> nearest <paramref name="level"/>; among those, one with a simulator's kills when asked, then the one written nearest <paramref name="at"/>.</summary>
        public SheetRef? Nearest(string character, int level, DateTime at, bool preferKills) =>
            _index.Where(s => string.Equals(s.Character, character, StringComparison.OrdinalIgnoreCase))
                .OrderBy(s => Math.Abs(s.Level - level))
                .ThenBy(s => preferKills && s.KillsPath is null ? 1 : 0)
                .ThenBy(s => Math.Abs((s.Written - at).TotalSeconds))
                .FirstOrDefault();

        public HerSheet Her(SheetRef sheet) => _hers.TryGetValue(sheet.Path, out var her) ? her : _hers[sheet.Path] = RateCheck.ReadSheet(sheet.Path, _dats).Her;

        public Incoming Incoming(SheetRef sheet, CreatureCapabilities kind) =>
            _incoming.TryGetValue((sheet.Path, kind.Wcid), out var incoming) ? incoming : _incoming[(sheet.Path, kind.Wcid)] = Lifestone.Client.Session.Rating.Incoming.Of(Her(sheet), kind, Times, Paces);

        /// <summary>The simulator's rows of the sheet's own run, by weenie class; empty when the run holds none.</summary>
        public Dictionary<uint, SimKill> Sim(SheetRef sheet)
        {
            if (sheet.KillsPath is not { } path)
            {
                return [];
            }

            if (_sims.TryGetValue(path, out var rows))
            {
                return rows;
            }

            rows = [];
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            foreach (var e in doc.RootElement.GetProperty("creatures").EnumerateArray())
            {
                if (e.TryGetProperty("seconds_per_kill", out var s) && s.ValueKind == JsonValueKind.Number)
                {
                    rows[e.GetProperty("wcid").GetUInt32()] = new SimKill(s.GetDouble(), e.TryGetProperty("loss_per_kill", out var l) && l.ValueKind == JsonValueKind.Number ? l.GetDouble() : null);
                }
            }

            return _sims[path] = rows;
        }
    }

    private sealed record Source(string Path, string Name, WalkLog Log);

    private static readonly ILookup<string, CreatureCapabilities> ByName = ClientBestiary.All.ToLookup(k => k.Identity.Name, StringComparer.Ordinal);

    private static readonly Dictionary<uint, CreatureCapabilities> ByWcid = ClientBestiary.All.ToDictionary(k => k.Wcid);

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private static string Pct(double share) => double.IsFinite(share) ? share.ToString("0.0 %", CultureInfo.InvariantCulture) : "not known";

    private static IEnumerable<string> Lines(string path)
    {
        // a climb under way holds its log open for writing
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    /// <summary>A path with <c>*</c> in its folder or file names, as the files it names.</summary>
    private static IEnumerable<string> Expand(string pattern)
    {
        var parts = Path.GetFullPath(pattern).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        List<string> found = [parts[0] + Path.DirectorySeparatorChar];
        for (var i = 1; i < parts.Length; i++)
        {
            var (part, last) = (parts[i], i == parts.Length - 1);
            var next = new List<string>();
            foreach (var dir in found.Where(Directory.Exists))
            {
                if (!part.Contains('*'))
                {
                    next.Add(Path.Combine(dir, part));
                }
                else
                {
                    next.AddRange(last ? Directory.EnumerateFiles(dir, part) : Directory.EnumerateDirectories(dir, part));
                }
            }

            found = next;
        }

        return found.Where(File.Exists).Order(StringComparer.OrdinalIgnoreCase);
    }

    private static (List<Source> Logs, Sheets Sheets) Read(Options options)
    {
        var root = RateCheck.MainCheckout();
        var patterns = options.ClimbLogs?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? [Path.Combine(root, "cache", "m6", "sprint", "run-fresh-*", "step3-levelup.log"), Path.Combine(root, "cache", "dora", "*", "game-logs", "lifestone.log")];
        var sheetRoots = options.Sheets?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(Path.GetFullPath)
            ?? [Path.Combine(root, "cache", "dungeon-fit", "runs"), Path.Combine(root, "cache", "rating")];
        var sheets = new Sheets(sheetRoots, DatSet.Open(ConfigManager.Config.Server.DatFilesDirectory));
        var logs = new List<Source>();
        foreach (var path in patterns.SelectMany(Expand).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"reading {path}...");
            var folder = new DirectoryInfo(Path.GetDirectoryName(path)!);
            var name = folder.Name == "game-logs" && folder.Parent is { } run ? run.Name : folder.Name;
            logs.Add(new Source(path, name, WalkLogReader.Parse(Lines(path))));
        }

        if (logs.Count == 0 || sheets.Count == 0)
        {
            throw new ArgumentException($"{options.Command}: {logs.Count} log(s) and {sheets.Count} sheet(s) found: pass --climb-logs FILE,FILE (a * in a name is allowed) and --sheets DIR,FILE");
        }

        return (logs, sheets);
    }

    private static string ReportPath(Options options, string stem, DateTime utc)
    {
        var path = options.Report ?? Path.Combine(RateCheck.MainCheckout(), "cache", "rating", string.Create(CultureInfo.InvariantCulture, $"{stem}-{utc:yyyyMMddTHHmmssZ}.md"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    /// <summary>The kinds a name of the log may be: the class a line named for that creature, else the classes the log names for the name, else the bestiary's of that name.</summary>
    private static List<CreatureCapabilities> KindsOf(WalkLog log, string name, uint wcid)
    {
        if (wcid != 0 && ByWcid.TryGetValue(wcid, out var one))
        {
            return [one];
        }

        var named = log.Classes.TryGetValue(name, out var classes) ? classes.Where(ByWcid.ContainsKey).Select(c => ByWcid[c]).ToList() : [];
        return named.Count > 0 ? named : [.. ByName[name].OrderBy(k => k.Wcid)];
    }

    // ---- the trivial cutoff's history ---------------------------------------------------------------------------------------------------------------------------

    /// <param name="RatedShare">The walk's judge (<c>Trivial.OnWalk</c>): the walk's damage and the fight at its goal with what is still on her.</param>
    /// <param name="WalkShare">The walk's damage alone: the rule before the owner's ruling of 2026-11-30.</param>
    /// <param name="Arriving">The creatures still on her when she arrives.</param>
    /// <param name="GoalFight">The fight at the goal in words; empty when nothing arrives with her.</param>
    /// <param name="GoalLost">True when that fight is not won: never trivial, whatever the share.</param>
    private sealed record Judged(
        Source Source,
        WalkFight Fight,
        SheetRef? Sheet,
        double Speed,
        double SecondsLeft,
        string LeftFrom,
        double RatedShare,
        double RatedDamage,
        string? Unrated,
        double WalkShare = double.NaN,
        int Arriving = 0,
        string GoalFight = "",
        bool GoalLost = false)
    {
        public double LiveShare => Fight.HealthMax > 0 ? Fight.DamageTaken / (double)Fight.HealthMax : double.NaN;

        public string Creatures => Fight.Creatures.Count == 0 ? "none named" : string.Join(", ", Fight.Creatures.Select(c => Line($"{c.Count} {c.Name}{(c.Wcid != 0 ? Line($" ({c.Wcid})") : string.Empty)}")));

        public string Name => Line($"{Source.Name} {Fight.At:yyyy-MM-dd HH:mm:ss} {Fight.Station}, fight-back {Fight.Number} on the {Fight.Leg} leg to {Fight.Walk}, {(double.IsFinite(SecondsLeft) ? Line($"{SecondsLeft:0.0} s of the walk left") : "the walk's seconds left not known")}: {Creatures}");
    }

    /// <summary><c>trivial-history</c>: every walk's fight of the logs, what it cost her, what the trivial judge says of it, and the table of cutoffs.</summary>
    public static int History(Options options)
    {
        var utc = DateTime.UtcNow;
        var (logs, sheets) = Read(options);
        var judged = new List<Judged>();
        foreach (var source in logs)
        {
            foreach (var fight in source.Log.Fights)
            {
                judged.Add(Judge(source, fight, sheets));
            }
        }

        var md = new StringBuilder();
        md.AppendLine(Line($"# The walks' fights and the trivial cutoff ({utc:yyyy-MM-dd HH:mm} UTC)"));
        md.AppendLine();
        md.AppendLine("Written by `tools\\fight-sim.ps1 trivial-history` (docs/rating.md, \"The trivial cutoff's history\"). The cutoff is the owner's to pick (ruling 1): this table chooses none.");
        md.AppendLine();
        md.AppendLine("## How it is read");
        md.AppendLine();
        md.AppendLine("- **A walk's fight** is one fight-back of the skirmish, which runs only on a walk: a travel leg (`run`), a portal hop's walk (`hop`) or a quest walk (`quest`). It begins at `fight-back N on the <leg> leg: the walk is stopped` and ends at its `done` line or at `retreat due on the walk`. A hunting ground's fights are the fight's own (`[fight]`) and are not here.");
        md.AppendLine("- **Health lost** is the damage of the server's damage lines on her (`X hits your chest for N points of ... damage!`, `X shocks you for N points with ...`) from the stop until the walk goes on. **Lowest health** is the least a line of the fight-back read.");
        md.AppendLine("- **Seconds** are the stop to the walk going on: the next `a leg on foot begins`, the next stop where she fought again without walking, or the retreat's end.");
        md.AppendLine("- **The creatures** are the ones she aimed at (`fight-back: target`), by name and count, and any other name that hit her. The weenie class is the one a line names for that creature (`hits weenie N hardest`, `(class N)`); with none, the hardest of the classes the log names for that name stands in.");
        md.AppendLine("- **The sheet** is the character's own dungeon-fit sheet nearest her level then (a build grown in memory, `build-*`, is not hers). It is not her sheet of that hour: her skills, buffs and gear then are not in it." + sheets.LeftOut);
        md.AppendLine("- **The rating's number** is `Trivial.OnWalk`'s share on that sheet, of that sheet's maximum health. On the walk: each creature's hits that land a second times its p95 hit (`Incoming.AtP95PerSecond`), over its exposure, summed. At the goal (the owner, 2026-11-30): the creatures still on her when she arrives are rated as one fight (`GroupRating.AtGoal`), from her health at the stop scaled to the sheet, full mana and the fight's retreat line (`RecoveryRules.RetreatShare`), at the healed bar of `fight-sim kills`; that fight's damage at the p95 hit over its seconds is added. A fight at the goal that is not won is never trivial. What stood at the goal is not read from the logs: the fight is the followers alone.");
        md.AppendLine("- **The walk alone** is the same without the fight at the goal: the rule as it stood before that ruling.");
        md.AppendLine("- **The exposure** is `Trivial.ExposureSeconds` on the seconds she then ran to that walk's end (the legs on foot after the fight, later fights left out). The pace is the walk's own: its runs' metres over their seconds (the wayfinder's `run ended` lines). A walk ends at its arrival, or where its last run ended when another walk began. A walk a retreat or the log's end cut has the stop line's metres to the goal over her sheet's run speed, or no number.");
        md.AppendLine("- **Not read:** whether a creature blocked her way or was hunted (ruling 1 calls neither trivial; a quest's own kill is the quest step's and is no fight-back). And what running past would have cost: the live cost is of the fight she fought, standing, while the rating's number is of the run past.");
        md.AppendLine();

        md.AppendLine("## The logs");
        md.AppendLine();
        md.AppendLine("| Log | Character | From | To | Levels | Walk fights | Her pulls | Attacked | Retreats | Deaths | Hits while running, no fight on |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var source in logs)
        {
            var f = source.Log.Fights;
            md.AppendLine(Line($"| `{RateCheck.Shown(source.Path)}` | {source.Log.Character} | {(f.Count > 0 ? f[0].At.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty)} | {(f.Count > 0 ? f[^1].At.ToString("MM-dd HH:mm", CultureInfo.InvariantCulture) : string.Empty)} | {(f.Count > 0 ? Line($"{f.Min(x => x.Level)} to {f.Max(x => x.Level)}") : string.Empty)} | {f.Count} | {f.Count(x => x.Why == WalkStop.Pull)} | {f.Count(x => x.Why == WalkStop.Attacked)} | {f.Count(x => x.Retreated)} | {f.Count(x => x.Died)} | {source.Log.RunningHits} hits for {source.Log.RunningDamage} in {source.Log.RunningSeconds:0} s on foot |"));
        }

        md.AppendLine();
        md.AppendLine("The sheets used: " + string.Join("; ", judged.Where(j => j.Sheet is not null).GroupBy(j => j.Sheet!.Path).Select(g => Line($"`{RateCheck.Shown(g.Key)}` (level {g.First().Sheet!.Level}, health {sheets.Her(g.First().Sheet!).HealthMax}: {g.Count()} fights at levels {g.Min(j => j.Fight.Level)} to {g.Max(j => j.Fight.Level)})"))) + ".");
        md.AppendLine();

        var rated = judged.Where(j => !double.IsNaN(j.RatedShare)).ToList();
        var unrated = judged.Where(j => double.IsNaN(j.RatedShare)).ToList();
        md.AppendLine("## The table");
        md.AppendLine();
        md.AppendLine(Line($"{judged.Count} walk fights; the rating has a number for {rated.Count}. They cost her {rated.Sum(j => j.Fight.CostSeconds):0} s in all and {rated.Sum(j => j.Fight.DamageTaken)} health. Live cost is the health lost in the fight as a share of her maximum health then."));
        md.AppendLine();
        static JudgedWalkFight Row(Judged j) => new(j.Name, j.GoalLost ? double.PositiveInfinity : j.RatedShare, j.LiveShare, j.Fight.CostSeconds, j.Fight.Retreated, j.Fight.Died);
        static JudgedWalkFight WalkRow(Judged j) => new(j.Name, j.WalkShare, j.LiveShare, j.Fight.CostSeconds, j.Fight.Retreated, j.Fight.Died);
        void Table(IReadOnlyList<CutoffRow> table, int of)
        {
            md.AppendLine("| Cutoff | Fights run past | Of all rated | Their live cost, median | Worst | Seconds saved | Cost her the cutoff or more live | Retreats or deaths among them |");
            md.AppendLine("|---|---|---|---|---|---|---|---|");
            foreach (var row in table)
            {
                md.AppendLine(Line($"| {row.Cutoff:0 %} | {row.Passed} | {(of > 0 ? row.Passed / (double)of : 0):0 %} | {Pct(row.MedianLive)} | {Pct(row.WorstLive)} | {row.SecondsSaved:0} | {row.Over.Count} | {row.Lost.Count} |"));
            }

            md.AppendLine();
        }

        var rows = TrivialHistory.Table([.. rated.Select(Row)], TrivialHistory.Cutoffs);
        Table(rows, rated.Count);
        var near = rated.Where(j => Math.Abs(j.Sheet!.Level - j.Fight.Level) <= NearLevels).ToList();
        md.AppendLine(Line($"**The same, for the {near.Count} fights whose sheet is within {NearLevels} levels of her level then** ({near.Sum(j => j.Fight.CostSeconds):0} s and {near.Sum(j => j.Fight.DamageTaken)} health in all). On a sheet levels above her, the rating reads her stronger than she was, and its share is too small."));
        md.AppendLine();
        var nearRows = TrivialHistory.Table([.. near.Select(Row)], TrivialHistory.Cutoffs);
        Table(nearRows, near.Count);
        md.AppendLine(Line($"**The walk alone** (no fight at the goal: the rule before the owner's ruling of 2026-11-30), all {rated.Count} fights and then the {near.Count} on a near sheet. In {rated.Count(j => j.Arriving > 0)} of the {rated.Count} a creature is still on her when she arrives; {rated.Count(j => j.GoalLost)} of those fights at the goal are not won."));
        md.AppendLine();
        var walkRows = TrivialHistory.Table([.. rated.Select(WalkRow)], TrivialHistory.Cutoffs);
        Table(walkRows, rated.Count);
        var nearWalkRows = TrivialHistory.Table([.. near.Select(WalkRow)], TrivialHistory.Cutoffs);
        Table(nearWalkRows, near.Count);
        md.AppendLine("### The exceptions, by cutoff");
        md.AppendLine();
        foreach (var row in rows)
        {
            md.AppendLine(Line($"**{row.Cutoff:0 %}:** {(row.Over.Count == 0 && row.Lost.Count == 0 ? "none." : string.Empty)}"));
            md.AppendLine();
            foreach (var over in row.Over)
            {
                md.AppendLine(Line($"- cost her {Pct(over.LiveShare)} live, rated {Pct(over.RatedShare)}{(over.Retreated ? ", and she retreated" : string.Empty)}{(over.Died ? ", and she died" : string.Empty)}: {over.Name}"));
            }

            foreach (var lost in row.Lost.Where(l => !row.Over.Contains(l)))
            {
                md.AppendLine(Line($"- {(lost.Died ? "she died" : "she retreated")} at a live cost of {Pct(lost.LiveShare)}, rated {Pct(lost.RatedShare)}: {lost.Name}"));
            }

            if (row.Over.Count + row.Lost.Count > 0)
            {
                md.AppendLine();
            }
        }

        md.AppendLine("### Every retreat and death on a walk");
        md.AppendLine();
        var lostAll = judged.Where(j => j.Fight.Retreated || j.Fight.Died).ToList();
        foreach (var j in lostAll)
        {
            md.AppendLine(Line($"- {(j.Fight.Died ? "died" : "retreated")}: lowest health {j.Fight.HealthLow} of {j.Fight.HealthMax}, {j.Fight.DamageTaken} lost ({Pct(j.LiveShare)}), largest hit {j.Fight.LargestHit}; rated {(double.IsFinite(j.RatedShare) ? Pct(j.RatedShare) : "no number: " + j.Unrated)} over {(double.IsFinite(j.SecondsLeft) ? Line($"{j.SecondsLeft:0.0} s left ({j.LeftFrom})") : "seconds not known")}: {j.Name}"));
        }

        md.AppendLine(lostAll.Count == 0 ? "None." : string.Empty);
        md.AppendLine();

        md.AppendLine("## By the creatures fought");
        md.AppendLine();
        md.AppendLine("| Creatures | Fights | Rated share, median | Largest | Live cost, median | Worst | Largest hit | Seconds a fight, median | Seconds in all | Retreats |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var g in rated.GroupBy(j => string.Join(", ", j.Fight.Creatures.Select(c => Line($"{c.Count} {c.Name}")))).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal))
        {
            md.AppendLine(Line($"| {(g.Key.Length == 0 ? "none named" : g.Key)} | {g.Count()} | {Pct(RateCheck.Median(g.Select(j => j.RatedShare)))} | {Pct(g.Max(j => j.RatedShare))} | {Pct(RateCheck.Median(g.Select(j => j.LiveShare)))} | {Pct(g.Max(j => j.LiveShare))} | {g.Max(j => j.Fight.LargestHit)} | {RateCheck.Median(g.Select(j => j.Fight.CostSeconds)):0.0} | {g.Sum(j => j.Fight.CostSeconds):0} | {g.Count(j => j.Fight.Retreated)} |"));
        }

        md.AppendLine();
        md.AppendLine("## By the walk");
        md.AppendLine();
        md.AppendLine("A walk is the fights of one station to one goal with no other walk between them.");
        md.AppendLine();
        md.AppendLine("| Log | From | To | Station | Leg | To where | Level | Stops | Her pulls | Kinds | Health lost | Lowest health | Seconds | Rated share, largest | Retreated |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var walk in Walks(judged))
        {
            var first = walk[0];
            var kinds = walk.SelectMany(j => j.Fight.Creatures).GroupBy(c => c.Name, StringComparer.Ordinal).Select(g => Line($"{g.Sum(c => c.Count)} {g.Key}"));
            var low = walk.MinBy(j => j.Fight.HealthLow / (double)Math.Max(1, j.Fight.HealthMax))!.Fight;
            var shares = walk.Where(j => double.IsFinite(j.RatedShare)).Select(j => j.RatedShare).ToList();
            md.AppendLine(Line($"| {first.Source.Name} | {first.Fight.At:MM-dd HH:mm:ss} | {walk[^1].Fight.At.AddSeconds(double.IsFinite(walk[^1].Fight.CostSeconds) ? walk[^1].Fight.CostSeconds : 0):HH:mm:ss} | {first.Fight.Station} | {first.Fight.Leg} | {first.Fight.Walk} | {first.Fight.Level} | {walk.Count} | {walk.Count(j => j.Fight.Why == WalkStop.Pull)} | {string.Join(", ", kinds)} | {walk.Sum(j => j.Fight.DamageTaken)} | {low.HealthLow} of {low.HealthMax} | {walk.Sum(j => j.Fight.CostSeconds):0} | {(shares.Count > 0 ? Pct(shares.Max()) : "no number")} | {(walk.Any(j => j.Fight.Retreated) ? "yes" : string.Empty)} |"));
        }

        md.AppendLine();
        md.AppendLine("## Every fight");
        md.AppendLine();
        md.AppendLine("| Log | When (UTC) | Station | Leg | N | Why | Level | Creatures | Health lost | Of | Lowest | Largest hit | Fight s | Stop to walk on s | Casts | Kills | Walk left s | From | Pace m/s | Rated damage | Rated share | Walk alone | On her at the goal | The fight there | Live share | Sheet level | Retreated |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var j in judged)
        {
            var f = j.Fight;
            md.AppendLine(Line($"| {j.Source.Name} | {f.At:MM-dd HH:mm:ss} | {f.Station} | {f.Leg} | {f.Number} | {f.Why.ToString().ToLowerInvariant()} | {f.Level} | {j.Creatures} | {f.DamageTaken} | {f.HealthMax} | {f.HealthLow} | {f.LargestHit} | {f.FightSeconds:0.0} | {f.CostSeconds:0.0} | {f.Casts} | {f.Kills} | {(double.IsFinite(j.SecondsLeft) ? j.SecondsLeft.ToString("0.0", CultureInfo.InvariantCulture) : string.Empty)} | {j.LeftFrom} | {(double.IsFinite(j.Speed) ? j.Speed.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty)} | {(double.IsFinite(j.RatedDamage) ? j.RatedDamage.ToString("0.0", CultureInfo.InvariantCulture) : string.Empty)} | {(double.IsNaN(j.RatedShare) ? j.Unrated : Pct(j.RatedShare))} | {(double.IsFinite(j.WalkShare) ? Pct(j.WalkShare) : string.Empty)} | {(j.Arriving > 0 ? j.Arriving.ToString(CultureInfo.InvariantCulture) : string.Empty)} | {j.GoalFight} | {Pct(j.LiveShare)} | {j.Sheet?.Level} | {(f.Died ? "died" : f.Retreated ? "yes" : string.Empty)} |"));
        }

        md.AppendLine();
        if (unrated.Count > 0)
        {
            md.AppendLine(Line($"{unrated.Count} fights have no number: ") + string.Join("; ", unrated.GroupBy(j => j.Unrated).Select(g => Line($"{g.Count()} {g.Key}"))) + ".");
        }

        var reportPath = ReportPath(options, "trivial-history", utc);
        File.WriteAllText(reportPath, md.ToString());
        foreach (var row in rows)
        {
            Console.WriteLine(Line($"cutoff {row.Cutoff:0 %}: {row.Passed} of {rated.Count} run past; live cost median {Pct(row.MedianLive)}, worst {Pct(row.WorstLive)}; {row.SecondsSaved:0} s saved; {row.Over.Count} cost the cutoff or more; {row.Lost.Count} retreats or deaths"));
        }

        foreach (var row in nearRows)
        {
            Console.WriteLine(Line($"near sheets, cutoff {row.Cutoff:0 %}: {row.Passed} of {near.Count} run past; live cost median {Pct(row.MedianLive)}, worst {Pct(row.WorstLive)}; {row.SecondsSaved:0} s saved; {row.Over.Count} cost the cutoff or more; {row.Lost.Count} retreats or deaths"));
        }

        foreach (var row in walkRows)
        {
            Console.WriteLine(Line($"the walk alone, cutoff {row.Cutoff:0 %}: {row.Passed} of {rated.Count} run past; live cost median {Pct(row.MedianLive)}, worst {Pct(row.WorstLive)}; {row.SecondsSaved:0} s saved; {row.Over.Count} cost the cutoff or more; {row.Lost.Count} retreats or deaths"));
        }

        foreach (var j in judged.Where(j => j.Arriving > 0 && j.LiveShare >= 0.2))
        {
            Console.WriteLine(Line($"at the goal, cost her {Pct(j.LiveShare)} live: rated {Pct(j.RatedShare)} (the walk alone {Pct(j.WalkShare)}), {j.Arriving} on her at the goal, {j.GoalFight}: {j.Name}"));
        }

        Console.WriteLine($"trivial-history: report {reportPath}");
        return 0;
    }

    private static IEnumerable<List<Judged>> Walks(List<Judged> judged)
    {
        List<Judged>? walk = null;
        foreach (var j in judged)
        {
            if (walk is { } w && ReferenceEquals(w[0].Source, j.Source) && w[0].Fight.Station == j.Fight.Station && w[0].Fight.Walk == j.Fight.Walk && j.Fight.Number > w[^1].Fight.Number && !w[^1].Fight.Retreated)
            {
                w.Add(j);
                continue;
            }

            if (walk is not null)
            {
                yield return walk;
            }

            walk = [j];
        }

        if (walk is not null)
        {
            yield return walk;
        }
    }

    private static Judged Judge(Source source, WalkFight fight, Sheets sheets)
    {
        if (sheets.Nearest(source.Log.Character, fight.Level, fight.At, preferKills: false) is not { } sheet)
        {
            return new Judged(source, fight, null, double.NaN, double.NaN, string.Empty, double.NaN, double.NaN, Line($"no sheet of '{source.Log.Character}'"));
        }

        var her = sheets.Her(sheet);
        var speed = double.IsFinite(fight.SpeedMetresPerSecond) ? fight.SpeedMetresPerSecond : her.RunSpeed ?? double.NaN;
        var (left, from) = double.IsFinite(fight.WalkSecondsLeft) ? (fight.WalkSecondsLeft, "run")
            : double.IsFinite(fight.GoalMetres) && speed > 0 ? (fight.GoalMetres / speed, "metres")
            : (double.NaN, string.Empty);
        if (fight.Creatures.Count == 0)
        {
            return new Judged(source, fight, sheet, speed, left, from, double.NaN, double.NaN, "no creature named");
        }

        if (!double.IsFinite(left))
        {
            return new Judged(source, fight, sheet, speed, left, from, double.NaN, double.NaN, "a retreat or the log's end cut the walk and its stop read no metres");
        }

        var walkDamage = 0.0;
        var onHer = new GroupMember[fight.Creatures.Count];
        double? pace = double.IsFinite(speed) ? speed : null;
        for (var i = 0; i < onHer.Length; i++)
        {
            var creature = fight.Creatures[i];
            var kinds = KindsOf(source.Log, creature.Name, creature.Wcid);
            if (kinds.Count == 0)
            {
                return new Judged(source, fight, sheet, speed, left, from, double.NaN, double.NaN, Line($"the bestiary holds no {creature.Name}"));
            }

            // the hardest of the classes the name may be: the safe side of a verdict that lets a creature be
            var (kind, incoming, most) = kinds
                .Select(k => (Kind: k, Incoming: sheets.Incoming(sheet, k)))
                .Select(k => (k.Kind, k.Incoming, OnTheWalk: k.Incoming.AtP95PerSecond * Trivial.ExposureSeconds(left, k.Incoming, pace)))
                .OrderByDescending(k => k.OnTheWalk)
                .ThenByDescending(k => k.Incoming.AtP95PerSecond)
                .First();
            walkDamage += creature.Count * most;
            onHer[i] = GroupMember.Of(her, kind, sheets.Times, sheets.Paces, creature.Count) with { Incoming = incoming };
        }

        // her speed on this walk is its measured pace: the sheet's Run is another hour's
        var runner = pace is { } metres ? her with { RunSpeed = metres } : her;
        var health = fight.HealthMax > 0 ? her.HealthMax * (fight.HealthStart / (double)fight.HealthMax) : her.HealthMax;
        var now = new FightStart(health, her.ManaMax, RecoveryRules.RetreatShare);
        var verdict = Trivial.OnWalk(runner, onHer, default, left, now, Kills.HealedBar, null, NeverTrivial.None, out var goal);
        var arriving = onHer.Where(m => Trivial.StillOnHerAtArrival(left, m.Incoming, pace)).Sum(m => m.Count);
        static string N(double value, string none) => double.IsFinite(value) ? value.ToString("0.0", CultureInfo.InvariantCulture) : none;
        var words = arriving == 0 ? string.Empty : Line($"{goal.Verdict}: {N(goal.Seconds, "no")} s, {N(goal.HealthLost, "all")} lost on the mean, {N(goal.Trivial.Damage, "no end")} at the p95 hit");
        return new Judged(source, fight, sheet, speed, left, from, verdict.Share, verdict.Damage, null, her.HealthMax > 0 ? walkDamage / her.HealthMax : double.NaN, arriving, words, arriving > 0 && !goal.Won);
    }

    // ---- L4 -----------------------------------------------------------------------------------------------------------------------------------------------------

    private sealed class GroundTally
    {
        public List<ClimbCycle> Cycles { get; } = [];

        public List<LiveKill> Kills { get; } = [];

        public Dictionary<string, (int Hits, double Damage, double AttackerSeconds)> Hits { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, Dictionary<uint, int>> Bolts { get; } = new(StringComparer.Ordinal);

        public Dictionary<string, Dictionary<uint, int>> Openers { get; } = new(StringComparer.Ordinal);

        public HashSet<Source> Sources { get; } = [];
    }

    /// <summary>
    /// The vulnerability she opened with, as the sheet's own line: the spell she cast most at the kind. A sheet holds several lines of one element (HerSheet.Build keeps every level no other outdoes), so the element alone
    /// does not name it. When the sheet holds no line for that spell, the element's strongest line stands in and the cell says so.
    /// </summary>
    internal static (VulnerabilityLine? Line, string Note) OpenerLine(HerSheet her, int element, Dictionary<uint, int>? casts)
    {
        var cast = casts?.OrderByDescending(p => p.Value).ThenBy(p => p.Key).Select(p => p.Key).FirstOrDefault() ?? 0;
        var ofElement = her.Vulnerabilities.Where(v => v.Element == element).ToList();
        if (ofElement.Where(v => v.SpellId == cast).Cast<VulnerabilityLine?>().FirstOrDefault() is { } held)
        {
            return (held, string.Empty);
        }

        return ofElement.Count == 0 ? (null, " (the sheet holds no vulnerability of that element)") : (ofElement.MaxBy(v => v.Magnitude), Line($" (the sheet holds no line for her opener {cast}: its strongest stands in)"));
    }

    /// <summary><c>climb-check</c>, L4: the climbs' hunting-ground kills by kind and ground, beside the rating and the simulator on the sheet nearest her level in each cycle.</summary>
    public static int Climb(Options options)
    {
        var utc = DateTime.UtcNow;
        var (logs, sheets) = Read(options);
        var grounds = new Dictionary<(string Character, string Ground, string Sheet), (SheetRef Sheet, GroundTally Tally)>();
        var tail = 0;
        foreach (var source in logs)
        {
            tail += source.Log.TailKillLines;
            foreach (var cycle in source.Log.Cycles)
            {
                if (sheets.Nearest(source.Log.Character, cycle.Level, cycle.At, preferKills: true) is not { } sheet)
                {
                    continue;
                }

                var key = (source.Log.Character, cycle.Ground, sheet.Path);
                var tally = (grounds.TryGetValue(key, out var held) ? held : grounds[key] = (sheet, new GroundTally())).Tally;
                var live = LiveLogReader.Parse(cycle.FightLines);
                tally.Cycles.Add(cycle);
                tally.Sources.Add(source);
                tally.Kills.AddRange(live.Kills);
                foreach (var (kind, hits) in live.Hits)
                {
                    var was = tally.Hits.GetValueOrDefault(kind);
                    tally.Hits[kind] = (was.Hits + hits.Hits, was.Damage + hits.Damage, was.AttackerSeconds + hits.AttackerSeconds);
                }

                foreach (var (from, to) in new[] { (live.Bolts, tally.Bolts), (live.Openers, tally.Openers) })
                {
                    foreach (var (kind, casts) in from)
                    {
                        var into = to.TryGetValue(kind, out var counts) ? counts : to[kind] = [];
                        foreach (var (spell, n) in casts)
                        {
                            into[spell.Id] = into.GetValueOrDefault(spell.Id) + n;
                        }
                    }
                }
            }
        }

        var md = new StringBuilder();
        var findings = new List<string>();
        md.AppendLine(Line($"# L4: the climbs' kills against the rating ({utc:yyyy-MM-dd HH:mm} UTC)"));
        md.AppendLine();
        md.AppendLine("Written by `tools\\fight-sim.ps1 climb-check` (docs/rating.md, \"Accuracy\", L4).");
        md.AppendLine();
        md.AppendLine("- **A cycle** is one `[ladder] at=cycle` line: its ground, her level, its kills, its seconds, and the seconds of them she walked and rested. Its `[fight]` and `[cast]` lines are read as L5 reads a live run (`LiveLogReader`): a kill's seconds are her casts at the creature that died, and damage taken a second is one creature's, over the attacker-seconds the fight read.");
        md.AppendLine("- **The sheet** is the one nearest her level in that cycle; among those of one level, one whose dungeon-fit run holds a simulator's `kills.json`. It is not her sheet of that hour: her skills, her spells and her gear then are not in it, and that is L4's own error, which L5 does not have." + sheets.LeftOut);
        md.AppendLine("- **The rating's kill** is the line of the bolt she cast most at that kind, behind the vulnerability she cast most at it, as the sheet's own line for that spell, when she opened at least every other kill; when the sheet holds no such bolt, the rating's own best line (marked). **The simulator's** is the run's `kills.json`: its seconds a kill, and its loss a kill over those seconds as the damage a second.");
        md.AppendLine("- **A name with several weenie classes:** a kill line names no class, so the rating and the simulator are the mean over the classes the log names for that name, with the spread beside it.");
        md.AppendLine(Line($"- **The bar** (ruling 8) is for a kind with at least {RateCheckLive.BarKills} kills on one ground and sheet: seconds a kill within {RateCheckLive.BarSeconds:P0} of live, damage taken a second within {RateCheckLive.BarDamage:P0}, and never further from live than the simulator."));
        md.AppendLine(Line($"- {tail} kill lines came after a log's last cycle line: they are a cycle of their own on that line's ground, marked \"{WalkLogReader.UnclosedMark.Trim()}\", whose walk and rest seconds the log does not give."));
        md.AppendLine();

        md.AppendLine("## By ground");
        md.AppendLine();
        md.AppendLine("Kills an hour net is the ladder's kills over its seconds less its walk and rest seconds. Her casts' share is the seconds of her casts at the creatures that died over those net seconds: the rest is looting, the walk between creatures, heals and mana.");
        md.AppendLine();
        md.AppendLine("| Character | Ground | Sheet | Her levels | Cycles | Kills | Hours | Walk | Rest | Kills an hour | Net of walk and rest | Her casts' share of the net | Seconds a kill live, by the mix | Rating | Error | Simulator | Error |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        var kindRows = new List<string>();
        var (judgedSeconds, metSeconds, judgedDamage, metDamage, worse) = (0, 0, 0, 0, 0);
        foreach (var ((character, ground, _), (sheet, tally)) in grounds.OrderBy(g => g.Key.Character, StringComparer.Ordinal).ThenBy(g => g.Value.Tally.Cycles[0].At))
        {
            var her = sheets.Her(sheet);
            var sim = sheets.Sim(sheet);
            var log = tally.Sources.First().Log;
            var (mixLive, mixRating, mixSim, mixKills, mixSimKills) = (0.0, 0.0, 0.0, 0, 0);
            foreach (var kills in tally.Kills.GroupBy(k => k.Kind, StringComparer.Ordinal).OrderByDescending(g => g.Count()))
            {
                var name = kills.Key;
                var n = kills.Count();
                var liveSeconds = kills.Average(k => k.CastSeconds);
                var hits = tally.Hits.GetValueOrDefault(name);
                var liveDamage = hits.AttackerSeconds > 0 ? hits.Damage / hits.AttackerSeconds : double.NaN;
                var kinds = tally.Sources.SelectMany(s => KindsOf(s.Log, name, 0)).DistinctBy(k => k.Wcid).Where(k => k.Vitals.MaxHealth is not null && k.Defence.MagicDefence is not null).OrderBy(k => k.Wcid).ToList();
                if (kinds.Count == 0)
                {
                    kindRows.Add(Line($"| {character} | {ground} | {sheet.Shown} | {name} | | {n} | {liveSeconds:0.0} | | | | | | {(double.IsFinite(liveDamage) ? liveDamage.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty)} | | | | | the bestiary holds no kind of that name with health and Magic Defense |"));
                    continue;
                }

                var cast = tally.Bolts.GetValueOrDefault(name)?.OrderByDescending(p => p.Value).Select(p => p.Key).FirstOrDefault() ?? 0;
                var line = her.Bolts.Where(b => b.SpellId == cast).Cast<BoltLine?>().FirstOrDefault();
                var opened = kills.Average(k => (double)k.Openers) >= 0.5;
                var (vulnerability, openerNote) = line is { } l && opened ? OpenerLine(her, l.Element, tally.Openers.GetValueOrDefault(name)) : (null, string.Empty);
                var ratedSeconds = kinds.Select(kind => line is { } bolt ? KindRating.Line(her, kind, kind.Vitals.MaxHealth!.Value, kind.Defence.MagicDefence!.Value, in bolt, vulnerability).SecondsPerKill : KindRating.Of(her, kind).Best.SecondsPerKill).ToList();
                var ratedDamage = kinds.Select(kind => sheets.Incoming(sheet, kind).PerSecond).ToList();
                var simRows = kinds.Where(k => sim.ContainsKey(k.Wcid)).Select(k => sim[k.Wcid]).ToList();
                var (rating, damage) = (ratedSeconds.Average(), ratedDamage.Average());
                var simSeconds = simRows.Count > 0 ? simRows.Average(r => r.Seconds) : double.NaN;
                var simDamage = simRows.Count > 0 && simRows.All(r => r.Loss is not null) ? simRows.Average(r => r.Loss!.Value / r.Seconds) : double.NaN;
                var (secondsError, simSecondsError) = (RateCheck.Relative(rating, liveSeconds), RateCheck.Relative(simSeconds, liveSeconds));
                var (damageError, simDamageError) = (RateCheck.Relative(damage, liveDamage), RateCheck.Relative(simDamage, liveDamage));
                var verdict = new StringBuilder();
                if (n >= RateCheckLive.BarKills)
                {
                    judgedSeconds++;
                    var met = Math.Abs(secondsError) <= RateCheckLive.BarSeconds;
                    metSeconds += met ? 1 : 0;
                    verdict.Append(met ? "seconds met" : "seconds MISSED");
                    var missed = new List<string>();
                    if (!met)
                    {
                        missed.Add(Line($"seconds a kill live {liveSeconds:0.0}, rating {rating:0.0} ({RateCheck.Signed(secondsError)}){(double.IsFinite(simSeconds) ? Line($", simulator {simSeconds:0.0} ({RateCheck.Signed(simSecondsError)})") : string.Empty)}"));
                    }

                    if (double.IsFinite(liveDamage))
                    {
                        judgedDamage++;
                        var metD = Math.Abs(damageError) <= RateCheckLive.BarDamage;
                        metDamage += metD ? 1 : 0;
                        verdict.Append(metD ? ", damage met" : ", damage MISSED");
                        if (!metD)
                        {
                            missed.Add(Line($"damage taken a second live {liveDamage:0.00}, rating {damage:0.00} ({RateCheck.Signed(damageError)}){(double.IsFinite(simDamage) ? Line($", simulator {simDamage:0.00} ({RateCheck.Signed(simDamageError)})") : string.Empty)}"));
                        }
                    }

                    var behind = (double.IsFinite(simSeconds) && Math.Abs(secondsError) > Math.Abs(simSecondsError)) || (double.IsFinite(simDamage) && double.IsFinite(liveDamage) && Math.Abs(damageError) > Math.Abs(simDamageError));
                    if (behind)
                    {
                        worse++;
                        verdict.Append(", WORSE than the simulator");
                    }

                    if (missed.Count > 0)
                    {
                        findings.Add(Line($"L4 miss: {name} on {ground} ({character}, sheet level {sheet.Level}, {n} kills): {string.Join("; ", missed)}."));
                    }
                }
                else
                {
                    verdict.Append(Line($"under {RateCheckLive.BarKills} kills: no bar"));
                }

                if (double.IsFinite(simSeconds))
                {
                    (mixSim, mixSimKills) = (mixSim + (n * simSeconds), mixSimKills + n);
                }

                (mixLive, mixRating, mixKills) = (mixLive + (n * liveSeconds), mixRating + (n * rating), mixKills + n);
                string Spread(List<double> values, string format) => values.Count > 1 && values.Max() - values.Min() > 0 ? Line($" ({values.Min().ToString(format, CultureInfo.InvariantCulture)} to {values.Max().ToString(format, CultureInfo.InvariantCulture)})") : string.Empty;
                string Num(double value, string format) => double.IsFinite(value) ? value.ToString(format, CultureInfo.InvariantCulture) : string.Empty;
                string Err(double value, double reference) => double.IsFinite(value) && double.IsFinite(reference) ? RateCheck.Signed(RateCheck.Relative(value, reference)) : string.Empty;
                kindRows.Add(Line($"| {character} | {ground} | {sheet.Shown} | {name} | {string.Join(", ", kinds.Select(k => k.Wcid))} | {n} | {liveSeconds:0.0} | {rating:0.0}{Spread(ratedSeconds, "0.0")}{(line is null ? " (her best line)" : openerNote)} | {Err(rating, liveSeconds)} | {Num(simSeconds, "0.0")} | {Err(simSeconds, liveSeconds)} | {hits.Hits} | {Num(liveDamage, "0.00")} | {damage:0.00}{Spread(ratedDamage, "0.00")} | {Err(damage, liveDamage)} | {Num(simDamage, "0.00")} | {Err(simDamage, liveDamage)} | {verdict} |"));
            }

            var (seconds, walk, rest, ladderKills) = (tally.Cycles.Sum(c => c.Seconds), tally.Cycles.Sum(c => c.WalkSeconds), tally.Cycles.Sum(c => c.RestSeconds), tally.Cycles.Sum(c => c.Kills));
            var net = seconds - walk - rest;
            var liveMix = mixKills > 0 ? mixLive / mixKills : double.NaN;
            var ratingMix = mixKills > 0 ? mixRating / mixKills : double.NaN;
            var simMix = mixSimKills == mixKills && mixKills > 0 ? mixSim / mixSimKills : double.NaN;
            md.AppendLine(Line($"| {character} | {ground} | {sheet.Shown} | {tally.Cycles.Min(c => c.Level)} to {tally.Cycles.Max(c => c.Level)} | {tally.Cycles.Count} | {ladderKills} | {seconds / 3600:0.00} | {walk / 3600:0.00} | {rest / 3600:0.00} | {(seconds > 0 ? ladderKills / seconds * 3600 : 0):0} | {(net > 0 ? ladderKills / net * 3600 : 0):0} | {(net > 0 ? tally.Kills.Sum(k => k.CastSeconds) / net : 0):0 %} | {liveMix:0.0} | {ratingMix:0.0} | {RateCheck.Signed(RateCheck.Relative(ratingMix, liveMix))} | {(double.IsFinite(simMix) ? simMix.ToString("0.0", CultureInfo.InvariantCulture) : string.Empty)} | {(double.IsFinite(simMix) ? RateCheck.Signed(RateCheck.Relative(simMix, liveMix)) : string.Empty)} |"));
            if (mixKills >= RateCheckLive.BarKills)
            {
                findings.Add(Line($"L4 ground: {ground} ({character}, levels {tally.Cycles.Min(c => c.Level)} to {tally.Cycles.Max(c => c.Level)} on the level {sheet.Level} sheet): {ladderKills} kills in {seconds / 3600:0.0} h, {(net > 0 ? ladderKills / net * 3600 : 0):0} an hour net of walk and rest; seconds a kill by the mix live {liveMix:0.0}, rating {ratingMix:0.0} ({RateCheck.Signed(RateCheck.Relative(ratingMix, liveMix))}){(double.IsFinite(simMix) ? Line($", simulator {simMix:0.0} ({RateCheck.Signed(RateCheck.Relative(simMix, liveMix))})") : string.Empty)}."));
            }
        }

        md.AppendLine();
        md.AppendLine("## By kind and ground");
        md.AppendLine();
        md.AppendLine("| Character | Ground | Sheet | Kind | Classes | Kills | Seconds a kill live | Rating | Error | Simulator | Error | Hits on her | Damage a second live, one on her | Rating | Error | Simulator | Error | The bar |");
        md.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (var row in kindRows)
        {
            md.AppendLine(row);
        }

        md.AppendLine();
        var headline = Line($"L4: {judgedSeconds} kinds on a ground with at least {RateCheckLive.BarKills} kills: seconds a kill within {RateCheckLive.BarSeconds:P0} for {metSeconds}; damage taken a second within {RateCheckLive.BarDamage:P0} for {metDamage} of the {judgedDamage} with hits read; {worse} further from live than the simulator on either.");
        findings.Insert(0, headline);
        md.AppendLine("## Findings");
        md.AppendLine();
        foreach (var finding in findings)
        {
            md.AppendLine("- " + finding);
        }

        var reportPath = ReportPath(options, "climb-check", utc);
        File.WriteAllText(reportPath, md.ToString());
        Console.WriteLine(headline);
        Console.WriteLine($"climb-check: report {reportPath}");
        return 0;
    }
}
