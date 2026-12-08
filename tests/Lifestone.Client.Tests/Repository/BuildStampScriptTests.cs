using System.ComponentModel;
using System.Diagnostics;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/lib/BuildStamp.psm1, the check a launch with -NoBuild makes before it runs a build in place (docs/development.md, "The build stamp"). The assemblies this project references were built from
/// the working tree by this test run, so their embedded stamps are the real build's; nothing is built or started here.
/// </summary>
public sealed class BuildStampScriptTests : IDisposable
{
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "BuildStamp.psm1");
    private static readonly string Bin = AppContext.BaseDirectory.TrimEnd('\\', '/');
    private readonly string _folder = Directory.CreateTempSubdirectory("lifestone-stamp-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>The working tree's stamp, read from each project's includes and the SDK's defaults, is the one MSBuild embedded: the build in this test's folder matches its checkout.</summary>
    [Fact]
    public void The_built_client_data_and_net_match_their_working_tree()
    {
        var run = Check(RepositoryFiles.Root, "Lifestone.Client,Lifestone.Data,Lifestone.Net");

        Assert.Contains("OK True", run, StringComparison.Ordinal);
        Assert.Contains("LINE the build build=", run, StringComparison.Ordinal);
        Assert.Contains("matches the checkout", run, StringComparison.Ordinal);
    }

    /// <summary>
    /// A copy of Lifestone.Net's sources against its real build: as built it passes; a changed project file and a new source are each refused by name, with the two stamps and the command that
    /// builds it; a missing assembly and one built with no stamp are refused too.
    /// </summary>
    [Fact]
    public void A_stale_build_is_refused_by_name_and_a_matching_one_passes()
    {
        var project = Path.Combine(_folder, "src", "Lifestone.Net");
        CopySources(RepositoryFiles.PathOf("src", "Lifestone.Net"), project);
        File.Copy(RepositoryFiles.PathOf("Directory.Build.props"), Path.Combine(_folder, "Directory.Build.props"));

        var same = Check(_folder, "Lifestone.Net");
        Assert.Contains("OK True", same, StringComparison.Ordinal);
        Assert.Contains("REFUSAL \n", same.Replace("\r\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);

        File.AppendAllText(Path.Combine(project, "Lifestone.Net.csproj"), "<!-- changed -->\n");
        File.WriteAllText(Path.Combine(project, "Added.cs"), "namespace Lifestone.Net;\n");
        var stale = Check(_folder, "Lifestone.Net");
        Assert.Contains("OK False", stale, StringComparison.Ordinal);
        Assert.Matches(@"REFUSAL stale-build: the build in .+ was not built from this checkout: build stamp ([0-9a-f]{12}), checkout (?!\1)[0-9a-f]{12} \(2 files differ: Lifestone\.Net Added\.cs is new; Lifestone\.Net Lifestone\.Net\.csproj changed\); to build it: dotnet build", stale);
        Assert.Matches(@"LINE the build build=[0-9a-f]{12} checkout=[0-9a-f]{12} stale", stale);

        var absent = Pwsh("-Command", $"Import-Module '{Module}' -Force; (Test-LifestoneBuildStamp -RepoRoot '{_folder}' -Folder '{_folder}' -Assemblies Lifestone.Net -Name 'the game').Refusal");
        Assert.Contains("stale-build: the game is not built in", absent.Output, StringComparison.Ordinal);
        Assert.Contains("(no Lifestone.Net.dll)", absent.Output, StringComparison.Ordinal);

        var unstamped = Pwsh("-Command", $"Import-Module '{Module}' -Force; $c = Compare-LifestoneStamp -Built @{{ 'Lifestone.Net' = $null }} -Tree @{{ 'Lifestone.Net' = @{{ 'A.cs' = 'AB' }} }}; 'BUILD ' + $c.Build; $c.Differences");
        Assert.Contains("BUILD none", unstamped.Output, StringComparison.Ordinal);
        Assert.Contains("Lifestone.Net has no source stamp (built before stamps)", unstamped.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// godot.ps1 -Run -NoBuild checks the build in place before it looks for Godot: the stamp line or the stale-build refusal comes first, and a missing Godot then stops it, so nothing is started.
    /// Dora's and the climber's game lines carry -AllowStaleBuild only when it is given.
    /// </summary>
    [Fact]
    public void A_no_build_launch_checks_the_stamp_first_and_the_escape_is_passed_only_when_given()
    {
        var godot = Pwsh("-File", RepositoryFiles.PathOf("tools", "godot.ps1"), "-Run", "-NoBuild", "-GodotExe", Path.Combine(_folder, "no-godot.exe"));
        Assert.Matches(@"\[godot\.ps1\] (REFUSED stale-build: the game|build stamp: the game build=[0-9a-f]{12} matches the checkout)", godot.Output);
        Assert.DoesNotContain("started Godot", godot.Output, StringComparison.Ordinal);

        var dora = RepositoryFiles.PathOf("tools", "lib", "Dora.psm1");
        var climb = RepositoryFiles.PathOf("tools", "lib", "Climb.psm1");
        var lines = Pwsh("-Command",
            $"Import-Module '{dora}' -Force -DisableNameChecking; Import-Module '{climb}' -Force -DisableNameChecking; " +
            "'DORA ' + ((Get-DoraCommands -Level 40 -Hunt tusker-barracks).Game -join ' '); 'DORA-ALLOW ' + ((Get-DoraCommands -Level 40 -Hunt tusker-barracks -AllowStaleBuild).Game -join ' '); " +
            "'CLIMB ' + ((Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 60).LevelUp -join ' '); 'CLIMB-ALLOW ' + ((Get-ClimbCommands -Minutes 0 -TargetLevel 10 -PlayTimeoutSeconds 60 -AllowStaleBuild).LevelUp -join ' ')").Output;
        Assert.Matches(@"DORA [^\n]*-KeepServer -NoBuild -TimeoutSeconds 3600", lines);
        Assert.Matches(@"DORA-ALLOW [^\n]*-KeepServer -NoBuild -AllowStaleBuild -TimeoutSeconds 3600", lines);
        Assert.Matches(@"CLIMB [^\n]*-KeepServer -NoBuild -TimeoutSeconds 60", lines);
        Assert.Matches(@"CLIMB-ALLOW [^\n]*-KeepServer -NoBuild -AllowStaleBuild -TimeoutSeconds 60", lines);
    }

    private static string Check(string repoRoot, string assemblies) => Pwsh("-Command",
        $"Import-Module '{Module}' -Force; $r = Test-LifestoneBuildStamp -RepoRoot '{repoRoot}' -Folder '{Bin}' -Assemblies {assemblies}; 'OK ' + $r.Ok; 'LINE ' + $r.Line; 'REFUSAL ' + $r.Refusal").Output;

    /// <summary>A project's sources as the working tree holds them: everything but bin and obj.</summary>
    private static void CopySources(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            var first = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (first is "bin" or "obj")
            {
                continue;
            }

            var target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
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
                Assert.True(process.WaitForExit(120_000), "PowerShell did not finish within 120 s");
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
