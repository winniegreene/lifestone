using System.ComponentModel;
using System.Diagnostics;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/sprint.ps1, the one-command sprint for a machine of your own, and its pure parts in tools/lib/Sprint.psm1. Tried with -PlanOnly and by calling the
/// module; no backend, no game, no login. What it cannot prove (a run on a Mac) is in docs/macos.md.
/// </summary>
public sealed class SprintScriptTests
{
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "Sprint.psm1");

    [Fact]
    public void The_plan_for_a_mac_lists_the_eight_steps_in_order_with_the_climb_under_caffeinate_and_starts_nothing()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-sprint-plan-" + Guid.NewGuid().ToString("N"));
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "sprint.ps1"), "-PlanOnly", "-Platform", "macos", "-OutDir", folder);

        Assert.Equal(0, plan.ExitCode);
        var order = new[] { "1/8 check", "2/8 server setup", "3/8 accounts", "4/8 build", "5/8 server", "6/8 koji kit", "7/8 koji run", "8/8 climb" };
        var at = -1;
        foreach (var step in order)
        {
            var next = plan.Output.IndexOf(step, StringComparison.Ordinal);
            Assert.True(next > at, $"{step} is missing or out of order");
            at = next;
        }

        foreach (var wanted in new[]
        {
            "setup-server.ps1 -AddAccount qwinnie", "setup-server.ps1 -AddAccount buffbot", "dotnet build Lifestone.slnx --disable-build-servers",
            "--scenario=bot-create --account=buffbot", "--scenario=bot-run --account=buffbot", "caffeinate -dimsu pwsh", "-Climber Qwinnie -OneWindow -NoBuild",
            "-TargetLevel 80 -Finish wand,villa -SteerRun fresh", "-NoDisplayHold", "-PlanOnly: nothing was started",
        })
        {
            Assert.Contains(wanted, plan.Output, StringComparison.Ordinal);
        }

        // The settings file decides how she plays, and the recording is Windows-only: no game option, no hold, no grounds folder, no video.
        foreach (var absent in new[] { "-GameOption", "-HoldGrounds", "-GroundsDir", "-Record", "-SkipCreate", "REFUSED" })
        {
            Assert.DoesNotContain(absent, plan.Output, StringComparison.Ordinal);
        }

        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public void The_plan_for_windows_holds_the_display_itself_and_does_not_use_caffeinate()
    {
        var plan = Pwsh("-File", RepositoryFiles.PathOf("tools", "sprint.ps1"), "-PlanOnly", "-Platform", "windows", "-TargetLevel", "40");

        Assert.Equal(0, plan.ExitCode);
        Assert.DoesNotContain("caffeinate", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("-NoDisplayHold", plan.Output, StringComparison.Ordinal);
        Assert.Contains("-TargetLevel 40 -Finish wand,villa", plan.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("MariaDB", plan.Output, StringComparison.Ordinal); // Windows unpacks its own
    }

    [Fact]
    public void The_arguments_the_sprint_gives_the_climb_are_ones_climb_accepts()
    {
        var folder = Path.Combine(Path.GetTempPath(), "lifestone-sprint-climb-" + Guid.NewGuid().ToString("N"));
        foreach (var platform in new[] { "macos", "windows" })
        {
            var arguments = Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-SprintClimbArguments -Platform {platform} -TargetLevel 126 -OutDir '{folder}' | ForEach-Object {{ $_ }}")
                .Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.Equal(new[] { "-NoProfile", "-File", "tools/climb.ps1" }, arguments.Take(3));

            Assert.Contains("-RequireM6", arguments);
            Assert.Contains("-NoOrders", arguments);
            Assert.Contains("126", arguments);
            var climb = Pwsh(new[] { "-File", RepositoryFiles.PathOf("tools", "climb.ps1"), "-PlanOnly" }.Concat(arguments.Skip(3)).ToArray());
            Assert.Equal(0, climb.ExitCode);
            Assert.DoesNotContain("REFUSED", climb.Output, StringComparison.Ordinal);
            Assert.Contains("one window", climb.Output, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void The_check_names_each_missing_dat_with_how_to_get_it_and_passes_when_they_are_there()
    {
        var empty = Directory.CreateTempSubdirectory("lifestone-sprint-empty-").FullName;
        var full = Directory.CreateTempSubdirectory("lifestone-sprint-full-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(full, "Lifestone.slnx"), "<Solution />");
            Directory.CreateDirectory(Path.Combine(full, "client"));
            foreach (var dat in new[] { "client_portal.dat", "client_cell_1.dat", "client_local_English.dat", "client_highres.dat" })
            {
                File.WriteAllBytes(Path.Combine(full, "client", dat), []);
            }

            string Read(string root) => Pwsh("-Command", $"Import-Module '{Module}' -Force -DisableNameChecking; Get-SprintPreflight -RepoRoot '{root}' -Platform windows | Where-Object {{ $_.Name -like 'client_*' }} | ForEach-Object {{ '{{0}}|{{1}}|{{2}}' -f $_.Name, $_.Ok, $_.Fix }}").Output;

            var missing = Read(empty);
            Assert.Contains("client_portal.dat|False|Copy client_portal.dat from your own Asheron's Call folder", missing, StringComparison.Ordinal);
            Assert.Contains("client_cell_1.dat|False|", missing, StringComparison.Ordinal);
            Assert.Contains("client_local_English.dat|False|", missing, StringComparison.Ordinal);
            Assert.Contains("client_highres.dat (recommended)|True|Copy client_highres.dat", missing, StringComparison.Ordinal); // advice, not a stop

            var present = Read(full);
            Assert.DoesNotContain("False", present, StringComparison.Ordinal);
            Assert.Equal(3, present.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length); // the three required dats, each with no advice
        }
        finally
        {
            Directory.Delete(empty, true);
            Directory.Delete(full, true);
        }
    }

    [Fact]
    public void Koji_s_desk_is_read_in_one_place_for_the_reset_and_the_sprint()
    {
        var desk = File.ReadAllText(RepositoryFiles.PathOf("tools", "lib", "KojiDesk.psm1"));
        Assert.Contains("desk.open", desk, StringComparison.Ordinal);
        foreach (var script in new[] { "koji-reset.ps1", "sprint.ps1" })
        {
            var text = File.ReadAllText(RepositoryFiles.PathOf("tools", script));
            Assert.DoesNotContain("desk.open", text, StringComparison.Ordinal);
            Assert.Contains("KojiDesk.psm1", text, StringComparison.Ordinal);
        }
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
                continue;
            }
        }

        throw new InvalidOperationException("Neither pwsh nor powershell is on PATH.");
    }
}
