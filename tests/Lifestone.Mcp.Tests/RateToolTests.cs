using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Creatures;
using Lifestone.Client.Session.Fighter;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Vitals;
using Lifestone.Data.Dat;
using Lifestone.Data.Tests;
using Lifestone.Mcp.Run;
using Lifestone.Mcp.Tools;

namespace Lifestone.Mcp.Tests;

/// <summary>
/// The planning tools: <c>rate</c> answers with the game's rating on the sheet the game wrote to the run folder, and <c>simulate</c> runs one bounded background job. The sheet is synthetic (no number of it is a
/// game fact), and the simulator is a stand-in script that prints its arguments: the tests prove the calls, not a fight.
/// </summary>
public sealed class RateToolTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "lifestone-mcp-rate-" + Guid.NewGuid().ToString("N"));

    public RateToolTests()
    {
        Directory.CreateDirectory(RunDir);
        File.WriteAllText(Path.Combine(RunDir, "status.json"), """{"v":1,"at_utc":"2020-01-01T00:00:00Z","character":{"name":"Test Mage","guid":"0x50000A12"}}""");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string RunDir => Path.Combine(_dir, "run");

    private static HerSheet Synthetic() => new()
    {
        Name = "synthetic",
        Level = 50,
        WarMagic = 300,
        LifeMagic = 300,
        ManaConversion = 200,
        Defence = new DefenceRead(200, 150, 220),
        HealthMax = 200,
        StaminaMax = 300,
        ManaMax = 400,
        HealthRegen = 0.1,
        ManaRegen = 0.4,
        Bolts = [new BoltLine(RatingElements.IndexOf("fire"), 5, 84, "synthetic fire bolt", 60, 120, 200, 1.0, 20, 3.0)],
        Heal = new HealLine("synthetic heal", 5, 60, 1.0, 30, 3.0),
        Armour = [.. Enumerable.Repeat(0.25, RatingElements.Count * ArmorReport.HitShares.Count)],
        Resistance = [.. Enumerable.Repeat(0.5, RatingElements.Count)],
        RunSpeed = 8,
    };

    private ToolSpec Tool(RunFolder run, string name, McpRole role = McpRole.Observer, string? script = null) =>
        new McpTools(run, null, new Redactor(), role) { SimulateCommand = ("pwsh", script) }.All.Single(t => t.Name == name);

    [Theory]
    [InlineData(McpRole.Observer)]
    [InlineData(McpRole.Director)]
    [InlineData(McpRole.Owner)]
    public void Every_role_lists_rate_and_simulate_as_reads(McpRole role)
    {
        using var run = new RunFolder(RunDir);
        Assert.True(Tool(run, "rate", role).ReadOnly);
        Assert.True(Tool(run, "simulate", role).ReadOnly);
    }

    [Fact]
    public async Task Rate_refuses_by_name_what_it_cannot_answer()
    {
        using var run = new RunFolder(RunDir);
        var rate = Tool(run, "rate");
        Assert.StartsWith("bad-args:", (await rate.Run([], CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await rate.Run(new JsonObject { ["kind"] = "Drudge Skulker", ["ground"] = "tusker-burrow" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("no-ground-rating:", (await rate.Run(new JsonObject { ["ground"] = "tusker-burrow" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_ground_is_answered_from_the_game_s_own_last_rating()
    {
        File.WriteAllText(Path.Combine(RunDir, RatingPlay.PickFileName), """
            {"character":"Test Mage","level":50,"utc":"2026-11-30T12:00:00.0000000+00:00","buff_cycle":2,"source":"the rating","pick":{"mode":"report","today":"tusker-burrow","rated":"tusker-burrow","would":"stay","acts":"no"},
             "grounds":[{"key":"tusker-burrow","name":"Tusker Burrow","xp_per_hour":123456,"open":true,"generated":false,"why":"its round"}],"todos":[]}
            """);
        using var run = new RunFolder(RunDir);
        var rate = Tool(run, "rate");
        var answer = await rate.Run(new JsonObject { ["ground"] = "Tusker-Burrow" }, CancellationToken.None);
        Assert.Null(answer.Refusal);
        Assert.Equal(123456, answer.Body!["ground"]!["xp_per_hour"]!.GetValue<double>());
        Assert.Equal("stay", answer.Body["pick"]!["would"]!.GetValue<string>());
        Assert.Equal(2, answer.Body["buff_cycle"]!.GetValue<int>());
        Assert.StartsWith("unknown-ground:", (await rate.Run(new JsonObject { ["ground"] = "nowhere" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
    }

    [RequiresDatsFact]
    public async Task A_kind_and_a_group_are_rated_on_the_sheet_the_game_wrote()
    {
        using var run = new RunFolder(RunDir);
        var rate = Tool(run, "rate");
        Assert.StartsWith("no-live-sheet:", (await rate.Run(new JsonObject { ["kind"] = "Drudge Skulker" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(RunDir, RatingPlay.SheetFileName), HerSheetJson.Write(Synthetic()));
        var kind = await rate.Run(new JsonObject { ["kind"] = "Drudge Skulker" }, CancellationToken.None);
        Assert.Null(kind.Refusal);
        var row = Assert.Single(kind.Body!["kinds"]!.AsArray())!;
        Assert.Equal("Drudge Skulker", row["name"]!.GetValue<string>());
        Assert.Equal("synthetic fire bolt", row["her_bolt"]!["spell"]!.GetValue<string>());
        Assert.True(row["her_bolt"]!["seconds_per_kill"]!.GetValue<double>() > 0);
        Assert.Contains("GroupMember.Of", row["her_bolt"]!["source"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Incoming.Of", row["on_her"]!["source"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("rating-sheet.json", kind.Body["sheet"]!["source"]!.GetValue<string>(), StringComparison.Ordinal);
        var one = kind.Body["fight"]!["seconds"]!.GetValue<double>();

        var group = await rate.Run(new JsonObject { ["group"] = "3 Drudge Skulker" }, CancellationToken.None);
        Assert.Null(group.Refusal);
        Assert.Equal("3 Drudge Skulker", group.Body!["fight"]!["against"]!.GetValue<string>());
        Assert.True(group.Body["fight"]!["seconds"]!.GetValue<double>() > one); // three take longer than one
        Assert.Contains(group.Body["fight"]!["verdict"]!.GetValue<string>(), Enum.GetNames<FightVerdict>());

        // a kind is rated as the game rates it: with what it casts on itself (GroupMember.Of), which KindRating.Of alone leaves out
        using var dats = DatSet.Open();
        var (times, paces) = (CreatureAttackTimes.For(dats), CreaturePaces.For(dats));
        var caster = Bestiary.All.OrderBy(k => k.Wcid).First(k => GroupMember.Of(Synthetic(), k, times, paces) is { Rating.Rated: true } m && m.Rating.Best.SecondsPerKill != KindRating.Of(Synthetic(), k).Best.SecondsPerKill);
        var member = GroupMember.Of(Synthetic(), caster, times, paces);
        var cast = Assert.Single((await rate.Run(new JsonObject { ["kind"] = caster.Wcid.ToString(CultureInfo.InvariantCulture) }, CancellationToken.None)).Body!["kinds"]!.AsArray())!;
        Assert.Equal(Math.Round(member.Rating.Best.SecondsPerKill, 2), cast["her_bolt"]!["seconds_per_kill"]!.GetValue<double>());
        Assert.NotEqual(Math.Round(KindRating.Of(Synthetic(), caster).Best.SecondsPerKill, 2), cast["her_bolt"]!["seconds_per_kill"]!.GetValue<double>());
        Assert.Equal(Math.Round(member.Magic.HealPerSecond, 2), cast["its_own_magic"]!["heal_per_second"]!.GetValue<double>());

        Assert.StartsWith("unknown-kind:", (await rate.Run(new JsonObject { ["kind"] = "No Such Creature" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await rate.Run(new JsonObject { ["group"] = "900 Drudge Skulker" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await rate.Run(new JsonObject { ["kind"] = "Drudge Skulker", ["sheet_file"] = "notes.txt" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
    }

    /// <summary>One who swings is rated by the swing his fight would send, with the stamina it takes; the row names no bolt.</summary>
    [RequiresDatsFact]
    public async Task One_who_swings_is_rated_by_his_swing()
    {
        using var run = new RunFolder(RunDir);
        var sword = new SwingSheet(new SwingWeapon("synthetic sword", 0x3, 0x6, 40, 0.5), CombatStances.SwordShieldCombat, Attack: 264, AttributeFactor: 2, AnimationSpeed: 1.3, Burden: 740, StaminaShare: 1);
        File.WriteAllText(Path.Combine(RunDir, RatingPlay.SheetFileName), HerSheetJson.Write(Synthetic() with { Bolts = [], Swing = new SheetSwing(sword) }));

        var body = (await Tool(run, "rate").Run(new JsonObject { ["group"] = "3 Drudge Skulker" }, CancellationToken.None)).Body!;

        Assert.Equal(("synthetic sword", 264u, 300u), (body["sheet"]!["weapon"]!.GetValue<string>(), body["sheet"]!["attack_skill"]!.GetValue<uint>(), body["sheet"]!["stamina"]!.GetValue<uint>()));
        var row = Assert.Single(body["kinds"]!.AsArray())!;
        Assert.Null(row["her_bolt"]);
        Assert.InRange(row["his_swing"]!["land_chance"]!.GetValue<double>(), 0.9, 1);
        Assert.InRange(row["his_swing"]!["stamina_per_kill"]!.GetValue<double>(), 1, 10);
        Assert.InRange(row["his_swing"]!["seconds_per_kill"]!.GetValue<double>(), 1, 10);
        var fight = body["fight"]!.AsObject();
        Assert.InRange(fight["stamina_left"]!.GetValue<double>(), 1, 299);
        Assert.False(fight.ContainsKey("mana_for_kills") || fight.ContainsKey("mana_left"));

        const string Bandit = "11499"; // it may hold armour or a shield
        var lost = (await Tool(run, "rate").Run(new JsonObject { ["kind"] = Bandit }, CancellationToken.None)).Body!["fight"]!;
        Assert.StartsWith("lost: one of them he cannot kill (his weapon ", lost["reason"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Simulate_checks_its_arguments_before_it_starts_anything()
    {
        using var run = new RunFolder(RunDir);
        var simulate = Tool(run, "simulate", script: Path.Combine(_dir, "tools", "missing.ps1"));
        Assert.StartsWith("bad-args:", (await simulate.Run([], CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await simulate.Run(new JsonObject { ["creature"] = "11; Remove-Item x" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await simulate.Run(new JsonObject { ["creature"] = "11", ["set"] = "--trace" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("bad-args:", (await simulate.Run(new JsonObject { ["pack"] = "11x3 --seed 1" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("no-simulator:", (await simulate.Run(new JsonObject { ["creature"] = "11" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
        Assert.StartsWith("unknown-job:", (await simulate.Run(new JsonObject { ["job"] = "abc" }, CancellationToken.None)).Refusal, StringComparison.Ordinal);
    }

    /// <summary>The job's life with a stand-in script: started, read with a bounded wait, and its output returned. The wait is the tool's own (<c>wait_s</c>, at most <see cref="McpTools.SimulateMaxWaitSeconds"/>).</summary>
    [Fact]
    public async Task Simulate_runs_one_background_job_and_a_later_call_reads_its_output()
    {
        var script = Path.Combine(_dir, "tools", "stand-in.ps1");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        File.WriteAllText(script, "Write-Output ('ran: ' + ($args -join '|'))\n");
        using var run = new RunFolder(RunDir);
        var simulate = Tool(run, "simulate", script: script);
        var started = await simulate.Run(new JsonObject { ["creature"] = "Drudge Skulker", ["set"] = "War Magic=420,level=80" }, CancellationToken.None);
        Assert.Null(started.Refusal);
        var id = started.Body!["job"]!.GetValue<string>();
        Assert.Equal("fight-sim matchup \"Drudge Skulker\" --her \"Test Mage\" --set \"War Magic=420,level=80\"", started.Body["ran"]!.GetValue<string>());

        var read = await simulate.Run(new JsonObject { ["job"] = id, ["wait_s"] = McpTools.SimulateMaxWaitSeconds }, CancellationToken.None);
        Assert.Equal("done", read.Body!["state"]!.GetValue<string>());
        Assert.Equal(0, read.Body["exit_code"]!.GetValue<int>());
        Assert.Contains("ran: matchup|Drudge Skulker|--her|Test Mage|--set|War Magic=420,level=80", read.Body["output"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("planning only", read.Body["note"]!.GetValue<string>(), StringComparison.Ordinal);
    }
}
