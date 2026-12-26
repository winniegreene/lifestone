using System.Text.Json.Nodes;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Commands;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using static Lifestone.Client.Tests.Session.Autopilot.AutopilotRig;
using Kinds = Lifestone.Client.Session.Autopilot.Instructions.Kinds;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The town errands end to end over the desk rig (docs/instructions.md section 3, "Compiled errands", and section 11's S5 row, "go here, get this item, buy this item"): a model's <c>instruct</c> of a go, a get and a buy, read by the real
/// rows, fused by the real runner, taken at home by the real scenario, compiled by the real compiler into one quest, whose station alone is scripted (it hands her the wares its buy steps name, as the counter would, and ends as the
/// quest station's fields say). Then a restart while that quest runs, over one order book: the group comes back held:resume and the take reads each item's Already first. Then a warning the counter names reaches its item's report
/// (the owner's ruling 5). Every place, vendor and ware is read from the catalogs and the take's own read view (<see cref="PlaceStands"/>, <see cref="ItemSources"/>, <see cref="OrderTurn"/>), never typed.
/// </summary>
public sealed partial class SteerDeskTests
{
    /// <summary>The character the order book binds to (the scripted world names its player otherwise, so the rig names her, as <c>AutopilotRestartBookTests</c> does).</summary>
    private const string ErrandCharacter = "BSD Mage";

    /// <summary>The number of additional copies ordered for the second ware.</summary>
    private const int ErrandHave = 2;

    /// <summary>One town errand's facts and the additional copies needed over the rig's starting stock.</summary>
    private sealed record TownErrand(string Place, string Vendor, uint W1, uint W2, int GetHave = 1, int BuyHave = ErrandHave);

    /// <summary>
    /// The first catalog vendor, read at the take's view at home, in a travel place she does not stand in, which the town trip reaches (<see cref="Kinds.Go.Reach"/>) and whose counter she can use (<see cref="Kinds.Buy.Counter"/>), with a
    /// ware the get's vendor source names him for (<see cref="ItemSources.Of"/>) and no other place sells and a second ware. The order tops up both stacks from the live stock count.
    /// </summary>
    private static TownErrand ErrandAt(OrderTurn turn)
    {
        foreach (var listing in PlaceStands.Vendors)
        {
            if (listing.Stand is not { } stand || stand.PlaceKey == turn.BodyPlace || PlaceStands.VendorRefusal(listing.Key) is not null || PlaceStands.Place(stand.PlaceKey) is not { } place)
            {
                continue;
            }

            if (Kinds.Go.Reach(turn, place, null).Refusal is not null || Kinds.Buy.Counter(turn, stand) is not null)
            {
                continue;
            }

            var w1 = listing.Sells.Select(w => w.Wcid).FirstOrDefault(w => ItemSources.Of(w, "vendor", out _)?.Vendor?.Key == listing.Key && PlaceStands.VendorsSelling(w).Select(v => v.PlaceKey).Distinct(StringComparer.Ordinal).Count() == 1); // sold in this place alone: a get that names no vendor is refused when its sellers stand in several (Kinds.Go.GroupRefusal)
            var w2 = listing.Sells.Select(w => w.Wcid).FirstOrDefault(w => w != w1);
            if (w1 != 0 && w2 != 0)
            {
                return new TownErrand(stand.PlaceKey, listing.Key, w1, w2, turn.Held(w1) + 1, turn.Held(w2) + ErrandHave);
            }
        }

        throw new InvalidOperationException($"no reachable vendor away from {turn.BodyPlace} has two wares and an unambiguous get source");
    }

    /// <summary>The instruction: go to the place, get one additional copy of the first ware, and buy two more of the second at the named vendor. With <paramref name="buyOnly"/>, send just the go and the buy.</summary>
    private static JsonObject ErrandBody(TownErrand e, bool buyOnly = false)
    {
        var items = new JsonArray(new JsonObject { ["do"] = "go", ["place"] = e.Place });
        if (!buyOnly)
        {
            items.Add(new JsonObject { ["do"] = "get", ["wcid"] = e.W1, ["have"] = e.GetHave, ["from"] = "vendor" });
        }

        items.Add(new JsonObject { ["do"] = "buy", ["wcid"] = e.W2, ["have"] = e.BuyHave, ["vendor"] = e.Vendor });
        return new JsonObject { ["iv"] = InstructBody.Version, ["items"] = items };
    }

    /// <summary>
    /// The compiled quest's scripted station: at its first step she is given each ware a buy step of the compiled quest names that <paramref name="gives"/> admits, its count as the step says (the counter's work); then it ends well with
    /// every step passed (when <paramref name="ends"/>), its fields as the quest station writes them, with <paramref name="warning"/> on the first buy step of that ware when given. Null for any other station.
    /// </summary>
    private static ScriptedRun? ErrandStation(StationSpec spec, ApWorld w, Func<AutopilotScenario?> scenario, List<string> keys, Func<QuestStep, bool> gives, bool ends = true, (uint Wcid, string Text)? warning = null)
    {
        var key = spec.Arguments.GetValueOrDefault(JourneyPlans.QuestArgument);
        if (spec.Kind != StationKinds.Quest || key?.StartsWith(ErrandCompiler.KeyPrefix, StringComparison.Ordinal) != true)
        {
            return null;
        }

        keys.Add(key);
        var quest = scenario()!.QuestOf(key)!;
        var steps = quest.Steps.Count;
        (int Step, string Warning)[] warned = warning is { } wn && quest.Steps.FirstOrDefault(s => s.Kind == QuestStepKind.Buy && s.Item?.Wcid == wn.Wcid) is { } at ? [(at.Index, wn.Text)] : [];
        double? givenAt = null;
        return new ScriptedRun(
            spec.Name,
            n =>
            {
                if (n == 0)
                {
                    foreach (var step in quest.Steps.Where(s => s.Kind == QuestStepKind.Buy && gives(s)))
                    {
                        w.Trip.Own(step.Item!.Name, step.Item.Wcid!.Value, VendorRig.MiscType, 1, (ushort)step.Count!.Value);
                    }

                    givenAt = w.Now;
                }

                return ends && w.Now > givenAt ? ScenarioStatus.Succeeded : null; // the scripted server's messages land at the world's next tick, not in this frame

            },
            () => $"key={key} from={spec.Arguments[JourneyPlans.FromArgument]} steps={steps}/{steps} done=yes xp=+0 reward_line=0 timer=none ok=yes fail=none" + QuestRun.WarningsFieldOf(warned));
    }

    /// <summary>
    /// The desk rig's character is the scripted player again (<see cref="VendorRig.Player"/>, in place of the rig's <see cref="DeskRig.Self"/>), so the wares the station hands her land in her own pack, and the book binds to her by
    /// <see cref="ErrandCharacter"/>.
    /// </summary>
    private static DeskRig AsPlayer(DeskRig rig)
    {
        rig.View.State.Self.Guid = VendorRig.Player;
        rig.View.State.Self.Name = ErrandCharacter;
        return rig;
    }

    /// <summary>Drops an <c>instruct</c> the MCP's own builder wrote, issued now, guarded by the scripted player's guid.</summary>
    private static void ErrandSend(DeskRig rig, string id, JsonObject body)
    {
        var now = rig.View.Clock.Time.GetUtcNow();
        rig.Disk.Drop($"1-{id}.json", SteerEnvelope.Text(id, SteerKinds.Instruct, body, "director", "the errand tests", now, 60, VendorRig.Player, boot: null, dryRun: false), now);
        rig.Turn();
        Assert.Equal(("running", "accepted"), rig.Result(id));
    }

    /// <summary>The rig's run started, its first scenario made at home: the take's read view there, and the errand it admits.</summary>
    private static TownErrand StartAtHome(DeskRig rig)
    {
        AsPlayer(rig);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Logic.Scenario is not null), "the dial made no scenario");
        Assert.Equal(AutopilotPlace.Home, AutopilotScenario.Classify(rig.View.State, rig.World.Ground));
        return ErrandAt(rig.Logic.Scenario!.TurnOf(rig.View));
    }

    [Fact]
    public void Go_here_get_this_item_buy_this_item_is_one_compiled_quest_whose_three_item_reports_and_envelope_end_done()
    {
        DeskRig rig = null!;
        var keys = new List<string>();
        rig = new DeskRig(output, observeOnly: true, orders: true, setUp: w => w.Factory.Script = spec => ErrandStation(spec, w, () => rig.Logic.Scenario, keys, _ => true));
        var errand = StartAtHome(rig);
        Assert.True(rig.RunUntil(() => rig.Fighting), "the run never fought");

        ErrandSend(rig, "m1", ErrandBody(errand));
        Assert.True(Frames(rig, () => rig.Result("m1").State != "running"), "the envelope never ended");

        // one compiled quest for the three, each item ending by its own proof read live
        var key = Assert.Single(keys);
        Assert.Equal(ErrandCompiler.KeyPrefix + "m1.1", key);
        var quest = rig.Logic.Scenario!.QuestOf(key)!;
        Assert.True(quest.Compiled);
        Assert.Equal([(errand.W1, 1), (errand.W2, ErrandHave)], quest.Steps.Where(s => s.Kind == QuestStepKind.Buy).Select(s => (s.Item!.Wcid!.Value, s.Count!.Value)));
        Assert.Equal(("done", "done"), rig.Result("m1.1"));
        Assert.Equal(("done", "done"), rig.Result("m1.2"));
        Assert.Equal(("done", "done"), rig.Result("m1.3"));
        Assert.Equal(("done", "done"), rig.Result("m1"));
        Assert.Contains("errand-done:" + key, rig.Report("m1.3").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains("GearInventory.CountOf", rig.Report("m1.2").GetProperty("detail").GetString(), StringComparison.Ordinal); // the get's proof: what she holds, read live
        var turn = rig.Logic.Scenario.TurnOf(rig.View);
        Assert.Equal((errand.GetHave, errand.BuyHave), (turn.Held(errand.W1), turn.Held(errand.W2)));
        Assert.Equal(AutopilotMode.Running, rig.Logic.Mode); // the ladder goes on
    }

    [Fact]
    public void A_restart_while_the_compiled_quest_runs_resumes_the_group_held_until_her_start_checks_and_an_item_already_true_ends_done_already()
    {
        // the first process: the order book bound to her, the group taken and its quest running; the get's ware is in her pack when the process dies
        var store = new MemoryCheckpointStore();
        TownErrand? errand = null;
        DeskRig first = null!;
        var firstKeys = new List<string>();
        first = new DeskRig(output, observeOnly: true, orders: true, book: new OrderBookBinding(store, ErrandCharacter, 1), setUp: w => w.Factory.Script = spec => ErrandStation(spec, w, () => first.Logic.Scenario, firstKeys, s => s.Item?.Wcid == errand!.W1, ends: false));
        errand = StartAtHome(first);
        Assert.True(first.RunUntil(() => first.Fighting), "the first run never fought");
        ErrandSend(first, "m1", ErrandBody(errand));
        Assert.True(
            Frames(first, () => firstKeys.Count == 1 && first.Logic.Scenario!.TurnOf(first.View).Held(errand.W1) == errand.GetHave && SavedItem(store, "m1.1")?.State == CommandEntryState.Running),
            $"the compiled quest never ran with the lead saved taken: keys {firstKeys.Count}, held {first.Logic.Scenario!.TurnOf(first.View).Held(errand.W1)}, saved {SavedItem(store, "m1.1")?.State.ToString() ?? "none"}, the lead {first.Result("m1.1")}");
        Assert.Equal(("running", "taken"), first.Result("m1.1"));
        Assert.Equal(("running", "fused:m1.1"), first.Result("m1.2"));
        Assert.Equal(("running", "fused:m1.1"), first.Result("m1.3"));

        // the kill: no flush, no close. The second process over the same book and run folder, its clock past the first one's; the server keeps what she bought, so her pack holds the get's ware
        var (lastUtc, w1Name) = (first.View.Clock.Time.GetUtcNow(), ItemSources.NameOf(errand.W1) ?? "the get's ware");
        DeskRig second = null!;
        var keys = new List<string>();
        second = new DeskRig(
            output,
            observeOnly: true,
            orders: true,
            disk: first.Disk,
            start: lastUtc.AddSeconds(1),
            book: new OrderBookBinding(store, ErrandCharacter, 2),
            setUp: w =>
            {
                w.Trip.Vendor.R.Tick(Math.Max(0, (lastUtc - w.Trip.View.Clock.Time.GetUtcNow()).TotalSeconds) + 2);
                w.Trip.Own(w1Name, errand.W1, VendorRig.MiscType, 1, 1);
                w.Factory.Script = spec => ErrandStation(spec, w, () => second.Logic.Scenario, keys, _ => true);
            });
        AsPlayer(second);
        var orders = second.Orders;
        Assert.Equal(["m1.1", "m1.2", "m1.3"], orders.Queued.Select(e => e.Id));
        Assert.All(orders.Queued, e => Assert.Equal((CommandEntryState.Queued, "held:resume", true), (e.State, e.Name, e.Resumed)));
        var (lead, get, buy) = (orders.Queued[0], orders.Queued[1], orders.Queued[2]);
        Assert.Equal(1, lead.Cuts); // the restart cut the taken lead once
        Assert.Equal([get, buy], lead.FuseMembers); // the fusion marked again over the book's items

        // the desk's first frame posts each kept id's report again; while she is off nothing resumed starts the dial
        second.Turn();
        Assert.Equal(("running", "accepted"), second.Result("m1"));
        Assert.Equal(("running", "held:resume"), second.Result("m1.1"));
        Frames(second, () => false, frames: 8);
        Assert.Equal(AutopilotMode.Off, second.Logic.Mode);
        Assert.Equal(["held:resume", "held:resume", "held:resume"], new[] { lead, get, buy }.Select(e => e.Name));

        // a person's start: while her start checks run every item stays held:resume; then the lead is asked again and the take reads each item's Already first
        second.Logic.Toggle(second.View);
        var (auditing, early) = (0, new List<string>());
        Assert.True(
            Frames(
                second,
                () =>
                {
                    if (second.Logic.Mode == AutopilotMode.Running && second.Logic.Scenario is { AuditDone: false })
                    {
                        auditing++;
                        early.AddRange(new[] { lead, get, buy }.Where(e => e.Name != "held:resume").Select(e => $"{e.Id} {e.State}:{e.Name}"));
                    }

                    return second.Result("m1").State != "running";
                }),
            "the envelope never ended after the restart");
        Assert.True(auditing > 0, "no frame ran her start checks");
        Assert.Empty(early);

        // the get was already true: it ends done:already, and so does the go that served it (a go is already when its act is);
        // only the buy and its own go compile into the one quest
        var key = Assert.Single(keys);
        Assert.Equal([errand.W2], second.Logic.Scenario!.QuestOf(key)!.Steps.Where(s => s.Kind == QuestStepKind.Buy).Select(s => s.Item!.Wcid!.Value));
        Assert.Equal(("done", CommandRunner.AlreadyName), second.Result("m1.1"));
        Assert.Equal(("done", CommandRunner.AlreadyName), second.Result("m1.2"));
        Assert.Equal(("done", "done"), second.Result("m1.3"));
        Assert.Equal(("done", "done"), second.Result("m1"));
        Assert.Equal(1, lead.Cuts); // one cut counted: the restart's, never a second
        Assert.Contains(second.World.Lines, l => l.Contains("check before: item m1.2 (get ", StringComparison.Ordinal) && l.Contains("): already: ", StringComparison.Ordinal)); // read first at the take
        var turn = second.Logic.Scenario.TurnOf(second.View);
        Assert.Equal((errand.GetHave, errand.BuyHave), (turn.Held(errand.W1), turn.Held(errand.W2)));
    }

    [Fact]
    public void A_risk_the_counter_runs_past_ends_its_item_done_and_its_report_names_the_warning()
    {
        DeskRig rig = null!;
        var keys = new List<string>();
        TownErrand? errand = null;
        var said = $"{CheckedBuy.PurseReserve}: the test's counter paid into the trip's reserve"; // the station is scripted: its warning field is the quest station's own form (QuestRun.WarningsFieldOf)
        rig = new DeskRig(output, observeOnly: true, orders: true, setUp: w => w.Factory.Script = spec => ErrandStation(spec, w, () => rig.Logic.Scenario, keys, _ => true, warning: (errand!.W2, said)));
        errand = StartAtHome(rig);
        Assert.True(rig.RunUntil(() => rig.Fighting), "the run never fought");

        ErrandSend(rig, "m1", ErrandBody(errand, buyOnly: true));
        Assert.True(Frames(rig, () => rig.Result("m1").State != "running"), "the envelope never ended");

        Assert.Equal(("done", "done"), rig.Result("m1.1"));
        Assert.Equal(("done", "done"), rig.Result("m1.2")); // the order runs past the risk
        Assert.Equal(("done", "done"), rig.Result("m1"));
        Assert.Contains("warning " + said, rig.Report("m1.2").GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.DoesNotContain("warning ", rig.Report("m1.1").GetProperty("detail").GetString(), StringComparison.Ordinal); // the go ran past nothing
        Assert.Contains(rig.World.Lines, l => l.Contains("(m1.2): warning " + CheckedBuy.PurseReserve, StringComparison.Ordinal)); // one warning line in the log, naming the item
    }

    /// <summary>The saved book's item <paramref name="id"/>, or null (no book written yet, or no such item).</summary>
    private static OrderBookItem? SavedItem(MemoryCheckpointStore store, string id) =>
        store.Json is { } json && OrderBookData.Parse(json, ErrandCharacter, out _) is { } book ? book.Items.FirstOrDefault(i => i.Id == id) : null;
}
