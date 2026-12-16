using System.Text.Json;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// M7 slice S3 (docs/instructions.md sections 3 and 8): the instruction registry and the command registry stay one picture. Every built kind binds to a built command and every job command is bound by a kind; every stub kind binds to
/// a stub of the same TODO, or to no command yet; the commands table in <c>docs/commands.md</c> is the registry's, row by row; the instructions and the MCP server never drive her themselves (no <c>Actions.</c>, no
/// <c>PlayerTools.</c>); and only the runner and the instructions build a scenario order.
/// </summary>
public sealed class InstructionRegistryRepositoryTests
{
    private const string InstructionsFolder = "src/Lifestone.Client/Session/Autopilot/Instructions/";
    private const string McpFolder = "src/Lifestone.Mcp/";
    private const string RunnerFile = "src/Lifestone.Client/Session/Autopilot/Commands/CommandRunner.cs";
    private const string CommandsDoc = "docs/commands.md";

    /// <summary>The runner's job actions: the commands a kind must bind (the answers and the controls are no kind's).</summary>
    private static readonly CommandAction[] JobActions = [CommandAction.Trip, CommandAction.Rebuff, CommandAction.Quest, CommandAction.Home, CommandAction.Ladder, CommandAction.DenRun, CommandAction.Errand, CommandAction.Hunt, CommandAction.Villa, CommandAction.Retrieve, CommandAction.Discard];

    /// <summary>
    /// The policy's chat lines, each a set of the policy body (<see cref="PolicyBody.Read"/>; docs/instructions.md section 4, "Pins and keeps"): a policy order is a body, not a kind, so no kind binds them; the chat line and the
    /// desk's order run one path (<see cref="CommandRunner.Policy"/>).
    /// </summary>
    private static readonly string[] PolicyLines = ["pin", "unpin", "keep", "unkeep"];

