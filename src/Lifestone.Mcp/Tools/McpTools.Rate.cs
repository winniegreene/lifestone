using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Animation;
using Lifestone.Data.Dat;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// The planning tools (docs/instructions.md section 7, "rate and simulate"). <c>rate</c> answers with the game's own closed-form rating (docs/rating.md) of a kind, a group or a ground, on her sheet as the game
/// last wrote it or on a saved <c>sheet.json</c>. <c>simulate</c> runs the fight simulator's <c>matchup</c> offline as one bounded background job, for a model's planning; nothing she decides reads it. Both
/// change nothing she does.
/// </summary>
public sealed partial class McpTools
{
    /// <summary>The longest a simulator job may run before it is stopped.</summary>
    public static readonly TimeSpan SimulateLimit = TimeSpan.FromMinutes(5);

    /// <summary>The longest one <c>simulate</c> call waits for its job before it answers that the job still runs.</summary>
    public const int SimulateMaxWaitSeconds = 20;

    /// <summary>Characters of the simulator's output one answer returns: the end of it, where <c>matchup</c> prints its verdict.</summary>
    public const int SimulateOutputChars = 12_000;

    /// <summary>The most creatures of one kind a rated group may name.</summary>
    public const int RateMostOfAKind = 40;

    private static readonly Regex CreatureArg = new(@"^[A-Za-z0-9' \-]{1,60}$", RegexOptions.CultureInvariant);
    private static readonly Regex SetArg = new(@"^[A-Za-z ]{1,30}=[0-9]{1,6}(,[A-Za-z ]{1,30}=[0-9]{1,6}){0,11}$", RegexOptions.CultureInvariant);
    private static readonly Regex PackArg = new(@"^[0-9]{1,6}x[0-9]{1,2}(,[0-9]{1,6}x[0-9]{1,2}){0,7}$", RegexOptions.CultureInvariant);

    private readonly Lock _rateGate = new();
    private DatSet? _rateDats;
    private (CreatureAttackTimes Times, CreaturePaces Paces, HerTables Hers)? _rateTables;
    private SimulateJob? _simulate;

    /// <summary>The dats' folder the rating reads; null: the default one (<see cref="DatSet.ResolveDirectory(string?)"/>).</summary>
    internal string? RateDatDirectory { get; init; }

    /// <summary>The program and the script <c>simulate</c> starts; null script: <c>tools\fight-sim.ps1</c> of the checkout above the run folder or this program.</summary>
    internal (string Program, string? Script) SimulateCommand { get; init; } = ("pwsh", null);

    private sealed class SimulateJob(Process process, string id, string line, long started)
    {
        public Process Process { get; } = process;

        public string Id { get; } = id;

        public string Line { get; } = line;

        public long Started { get; } = started;

        public StringBuilder Output { get; } = new();

        public bool TimedOut { get; set; }
    }

    private ToolSpec RateTool() => new(
        "rate",
        "The game's own rating (docs/rating.md), read only: what her bolts do to a creature kind, what it does to her, how a fight against a group ends, or the experience an hour of a ground. Give exactly one of kind (a creature's name or weenie class id), group (such as '3 Tusker Guard, 1 Armored Tusker') or ground (a ground's key). sheet=live (the default) is her sheet as the game wrote it at her last buff cycle (rating-sheet.json in the run folder, written with --rating-in-play=report or on; the answer says how old it is); sheet_file is a sheet.json the fight simulator wrote. A ground's numbers are the game's own, from rating-pick.json. Every number names its source. It answers at once and runs no simulator: use simulate to check it.",
        Schema(("kind", Text("A creature's name, or its weenie class id."), false), ("group", Text("Creatures by count, comma-separated: '3 Tusker Guard, 1 Armored Tusker'."), false), ("ground", Text("A ground's key (catalog kind=grounds)."), false), ("sheet_file", Text("A sheet.json the fight simulator wrote, in place of her live sheet."), false)),
        true,
        (args, _) => Task.FromResult(RateAnswer(args)));

