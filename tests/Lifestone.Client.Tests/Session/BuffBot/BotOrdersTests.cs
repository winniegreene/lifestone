using System.Text;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.BuffBot;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M7 (docs/bot-orders.md section 2): the reader of Koji's orders. A good order of each kind is read whole; anything it does not know (a field, an argument, a kind, a writer other than the owner) is refused by name, so a typo
/// never runs as something else.
/// </summary>
public sealed class BotOrdersTests
{
    private const string Koji = "0x5000010C";

    internal static string Order(string kind, string? args = null, string by = "owner", string why = "a test", int expires = 120, string guard = Koji, string id = "mcp-1-2", string? extra = null)
    {
        var guardText = guard.Length == 0 ? string.Empty : $",\"guard\":{{\"character_guid\":\"{guard}\"}}";
        var argsText = args is null ? string.Empty : $",\"args\":{args}";
        return $"{{\"v\":1,\"id\":\"{id}\",\"kind\":\"{kind}\",\"by\":\"{by}\",\"why\":\"{why}\",\"issued_utc\":\"2026-11-22T13:00:00.000Z\",\"expires_s\":{expires},\"dry_run\":false{guardText}{argsText}{extra}}}";
    }

    private static BotOrderParse Parse(string text) => BotOrders.Parse(Encoding.UTF8.GetBytes(text));

    [Fact]
    public void A_credit_a_drop_a_give_and_a_ping_are_each_read_whole()
    {
        var credit = Parse(Order("credit", """{"character":"Qwinnie","count":5}""")).Order!;
        Assert.Equal((BotOrderKinds.Credit, "Qwinnie", 5, (uint?)0x5000010C, "owner", "a test"), (credit.Kind, credit.Character, credit.Count!.Value, credit.Guard, credit.By, credit.Why));
        Assert.Equal(new DateTimeOffset(2026, 11, 22, 13, 2, 0, TimeSpan.Zero), credit.TakeBy);

        var drop = Parse(Order("drop", """{"item":"0x8000A1B2","count":3}""")).Order!;
        Assert.Equal((0x8000A1B2u, (int?)3, (string?)null, false), (drop.Item, drop.Count, drop.Character, drop.Force));
        Assert.True(Parse(Order("drop", """{"item":"0x8000A1B2","force":true}""")).Order!.Force);

        var give = Parse(Order("give", """{"item":"0x8000a1b2","character":"Qwinnie","guid":"0x50000A12"}""")).Order!;
        Assert.Equal((0x8000A1B2u, (int?)null, "Qwinnie", (uint?)0x50000A12), (give.Item, give.Count, give.Character, give.CharacterGuid));

        var ping = Parse(Order("ping", guard: string.Empty, why: string.Empty)).Order!;
        Assert.Equal((BotOrderKinds.Ping, (uint?)null), (ping.Kind, ping.Guard));
    }

