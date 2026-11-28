using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>The <c>doll_render</c> probe at the desk (docs/autopilot-steer-contract.md, "The doll picture"): its arguments, its refusals, its rate limit and its report. The drawing is the Godot host's and is proved live.</summary>
public sealed partial class SteerDeskTests
{
    private sealed class FakeDoll : ISteerDoll
    {
        public List<string> Asked { get; } = [];

        public (string Name, string Detail)? Refuse { get; set; }

        public SteerDollRender? Last { get; private set; }

        public SteerDollRender? Render(string stance, string file, out (string Name, string Detail)? refusal)
        {
            Asked.Add($"{stance} {file}");
            refusal = Refuse;
            return Refuse is null ? Last = new SteerDollRender(stance, 400, 600) { Style = stance == "combat" ? CombatStances.Magic : 0 } : null;
        }
    }

    [Theory]
    [InlineData("", "combat")]
    [InlineData("\"stance\":\"combat\"", "combat")]
    [InlineData("\"stance\":\"rest\"", "rest")]
    public void A_doll_render_draws_the_stance_asked_combat_by_default_and_reports_when_its_file_is_saved(string args, string stance)
    {
        var doll = new FakeDoll();
        var rig = new DeskRig(output, doll: doll);
        rig.Drop("d", "doll_render", args);
        rig.Turn();
        Assert.Equal([$"{stance} shots/doll-{stance}.png"], doll.Asked);
        Assert.Equal(("running", "drawing"), rig.Result("d"));

        doll.Last!.MarkSaved();
        rig.Turn();
        Assert.Equal(("running", "drawing"), rig.Result("d")); // the read-back's cost is not known yet

        (doll.Last.SetupMilliseconds, doll.Last.PoseMilliseconds, doll.Last.ReadbackMilliseconds, doll.Last.MainThreadMilliseconds) = (1.5, 1.25, 0.5, 3.25);
        doll.Last.FrameMilliseconds = 19.5;
        doll.Last.Transparent = true;
        rig.Turn();
        Assert.Equal(("done", "doll:" + stance), rig.Result("d"));
        var evidence = rig.Report("d").GetProperty("evidence");
        Assert.Equal($"shots/doll-{stance}.png", evidence.GetProperty("file").GetString());
        Assert.Equal(stance, evidence.GetProperty("stance").GetString());
        Assert.Equal((400, 600), (evidence.GetProperty("width").GetInt32(), evidence.GetProperty("height").GetInt32()));
        Assert.Equal((3.25, 1.5, 1.25, 0.5), (evidence.GetProperty("main_thread_ms").GetDouble(), evidence.GetProperty("setup_ms").GetDouble(), evidence.GetProperty("pose_ms").GetDouble(), evidence.GetProperty("readback_ms").GetDouble()));
        Assert.Equal(19.5, evidence.GetProperty("frame_ms").GetDouble());
        Assert.Equal(SteerGearHash.Of(rig.View.State), evidence.GetProperty("gear").GetString());
        Assert.Equal(stance == "combat" ? "Magic" : null, evidence.GetProperty("style").GetString());
        Assert.True(evidence.GetProperty("transparent").GetBoolean());
        Assert.True(DateTimeOffset.TryParse(evidence.GetProperty("utc").GetString(), out _));
    }

    [Theory]
    [InlineData("\"stance\":\"peace\"")]
    [InlineData("\"stance\":1")]
    [InlineData("\"stance\":null")]
    public void A_doll_render_takes_only_combat_or_rest(string args)
    {
        var doll = new FakeDoll();
        var rig = new DeskRig(output, doll: doll);
        rig.Drop("d", "doll_render", args);
        rig.Turn();
        Assert.Equal(("refused", "bad-args"), rig.Result("d"));
        Assert.Empty(doll.Asked);
    }

