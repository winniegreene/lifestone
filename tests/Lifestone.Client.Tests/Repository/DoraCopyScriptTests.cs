using System.ComponentModel;
using System.Diagnostics;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/lib/DoraCopy.psm1, the launcher's half of Dora as a copy of a climber (docs/session.md section 219, "A copy of a climber"): her settings file from the source's, the sheet's SELECTs and rows,
/// and the check of her saved clones. Called on synthetic rows and text; no backend, no game, no login.
/// </summary>
public sealed class DoraCopyScriptTests : IDisposable
{
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "DoraCopy.psm1");
    private readonly string _folder = Directory.CreateTempSubdirectory("lifestone-dora-copy-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Her_copy_settings_are_the_source_file_with_only_the_window_changed_and_logged()
    {
        var output = Run("""
            $s = New-DoraCopySettings -Text "[Settings]`npick = auto`n`n[Grounds]`ntusker-armory = auto`n`n[Display]`npc_window = 1280x720`nmac_window = fullscreen`n" -Source Qwinnie
            "text<<$($s.Text)>>"
            $s.Changes | ForEach-Object { "change: $_" }
            $t = New-DoraCopySettings -Text "[Grounds]`nx = auto`n"
            "added<<$($t.Text)>>"
            """);

        Assert.Contains(
            Lines("text<<[Settings]", "pick = auto", "", "[Grounds]", "tusker-armory = auto", "", "[Display]", "pc_window = 1920x1080", "mac_window = fullscreen", ">>"),
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            Lines("change: [Display] pc_window = 1280x720 -> 1920x1080 (her runs' window)"),
            output,
            StringComparison.Ordinal);
        Assert.Contains(
            Lines("added<<[Grounds]", "x = auto", "", "[Display]", "pc_window = 1920x1080", ">>"), output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_copied_file_keeps_the_sources_buff_bot_lines_each_logged_and_says_whether_the_bot_is_on()
    {
        var output = Run("""
            $s = New-DoraCopySettings -Text "[Settings]`nbuff_bot = on`ntaper_keep_with_bot = 750`nkoji_portals = on`n" -Source Qwinnie
            "text<<$($s.Text)>>"
            $s.Changes | ForEach-Object { "change: $_" }
            "bot=$($s.BuffBot)"
            "off=$((New-DoraCopySettings -Text "[Settings]`nbuff_bot = off`n").BuffBot)"
            """);

        Assert.Contains(Lines("text<<[Settings]", "buff_bot = on", "taper_keep_with_bot = 750", "koji_portals = on", "", "[Display]", "pc_window = 1920x1080", ">>"), output, StringComparison.Ordinal);
        Assert.Contains(
            Lines(
                "change: [Settings] buff_bot = on kept (the source's buff-bot line: she asks the bot as Qwinnie does, never his bank; the owner, 2026-12-10)",
                "change: [Settings] taper_keep_with_bot = 750 kept (the source's buff-bot line: she asks the bot as Qwinnie does, never his bank; the owner, 2026-12-10)",
                "change: [Settings] koji_portals = on kept (the source's buff-bot line: she asks the bot as Qwinnie does, never his bank; the owner, 2026-12-10)"),
            output,
            StringComparison.Ordinal);
        Assert.DoesNotContain("[Settings] leave_after_retreats", output, StringComparison.Ordinal); // no retreat count is written for a copy: the file changes only the window
        Assert.Contains("bot=True", output, StringComparison.Ordinal);
        Assert.Contains("off=False", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_Dora_never_visits_the_buff_bot_and_a_copy_leaves_it_to_her_copied_file()
    {
        var dora = RepositoryFiles.PathOf("tools", "lib", "Dora.psm1");
        var output = Run($"""
            Import-Module '{dora}' -Force -DisableNameChecking
            "default=$((Get-DoraCommands -Level 40 -Hunt tusker-armory).Game[-1])"
            "copy=$((Get-DoraCommands -Level 86 -Copy cache/dora/t/copy-sheet.json -Hunt tusker-armory -Settings Dora-copy-Qwinnie).Game[-1])"
            "build=$((Get-DoraCommands -Level 86 -Copy cache/dora/t/copy-sheet.json -Hunt tusker-armory).Build -join ' ')"
            """);

        var lines = output.Split('\n');
        Assert.Contains("--autopilot-buff-bot=off", lines.Single(l => l.StartsWith("default=", StringComparison.Ordinal)), StringComparison.Ordinal);
        var copy = lines.Single(l => l.StartsWith("copy=", StringComparison.Ordinal));
        Assert.DoesNotContain("--autopilot-buff-bot", copy, StringComparison.Ordinal);
        Assert.Contains("--settings=Dora-copy-Qwinnie", copy, StringComparison.Ordinal);
        Assert.Contains("--autopilot-villa=off", copy, StringComparison.Ordinal);
        Assert.Contains("--dora-copy=cache/dora/t/copy-sheet.json", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_copy_sheet_is_read_only_selects_and_her_saved_clones_are_compared_row_by_row()
    {
        // The rows the SELECTs print, tab-separated, for a source (guid 100) wearing one wand (guid 7) and for Dora (guid 200) wearing its clone (guid 9).
        var output = Run("""
            $sql = Get-DoraCopySql -Name "O'Brien"
            "selects=$(@($sql -split "`n" | Where-Object { $_ -notmatch '^SELECT ' }).Count) quoted=$($sql.Contains("'O''Brien'"))"
            function Rows([uint32] $me, [uint32] $item, [string] $iid, [string] $mana, [string] $dmg) {
                @("char`t$me`tX", "attr`t1`t10`t5`t100", "int`t$me`t25`t86", "int64`t$me`t1`t5000", "int`t$me`t326`t1", "worn`t$item`t46128`t35",
                  "int`t$item`t10`t16777216", "int`t$item`t107`t$mana", "int`t$item`t159`t34", "int`t$item`t160`t$dmg", "float`t$item`t96`t1.5", "string`t$item`t1`tWand",
                  "iid`t$item`t3`t$iid", "wspell`t$item`t2783`t2", "ench`t$item`t4", "supply`t20631`tPrismatic Taper`t1493")
            }
            $src = ConvertFrom-DoraCopyRows -Rows (Rows 100 7 '100' '493' '290')
            "sheet: $($src.name) level=$($src.level) xp=$($src.totalXp) worn=$($src.worn[0].name)@$($src.worn[0].slot) ench=$($src.worn[0].enchantments) spells=$($src.worn[0].spells -join ',') supply=$($src.supplies[0].count) augs=$($src.augmentations.Keys -join ',')"
            $same = ConvertFrom-DoraCopyRows -Rows (Rows 200 9 '200' '12' '290')
            "same=[$((Compare-DoraCopyItems -Source $src -Her $same) -join ' | ')]"
            $off = ConvertFrom-DoraCopyRows -Rows (Rows 200 9 '100' '12' '250')
            "off=[$((Compare-DoraCopyItems -Source $src -Her $off) -join ' | ')]"
            try { ConvertFrom-DoraCopyRows -Rows @("attr`t1`t10`t5`t100") -Name Nobody } catch { "missing: $($_.Exception.Message)" }
            """);

        Assert.Contains("selects=0 quoted=True", output, StringComparison.Ordinal);
        Assert.Contains("sheet: X level=86 xp=5000 worn=Wand@16777216 ench=4 spells=2783 2 supply=1493 augs=int 326", output, StringComparison.Ordinal);
        Assert.Contains("same=[]", output, StringComparison.Ordinal); // her guid in place of the source's, a moved mana and save time are not differences
        Assert.Contains("off=[worn Wand (46128) at 0x1000000: iid 3 source 100 (so 200 on her), Dora 100 | worn Wand (46128) at 0x1000000: int 160 source 290, Dora 250]", output, StringComparison.Ordinal);
        Assert.Contains("missing: copy sheet: no character named 'Nobody'", output, StringComparison.Ordinal);
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines);

    /// <summary>Runs <paramref name="body"/> with the module imported, under strict mode; the output with its line ends as \n.</summary>
    private string Run(string body)
    {
        var file = Path.Combine(_folder, "copy-" + Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllLines(file, ["Set-StrictMode -Version Latest", "$ErrorActionPreference = 'Stop'", $"Import-Module '{Module}' -Force -DisableNameChecking", body]);
        foreach (var shell in new[] { "pwsh", "powershell" })
        {
            var info = new ProcessStartInfo(shell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-File", file })
            {
                info.ArgumentList.Add(argument);
            }

            try
            {
                using var process = Process.Start(info)!;
                var errorTask = process.StandardError.ReadToEndAsync();
                var output = process.StandardOutput.ReadToEnd();
                Assert.True(process.WaitForExit(120_000), "PowerShell did not finish");
                Assert.True(process.ExitCode == 0, output + errorTask.Result);
                return output.ReplaceLineEndings("\n");
            }
            catch (Win32Exception)
            {
                // that shell is not installed: try the next
            }
        }

        Assert.Fail("no PowerShell is installed");
        return string.Empty;
    }
}