    private ToolSpec SimulateTool() => new(
        "simulate",
        string.Create(CultureInfo.InvariantCulture, $"For planning only: runs the fight simulator offline (tools\\fight-sim.ps1 matchup: ACE's own combat code on the character as last saved; it starts no game and writes no database) as one background job at below-normal priority. Give creature (a name or weenie class id) or pack ('11x3,22510x2'); set is a what-if sheet ('War Magic=420,health=300,level=80'). The call answers with a job id; call again with job to read its output, waiting up to wait_s seconds (at most {SimulateMaxWaitSeconds}). One job at a time; a job is stopped after {SimulateLimit.TotalMinutes:0} minutes. Nothing she decides reads the simulator: her own choices use the rating (rate)."),
        Schema(("creature", Text("A creature's name or weenie class id."), false), ("pack", Text("A mixed pack on her at once: '11x3,22510x2'."), false), ("set", Text("A what-if sheet: 'War Magic=420,health=300,level=80'."), false), ("her", Text("The character as last saved; default: this run's."), false), ("job", Text("A job id from an earlier call: read it."), false), ("wait_s", Integer(string.Create(CultureInfo.InvariantCulture, $"Seconds to wait for the job, 0 to {SimulateMaxWaitSeconds}; default 0.")), false)),
        true,
        SimulateAnswer);

