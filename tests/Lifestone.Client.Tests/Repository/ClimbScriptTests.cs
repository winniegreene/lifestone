using System.ComponentModel;
using System.Diagnostics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Instructions;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Rating;
using Lifestone.Client.Session.Scenarios.Journey;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// M6 item 0 F5 (review 0-R3): tools/climb.ps1, the lead's driver of the climb (the creation, the climber journey, the level up job), and its pure parts in tools/lib/Climb.psm1. Tried with -PlanOnly (prints the three command lines, starts nothing,
/// reads no backend) and by calling the module on synthetic log lines; no backend, no game, no login.
/// </summary>
public sealed class ClimbScriptTests
{
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "Climb.psm1");

    [Fact]
    public void Milestone_needs_a_fresh_unattended_level_stop_and_observed_rewards_across_rungs()
    {
        static string Take(ScenarioOrder order) => AutopilotScenario.OrderTakenLine(order, "known-state", AutopilotState.KnownState);
        var buy = WayOutPotionErrand.Order(20);
        var hunt = RatedSwitchHunt.Order("rating-1-1", new RatedSwitchFacts("a", "A", 100, "b", "B", 150, 0.5, false, 1));
        var externalBuy = new ScenarioOrder(buy.Id, buy.Kind, buy.Arg) { Errand = buy.Errand };
        var externalHunt = new ScenarioOrder(hunt.Id, hunt.Kind, hunt.Arg) { Hunt = hunt.Hunt };
        var result = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; " + $$"""
            $ErrorActionPreference = 'Stop'
            $log = @'
            [climber] verdict fresh=created purged=0 granted=0 template=ok level=1
            climber start: creation done ok=true
            journey done ok=true
            journey climber cheat_free=yes granted=0 place=0 recovery_place=0 level=6
            climber start: gate level_up=allowed
            autopilot start: Qwinnie on a
            {{Take(buy)}}
            {{Take(hunt)}}
            autopilot done ok=yes stop=rung-moved:b granted=0 places=0 interrupted=0 proof_character=Qwinnie proof_level=23 wand=no villa=no cheat_free=yes player_rules=yes
            [ladder] at=done level=23
            autopilot start: Qwinnie on b
            autopilot done ok=yes stop=level granted=0 places=0 interrupted=0 proof_character=Qwinnie proof_level=80 wand=yes villa=yes cheat_free=yes player_rules=yes
            [ladder] at=done level=80
            '@
            $pass = Get-ClimbM6Verdict $log 0
            if (-not $pass.Ok) { throw $pass.Why }
            if ((Get-ClimbM6Verdict $log 1).Ok -or (Get-ClimbM6Verdict $log 0 126).Ok) { throw 'exit or target ignored' }
            if ($null -ne $pass.TimeTo80Seconds) { throw 'invented a time' }
            $clock = '[video] video timer: stopped at the level by the level message, the time kept for a reload level=81 stops_at=80 time=02:00:01 seconds=7201 created_unix=100'
            $extended = $log.Replace('80','126').Replace('autopilot start: Qwinnie on b', "autopilot start: Qwinnie on b`n$clock")
            $result = Get-ClimbM6Verdict $extended 0 126
            if (-not $result.Ok -or $result.TimeTo80Seconds -ne 7201 -or $result.Level -ne 126) { throw 'timed split or extended run missing' }
            $stopped = Get-ClimbM6Verdict ($extended.Replace('stop=level','stop=minutes')) 1 126
            if ($stopped.Ok -or $stopped.TimeTo80Seconds -ne 7201) { throw 'lost the split or passed an interrupted run' }
            if ($null -ne (Get-ClimbM6Verdict ($extended.Replace('stops_at=80','stops_at=81')) 0 126).TimeTo80Seconds) { throw 'different clock' }
            foreach ($bad in @(
                $log.Replace('{{Take(buy)}}','{{Take(externalBuy)}}'),
                $log.Replace('{{Take(hunt)}}','{{Take(externalHunt)}}'),
                ($log + ' autopilot abandoned'),
                '', $log.Replace('80','79'), $log.Replace('stop=level','stop=minutes'),
                $log.Replace('fresh=created','fresh=none'), $log.Replace('level=1','level=2'),
                $log.Replace('recovery_place=0','recovery_place=1'), $log.Replace('wand=yes','wand=no'),
                $log.Replace('villa=yes',''), $log.Replace('proof_level=80','proof_level=81'),
                $log.Replace('moved:b granted=0','moved:b granted=1'), $log.Replace('places=0','places=1'),
                $log.Replace('player_rules=yes','player_rules=no'), $log.Replace('interrupted=0','interrupted=1'),
                $log.Replace('cheat_free=yes','cheat_free=no'), $log.Replace('autopilot start: Qwinnie on a',''),
                ($log + ' autopilot order: 1: taken at the end'), ($log + $log))) {
                if ((Get-ClimbM6Verdict $bad 0).Ok) { throw "accepted invalid run $bad" }
            }
            Write-Output 'checked'
            """);

        Assert.True(result.ExitCode == 0, result.Output);
        Assert.Contains("checked", result.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The launcher's table of climbers is the game's: the same characters in the same order, each on its own account with its own first journey, and kept or re-created by a start alike. The first is the climber the game plays
    /// when none is named, and each climber's template says the word its plan plays by.
    /// </summary>
    [Fact]
    public void The_launchers_climbers_are_the_games()
    {
        var rows = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-ClimbClimber | ForEach-Object {{ $_.Name, $_.Account, $_.Journey, $_.KeepsLiving -join ' ' }}");
        Assert.Equal(0, rows.ExitCode);
        Assert.Equal(JourneyPlans.Climbers.Select(p => $"{p.Character} {p.Account} {p.Name} {p.KeepsLiving}"), rows.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        Assert.Equal(new AutopilotOptions().Climber, JourneyPlans.Climbers[0].Character);
        Assert.All(JourneyPlans.Climbers, plan => Assert.Equal(plan.PlaysAs, AutopilotSettingsFile.Parse(File.ReadAllText(RepositoryFiles.PathOf("tools", "templates", $"Autopilot-{plan.Character}.ini"))).Settings.PlaysAs));
    }

    /// <summary>What both tables also say of a climber: the word its settings file must say, and whether Wren runs beside it.</summary>
    [Fact]
    public void The_launchers_climbers_play_the_games_roles_and_have_its_company()
    {
        var rows = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-ClimbClimber | ForEach-Object {{ $_.Name, $_.PlaysAs, $_.Wren -join ' ' }}");
        Assert.Equal(0, rows.ExitCode);
        Assert.Equal(JourneyPlans.Climbers.Select(p => $"{p.Character} {AutopilotSettingsFile.Word(p.PlaysAs)} {p.Wren}"), Lines(rows.Output));
    }

    /// <summary>A name typed in any case is the row's in every command. The level up job plays the exact name alone (<see cref="AutopilotHostLogic.StartRefusal"/>), so the name as typed would make the character and then stop beside it.</summary>
    [Theory]
    [InlineData("Hazzard", "-OneWindow")]
    [InlineData("Hazzard", "-SkipCreate")]
    [InlineData("Qwinnie", "-OneWindow")]
    [InlineData("Winnie", "-SkipCreate")]
    public void A_name_typed_in_lower_case_gives_the_same_plan_and_commands(string name, string mode)
    {
        (int ExitCode, string Output) Plan(string typed) => Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-System", "pc", "-Climber", typed, mode);

        var exact = Plan(name);
        Assert.Equal(0, exact.ExitCode);
        Assert.Contains($"[climb] plan: character {name}, ", exact.Output, StringComparison.Ordinal);
        Assert.Equal(exact, Plan(name.ToLowerInvariant()));

        var commands = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; (Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 100 -Climber {name.ToLowerInvariant()}).LevelUp -join ' '");
        Assert.Contains($" -Character {name} ", commands.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--autopilot-climber=" + name.ToLowerInvariant(), commands.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// One start at a time on an account. The server ends the session that has the account when another signs in, so a start beside a run is refused by name, with what that run said of itself, and another climber's account is free meanwhile. The
    /// lock goes with the process that holds it. Two processes take it here as two launchers do.
    /// </summary>
    [Fact]
    public void A_start_beside_a_run_on_the_same_account_is_refused_by_name()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lifestone-climb-lock-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var start = Path.Combine(dir, "start.ps1");
            File.WriteAllText(start, $$"""
                param([string] $Run, [string] $Names, [string] $Beside = '')
                Import-Module '{{Module}}' -Force -DisableNameChecking
                foreach ($name in $Names -split ',') {
                    $hold = Lock-ClimbAccount -Who (Get-ClimbClimber -Name $name) -Folder '{{dir}}' -Run $Run
                    "$Run $name $([bool]$hold.Lock) [$($hold.Refusal)]"
                    if ($Beside) { & (Get-Process -Id $PID).Path -NoProfile -File $PSCommandPath -Run $Beside -Names 'Hazzard,Hazzard,Qwinnie' }
                }
                """);
            const string Refused = "second Hazzard False [a run of Hazzard that this launcher started has not ended (first). A second sign-in to the account hazzard would throw it off the server, so nothing was started]";

            Assert.Equal(["first Hazzard True []", Refused, Refused, "second Qwinnie True []"], Lines(Pwsh("-File", start, "-Run", "first", "-Names", "Hazzard", "-Beside", "second").Output));
            Assert.Equal(["third Hazzard True []", "third Qwinnie True []"], Lines(Pwsh("-File", start, "-Run", "third", "-Names", "Hazzard,Qwinnie").Output));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>The script takes the account before anything it starts and gives it up when the run has ended, however it ended. The folder is the backend's, so a start from another checkout finds the same lock.</summary>
    [Fact]
    public void The_run_holds_its_account_from_before_its_first_process_to_its_end()
    {
        var script = File.ReadAllText(RepositoryFiles.PathOf("tools", "climb.ps1"));
        var taken = At(script, "$hold = Lock-ClimbAccount -Who $who -Folder (Join-Path $runtime 'climbers') ");
        Assert.InRange(At(script, "$runtime = Find-LifestoneServerRuntime -RepoRoot $repoRoot"), 0, taken);
        foreach (var later in new[] { "Invoke-ClimbProcess $dotnetExe @('build', ", "$wren = Start-Process ", "Invoke-ClimbProcess $pwshExe $commands.OneWindow ", "Invoke-ClimbProcess $dotnetExe $commands.Create ", "Invoke-ClimbProcess $dotnetExe $commands.Journey ", "Invoke-ClimbProcess $pwshExe $commands.LevelUp " })
        {
            Assert.InRange(At(script, later), taken, script.Length);
        }

        Assert.InRange(At(script, "if ($hold.Refusal) { Stop-Climb $hold.Refusal }"), taken, At(script, "$total = [Diagnostics.Stopwatch]::StartNew()\n"));
        Assert.Contains("\nfinally {\n    $hold.Lock.Dispose()\n", script, StringComparison.Ordinal);
    }

    /// <summary>
    /// A start reads <c>plays_as</c> in the settings file it would play by and refuses the other kind's before it starts anything. The file is the character's own, or the one <c>-Settings</c> names. A file with no such line is a mage's to the game too.
    /// </summary>
    [Fact]
    public void A_settings_file_of_the_other_kind_of_climber_is_refused_before_anything_starts()
    {
        var root = Path.Combine(Path.GetTempPath(), "lifestone-climb-role-" + Guid.NewGuid().ToString("N"));
        var userData = Lines(Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-ClimbUserDataFolder -RepoRoot '{root}'").Output)[0];
        (int ExitCode, string Output) Plan(params string[] switches) => Pwsh(["-File", Path.Combine(root, "tools", "climb.ps1"), "-PlanOnly", "-System", "pc", .. switches]);
        string Write(string name, string settings)
        {
            var file = Path.Combine(userData, $"Autopilot-{name}.ini");
            File.WriteAllText(file, "[Settings]\n" + settings + "\n");
            return file;
        }

        void Refused(string why, params string[] switches)
        {
            var plan = Plan(switches);
            Assert.Equal(1, plan.ExitCode);
            Assert.Contains("[climb] REFUSED: " + why, plan.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("--account", plan.Output, StringComparison.Ordinal);
        }

        try
        {
            Directory.CreateDirectory(userData);
            foreach (var folder in new[] { "lib", "templates" })
            {
                Directory.CreateDirectory(Path.Combine(root, "tools", folder));
                foreach (var file in Directory.GetFiles(RepositoryFiles.PathOf("tools", folder)))
                {
                    File.Copy(file, Path.Combine(root, "tools", folder, Path.GetFileName(file)));
                }
            }

            File.Copy(RepositoryFiles.PathOf("tools", "climb.ps1"), Path.Combine(root, "tools", "climb.ps1"));

            const string aside = ". Set that file aside, and a start writes it from tools/templates/Autopilot-Hazzard.ini, which says it";
            var his = Write("Hazzard", "plays_as = climber");
            foreach (var mode in new[] { "-OneWindow", "-SkipCreate" })
            {
                Refused($"Hazzard's settings file must say plays_as = fighter, and {his} says plays_as = climber{aside}", "-Climber", "Hazzard", mode);
            }

            Write("Hazzard", "loot = on");
            Refused($"Hazzard's settings file must say plays_as = fighter, and {his} has no such line{aside}", "-Climber", "Hazzard", "-OneWindow", "-Resume");
            Assert.Equal(0, Plan("-Climber", "Hazzard", "-OneWindow", "-Recreate").ExitCode); // his template takes its place

            Write("Hazzard", "plays_as = fighter");
            Assert.Equal(0, Plan("-Climber", "Hazzard", "-SkipCreate").ExitCode);
            var other = Write("other", "plays_as = climber");
            Refused($"Hazzard's settings file must say plays_as = fighter, and {other} says plays_as = climber. Without -Settings the start plays by Autopilot-Hazzard.ini", "-Climber", "Hazzard", "-SkipCreate", "-Settings", "other");
            Assert.Equal(0, Plan("-Climber", "Winnie", "-SkipCreate", "-Settings", "other").ExitCode);

            var hers = Write("Qwinnie", "plays_as = fighter");
            Refused($"Qwinnie's settings file must say plays_as = climber, and {hers} says plays_as = fighter. Set that file aside, ", "-Climber", "Qwinnie", "-SkipCreate");
            Write("other", "loot = on");
            Assert.Equal(0, Plan("-Climber", "Winnie", "-SkipCreate", "-Settings", "other").ExitCode); // the level up job refuses it, as before
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>A name the table does not hold is refused with the names it does, by the script and by the function that builds the commands: no account and no journey of another climber's is ever its.</summary>
    [Fact]
    public void A_climber_the_table_does_not_know_is_refused_by_name()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Climber", "Mary");
        Assert.Equal(1, plan.ExitCode);
        Assert.Contains("[climb] REFUSED: -Climber 'Mary' is not a climber: the climbers are Winnie, Qwinnie, Hazzard", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--account", plan.Output, StringComparison.Ordinal);

        var commands = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; (Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 100 -Climber Mary).Create -join ' '");
        Assert.NotEqual(0, commands.ExitCode);
        Assert.Contains("'Mary' is not a climber", commands.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--account", commands.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The swordsman's plan: his own account and journey, his file for the switches and the window, his own desk with orders in the checkout that runs him, a window off the desktop, and neither Wren nor a ground made ready.
    /// </summary>
    [Fact]
    public void Hazzards_plan_is_his_own_account_journey_file_and_desk()
    {
        var script = RepositoryFiles.PathOf("tools", "climb.ps1");
        var one = Pwsh("-File", script, "-PlanOnly", "-Climber", "Hazzard", "-OneWindow", "-NoBuild", "-TargetLevel", "5", "-Resolution", "800x600", "-System", "pc");
        Assert.Equal(0, one.ExitCode);
        Assert.Contains("[climb] one window: pwsh -NoProfile -File tools/play.ps1 -Account hazzard -Offscreen -IsolateUserData -KeepServer -NoBuild -TimeoutSeconds 608100 -Resolution 800x600 \"-GameArgs:--login-check=climber-start ", one.Output, StringComparison.Ordinal);
        Assert.Contains(" --autopilot-climber=Hazzard --autopilot-steer-dir=cache/avatar/hazzard --autopilot-steer-observe --autopilot-stop-file=cache/avatar/hazzard/stop --autopilot-steer-orders ", one.Output, StringComparison.Ordinal);
        Assert.Contains("Autopilot-Hazzard.ini", one.Output, StringComparison.Ordinal);

        var three = Pwsh("-File", script, "-PlanOnly", "-Climber", "Hazzard", "-System", "pc");
        Assert.Equal(0, three.ExitCode);
        Assert.Contains("--scenario=climber-create --account=hazzard --fresh-character", three.Output, StringComparison.Ordinal);
        Assert.Contains("--scenario=journey --journey=hazzard --account=hazzard", three.Output, StringComparison.Ordinal);
        Assert.Contains("-Account hazzard -Character Hazzard -Offscreen", three.Output, StringComparison.Ordinal);

        Assert.All(new[] { one.Output, three.Output }, output =>
        {
            Assert.DoesNotContain("Wren", output, StringComparison.Ordinal);
            Assert.DoesNotContain("ground", output, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("-OnScreen", output, StringComparison.Ordinal);
            Assert.DoesNotContain("--autopilot-stats-dir", output, StringComparison.Ordinal);
            Assert.DoesNotContain("winnie", output, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotMatch(@"(--account=|-Account )test\b", output);
        });

        var quests = Pwsh("-File", script, "-PlanOnly", "-Climber", "Hazzard", "-Quests", "tusks");
        Assert.Equal(1, quests.ExitCode);
        Assert.Contains("[climb] REFUSED: Hazzard's quests are his settings file's [Quests]", quests.Output, StringComparison.Ordinal);
    }

    /// <summary>What a start is to do with a living character is said once, a resume needs the window, and neither switch is for a climber made anew at each start. The refusal comes before any command line.</summary>
    [Theory]
    [InlineData("-Climber Hazzard -OneWindow -Resume -Recreate", "-SkipCreate goes on with the level up job, -Resume finishes a first journey that was cut short and -Recreate deletes Hazzard and makes a new one: give one of them")]
    [InlineData("-Climber Hazzard -OneWindow -Resume -SkipCreate", "-SkipCreate goes on with the level up job, ")]
    [InlineData("-Climber Hazzard -Recreate -SkipCreate", "-SkipCreate goes on with the level up job, ")]
    [InlineData("-Climber Hazzard -Resume", "-Resume plays in the one window: give it with -OneWindow")]
    [InlineData("-Climber Winnie -Recreate", "-Recreate is not needed for Winnie: every start deletes the living Winnie and makes a new one")]
    [InlineData("-Climber Qwinnie -OneWindow -Resume", "-Resume is not for Qwinnie: every start deletes the living Qwinnie and makes a new one, and -SkipCreate goes on with the one that lives")]
    [InlineData("-Climber Hazzard -OneWindow -GameOption --climber-recreate=on", "-GameOption --climber-recreate: the launcher sets it itself; give -Recreate")]
    [InlineData("-Climber Hazzard -OneWindow -GameOption --climber-resume=on", "-GameOption --climber-resume: the launcher sets it itself; give -OneWindow -Resume")]
    [InlineData("-Climber Hazzard -GameOption --autopilot-buff-bot-turn-file=cache/turn", "-GameOption --autopilot-buff-bot-turn-file: the first journey of this start plays without a window, which waits for no turn and asks the buff bot at once: give -OneWindow, or -SkipCreate when it has been played")]
    public void A_start_that_cannot_be_meant_is_refused_by_name(string switches, string why)
    {
        var plan = Pwsh(["-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", .. switches.Split(' ')]);
        Assert.Equal(1, plan.ExitCode);
        Assert.Contains("[climb] REFUSED: " + why, plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--account", plan.Output, StringComparison.Ordinal);
    }

    /// <summary>A re-creation and a resume reach the process that makes or enters him by an option of their own. A plain start carries neither, and its plan says what the game does with it while he lives.</summary>
    [Fact]
    public void Each_start_of_Hazzard_carries_its_own_word_to_the_game_and_the_plan_says_what_it_does_with_a_living_one()
    {
        var script = RepositoryFiles.PathOf("tools", "climb.ps1");
        string Plan(params string[] switches)
        {
            var plan = Pwsh(["-File", script, "-PlanOnly", "-System", "pc", .. switches]);
            Assert.Equal(0, plan.ExitCode);
            return plan.Output;
        }

        const string who = "[climb] character: Hazzard on the account hazzard, first journey hazzard, desk cache/avatar/hazzard with orders on. This start ";
        var plain = Plan("-Climber", "Hazzard", "-OneWindow");
        Assert.Contains(who + "makes Hazzard. While one lives the game refuses it at the character list, before anybody is deleted or made: the ways on are -SkipCreate, -OneWindow -Resume and -Recreate", plain, StringComparison.Ordinal);

        var goesOn = Plan("-Climber", "Hazzard", "-SkipCreate");
        Assert.Contains(who + "goes on with the living Hazzard; nobody is deleted or made, and his first journey is not played", goesOn, StringComparison.Ordinal);

        var again = Plan("-Climber", "Hazzard", "-OneWindow", "-Recreate");
        Assert.Contains(who + "deletes the living Hazzard and makes a new one", again, StringComparison.Ordinal);
        Assert.Contains("\"-GameArgs:--login-check=climber-start --video-pace=1.8 --climber-recreate --autopilot-job=level-up ", again, StringComparison.Ordinal);

        var resumed = Plan("-Climber", "Hazzard", "-OneWindow", "-Resume");
        Assert.Contains(who + "enters the living Hazzard and plays what is left of his first journey; nobody is deleted or made", resumed, StringComparison.Ordinal);
        Assert.Contains("\"-GameArgs:--login-check=climber-start --video-pace=1.8 --climber-resume --autopilot-job=level-up ", resumed, StringComparison.Ordinal);
        Assert.Contains("[climb] one window: the living Hazzard entered, what is left of the start-up journey, the game's gate, then the level up job", resumed, StringComparison.Ordinal);

        const string turn = "--autopilot-buff-bot-turn-file=cache/turn";
        foreach (var windowed in new[] { "-OneWindow", "-SkipCreate" })
        {
            Assert.Contains(" " + turn, Plan("-Climber", "Hazzard", windowed, "-GameOption", turn).Split("-GameArgs:")[1], StringComparison.Ordinal);
        }

        var steps = Plan("-Climber", "Hazzard", "-Recreate");
        Assert.Contains("--scenario=climber-create --account=hazzard --fresh-character --climber-recreate --settings-file=", steps, StringComparison.Ordinal);

        var hers = Plan("-Climber", "Qwinnie", "-OneWindow");
        Assert.DoesNotContain("[climb] character: ", hers, StringComparison.Ordinal);
        Assert.Equal((0, 0, 1, 1, 1, 0), (Named(plain), Named(goesOn), Named(again), Named(resumed), Named(steps), Named(hers)));

        static int Named(string output) => System.Text.RegularExpressions.Regex.Count(output, "--climber-(recreate|resume)");
    }

    /// <summary>Only a start that makes the character anew puts the template in place of the settings file. For a climber that is kept that is -Recreate alone, so a start the game refuses has not taken the file he plays by.</summary>
    [Fact]
    public void Only_a_start_that_makes_the_character_anew_takes_its_settings_file()
    {
        var rows = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-ClimbClimber | ForEach-Object {{ $_.Name, (Test-ClimbFresh -Who $_), (Test-ClimbFresh -Who $_ -SkipCreate), (Test-ClimbFresh -Who $_ -Recreate) -join ' ' }}");
        Assert.Equal(0, rows.ExitCode);
        Assert.Equal(["Winnie True False True", "Qwinnie True False True", "Hazzard False False True"], rows.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));

        var script = File.ReadAllText(RepositoryFiles.PathOf("tools", "climb.ps1"));
        Assert.Equal((2, 2), (script.Split(" -Fresh:").Length - 1, script.Split(" -Fresh:$fresh").Length - 1)); // the plan's line and the run's
        Assert.Contains("-and (-not $fresh -or $Settings ", script, StringComparison.Ordinal); // the file the run's switches are read from
    }

    /// <summary>The template takes the settings file's place after the script's last refusal of its own and before the first process that signs the character in, so a start which makes nobody leaves the file as it was.</summary>
    [Fact]
    public void The_settings_file_is_replaced_after_every_refusal_of_the_scripts_own()
    {
        var script = File.ReadAllText(RepositoryFiles.PathOf("tools", "climb.ps1"));
        var swap = At(script, "Write-Climb \"[climb] $(Set-ClimbSettingsFile ");
        Assert.InRange(At(script, "$wren = Start-Process "), 0, swap);
        foreach (var first in new[] { "Invoke-ClimbProcess $pwshExe $commands.OneWindow ", "Invoke-ClimbProcess $dotnetExe $commands.Create " })
        {
            var between = script[swap..At(script, first)];
            Assert.DoesNotContain("throw ", between, StringComparison.Ordinal);
            Assert.DoesNotContain("Stop-Climb", between, StringComparison.Ordinal);
        }
    }

    /// <summary>What is done with a settings file is said in the climber's own words: the row's Whose.</summary>
    [Theory]
    [InlineData("Qwinnie", "she", "her", "hers")]
    [InlineData("Hazzard", "he", "his", "his")]
    public void The_lines_about_a_settings_file_say_he_of_the_swordsman(string name, string subject, string whose, string own)
    {
        var dir = Path.Combine(Path.GetTempPath(), "lifestone-climb-words-" + Guid.NewGuid().ToString("N"));
        var template = RepositoryFiles.PathOf("tools", "templates", $"Autopilot-{name}.ini");
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"Autopilot-{name}.ini"), File.ReadAllText(template).Replace("\nloot = on", "\nloot = off", StringComparison.Ordinal));
            var call = $"(Set-ClimbSettingsFile -UserData '{dir}' -Climber {name} -Template '{template}'";
            var said = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; {call}); {call} -Fresh -PlanOnly); {call} -Fresh); {call})");
            Assert.Equal(0, said.ExitCode);
            Assert.Collection(
                Lines(said.Output),
                kept => Assert.Contains($".ini is {own} already; it is not the template's, and {subject} plays by {whose} file: ", kept, StringComparison.Ordinal),
                plan => Assert.Contains($"(a fresh run; {whose} file is not the template's: ", plan, StringComparison.Ordinal),
                fresh => Assert.Contains($"(a fresh run); {whose} old file is ", fresh, StringComparison.Ordinal),
                again => Assert.Contains($".ini is {own} already; it says what the template says", again, StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>A start that the game refuses is told at the console in the game's words, which name the ways on: the window's last line, or the headless host's first error.</summary>
    [Fact]
    public void A_start_that_failed_is_told_in_the_games_own_words()
    {
        var read = Pwsh(
            "-Command",
            $"Import-Module '{Module}' -Force -DisableNameChecking; "
            + "Get-ClimbStartFailure -Text \"x INFO  [climber] climber start: creation done ok=false why=a`nx ERROR [climber] climber start: the run failed stage=creating why=b`nx INFO  [climber] climber start: done ok=false stage=creating why=b`ny\"; "
            + "Get-ClimbStartFailure -Text \"12:00:00.000 INFO  climber: verdict x`n12:00:01.000 ERROR climber: Hazzard lives`n12:00:02.000 ERROR headless: later\"; "
            + "Get-ClimbStartFailure -Text '12:00:01.000 ERROR headless: the run could not start: c'; "
            + "'[' + (Get-ClimbStartFailure -Text 'x INFO  [climber] climber start: gate level_up=allowed') + ']'");
        Assert.Equal(0, read.ExitCode);
        Assert.Equal(
            ["climber start: done ok=false stage=creating why=b", "ERROR climber: Hazzard lives", "ERROR headless: the run could not start: c", "[]"],
            read.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("LinePrefix + \"done ok=false stage=\" + ", File.ReadAllText(RepositoryFiles.PathOf("src", "Lifestone.Game", "scripts", "Session", "ClimberStartRunner.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void The_headless_steps_are_given_the_settings_file_the_game_plays_her_by_and_the_game_step_reads_its_own_store()
    {
        var text = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; $c = Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 100 -Climber Winnie -SettingsFile 'cache/x/Autopilot-Winnie.ini'; 'CREATE ' + ($c.Create -join ' '); 'JOURNEY ' + ($c.Journey -join ' '); 'LEVELUP ' + ($c.LevelUp -join ' ')").Output;
        Assert.Contains("CREATE run --disable-build-servers --no-build --project src/Lifestone.Headless -- --scenario=climber-create --account=test --fresh-character --settings-file=cache/x/Autopilot-Winnie.ini", text, StringComparison.Ordinal);
        Assert.Contains("JOURNEY run --disable-build-servers --no-build --project src/Lifestone.Headless -- --scenario=journey --journey=climber --account=test --settings-file=cache/x/Autopilot-Winnie.ini", text, StringComparison.Ordinal);
        Assert.DoesNotContain("--settings-file", text.Split("LEVELUP")[1], StringComparison.Ordinal); // the game reads the user data's own file
    }

    [Fact]
    public void Plan_only_prints_the_three_command_lines_and_starts_nothing()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Minutes", "90", "-TargetLevel", "12");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("--scenario=climber-create --account=test --fresh-character", plan.Output, StringComparison.Ordinal);
        Assert.Contains("--scenario=journey --journey=climber --account=test", plan.Output, StringComparison.Ordinal);
        Assert.Equal(2, plan.Output.Split("--settings-file=", StringSplitOptions.None).Length - 1); // the creation and the journey read the settings file the game plays her by
        Assert.Contains("Autopilot-Winnie.ini", plan.Output.Split("--settings-file=")[1], StringComparison.Ordinal);
        Assert.Contains("-Account test -Character Winnie -Offscreen -IsolateUserData -KeepServer -NoBuild -TimeoutSeconds 6300", plan.Output, StringComparison.Ordinal);
        Assert.Contains("\"-GameArgs:--autopilot-job=level-up --autopilot-start --autopilot-minutes=90 --autopilot-level=12 --max-fps=60 --mute --fight-loot=on\"", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-PlanOnly: nothing was started", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("REFUSED", plan.Output, StringComparison.Ordinal);

        var skipped = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate");
        Assert.Equal(0, skipped.ExitCode);
        Assert.Equal(2, skipped.Output.Split('\n').Count(l => l.Contains("(skipped)", StringComparison.Ordinal)));
    }

    [Fact]
    public void Villa_cleanup_only_plans_on_a_paired_resume()
    {
        var script = RepositoryFiles.PathOf("tools", "climb.ps1");
        var plan = Pwsh("-File", script, "-PlanOnly", "-Climber", "Qwinnie", "-SkipCreate", "-ClearVillaChests");
        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("archive and clear both villa chests once", plan.Output, StringComparison.Ordinal);
        Assert.NotEqual(0, Pwsh("-File", script, "-PlanOnly", "-Climber", "Qwinnie", "-ClearVillaChests").ExitCode);
        Assert.NotEqual(0, Pwsh("-File", script, "-PlanOnly", "-SkipCreate", "-ClearVillaChests").ExitCode);
        Assert.NotEqual(0, Pwsh("-File", script, "-PlanOnly", "-Climber", "Qwinnie", "-SkipCreate", "-SoloResume", "-ClearVillaChests").ExitCode);
    }

    [Fact]
    public void Solo_resume_is_only_for_an_existing_unpaired_Qwinnie()
    {
        var script = RepositoryFiles.PathOf("tools", "climb.ps1");
        var solo = Pwsh("-File", script, "-PlanOnly", "-Climber", "Qwinnie", "-SkipCreate", "-SoloResume", "-TargetLevel", "126");
        Assert.Equal(0, solo.ExitCode);
        Assert.Contains("solo resume", solo.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--scenario=wren-run", solo.Output, StringComparison.Ordinal);
        Assert.Contains("--autopilot-level=126", solo.Output, StringComparison.Ordinal);
        Assert.NotEqual(0, Pwsh("-File", script, "-PlanOnly", "-Climber", "Qwinnie", "-SoloResume").ExitCode);
        Assert.NotEqual(0, Pwsh("-File", script, "-PlanOnly", "-SkipCreate", "-SoloResume").ExitCode);
        var paired = Pwsh("-File", script, "-PlanOnly", "-Climber", "Qwinnie", "-SkipCreate");
        Assert.Equal(0, paired.ExitCode);
        Assert.Contains("--scenario=wren-run --account=wren (resume pair)", paired.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void With_no_minutes_the_level_up_job_has_no_time_rule_and_the_game_a_weeks_timeout()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-TargetLevel", "80");

        Assert.Equal(0, plan.ExitCode);
        Assert.DoesNotContain("--autopilot-minutes", plan.Output, StringComparison.Ordinal);
        Assert.Contains("\"-GameArgs:--autopilot-job=level-up --autopilot-start --autopilot-level=80 --max-fps=60 --mute --fight-loot=on", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-TimeoutSeconds 605700", plan.Output, StringComparison.Ordinal); // 10080 minutes, --autopilot-minutes' maximum, plus the 900 s walk home
        Assert.Contains("minutes=none target_level=80", plan.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_only_without_record_shows_no_recording_and_no_sync_marker()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("record: off", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--video-sync-marker", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("ffmpeg", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("-Resolution", plan.Output, StringComparison.Ordinal); // the checks' 800x600

        var strayDir = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-RecordDir", "x");
        Assert.NotEqual(0, strayDir.ExitCode);
        Assert.Contains("read only with -Record", strayDir.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_watched_Qwinnie_can_resume_in_view_without_recreating_her()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Climber", "Qwinnie",
            "-SkipCreate", "-NoOrders", "-SteerRun", "m6codex", "-TargetLevel", "126", "-Finish", "wand,villa");
        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("steps 1-2 skipped (-SkipCreate)", plan.Output, StringComparison.Ordinal);
        var resume = Assert.Single(plan.Output.Split('\n'), line => line.StartsWith("[climb] step 3 level-up:", StringComparison.Ordinal));
        Assert.Contains("-Character Qwinnie", resume, StringComparison.Ordinal);
        Assert.Contains("-OnScreen", resume, StringComparison.Ordinal);
        Assert.Contains("--autopilot-stats-dir=", resume, StringComparison.Ordinal);
        Assert.Contains("--autopilot-steer-dir=cache/avatar/m6codex", resume, StringComparison.Ordinal);
        Assert.Contains("--autopilot-level=126", resume, StringComparison.Ordinal);
        Assert.DoesNotContain("--fresh-character", resume, StringComparison.Ordinal);
        Assert.DoesNotContain("--autopilot-steer-orders", resume, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_Qwinnie_start_or_resume_publishes_gear_without_enabling_orders()
    {
        foreach (var mode in new[] { "-OneWindow", "-SkipCreate" })
        {
            var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Climber", "Qwinnie", mode);
            Assert.Equal(0, plan.ExitCode);
            Assert.Contains("--autopilot-steer-dir=cache/avatar/qwinnie", plan.Output, StringComparison.Ordinal);
            Assert.Contains("--autopilot-stats-dir=", plan.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("--autopilot-steer-orders", plan.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_recorded_m6_run_keeps_the_same_clock_as_the_unrecorded_sprint()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Record", "-RequireM6",
            "-OneWindow", "-NoOrders", "-Climber", "Qwinnie", "-TargetLevel", "126", "-Finish", "wand,villa");
        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("--video-timer=80 ", plan.Output, StringComparison.Ordinal);
        Assert.Contains("--autopilot-level=126", plan.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void Plan_only_with_record_names_the_directory_the_marker_and_the_ffmpeg_shape()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lifestone-climb-record-plan");
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Record", "-RecordDir", dir, "-RecordSegmentSeconds", "600");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("record: on", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-NoBuild -TimeoutSeconds 605700 -Resolution 1920x1080 \"-GameArgs:", plan.Output, StringComparison.Ordinal); // a recording without -SteerRun is taken at 1080 too
        Assert.Contains(dir, plan.Output, StringComparison.Ordinal);
        Assert.Contains("segment_s=600", plan.Output, StringComparison.Ordinal);
        Assert.Contains("--max-fps=60 --mute --fight-loot=on --video-sync-marker --clean-hud --video-chat --video-timer=10 --video-cantrip-look\"", plan.Output, StringComparison.Ordinal); // M6 hero video: the screen of the cut (no diagnostic text, the taller chat, the clock to the target level, the cantrip looks)
        Assert.Contains("gfxcapture=hwnd=<hwnd>", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-segment_time 600", plan.Output, StringComparison.Ordinal);
        Assert.Contains("rec-%03d.ts", plan.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(dir), "a plan creates no folder");
    }

    [Fact]
    public void M6_2_e_the_climber_loots_by_default_and_no_loot_leaves_it_off()
    {
        var on = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly");
        Assert.Equal(0, on.ExitCode);
        Assert.Contains("--max-fps=60 --mute --fight-loot=on\"", on.Output, StringComparison.Ordinal);
        Assert.Contains("loot=on", on.Output, StringComparison.Ordinal);

        var off = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-NoLoot");
        Assert.Equal(0, off.ExitCode);
        Assert.DoesNotContain("--fight-loot", off.Output, StringComparison.Ordinal);
        Assert.Contains("loot=off (-NoLoot)", off.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_14_the_sprint_passes_the_quests_switch_and_no_buff_bot_reaches_the_creation_and_the_job()
    {
        var plain = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly");
        Assert.Equal(0, plain.ExitCode);
        Assert.DoesNotContain("--autopilot-ladder-quests", plain.Output, StringComparison.Ordinal); // the options' defaults: quests on, the bot on (its skill order at the creation)
        Assert.DoesNotContain("--autopilot-buff-bot", plain.Output, StringComparison.Ordinal);
        Assert.Contains("quests=the settings file buff_bot=on", plain.Output, StringComparison.Ordinal);

        var sprint = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-NoQuests", "-TargetLevel", "20");
        Assert.Equal(0, sprint.ExitCode);
        Assert.Contains("--autopilot-level=20 --max-fps=60 --mute --fight-loot=on --autopilot-ladder-quests=off\"", sprint.Output, StringComparison.Ordinal);
        Assert.Contains("--scenario=climber-create --account=test --fresh-character", sprint.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--autopilot-buff-bot", sprint.Output, StringComparison.Ordinal); // the creation is in the bot's order by the option's default
        Assert.Contains("quests=off (-NoQuests, the sprint) buff_bot=on", sprint.Output, StringComparison.Ordinal);

        var alone = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-NoBuffBot");
        Assert.Equal(0, alone.ExitCode);
        Assert.Contains("--scenario=climber-create --account=test --fresh-character --autopilot-buff-bot=off", alone.Output, StringComparison.Ordinal);
        Assert.Contains("--fight-loot=on --autopilot-buff-bot=off\"", alone.Output, StringComparison.Ordinal);
        Assert.Contains("quests=the settings file buff_bot=off (-NoBuffBot)", alone.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_14_the_den_run_switch_passes_the_order_to_the_level_up_job_and_is_off_by_default()
    {
        var plain = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly");
        Assert.Equal(0, plain.ExitCode);
        Assert.DoesNotContain("--autopilot-den-run", plain.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("den_run=", plain.Output, StringComparison.Ordinal);

        var order = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-DenRun", "-TargetLevel", "40");
        Assert.Equal(0, order.ExitCode);
        Assert.Contains("--autopilot-level=40 --max-fps=60 --mute --fight-loot=on --autopilot-den-run\"", order.Output, StringComparison.Ordinal);
        Assert.Contains("buff_bot=on den_run=on (-DenRun: the order; the level rule is not read), steps 1-2 skipped (-SkipCreate)", order.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--autopilot-den-run-rehearse", order.Output, StringComparison.Ordinal);

        // the rehearsal: the order with its road cut short of the Desert March Portal
        var rehearse = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-DenRunRehearse");
        Assert.Equal(0, rehearse.ExitCode);
        Assert.Contains(" --autopilot-den-run-rehearse\"", rehearse.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_14_the_quest_selection_passes_the_list_to_the_level_up_job_and_is_refused_beside_the_sprint()
    {
        var chosen = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-TargetLevel", "60", "-Quests", "tusks,tusker-guard-kill-task");
        Assert.Equal(0, chosen.ExitCode);
        Assert.Contains("--autopilot-level=60 --max-fps=60 --mute --fight-loot=on --autopilot-ladder-quests=tusks,tusker-guard-kill-task\"", chosen.Output, StringComparison.Ordinal);
        Assert.Contains(" quests=tusks,tusker-guard-kill-task (-Quests, the selection) ", chosen.Output, StringComparison.Ordinal);
        Assert.Equal(1, chosen.Output.Split('\n').Count(l => l.Contains("--autopilot-ladder-quests", StringComparison.Ordinal))); // the level up job's line only

        var both = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-NoQuests", "-Quests", "tusks");
        Assert.Equal(1, both.ExitCode);
        Assert.Contains("[climb] REFUSED: -Quests is a selection and -NoQuests the sprint: give one of them", both.Output, StringComparison.Ordinal);

        var badList = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Quests", "Tusks, Guards");
        Assert.NotEqual(0, badList.ExitCode);
        Assert.Contains("-Quests: 'Tusks, Guards' is not a list of quest keys", badList.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_14_the_trial_switch_passes_the_ground_and_the_minutes_to_the_level_up_job_and_is_off_by_default()
    {
        var plain = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly");
        Assert.Equal(0, plain.ExitCode);
        Assert.DoesNotContain("--autopilot-trial", plain.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("[climb] trial:", plain.Output, StringComparison.Ordinal);

        var trial = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-NoQuests", "-TargetLevel", "60", "-TrialGround", "tusker-quarters", "-TrialMinutes", "45");
        Assert.Equal(0, trial.ExitCode);
        Assert.Contains("--autopilot-level=60 --max-fps=60 --mute --fight-loot=on --autopilot-ladder-quests=off --autopilot-trial-ground=tusker-quarters --autopilot-trial-minutes=45\"", trial.Output, StringComparison.Ordinal);
        Assert.Contains("[climb] trial: ground=tusker-quarters minutes=45 ", trial.Output, StringComparison.Ordinal);
        Assert.Equal(1, trial.Output.Split('\n').Count(l => l.Contains("--autopilot-trial-ground", StringComparison.Ordinal))); // the level up job's line only: not the creation's, not the journey's

        var byDefault = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-TrialGround", "tusker-quarters");
        Assert.Equal(0, byDefault.ExitCode);
        Assert.Contains(" --autopilot-trial-ground=tusker-quarters --autopilot-trial-minutes=30\"", byDefault.Output, StringComparison.Ordinal);

        // the den run is a task of its own: refused beside the trial, by name (the game would fail the run on the pair)
        var withDen = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-DenRun", "-TrialGround", "tusker-quarters");
        Assert.Equal(1, withDen.ExitCode);
        Assert.Contains("[climb] REFUSED: -TrialGround is the level up job's own loop", withDen.Output, StringComparison.Ordinal);

        var alone = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-TrialMinutes", "45");
        Assert.Equal(1, alone.ExitCode);
        Assert.Contains("[climb] REFUSED: -TrialMinutes is read only with -TrialGround", alone.Output, StringComparison.Ordinal);

        var badKey = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-TrialGround", "Tusker Quarters");
        Assert.NotEqual(0, badKey.ExitCode);
        Assert.Contains("-TrialGround: 'Tusker Quarters' is not a ground key", badKey.Output, StringComparison.Ordinal);

        var catalog = string.Concat(Directory.GetFiles(RepositoryFiles.PathOf("src", "Lifestone.Client", "Options"), "OptionCatalog*.cs").Select(File.ReadAllText));
        foreach (var option in new[] { "--autopilot-trial-ground", "--autopilot-trial-minutes" })
        {
            Assert.Contains($"new(\"{option}\"", catalog, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void M6_2_e_the_verdict_adds_casters_from_the_level_up_logs_last_cycle_line_and_only_then()
    {
        var result = Pwsh(
            "-Command",
            "Import-Module '" + Module + "' -Force; "
            + "$text = \"autopilot cycle n=1 state=trip why=x kills=1 casters=1 s=5`n[ladder] at=done n=2 level=7 rung=holtburg-outskirts kills=9`nautopilot cycle n=2 state=stopped why=x kills=1 casters=2 s=5`nautopilot done ok=yes cycles=1 stop=level kills=9 deaths=0 granted=0 places=0\"; "
            + "$l = Get-ClimbLevelUpVerdict -ExitCode 0 -Text $text; Write-Output ('CASTERS=' + $l.Casters); "
            + "Write-Output (Format-ClimbVerdict -Create $null -Journey $null -LevelUp $l -Minutes 5); "
            + "$q = Get-ClimbLevelUpVerdict -ExitCode 0 -Text \"autopilot cycle n=2 state=stopped why=x casters=? s=5`n[ladder] at=done n=2 level=7 rung=r kills=9`nautopilot done ok=yes stop=level kills=9\"; "
            + "Write-Output ('UNREAD=' + ($null -eq $q.Casters)); Write-Output (Format-ClimbVerdict -Create $null -Journey $null -LevelUp $q -Minutes 5)");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("CASTERS=2", result.Output, StringComparison.Ordinal); // the LAST cycle line
        Assert.Contains("minutes=5 casters=2 skipped=create,journey", result.Output, StringComparison.Ordinal);
        Assert.Contains("UNREAD=True", result.Output, StringComparison.Ordinal); // '?' is unread, never 0
        Assert.Contains("minutes=5 skipped=create,journey", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void M6_7_R_the_verdict_reports_the_health_at_each_level_the_log_reached()
    {
        var result = Pwsh(
            "-Command",
            "Import-Module '" + Module + "' -Force; "
            + "$text = \"[ladder] at=cycle n=1 level=6 rung=outskirts kills=0 turn_ins=0 health=17`nladder: level-up spend: level 7: trained=none spent_xp=9 raises=1 credits=2 next=n/a health=24 (mid-run)`nladder: level-up spend: level 7: trained=none spent_xp=9 raises=1 credits=2 next=n/a health=26 (the cycle's start)`nladder: level-up spend: level 10: trained=none spent_xp=9 raises=1 credits=2 next=n/a health=? (mid-run)`nautopilot done ok=yes cycles=1 stop=level kills=9 deaths=0 granted=0 places=0`n[ladder] at=done n=2 level=10 rung=burrow kills=9 turn_ins=0 health=41 reason=x\"; "
            + "$l = Get-ClimbLevelUpVerdict -ExitCode 0 -Text $text; Write-Output (Format-ClimbVerdict -Create $null -Journey $null -LevelUp $l -Minutes 5); "
            + "$q = Get-ClimbLevelUpVerdict -ExitCode 0 -Text \"[ladder] at=done n=2 level=7 rung=r kills=9 health=?`nautopilot done ok=yes stop=level kills=9\"; "
            + "Write-Output ('NONE=[' + $q.HealthByLevel + ']'); Write-Output (Format-ClimbVerdict -Create $null -Journey $null -LevelUp $q -Minutes 5)");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("minutes=5 health_by_level=6:17,7:26,10:41 skipped=create,journey", result.Output, StringComparison.Ordinal); // the last read of a level wins; '?' is unread, in level order
        Assert.Contains("NONE=[]", result.Output, StringComparison.Ordinal);
        Assert.Contains("minutes=5 skipped=create,journey", result.Output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_level_stop_at_the_ladders_top_is_a_clean_end_the_script_counts_as_success()
    {
        var result = Pwsh(
            "-Command",
            "Import-Module '" + Module + "' -Force; "
            + "$text = \"[ladder] at=done n=9 level=126 rung=armory kills=40 health=300`nautopilot done ok=yes cycles=9 stop=level kills=40 deaths=0 granted=0 places=0\"; "
            + "$l = Get-ClimbLevelUpVerdict -ExitCode 0 -Text $text; Write-Output ('OK=' + $l.Ok + ' STOP=' + $l.Stop + ' LEVEL=' + $l.Level); Write-Output (Format-ClimbVerdict -Create $null -Journey $null -LevelUp $l -Minutes 5); "
            + "$bad = Get-ClimbLevelUpVerdict -ExitCode 1 -Text $text; Write-Output ('BADOK=' + $bad.Ok)");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("OK=True STOP=level LEVEL=126", result.Output, StringComparison.Ordinal);
        Assert.Contains("[climb] verdict level_start=n/a level_end=126 rung=armory", result.Output, StringComparison.Ordinal);
        Assert.Contains("BADOK=False", result.Output, StringComparison.Ordinal); // a nonzero game exit is still a failure
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-TargetLevel", "126");
        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("--autopilot-level=126", plan.Output, StringComparison.Ordinal);
    }

    /// <summary>The weapon a climber can be asked to finish is the one its ladder makes, by the game's own rule. The other's word is refused by name before anything is started, from the switch and from the settings file it plays by.</summary>
    [Fact]
    public void Finish_takes_the_weapon_of_the_climbers_own_ladder_and_refuses_the_others_by_name()
    {
        var rows = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; $file = @{{ Path = 'the.ini'; Settings = @{{}} }}; " + """
            foreach ($who in Get-ClimbClimber) {
                foreach ($word in 'none', 'all', 'villa,turn-ins', 'wand', 'sword') {
                    $file.Settings['finish'] = $word
                    "$($who.Name)|$($who.PlaysAs)|$word|$(Get-ClimbFinishRefusal -Who $who -Finish $word)|$(Get-ClimbFinishRefusal -Who $who -File $file)"
                }
            }
            """);
        Assert.Equal(0, rows.ExitCode);
        var read = Lines(rows.Output).Select(l => l.Split('|')).ToList();
        Assert.Equal(15, read.Count);
        foreach (var row in read)
        {
            var own = FinishRule.Name(FinishRule.WeaponOf(CharacterRole.Of(AutopilotSettingsFile.Parse($"[Settings]\nplays_as = {row[1]}\n", null).Settings.PlaysAs)));
            var refused = row[2] is "wand" or "sword" && row[2] != own;
            var whose = row[1] == "fighter" ? "his" : "her";
            var why = $"the Atlan {row[2]} is not {row[0]}'s to finish: {whose} ladder makes the Atlan {own}, and the word for it is {own}";
            Assert.Equal(refused ? $"-Finish {row[2]}: {why}" : string.Empty, row[3]);
            Assert.Equal(refused ? $"finish = {row[2]} in the.ini: {why}" : string.Empty, row[4]);
        }

        (int ExitCode, string Output) Plan(params string[] switches) => Pwsh(["-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-System", "pc", .. switches]);
        var sword = Plan("-Climber", "Hazzard", "-OneWindow", "-Recreate", "-Finish", "sword,villa");
        Assert.Equal(0, sword.ExitCode);
        Assert.Contains("--autopilot-finish=sword,villa", sword.Output, StringComparison.Ordinal);
        foreach (var (climber, word) in new[] { ("Hazzard", "villa,wand"), ("Winnie", "sword") })
        {
            var refused = Plan("-Climber", climber, "-OneWindow", "-Finish", word);
            Assert.Equal(1, refused.ExitCode);
            Assert.Contains($"[climb] REFUSED: -Finish {word}: the Atlan ", refused.Output, StringComparison.Ordinal);
            Assert.DoesNotContain("--account", refused.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Finish_passes_the_end_goals_to_the_level_up_job_and_the_default_passes_none()
    {
        var plain = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-TargetLevel", "80");
        Assert.Equal(0, plain.ExitCode);
        Assert.DoesNotContain("--autopilot-finish", plain.Output, StringComparison.Ordinal);

        var finish = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-TargetLevel", "80", "-Finish", "wand,villa,turn-ins");
        Assert.Equal(0, finish.ExitCode);
        Assert.Contains("--autopilot-level=80 --max-fps=60 --mute --fight-loot=on --autopilot-finish=wand,villa,turn-ins\"", finish.Output, StringComparison.Ordinal);
        Assert.Contains("[climb] finish: wand,villa,turn-ins ", finish.Output, StringComparison.Ordinal);

        Assert.NotEqual(0, Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Finish", "house").ExitCode);
        var twice = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-Finish", "wand,wand");
        Assert.Equal(1, twice.ExitCode);
        Assert.Contains("[climb] REFUSED: -Finish wand,wand names a goal twice", twice.Output, StringComparison.Ordinal);
        var den = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-DenRun", "-Finish", "all");
        Assert.Equal(1, den.ExitCode);
        Assert.Contains("[climb] REFUSED: -Finish is the level up job's own loop", den.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// -GameOption appends any other game option to the level up job's game arguments, in the order given; the check is tools/lib/GameOption.psm1's, the one tools/dora.ps1 uses
    /// (DoraScriptTests holds its other refusals).
    /// </summary>
    [Theory]
    [InlineData("--walk-group=report", 0, "--autopilot-level=10 --max-fps=60 --mute --fight-loot=on --walk-group=report\"")]
    [InlineData("--walk-group=report,--autopilot-town-sale=report", 0, "--fight-loot=on --walk-group=report --autopilot-town-sale=report\"")]
    [InlineData("--no-such-option=on", 1, "[climb] REFUSED: -GameOption --no-such-option is not an option the game registers")]
    [InlineData("--autopilot-finish=wand", 1, "[climb] REFUSED: -GameOption --autopilot-finish: the launcher sets it itself; give -Finish")]
    [InlineData("--mute=on", 1, "[climb] REFUSED: -GameOption --mute: the launcher sets it itself, by the level up job's rules")]
    public void Game_options_join_the_level_up_job_and_a_bad_one_is_refused_by_name(string given, int exitCode, string expected)
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-GameOption", given);

        Assert.Equal(exitCode, plan.ExitCode);
        Assert.Contains(expected, plan.Output, StringComparison.Ordinal);
        Assert.Equal(exitCode == 0, plan.Output.Contains("-PlanOnly: nothing was started", StringComparison.Ordinal));
    }

    [Fact]
    public void The_options_the_third_step_passes_are_registered()
    {
        var catalog = string.Concat(Directory.GetFiles(RepositoryFiles.PathOf("src", "Lifestone.Client", "Options"), "OptionCatalog*.cs").Select(File.ReadAllText));
        foreach (var option in new[] { "--autopilot-job", "--autopilot-start", "--autopilot-minutes", "--autopilot-level", "--max-fps", "--mute", "--autopilot-ladder-quests", "--autopilot-buff-bot", "--autopilot-finish" })
        {
            Assert.Contains($"new(\"{option}\"", catalog, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A climber's settings file: the template named after her (Qwinnie's the sprint's, Winnie's the first file of a climber) is copied into her user data when she has none, a file she has is kept on a resumed run, and a
    /// climber with no template of her own is left to the game; -PlanOnly says what it would write and writes nothing. The user data is the climb's isolated folder on each system, as Dora's slot is read.
    /// </summary>
    [Fact]
    public void A_climbers_settings_file_is_written_from_the_template_named_after_her_only_when_she_has_none()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lifestone-climb-settings-" + Guid.NewGuid().ToString("N"));
        var template = RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini");
        var winnieTemplate = RepositoryFiles.PathOf("tools", "templates", "Autopilot-Winnie.ini");
        var none = Path.Combine(dir, "no-such-template.ini");
        try
        {
            var result = Pwsh(
                "-Command",
                $"Import-Module '{Module}' -Force; "
                + $"Write-Output ('PLAN=' + (Set-ClimbSettingsFile -UserData '{dir}' -Climber Qwinnie -Template '{template}' -PlanOnly)); "
                + $"Write-Output ('PLANNED=' + (Test-Path '{dir}')); "
                + $"Write-Output ('FIRST=' + (Set-ClimbSettingsFile -UserData '{dir}' -Climber Qwinnie -Template '{template}')); "
                + $"Set-Content -LiteralPath (Join-Path '{dir}' 'Autopilot-Qwinnie.ini') -Value 'hers'; "
                + $"Write-Output ('AGAIN=' + (Set-ClimbSettingsFile -UserData '{dir}' -Climber Qwinnie -Template '{template}')); "
                + $"Write-Output ('KEPT=' + (Get-Content -LiteralPath (Join-Path '{dir}' 'Autopilot-Qwinnie.ini') -Raw).Trim()); "
                + $"Write-Output ('WINNIE=' + (Set-ClimbSettingsFile -UserData '{dir}' -Climber Winnie -Template '{winnieTemplate}')); "
                + $"Write-Output ('OTHER=' + (Set-ClimbSettingsFile -UserData '{dir}' -Climber Mary -Template '{none}')); "
                + "Write-Output ('WIN=' + (Get-ClimbUserDataFolder -RepoRoot 'R' -Platform windows)); "
                + "Write-Output ('MAC=' + (Get-ClimbUserDataFolder -RepoRoot 'R' -Platform macos))");

            Assert.Equal(0, result.ExitCode);
            Assert.Contains("PLAN=settings file: would write", result.Output, StringComparison.Ordinal);
            Assert.Contains("PLANNED=False", result.Output, StringComparison.Ordinal);
            Assert.Contains("FIRST=settings file: written:", result.Output, StringComparison.Ordinal);
            Assert.Contains("AGAIN=settings file: kept:", result.Output, StringComparison.Ordinal);
            Assert.Contains("KEPT=hers", result.Output, StringComparison.Ordinal);
            Assert.Contains("WINNIE=settings file: written:", result.Output, StringComparison.Ordinal);
            Assert.Equal(File.ReadAllText(winnieTemplate), File.ReadAllText(Path.Combine(dir, "Autopilot-Winnie.ini"))); // a climber's first file: plays_as = climber, the traditional mage's creation
            Assert.Contains("OTHER=settings file: not-hers:", result.Output, StringComparison.Ordinal);
            Assert.False(File.Exists(Path.Combine(dir, "Autopilot-Mary.ini")));
            Assert.Contains("WIN=" + Path.Combine("R", "cache", "godot", "roaming", "Godot", "app_userdata", "Lifestone"), result.Output, StringComparison.Ordinal);
            Assert.Contains("MAC=" + Path.Combine("R", "cache", "godot", "home", "Library", "Application Support", "Godot", "app_userdata", "Lifestone"), result.Output, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// <summary>
    /// A fresh run re-creates her, so her file becomes the template's: a file that is not the template's is renamed aside (kept, never deleted) and the template copied in its place, and -PlanOnly names the rename and
    /// touches nothing. A file that already says what the template says is left as it is, so a run after a run sets nothing aside.
    /// </summary>
    [Fact]
    public void A_fresh_run_sets_her_old_settings_file_aside_and_copies_the_template()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lifestone-climb-fresh-" + Guid.NewGuid().ToString("N"));
        var template = RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini");
        var file = Path.Combine(dir, "Autopilot-Qwinnie.ini");
        var call = $"Import-Module '{Module}' -Force; Write-Output (Set-ClimbSettingsFile -UserData '{dir}' -Climber Qwinnie -Template '{template}' -Fresh";
        string[] Aside() => Directory.GetFiles(dir, "Autopilot-Qwinnie.ini.before-*Z");
        try
        {
            Directory.CreateDirectory(dir);
            var text = File.ReadAllText(template);
            var old = text.Replace("walk_group = report", "walk_group = off", StringComparison.Ordinal);
            Assert.NotEqual(text, old);
            File.WriteAllText(file, old);

            var plan = Pwsh("-Command", call + " -PlanOnly)");
            Assert.Equal(0, plan.ExitCode);
            Assert.Contains("settings file: would rename", plan.Output, StringComparison.Ordinal);
            Assert.Contains("walk_group = off (template: report)", plan.Output, StringComparison.Ordinal);
            Assert.Equal(old, File.ReadAllText(file));
            Assert.Empty(Aside());

            var fresh = Pwsh("-Command", call + ")");
            Assert.Equal(0, fresh.ExitCode);
            Assert.Contains("settings file: replaced:", fresh.Output, StringComparison.Ordinal);
            Assert.Equal(text, File.ReadAllText(file));
            var aside = Assert.Single(Aside());
            Assert.Equal(old, File.ReadAllText(aside));
            Assert.Contains(Path.GetFileName(aside), fresh.Output, StringComparison.Ordinal);

            var again = Pwsh("-Command", call + ")");
            Assert.Equal(0, again.ExitCode);
            Assert.Contains("it says what the template says", again.Output, StringComparison.Ordinal);
            Assert.Single(Aside());
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    /// <summary>
    /// On a resumed run a kept settings file is not rewritten, but its line says how its [Settings] differ from the template: a changed value, a template key it lacks and a key the template does not have; a file equal to the
    /// template says so.
    /// </summary>
    [Fact]
    public void A_kept_settings_file_says_how_it_differs_from_the_template()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lifestone-climb-kept-" + Guid.NewGuid().ToString("N"));
        var template = RepositoryFiles.PathOf("tools", "templates", "Autopilot-Qwinnie.ini");
        var file = Path.Combine(dir, "Autopilot-Qwinnie.ini");
        var call = $"Import-Module '{Module}' -Force; Write-Output (Set-ClimbSettingsFile -UserData '{dir}' -Climber Qwinnie -Template '{template}')";
        try
        {
            Directory.CreateDirectory(dir);
            var text = File.ReadAllText(template);
            File.WriteAllText(file, text);
            var same = Pwsh("-Command", call);
            Assert.Equal(0, same.ExitCode);
            Assert.Contains("settings file: kept:", same.Output, StringComparison.Ordinal);
            Assert.Contains("it says what the template says", same.Output, StringComparison.Ordinal);

            var edited = System.Text.RegularExpressions.Regex.Replace(text, @"^daily_quests = on\r?\n", "", System.Text.RegularExpressions.RegexOptions.Multiline)
                .Replace("walk_group = report", "walk_group = off", StringComparison.Ordinal)
                .Replace("[Settings]", "[Settings]\nretired_key = on", StringComparison.Ordinal)
                .Replace("tusker-holding = command", "tusker-holding = 50-126", StringComparison.Ordinal)
                .Replace("nen-ai-pet-drudge = off", "nen-ai-pet-drudge = auto", StringComparison.Ordinal);
            Assert.NotEqual(text, edited);
            File.WriteAllText(file, edited);
            var differs = Pwsh("-Command", call);
            Assert.Equal(0, differs.ExitCode);
            Assert.Contains("walk_group = off (template: report)", differs.Output, StringComparison.Ordinal);
            Assert.Contains("1 template key(s) missing: daily_quests", differs.Output, StringComparison.Ordinal);
            Assert.Contains("1 key(s) the template does not have: retired_key", differs.Output, StringComparison.Ordinal);
            Assert.Contains("[grounds] tusker-holding = 50-126 (template: command)", differs.Output, StringComparison.Ordinal); // a ground and a quest differ outside [Settings]
            Assert.Contains("[quests] nen-ai-pet-drudge = auto (template: off)", differs.Output, StringComparison.Ordinal);
            Assert.Equal(edited, File.ReadAllText(file)); // read only: the file is as she left it
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Step_three_is_refused_unless_the_two_earlier_lines_read_zero_and_the_sum_follows_the_logs()
    {
        var result = Pwsh(
            "-Command",
            $"Import-Module '{Module}' -Force; "
            + "$c = Get-ClimbCreateVerdict -ExitCode 0 -Text \"x`n2026-11-01T00:00:00Z INFO [climber] verdict fresh=recreated purged=1 granted=0 template=ok level=1`nheadless done scenario=climber-create ok=1 corrections=0\"; "
            + "$j = Get-ClimbJourneyVerdict -ExitCode 0 -Text \"journey done ok=true name=climber stations=2/2`njourney climber cheat_free=yes level=4 granted=0 place=0 recovery_place=0 stop=none\"; "
            + "Write-Output ('GATE=' + (Test-ClimbMayLevelUp -Create $c -Journey $j).Allowed); "
            + "$bad = Get-ClimbJourneyVerdict -ExitCode 0 -Text \"journey done ok=true name=climber`njourney climber cheat_free=no level=4 granted=1 place=0 recovery_place=2 stop=none\"; "
            + "$g = Test-ClimbMayLevelUp -Create $c -Journey $bad; Write-Output ('BAD=' + $g.Allowed + ' ' + $g.Why); "
            + "Write-Output ('UNREAD=' + (Test-ClimbMayLevelUp -Create $c -Journey (Get-ClimbJourneyVerdict -ExitCode 0 -Text \"journey done ok=true`njourney climber cheat_free=yes level=4\")).Allowed); "
            + "$l = Get-ClimbLevelUpVerdict -ExitCode 0 -Text \"[ladder] at=cycle n=1 level=5 rung=holtburg-outskirts kills=3`n[ladder] at=done n=2 level=7 rung=holtburg-outskirts kills=9`nautopilot done ok=yes cycles=2 stop=level kills=9 xp=1 deaths=1 trips=0 granted=0 places=0\"; "
            + "Write-Output (Format-ClimbVerdict -Create $c -Journey $j -LevelUp $l -Minutes 61.26); "
            + "Write-Output (Format-ClimbVerdict -Create $null -Journey $null -LevelUp $l -Minutes 5); "
            + "Write-Output ('RC=' + (Get-ClimbLevelUpVerdict -ExitCode 0 -Text \"autopilot travel: check after the rung change: present in a`nx`nautopilot travel: check after the rung change: present in b\").RungChanges)");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("GATE=True", result.Output, StringComparison.Ordinal);
        Assert.Contains("BAD=False step 2 read granted=1, not 0; step 2 read recovery_place=2, not 0; step 2 read cheat_free=no, not yes", result.Output, StringComparison.Ordinal);
        Assert.Contains("UNREAD=False", result.Output, StringComparison.Ordinal);
        Assert.Contains("[climb] verdict level_start=4 level_end=7 rung=holtburg-outskirts kills=9 deaths=1 granted=0 place=0 recovery_place=0 minutes=61.3", result.Output, StringComparison.Ordinal);
        Assert.Contains("[climb] verdict level_start=n/a level_end=7 rung=holtburg-outskirts kills=9 deaths=1 granted=0 place=0 recovery_place=0 minutes=5 skipped=create,journey", result.Output, StringComparison.Ordinal);
        Assert.Contains("skipped=create,journey rung_changes=0", result.Output, StringComparison.Ordinal); // M6 7 AC: counted from the log, report-only; no change in this log
        Assert.Contains("RC=2", result.Output, StringComparison.Ordinal); // two arrivals after a rung change
    }

    [Fact]
    public void M6_onscreen_start_one_window_prints_one_process_with_the_climber_start_and_the_level_up_arguments()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-OneWindow", "-Climber", "Qwinnie", "-Minutes", "90", "-TargetLevel", "80", "-System", "pc");

        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("[climb] one window: pwsh -NoProfile -File tools/play.ps1 -Account qwinnie -Offscreen -IsolateUserData -KeepServer -NoBuild -TimeoutSeconds 8700 -OnScreen -Resolution 1920x1080 ", plan.Output, StringComparison.Ordinal); // the level up job's 6300 s and -HeadlessTimeoutSeconds' 2400; her template's pc_window
        Assert.Contains("\"-GameArgs:--login-check=climber-start --video-pace=1.8 --autopilot-job=level-up --autopilot-start --autopilot-minutes=90 --autopilot-level=80 --max-fps=60 --mute --autopilot-climber=Qwinnie --autopilot-steer-dir=cache/avatar/qwinnie --autopilot-steer-observe --autopilot-stop-file=cache/avatar/qwinnie/stop --ui-scale=1 --autopilot-grounds-dir=", plan.Output, StringComparison.Ordinal);
        Assert.Contains(Path.Combine("cache", "auto-ground", "ready", "Qwinnie") + " --autopilot-stats-dir=", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("-Character Qwinnie", plan.Output, StringComparison.Ordinal); // the climber is created in the window
        Assert.DoesNotContain("[climb] step 1 create:", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("--climber-start-wait-file", plan.Output, StringComparison.Ordinal); // no recording: nothing to wait for
        Assert.Contains("climber start: gate level_up=allowed", plan.Output, StringComparison.Ordinal);

        // Qwinnie's quests are her settings file's (the owner, 2026-12-02): a quest option for her is refused by name, so it cannot override the file.
        var refused = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-OneWindow", "-Climber", "Qwinnie", "-NoQuests", "-TargetLevel", "80");
        Assert.Equal(1, refused.ExitCode);
        Assert.Contains("[climb] REFUSED: Qwinnie's quests are her settings file's [Quests]", refused.Output, StringComparison.Ordinal);

        var recorded = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-OneWindow", "-Climber", "Qwinnie", "-Record", "-RecordDir", Path.Combine(Path.GetTempPath(), "lifestone-climb-onewindow-plan"), "-CreationPace", "2.5");
        Assert.Equal(0, recorded.ExitCode);
        Assert.Contains("--login-check=climber-start --video-pace=2.5 --climber-start-wait-file=cache/m6/climb/", recorded.Output, StringComparison.Ordinal);
        Assert.Contains("/record-go --autopilot-job=level-up ", recorded.Output, StringComparison.Ordinal);
        Assert.Contains("--video-cantrip-look\"", recorded.Output, StringComparison.Ordinal); // the hero cut's screen reaches the one process
        Assert.Contains("the one window from the character screen on", recorded.Output, StringComparison.Ordinal);

        var skip = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-OneWindow", "-SkipCreate");
        Assert.Equal(1, skip.ExitCode);
        Assert.Contains("[climb] REFUSED: -OneWindow is the whole run", skip.Output, StringComparison.Ordinal);

        var pace = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-CreationPace", "2");
        Assert.Equal(1, pace.ExitCode);
        Assert.Contains("[climb] REFUSED: -CreationPace is read only with -OneWindow", pace.Output, StringComparison.Ordinal);

        var threeSteps = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly");
        Assert.Equal(0, threeSteps.ExitCode);
        Assert.DoesNotContain("climber-start", threeSteps.Output, StringComparison.Ordinal); // the three-step path is unchanged without the switch
    }

    [Fact]
    public void M6_onscreen_start_reads_the_one_logs_first_creation_and_journey_lines_and_the_games_gate()
    {
        var result = Pwsh(
            "-Command",
            $"Import-Module '{Module}' -Force; "
            + "$t = \"x INFO  [climber] verdict fresh=recreated purged=1 granted=0 template=ok level=1`nx INFO  [climber] climber start: creation done ok=true fresh=recreated purged=1 granted=0 template=ok level=1`n"
            + "x INFO  [logincheck] journey done ok=true name=qwinnie stations=2/2`nx INFO  [logincheck] journey climber cheat_free=yes level=6 granted=0 place=0 recovery_place=0 stop=none`n"
            + "x INFO  [climber] climber start: gate level_up=allowed creation=[fresh=recreated] journey=[cheat_free=yes]`n"
            + "x journey done ok=false name=later`nx journey climber cheat_free=no level=30 granted=3 place=0 recovery_place=0`n[ladder] at=done n=2 level=7 rung=r kills=9`nautopilot done ok=yes stop=level kills=9 deaths=0 granted=0 places=0\"; "
            + "$c = Get-ClimbCreateVerdict -Text $t -ExitCode 1 -OneWindow; $j = Get-ClimbJourneyVerdict -Text $t -ExitCode 1 -OneWindow; $g = Get-ClimbGameGate -Text $t; "
            + "Write-Output ('CREATE=' + $c.Ok + ' ' + $c.Granted + ' ' + $c.Level); Write-Output ('JOURNEY=' + $j.Ok + ' ' + $j.CheatFree + ' ' + $j.Granted + ' ' + $j.Level); "
            + "Write-Output ('GATE=' + $g.Word + ' SCRIPT=' + (Test-ClimbMayLevelUp -Create $c -Journey $j).Allowed); "
            + "$bad = Get-ClimbCreateVerdict -Text \"[climber] climber start: creation done ok=false why=x\" -ExitCode 0 -OneWindow; Write-Output ('BAD=' + $bad.Ok + ' ' + $bad.Why); "
            + "Write-Output ('NOGATE=[' + (Get-ClimbGameGate -Text 'nothing').Word + ']')");

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("CREATE=True 0 1", result.Output, StringComparison.Ordinal); // the run's own done line; the exit code is the whole process's, not read here
        Assert.Contains("JOURNEY=True yes 0 6", result.Output, StringComparison.Ordinal); // the FIRST journey lines: the start-up journey's, not anything later in the same log
        Assert.Contains("GATE=allowed SCRIPT=True", result.Output, StringComparison.Ordinal);
        Assert.Contains("BAD=False the creation done line is not ok=true; no '[climber] verdict' line", result.Output, StringComparison.Ordinal);
        Assert.Contains("NOGATE=[]", result.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A climber's settings file decides her run's switches and window (docs/session.md section 220, "Read at the start"): with the file read, the level up job gets no --autopilot-level, --autopilot-minutes or
    /// --fight-loot, and its window and --ui-scale are the file's for the system given by parameter; a launcher switch given wins and is noted; with no file, the command line is as before.
    /// </summary>
    [Fact]
    public void The_settings_file_decides_the_switches_and_the_window_by_the_system_given()
    {
        var folder = Directory.CreateTempSubdirectory("lifestone-climb-settings-").FullName;
        try
        {
            var file = Path.Combine(folder, "Autopilot-Qwinnie.ini");
            File.WriteAllText(file, "[Settings]\ngates = check\nstop_at_level = none\nstop_after_minutes = 90 ; a comment\nloot = on\nbuff_bot = off\npick = file\n[Grounds]\ntusker-armory = 50-126\n[Display]\npc_window = 2560X1440\nmac_window = fullscreen\npc_ui_scale = 1\nmac_ui_scale = 2\ngraphics = high\n");
            string Plan(string extra) => Pwsh("-Command",
                $"Import-Module '{Module}' -Force -DisableNameChecking; Import-Module '{SettingsModule}' -Force -DisableNameChecking; $f = Read-AutopilotSettingsFile -Path '{file}'; " +
                $"$c = Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 100 -Climber Qwinnie -File $f {extra}; ($c.LevelUp -join ' '); 'CREATE ' + ($c.Create -join ' '); $c.Notes | ForEach-Object {{ 'NOTE ' + $_ }}").Output;

            var pc = Plan("-System pc");
            Assert.Contains("-TimeoutSeconds 100 -Resolution 2560x1440 -GameArgs:--autopilot-job=level-up --autopilot-start --max-fps=60 --mute --autopilot-climber=Qwinnie --ui-scale=1", pc, StringComparison.Ordinal);
            Assert.DoesNotContain("--autopilot-level", pc, StringComparison.Ordinal);
            Assert.DoesNotContain("--autopilot-minutes", pc, StringComparison.Ordinal);
            Assert.DoesNotContain("--fight-loot", pc, StringComparison.Ordinal);
            Assert.DoesNotContain("--autopilot-buff-bot", pc.Split("CREATE")[0], StringComparison.Ordinal); // the job's bot is the file's
            Assert.Contains("CREATE run --disable-build-servers --no-build --project src/Lifestone.Headless -- --scenario=climber-create --account=qwinnie --fresh-character --autopilot-buff-bot=off", pc, StringComparison.Ordinal); // the creation's skill order follows the file's buff_bot
            Assert.DoesNotContain("NOTE", pc, StringComparison.Ordinal);

            var mac = Plan("-System mac");
            Assert.Contains("-TimeoutSeconds 100 -FullScreen -GameArgs:", mac, StringComparison.Ordinal);
            Assert.Contains("--ui-scale=2", mac, StringComparison.Ordinal);

            var given = Plan("-System pc -Given TargetLevel,NoLoot -NoLoot -Resolution 1280x720 -UiScale 3 -Settings Qwinnie-trial");
            Assert.Contains("-Resolution 1280x720 -GameArgs:--autopilot-job=level-up --autopilot-start --settings=Qwinnie-trial --autopilot-level=10 --max-fps=60", given, StringComparison.Ordinal);
            Assert.Contains("--ui-scale=3", given, StringComparison.Ordinal);
            Assert.DoesNotContain("--fight-loot", given, StringComparison.Ordinal); // -NoLoot: the option's own default, off
            Assert.Contains("NOTE -TargetLevel overrides Autopilot-Qwinnie.ini's stop_at_level = none", given, StringComparison.Ordinal);
            Assert.Contains("NOTE -NoLoot overrides Autopilot-Qwinnie.ini's loot = on", given, StringComparison.Ordinal);
            Assert.Contains("NOTE the window: -Resolution 1280x720 overrides Autopilot-Qwinnie.ini's pc_window = 2560x1440", given, StringComparison.Ordinal);
            Assert.Contains("NOTE the UI scale: -UiScale 3 overrides Autopilot-Qwinnie.ini's pc_ui_scale = 1", given, StringComparison.Ordinal);

            // No file: the command line of before.
            var none = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; (Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 100 -Climber Qwinnie -System mac).LevelUp -join ' '").Output;
            Assert.Contains("-TimeoutSeconds 100 -GameArgs:--autopilot-job=level-up --autopilot-start --autopilot-level=10 --max-fps=60 --mute --fight-loot=on --autopilot-climber=Qwinnie", none, StringComparison.Ordinal);
            Assert.DoesNotContain("--ui-scale", none, StringComparison.Ordinal);

            // A value the game would keep out leaves the launcher's own, noted; rule and screen are no UI scale (the owner, 2026-12-02).
            File.WriteAllText(file, "[Display]\npc_window = big\npc_ui_scale = rule\n");
            var bad = Plan("-System pc -SteerRun q");
            Assert.Contains("-Resolution 1920x1080 -GameArgs:", bad, StringComparison.Ordinal);
            Assert.DoesNotContain("--ui-scale", bad, StringComparison.Ordinal);
            Assert.Contains("NOTE the window: Autopilot-Qwinnie.ini's pc_window = big is not WxH", bad, StringComparison.Ordinal);
            Assert.Contains("NOTE the UI scale: Autopilot-Qwinnie.ini's pc_ui_scale = rule is not a whole number 1 to 16", bad, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("windows", "pc")]
    [InlineData("linux", "pc")]
    [InlineData("macos", "mac")]
    public void The_system_s_display_values_are_chosen_by_the_platform_given(string platform, string system)
    {
        var read = Pwsh("-Command", $"Import-Module '{SettingsModule}' -Force -DisableNameChecking; Get-AutopilotSettingsSystem -Platform {platform}");
        Assert.Equal(system, read.Output.Trim());
    }

    /// <summary>Qwinnie's plan reads her template when she has no file yet (the climb writes it first), so the template's switches and window decide; -RungHoldsReport is gone.</summary>
    [Fact]
    public void Qwinnie_s_plan_reads_the_template_and_rung_holds_report_is_gone()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-SkipCreate", "-Climber", "Qwinnie", "-System", "mac");
        Assert.Equal(0, plan.ExitCode);
        Assert.Contains("-FullScreen \"-GameArgs:--autopilot-job=level-up --autopilot-start --max-fps=60 --mute --autopilot-climber=Qwinnie --autopilot-steer-dir=cache/avatar/qwinnie --autopilot-steer-observe --autopilot-stop-file=cache/avatar/qwinnie/stop --ui-scale=2 --autopilot-grounds-dir=", plan.Output, StringComparison.Ordinal);
        Assert.Contains(Path.Combine("cache", "auto-ground", "ready", "Qwinnie") + " --autopilot-stats-dir=", plan.Output, StringComparison.Ordinal);
        Assert.Contains("loot=the settings file (on)", plan.Output, StringComparison.Ordinal);
        var gone = Pwsh("-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly", "-RungHoldsReport");
        Assert.NotEqual(0, gone.ExitCode);
    }

    [Fact]
    public void Discovery_requests_only_allowed_generated_maps_and_preserves_the_first_declaration()
    {
        var read = Pwsh("-Command", $"Import-Module '{SettingsModule}' -Force -DisableNameChecking; " + """
            $ErrorActionPreference = 'Stop'
            $file = New-TemporaryFile
            try {
                @('[Grounds]', 'auto-first-00ff = 5-12 ; ok', 'auto-next-1234 = auto',
                  'auto-manual-0001 = command', 'auto-denied-0002 = never', 'auto-denied-0002 = auto',
                  'auto-backwards-0123 = 40-3', 'auto-../outside-1234 = auto', 'tusker-cave = auto',
                  '[Quests]', 'auto-quest-0003 = auto') | Set-Content $file.FullName
                Get-AutopilotGeneratedGround -File (Read-AutopilotSettingsFile -Path $file.FullName)
            } finally { Remove-Item -LiteralPath $file.FullName }
            """);
        Assert.Equal(0, read.ExitCode);
        Assert.Equal(["auto-first-00ff", "auto-next-1234"], read.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
    }

    private static IReadOnlyList<string> Lines(string output) => output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static int At(string script, string text)
    {
        var at = script.IndexOf(text, StringComparison.Ordinal);
        Assert.True(at >= 0, "not in the script: " + text);
        return at;
    }

    private static readonly string SettingsModule = RepositoryFiles.PathOf("tools", "lib", "AutopilotSettings.psm1");

    [Fact]
    public void Daily_discovery_reads_the_quest_without_enabling_ordinary_hunts()
    {
        var read = Pwsh("-Command", $"Import-Module '{SettingsModule}' -Force -DisableNameChecking; " + """
            $ErrorActionPreference = 'Stop'
            $file = Read-AutopilotSettingsFile 'missing.ini'
            $key = 'auto-malignant-tabernacle-536c'
            $file.Settings.daily_quests = 'on'
            $file.Quests['zahir-elemental-kill-task'] = '77-126'
            $file.Grounds[$key] = 'command'
            Get-AutopilotGeneratedGround -File $file
            $file.Grounds[$key]
            $file.Grounds[$key] = 'never'
            Get-AutopilotGeneratedGround -File $file
            $file.Grounds[$key] = 'command'
            $file.Settings.daily_quests = 'off'
            Get-AutopilotGeneratedGround -File $file
            $file.Settings.daily_quests = 'on'
            $file.Quests['zahir-elemental-kill-task'] = 'off'
            Get-AutopilotGeneratedGround -File $file
            """);
        Assert.Equal(0, read.ExitCode);
        Assert.Equal(["auto-malignant-tabernacle-536c", "command"], read.Output.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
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
