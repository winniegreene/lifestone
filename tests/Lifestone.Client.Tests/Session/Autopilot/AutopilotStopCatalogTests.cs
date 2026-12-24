using System.Text;
using System.Text.RegularExpressions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The guard of docs/autopilot-rules.md, "A run never ends for doing badly": every way the autopilot can end a run as a failure is listed here with its reason, and a new one fails this test until it is listed. The scan reads the
/// sources: each call of the scenario's stop (<c>Stop</c> and the wrappers <c>TaskStop</c>, <c>DenRunStop</c>, <c>AuditStop</c>, <c>LastResortStop</c>) in the partials of <c>AutopilotScenario</c>, less those whose
/// <c>ok</c> is the literal <c>true</c>, and each <c>Stopped?.Invoke</c> of the host. A stop's name is its first argument as written. A failure stop belongs here only when the game cannot go on (out of the world with every
/// reconnect failed, a state the code has no way out of), when it is the operator's stop, the time limit or the goal, or when it is a give-up still waiting on a ruling (<see cref="Kind.GiveUp"/>, each named in the
/// change that listed it). Everything else sets its objective aside for one buff cycle and goes on.
/// </summary>
public sealed class AutopilotStopCatalogTests
{
    /// <summary>Why a failure stop may end a run.</summary>
    public enum Kind
    {
        /// <summary>The game cannot go on: out of the world, a state with no way out, the machinery itself broken.</summary>
        CannotGoOn,

        /// <summary>The death, the body apart from the server's, or the last resort after the way home failed: safety stops of her life.</summary>
        Safety,

        /// <summary>The recovery budget or the repeat rule of a station failure: the bound of the fixes the run tries for a failure no rule sets aside.</summary>
        Budget,

        /// <summary>The operator's order ends with its own result (a task run is one order), the minutes budget, the ladder's own decision.</summary>
        Finish,

        /// <summary>A give-up that breaks the rule and is not fixed yet: listed so it stays seen, each with the recommendation in its reason. None is listed now; the kind stays for the next one found.</summary>
        GiveUp,
    }

    private const string ScenarioDir = "src/Lifestone.Client/Session/Autopilot";

