using System.Reflection;
using Lifestone.Client.RetailUi.Chat;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Tests.RetailUi.Chat;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The command registry (2026-11-17): the one parser, every command's declared help, preconditions and report, the stubs' named TODOs, and the chat's way in.</summary>
public sealed class CommandRegistryTests
{
    [Theory]
    [InlineData("/trip", "trip", "", CommandThen.Resume)]
    [InlineData("  TRIP  ", "trip", "", CommandThen.Resume)]
    [InlineData("/quest tusk-male then idle", "quest", "tusk-male", CommandThen.Idle)]
    [InlineData("rebuff bot then resume", "rebuff", "bot", CommandThen.Resume)]
    [InlineData("/quest-step\tatlan-wand 3", "quest-step", "atlan-wand 3", CommandThen.Resume)]
    public void A_line_parses_to_its_name_arguments_and_what_she_does_after(string text, string name, string args, CommandThen then)
    {
        Assert.True(CommandLine.TryParse(text, out var request, out var error));
        Assert.Null(error);
        Assert.Equal((name, args, then), (request!.Name, request.ArgText, request.Then));
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("/", "empty")]
    [InlineData("trip then", "bad-then")]
    [InlineData("trip then nap", "bad-then")]
    [InlineData("quest then idle x", "bad-then")]
    public void A_bad_line_is_refused_by_name(string text, string named)
    {
        Assert.False(CommandLine.TryParse(text, out var request, out var error));
        Assert.Null(request);
        Assert.Equal(named, error);
        Assert.False(CommandLine.TryParse(new string('a', CommandLine.MaxLength + 1), out _, out var tooLong));
        Assert.Equal("too-long", tooLong);
    }

    /// <summary>
    /// The stubs whose work is an instruction kind's carry that kind's TODO, so the chat and an <c>instruct</c> item are refused by one name. Every other stub keeps its M6 name. The town errands (buy, go, get, equip with its alias
    /// wear, use, give), hunt and villa are built, so none stays here.
    /// </summary>
    private static readonly Dictionary<string, string> KindTodos = new(StringComparer.Ordinal)
    {
    };

    /// <summary>The pins' and keeps' chat lines: built, each acting <see cref="CommandAction.Policy"/> (answered at once, never queued), with its group and argument counts.</summary>
    private static readonly Dictionary<string, (string Group, int Min, int Max)> PolicyLines = new(StringComparer.Ordinal)
    {
        ["pin"] = ("gear", 0, 4), ["unpin"] = ("gear", 1, 1), ["keep"] = ("items", 0, 2), ["unkeep"] = ("items", 1, 1),
    };

    /// <summary>The town errands: built, each acting <see cref="CommandAction.Errand"/>, with its chat line's argument counts.</summary>
    private static readonly Dictionary<string, (int Min, int Max)> Errands = new(StringComparer.Ordinal)
    {
        ["buy"] = (2, 3), ["go"] = (1, 2), ["get"] = (2, 3), ["equip"] = (1, 5), ["use"] = (1, 2), ["give"] = (2, 2),
    };

    [Fact]
    public void Every_command_declares_its_usage_help_preconditions_and_report_and_every_stub_names_its_todo()
    {
        var all = CommandRegistry.Default.All;
        Assert.Equal(all.Count, all.Select(s => s.Name).Distinct(StringComparer.Ordinal).Count());
        foreach (var spec in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(spec.Help), spec.Name);
            Assert.False(string.IsNullOrWhiteSpace(spec.Before), spec.Name);
            Assert.False(string.IsNullOrWhiteSpace(spec.After), spec.Name);
            Assert.StartsWith("/" + spec.Name, spec.Usage, StringComparison.Ordinal);
            Assert.True(spec.MinArgs <= spec.MaxArgs, spec.Name);
            Assert.Equal(spec.Built, spec.Action != CommandAction.Stub);
            if (!spec.Built)
            {
                var todo = KindTodos.GetValueOrDefault(spec.Name) ?? "m6-cmd-" + spec.Name;
                Assert.Equal(todo, spec.Todo);
                Assert.Equal($"not-built: TODO({todo})", spec.StubRefusal);
            }

            Assert.Same(spec, CommandRegistry.Default.Find(spec.Name.ToUpperInvariant()));
        }

        // The owner's four (2026-11-17), the controls and the desk's answers are built; the roadmap's groups are all listed.
        foreach (var name in new[] { "trip", "rebuff", "quest", "ladder", "sell", "restock", "learn", "home", "den", "quest-step", "stop", "pause", "resume", "help", "status", "queue", "cancel", "clear" })
        {
            Assert.True(CommandRegistry.Default.Find(name)!.Built, name);
        }

        foreach (var name in KindTodos.Keys)
        {
            Assert.False(CommandRegistry.Default.Find(name)!.Built, name); // the table above names stubs only, so it cannot go stale silently
        }

