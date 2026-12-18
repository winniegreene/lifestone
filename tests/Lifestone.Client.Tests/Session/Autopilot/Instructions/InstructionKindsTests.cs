using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>The instruction registry (M7 slice S3): every row declared, every built row binding its chat line, every refusal of a binding by name.</summary>
public sealed class InstructionKindsTests
{
    /// <summary>One JSON value, safe to keep.</summary>
    internal static JsonElement Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        return document.RootElement.Clone();
    }

    /// <summary>Asserts a binding was refused by <paramref name="name"/> and bound no line.</summary>
    internal static void RefusedAs(InstructionBind bound, string name)
    {
        Assert.Null(bound.Line);
        Assert.Equal(name, bound.Refusal);
    }

    /// <summary>A quest of the catalog with at least two steps, so a from_step can name its second.</summary>
    internal static Quest LongQuest => QuestCatalog.All.First(q => q.Steps.Count >= 2);

    [Theory]
    [InlineData("""{"do":"trip"}""", "trip")]
    [InlineData("""{"do":"sell"}""", "sell")]
    [InlineData("""{"do":"restock"}""", "restock")]
    [InlineData("""{"do":"learn"}""", "learn")]
    [InlineData("""{"do":"learn","what":"plan"}""", "learn plan")]
    [InlineData("""{"do":"learn","what":"PLAN"}""", "learn plan")]
    [InlineData("""{"do":"learn","school":"war"}""", "learn school war")]
    [InlineData("""{"do":"rebuff"}""", "rebuff self")]
    [InlineData("""{"do":"rebuff","target":"self"}""", "rebuff self")]
    [InlineData("""{"do":"rebuff","target":"bot"}""", "rebuff bot")]
    [InlineData("""{"do":"rebuff","target":null}""", "rebuff self")]
    [InlineData("""{"do":"quest","key":"tusk-female"}""", "quest tusk-female")]
    [InlineData("""{"do":"quest","key":"tusk-female","from_step":null}""", "quest tusk-female")]
    [InlineData("""{"do":"quest","key":"tusk-female","from_step":2}""", "quest-step tusk-female 2")]
    [InlineData("""{"do":"home"}""", "home")]
    [InlineData("""{"do":"ladder"}""", "ladder")]
    [InlineData("""{"do":"den"}""", "den")]
    public void Every_built_row_binds_the_chat_line_its_command_takes(string item, string line)
    {
        var element = Json(item);
        var kind = InstructionKinds.Find(element.GetProperty("do").GetString()!)!;
        var bound = kind.Bind(element);
        Assert.Null(bound.Refusal);
        Assert.Equal(line, bound.Line);

        // The runner reads the line as the chat types it: its command is the row's (quest-step is the quest row's), built, and the arguments fit.
        Assert.True(CommandLine.TryParse(line, out var request, out _));
        var spec = CommandRegistry.Default.Find(request!.Name)!;
        Assert.True(spec.Built, line);
        Assert.InRange(request.Args.Count, spec.MinArgs, spec.MaxArgs);
        Assert.Equal(kind.Command == "quest" && request.Name == "quest-step" ? "quest-step" : kind.Command, request.Name);
    }

    [Fact]
    public void A_from_step_runs_to_the_quests_last_step_and_no_further()
    {
        var quest = LongQuest;
        var last = InstructionKinds.Find("quest")!.Bind(Json($$"""{"do":"quest","key":"{{quest.Key}}","from_step":{{quest.Steps.Count}}}"""));
        Assert.Equal($"quest-step {quest.Key} {quest.Steps.Count}", last.Line);
        foreach (var step in new[] { 0, -1, quest.Steps.Count + 1 })
        {
            var bad = InstructionKinds.Find("quest")!.Bind(Json($$"""{"do":"quest","key":"{{quest.Key}}","from_step":{{step}}}"""));
            RefusedAs(bad, "bad-args");
            Assert.Contains($"1 to {quest.Steps.Count}", bad.Detail, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("""{"do":"learn","what":"Fireball"}""", "not-built", "TODO(m6-cmd-learn-spell)")]
    [InlineData("""{"do":"learn","what":""}""", "bad-args", "what")]
    [InlineData("""{"do":"learn","what":3}""", "bad-args", "what")]
    [InlineData("""{"do":"rebuff","target":"both"}""", "bad-args", "self, bot")]
    [InlineData("""{"do":"rebuff","target":"Bot"}""", "bad-args", "self, bot")]
    [InlineData("""{"do":"quest","key":"no-such-quest"}""", "unknown-quest", "no-such-quest")]
    [InlineData("""{"do":"quest"}""", "bad-args", "needs key")]
    [InlineData("""{"do":"quest","key":null}""", "bad-args", "needs key")]
    [InlineData("""{"do":"quest","key":"tusk female"}""", "bad-args", "catalog key")]
    [InlineData("""{"do":"quest","key":7}""", "bad-args", "catalog key")]
    [InlineData("""{"do":"quest","key":"tusk-female","from_step":"2"}""", "bad-args", "whole number")]
    [InlineData("""{"do":"quest","key":"tusk-female","from_step":1.5}""", "bad-args", "whole number")]
    [InlineData("""{"do":"quest","key":"tusk-female","steps":"1-2"}""", "bad-args", "'steps' is no argument of quest; it takes key, from_step")]
    [InlineData("""{"do":"trip","then":"idle"}""", "bad-args", "'then' is no argument of trip; it takes none")]
    [InlineData("""{"do":"home","why":"x"}""", "bad-args", "'why' is no argument of home")]
    public void A_binding_refuses_by_name_from_the_catalogs_alone(string item, string refusal, string detail)
    {
        var element = Json(item);
        var bound = InstructionKinds.Find(element.GetProperty("do").GetString()!)!.Bind(element);
        Assert.Null(bound.Line);
        Assert.Equal(refusal, bound.Refusal);
        Assert.Contains(detail, bound.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_binding_refuses_an_item_that_is_not_an_object()
    {
        var bound = InstructionKinds.Find("trip")!.Bind(Json("[]"));
        RefusedAs(bound, "bad-args");
    }

    [Fact]
    public void Every_row_declares_its_lane_group_arguments_help_refusals_roles_and_command_and_every_stub_names_its_todo()
    {
        var all = InstructionKinds.All;
        Assert.Equal(all.Count, all.Select(k => k.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(["trip", "sell", "restock", "learn", "rebuff", "quest", "home", "ladder", "den", "go", "get", "buy", "equip", "use", "give", "hunt", "villa", "retrieve", "discard"], all.Where(k => k.Built).Select(k => k.Name));
        Assert.DoesNotContain(all, k => !k.Built); // the villa was the last stub kind; a stub row is still refused not-built (InstructBodyTests, through a test-only row)
        var groups = CommandRegistry.Default.All.Select(s => s.Group).ToHashSet(StringComparer.Ordinal);
        foreach (var kind in all)
        {
            Assert.Same(kind, InstructionKinds.Find(kind.Name));
            Assert.Equal(InstructionLane.Job, kind.Lane);
            Assert.Equal(kind.Name is "retrieve" or "discard" ? InstructionRoles.Owner : InstructionRoles.Director | InstructionRoles.Owner, kind.Roles); // retrieve and discard are the owner role's alone (the owner, 2026-11-24)
            Assert.Contains(kind.Group, groups);
            Assert.False(string.IsNullOrWhiteSpace(kind.Help), kind.Name);
            Assert.False(string.IsNullOrWhiteSpace(kind.Command), kind.Name);
            Assert.Contains("not-built", kind.Refusals);
            Assert.Contains("kill-switch", kind.Refusals);
            Assert.Contains("person-stopped", kind.Refusals);
            Assert.Equal(kind.Refusals.Count, kind.Refusals.Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(kind.Args.Count, kind.Args.Select(a => a.Name).Distinct(StringComparer.Ordinal).Count());
            foreach (var arg in kind.Args)
            {
                Assert.False(string.IsNullOrWhiteSpace(arg.Help), kind.Name + "." + arg.Name);
                Assert.NotEqual("do", arg.Name);
                Assert.Equal(arg.Type == ArgType.Choice, arg.Choices is { Count: > 0 });
            }

            if (!kind.Built)
            {
                Assert.Equal("m7-instr-" + kind.Name, kind.Todo);
                Assert.Equal(kind.Name, kind.Command);
                var refused = kind.Bind(Json($$"""{"do":"{{kind.Name}}"}"""));
                RefusedAs(refused, "not-built");
                Assert.StartsWith($"TODO(m7-instr-{kind.Name})", refused.Detail, StringComparison.Ordinal);
            }
        }

        Assert.Equal(
            [ResumeKind.Proof, ResumeKind.Proof, ResumeKind.Proof, ResumeKind.Proof, ResumeKind.Goal, ResumeKind.Goal, ResumeKind.Goal, ResumeKind.Goal, ResumeKind.Proof, ResumeKind.Goal, ResumeKind.Goal, ResumeKind.Goal, ResumeKind.Goal, ResumeKind.Uncertain, ResumeKind.Uncertain, ResumeKind.Goal, ResumeKind.Proof, ResumeKind.Goal, ResumeKind.Goal],
            all.Where(k => k.Built).Select(k => k.Resume));
        Assert.Equal(ResumeKind.Uncertain, InstructionKinds.Find("use")!.Resume);
        Assert.Equal(ResumeKind.Uncertain, InstructionKinds.Find("give")!.Resume);
        Assert.Contains("bot-off", InstructionKinds.Find("rebuff")!.Refusals);
        Assert.Contains("unknown-quest", InstructionKinds.Find("quest")!.Refusals);
        Assert.True(InstructionKinds.Find("give")!.Args.Single(a => a.Name == "item").Required); // a give names the item it gives
        foreach (var (kind, warning) in new[] { ("equip", "cant-wield:unappraised"), ("equip", "keeps-great-cantrip:<guid>"), ("equip", "held-back"), ("buy", "purse-reserve") })
        {
            Assert.DoesNotContain(warning, InstructionKinds.Find(kind)!.Refusals); // the owner's ruling 5: a risk is a warning in the item's report, never a refusal
        }

        Assert.Contains("cant-wield:<req>", InstructionKinds.Find("equip")!.Refusals); // a wield the server refuses is a fact
        Assert.Contains("purse-short", InstructionKinds.Find("buy")!.Refusals); // a purse that cannot pay is a fact
        var hunt = InstructionKinds.Find("hunt")!;
        Assert.Equal(("hunt", "hunting", ResumeKind.Goal), (hunt.Command, hunt.Group, hunt.Resume));
        Assert.NotNull(hunt.LineRefusal); // its catalog check over the chat line
        foreach (var refusal in new[] { "not-running", "stopping", "busy", "until-required", "unknown", "unfightable", "not-level-up", "trial-steers", "level:unread", "portal", "portal:no-entry", "level:rung-quest:<rung>" })
        {
            Assert.Contains(refusal, hunt.Refusals); // the facts an ordered hunt cannot run against
        }

        foreach (var warning in new[] { "gate", "gate-shut:<rung>", "gate:none", "level", "level:out-of-band:<rung>", "level:off-ladder", "until-past-portal:<wcid>", "approach-held:<ground>", "vitae-held:<ground>" })
        {
            Assert.DoesNotContain(warning, hunt.Refusals); // the owner's ruling 5: a shut gate or a level outside the band is a warning, never a refusal
        }

        var villa = InstructionKinds.Find("villa")!;
        Assert.Equal(("villa", "villa", ResumeKind.Proof), (villa.Command, villa.Group, villa.Resume)); // a step that ended before a restart is not read back: the retry may run one more due step
        Assert.Contains("until:step may run one more due step after a restart", villa.Help, StringComparison.Ordinal);
        Assert.Contains("until:owned reads the house again", villa.Help, StringComparison.Ordinal);
        Assert.NotNull(villa.LineRefusal);
        foreach (var refusal in new[] { "not-built", "not-running", "stopping", "busy", "villa-off", "not-level-up", "no-villa" })
        {
            Assert.Contains(refusal, villa.Refusals); // the facts a villa order cannot run against; not-built is a model's order at the purchase
        }

        foreach (var held in new[] { "status-unread", "too-early", "owns-house", "level", "below-level", "price-short", "block-owned", "purchase-owner" })
        {
            Assert.DoesNotContain(held, villa.Refusals); // the schedule's own tokens hold the order (villa-pace:<token>) or are named in its detail, never refusals
        }

        foreach (var name in new[] { "retrieve", "discard" })
        {
            var storage = InstructionKinds.Find(name)!;
            Assert.Equal((name, "villa", ResumeKind.Goal), (storage.Command, storage.Group, storage.Resume)); // a resumed item whose pieces she holds is already done
            Assert.NotNull(storage.LineRefusal);
            foreach (var refusal in new[] { "owner-only", "no-villa", "walk-missing", "not-in-storage", "not-in-chest", "no-room", "take-refused", "not-built", "not-running" })
            {
                Assert.Contains(refusal, storage.Refusals);
            }

            Assert.Equal(name == "discard", storage.Refusals.Contains("koji-holds")); // a retrieve of the bot's piece is not-built; a discard of it is his own drop order's
            Assert.Equal(name == "discard", storage.Refusals.Contains("quest-material"));
            Assert.Equal(name == "discard", new[] { "pinned", "not-held", "kept", "attuned", "unappraised", "take-off-refused", "drop-refused" }.All(storage.Refusals.Contains)); // a discard's pieces she carries
            Assert.Equal(["items"], storage.Args.Select(a => a.Name));
        }

        Assert.Equal(11, InstructionKinds.Version); // raised with the equip row's pin binding (4), the villa built (5), retrieve and discard (6), the pin's lifetime (7), the hunt until tapers (8), the hunt's tries (9), the quest row's refusals losing held-this-cycle (10), then the learn row's school (11)
    }

    [Fact]
    public void A_kind_is_found_from_its_chat_command_and_quest_step_is_the_quest_row()
    {
        // M7 slice S4: a resumed entry finds its row from its command's name (what it reads first is the row's).
        foreach (var kind in InstructionKinds.All)
        {
            Assert.Same(kind, InstructionKinds.ForCommand(kind.Command));
        }

        Assert.Same(InstructionKinds.Find("quest"), InstructionKinds.ForCommand("quest-step"));
        Assert.Null(InstructionKinds.ForCommand("recall")); // an alias is resolved before: the runner reads the command's own name
        Assert.Null(InstructionKinds.ForCommand("status"));
        Assert.Null(InstructionKinds.ForCommand(string.Empty));
        foreach (var refusal in new[] { "guard-boot", "dependency-failed:<id>", "dependency-unknown:<id>" })
        {
            Assert.All(InstructionKinds.All, k => Assert.Contains(refusal, k.Refusals));
        }
    }

    [Fact]
    public void A_kind_is_found_by_its_exact_name_only()
    {
        Assert.NotNull(InstructionKinds.Find("trip"));
        Assert.Null(InstructionKinds.Find("Trip"));
        Assert.Null(InstructionKinds.Find("quest-step")); // a chat command, not a kind: the quest row's from_step binds it
        Assert.Null(InstructionKinds.Find("instruct"));
        Assert.Null(InstructionKinds.Find(string.Empty));
        Assert.Null(InstructionKinds.Find(null!));
    }
}