    [Theory]
    [InlineData("unknown-field", "credit", """{"character":"Q","count":1}""", "owner", 120, ",\"extra\":1")]
    [InlineData("unknown-kind", "destroy", null, "owner", 120, null)]
    [InlineData("not-owner", "credit", """{"character":"Q","count":1}""", "director", 120, null)]
    [InlineData("bad-expiry", "credit", """{"character":"Q","count":1}""", "owner", 4, null)]
    [InlineData("bad-expiry", "credit", """{"character":"Q","count":1}""", "owner", 601, null)]
    [InlineData("bad-args", "credit", """{"character":"Q"}""", "owner", 120, null)]
    [InlineData("bad-args", "credit", """{"character":"Q","count":101}""", "owner", 120, null)]
    [InlineData("bad-args", "credit", """{"character":"Q","count":0}""", "owner", 120, null)]
    [InlineData("bad-args", "credit", """{"count":1}""", "owner", 120, null)]
    [InlineData("bad-args", "credit", """{"character":"Q","count":1,"item":"0x80000001"}""", "owner", 120, null)]
    [InlineData("bad-args", "drop", """{"count":1}""", "owner", 120, null)]
    [InlineData("bad-args", "drop", """{"item":"Shoes"}""", "owner", 120, null)]
    [InlineData("bad-args", "drop", """{"item":"0x80000001","character":"Q"}""", "owner", 120, null)]
    [InlineData("bad-args", "give", """{"item":"0x80000001"}""", "owner", 120, null)]
    [InlineData("bad-args", "give", """{"item":"0x80000001","character":"Q","guid":"Q"}""", "owner", 120, null)]
    [InlineData("bad-args", "ping", """{"item":"0x80000001"}""", "owner", 120, null)]
    [InlineData("bad-args", "drop", """{"item":"0x80000001","force":"yes"}""", "owner", 120, null)]
    [InlineData("bad-args", "give", """{"item":"0x80000001","character":"Q","force":true}""", "owner", 120, null)]
    public void What_it_does_not_know_is_refused_by_name(string refusal, string kind, string? args, string by, int expires, string? extra)
    {
        var read = Parse(Order(kind, args, by: by, expires: expires, extra: extra));
        Assert.Null(read.Order);
        Assert.Equal(refusal, read.Refusal);
        Assert.False(string.IsNullOrWhiteSpace(read.Detail));
    }

    [Fact]
    public void A_guard_is_required_but_for_a_ping_and_why_too_and_a_bad_file_names_its_fault()
    {
        Assert.Equal("bad-guard", Parse(Order("credit", """{"character":"Q","count":1}""", guard: string.Empty)).Refusal);
        Assert.Equal("bad-guard", Parse(Order("credit", """{"character":"Q","count":1}""", guard: "Koji")).Refusal);
        Assert.Equal("bad-args", Parse(Order("drop", """{"item":"0x80000001"}""", why: "  ")).Refusal);
        Assert.Equal("bad-id", Parse(Order("ping", guard: string.Empty, id: "con")).Refusal);
        Assert.Equal("bad-json", BotOrders.Parse(Encoding.UTF8.GetBytes("{not json")).Refusal);
        Assert.Equal("bad-json", BotOrders.Parse(Encoding.UTF8.GetBytes("[1]")).Refusal);
        Assert.Equal("bad-version", Parse(Order("ping", guard: string.Empty).Replace("\"v\":1", "\"v\":2", StringComparison.Ordinal)).Refusal);
        Assert.Equal("bad-time", Parse(Order("ping", guard: string.Empty).Replace("2026-11-22T13:00:00.000Z", "today", StringComparison.Ordinal)).Refusal);
    }

    [Fact]
    public void A_report_writes_its_state_and_evidence_and_a_running_one_is_known_as_running()
    {
        var at = new DateTimeOffset(2026, 11, 22, 13, 0, 1, TimeSpan.Zero);
        var report = new BotOrderReport("mcp-1-2", "credit", BotOrderStates.Done, "credited", "5 added", at, [new("character", "Qwinnie"), new("guid", 0x50000A12u), new("added", 5), new("online", true)]);
        var json = JsonNode.Parse(report.ToJson())!;
        Assert.Equal(("done", "credited", "2026-11-22T13:00:01.000Z"), (json["state"]!.GetValue<string>(), json["name"]!.GetValue<string>(), json["at_utc"]!.GetValue<string>()));
        Assert.Equal(("Qwinnie", "0x50000A12", 5, true), (json["evidence"]!["character"]!.GetValue<string>(), json["evidence"]!["guid"]!.GetValue<string>(), json["evidence"]!["added"]!.GetValue<int>(), json["evidence"]!["online"]!.GetValue<bool>()));
        Assert.True(report.Final);

        var running = report with { State = BotOrderStates.Running, Name = "waiting" };
        Assert.True(BotOrderReport.IsRunning(running.ToJson(), out var kind));
        Assert.Equal("credit", kind);
        Assert.False(BotOrderReport.IsRunning(report.ToJson(), out _));
        Assert.False(BotOrderReport.IsRunning("{torn", out _));
    }
}