    /// <summary>
    /// Every built kind's items, one per line form it can bind: a new built kind must add its own here. The town errands' places, vendors, wares and targets are read from the catalogs (<see cref="PlaceStands"/>, the quest files);
    /// the equip's guid is a placeholder (the line form only: whether it is held is the take's). The hunt's ground is the catalog's first the fight can hunt, and its counts are placeholders.
    /// </summary>
    private static IEnumerable<(string Kind, string Item)> Examples()
    {
        (string, string)[] fixedRows =
        [
            ("trip", """{"do":"trip"}"""),
            ("sell", """{"do":"sell"}"""),
            ("restock", """{"do":"restock"}"""),
            ("learn", """{"do":"learn"}"""),
            ("learn", """{"do":"learn","what":"plan"}"""),
            ("rebuff", """{"do":"rebuff"}"""),
            ("rebuff", """{"do":"rebuff","target":"bot"}"""),
            ("quest", """{"do":"quest","key":"tusk-female"}"""),
            ("quest", """{"do":"quest","key":"tusk-female","from_step":2}"""),
            ("home", """{"do":"home"}"""),
            ("ladder", """{"do":"ladder"}"""),
            ("den", """{"do":"den"}"""),
            ("villa", """{"do":"villa","until":"step"}"""),
            ("villa", """{"do":"villa","until":"owned"}"""),
            ("retrieve", """{"do":"retrieve","items":"0x80001234"}"""),
            ("retrieve", """{"do":"retrieve","items":"0x80001234,0x80005678"}"""),
            ("discard", """{"do":"discard","items":"0x80001234,0x80005678"}"""),
        ];
        foreach (var row in fixedRows)
        {
            yield return row;
        }

        var vendor = PlaceStands.Vendors.First(v => v.Stand is not null && v.Sells.Count > 0 && PlaceStands.VendorRefusal(v.Key) is null);
        var ware = vendor.Sells[0].Wcid;
        var npc = PlaceStands.Targets.First(t => t.Stand is not null).Key;
        var use = Lifestone.Client.Session.Quests.QuestCatalog.Get("pathwarden").Steps.First(s => s.Kind == Lifestone.Client.Session.Quests.QuestStepKind.Use && s.Item is not null); // the chest and its supply key, a use with a check
        var chest = PlaceStands.Targets.Single(t => t.Wcid == use.Target!.Wcid).Key;
        yield return ("go", $$"""{"do":"go","place":"{{vendor.PlaceKey}}"}""");
        yield return ("go", $$"""{"do":"go","npc":"{{npc}}"}""");
        yield return ("get", $$"""{"do":"get","wcid":{{ware}},"have":1}""");
        yield return ("get", $$"""{"do":"get","wcid":{{ware}},"have":1,"from":"vendor"}""");
        yield return ("buy", $$"""{"do":"buy","wcid":{{ware}},"have":2}""");
        yield return ("buy", $$"""{"do":"buy","wcid":{{ware}},"have":2,"vendor":"{{vendor.Key}}"}""");
        yield return ("equip", """{"do":"equip","guid":"0x80001234"}""");
        yield return ("equip", $$"""{"do":"equip","wcid":{{ware}}}""");
        yield return ("use", $$"""{"do":"use","target":"{{chest}}","item":{{use.Item!.Wcid}}}""");
        yield return ("give", $$"""{"do":"give","target":"{{npc}}","item":{{ware}}}""");

        var ground = Lifestone.Client.Session.Grounds.GroundCatalog.All.First(g => Lifestone.Client.Session.Autopilot.AutopilotScenario.GroundRefusal(g.Key) is null).Key;
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"minutes","n":45}""");
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"kills","n":200}""");
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"level","n":30}""");
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"item","n":1,"wcid":{{ware}}}""");
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"tapers"}""");
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"kills","n":200,"tries":3}""");
        yield return ("hunt", $$"""{"do":"hunt","ground":"{{ground}}","until":"item","n":1,"wcid":{{ware}},"tries":10}""");
    }

    private static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    [Fact]
    public void Every_built_kind_binds_a_built_command_and_every_job_command_is_bound_and_every_stub_shares_its_todo()
    {
        var registry = CommandRegistry.Default;
        Assert.Equal(InstructionKinds.All.Where(k => k.Built).Select(k => k.Name).Order(StringComparer.Ordinal), Examples().Select(e => e.Kind).Distinct().Order(StringComparer.Ordinal));

        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, item) in Examples())
        {
            var kind = InstructionKinds.Find(name)!;
            var spec = registry.Find(kind.Command);
            Assert.True(spec is { Built: true }, $"{name} binds to {kind.Command}, which is no built command");
            Assert.Equal(spec.Name, kind.Command); // its command's own name, not an alias
            Assert.Equal(spec.Group, kind.Group);

            var line = kind.Bind(Json(item));
            Assert.True(line.Line is not null, $"{item}: {line.Refusal}: {line.Detail}");
            Assert.True(CommandLine.TryParse(line.Line, out var request, out var error), $"{line.Line}: {error}");
            var command = registry.Find(request!.Name);
            Assert.True(command is { Built: true } && JobActions.Contains(command.Action), $"{item} binds '{line.Line}', which is no built job command");
            Assert.InRange(request.Args.Count, command.MinArgs, command.MaxArgs);
            Assert.Equal(spec.Action, command.Action); // quest-step is the quest row's: one action
            bound.Add(command.Name);
        }

        var jobs = registry.All.Where(s => s.Built && JobActions.Contains(s.Action)).Select(s => s.Name).ToList();
        Assert.NotEmpty(jobs);
        Assert.Empty(jobs.Except(bound, StringComparer.Ordinal)); // every built job command has a kind
        Assert.True(registry.All.Where(s => s.Built && !JobActions.Contains(s.Action)).All(s => s.Answered || s.Control), "a built command is neither a job, an answer nor a control");

        foreach (var kind in InstructionKinds.All.Where(k => !k.Built))
        {
            Assert.NotNull(kind.Todo);
            if (registry.Find(kind.Command) is { } stub)
            {
                Assert.False(stub.Built, $"{kind.Name} is a stub kind bound to the built command {stub.Name}");
                Assert.Equal(kind.Todo, stub.Todo);
            }
        }

        // The chat's stubs whose work is a kind's carry its TODO (wear is equip's), so no M7 TODO names a kind the registry lacks.
        foreach (var spec in registry.All.Where(s => s.Todo?.StartsWith("m7-instr-", StringComparison.Ordinal) == true))
        {
            var kind = InstructionKinds.Find(spec.Todo!["m7-instr-".Length..]);
            Assert.True(kind is { Built: false }, $"{spec.Name} carries {spec.Todo}, which is no stub kind");
        }
    }

    [Fact]
    public void The_policy_lines_are_built_and_the_policy_body_reads_each_of_their_sets()
    {
        var registry = CommandRegistry.Default;
        Assert.Equal(PolicyLines.Order(StringComparer.Ordinal), registry.All.Where(s => s.Action == CommandAction.Policy).Select(s => s.Name).Order(StringComparer.Ordinal));
        foreach (var name in PolicyLines)
        {
            var spec = registry.Find(name)!;
            Assert.True(spec is { Built: true, Answered: true, Control: false, Todo: null }, $"/{name} is no built line answered at once");
            Assert.Null(InstructionKinds.ForCommand(name)); // a body, not a kind
            var value = name.EndsWith("pin", StringComparison.Ordinal) ? "0x80001234" : "2434";
            var body = PolicyBody.Read(Json($$"""{"set":"{{name}}","value":"{{value}}"}"""));
            Assert.True(body.Refusal is null, $"{name}: {body.Refusal}: {body.Detail}"); // the desk's body reads the set the chat line runs
        }
    }

    [Fact]
    public void The_commands_table_in_the_docs_is_the_registrys_row_by_row()
    {
        var lines = CheckoutFiles.Lines(CheckoutFiles.ReadText(CommandsDoc));
        var head = Array.FindIndex(lines, l => l.StartsWith("| What the owner types |", StringComparison.Ordinal));
        Assert.True(head >= 0, $"{CommandsDoc} has no commands table");
        Assert.StartsWith("|---", lines[head + 1], StringComparison.Ordinal);

        var rows = new List<(int Line, string Name, string Built)>();
        for (var i = head + 2; i < lines.Length && lines[i].StartsWith('|'); i++)
        {
            var cells = Regex.Split(lines[i].Trim(), @"(?<!\\)\|")[1..^1].Select(c => c.Trim()).ToArray();
            Assert.True(cells.Length == 3, $"{CommandsDoc}:{i + 1}: a row has three cells");
            var name = Regex.Match(cells[0], @"^`/([a-z][a-z-]*)");
            Assert.True(name.Success, $"{CommandsDoc}:{i + 1}: the first cell starts with the command, `/name`");
            rows.Add((i + 1, name.Groups[1].Value, cells[2]));
        }

        var registry = CommandRegistry.Default;
        Assert.Equal(registry.All.Select(s => s.Name), rows.Select(r => r.Name).Distinct(StringComparer.Ordinal)); // every command, in the registry's order
        foreach (var (line, name, built) in rows)
        {
            var spec = registry.Find(name)!;
            Assert.Equal(name, spec.Name);
            if (spec.Built)
            {
                Assert.True(built.StartsWith("yes", StringComparison.Ordinal), $"{CommandsDoc}:{line}: /{name} is built: '{built}'");
            }
            else
            {
                Assert.True(built == $"stub `TODO({spec.Todo})`", $"{CommandsDoc}:{line}: /{name} is a stub of TODO({spec.Todo}): '{built}'");
            }
        }
    }

    [Fact]
    public void The_instructions_and_the_mcp_server_never_drive_her_themselves()
    {
        var drive = new Regex(@"Actions\.|PlayerTools\.", RegexOptions.CultureInvariant);
        var found = new List<string>();
        foreach (var folder in new[] { InstructionsFolder, McpFolder })
        {
            var files = CheckoutFiles.CSharpUnder(folder).ToList();
            Assert.True(files.Count > 0, $"no C# under {folder}: the scan would pass on nothing");
            foreach (var path in files)
            {
                var code = CheckoutFiles.Lines(CheckoutFiles.ReadCSharpCode(path));
                for (var i = 0; i < code.Length; i++)
                {
                    if (drive.IsMatch(code[i]))
                    {
                        found.Add($"{path}:{i + 1}");
                    }
                }
            }
        }

        Assert.True(found.Count == 0, "orders choose and owners act (docs/instructions.md section 8): these lines drive her directly:\n" + string.Join('\n', found));
    }

    [Fact]
    public void Only_the_runner_and_the_instructions_build_a_scenario_order()
    {
        var build = new Regex(@"\bnew\s+ScenarioOrder\s*\(", RegexOptions.CultureInvariant);
        var found = new List<string>();
        var runner = 0;
        foreach (var path in CheckoutFiles.CSharpUnder("src/"))
        {
            var code = CheckoutFiles.Lines(CheckoutFiles.ReadCSharpCode(path));
            for (var i = 0; i < code.Length; i++)
            {
                if (!build.IsMatch(code[i]))
                {
                    continue;
                }

                if (path == RunnerFile)
                {
                    runner++;
                }
                else if (!path.StartsWith(InstructionsFolder, StringComparison.Ordinal))
                {
                    found.Add($"{path}:{i + 1}");
                }
            }
        }

        Assert.True(runner > 0, $"{RunnerFile} builds no scenario order: the scan reads the wrong file");
        Assert.True(found.Count == 0, "a scenario order is built outside the runner and the instructions:\n" + string.Join('\n', found));
    }
}