    private static readonly (string Key, Kind Kind, string Why)[] Allowed =
    [
        ("AutopilotScenario.BodyApart.cs|Stop|BodyApartStop", Kind.Safety, "her body and the server's stay apart after the rejoin's tries: no move is safe"),
        ("AutopilotScenario.Connection.cs|Stop|OrphanedLoginStop", Kind.CannotGoOn, "the login is orphaned past its relogins: not in the world"),
        ("AutopilotScenario.DenRun.cs|TaskStop|ended", Kind.Finish, "the den run order of one attempt ended before this known state"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunPrefix + \"cut\"", Kind.Finish, "the den run order of one attempt was cut"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|string.Create(c, $\"{DenRunStation.RefusedPrefix}level:{q.Level}<{DenRunStation.MinLevel}\")", Kind.Finish, "the den run order is refused under its level"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunStation.RefusedPrefix + \"bot-off\"", Kind.Finish, "the den run order is refused with the buff bot off"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunStation.RefusedPrefix + \"bot-word:\" + BotProfile.Key", Kind.Finish, "the den run order is refused without every protection"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunPrefix + \"trip:cut-again\"", Kind.Finish, "the den run order's trip was cut past its bound"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunPrefix + \"trip:not-made\"", Kind.Finish, "the den run order is not begun on an unsold pack"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunStation.RefusedPrefix + \"not-home\"", Kind.Finish, "the den run order starts only from home"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|DenRunPrefix + \"pass:not-made\"", Kind.Finish, "the den run order is not begun half buffed"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|string.Create(c, $\"{DenRunStation.RefusedPrefix}bot-lines:{up}of{_botReads.Count}\")", Kind.Finish, "the den run order is refused with the bot's lines not fresh"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|refused", Kind.Finish, "the den run order is refused without the tie and recall spells"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|string.Create(c, $\"{DenRunStation.RefusedPrefix}burden:{burden:0}\")", Kind.Finish, "the den run order is refused over its burden"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|name", Kind.Finish, "the den run order's station failed, or she died on it: one attempt"),
        ("AutopilotScenario.DenRun.cs|DenRunStop|name", Kind.Finish, "the den run order's station failed, or she died on it: one attempt"),
        ("AutopilotScenario.DenRun.cs|TaskStop|name", Kind.Finish, "DenRunStop's own call: its ok and name are its caller's, listed above"),
        ("AutopilotScenario.Jobs.cs|TaskStop|\"failed:quest:\" + key + \":cut-again\"", Kind.Finish, "the quest task order was cut past its bound"),
        ("AutopilotScenario.Jobs.cs|TaskStop|failed", Kind.Finish, "the quest task order's station failed after its recovery"),
        ("AutopilotScenario.Jobs.cs|TaskStop|\"failed:quest:\" + key + \":not-in-catalog\"", Kind.CannotGoOn, "the quest task names a quest no file holds"),
        ("AutopilotScenario.Jobs.cs|TaskStop|\"failed:errand:given-up\"", Kind.Finish, "the errand task order's trip was given up after its retry"),
        ("AutopilotScenario.Jobs.cs|TaskStop|\"failed:errand:cut-again\"", Kind.Finish, "the errand task order's trip was cut past its bound"),
        ("AutopilotScenario.Jobs.cs|Stop|stop", Kind.Finish, "TaskStop's own call: its ok and name are its caller's, listed above"),
        ("AutopilotScenario.Ladder.cs|Stop|\"failed:rung-ground-mismatch:\" + decision.Rung!.Key", Kind.CannotGoOn, "the host built the run on another ground than the rung's: the host rebuilds it on the rung's"),
        ("AutopilotScenario.Ladder.cs|Stop|stop", Kind.Finish, "the ladder's decision at the cycle's check: rung-moved (ok), or rung-quest, rung-pending, rung-unfightable, ladder-top: no ground to hunt at her level"),
        ("AutopilotScenario.Ladder.cs|Stop|\"failed:rung-bolt-line:\" + rung.Key", Kind.CannotGoOn, "the ladder's data names no bolt line for the rung's element: a data defect"),
        ("AutopilotScenario.Ladder.cs|Stop|choice.Decision.Stop!", Kind.Finish, "the way out's ladder decision: a rung move, ok"),
        ("AutopilotScenario.LastResort.cs|LastResortStop|\"wrong-home\"", Kind.Finish, "the final sanctuary teleport landed away from home, so the requested stop cannot report a safe return"),
        ("AutopilotScenario.cs|LastResortStop|\"no-link\"", Kind.Finish, "the final spell recall was refused and the sanctuary command could not start"),
        ("AutopilotScenario.LastResort.cs|LastResortStop|LastResortReason(outcome)", Kind.Safety, "the last resort's recall after the failed way home did not land"),
        ("AutopilotScenario.LastResort.cs|LastResortStop|\"not-arrived\"", Kind.Safety, "the last resort's teleport did not place her"),
        ("AutopilotScenario.LastResort.cs|LastResortStop|decided.Reason!", Kind.Safety, "the last resort could not be cast while busy"),
        ("AutopilotScenario.LastResort.cs|LastResortStop|decided.Reason!", Kind.Safety, "the last resort is refused by its rule"),
        ("AutopilotScenario.LastResort.cs|Stop|stop", Kind.Safety, "LastResortStop's own call, listed above"),
        ("AutopilotScenario.cs|Stop|\"failed:no-eligible-hunt\"", Kind.CannotGoOn, "no allowed and survivable hunting plan at departure"),
        ("AutopilotScenario.cs|Stop|NoSwingStop", Kind.CannotGoOn, "the character swings a weapon and the hunt cannot swing one: there is no fight to walk out to"),
        ("AutopilotScenario.cs|Stop|\"failed:known-state:not-in-world\"", Kind.CannotGoOn, "the autopilot was started out of the world"),
        ("AutopilotScenario.cs|Stop|MinutesBudgetStop", Kind.Finish, "the minutes budget is used before the start"),
        ("AutopilotScenario.cs|Stop|\"failed:known-state:not-present\"", Kind.CannotGoOn, "the player is not present in the world"),
        ("AutopilotScenario.cs|Stop|\"failed:known-state:elsewhere\"", Kind.CannotGoOn, "the recall home left her neither home nor on the ground: no place the code knows"),
        ("AutopilotScenario.cs|Stop|$\"failed:{StateName(state)}:factory\"", Kind.CannotGoOn, "the station factory made no station"),
        ("AutopilotScenario.cs|Stop|$\"failed:{StateName(_state)}:unknown\"", Kind.CannotGoOn, "a state with no arrow out"),
        ("AutopilotScenario.cs|Stop|NoBindStop", Kind.CannotGoOn, "no lifestone bind after the bind station: no way home"),
        ("AutopilotScenario.cs|Stop|stop", Kind.Finish, "AuditStop's own call, listed under its caller (the portal gap)"),
        ("AutopilotScenario.cs|AuditStop|StartupAudit.PortalGapStop", Kind.CannotGoOn, "the ground's portal is untied and no route reaches it: no way to the ground"),
        ("AutopilotScenario.cs|Stop|stop", Kind.CannotGoOn, "the rung change's plan names a stop no retry changes (a gate, a plan TODO, its precondition)"),
        ("AutopilotScenario.cs|Stop|RungNotInGroundStop", Kind.CannotGoOn, "the rung change ended well but she is not in the ground"),
        ("AutopilotScenario.cs|Stop|\"failed:fight:ended-unasked\"", Kind.CannotGoOn, "the open-ended fight ended unasked: a state the code has no way out of"),
        ("AutopilotScenario.cs|Stop|\"failed:fight:unrouted-reason:\" + JourneyVerdict.Token(reason.Name)", Kind.CannotGoOn, "the fight ended for a reason the autopilot never asks"),
        ("AutopilotScenario.cs|Stop|\"failed:trip:\" + JourneyVerdict.Token(why ?? \"failed\")", Kind.Safety, "the trip failed with the third death, the owner's stop; a logistics stop is given up for the cycle"),
        ("AutopilotScenario.cs|Stop|\"failed:death:\" + JourneyVerdict.Token(why ?? \"failed\")", Kind.Safety, "the death station failed with its corpse answered, or the third death"),
        ("AutopilotScenario.cs|Stop|BodyLostStop", Kind.Safety, "two tries at her body did not get it back: the only stop of a death, never for a count of deaths"),
        ("AutopilotScenario.cs|Stop|stop", Kind.Budget, "a station failure past the cycle's recoveries"),
        ("AutopilotScenario.cs|Stop|stop", Kind.Budget, "the same failure from the same cell after the settle and the step"),
        ("AutopilotScenario.cs|Stop|stop", Kind.Budget, "the typed fix's retry failed with the same reason"),
        ("AutopilotScenario.cs|Stop|stop", Kind.Budget, "a typed fix past the cycle's recoveries"),
        ("AutopilotScenario.cs|Stop|retry.Stop", Kind.Budget, "the typed fix could not be made"),
        ("AutopilotScenario.cs|Stop|\"watchdog:\" + StateName(state)", Kind.Budget, "a state over its bound past the cycle's recoveries"),
        ("AutopilotScenario.cs|Stop|NoReconnectStop", Kind.CannotGoOn, "out of the world and the host gives no reconnect"),
        ("AutopilotScenario.cs|Stop|ReconnectFailedStop", Kind.CannotGoOn, "out of the world and every reconnect failed"),
        ("AutopilotScenario.cs|Stop|final.Name", Kind.Finish, "the stop asked before the recall home ends by its own name and ok"),
        ("AutopilotHostLogic.cs|Stopped|scenario.StopName ?? \"stopped\"", Kind.Finish, "the host passes on the scenario's own stop, listed above"),
        ("AutopilotHostLogic.cs|Stopped|loop ? MoveOnLoopStop : \"failed:rung-restart-refused\"", Kind.CannotGoOn, "the move-on restart was refused or loops: the host has no run to start"),
        ("AutopilotHostLogic.cs|Stopped|HaltReason", Kind.Finish, "the operator's kill switch"),
        ("AutopilotScenario.cs|Stop|ruled", Kind.Finish, "the stop rule's own stop; it is a failure only for restock-grant-failed:<line>, the end the owner's restock = grant asks when the item verb and its one recovery leave a line under its keep (docs/session.md section 220)"),
    ];

    [Fact]
    public void Every_failure_stop_of_the_autopilot_is_listed_with_its_reason()
    {
        var found = Scan(RepoRoot());
        var listed = Allowed.Select(a => a.Key).ToList();
        var unlisted = Missing(found, listed);
        var stale = Missing(listed, found);
        Assert.True(
            unlisted.Count == 0 && stale.Count == 0,
            "A run never ends for doing badly (docs/autopilot-rules.md): a failure stop sets its objective aside for one buff cycle unless the game cannot go on.\n"
            + (unlisted.Count == 0 ? string.Empty : "New failure stops, not listed: set the objective aside instead, or list each with its reason in AutopilotStopCatalogTests.Allowed:\n  " + string.Join("\n  ", unlisted) + "\n")
            + (stale.Count == 0 ? string.Empty : "Listed but gone from the sources: delete them from the list:\n  " + string.Join("\n  ", stale)));
    }

    [Fact]
    public void The_scan_reads_calls_not_declarations_comments_or_ok_stops()
    {
        const string source = """
            public sealed partial class AutopilotScenario
            {
                private ScenarioStatus Stop(string stop, bool ok, string why) => default;
                // return Stop("in-a-comment", ok: false, "x");
                private ScenarioStatus A() => Stop("failed:" + Token("a, b"), ok: false, $"why {(x ? "(" : ")")}");
                private ScenarioStatus B() => Stop(asked, ok: true, "the operator");
                private ScenarioStatus C() => TaskStop(name, ok, why);
                private ScenarioStatus D() => fight.RequestStop(FightStopReason.HuntCut) ?? LastResortRule.Stop("x");
                private ScenarioStatus E() => DenRunStop(DenRunTiedStop, "linked", ok: true);
            }
            """;
        Assert.Equal(["X.cs|Stop|\"failed:\" + Token(\"a, b\")", "X.cs|TaskStop|name"], ScanFile("X.cs", source, host: false));
        Assert.Equal(["H.cs|Stopped|HaltReason"], ScanFile("H.cs", "Stopped?.Invoke(HaltReason); // Stopped?.Invoke(\"x\")", host: true));
    }

    private static List<string> Missing(IEnumerable<string> from, IEnumerable<string> against)
    {
        var left = against.GroupBy(k => k, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        var missing = new List<string>();
        foreach (var key in from)
        {
            if (left.TryGetValue(key, out var n) && n > 0)
            {
                left[key] = n - 1;
            }
            else
            {
                missing.Add(key);
            }
        }

        return missing;
    }

    private static List<string> Scan(string root)
    {
        var keys = new List<string>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(root, ScenarioDir), "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(path);
            var name = Path.GetFileName(path);
            if (text.Contains("partial class AutopilotScenario", StringComparison.Ordinal))
            {
                keys.AddRange(ScanFile(name, text, host: false));
            }
            else if (text.Contains("partial class AutopilotHostLogic", StringComparison.Ordinal))
            {
                keys.AddRange(ScanFile(name, text, host: true));
            }
        }

        return keys;
    }

    private static readonly Regex StopCall = new(@"(?<![\w.])(Stop|TaskStop|DenRunStop|AuditStop|LastResortStop)\(", RegexOptions.CultureInvariant);
    private static readonly Regex HostCall = new(@"(?<![\w.])Stopped\?\.Invoke\(", RegexOptions.CultureInvariant);
    private static readonly Regex WordBefore = new(@"(\w+)\??$", RegexOptions.CultureInvariant);

    /// <summary>The failure stops <paramref name="text"/> calls, each as <c>file|method|first argument</c> (whitespace folded).</summary>
    private static List<string> ScanFile(string name, string text, bool host)
    {
        var code = Lexer.Uncomment(text);
        var keys = new List<string>();
        foreach (Match m in (host ? HostCall : StopCall).Matches(code))
        {
            var lineStart = code.LastIndexOf('\n', m.Index) + 1;
            if (WordBefore.Match(code[lineStart..m.Index].TrimEnd()) is { Success: true } w && w.Groups[1].Value != "return")
            {
                continue; // a declaration: `ScenarioStatus Stop(`
            }

            var args = Lexer.Arguments(code, m.Index + m.Length);
            if (args.Count == 0 || args.Any(a => a is "ok: true") || (!host && args.Count >= 2 && args[1] == "true"))
            {
                continue; // not a failure
            }

            keys.Add($"{name}|{(host ? "Stopped" : m.Groups[1].Value)}|{args[0]}");
        }

        return keys;
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Lifestone.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("no repository root");
    }

    /// <summary>A C# reader just deep enough for the scan: strings (plain, verbatim, interpolated with their holes), chars and comments.</summary>
    private static class Lexer
    {
        /// <summary><paramref name="s"/> with every comment blanked (newlines kept), strings untouched.</summary>
        public static string Uncomment(string s)
        {
            var b = new StringBuilder(s);
            var i = 0;
            while (i < s.Length)
            {
                if (s.AsSpan(i).StartsWith("//"))
                {
                    var end = s.IndexOf('\n', i);
                    end = end < 0 ? s.Length : end;
                    for (var k = i; k < end; k++)
                    {
                        b[k] = ' ';
                    }

                    i = end;
                }
                else if (s.AsSpan(i).StartsWith("/*"))
                {
                    var end = s.IndexOf("*/", i, StringComparison.Ordinal) + 2;
                    for (var k = i; k < end; k++)
                    {
                        b[k] = s[k] == '\n' ? '\n' : ' ';
                    }

                    i = end;
                }
                else
                {
                    i = SkipToken(s, i);
                }
            }

            return b.ToString();
        }

        /// <summary>The top-level arguments of the call whose '(' ends at <paramref name="i"/>, each trimmed with its whitespace folded.</summary>
        public static List<string> Arguments(string s, int i)
        {
            var args = new List<string>();
            var start = i;
            var depth = 0;
            while (i < s.Length)
            {
                var c = s[i];
                if (c is '"' or '$' or '@' or '\'' && IsLiteralStart(s, i))
                {
                    i = SkipToken(s, i);
                    continue;
                }

                if (c is '(' or '[' or '{')
                {
                    depth++;
                }
                else if (c is ')' or ']' or '}')
                {
                    if (depth == 0)
                    {
                        Add(s[start..i]);
                        return args;
                    }

                    depth--;
                }
                else if (c == ',' && depth == 0)
                {
                    Add(s[start..i]);
                    start = i + 1;
                }

                i++;
            }

            return args;

            void Add(string arg)
            {
                var folded = Regex.Replace(arg.Trim(), @"\s+", " ");
                if (folded.Length > 0)
                {
                    args.Add(folded);
                }
            }
        }

        private static bool IsLiteralStart(string s, int i) => s[i] switch
        {
            '"' or '\'' => true,
            '$' or '@' => i + 1 < s.Length && (s[i + 1] == '"' || (s[i + 1] is '$' or '@' && i + 2 < s.Length && s[i + 2] == '"')),
            _ => false,
        };

        /// <summary>The index after the token at <paramref name="i"/>: a whole string or char literal, else one character.</summary>
        private static int SkipToken(string s, int i)
        {
            if (!IsLiteralStart(s, i))
            {
                return i + 1;
            }

            if (s[i] == '\'')
            {
                i++;
                while (i < s.Length && s[i] != '\'')
                {
                    i += s[i] == '\\' ? 2 : 1;
                }

                return i + 1;
            }

            var (interpolated, verbatim) = (false, false);
            while (s[i] is '$' or '@')
            {
                interpolated |= s[i] == '$';
                verbatim |= s[i] == '@';
                i++;
            }

            if (s.AsSpan(i).StartsWith("\"\"\""))
            {
                var close = s.IndexOf("\"\"\"", i + 3, StringComparison.Ordinal);
                return close < 0 ? s.Length : close + 3; // a raw string: the scan's sources hold none with holes
            }

            i++;
            while (i < s.Length)
            {
                var c = s[i];
                if (c == '\\' && !verbatim)
                {
                    i += 2;
                }
                else if (c == '"')
                {
                    if (verbatim && i + 1 < s.Length && s[i + 1] == '"')
                    {
                        i += 2;
                        continue;
                    }

                    return i + 1;
                }
                else if (interpolated && c == '{')
                {
                    if (i + 1 < s.Length && s[i + 1] == '{')
                    {
                        i += 2;
                        continue;
                    }

                    i = SkipHole(s, i + 1);
                }
                else
                {
                    i++;
                }
            }

            return i;
        }

        /// <summary>The index after the '}' that closes the interpolation hole starting at <paramref name="i"/>.</summary>
        private static int SkipHole(string s, int i)
        {
            var depth = 0;
            while (i < s.Length)
            {
                var c = s[i];
                if (IsLiteralStart(s, i))
                {
                    i = SkipToken(s, i);
                    continue;
                }

                if (c is '(' or '[' or '{')
                {
                    depth++;
                }
                else if (c is ')' or ']' or '}')
                {
                    if (depth == 0 && c == '}')
                    {
                        return i + 1;
                    }

                    depth--;
                }

                i++;
            }

            return i;
        }
    }
}
