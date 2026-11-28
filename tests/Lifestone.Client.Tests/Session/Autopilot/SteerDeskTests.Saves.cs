using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Bus;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Session;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// The saved sheets (docs/autopilot-steer-contract.md, section 2): the desk keeps a recent copy of every section in <c>sheets/</c>, on a timer spread one section a frame and at its normal close, so a reader answers while the
/// game is not running. A probe still builds fresh, and its copy stands until the MCP has read it.
/// </summary>
public sealed partial class SteerDeskTests
{
    private static int SheetWrites(DeskRig rig) => rig.Disk.Ops.Count(o => o.StartsWith("replace sheets/", StringComparison.Ordinal));

    /// <summary>The desk's first frame, then the clock moved to the timed save's first pass.</summary>
    private static void ToFirstSave(DeskRig rig)
    {
        rig.Turn();
        rig.Advance(OrderDesk.SheetSaveSeconds);
    }

    [Fact]
    public void The_timed_save_writes_every_lasting_section_one_a_frame_each_with_its_time()
    {
        var rig = new DeskRig(output);
        ToFirstSave(rig);
        var frames = 0;
        var before = SheetWrites(rig);
        while (frames < 3 * SteerPicture.Sections.Count)
        {
            rig.Turn();
            frames++;
            var wrote = SheetWrites(rig) - before;
            before += wrote;
            Assert.True(wrote <= OrderDesk.SheetsSavedPerFrame, $"frame {frames} wrote {wrote} sheets, over {OrderDesk.SheetsSavedPerFrame}");
            if (OrderDesk.SavedSections.All(s => rig.Disk.Files.ContainsKey($"sheets/{s}.json")))
            {
                break;
            }
        }

        Assert.Equal(OrderDesk.SavedSections.Count, frames); // the pass is spread: one section a frame
        var now = rig.Now;
        foreach (var section in OrderDesk.SavedSections)
        {
            using var sheet = JsonDocument.Parse(rig.Disk.Files[$"sheets/{section}.json"]);
            Assert.Equal(section, sheet.RootElement.GetProperty("section").GetString());
            Assert.Equal(now, sheet.RootElement.GetProperty("at_utc").GetString());
        }

        Assert.Equal(["nearby", "vendor"], SteerPicture.Sections.Except(OrderDesk.SavedSections));
        Assert.DoesNotContain(SteerPicture.ExamineSection, SteerPicture.Sections); // one item's lines, written only when asked about it
        Assert.False(rig.Disk.Files.ContainsKey("sheets/nearby.json"));
        Assert.False(rig.Disk.Files.ContainsKey("sheets/vendor.json"));

        // the pass has ended: nothing more until the next interval, which starts the next pass
        var ended = SheetWrites(rig);
        rig.Turn();
        Assert.Equal(ended, SheetWrites(rig));
        rig.Advance(OrderDesk.SheetSaveSeconds);
        rig.Turn();
        Assert.Equal(ended + 1, SheetWrites(rig));
    }

    [Fact]
    public void A_normal_close_writes_every_section_and_a_faulted_close_writes_none()
    {
        var rig = new DeskRig(output);
        rig.Turn();
        rig.Desk.Close("the game is closing", rig.View, fault: false);
        rig.Spool.Step(1e6);
        Assert.False(rig.Disk.Files.ContainsKey($"sheets/{SteerPicture.ExamineSection}.json")); // one item's lines, never written without the item
        foreach (var section in SteerPicture.Sections)
        {
            using var sheet = JsonDocument.Parse(rig.Disk.Files[$"sheets/{section}.json"]);
            Assert.Equal(section, sheet.RootElement.GetProperty("section").GetString());
            Assert.Equal(rig.Now, sheet.RootElement.GetProperty("at_utc").GetString());
        }

        var ops = rig.Disk.Ops;
        Assert.True(ops.LastIndexOf("replace sheets/recent.json") < ops.LastIndexOf("replace " + SteerSpool.StatusFile), "the last picture follows the sheets");

        var faulted = new DeskRig(output);
        faulted.Turn();
        faulted.Desk.Close("the steer folder failed", faulted.View);
        faulted.Spool.Step(1e6);
        Assert.Equal(0, SheetWrites(faulted));
    }

