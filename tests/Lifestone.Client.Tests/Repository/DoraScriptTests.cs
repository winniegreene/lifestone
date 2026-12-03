using System.ComponentModel;
using System.Diagnostics;
using Lifestone.Client.Session.Grounds;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/dora.ps1, Dora's launcher, and its pure parts in tools/lib/Dora.psm1 (docs/session.md section 219). Tried with -Plan (prints the command lines, starts nothing, reads no backend) and by calling the module on
/// synthetic files written to a temporary folder; no backend, no game, no login.
/// </summary>
public sealed class DoraScriptTests : IDisposable
{
    private static readonly string Script = RepositoryFiles.PathOf("tools", "dora.ps1");
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "Dora.psm1");
    private readonly string _folder = Directory.CreateTempSubdirectory("lifestone-dora-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Plan_prints_the_build_the_game_in_Qwinnies_window_and_the_hunt_order_and_starts_nothing()
    {
        var plan = Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "tusker-barracks", "-Hop", "-Fresh", "-Tag", "t1");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("--scenario=dora-build --account=dora --dora-level=40 --record-session=cache/dora/t1/sessions --fresh-character --dora-hop=tusker-barracks", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-Account dora -Character Dora -Offscreen -OnScreen -IsolateUserData -UserDataSlot dora -KeepServer -NoBuild -TimeoutSeconds 9000 -Resolution 1920x1080", plan.Output, StringComparison.Ordinal);
        // The view and HUD arguments of Qwinnie's watched run (Get-ClimbCommands with -SteerRun), on her own desk; no buff bot.
        Assert.Contains("\"-GameArgs:--autopilot-job=level-up --autopilot-start --max-fps=60 --mute --fight-loot=on --autopilot-climber=Dora --autopilot-steer-dir=cache/avatar/dora --autopilot-steer-observe --autopilot-stop-file=cache/avatar/dora/stop --autopilot-steer-orders --autopilot-buff-bot=off", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--autopilot-rung-holds", plan.Output, StringComparison.Ordinal); // removed: her settings file's gates decide (M6 D148)
        Assert.DoesNotContain("--rating-pick-never", plan.Output, StringComparison.Ordinal); // she may share Qwinnie's ground (the owner, 2026-12-02): no ground of hers is held
        Assert.DoesNotContain("--autopilot-hold-grounds", plan.Output, StringComparison.Ordinal);
        Assert.Contains("order: tools\\order.ps1 -Run dora hunt tusker-barracks minutes 30", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-Plan: nothing was started", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("REFUSED", plan.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(RepositoryFiles.PathOf("cache", "dora", "t1")));

        var quest = Pwsh("-File", Script, "-Plan", "-SkipBuild", "-QuestWalk", "minor-smoldering-stone");
        Assert.Equal(0, quest.ExitCode);
        Assert.Contains("--autopilot-ladder-quests=minor-smoldering-stone", quest.Output, StringComparison.Ordinal);
        Assert.Contains("order: tools\\order.ps1 -Run dora quest minor-smoldering-stone", quest.Output, StringComparison.Ordinal);
        Assert.Contains("(skipped)", quest.Output, StringComparison.Ordinal);

        // -FullScreen: the whole screen at its own resolution in place of 1920x1080.
        var full = Pwsh("-File", Script, "-Plan", "-SkipBuild", "-Hunt", "tusker-barracks", "-FullScreen");
        Assert.Equal(0, full.ExitCode);
        Assert.Contains("-TimeoutSeconds 9000 -FullScreen \"-GameArgs:", full.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("-Resolution", full.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Her settings file decides her loot, her pick, her window and her UI scale by the system given; -Rating and the window switches win, noted; the buff bot stays off by her build's rule, noted when the file
    /// says on (docs/session.md section 219).
    /// </summary>
    [Fact]
    public void Her_settings_file_decides_loot_pick_and_display_and_her_switches_win()
    {
        var file = Path.Combine(_folder, "Autopilot-Dora.ini");
        File.WriteAllText(file, "[Settings]\nloot = off\nbuff_bot = on\npick = report\n[Display]\npc_window = 1920x1080\nmac_window = fullscreen\npc_ui_scale = 1\nmac_ui_scale = 2\n");
        var settings = RepositoryFiles.PathOf("tools", "lib", "AutopilotSettings.psm1");
        string Game(string extra) => Pwsh("-Command",
            $"Import-Module '{Module}' -Force -DisableNameChecking; Import-Module '{settings}' -Force -DisableNameChecking; $c = Get-DoraCommands -Level 40 -Hunt tusker-barracks -File (Read-AutopilotSettingsFile -Path '{file}') {extra}; " +
            "($c.Game -join ' '); $c.Notes | ForEach-Object { 'NOTE ' + $_ }").Output;

        var mac = Game("-System mac");
        Assert.Contains("-TimeoutSeconds 3600 -FullScreen -GameArgs:--autopilot-job=level-up --autopilot-start --max-fps=60 --mute --autopilot-climber=Dora ", mac, StringComparison.Ordinal);
        Assert.DoesNotContain("--fight-loot", mac, StringComparison.Ordinal);
        Assert.DoesNotContain("--rating-in-play", mac, StringComparison.Ordinal);
        Assert.Contains("--autopilot-buff-bot=off", mac, StringComparison.Ordinal);
        Assert.Contains("--ui-scale=2", mac, StringComparison.Ordinal);
        Assert.Contains("NOTE the buff bot: her build's rule (no buff bot) overrides Autopilot-Dora.ini's buff_bot = on", mac, StringComparison.Ordinal);

        var pc = Game("-System pc -Rating on -FullScreen -UiScale 2");
        Assert.Contains("-FullScreen -GameArgs:", pc, StringComparison.Ordinal);
        Assert.Contains("--rating-in-play=on", pc, StringComparison.Ordinal);
        Assert.Contains("--ui-scale=2", pc, StringComparison.Ordinal);
        Assert.Contains("NOTE -Rating on overrides Autopilot-Dora.ini's pick = report", pc, StringComparison.Ordinal);
        Assert.Contains("NOTE the window: -FullScreen overrides Autopilot-Dora.ini's pc_window = 1920x1080", pc, StringComparison.Ordinal);
    }

    /// <summary>
    /// -Graphics high sets the [Render] keys of her UserPreferences.ini and keeps every other line: a key there is replaced, a missing one added, a missing section added. Her file is under her slot's user data,
    /// by the system's own place for it.
    /// </summary>
    [Fact]
    public void Graphics_high_sets_her_render_preferences_and_keeps_the_rest()
    {
        var file = Path.Combine(_folder, "UserPreferences.ini");
        File.WriteAllText(file, "[Sound]\nSoundVolume=1.00\n\n[Render]\nFieldOfView=90.00\nLandscapeTextureDetail=Medium\nTextureFiltering=Trilinear\n\n[Display]\nFullScreen=False\n");
        string Set(string text) => Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Set-DoraPreferences -Text {text} -Section Render -Values (Get-DoraGraphics -Level high)").Output.ReplaceLineEndings("\n");

        Assert.Contains(
            "[Sound]\nSoundVolume=1.00\n\n[Render]\nFieldOfView=90.00\nLandscapeTextureDetail=VeryHigh\nTextureFiltering=Anisotropic\nEnvironmentTextureDetail=VeryHigh\nLandscapeDrawDistance=VeryHigh\n\n[Display]\nFullScreen=False\n",
            Set($"(Get-Content -LiteralPath '{file}' -Raw)"),
            StringComparison.Ordinal);
        Assert.StartsWith("[Render]\nLandscapeTextureDetail=VeryHigh\n", Set("''").TrimStart(), StringComparison.Ordinal);

        var mac = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-DoraPreferencesPath -RepoRoot 'r' -Platform macos");
        Assert.Contains(Path.Combine("slot-dora", "home", "Library", "Application Support", "Godot", "app_userdata", "Lifestone", "UserPreferences.ini"), mac.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The build's check of her bind as saved (<c>Get-DoraBindVerdict</c>): the rows are her lifestone rows as the launcher's SELECT prints them, position type then cell. The first row is the live shard's after
    /// foundry-89-b (2026-12-01): a Sanctuary at Holtburg's lifestone and no LinkedLifestone, the bind that left Lifestone Recall refused.
    /// </summary>
    [Theory]
    [InlineData("bound=yes bound_at=0xA9B4 tied=no hop=x", "4 A9B40019", true, "bind: the build hopped her on tied='no'")]
    [InlineData("bound=yes bound_at=0xA9B4 tied=no hop=none", "4 A9B40019", false, "")] // at home the autopilot's own bind ties her
    [InlineData("bound=yes bound_at=0xA9B4 tied=yes hop=x", "4 A9B40019;15 A9B40019", true, "")]
    [InlineData("bound=yes bound_at=0xA9B4 tied=yes hop=x", "4 A9B40019", true, "bind: the shard holds no LinkedLifestone (position type 15)")] // the tie was said and not saved
    [InlineData("bound=yes bound_at=0xA9B4 tied=yes hop=x", "15 A9B40019", true, "bind: the shard holds no Sanctuary (position type 4)")]
    [InlineData("bound=yes bound_at=0xA9B4 tied=yes hop=x", "4 A9B40019;15 7D640013", true, "bind: her saved LinkedLifestone (position type 15) is in landblock 0x7D64, not 0xA9B4")] // an older tie elsewhere
    [InlineData("bound=no bound_at=0x0000 tied=no hop=none", "4 A9B40019", false, "bind: the build's verdict does not say bound=yes")]
    [InlineData("", "", false, "bind: the build's verdict does not say bound=yes")] // no verdict line was read
    public void The_builds_bind_is_checked_against_her_saved_lifestone_rows(string verdict, string rows, bool hop, string why)
    {
        var list = string.Join(",", rows.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(r => "'" + r + "'"));
        var run = Pwsh("-Command", $"Import-Module '{Module}' -Force; $v = Get-DoraBindVerdict -Verdict '13:12:55.790 INFO  dora: verdict how=recreated {verdict}' -Rows @({list}){(hop ? " -Hop" : string.Empty)}; \"verdict=[$v]\"");

        Assert.Equal(0, run.ExitCode);
        Assert.Contains(why.Length == 0 ? "verdict=[]" : "verdict=[" + why, run.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Bad_arguments_and_an_unknown_ground_are_refused_by_name()
    {
        Assert.Contains("one test a run", Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "tusker-barracks", "-QuestWalk", "tusks").Output, StringComparison.Ordinal);
        Assert.Contains("the build needs -Level", Pwsh("-File", Script, "-Plan", "-Hunt", "tusker-barracks").Output, StringComparison.Ordinal);
        Assert.Contains("'no-such-ground' is not a hunting ground's key", Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "no-such-ground").Output, StringComparison.Ordinal);
        Assert.Contains("it needs -Hunt or -Walk", Pwsh("-File", Script, "-Plan", "-Level", "40", "-QuestWalk", "tusks", "-Hop").Output, StringComparison.Ordinal);
    }

    /// <summary>A generated ground's folder under a grounds folder, as <c>--autopilot-grounds-dir</c> reads it: the profile and, unless <paramref name="refusal"/> is null, its proof.</summary>
    private string GeneratedGround(string key, string landblock, string? refusal = "", bool proofForThisText = true)
    {
        var grounds = Path.Combine(_folder, "grounds");
        var folder = Directory.CreateDirectory(Path.Combine(grounds, key)).FullName;
        var profile = "{\n  \"key\": \"" + key + "\",\n  \"landblocks\": [\n    \"" + landblock + "\"\n  ]\n}\n";
        File.WriteAllText(Path.Combine(folder, key + ".json"), profile);
        if (refusal is not null)
        {
            var refusals = refusal.Length == 0 ? "[]" : "[\"" + refusal + "\"]";
            var proof = "{\"key\":\"" + key + "\",\"profile_sha256\":\"" + GeneratedGrounds.Sha256(proofForThisText ? profile : profile + " ") + "\",\"refusals\":" + refusals + "}";
            File.WriteAllText(Path.Combine(folder, key + ".proof.json"), proof);
        }

        return grounds;
    }

    [Fact]
    public void A_generated_ground_of_the_grounds_folder_is_hunted_and_the_game_is_given_the_folder()
    {
        var grounds = GeneratedGround("auto-test-dungeon-0abc", "0x0ABC");

        var plan = Pwsh("-File", Script, "-Plan", "-Level", "89", "-Hunt", "auto-test-dungeon-0abc", "-GroundsDir", grounds, "-Tag", "t2");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("ground: auto-test-dungeon-0abc (generated, from " + grounds + "), landblocks 0x0ABC", plan.Output, StringComparison.Ordinal);
        Assert.Contains(" --autopilot-grounds-dir=" + grounds, plan.Output, StringComparison.Ordinal);
        Assert.Contains("order: tools\\order.ps1 -Run dora hunt auto-test-dungeon-0abc minutes 30", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("REFUSED", plan.Output, StringComparison.Ordinal);

        // A hand profile is still found with the folder given, and the folder still goes to the game.
        var hand = Pwsh("-File", Script, "-Plan", "-Level", "89", "-Hunt", "tusker-barracks", "-GroundsDir", grounds);
        Assert.Contains("ground: tusker-barracks (a hand profile)", hand.Output, StringComparison.Ordinal);
        Assert.Contains(" --autopilot-grounds-dir=" + grounds, hand.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--autopilot-land-graph", plan.Output, StringComparison.Ordinal);

        // Grounds proved on the land graph are refused by a game without it (GeneratedGrounds.LandGraphRefusal): -LandGraph hands the game its full path.
        var graph = Path.Combine(_folder, "world-routes.bin");
        File.WriteAllBytes(graph, [0]);
        var withGraph = Pwsh("-File", Script, "-Plan", "-Level", "89", "-Hunt", "auto-test-dungeon-0abc", "-GroundsDir", grounds, "-LandGraph", graph, "-Tag", "t3");
        Assert.Equal(0, withGraph.ExitCode);
        Assert.Contains(" --autopilot-land-graph=" + graph, withGraph.Output, StringComparison.Ordinal);
        Assert.Contains("-LandGraph: no file", Pwsh("-File", Script, "-Plan", "-Level", "89", "-Hunt", "tusker-barracks", "-LandGraph", Path.Combine(_folder, "absent.bin")).Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hop_to_a_generated_ground_gives_the_build_the_grounds_folder()
    {
        var grounds = GeneratedGround("auto-test-dungeon-0abc", "0x0ABC");

        var hop = Pwsh("-File", Script, "-Plan", "-Level", "89", "-Hunt", "auto-test-dungeon-0abc", "-GroundsDir", grounds, "-Hop", "-Tag", "t4");
        var walked = Pwsh("-File", Script, "-Plan", "-Level", "89", "-Hunt", "auto-test-dungeon-0abc", "-GroundsDir", grounds, "-Tag", "t5");
        var hand = Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "tusker-barracks", "-Hop", "-Tag", "t6");

        Assert.Equal(0, hop.ExitCode);
        Assert.Contains("--dora-level=89 --record-session=cache/dora/t4/sessions --dora-hop=auto-test-dungeon-0abc --dora-grounds-dir=" + grounds, hop.Output, StringComparison.Ordinal);
        Assert.Contains(" --autopilot-grounds-dir=" + grounds, hop.Output, StringComparison.Ordinal); // the game still reads the folder for the hunt
        Assert.Contains("step 2 order: tools\\order.ps1 -Run dora hunt auto-test-dungeon-0abc minutes 30", hop.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("REFUSED", hop.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--dora-grounds-dir", walked.Output, StringComparison.Ordinal); // no hop: the build reads no ground
        Assert.DoesNotContain("--dora-grounds-dir", hand.Output, StringComparison.Ordinal); // no folder given
    }

    [Fact]
    public void A_generated_ground_is_refused_by_name_without_its_folder_its_proof_or_with_a_refusal_standing()
    {
        var grounds = GeneratedGround("auto-test-dungeon-0abc", "0x0ABC");
        GeneratedGround("auto-no-proof-0abd", "0x0ABD", refusal: null);
        GeneratedGround("auto-refused-0abe", "0x0ABE", refusal: "TODO(auto-ground-body-run): the dungeon's walk proof did not arrive on every leg");
        GeneratedGround("auto-edited-0abf", "0x0ABF", proofForThisText: false);
        string Refusal(params string[] more) => Pwsh(["-File", Script, "-Plan", "-Level", "89", .. more]).Output;

        Assert.Contains("a generated ground needs -GroundsDir", Refusal("-Hunt", "auto-test-dungeon-0abc"), StringComparison.Ordinal);
        Assert.Contains("-GroundsDir: no folder", Refusal("-Hunt", "auto-test-dungeon-0abc", "-GroundsDir", Path.Combine(_folder, "absent")), StringComparison.Ordinal);
        Assert.Contains("and no generated ground auto-other-0001\\auto-other-0001.json in " + grounds, Refusal("-Hunt", "auto-other-0001", "-GroundsDir", grounds), StringComparison.Ordinal);
        Assert.Contains("'auto-no-proof-0abd' is a generated ground that may not be hunted yet: no proof stands beside the profile", Refusal("-Hunt", "auto-no-proof-0abd", "-GroundsDir", grounds), StringComparison.Ordinal);
        Assert.Contains("'auto-refused-0abe' is a generated ground that may not be hunted yet: TODO(auto-ground-body-run)", Refusal("-Hunt", "auto-refused-0abe", "-GroundsDir", grounds), StringComparison.Ordinal);
        Assert.Contains("the profile's text is not the one its proof was made for", Refusal("-Walk", "auto-edited-0abf", "-GroundsDir", grounds), StringComparison.Ordinal);
        Assert.Contains("'auto-refused-0abe' is a generated ground that may not be hunted yet", Refusal("-Hunt", "auto-refused-0abe", "-GroundsDir", grounds, "-Hop"), StringComparison.Ordinal); // a hop does not pass a refused ground
    }

    private static (int ExitCode, string Output) Pwsh(params string[] arguments)
    {
        foreach (var shell in new[] { "pwsh", "powershell" })
        {
            var info = new ProcessStartInfo(shell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("-NoProfile");
            info.ArgumentList.Add("-NonInteractive");
            foreach (var argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }

            try
            {
                using var process = Process.Start(info)!;
                var errorTask = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(120_000), "PowerShell did not finish");
                return (process.ExitCode, output + errorTask.Result);
            }
            catch (Win32Exception)
            {
                // that shell is not installed: try the next
            }
        }

        throw new InvalidOperationException("neither pwsh nor powershell is installed");
    }
}
