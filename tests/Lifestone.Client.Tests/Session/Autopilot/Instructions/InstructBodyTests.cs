using System.Globalization;
using Lifestone.Client.Session.Autopilot.Instructions;
using static Lifestone.Client.Tests.Session.Autopilot.Instructions.InstructionKindsTests;

namespace Lifestone.Client.Tests.Session.Autopilot.Instructions;

/// <summary>The <c>instruct</c> order's body (M7 slice S3): read all or none, every refusal by name.</summary>
public sealed class InstructBodyTests
{
    private static InstructRead Read(string args, string by = "director") => InstructBody.Read(Json(args), by);

    private static void Refused(InstructRead read, string refusal, string detail, int? item = null)
    {
        Assert.Equal(refusal, read.Refusal);
        Assert.Contains(detail, read.Detail, StringComparison.Ordinal);
        Assert.Equal(item, read.FailedItem);
        Assert.Empty(read.Items); // all or none: nothing of a refused group is kept
    }

    private static string Items(int n) => "[" + string.Join(",", Enumerable.Repeat("""{"do":"trip"}""", n)) + "]";

    [Fact]
    public void A_group_reads_into_its_items_lines_in_order_with_the_defaults()
    {
        var read = Read("""{"iv":1,"items":[{"do":"trip"},{"do":"rebuff"},{"do":"quest","key":"tusk-female"}]}""");
        Assert.Null(read.Refusal);
        Assert.Null(read.FailedItem);
        Assert.Equal([1, 2, 3], read.Items.Select(i => i.N));
        Assert.Equal(["trip", "rebuff", "quest"], read.Items.Select(i => i.Do));
        Assert.Equal(["trip", "rebuff self", "quest tusk-female"], read.Items.Select(i => i.Line));
        Assert.Equal("tusk-female", read.Items[2].Args.GetProperty("key").GetString()); // the item as written, kept
        Assert.Equal(InstructBody.StopGroup, read.OnFail);
        Assert.False(read.Front);
        Assert.Equal(InstructionLimits.DefaultItemLife, read.Life);
        Assert.Contains("trip | rebuff self | quest tusk-female", read.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_field_the_design_names_is_read()
    {
        var read = Read("""{"iv":1,"on_fail":"next","after":null,"life_s":86400,"position":"front","items":[{"do":"home"}]}""", by: "owner");
        Assert.Null(read.Refusal);
        Assert.Equal(InstructBody.Next, read.OnFail);
        Assert.True(read.Front);
        Assert.Equal(TimeSpan.FromDays(1), read.Life);
        Assert.Equal("home", Assert.Single(read.Items).Line);

        var nulls = Read("""{"iv":1,"on_fail":null,"position":null,"life_s":null,"items":[{"do":"ladder"}]}""");
        Assert.Equal((InstructBody.StopGroup, false, InstructionLimits.DefaultItemLife), (nulls.OnFail, nulls.Front, nulls.Life));
        Assert.False(Read("""{"iv":1,"position":"end","items":[{"do":"den"}]}""").Front);
    }

    [Fact]
    public void After_reads_an_order_id_and_leaves_its_existence_to_the_runner()
    {
        // M7 slice S4: after is read, no longer refused not-built; whether the id is known is live state, which the runner judges.
        var read = Read("""{"iv":1,"after":"m0","items":[{"do":"trip"}]}""");
        Assert.Null(read.Refusal);
        Assert.Equal("m0", read.After);
        Assert.Equal("trip", Assert.Single(read.Items).Line);
        Assert.EndsWith("; after m0", read.Detail, StringComparison.Ordinal);
        Assert.Equal("d1.2", Read("""{"iv":1,"after":"d1.2","items":[{"do":"home"}]}""").After); // an instruction's item
        Assert.Null(Read("""{"iv":1,"after":null,"items":[{"do":"home"}]}""").After);
        Assert.Null(Read("""{"iv":1,"items":[{"do":"home"}]}""").After);
        Assert.DoesNotContain("after", Read("""{"iv":1,"items":[{"do":"home"}]}""").Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void A_group_holds_from_one_item_to_the_queues_cap()
    {
        Assert.Equal(InstructionLimits.QueueCap, Read($$"""{"iv":1,"items":{{Items(InstructionLimits.QueueCap)}}}""").Items.Count);
        Refused(Read($$"""{"iv":1,"items":{{Items(InstructionLimits.QueueCap + 1)}}}"""), "bad-items", InstructionLimits.QueueCap.ToString(CultureInfo.InvariantCulture));
        Refused(Read("""{"iv":1,"items":[]}"""), "bad-items", "1 to");
        Refused(Read("""{"iv":1}"""), "bad-items", "items must be");
        Refused(Read("""{"iv":1,"items":{"do":"trip"}}"""), "bad-items", "items must be");
    }

    [Theory]
    [InlineData("[]", "bad-args", "must be an object")]
    [InlineData("\"trip\"", "bad-args", "must be an object")]
    [InlineData("""{"items":[{"do":"trip"}]}""", "bad-iv", "version 1")]
    [InlineData("""{"iv":2,"items":[{"do":"trip"}]}""", "bad-iv", "version 1")]
    [InlineData("""{"iv":"1","items":[{"do":"trip"}]}""", "bad-iv", "version 1")]
    [InlineData("""{"iv":1,"why":"x","items":[{"do":"trip"}]}""", "bad-args", "'why' is no field of an instruct body")]
    [InlineData("""{"iv":1,"dry_run":true,"items":[{"do":"trip"}]}""", "bad-args", "'dry_run' is no field")]
    [InlineData("""{"iv":1,"on_fail":"retry","items":[{"do":"trip"}]}""", "bad-args", "on_fail must be")]
    [InlineData("""{"iv":1,"on_fail":1,"items":[{"do":"trip"}]}""", "bad-args", "on_fail must be")]
    [InlineData("""{"iv":1,"after":7,"items":[{"do":"trip"}]}""", "bad-args", "after must be an order id")]
    [InlineData("""{"iv":1,"after":"a b","items":[{"do":"trip"}]}""", "bad-args", "after must be an order id")]
    [InlineData("""{"iv":1,"after":"","items":[{"do":"trip"}]}""", "bad-args", "after must be an order id")]
    [InlineData("""{"iv":1,"after":"con","items":[{"do":"trip"}]}""", "bad-args", "after must be an order id")]
    [InlineData("""{"iv":1,"position":"middle","items":[{"do":"trip"}]}""", "bad-args", "position must be")]
    [InlineData("""{"iv":1,"position":"front","items":[{"do":"trip"}]}""", "owner-only", "by director")]
    [InlineData("""{"iv":1,"life_s":0,"items":[{"do":"trip"}]}""", "bad-life", "TODO(m7-item-life)")]
    [InlineData("""{"iv":1,"life_s":604801,"items":[{"do":"trip"}]}""", "bad-life", "604800")]
    [InlineData("""{"iv":1,"life_s":1.5,"items":[{"do":"trip"}]}""", "bad-life", "life_s must be")]
    [InlineData("""{"iv":1,"life_s":"60","items":[{"do":"trip"}]}""", "bad-life", "life_s must be")]
    public void A_body_is_refused_by_name(string args, string refusal, string detail) => Refused(Read(args), refusal, detail);

    [Fact]
    public void The_longest_life_is_the_cap_and_the_shortest_a_second()
    {
        Assert.Equal(InstructionLimits.MaxItemLife, Read($$"""{"iv":1,"life_s":{{(long)InstructionLimits.MaxItemLife.TotalSeconds}},"items":[{"do":"trip"}]}""").Life);
        Assert.Equal(TimeSpan.FromSeconds(1), Read("""{"iv":1,"life_s":1,"items":[{"do":"trip"}]}""").Life);
    }

    [Theory]
    [InlineData("""[{"do":"trip"},3]""", "bad-items", "item 2 must be an object", 2)]
    [InlineData("""[{"do":"trip"},{"key":"tusk-female"}]""", "bad-items", "item 2 must name its kind", 2)]
    [InlineData("""[{"do":""}]""", "bad-items", "item 1 must name its kind", 1)]
    [InlineData("""[{"do":7}]""", "bad-items", "item 1 must name its kind", 1)]
    [InlineData("""[{"do":"trip"},{"do":"trip"},{"do":"fly"}]""", "unknown-kind:fly", "'fly' is no instruction kind", 3)]
    [InlineData("""[{"do":"fly away!"}]""", "unknown-kind:flyaway", "'fly away!'", 1)]
    [InlineData("""[{"do":"..."}]""", "unknown-kind:?", "'...'", 1)]
    [InlineData("""[{"do":"Trip"}]""", "unknown-kind:Trip", "'Trip'", 1)]
    [InlineData("""[{"do":"quest-step","key":"tusk-female"}]""", "unknown-kind:quest-step", "no instruction kind", 1)]
    [InlineData("""[{"do":"trip"},{"do":"hunt","ground":"no-such-ground","until":"kills","n":5}]""", "unknown", "item 2 (hunt): no-such-ground has no ground profile", 2)]
    [InlineData("""[{"do":"hunt","ground":"no-such-ground","until":"item","n":5}]""", "bad-args", "item 1 (hunt): ", 1)]
    [InlineData("""[{"do":"trip"},{"do":"villa","until":"never"}]""", "bad-args", "item 2 (villa)", 2)]
    [InlineData("""[{"do":"trip"},{"do":"quest","key":"no-such-quest"}]""", "unknown-quest", "item 2 (quest): 'no-such-quest' is no quest", 2)]
    [InlineData("""[{"do":"learn","what":"Fireball"}]""", "not-built", "item 1 (learn): TODO(m6-cmd-learn-spell)", 1)]
    [InlineData("""[{"do":"rebuff","target":"both"}]""", "bad-args", "item 1 (rebuff)", 1)]
    [InlineData("""[{"do":"trip","n":2}]""", "bad-args", "'n' is no argument of trip", 1)]
    public void The_first_item_that_fails_refuses_the_whole_group_with_its_index(string items, string refusal, string detail, int item) =>
        Refused(Read($$"""{"iv":1,"items":{{items}}}"""), refusal, detail, item);

    [Fact]
    public void A_stub_kind_refuses_the_group_with_its_own_todo()
    {
        // No row of the registry is a stub since the villa was built; a test-only stub row keeps the not-built branch read (InstructBody.ReadOver's seam).
        Assert.DoesNotContain(InstructionKinds.All, k => !k.Built);
        var stub = new InstructionKind("dig", InstructionLane.Job, "items", [], "Digs a hole.", ["not-built"], InstructionRoles.Director | InstructionRoles.Owner, ResumeKind.Goal, "dig", _ => throw new InvalidOperationException("a stub row is never bound"), "m7-instr-dig");
        InstructionKind? Find(string name) => name == stub.Name ? stub : InstructionKinds.Find(name);

        Refused(InstructBody.ReadOver(Json("""{"iv":1,"items":[{"do":"trip"},{"do":"dig"}]}"""), "director", Find), "not-built", "item 2 (dig): TODO(m7-instr-dig): Digs a hole. This kind is listed and not built yet; nothing was done", 2);
        Assert.Null(InstructBody.ReadOver(Json("""{"iv":1,"items":[{"do":"trip"}]}"""), "director", Find).Refusal); // the registry's rows read as before through the seam
    }

    [Theory]
    [InlineData("step", "villa step")]
    [InlineData("owned", "villa owned")]
    public void A_villa_item_reads_into_its_line(string until, string line)
    {
        var read = Read($$"""{"iv":1,"items":[{"do":"villa","until":"{{until}}"}]}""");
        Assert.Null(read.Refusal);
        Assert.Equal(line, Assert.Single(read.Items).Line);
    }

    /// <summary>
    /// M7 S5 B14 (decision E7): a go needs its group's next item to act in its place: a buy at a vendor there, a get whose source stands there, a use or give of a target there. The place, the vendor and the targets are the
    /// catalogs' (the travel file's start, the profiles' vendors, the quest files' targets).
    /// </summary>
    [Fact]
    public void A_go_needs_an_act_at_its_place()
    {
        var home = Lifestone.Client.Session.Travel.TravelRoutes.Default.StartPlace;
        var vendor = PlaceStands.Vendors.First(v => v.PlaceKey == home && v.Sells.Count > 0);
        var ware = vendor.Sells[0].Wcid;
        var island = PlaceStands.Targets.First(t => t.Key == "brighteyes-the-tailor").PlaceKey;
        var away = PlaceStands.Vendors.First(v => v.PlaceKey is not null && v.PlaceKey != home && v.Sells.Count > 0);

        static InstructRead Built(string items) => Read($$"""{"iv":1,"items":{{items}}}""");

        var read = Built($$"""[{"do":"go","place":"{{home}}"},{"do":"buy","wcid":{{ware}},"have":2}]""");
        Assert.Null(read.Refusal);
        Assert.Equal(["go " + home, $"buy {ware} 2"], read.Items.Select(i => i.Line));
        Assert.Null(Built($$"""[{"do":"go","npc":"pathwarden-thorolf"},{"do":"give","target":"pathwarden-thorolf","item":{{ware}}}]""").Refusal);
        Assert.Null(Built($$"""[{"do":"go","place":"{{home}}"},{"do":"buy","wcid":{{ware}},"have":2},{"do":"go","place":"{{island}}"},{"do":"give","target":"brighteyes-the-tailor","item":{{ware}}}]""").Refusal);
        Assert.Null(Built($$"""[{"do":"buy","wcid":{{ware}},"have":2}]""").Refusal); // an act alone goes by its own go

        Refused(Built($$"""[{"do":"go","place":"{{home}}"}]"""), "go-alone:no-purpose", "item 1 (go)", 1);
        Refused(Built($$"""[{"do":"trip"},{"do":"go","place":"{{home}}"}]"""), "go-alone:no-purpose", "the group's last item", 2);
        Refused(Built($$"""[{"do":"go","place":"{{home}}"},{"do":"trip"}]"""), "go-alone:no-purpose", "(trip) is no buy", 1);
        Refused(Built($$"""[{"do":"go","place":"{{home}}"},{"do":"equip","wcid":{{ware}}}]"""), "go-alone:no-purpose", "(equip) is no buy", 1);
        Refused(Built($$"""[{"do":"go","place":"{{away.PlaceKey}}"},{"do":"buy","wcid":{{ware}},"have":2,"vendor":"{{vendor.Key}}"}]"""), "go-alone:no-purpose", "acts in " + home, 1);
    }

    [Fact]
    public void Front_is_the_owners_alone()
    {
        Assert.True(Read("""{"iv":1,"position":"front","items":[{"do":"trip"}]}""", by: "owner").Front);
        foreach (var by in new[] { "director", "observer", "lead", "Owner" })
        {
            Refused(Read("""{"iv":1,"position":"front","items":[{"do":"trip"}]}""", by), "owner-only", "by " + by);
        }
    }
}