        Assert.Equal(Errands.Keys.Order(StringComparer.Ordinal), all.Where(s => s.Action == CommandAction.Errand).Select(s => s.Name).Order(StringComparer.Ordinal));
        foreach (var (name, (min, max)) in Errands)
        {
            var spec = CommandRegistry.Default.Find(name)!;
            Assert.True(spec.Built, name);
            Assert.Equal((name, min, max), (spec.Name, spec.MinArgs, spec.MaxArgs));
        }

        Assert.Equal(PolicyLines.Keys.Order(StringComparer.Ordinal), all.Where(s => s.Action == CommandAction.Policy).Select(s => s.Name).Order(StringComparer.Ordinal));
        foreach (var (name, (group, min, max)) in PolicyLines)
        {
            var spec = CommandRegistry.Default.Find(name)!;
            Assert.Equal((name, true, true, false, group, min, max), (spec.Name, spec.Built, spec.Answered, spec.Control, spec.Group, spec.MinArgs, spec.MaxArgs));
            Assert.Null(spec.Todo);
        }

        Assert.Equal("/equip <guid|wcid> [pin [until level N | for N h]]", CommandRegistry.Default.Find("equip")!.Usage);

        var hunt = CommandRegistry.Default.Find("hunt")!;
        Assert.Equal((true, CommandAction.Hunt, "hunting", 1, 4), (hunt.Built, hunt.Action, hunt.Group, hunt.MinArgs, hunt.MaxArgs)); // a ground alone reaches the row's line check, which answers until-required
        Assert.Equal("/hunt <ground> <minutes|kills|level|item> <n> [wcid] | <ground> tapers", hunt.Usage);
        Assert.Equal([hunt], all.Where(s => s.Action == CommandAction.Hunt));
        var villa = CommandRegistry.Default.Find("villa")!;
        Assert.Equal((true, CommandAction.Villa, "villa", 0, 1, "/villa [step|owned]"), (villa.Built, villa.Action, villa.Group, villa.MinArgs, villa.MaxArgs, villa.Usage)); // alone it means step
        Assert.Equal([villa], all.Where(s => s.Action == CommandAction.Villa));
        Assert.Contains("a model's order never buys it", villa.Help, StringComparison.Ordinal);
        Assert.Same(CommandRegistry.Default.Find("equip"), CommandRegistry.Default.Find("wear")); // one spec: wear is equip's alias
        Assert.Equal("items", CommandRegistry.Default.Find("get")!.Group);

        Assert.Equal(["logistics", "buffs", "vitals", "travel", "hunting", "quests", "gear", "items", "villa", "control", "desk"], all.Select(s => s.Group).Distinct());
        Assert.Same(CommandRegistry.Default.Find("home"), CommandRegistry.Default.Find("recall"));
        Assert.Null(CommandRegistry.Default.Find("tell"));
    }

    private sealed class Controls : IAutopilotChatControls
    {
        public List<(string Name, string Line)> Commands { get; } = [];

        public string Stop() => "stopped";

        public string Auto() => "auto";

        public IReadOnlyList<string>? Command(string name, string line)
        {
            if (CommandRegistry.Default.Find(name) is null)
            {
                return null;
            }

            Commands.Add((name, line));
            return ["Lifestone: order " + name];
        }
    }

    private static ChatCommands Chat(Controls controls, IActionApi actions) => new(actions, () => null, () => false) { Autopilot = controls };

    [Fact]
    public void The_chats_orders_reach_the_autopilot_and_every_other_line_goes_its_usual_way()
    {
        var actions = DispatchProxy.Create<IActionApi, ChatCommandsTests.Recorder>();
        var recorder = (ChatCommandsTests.Recorder)(object)actions;
        var controls = new Controls();
        var chat = Chat(controls, actions);

        foreach (var line in new[] { "/trip", "/rebuff bot", "/quest tusk-male then idle", "/ladder", "/help trip", "/status", "/clear", "/buy scarab" })
        {
            var result = chat.Run(line);
            Assert.True(result.ClientHandled, line);
            Assert.Equal("Lifestone: order " + line.Split(' ')[0][1..], Assert.Single(result.Lines).Text);
        }

        Assert.Equal(["trip", "rebuff", "quest", "ladder", "help", "status", "clear", "buy"], controls.Commands.Select(c => c.Name));
        Assert.Equal("/quest tusk-male then idle", controls.Commands[2].Line);
        Assert.Equal("stopped", Assert.Single(chat.Run("/stop").Lines).Text); // /stop stays the client's own command (the host routes it through the runner)
        Assert.Empty(recorder.Calls);

        chat.Run("/fly away"); // no order: retail's way, the line goes to the server as talk
        Assert.Equal(["@fly away"], Assert.Single(recorder.Calls).Args);

        var none = Chat(new Controls(), actions);
        none.Autopilot = null;
        Assert.Contains("Lifestone's help", none.Run("/help").Lines[0].Text, StringComparison.Ordinal); // S05: no autopilot: retail's /help row answers (Lifestone's usage lines)
    }
}
