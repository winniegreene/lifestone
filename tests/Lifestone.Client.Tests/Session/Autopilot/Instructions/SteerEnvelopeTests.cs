using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>The one builder of an order file's text (M7 slice S3): the desk's reader reads every field it writes, for every kind.</summary>
public sealed class SteerEnvelopeTests
{
    private const uint Guid = 0x50000A12;
    private static readonly DateTimeOffset Issued = new(2026, 11, 21, 10, 0, 0, 123, TimeSpan.Zero);

    private static SteerOrder Parse(string text)
    {
        var parse = SteerOrder.Parse(Encoding.UTF8.GetBytes(text));
        Assert.True(parse.Order is not null, $"{parse.Refusal}: {parse.Detail}");
        return parse.Order!;
    }

    public static TheoryData<string> Kinds() => [.. SteerKinds.All.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void The_reader_reads_every_field_the_builder_writes_for_every_kind(string kind)
    {
        var args = new JsonObject { ["iv"] = 1, ["items"] = new JsonArray(new JsonObject { ["do"] = "quest", ["key"] = "tusk-female" }), ["line"] = "trip" };
        var text = SteerEnvelope.Text("d1-1764000000000-7", kind, args, "director", "stone for the wand", Issued, 120, Guid, 1_764_000_000_000, dryRun: true);
        var order = Parse(text);
        Assert.Equal(("d1-1764000000000-7", kind, "director", "stone for the wand"), (order.Id, order.Kind, order.By, order.Why));
        Assert.Equal(Issued, order.IssuedUtc);
        Assert.Equal(120, order.ExpiresSeconds);
        Assert.True(order.DryRun);
        Assert.Equal(new SteerGuard(Guid, null, null, null, 1_764_000_000_000), order.Guard); // M7 slice S4: the desk reads guard.boot
        Assert.Equal(args.ToJsonString(), order.Args.GetRawText());
        Assert.Equal("trip", order.ArgText("line"));

        var bare = Parse(SteerEnvelope.Text("p.1", kind, null, "owner", string.Empty, Issued, SteerOrder.MinExpiresSeconds, Guid, null, dryRun: false));
        Assert.Equal(JsonValueKind.Undefined, bare.Args.ValueKind); // no args written: the reader's own default
        Assert.False(bare.DryRun);
        Assert.Equal(string.Empty, bare.Why);
        Assert.Equal(new SteerGuard(Guid, null, null, null), bare.Guard); // no boot written: none named
    }

    [Fact]
    public void The_file_is_the_contracts_v1_with_the_guid_in_hex_and_the_boot_only_when_given()
    {
        using var written = JsonDocument.Parse(SteerEnvelope.Text("m1", SteerKinds.Command, new JsonObject(), "director", "why", Issued.ToOffset(TimeSpan.FromHours(-4)), 60, 0x5000000A, 1_764_000_000_000, false));
        var root = written.RootElement;
        Assert.Equal(1, root.GetProperty("v").GetInt32());
        Assert.Equal("2026-11-21T10:00:00.123Z", root.GetProperty("issued_utc").GetString()); // written in UTC whatever the offset given
        Assert.Equal("0x5000000A", root.GetProperty("guard").GetProperty("character_guid").GetString());
        Assert.Equal(1_764_000_000_000, root.GetProperty("guard").GetProperty("boot").GetInt64());
        Assert.Equal(["v", "id", "kind", "by", "why", "issued_utc", "expires_s", "dry_run", "guard", "args"], root.EnumerateObject().Select(p => p.Name));

        using var noBoot = JsonDocument.Parse(SteerEnvelope.Text("m2", SteerKinds.Command, null, "director", "why", Issued, 60, Guid, null, false));
        Assert.Equal(["character_guid"], noBoot.RootElement.GetProperty("guard").EnumerateObject().Select(p => p.Name));
        Assert.False(noBoot.RootElement.TryGetProperty("args", out _));
    }

    [Fact]
    public void Why_is_cleaned_as_the_reader_cleans_it_so_the_file_holds_what_the_log_shows()
    {
        var messy = "  stone\tfor\nthe wand\u0007  " + new string('x', 400);
        var cleaned = SteerEnvelope.CleanWhy(messy);
        Assert.StartsWith("stone for the wand", cleaned, StringComparison.Ordinal);
        Assert.True(cleaned.Length <= SteerOrder.MaxWhyLength);
        Assert.Equal(cleaned, SteerEnvelope.CleanWhy(cleaned)); // cleaning twice changes nothing

        var order = Parse(SteerEnvelope.Text("w1", SteerKinds.Command, null, "director", messy, Issued, 60, Guid, null, false));
        Assert.Equal(cleaned, order.Why);
        using var written = JsonDocument.Parse(SteerEnvelope.Text("w1", SteerKinds.Command, null, "director", messy, Issued, 60, Guid, null, false));
        Assert.Equal(cleaned, written.RootElement.GetProperty("why").GetString());
        Assert.Equal(string.Empty, SteerEnvelope.CleanWhy(null));
        Assert.Equal(string.Empty, SteerEnvelope.CleanWhy(" \t "));
    }

    [Fact]
    public void The_builder_refuses_what_no_order_may_carry()
    {
        Assert.Throws<ArgumentException>(() => SteerEnvelope.Text("bad id", SteerKinds.Command, null, "director", "why", Issued, 60, Guid, null, false));
        Assert.Throws<ArgumentException>(() => SteerEnvelope.Text("nul", SteerKinds.Command, null, "director", "why", Issued, 60, Guid, null, false));
        Assert.Throws<ArgumentException>(() => SteerEnvelope.Text(new string('a', 65), SteerKinds.Command, null, "director", "why", Issued, 60, Guid, null, false));
        Assert.Throws<ArgumentException>(() => SteerEnvelope.Text("m1", SteerKinds.Command, new JsonArray(), "director", "why", Issued, 60, Guid, null, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => SteerEnvelope.Text("m1", SteerKinds.Command, null, "director", "why", Issued, SteerOrder.MinExpiresSeconds - 1, Guid, null, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => SteerEnvelope.Text("m1", SteerKinds.Command, null, "director", "why", Issued, SteerOrder.MaxExpiresSeconds + 1, Guid, null, false));
        Assert.Throws<ArgumentException>(() => SteerEnvelope.Text("m1", " ", null, "director", "why", Issued, 60, Guid, null, false));
        Assert.Throws<ArgumentException>(() => SteerEnvelope.Text("m1", SteerKinds.Command, null, string.Empty, "why", Issued, 60, Guid, null, false));
    }

    [Fact]
    public void An_instruct_body_the_builder_wrote_reads_back_through_the_body_reader()
    {
        var args = new JsonObject
        {
            ["iv"] = 1,
            ["on_fail"] = "next",
            ["items"] = new JsonArray(new JsonObject { ["do"] = "trip" }, new JsonObject { ["do"] = "rebuff", ["target"] = "bot" }, new JsonObject { ["do"] = "quest", ["key"] = "tusk-female", ["from_step"] = 2 }),
        };

        // The kind is the reader's own command kind here: the instruct kind is the desk's to add (slice S3), and the body reads the same either way.
        var order = Parse(SteerEnvelope.Text("m1", SteerKinds.Command, args, "director", "stone for the wand", Issued, 60, Guid, 1_764_000_000_000, false));
        var read = InstructBody.Read(order.Args, order.By);
        Assert.Null(read.Refusal);
        Assert.Equal(["trip", "rebuff bot", "quest-step tusk-female 2"], read.Items.Select(i => i.Line));
        Assert.Equal(InstructBody.Next, read.OnFail);
    }
}
