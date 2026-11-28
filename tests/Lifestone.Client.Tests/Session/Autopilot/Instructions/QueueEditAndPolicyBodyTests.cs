using Lifestone.Client.Session.Autopilot.Instructions;
using static Lifestone.Client.Tests.Session.Autopilot.Instructions.InstructionKindsTests;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>The <c>queue_edit</c> and <c>policy</c> orders' bodies (M7 slice S3): what each reads, and every refusal by name.</summary>
public sealed class QueueEditAndPolicyBodyTests
{
    private static QueueEditRead Edit(string args) => QueueEditBody.Read(Json(args));

    [Fact]
    public void Every_edit_reads_its_op_ids_place_and_version()
    {
        var cancel = Edit("""{"op":"cancel","ids":["d1-7.2","d1-7.3"],"expect_version":42}""");
        Assert.Null(cancel.Refusal);
        Assert.Equal(("cancel", 42L, (int?)null), (cancel.Op, cancel.ExpectVersion, cancel.To));
        Assert.Equal(["d1-7.2", "d1-7.3"], cancel.Ids);

        var move = Edit("""{"op":"move","ids":["d1-7.3"],"to":0,"expect_version":0}""");
        Assert.Null(move.Refusal);
        Assert.Equal(("move", 0L, (int?)0), (move.Op, move.ExpectVersion, move.To));
        Assert.Equal("d1-7.3", Assert.Single(move.Ids));

        foreach (var op in new[] { "clear", "stop", "pause", "resume" })
        {
            var read = Edit($$"""{"op":"{{op}}","expect_version":7,"ids":null,"to":null}""");
            Assert.Null(read.Refusal);
            Assert.Equal(op, read.Op);
            Assert.Empty(read.Ids);
            Assert.Null(read.To);
            Assert.Equal(7L, read.ExpectVersion);
        }

        Assert.Equal(["cancel", "clear", "move", "stop", "pause", "resume"], QueueEditBody.Ops);
    }

    [Theory]
    [InlineData("""{"expect_version":1}""", "unknown-op", "op must be one of cancel, clear, move, stop, pause, resume")]
    [InlineData("""{"op":"drop","expect_version":1}""", "unknown-op", "op must be")]
    [InlineData("""{"op":"Clear","expect_version":1}""", "unknown-op", "op must be")]
    [InlineData("""{"op":3,"expect_version":1}""", "unknown-op", "op must be")]
    [InlineData("[]", "bad-args", "must be an object")]
    [InlineData("""{"op":"clear"}""", "bad-args", "expect_version is required")]
    [InlineData("""{"op":"clear","expect_version":-1}""", "bad-args", "expect_version is required")]
    [InlineData("""{"op":"clear","expect_version":1.5}""", "bad-args", "expect_version is required")]
    [InlineData("""{"op":"clear","expect_version":"3"}""", "bad-args", "expect_version is required")]
    [InlineData("""{"op":"clear","expect_version":1,"why":"x"}""", "bad-args", "'why' is no field of a queue_edit")]
    [InlineData("""{"op":"cancel","expect_version":1}""", "bad-args", "cancel needs ids")]
    [InlineData("""{"op":"cancel","ids":[],"expect_version":1}""", "bad-args", "cancel needs ids")]
    [InlineData("""{"op":"cancel","ids":["a",""],"expect_version":1}""", "bad-args", "non-empty string")]
    [InlineData("""{"op":"cancel","ids":["a",2],"expect_version":1}""", "bad-args", "non-empty string")]
    [InlineData("""{"op":"cancel","ids":"a","expect_version":1}""", "bad-args", "ids must be an array")]
    [InlineData("""{"op":"cancel","ids":["a"],"to":1,"expect_version":1}""", "bad-args", "cancel takes no to")]
    [InlineData("""{"op":"move","ids":["a","b"],"to":0,"expect_version":1}""", "bad-args", "exactly one id")]
    [InlineData("""{"op":"move","to":0,"expect_version":1}""", "bad-args", "move needs ids")]
    [InlineData("""{"op":"move","ids":["a"],"expect_version":1}""", "bad-args", "move needs to")]
    [InlineData("""{"op":"move","ids":["a"],"to":-1,"expect_version":1}""", "bad-args", "whole number from 0")]
    [InlineData("""{"op":"move","ids":["a"],"to":"0","expect_version":1}""", "bad-args", "whole number from 0")]
    [InlineData("""{"op":"clear","ids":["a"],"expect_version":1}""", "bad-args", "clear takes no ids")]
    [InlineData("""{"op":"stop","to":2,"expect_version":1}""", "bad-args", "stop takes no to")]
    public void An_edit_is_refused_by_name(string args, string refusal, string detail)
    {
        var read = Edit(args);
        Assert.Equal(refusal, read.Refusal);
        Assert.Contains(detail, read.Detail, StringComparison.Ordinal);
        Assert.Empty(read.Ids);
        Assert.Null(read.To);
    }

    [Fact]
    public void The_built_default_is_answered_with_no_refusal()
    {
        var read = PolicyBody.Read(Json("""{"set":"default","value":"ladder"}"""));
        Assert.Null(read.Refusal);
        Assert.Equal(("default", "ladder"), (read.Set, read.Value!));
    }