    [Fact]
    public void A_doll_render_with_no_doll_a_missing_stance_or_a_failed_drawing_is_named()
    {
        var bare = new DeskRig(output);
        bare.Drop("d", "doll_render");
        bare.Turn();
        Assert.Equal(("refused", "no-doll"), bare.Result("d"));

        var doll = new FakeDoll { Refuse = ("no-stance", "motion table 0x09000001 has no default state for Magic") };
        var rig = new DeskRig(output, doll: doll);
        rig.Drop("a", "doll_render");
        rig.Turn();
        Assert.Equal(("refused", "no-stance"), rig.Result("a"));
        Assert.Contains("no default state", rig.Report("a").GetProperty("detail").GetString(), StringComparison.Ordinal);

        doll.Refuse = null; // a refusal draws nothing, so it does not count against the rate
        rig.Drop("b", "doll_render", sequence: 2);
        rig.Turn();
        Assert.Equal(("running", "drawing"), rig.Result("b"));
        doll.Last!.MainThreadMilliseconds = 2;
        doll.Last.MarkFailed("the posed figure was not drawn within 30 frames");
        rig.Turn();
        Assert.Equal(("failed", "not-drawn"), rig.Result("b"));
    }

    [Fact]
    public void Doll_renders_are_one_at_a_time_at_most_one_every_10_s_and_a_dry_run_draws_nothing()
    {
        var doll = new FakeDoll();
        var rig = new DeskRig(output, observeOnly: true, doll: doll); // a probe: answered in a watched run
        rig.Drop("dry", "doll_render", extra: "\"dry_run\":true,");
        rig.Turn();
        Assert.Equal(("checked", "dry-run"), rig.Result("dry"));
        Assert.Empty(doll.Asked);

        rig.Drop("a", "doll_render", sequence: 2);
        rig.Turn();
        rig.Drop("b", "doll_render", sequence: 3);
        rig.Turn();
        Assert.Equal(("refused", "busy"), rig.Result("b"));

        doll.Last!.MainThreadMilliseconds = 2;
        doll.Last.MarkSaved();
        rig.Turn();
        rig.Advance(OrderDesk.MinDollSeconds / 2);
        rig.Drop("c", "doll_render", sequence: 4);
        rig.Turn();
        Assert.Equal(("refused", "too-soon"), rig.Result("c"));
        Assert.Single(doll.Asked);

        rig.Advance(OrderDesk.MinDollSeconds);
        rig.Drop("e", "doll_render", sequence: 5);
        rig.Turn();
        Assert.Equal(("running", "drawing"), rig.Result("e"));
    }

    [Fact]
    public void A_doll_render_with_no_args_key_draws_the_combat_stance()
    {
        var doll = new FakeDoll();
        var rig = new DeskRig(output, doll: doll);
        rig.Disk.Drop("1-n.json", $"{{\"v\":1,\"id\":\"n\",\"kind\":\"doll_render\",\"by\":\"drill\",\"issued_utc\":\"{rig.Now}\",\"expires_s\":60,\"guard\":{{\"character_guid\":\"0x50000A12\"}}}}", rig.View.Clock.Time.GetUtcNow());
        rig.Turn();
        Assert.Equal(("running", "drawing"), rig.Result("n"));
        Assert.Equal(["combat shots/doll-combat.png"], doll.Asked);
    }

    [Fact]
    public void A_doll_render_never_saved_fails_by_name_after_its_bound_and_frees_the_slot()
    {
        var doll = new FakeDoll();
        var rig = new DeskRig(output, doll: doll);
        rig.Drop("a", "doll_render");
        rig.Turn();
        doll.Last!.MainThreadMilliseconds = 2; // read back; the spool's thread never saves it

        rig.Advance(OrderDesk.MaxDollSeconds / 2);
        rig.Turn();
        Assert.Equal(("running", "drawing"), rig.Result("a"));

        rig.Advance(OrderDesk.MaxDollSeconds);
        rig.Turn();
        Assert.Equal(("failed", "not-saved"), rig.Result("a"));
        Assert.Contains("not saved", rig.Report("a").GetProperty("detail").GetString(), StringComparison.Ordinal);

        rig.Drop("b", "doll_render", sequence: 2);
        rig.Turn();
        Assert.Equal(("running", "drawing"), rig.Result("b")); // the slot is free: not busy
    }
}