    [Fact]
    public void A_probes_since_and_limit_answer_the_probe_and_the_timed_save_leaves_its_copy_for_an_interval()
    {
        var rig = new DeskRig(output);
        var chat = rig.View.State.Chat;
        for (var i = 0; i < 5; i++)
        {
            chat.Add(new ChatLine(rig.View.Clock.Now, ChatKind.System, 0, null, 0, "line " + i.ToString(CultureInfo.InvariantCulture)));
        }

        ToFirstSave(rig);
        var since = chat.Total - 3;
        rig.Drop("c", "sheet", $"\"section\":\"chat\",\"since\":{since},\"limit\":2");
        for (var i = 0; i < OrderDesk.SavedSections.Count + 2; i++)
        {
            rig.Turn(); // the probe is answered on the pass's first frame, and the pass goes on through every section
        }

        Assert.Equal(("done", "sheet:chat"), rig.Result("c"));
        var sheet = JsonDocument.Parse(rig.Disk.Files["sheets/chat.json"]).RootElement;
        Assert.Equal(since, sheet.GetProperty("since").GetInt64()); // the probe's page, not the saved copy's newest rows
        Assert.Equal([since, since + 1], sheet.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("n").GetInt64()));
        Assert.Equal(1, rig.Disk.Ops.Count(o => o == "replace sheets/chat.json"));
        Assert.True(OrderDesk.SavedSections.Where(s => s != "chat").All(s => rig.Disk.Files.ContainsKey($"sheets/{s}.json")));

        // a pass one interval on saves chat again, with its default window
        rig.Advance(OrderDesk.SheetSaveSeconds);
        for (var i = 0; i < OrderDesk.SavedSections.Count; i++)
        {
            rig.Turn();
        }

        sheet = JsonDocument.Parse(rig.Disk.Files["sheets/chat.json"]).RootElement;
        Assert.Equal(chat.Total, sheet.GetProperty("next").GetInt64());
        Assert.Equal(chat.Total - chat.Count, sheet.GetProperty("since").GetInt64()); // five lines: all of them, under the default rows