    [Theory]
    [InlineData("""{"set":"pin","value":"0x80000001"}""", "pin", "0x80000001", 1)]
    [InlineData("""{"set":"unpin","value":"0x80000001"}""", "unpin", "0x80000001", 1)]
    [InlineData("""{"set":"keep","value":"2434"}""", "keep", "2434", 1)]
    [InlineData("""{"set":"keep","value":"2434","have":5}""", "keep", "2434", 5)]
    [InlineData("""{"set":"unkeep","value":"2434"}""", "unkeep", "2434", 1)]
    public void A_pin_or_keep_is_read_for_the_runner_to_store(string args, string set, string value, int have)
    {
        // read here (catalog-only: the desk and the MCP share it); the runner checks what is live (her book, the piece held) and stores it
        var read = PolicyBody.Read(Json(args));
        Assert.Null(read.Refusal);
        Assert.Equal((set, value, have), (read.Set, read.Value!, read.Have));
        Assert.Contains("the runner stores it at once, in force at her next safe point", read.Detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"set":"pin","value":"0x80000001","until_level":40}""", 40, null, "until level 40")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_hours":6}""", null, 6.0, "for 6 h")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_hours":0.01}""", null, 0.01, "for 0.01 h")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_level":null}""", null, null, "forever")]
    public void A_pins_lifetime_is_read_for_the_runner_to_check_against_her_level_and_store(string args, int? level, double? hours, string words)
    {
        var read = PolicyBody.Read(Json(args));
        Assert.Null(read.Refusal);
        Assert.Equal((level, hours, words), (read.Until.Level, read.Until.Hours, read.Until.Words));
    }

    [Theory]
    [InlineData("all")]
    [InlineData("carried")]
    [InlineData("worn")]
    public void An_unpin_of_a_scope_is_read_for_the_runner(string scope)
    {
        var read = PolicyBody.Read(Json($$"""{"set":"unpin","value":"{{scope}}"}"""));
        Assert.Null(read.Refusal);
        Assert.Equal(("unpin", scope), (read.Set, read.Value!));
    }

    [Theory]
    [InlineData("""{"set":"default","value":"hold-home"}""", "not-built", "TODO(m7-instr-hold-home)")]
    [InlineData("""{"set":"pin"}""", "bad-args", "pin takes value: a held piece's guid")]
    [InlineData("""{"set":"pin","value":"2434"}""", "bad-args", "'2434' is not one")]
    [InlineData("""{"set":"unpin","value":"0x0"}""", "bad-args", "unpin takes value: a pinned piece's guid (0x80001234), or all, carried, worn")]
    [InlineData("""{"set":"keep","value":"0x80000001"}""", "bad-args", "keep takes value: a weenie class id")]
    [InlineData("""{"set":"unkeep"}""", "bad-args", "unkeep takes value: a weenie class id")]
    [InlineData("""{"set":"keep","value":"2434","have":0}""", "bad-args", "keep's have must be a whole number from 1")]
    [InlineData("""{"set":"keep","value":"2434","have":"5"}""", "bad-args", "keep's have must be a whole number from 1")]
    [InlineData("""{"set":"pin","value":"0x80000001","have":2}""", "bad-args", "have is a keep's count alone")]
    [InlineData("""{"set":"unkeep","value":"2434","have":2}""", "bad-args", "have is a keep's count alone")]
    [InlineData("""{"set":"default","value":"villa"}""", "unknown-value", "'villa' is neither")]
    [InlineData("""{"set":"default"}""", "unknown-value", "default must be ladder")]
    [InlineData("""{"set":"default","value":"Ladder"}""", "unknown-value", "default must be ladder")]
    [InlineData("""{"set":"rung","value":"redoubt"}""", "unknown-value", "'rung' is none of them")]
    [InlineData("""{"value":"ladder"}""", "unknown-value", "set must be")]
    [InlineData("[]", "bad-args", "must be an object")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_level":40,"until_hours":2}""", "bad-until", "name until_level or until_hours, not both")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_level":0}""", "bad-until", "until_level must be a whole number from 1 (0)")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_level":40.5}""", "bad-until", "until_level must be a whole number")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_level":"40"}""", "bad-until", "until_level must be a whole number")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_hours":0}""", "bad-until", "until_hours must be a number above 0")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_hours":-1}""", "bad-until", "until_hours must be a number above 0")]
    [InlineData("""{"set":"pin","value":"0x80000001","until_hours":"6"}""", "bad-until", "until_hours must be a number")]
    [InlineData("""{"set":"keep","value":"2434","until_level":40}""", "bad-args", "until_level and until_hours are a pin's alone")]
    [InlineData("""{"set":"unpin","value":"0x80000001","until_hours":2}""", "bad-args", "until_level and until_hours are a pin's alone")]
    public void A_policy_is_refused_by_name(string args, string refusal, string detail)
    {
        var read = PolicyBody.Read(Json(args));
        Assert.Equal(refusal, read.Refusal);
        Assert.Contains(detail, read.Detail, StringComparison.Ordinal);
    }
}
