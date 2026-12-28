using System.ComponentModel;
using System.Diagnostics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Scenarios;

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
    /// Her settings file decides her pick, her window and her UI scale by the system given; -Rating and the window switches win, noted. Her loot stays on and the buff bot off by her build's rule, each noted when
    /// the file says otherwise: the game writes her first file with loot = off, so a file that decided her loot left her second run in a slot looting nothing (docs/session.md section 219).
    /// </summary>
    [Fact]
    public void Her_settings_file_decides_pick_and_display_her_build_keeps_loot_on_and_the_buff_bot_off_and_her_switches_win()
    {
        var file = Path.Combine(_folder, "Autopilot-Dora.ini");
        File.WriteAllText(file, "[Settings]\nloot = off\nbuff_bot = on\npick = report\n[Display]\npc_window = 1920x1080\nmac_window = fullscreen\npc_ui_scale = 1\nmac_ui_scale = 2\n");
        var lootOn = Path.Combine(_folder, "Autopilot-Dora-loot-on.ini");
        File.WriteAllText(lootOn, "[Settings]\nloot = on\n");
        var settings = RepositoryFiles.PathOf("tools", "lib", "AutopilotSettings.psm1");
        string Game(string extra, string? path = null) => Pwsh("-Command",
            $"Import-Module '{Module}' -Force -DisableNameChecking; Import-Module '{settings}' -Force -DisableNameChecking; $c = Get-DoraCommands -Level 40 -Hunt tusker-barracks -File (Read-AutopilotSettingsFile -Path '{path ?? file}') {extra}; " +
            "($c.Game -join ' '); $c.Notes | ForEach-Object { 'NOTE ' + $_ }").Output;

        var mac = Game("-System mac");
        Assert.Contains("-TimeoutSeconds 3600 -FullScreen -GameArgs:--autopilot-job=level-up --autopilot-start --max-fps=60 --mute --fight-loot=on --autopilot-climber=Dora ", mac, StringComparison.Ordinal);
        Assert.Contains("NOTE the loot: her build's rule (she loots as a player) overrides Autopilot-Dora.ini's loot = off (--fight-loot=on is passed)", mac, StringComparison.Ordinal);
        Assert.DoesNotContain("--rating-in-play", mac, StringComparison.Ordinal);
        Assert.Contains("--autopilot-buff-bot=off", mac, StringComparison.Ordinal);
        Assert.Contains("--ui-scale=2", mac, StringComparison.Ordinal);
        Assert.Contains("NOTE the buff bot: her build's rule (no buff bot) overrides Autopilot-Dora.ini's buff_bot = on", mac, StringComparison.Ordinal);

        var on = Game("-System pc", lootOn);
        Assert.Contains("--mute --fight-loot=on --autopilot-climber=Dora ", on, StringComparison.Ordinal);
        Assert.DoesNotContain("NOTE the loot", on, StringComparison.Ordinal);

        var pc = Game("-System pc -Rating on -FullScreen -UiScale 2");
        Assert.Contains("-FullScreen -GameArgs:", pc, StringComparison.Ordinal);
        Assert.Contains("--rating-in-play=on", pc, StringComparison.Ordinal);
        Assert.Contains("--ui-scale=2", pc, StringComparison.Ordinal);
        Assert.Contains("NOTE -Rating on overrides Autopilot-Dora.ini's pick = report", pc, StringComparison.Ordinal);
        Assert.Contains("NOTE the window: -FullScreen overrides Autopilot-Dora.ini's pc_window = 1920x1080", pc, StringComparison.Ordinal);
        Assert.DoesNotContain("--leave-by-recall", pc, StringComparison.Ordinal);
        Assert.Contains("--leave-by-recall=on", Game("-System pc -LeaveByRecall"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Her settings file carries who she is (plays_as, cheat_free, banks_with_buff_bot, endurance_for_coordination, look: her template tools/templates/Autopilot-Dora.ini): with no file her template is copied, a file she has is kept but for those keys,
    /// which are set where they differ and added where they are missing, and -PlanOnly writes nothing. The game plays her by it and its level up job stops by name without plays_as = climber.
    /// </summary>
    [Fact]
    public void Her_play_keys_are_put_in_her_file_from_her_template_and_the_rest_of_a_file_she_has_is_kept()
    {
        var template = RepositoryFiles.PathOf("tools", "templates", "Autopilot-Dora.ini");
        var path = Path.Combine(_folder, "slot", "Autopilot-Dora.ini");
        string Run(string body) => Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; {body}").Output;

        var keys = Run($"(Get-DoraPlayKeys -Template '{template}').GetEnumerator() | ForEach-Object {{ $_.Key + '=' + $_.Value }}");
        Assert.Equal("plays_as=climber|cheat_free=off|banks_with_buff_bot=off|endurance_for_coordination=on|look=none", string.Join('|', keys.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));

        // No file: planned, then written from the template.
        Assert.Contains("play keys: would write", Run($"(Set-DoraPlayKeys -Path '{path}' -Template '{template}' -PlanOnly).Lines"), StringComparison.Ordinal);
        Assert.False(File.Exists(path));
        Assert.Contains("play keys: written", Run($"(Set-DoraPlayKeys -Path '{path}' -Template '{template}').Lines"), StringComparison.Ordinal);
        Assert.Equal(File.ReadAllText(template), File.ReadAllText(path));

        // A file written before the keys, or from a climber's: her other lines stay, the keys are hers.
        File.WriteAllText(path, "[Settings]\nloot = on\ncheat_free = on ; the climbers' word\nplays_as = other\n[Grounds]\ntusker-armory = 50-126\n");
        var plan = Run($"(Set-DoraPlayKeys -Path '{path}' -Template '{template}' -PlanOnly).Lines");
        Assert.Contains("play keys: cheat_free = on -> off (would be set)", plan, StringComparison.Ordinal);
        Assert.Contains("play keys: plays_as = other -> climber (would be set)", plan, StringComparison.Ordinal);
        Assert.Contains("play keys: banks_with_buff_bot = none -> off (would be set)", plan, StringComparison.Ordinal); // a key the file lacks is added
        Assert.Contains("cheat_free = on ; the climbers' word", File.ReadAllText(path)); // -PlanOnly changed nothing
        Run($"Set-DoraPlayKeys -Path '{path}' -Template '{template}' | Out-Null");
        var read = Lifestone.Client.Session.Autopilot.AutopilotSettingsFile.Parse(File.ReadAllText(path));
        Assert.Empty(read.Problems);
        Assert.Equal((Lifestone.Client.Session.Autopilot.AutopilotPlaysAs.Climber, false, false, true), (read.Settings.PlaysAs, read.Settings.CheatFree, read.Settings.BanksWithBuffBot, read.Settings.EnduranceForCoordination));
        Assert.True(read.Settings.Loot); // her other lines stand
        Assert.Equal(new Lifestone.Client.Session.Autopilot.AutopilotLevelRange(50, 126), read.Settings.RangeOf("tusker-armory"));
        Assert.Contains("play keys: stand", Run($"(Set-DoraPlayKeys -Path '{path}' -Template '{template}').Lines"), StringComparison.Ordinal);

        // The build reads the file the game plays her by.
        var build = Run("$c = Get-DoraCommands -Level 40 -SettingsFile 'cache/slot/Autopilot-Dora.ini'; ($c.Build -join ' ')");
        Assert.EndsWith("--settings-file=cache/slot/Autopilot-Dora.ini", build.Trim(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A loaded character plays as its source does: plays_as, endurance_for_coordination and look are the source's own, from its settings file, else the kind its character file names, else her template's; and the buff-bot lines, the round's word
    /// among them, stay. cheat_free and banks_with_buff_bot are off whatever the source's file says. A source with no settings file has no buff bot.
    /// </summary>
    [Fact]
    public void A_loaded_characters_settings_have_its_sources_kind_and_round_and_her_two_guards()
    {
        File.WriteAllText(Path.Combine(_folder, "Autopilot-Sword.ini"), "[Settings]\nplays_as = fighter\ncheat_free = on\nbanks_with_buff_bot = on\nendurance_for_coordination = off\nlook = none\nbuff_bot = on\nbuff_bot_word = sword\npick = report\n");
        File.WriteAllText(Path.Combine(_folder, "Autopilot-Mage.ini"), "[Settings]\nplays_as = climber\ncheat_free = on\nbanks_with_buff_bot = on\nendurance_for_coordination = off\nlook = auburn-pigtails\nbuff_bot = on\n");
        File.WriteAllText(Path.Combine(_folder, "Autopilot-Neither.ini"), "[Settings]\nplays_as = other\nbuff_bot = off\n");
        var output = Pwsh("-Command", $$"""
            $ErrorActionPreference = 'Stop'; Set-StrictMode -Version Latest
            foreach ($m in '{{Module}}', '{{RepositoryFiles.PathOf("tools", "lib", "CharacterFile.psm1")}}', '{{RepositoryFiles.PathOf("tools", "lib", "AutopilotSettings.psm1")}}') { Import-Module $m -Force -DisableNameChecking }
            foreach ($file in @{ source = @{ name = 'Sword' } }, @{ source = @{ name = 'Mage' } }, @{ source = @{ name = 'Neither' } }, @{ source = @{ name = 'None'; playsAs = 'fighter' } }, @{ source = @{ name = 'None' } }) {
                $made = New-DoraCopySettings -File $file -Folder '{{_folder}}' -Template '{{RepositoryFiles.PathOf("tools", "templates", "Autopilot-Dora.ini")}}'
                Set-Content -LiteralPath '{{Path.Combine(_folder, "made.ini")}}' -Value $made.Text -NoNewline
                $keys = (Read-AutopilotSettingsFile -Path '{{Path.Combine(_folder, "made.ini")}}').Settings
                $words = foreach ($k in 'plays_as', 'cheat_free', 'banks_with_buff_bot', 'endurance_for_coordination', 'look', 'buff_bot', 'buff_bot_word', 'pick') { if ($keys.ContainsKey($k)) { $keys[$k] } else { '-' } }
                "$($file.source.name): $($words -join ' ') bot=$($made.BuffBot) found=$($made.Found)"
                $made.Changes | ForEach-Object { "  $_" }
            }
            """).Output.ReplaceLineEndings("\n");

        Assert.Contains("Sword: fighter off off off none on sword report bot=True found=True\n", output, StringComparison.Ordinal);
        Assert.Contains("  [Settings] buff_bot_word = sword kept (the source's buff-bot line: she asks the bot as Sword does, never his bank; the owner, 2026-12-10)\n", output, StringComparison.Ordinal);
        Assert.Contains("  [Settings] plays_as = fighter (as Sword's settings file has it)\n", output, StringComparison.Ordinal);
        Assert.Contains("  [Settings] cheat_free = off (hers, not Sword's: the server mod builds no cheat-free character)\n", output, StringComparison.Ordinal);
        Assert.Contains("  [Settings] banks_with_buff_bot = off (hers, not Sword's: a copy never banks with the buff bot)\n", output, StringComparison.Ordinal);
        Assert.Contains("Mage: climber off off off auburn-pigtails on - - bot=True found=True\n", output, StringComparison.Ordinal);
        Assert.Contains("Neither: climber off off on none off - - bot=False found=True\n", output, StringComparison.Ordinal); // other is no ladder's kind: her template's words
        Assert.Contains("None: fighter off off on none off - rating bot=False found=False\n  ", output, StringComparison.Ordinal);
        Assert.Contains("  [Settings] plays_as = fighter (as None's character file has it)\n", output, StringComparison.Ordinal);
        Assert.Contains("None: climber off off on none off - rating bot=False found=False\n", output, StringComparison.Ordinal);
        Assert.Contains("  [Settings] plays_as = climber (her template's: None names none)\n", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A save writes the kind its character's settings file names into the character file (<c>source.playsAs</c>), so a file taken to another place still says it. A character with no settings file, or of no ladder's kind, has none to write.
    /// </summary>
    [Fact]
    public void A_saved_file_names_the_kind_its_characters_settings_file_names()
    {
        File.WriteAllText(Path.Combine(_folder, "Autopilot-Sword.ini"), "[Settings]\nplays_as = Fighter ; the sword\n");
        File.WriteAllText(Path.Combine(_folder, "Autopilot-Mage.ini"), "[Settings]\nplays_as = climber\n");
        File.WriteAllText(Path.Combine(_folder, "Autopilot-Neither.ini"), "[Settings]\nplays_as = other\n");
        var output = Pwsh("-Command", $$"""
            $ErrorActionPreference = 'Stop'; Set-StrictMode -Version Latest
            foreach ($m in '{{Module}}', '{{RepositoryFiles.PathOf("tools", "lib", "CharacterFile.psm1")}}') { Import-Module $m -Force -DisableNameChecking }
            foreach ($name in 'Sword', 'Mage', 'Neither', 'None') {
                $file = New-CharacterFile -Sheet (ConvertFrom-CharacterFileRows -Rows "char`t100`t$name") -Commit 'abc' -PlaysAs (Get-DoraSourceKind -Name $name -Folder '{{_folder}}')
                "$name`: $(($file.source.Keys | ForEach-Object { "$_=$($file.source[$_])" }) -join ' ')"
            }
            """).Output.ReplaceLineEndings("\n");
        Assert.Contains("Sword: name=Sword guid=100 level=0 commit=abc playsAs=fighter\n", output, StringComparison.Ordinal);
        Assert.Contains("Mage: name=Mage guid=100 level=0 commit=abc playsAs=climber\n", output, StringComparison.Ordinal);
        Assert.Contains("Neither: name=Neither guid=100 level=0 commit=abc\n", output, StringComparison.Ordinal);
        Assert.Contains("None: name=None guid=100 level=0 commit=abc\n", output, StringComparison.Ordinal);
        Assert.All(["dora.ps1", "character-file.ps1"], script => Assert.Contains(" -PlaysAs (Get-DoraSourceKind -Name $", File.ReadAllText(RepositoryFiles.PathOf("tools", script)), StringComparison.Ordinal));
    }

    /// <summary>A settings file of hers that names a ladder's kind keeps it, so her build and her play are that kind's (<see cref="DoraOrder"/>); the other play keys are set as ever.</summary>
    [Fact]
    public void A_settings_file_of_hers_that_says_fighter_keeps_its_kind()
    {
        var path = Path.Combine(_folder, "Autopilot-Swordsman.ini");
        File.WriteAllText(path, "[Settings]\nplays_as = fighter\ncheat_free = on\n");
        var lines = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; (Set-DoraPlayKeys -Path '{path}' -Template '{RepositoryFiles.PathOf("tools", "templates", "Autopilot-Dora.ini")}').Lines").Output;
        Assert.DoesNotContain("plays_as", lines, StringComparison.Ordinal);
        Assert.Contains("play keys: cheat_free = on -> off", lines, StringComparison.Ordinal);
        var read = Lifestone.Client.Session.Autopilot.AutopilotSettingsFile.Parse(File.ReadAllText(path));
        Assert.Equal((Lifestone.Client.Session.Autopilot.AutopilotPlaysAs.Fighter, false, false), (read.Settings.PlaysAs, read.Settings.CheatFree, read.Settings.BanksWithBuffBot));
    }

    /// <summary>A generated ground's proof that she leaves only by Lifestone Recall is read for the launcher: its plates, empty for a proof without the field (docs/session.md section 217.4, "Leaving by recall").</summary>
    [Fact]
    public void A_ground_she_leaves_by_recall_names_its_plates()
    {
        const string key = "auto-test-0146";
        var dir = Directory.CreateDirectory(Path.Combine(_folder, "grounds", key)).FullName;
        const string profile = "{\"key\": \"auto-test-0146\", \"landblocks\": [\"0x0146\"]}";
        File.WriteAllText(Path.Combine(dir, key + ".json"), profile);
        string Read(string? recallOnly)
        {
            File.WriteAllText(Path.Combine(dir, key + ".proof.json"), Lifestone.Client.Session.Grounds.GeneratedGrounds.ProofJson(key, profile, [], true, true, new Dictionary<string, string>(), [], null, null, recallOnly is null ? null : [recallOnly]));
            return Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; $g = Get-DoraGround -Key {key} -ProfilesDir '{_folder}' -GroundsDir '{Path.Combine(_folder, "grounds")}'; 'refusal=' + $g.Refusal; 'recall=' + ($g.RecallOnly -join ',')").Output;
        }

        var recall = Read("the plate 0x70146078 in 0x0146028F");
        Assert.Contains("refusal=\n", recall.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("recall=the plate 0x70146078 in 0x0146028F", recall, StringComparison.Ordinal);
        Assert.Contains("recall=\n", Read(null).ReplaceLineEndings("\n") + "\n", StringComparison.Ordinal);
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
    [InlineData("bound=yes bound_at=0xA9B4 tied=on-foot hop=x", "4 A9B40019", true, "")] // a role that casts nothing in the field needs no tie to go home (DoraBuild.TiedOnFoot)
    [InlineData("bound=yes bound_at=0xA9B4 tied=on-foot hop=x", "", true, "bind: the shard holds no Sanctuary (position type 4)")]
    [InlineData("bound=yes bound_at=0xA9B4 tied=skipped hop=x", "4 A9B40019", true, "bind: the build hopped her on tied='skipped'")] // her book held no tie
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

    [Fact]
    public void A_load_is_refused_beside_the_switches_it_sets_and_a_recording_needs_a_test()
    {
        Assert.Contains("-Level, -Build, -SkipBuild and -Settings are refused beside them", Pwsh("-File", Script, "-Plan", "-CopyOf", "Qwinnie", "-Level", "40", "-Hunt", "tusker-armory").Output, StringComparison.Ordinal);
        Assert.Contains("-Level, -Build, -SkipBuild and -Settings are refused beside them", Pwsh("-File", Script, "-Plan", "-CopyOf", "Qwinnie", "-Settings", "Mine", "-Hunt", "tusker-armory").Output, StringComparison.Ordinal);
        Assert.Contains("-Level, -Build, -SkipBuild and -Settings are refused beside them", Pwsh("-File", Script, "-Plan", "-FromFile", "q.json", "-Level", "40", "-Hunt", "tusker-armory").Output, StringComparison.Ordinal);
        Assert.Contains("not Dora herself", Pwsh("-File", Script, "-Plan", "-CopyOf", "Dora", "-Hunt", "tusker-armory").Output, StringComparison.Ordinal);
        Assert.Contains("give one of them", Pwsh("-File", Script, "-Plan", "-CopyOf", "Qwinnie", "-FromFile", "q.json", "-Hunt", "tusker-armory").Output, StringComparison.Ordinal);
        Assert.Contains("-Record records her test", Pwsh("-File", Script, "-Plan", "-Level", "40", "-Record").Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A character other than Dora on dora is a new test character, which is the owner's decision (CLAUDE.md, Accounts): the launcher refuses it before it reads anything, unless -NewTestCharacter says that the
    /// owner gave the word, and only a load of a file may make one, and only the build runs on it.
    /// </summary>
    [Fact]
    public void A_character_other_than_Dora_is_refused_without_the_owners_word_and_is_only_a_load_with_no_test()
    {
        Assert.Contains("makes a NEW test character", Pwsh("-File", Script, "-Plan", "-FromFile", "q.json", "-CharacterName", "Qwinnie").Output, StringComparison.Ordinal);
        Assert.Contains("makes a NEW test character", Pwsh("-File", Script, "-Plan", "-FromFile", "q.json", "-Account", "test-tools").Output, StringComparison.Ordinal);
        Assert.Contains("that is a load of a character file (-FromFile)", Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "tusker-armory", "-Account", "test-tools", "-NewTestCharacter").Output, StringComparison.Ordinal);
        Assert.Contains("a test runs on Dora only", Pwsh("-File", Script, "-Plan", "-FromFile", "q.json", "-CharacterName", "Qwinnie", "-NewTestCharacter", "-Hunt", "tusker-armory").Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// -GameOption passes any other game option, appended in the order given and noted as an override. From <c>pwsh -File</c> a list arrives as one word, joined by commas and, typed in PowerShell, with
    /// its quotes kept.
    /// </summary>
    [Theory]
    [InlineData("--walk-group=report,--autopilot-town-sale=report", " --walk-group=report --autopilot-town-sale=report\"")]
    [InlineData("--autopilot-town-sale=report,--walk-group=report", " --autopilot-town-sale=report --walk-group=report\"")]
    [InlineData("'--walk-group=report','--autopilot-town-sale=report'", " --walk-group=report --autopilot-town-sale=report\"")]
    [InlineData("--autopilot-finish=wand,villa", " --autopilot-finish=wand,villa\"")] // a comma inside a value stays
    public void Game_options_are_passed_in_order_and_the_plan_shows_them(string given, string passed)
    {
        var plan = Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "tusker-barracks", "-GameOption", given);

        Assert.Equal(0, plan.ExitCode);
        Assert.DoesNotContain("REFUSED", plan.Output, StringComparison.Ordinal);
        Assert.Contains(passed, plan.Output, StringComparison.Ordinal); // last on the game line, before its closing quote, whatever the launcher puts before them
        foreach (var option in passed.Trim().Trim('"').Split(' '))
        {
            Assert.Contains("[dora] override: -GameOption " + option + ": passed to the game as given", plan.Output, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("walk-group=report", "-GameOption 'walk-group=report' is not one game option shaped --<name>=<value>")]
    [InlineData("--walk-group", "-GameOption '--walk-group' is not one game option shaped --<name>=<value>")]
    [InlineData("--Walk-Group=report", "-GameOption '--Walk-Group=report' is not one game option shaped --<name>=<value>")]
    [InlineData("--walk-group=re port", "-GameOption '--walk-group=re port': the value holds a space or a double quote")]
    [InlineData("--autopilot-buff-bot=on", "-GameOption --autopilot-buff-bot: the launcher sets it itself, by her build's rules")]
    [InlineData("--autopilot-steer-dir=cache/avatar/x", "-GameOption --autopilot-steer-dir: the launcher sets it itself, by her build's rules")]
    [InlineData("--rating-in-play=on", "-GameOption --rating-in-play: the launcher sets it itself; give -Rating")]
    [InlineData("--gear-keep=report", "-GameOption --gear-keep: the launcher sets it itself; give -GearKeep")]
    [InlineData("--settings=Other", "-GameOption --settings: the launcher sets it itself; give -Settings")]
    [InlineData("--walk-group=report,--walk-group=on", "-GameOption names --walk-group twice")]
    [InlineData("--no-such-option=on", "-GameOption --no-such-option is not an option the game registers")]
    public void A_game_option_that_is_misshapen_the_launchers_own_given_twice_or_unknown_is_refused_by_name(string given, string why)
    {
        var plan = Pwsh("-File", Script, "-Plan", "-Level", "40", "-Hunt", "tusker-barracks", "-GameOption", given);

        Assert.Equal(1, plan.ExitCode);
        Assert.Contains("[dora] REFUSED: " + why, plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("step 1 build", plan.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The options the launcher sets itself are read from its own game line, and each option a switch passes is named with its switch: given every such switch, every one of them is on the line, and the
    /// line holds no option outside the set.
    /// </summary>
    [Fact]
    public void The_launchers_own_options_are_its_game_line_and_each_switchs_option()
    {
        var run = Pwsh("-Command",
            $"Import-Module '{Module}' -Force -DisableNameChecking; Import-Module '{RepositoryFiles.PathOf("tools", "lib", "AutopilotSettings.psm1")}' -Force -DisableNameChecking; " +
            "$c = Get-DoraCommands -Level 40 -Settings s -QuestWalk q -Rating on -GroundsDir g -LandGraph l -LeaveByRecall -OutfitScore on -OutfitSearch on -GearKeep on -UiScale 2; " +
            "$line = ($c.Game[-1] -replace '^-GameArgs:', ''); " +
            "foreach ($name in $c.Own.Keys) { 'OWN ' + $name + ' ' + $c.Own[$name] + $(if ($line -notmatch \"(^| )$name(=| |$)\") { ' MISSING' }) }; " +
            "foreach ($m in [regex]::Matches($line, '(?<=^| )--[a-z0-9-]+')) { if (-not $c.Own.Contains($m.Value)) { 'OUTSIDE ' + $m.Value } }");

        Assert.Equal(0, run.ExitCode);
        Assert.DoesNotContain("MISSING", run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("OUTSIDE", run.Output, StringComparison.Ordinal);
        foreach (var (option, by) in new[] { ("--settings", "-Settings"), ("--autopilot-ladder-quests", "-QuestWalk"), ("--rating-in-play", "-Rating"), ("--autopilot-grounds-dir", "-GroundsDir"), ("--autopilot-land-graph", "-LandGraph"), ("--leave-by-recall", "-LeaveByRecall"), ("--outfit-score", "-OutfitScore"), ("--outfit-search", "-OutfitSearch"), ("--gear-keep", "-GearKeep"), ("--ui-scale", "-UiScale") })
        {
            Assert.Contains($"OWN {option} {by}\n", run.Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        }

        foreach (var option in new[] { "--autopilot-climber", "--autopilot-steer-dir", "--autopilot-stop-file", "--autopilot-steer-orders", "--autopilot-buff-bot", "--autopilot-villa", "--fight-loot" })
        {
            Assert.Contains($"OWN {option} \n", run.Output.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        }
    }

    /// <summary>The launcher's read of the game's option catalog (the text of OptionCatalog*.cs) names exactly the options the registry holds.</summary>
    [Fact]
    public void The_catalog_the_launcher_reads_is_the_games_registry()
    {
        var run = Pwsh("-Command", $"Import-Module '{RepositoryFiles.PathOf("tools", "lib", "GameOption.psm1")}' -Force -DisableNameChecking; Get-GameCatalogOptions -RepoRoot '{RepositoryFiles.Root}'");

        Assert.Equal(0, run.ExitCode);
        var read = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal);
        Assert.Equal(Lifestone.Client.Options.OptionCatalog.Registry.Names.Order(StringComparer.Ordinal), read);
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

    internal static (int ExitCode, string Output) Pwsh(params string[] arguments)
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