    private ToolAnswer RateAnswer(JsonObject args)
    {
        var (kind, group, ground) = (Arg(args, "kind"), Arg(args, "group"), Arg(args, "ground"));
        if (new[] { kind, group, ground }.Count(a => a is not null) != 1)
        {
            return ToolAnswer.Refused("bad-args: give exactly one of kind, group or ground");
        }

        if (ground is not null)
        {
            return RateGround(ground);
        }

        if (!DatSet.Exists(RateDatDirectory))
        {
            return ToolAnswer.Refused("no-dats: the rating reads the creatures' attack animations and the spell table from the dats (" + DatSet.DirectoryEnvironmentVariable + " or the checkout's dats folder), and none were found");
        }

        lock (_rateGate)
        {
            _rateDats ??= DatSet.Open(RateDatDirectory);
            var source = new DatAnimationSource(_rateDats);
            _rateTables ??= (CreatureAttackTimes.For(_rateDats), CreaturePaces.FromDats(source), HerTables.FromDats(_rateDats, string.Empty));
            var read = Sheet(args, _rateTables.Value.Hers);
            if (read.Sheet is not { } sheet)
            {
                return ToolAnswer.Refused(read.Refusal!);
            }

            var sheetSource = read.Source;

            var members = new List<GroupMember>();
            foreach (var part in (kind ?? group!).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var (count, name) = (1, part);
                if (group is not null && part.Split(' ', 2, StringSplitOptions.TrimEntries) is [var n, var rest] && int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed))
                {
                    (count, name) = (parsed, rest);
                }

                if (count < 1 || count > RateMostOfAKind)
                {
                    return ToolAnswer.Refused(string.Create(CultureInfo.InvariantCulture, $"bad-args: a group names 1 to {RateMostOfAKind} of a kind, not {count} of '{name}'"));
                }

                if (KindOf(name) is not { } found)
                {
                    return ToolAnswer.Refused($"unknown-kind: the bestiary holds no creature named or numbered '{name}'");
                }

                members.Add(GroupMember.Of(sheet, found, _rateTables.Value.Times, _rateTables.Value.Paces, count)); // with what the kind casts on itself, as the game rates it
            }

            var pack = members.ToArray();
            RatedSpotHer.ForFight(sheet, pack, _rateTables.Value.Times, _rateTables.Value.Paces);
            var fight = GroupRating.Of(sheet, pack, FightStart.Full(sheet, RatedSpotHer.RetreatShare), GroundPickRule.DeathBar);
            var about = new JsonObject
            {
                ["character"] = sheet.Name,
                ["level"] = sheet.Level,
                ["war_magic"] = sheet.WarMagic,
                ["life_magic"] = sheet.LifeMagic,
                ["health"] = sheet.HealthMax,
                ["mana"] = sheet.ManaMax,
                ["source"] = sheetSource,
            };
            if (sheet.Swing?.Sheet is { } swing)
            {
                about["weapon"] = swing.Weapon.Name;
                about["attack_skill"] = swing.Attack;
                about["stamina"] = sheet.StaminaMax;
            }

            var body = new JsonObject
            {
                ["sheet"] = about,
                ["kinds"] = new JsonArray([.. pack.Select(m => (JsonNode)KindRow(m))]),
                ["fight"] = new JsonObject
                {
                    ["against"] = string.Join(", ", pack.Select(m => string.Create(CultureInfo.InvariantCulture, $"{m.Count} {m.Kind.Identity.Name}"))),
                    ["verdict"] = fight.Verdict.ToString(),
                    ["reason"] = fight.ReasonFor(sheet),
                    ["seconds"] = Round(fight.Seconds),
                    ["health_lost"] = Round(fight.HealthLost),
                    ["death_chance_no_heal"] = Round(fight.DeathTail, 5),
                    ["death_chance_healed"] = Round(fight.DeathTailHealed, 5),
                    ["heal_casts"] = Round(fight.HealCasts),
                    ["mana_for_kills"] = Round(fight.ManaForKills),
                    ["mana_left"] = Round(fight.ManaLeft),
                    ["death_bar"] = GroundPickRule.DeathBar,
                    ["source"] = "GroupRating.Of from full health and mana, no retreat line, at the spot ranking's bar (docs/rating.md, \"A group\")",
                },
                ["todos"] = new JsonArray([.. sheet.Todos.Concat(pack.Select(m => m.Incoming.Todo).OfType<string>()).Concat(pack.Select(m => m.Rating.Unrated).OfType<string>()).Distinct().Select(t => (JsonNode)t)]),
                ["check"] = "the simulate tool runs the fight simulator on the same question; where the two disagree, say both numbers",
            };
            if (sheet.Swing is not null)
            {
                var his = body["fight"]!.AsObject();
                his.Remove("mana_for_kills");
                his.Remove("mana_left");
                his["stamina_left"] = Round(fight.StaminaLeft);
                his["source"] = "GroupRating.Of from full health and stamina, no retreat line, at the spot ranking's bar (docs/rating.md, \"A swing\")";
            }

            return new ToolAnswer(CleanTree(body));
        }
    }

    private static JsonObject KindRow(GroupMember m)
    {
        var row = BoltRow(m);
        if (m.Rating is { Rated: true, Best: { StaminaPerKill: > 0 } best })
        {
            row.Remove("her_bolt");
            row["his_swing"] = new JsonObject
            {
                ["weapon"] = best.Bolt.Name,
                ["land_chance"] = Round(best.LandChance, 4),
                ["mean_hit"] = Round(best.MeanHit),
                ["strikes_to_kill"] = Round(best.CastsToKill, 2),
                ["seconds_per_kill"] = Round(best.SecondsPerKill, 2),
                ["stamina_per_kill"] = Round(best.StaminaPerKill),
                ["xp_per_kill"] = Round(best.XpPerKill, 0),
                ["xp_per_second_of_killing"] = Round(best.XpPerSecond),
                ["source"] = "GroupMember.Of: the swing his fight would send at it, to the end of the last swing and its power bar (docs/rating.md, \"A swing\")",
            };
            var own = row["its_own_magic"]!.AsObject();
            own.Remove("magic_defence_add");
            own["melee_defence_add"] = Round(m.Magic.MeleeDefenceAdd);
            own["armour_add"] = Round(m.Magic.ArmourAdd);
            own["source"] = "TargetMagic.Of: its heals, protections, armour, Melee Defense and Regeneration spells on itself";
        }

        return row;
    }

    private static JsonObject BoltRow(GroupMember m)
    {
        var best = m.Rating.Best;
        return new JsonObject
        {
            ["wcid"] = m.Kind.Wcid,
            ["name"] = m.Kind.Identity.Name,
            ["level"] = m.Kind.Identity.Level,
            ["count"] = m.Count,
            ["health"] = m.Rating.Health,
            ["rated"] = m.Rating.Rated,
            ["unrated"] = m.Rating.Unrated,
            ["her_bolt"] = !m.Rating.Rated ? null : new JsonObject
            {
                ["spell"] = best.Bolt.Name,
                ["after_her_vulnerability"] = best.Vulnerable,
                ["cast_chance"] = Round(best.CastChance, 4),
                ["land_chance"] = Round(best.LandChance, 4),
                ["mean_hit"] = Round(best.MeanHit),
                ["casts_to_kill"] = Round(best.CastsToKill, 2),
                ["seconds_per_kill"] = Round(best.SecondsPerKill, 2),
                ["mana_per_kill"] = Round(best.ManaPerKill),
                ["xp_per_kill"] = Round(best.XpPerKill, 0),
                ["xp_per_second_of_killing"] = Round(best.XpPerSecond),
                ["source"] = "GroupMember.Of: her best bolt line of every element and level she holds, against what the kind casts on itself (docs/rating.md, \"Her bolt on it\")",
            },
            ["its_own_magic"] = new JsonObject
            {
                ["heal_per_second"] = Round(m.Magic.HealPerSecond, 2),
                ["buff_casts_per_second"] = Round(m.Magic.BuffsPerSecond, 3),
                ["regeneration_factor"] = Round(m.Magic.RegenFactor, 2),
                ["magic_defence_add"] = Round(m.Magic.MagicDefenceAdd),
                ["source"] = "TargetMagic.Of: its heals, protections, Magic Defense and Regeneration spells on itself",
            },
            ["on_her"] = new JsonObject
            {
                ["damage_per_second"] = Round(m.Incoming.PerSecond, 2),
                ["melee_per_second"] = Round(m.Incoming.Melee.PerSecond, 2),
                ["spells_per_second"] = Round(m.Incoming.Spells.PerSecond, 2),
                ["p95_hit"] = Round(m.Incoming.P95Hit),
                ["largest_hit"] = Round(m.Incoming.LargestHit),
                ["pace_m_per_s"] = m.Incoming.PaceMetresPerSecond is { } pace ? Round(pace, 2) : null,
                ["wake_m"] = Round(m.Incoming.WakeMetres),
                ["source"] = "Incoming.Of: one of it on her, its attacks timed from the dats (docs/rating.md, \"Its damage on her\")",
            },
        };
    }

    private static double? Round(double value, int digits = 1) => double.IsFinite(value) ? Math.Round(value, digits) : null;

    private static CreatureCapabilities? KindOf(string name) =>
        uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var wcid)
            ? Bestiary.Find(wcid)
            : Bestiary.All.Where(k => string.Equals(k.Identity.Name, name, StringComparison.OrdinalIgnoreCase)).OrderBy(k => k.Wcid).FirstOrDefault();

    // Her sheet for a rate call: the game's last write of her live sheet, or the saved sheet.json the call names.
    private (HerSheet? Sheet, string Source, string? Refusal) Sheet(JsonObject args, HerTables tables)
    {
        if (Arg(args, "sheet_file") is { } file)
        {
            if (!Path.IsPathFullyQualified(file) || !string.Equals(Path.GetFileName(file), "sheet.json", StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                return (null, string.Empty, "bad-args: sheet_file is the full path of a sheet.json the fight simulator wrote (tools\\fight-sim.ps1 sheet --sheet-file)");
            }

            try
            {
                var json = File.ReadAllText(file);
                return (HerSheetFile.FromJson(json, tables), "the saved sheet.json the call named (HerSheetFile.FromJson)", null);
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or KeyNotFoundException or InvalidOperationException or IOException)
            {
                return (null, string.Empty, "bad-sheet: the file is not a sheet the rating reads: " + e.Message);
            }
        }

        var live = Path.Combine(_run.Directory, RatingPlay.SheetFileName);
        if (!File.Exists(live))
        {
            return (null, string.Empty, $"no-live-sheet: the run folder holds no {RatingPlay.SheetFileName}: the game writes it at her buff cycle when started with --rating-in-play=report or on; or pass sheet_file");
        }

        try
        {
            var age = _clock.GetUtcNow() - File.GetLastWriteTimeUtc(live);
            return (HerSheetJson.Read(File.ReadAllText(live), tables), string.Create(CultureInfo.InvariantCulture, $"her live sheet as the game wrote it at her last rated buff cycle, {Math.Max(0, age.TotalMinutes):0} minutes ago ({RatingPlay.SheetFileName}; HerSheetLive.FromState)"), null);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or IOException)
        {
            return (null, string.Empty, "bad-sheet: " + RatingPlay.SheetFileName + " does not read: " + e.Message);
        }
    }

    private ToolAnswer RateGround(string key)
    {
        var path = Path.Combine(_run.Directory, RatingPlay.PickFileName);
        if (!File.Exists(path))
        {
            return ToolAnswer.Refused($"no-ground-rating: the run folder holds no {RatingPlay.PickFileName}: the game rates the grounds it knows at her buff cycle when started with --rating-in-play=report or on (a ground needs its dungeon map, built from the dats in the game)");
        }

        JsonObject? file;
        try
        {
            file = JsonNode.Parse(File.ReadAllText(path)) as JsonObject;
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException)
        {
            return ToolAnswer.Refused("bad-file: " + RatingPlay.PickFileName + " does not read: " + e.Message);
        }

        var row = (file?["grounds"] as JsonArray)?.FirstOrDefault(g => string.Equals(Str(g?["key"]), key, StringComparison.OrdinalIgnoreCase));
        if (row is null)
        {
            return ToolAnswer.Refused($"unknown-ground: the game's last rating holds no ground '{key}' (it rates the grounds it knows: the embedded ones and those of --autopilot-grounds-dir)");
        }

        return new ToolAnswer(CleanTree(new JsonObject
        {
            ["ground"] = row.DeepClone(),
            ["pick"] = file!["pick"]?.DeepClone(),
            ["character"] = file["character"]?.DeepClone(),
            ["level"] = file["level"]?.DeepClone(),
            ["rated_utc"] = file["utc"]?.DeepClone(),
            ["buff_cycle"] = file["buff_cycle"]?.DeepClone(),
            ["source"] = file["source"]?.DeepClone(),
            ["todos"] = file["todos"]?.DeepClone(),
        }));
    }

    private async Task<ToolAnswer> SimulateAnswer(JsonObject args, CancellationToken cancel)
    {
        if (Arg(args, "job") is { } id)
        {
            SimulateJob? job;
            lock (_rateGate)
            {
                job = _simulate;
            }

            if (job is null || job.Id != id)
            {
                return ToolAnswer.Refused($"unknown-job: no simulator job '{id}' (the server keeps the last one only)");
            }

            var wait = Math.Clamp(IntArg(args, "wait_s") ?? 0, 0, SimulateMaxWaitSeconds);
            if (wait > 0 && !job.Process.HasExited)
            {
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
                limit.CancelAfter(TimeSpan.FromSeconds(wait));
                try
                {
                    await job.Process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
                {
                    // the wait's own limit: the answer says the job still runs
                }
            }

            return SimulateState(job);
        }

        var (creature, pack, set, her) = (Arg(args, "creature"), Arg(args, "pack"), Arg(args, "set"), Arg(args, "her"));
        if ((creature is null) == (pack is null))
        {
            return ToolAnswer.Refused("bad-args: give creature or pack (or job, to read a job)");
        }

        if ((creature is not null && !CreatureArg.IsMatch(creature)) || (pack is not null && !PackArg.IsMatch(pack)) || (set is not null && !SetArg.IsMatch(set)) || (her is not null && !CreatureArg.IsMatch(her)))
        {
            return ToolAnswer.Refused("bad-args: creature and her are a name or a number; pack is like '11x3,22510x2'; set is like 'War Magic=420,health=300,level=80'");
        }

        var script = SimulateCommand.Script ?? FindFightSim();
        if (script is null || !File.Exists(script))
        {
            return ToolAnswer.Refused("no-simulator: tools\\fight-sim.ps1 was not found above the run folder or this program; the simulator is a tool of the checkout, not of the game");
        }

        lock (_rateGate)
        {
            if (_simulate is { Process.HasExited: false } running)
            {
                return ToolAnswer.Refused($"busy: the simulator job {running.Id} still runs ({running.Line}); read it with job, one job at a time");
            }

            _simulate?.Process.Dispose();
            var start = new ProcessStartInfo(SimulateCommand.Program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Path.GetDirectoryName(script)!)! };
            foreach (var argument in new[] { "-NoProfile", "-File", script, "matchup" })
            {
                start.ArgumentList.Add(argument);
            }

            if (creature is not null)
            {
                start.ArgumentList.Add(creature);
            }
            else
            {
                start.ArgumentList.Add("--pack");
                start.ArgumentList.Add(pack!);
            }

            var who = her ?? Str(F(Picture().Status, "character", "name"));
            if (who is not null && CreatureArg.IsMatch(who))
            {
                start.ArgumentList.Add("--her");
                start.ArgumentList.Add(who);
            }

            if (set is not null)
            {
                start.ArgumentList.Add("--set");
                start.ArgumentList.Add(set);
            }

            var line = "fight-sim matchup " + string.Join(' ', start.ArgumentList.Skip(4).Select(a => a.Contains(' ', StringComparison.Ordinal) ? '"' + a + '"' : a));
            Process process;
            try
            {
                process = Process.Start(start) ?? throw new InvalidOperationException("the process did not start");
            }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                return ToolAnswer.Refused("no-simulator: " + SimulateCommand.Program + " did not start: " + e.Message);
            }

            try
            {
                process.PriorityClass = ProcessPriorityClass.BelowNormal; // every simulator run starts below normal (CLAUDE.md, "Live runs")
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                // it ended before the priority was set: its output says what happened
            }

            var job = new SimulateJob(process, Guid.NewGuid().ToString("N")[..8], line, _clock.GetTimestamp());
            void Keep(string? text)
            {
                if (text is not null)
                {
                    lock (job.Output)
                    {
                        job.Output.AppendLine(text);
                    }
                }
            }

            process.OutputDataReceived += (_, e) => Keep(e.Data);
            process.ErrorDataReceived += (_, e) => Keep(e.Data);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            _ = Task.Run(async () =>
            {
                try
                {
                    await process.WaitForExitAsync().WaitAsync(SimulateLimit).ConfigureAwait(false);
                }
                catch (TimeoutException)
                {
                    job.TimedOut = true;
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException)
                    {
                        // it ended as the limit ran out
                    }
                }
            }, CancellationToken.None);
            _simulate = job;
            return SimulateState(job);
        }
    }

    private ToolAnswer SimulateState(SimulateJob job)
    {
        var done = job.Process.HasExited;
        string text;
        lock (job.Output)
        {
            text = job.Output.ToString();
        }

        var cut = text.Length > SimulateOutputChars;
        return new ToolAnswer(CleanTree(new JsonObject
        {
            ["job"] = job.Id,
            ["ran"] = job.Line,
            ["state"] = job.TimedOut ? "stopped-at-the-limit" : done ? "done" : "running",
            ["exit_code"] = done ? job.Process.ExitCode : null,
            ["seconds"] = Math.Round(_clock.GetElapsedTime(job.Started).TotalSeconds, 1),
            ["limit_s"] = SimulateLimit.TotalSeconds,
            ["output"] = cut ? text[^SimulateOutputChars..] : text,
            ["truncated"] = cut,
            ["note"] = "planning only: the simulator plays the character as last saved, read-only; her own choices read the rating (rate), never this",
        }));
    }

    // tools\fight-sim.ps1 of the checkout that holds the run folder (cache/avatar/<run>), or of the one this program was built in.
    private string? FindFightSim()
    {
        foreach (var from in new[] { _run.Directory, AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(Path.GetFullPath(from)); dir is not null; dir = dir.Parent)
            {
                var script = Path.Combine(dir.FullName, "tools", "fight-sim.ps1");
                if (File.Exists(script))
                {
                    return script;
                }
            }
        }

        return null;
    }
}