        // and a probe after the save still answers with its own args
        rig.Drop("d", "sheet", $"\"section\":\"chat\",\"since\":{since},\"limit\":1", sequence: 2);
        rig.Turn();
        sheet = JsonDocument.Parse(rig.Disk.Files["sheets/chat.json"]).RootElement;
        Assert.Equal([since], sheet.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("n").GetInt64()));
    }

    [Fact]
    public void The_timed_save_waits_while_nothing_of_the_character_is_read()
    {
        var rig = new DeskRig(output);
        ToFirstSave(rig);
        rig.View.State.Self.Qualities.IsKnown = false; // as after a reconnect, before the description arrives
        for (var i = 0; i < OrderDesk.SavedSections.Count; i++)
        {
            rig.Turn();
        }

        Assert.Equal(0, SheetWrites(rig));
        rig.Desk.Close("the game is closing", rig.View, fault: false);
        rig.Spool.Step(1e6);
        Assert.Equal(0, SheetWrites(rig)); // the older copies stand
    }

    [Fact]
    public void A_log_off_saves_every_sheet_while_she_is_still_in_the_world_and_nothing_out_of_it_writes_over_them()
    {
        var rig = new DeskRig(output);
        Assert.Equal(SessionPhase.InWorld, rig.View.State.Phase);
        rig.Turn(); // the desk hears the bus from its first frame
        ((EventBus)rig.View.Events).Publish(new LogOffRequested(rig.View.Clock.Now, false));
        rig.Spool.Step(1e6);
        var saved = SteerPicture.Sections.ToDictionary(s => s, s => rig.Disk.Files[$"sheets/{s}.json"]);
        using (var equipped = JsonDocument.Parse(saved["equipped"]))
        {
            Assert.Equal(rig.Now, equipped.RootElement.GetProperty("at_utc").GetString());
        }

        var inWorld = rig.Disk.Files[SteerSpool.InWorldStatusFile];
        Assert.Equal(rig.Disk.Files[SteerSpool.StatusFile], inWorld); // the picture at the decision, in both files

        // the server's answer takes her to character select: no timed pass and no close writes a sheet or the in-world picture again
        rig.View.State.Phase = SessionPhase.CharacterSelect;
        var writes = SheetWrites(rig);
        rig.Advance(OrderDesk.SheetSaveSeconds);
        for (var i = 0; i < OrderDesk.SavedSections.Count; i++)
        {
            rig.Turn();
        }

        rig.Desk.Close("the game is closing", rig.View, fault: false);
        rig.Spool.Step(2e6);
        Assert.Equal(writes, SheetWrites(rig));
        Assert.Equal(saved, SteerPicture.Sections.ToDictionary(s => s, s => rig.Disk.Files[$"sheets/{s}.json"]));
        Assert.Equal(inWorld, rig.Disk.Files[SteerSpool.InWorldStatusFile]);
        Assert.Contains("\"phase\":\"CharacterSelect\"", rig.Disk.Files[SteerSpool.StatusFile], StringComparison.Ordinal); // the live picture still tells the truth
    }

    [Fact]
    public void The_in_world_picture_follows_each_status_write_in_the_world_and_keeps_the_last_one_after()
    {
        var rig = new DeskRig(output);
        rig.Turn();
        Assert.Equal(rig.Disk.Files[SteerSpool.StatusFile], rig.Disk.Files[SteerSpool.InWorldStatusFile]);
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        var last = rig.Disk.Files[SteerSpool.StatusFile];
        Assert.Equal(last, rig.Disk.Files[SteerSpool.InWorldStatusFile]); // the same body at each write

        rig.View.State.Phase = SessionPhase.CharacterSelect;
        rig.Advance(OrderDesk.StatusSeconds);
        rig.Turn();
        Assert.NotEqual(last, rig.Disk.Files[SteerSpool.StatusFile]);
        Assert.Equal(last, rig.Disk.Files[SteerSpool.InWorldStatusFile]);
        Assert.Equal(2, rig.Disk.Ops.Count(o => o == "replace " + SteerSpool.InWorldStatusFile)); // the two in-world writes, none since
    }

    [Fact]
    [Trait("Tier", "Timing")] // desk-sheet-save-cost: a wall-clock measure of the timed save on the game thread; a busy machine stretches it (rerun alone, then report the numbers)
    public void The_timed_sheet_save_stays_inside_the_desks_budget()
    {
        var rig = new DeskRig(output);
        rig.Logic.Toggle(rig.View);
        Assert.True(rig.RunUntil(() => rig.Fighting));
        for (var i = 0; i < ChatLog.Capacity; i++)
        {
            rig.View.State.Chat.Add(new ChatLine(rig.View.Clock.Now, ChatKind.Speech, 2, "A speaker", 0x50000002, "a line of chat of an ordinary length, said in town " + i.ToString(CultureInfo.InvariantCulture)));
        }

        for (var i = 0; i < ActionLog.Capacity; i++)
        {
            rig.View.ActionLog.Add(new ActionLogEntry(i, default, default, "an action's summary " + i.ToString(CultureInfo.InvariantCulture), new ActionOutcome(ActionOutcomeKind.Confirmed), rig.View.Clock.Now, rig.View.Clock.Now));
        }

        rig.Turn();
        var frames = new List<double>();
        var passes = new List<double>();
        var bySection = OrderDesk.SavedSections.ToDictionary(s => s, _ => new List<double>());
        for (var pass = 0; pass <= 30; pass++)
        {
            rig.Advance(OrderDesk.SheetSaveSeconds - 0.1);
            rig.Turn(); // the picture falls due here, so the pass's frames below measure the save alone
            rig.Advance(0.1);
            var sum = 0.0;
            for (var i = 0; i < OrderDesk.SavedSections.Count; i++)
            {
                var started = Stopwatch.GetTimestamp();
                rig.Desk.Tick(rig.View, rig.Logic);
                var ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                rig.Spool.Step(1e6 + pass);
                if (pass == 0)
                {
                    continue; // the first pass is the code's first run (its compile), once a process: named apart below
                }

                frames.Add(ms);
                bySection[OrderDesk.SavedSections[i]].Add(ms);
                sum += ms;
            }

            if (pass > 0)
            {
                passes.Add(sum);
            }
        }

        Assert.True(OrderDesk.SavedSections.All(s => rig.Disk.Files.ContainsKey($"sheets/{s}.json")));
        frames.Sort();
        passes.Sort();
        var median = frames[frames.Count / 2];
        var dearest = bySection.Select(p => (Section: p.Key, Median: p.Value.Order().ElementAt(p.Value.Count / 2))).MaxBy(p => p.Median);
        output.WriteLine($"timed save: a frame's median {median:0.###} ms, 95th {frames[(int)(frames.Count * 0.95)]:0.###} ms, worst {frames[^1]:0.###} ms; the dearest section {dearest.Section} at a median {dearest.Median:0.###} ms; a whole pass's median {passes[passes.Count / 2]:0.###} ms, worst {passes[^1]:0.###} ms");
        Assert.True(dearest.Median < 2.0, $"the {dearest.Section} save frame's median took {dearest.Median:0.###} ms (design section 9: a sheet at most 2 ms)");
    }
}
