using System.ComponentModel;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Lifestone.Client.Session.Scenarios;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Repository;

/// <summary>
/// tools/lib/CharacterFile.psm1, the launcher's half of a character file (docs/character-file.md; docs/session.md section 219, "A copy of a climber"): the SELECTs and rows of a save, the file's JSON and its round trip, the
/// row-by-row compare after a load, the rename rule of a load's name, and her settings file from the source's. Called on synthetic rows and text; no backend, no game, no login.
/// </summary>
public sealed class CharacterFileScriptTests : IDisposable
{
    private static readonly string Module = RepositoryFiles.PathOf("tools", "lib", "CharacterFile.psm1");
    private readonly string _folder = Directory.CreateTempSubdirectory("lifestone-character-file-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Her_settings_are_the_source_file_with_only_the_window_changed_and_logged()
    {
        var output = Run("""
            $s = New-CharacterFileSettings -Text "[Settings]`npick = auto`n`n[Grounds]`ntusker-armory = auto`n`n[Display]`npc_window = 1280x720`nmac_window = fullscreen`n" -Source Qwinnie
            "text<<$($s.Text)>>"
            $s.Changes | ForEach-Object { "change: $_" }
            $t = New-CharacterFileSettings -Text "[Grounds]`nx = auto`n"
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
            $s = New-CharacterFileSettings -Text "[Settings]`nbuff_bot = on`ntaper_keep_with_bot = 750`nkoji_portals = on`n" -Source Qwinnie
            "text<<$($s.Text)>>"
            $s.Changes | ForEach-Object { "change: $_" }
            "bot=$($s.BuffBot)"
            "off=$((New-CharacterFileSettings -Text "[Settings]`nbuff_bot = off`n").BuffBot)"
            """);

        Assert.Contains(Lines("text<<[Settings]", "buff_bot = on", "taper_keep_with_bot = 750", "koji_portals = on", "", "[Display]", "pc_window = 1920x1080", ">>"), output, StringComparison.Ordinal);
        Assert.Contains(
            Lines(
                "change: [Settings] buff_bot = on kept (the source's buff-bot line: she asks the bot as Qwinnie does, never his bank; the owner, 2026-12-10)",
                "change: [Settings] taper_keep_with_bot = 750 kept (the source's buff-bot line: she asks the bot as Qwinnie does, never his bank; the owner, 2026-12-10)",
                "change: [Settings] koji_portals = on kept (the source's buff-bot line: she asks the bot as Qwinnie does, never his bank; the owner, 2026-12-10)"),
            output,
            StringComparison.Ordinal);
        Assert.DoesNotContain("[Settings] leave_after_retreats", output, StringComparison.Ordinal); // no retreat count is written for a load: the file changes only the window
        Assert.Contains("bot=True", output, StringComparison.Ordinal);
        Assert.Contains("off=False", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_Dora_never_visits_the_buff_bot_and_a_load_leaves_it_to_her_copied_file()
    {
        var dora = RepositoryFiles.PathOf("tools", "lib", "Dora.psm1");
        var output = Run($"""
            Import-Module '{dora}' -Force -DisableNameChecking
            "default=$((Get-DoraCommands -Level 40 -Hunt tusker-armory).Game[-1])"
            "load=$((Get-DoraCommands -Level 86 -CharacterFile cache/dora/t/character.json -KeepSourceBuffBot -Hunt tusker-armory -Settings Dora-copy-Qwinnie).Game[-1])"
            "loadnobot=$((Get-DoraCommands -Level 86 -CharacterFile cache/dora/t/character.json -Hunt tusker-armory -Settings Dora-copy-Qwinnie).Game[-1])"
            "build=$((Get-DoraCommands -Level 86 -CharacterFile cache/dora/t/character.json -Hunt tusker-armory).Build -join ' ')"
            "other=$((Get-DoraCommands -Level 86 -CharacterFile cache/dora/t/character.json -Account test-tools -CharacterName 'Qwinnie II').Build -join ' ')"
            "dora=$((Get-DoraCommands -Level 86 -CharacterFile cache/dora/t/character.json).Build -join ' ')"
            """);

        var lines = output.Split('\n');
        Assert.Contains("--autopilot-buff-bot=off", lines.Single(l => l.StartsWith("default=", StringComparison.Ordinal)), StringComparison.Ordinal);
        var load = lines.Single(l => l.StartsWith("load=", StringComparison.Ordinal));
        Assert.DoesNotContain("--autopilot-buff-bot", load, StringComparison.Ordinal);
        Assert.Contains("--settings=Dora-copy-Qwinnie", load, StringComparison.Ordinal);
        Assert.Contains("--autopilot-villa=off", load, StringComparison.Ordinal);
        Assert.Contains("--autopilot-buff-bot=off", lines.Single(l => l.StartsWith("loadnobot=", StringComparison.Ordinal)), StringComparison.Ordinal); // a source with no file of its own has no bot
        Assert.Contains("--dora-file=cache/dora/t/character.json", output, StringComparison.Ordinal);
        Assert.DoesNotContain("--dora-copy", output, StringComparison.Ordinal);
        Assert.DoesNotContain("--dora-character", lines.Single(l => l.StartsWith("dora=", StringComparison.Ordinal)), StringComparison.Ordinal);
        var other = lines.Single(l => l.StartsWith("other=", StringComparison.Ordinal));
        Assert.Contains("--account=test-tools", other, StringComparison.Ordinal);
        Assert.Contains("--dora-character=Qwinnie II", other, StringComparison.Ordinal);
    }

    private const string HandMadeSource = """
        function Hex([string] $t) { -join ([Text.Encoding]::UTF8.GetBytes($t) | ForEach-Object { '{0:X2}' -f $_ }) }
        # The rows the SELECTs print, tab-separated, for a character (guid $me) wearing a wand (worn), carrying tapers and a side pack in its main pack, and a scarab stack in the side pack. The guids are the caller's.
        function Rows([uint32] $me, [uint32] $wand, [uint32] $taper, [uint32] $pack, [uint32] $scarab, [string] $mana = '493', [string] $wandIid = $null, [string] $name = 'X', [string] $wandDesc = "Wand`tof`nFire\") {
            if (-not $wandIid) { $wandIid = "$me" }
            @("char`t$me`t$name", "attr`t1`t10`t5`t100", "vital`t1`t0`t3`t40", "skill`t34`t3`t10`t181`t590", "spell`t27", "spell`t28",
              "int`t$me`t25`t86", "int`t$me`t24`t5", "int64`t$me`t1`t5000", "int64`t$me`t2`t70", "int`t$me`t326`t1",
              "item`t$wand`t46128`t35`tworn`t0", "item`t$taper`t20631`t32`tmain`t$me", "item`t$pack`t5000`t21`tmain`t$me", "item`t$scarab`t686`t32`tpack`t$pack",
              "int`t$wand`t10`t16777216", "int`t$wand`t107`t$mana", "int`t$wand`t159`t34", "float`t$wand`t96`t1.5", "string`t$wand`t1`t$(Hex 'Wand')", "string`t$wand`t16`t$(Hex $wandDesc)",
              "iid`t$wand`t3`t$me", "iid`t$wand`t8`t$wandIid", "ispell`t$wand`t2783`t2", "ench`t$wand`t4", "pos`t$wand`t1",
              "int`t$taper`t12`t1493", "string`t$taper`t1`t$(Hex 'Prismatic Taper')", "iid`t$taper`t2`t$me",
              "int`t$pack`t5`t300", "string`t$pack`t1`t$(Hex 'Pack')", "iid`t$pack`t2`t$me",
              "int`t$scarab`t12`t50", "int`t$scarab`t53`t0", "string`t$scarab`t1`t$(Hex 'Copper Scarab')", "iid`t$scarab`t2`t$pack",
              "cench`t3", "cpos`t2", "quests`t17", "titles`t4")
        }
        """;

    [Fact]
    public void A_live_snapshot_uses_the_character_row_reader_and_rejects_inconsistent_inventory()
    {
        var path = Path.Combine(_folder, "snapshot.json");
        var output = Run($$"""
            function Biota($id, $type) {
                $b = @{ id=$id; weenie_class_id=42; weenie_type=$type }
                foreach ($k in 'attribute','attribute2nd','skill','spell_book','enchantment_registry','position','int','int64','float','bool','string','did','iid') { $b["biota_properties_$k"] = @() }
                return $b
            }
            $p = Biota 100 1
            $p.biota_properties_int = @(@{type=25;value=45},@{type=24;value=7})
            $p.biota_properties_int64 = @(@{type=1;value=12345},@{type=2;value=90})
            $p.biota_properties_spell_book = @(@{spell=27})
            $p.biota_properties_attribute = @(@{type=1;init_level=10;level_from_cp=5;cp_spent=100})
            $p.biota_properties_skill = @(@{type=34;sac=3;init_level=10;level_from_pp=2;pp=20})
            $item = Biota 200 35
            $item.biota_properties_iid = @(@{type=3;value=100})
            $item.biota_properties_int = @(@{type=10;value=16})
            $item.biota_properties_string = @(@{type=1;value="Wand`tFire`n"})
            $item.biota_properties_spell_book = @(@{spell=28;probability=1})
            $s = @{ format='lifestone-live-character-v1'; utc='2026-12-21T03:45:54Z'; character='Example'; level=45; xp=12345
                player_row=$p; character_row=@{id=100;name='Example';is_deleted=$false;delete_time=0;character_properties_quest_registry=@();character_properties_title_book=@()}; inventory=@(); wielded=@($item) }
            Set-Content -LiteralPath '{{path}}' -Value ($s | ConvertTo-Json -Depth 20) -Encoding utf8
            $f = Read-CharacterFile '{{path}}'
            "level=$($f.sheet.level) xp=$($f.sheet.totalXp) available=$($f.sheet.availableXp) spells=$($f.sheet.spells -join ',') items=$($f.items.Count) where=$($f.items[0].where) slot=$($f.items[0].slot)"
            "text=$($f.items[0].rows['string 1'] -ceq "Wand`tFire`n") itemspell=$($f.items[0].spells -join ',')"
            $s.xp = 5
            try { ConvertFrom-LiveCharacterSnapshot $s } catch { "xp: $($_.Exception.Message)" }
            $s.xp = 12345; $item.biota_properties_iid[0].value = 999
            try { ConvertFrom-LiveCharacterSnapshot $s } catch { "wielder: $($_.Exception.Message)" }
            $item.biota_properties_iid[0].value = 100; $s.inventory = @($item)
            try { ConvertFrom-LiveCharacterSnapshot $s } catch { "duplicate: $($_.Exception.Message)" }
            """);
        Assert.Contains("level=45 xp=12345 available=90 spells=27 items=1 where=worn slot=16", output, StringComparison.Ordinal);
        Assert.Contains("text=True itemspell=28 1", output, StringComparison.Ordinal);
        Assert.Contains("xp: snapshot: level or experience disagrees", output, StringComparison.Ordinal);
        Assert.Contains("wielder: snapshot: worn item has another wielder", output, StringComparison.Ordinal);
        Assert.Contains("duplicate: snapshot: duplicate or invalid biota id", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_save_is_read_only_selects_and_its_rows_become_every_item_with_its_place_order_and_rows()
    {
        var output = Run(HandMadeSource + """

            $sql = Get-CharacterFileSql -Name "O'Brien"
            "selects=$(@($sql -split "`n" | Where-Object { $_ -notmatch '^SELECT ' }).Count) quoted=$($sql.Contains("'O''Brien'")) writes=$($sql -match '(?i)\b(INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|TRUNCATE|REPLACE INTO|GRANT)\b')"
            $sheet = ConvertFrom-CharacterFileRows -Rows (Rows 100 7 8 9 10)
            "sheet: $($sheet.name) level=$($sheet.level) xp=$($sheet.totalXp) credits=$($sheet.skillCredits) augs=$($sheet.augmentations.Keys -join ',') spells=$($sheet.spells -join ',')"
            "order: $(($sheet.items | ForEach-Object { "$($_.name)/$($_.where)/$($_.order)" }) -join ' ')"
            "wand: slot=$($sheet.items[-1].slot) rows=$($sheet.items[-1].rows.Keys -join ',') spells=$($sheet.items[-1].spells -join ',') ench=$($sheet.items[-1].enchantments) pos=$($sheet.items[-1].positions)"
            "text<<$($sheet.items[-1].rows['string 16'])>>"
            "scarab in the pack: $($sheet.items[2].container -eq $sheet.items[1].guid) (pack=$($sheet.items[1].pack), worn container=$($sheet.items[3].container))"
            "supply=$(($sheet.supplies | ForEach-Object { "$($_.count) x $($_.name) ($($_.wcid))" }) -join '; ')"
            "counts=$($sheet.counts.cench),$($sheet.counts.cpos),$($sheet.counts.quests),$($sheet.counts.titles)"
            try { ConvertFrom-CharacterFileRows -Rows @("attr`t1`t10`t5`t100") -Name Nobody } catch { "missing: $($_.Exception.Message)" }
            try { ConvertFrom-CharacterFileRows -Rows @("what`t1") -Name Nobody } catch { "kind: $($_.Exception.Message)" }
            try { ConvertFrom-CharacterFileRows -Rows (@(Rows 100 7 8 9 10) + @("string`t7`t99`tZZ")) } catch { "hex: $($_.Exception.Message)" }
            """);

        Assert.Contains("selects=0 quoted=True writes=False", output, StringComparison.Ordinal);
        Assert.Contains("sheet: X level=86 xp=5000 credits=5 augs=int 326 spells=27,28", output, StringComparison.Ordinal);
        // The load's order: the main pack's items then its side packs, each side pack's items, then what is worn.
        Assert.Contains("order: Prismatic Taper/main/0 Pack/main/0 Copper Scarab/pack/0 Wand/worn/0", output, StringComparison.Ordinal);
        Assert.Contains("wand: slot=16777216 rows=int 10,int 107,int 159,float 96,string 1,string 16,iid 3,iid 8 spells=2783 2 ench=4 pos=1", output, StringComparison.Ordinal);
        Assert.Contains("text<<Wand\tof\nFire\\>>", output, StringComparison.Ordinal); // a tab, a line end and a backslash survive: the text rows are hex
        Assert.Contains("scarab in the pack: True (pack=True, worn container=0)", output, StringComparison.Ordinal);
        Assert.Contains("supply=50 x Copper Scarab (686); 1493 x Prismatic Taper (20631)", output, StringComparison.Ordinal);
        Assert.Contains("counts=3,2,17,4", output, StringComparison.Ordinal);
        Assert.Contains("missing: character file: no character named 'Nobody'", output, StringComparison.Ordinal);
        Assert.Contains("kind: character file: a row of no known kind: 'what\t1'", output, StringComparison.Ordinal);
        Assert.Contains("hex: character file: a text row is not hexadecimal: 'ZZ'", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_round_trips_and_says_what_it_does_not_carry_and_where_it_came_from()
    {
        var path = Path.Combine(_folder, "q.json");
        var output = Run(HandMadeSource + $$"""

            $sheet = ConvertFrom-CharacterFileRows -Rows (Rows 100 7 8 9 10)
            $file = New-CharacterFile -Sheet $sheet -Commit 'abc123' -Saved ([datetime]'2026-12-18T01:38:19Z')
            Set-Content -LiteralPath '{{path}}' -Value (ConvertTo-CharacterFileJson -File $file) -Encoding utf8NoBOM
            $back = Read-CharacterFile -Path '{{path}}'
            "head: $($back['format']) v$($back['version']) saved=$($back['saved']) source=$($back['source']['name'])/$($back['source']['level'])/$($back['source']['commit'])"
            "keys: $($back.Keys -join ',')"
            "items: $(@($back['items']).Count) first=$($back['items'][0]['name']) wandText<<$($back['items'][-1]['rows']['string 16'])>>"
            "notCarried: $((@($back['notCarried']) | ForEach-Object { $_['field'] }) -join ' | ')"
            "quests: $((@($back['notCarried']) | Where-Object { $_['field'] -eq 'quest flags' })['why'])"
            "enchants: $((@($back['notCarried']) | Where-Object { $_['field'] -eq 'item enchantments' })['why'])"
            "credentials: [$(@(@($back.Keys) + @($back['source'].Keys) + @($back['sheet'].Keys) | Where-Object { $_ -match 'account|password|secret|token|credential' }) -join ',')]"
            Format-CharacterFileSummary -File $back | ForEach-Object { "show: $_" }
            "default=$(Get-CharacterFileDefaultPath -RepoRoot '{{_folder}}' -Name "Tou-Tou O'Brien" -Now ([datetime]'2026-12-18T01:38:19Z'))"
            Set-Content -LiteralPath '{{path}}.bad' -Value '{"format":"other","version":1}'
            try { Read-CharacterFile -Path '{{path}}.bad' } catch { "bad: $($_.Exception.Message)" }
            Set-Content -LiteralPath '{{path}}.v2' -Value '{"format":"lifestone-character","version":2}'
            try { Read-CharacterFile -Path '{{path}}.v2' } catch { "v2: $($_.Exception.Message)" }
            try { Read-CharacterFile -Path '{{path}}.nope' } catch { "nope: $($_.Exception.Message)" }
            """);

        Assert.Contains("head: lifestone-character v1 saved=2026-12-18T01:38:19Z source=X/86/abc123", output, StringComparison.Ordinal);
        Assert.Contains("keys: format,version,saved,source,notCarried,sheet,items", output, StringComparison.Ordinal);
        Assert.Contains("items: 4 first=Prismatic Taper wandText<<Wand\tof\nFire\\>>", output, StringComparison.Ordinal);
        Assert.Contains("notCarried: account | character guid, name and position | character enchantments | item enchantments | item positions | character positions (bind, recall ties) | quest flags | titles |", output, StringComparison.Ordinal);
        Assert.Contains("quests: the mod's quest stamp adds a completion at the current time and cannot set a registry row's count or time; the source holds 17", output, StringComparison.Ordinal);
        Assert.Contains("enchants: buffs cast on items run on their own clock; the source's items hold 4", output, StringComparison.Ordinal);
        Assert.Contains("credentials: []", output, StringComparison.Ordinal); // the account and its password are not in the file (its notCarried entry says so)
        Assert.Matches(@"show: character file: X \(0x00000064\) saved 2026-12-18T01:38:19Z at commit abc123: level 86, 5\W?000 experience \(70 unspent\), 5 skill credits", output);
        Assert.Contains("show:   items: 4 (2 main, 1 pack, 1 worn; 1 side pack(s)), 19 property rows and item spells", output, StringComparison.Ordinal);
        Assert.Contains("show:   worn: Wand (46128) at 0x1000000", output, StringComparison.Ordinal);
        Assert.Contains("default=" + Path.Combine(_folder, "cache", "characters", "Tou-Tou-O-Brien-20261218T013819Z.json"), output, StringComparison.Ordinal);
        Assert.Contains("bad: character file: ", output, StringComparison.Ordinal);
        Assert.Contains(".bad is not a lifestone-character file", output, StringComparison.Ordinal);
        Assert.Contains(".v2 is version 2; this tool reads version 1", output, StringComparison.Ordinal);
        Assert.Contains("nope: character file: no file ", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_loaded_character_is_compared_to_the_file_row_by_row_and_every_difference_is_named()
    {
        var output = Run(HandMadeSource + """

            $src = ConvertFrom-CharacterFileRows -Rows (Rows 100 7 8 9 10)
            $same = ConvertFrom-CharacterFileRows -Rows (Rows 200 17 18 19 20 -mana 12 -name Dora)    # her guid, a moved mana and nothing else
            "same=[$((Compare-CharacterFileItems -Source $src.items -Her $same.items -SourceGuid 100 -HerGuid 200) -join ' | ')]"
            $off = ConvertFrom-CharacterFileRows -Rows (Rows 200 17 18 19 20 -wandIid 100 -wandDesc 'Wand of Fire')
            "off=[$((Compare-CharacterFileItems -Source $src.items -Her $off.items -SourceGuid 100 -HerGuid 200) -join ' | ')]"
            # Her pack: the scarab stack missing, a starter item more, and the wand worn in another slot.
            $rows = @(Rows 200 17 18 19 20) | Where-Object { $_ -notmatch "^(int|string|iid)`t20`t" -and $_ -notmatch "^item`t20`t" }
            $rows += @("item`t30`t11111`t18`tmain`t200", "string`t30`t1`t$(Hex 'Starter Food')")
            $rows = $rows | ForEach-Object { $_ -replace "^int`t17`t10`t16777216", "int`t17`t10`t512" }
            $her = ConvertFrom-CharacterFileRows -Rows $rows
            (Compare-CharacterFileItems -Source $src.items -Her $her.items -SourceGuid 100 -HerGuid 200) | ForEach-Object { "diff: $_" }
            "augs=[$((Compare-CharacterFileAugmentations -Source $src.augmentations -Her ([ordered]@{})) -join ' | ')]"
            """);

        Assert.Contains("same=[]", output, StringComparison.Ordinal); // her guid in place of the source's, a moved mana and save time are not differences
        Assert.Contains(
            "off=[worn Wand (46128) at 0x1000000: iid 8 source 100 (so 200 on hers), hers 100 | worn Wand (46128) at 0x1000000: string 16 source Wand\tof\nFire\\, hers Wand of Fire]",
            output,
            StringComparison.Ordinal);
        Assert.Contains("diff: worn Wand (46128) at 0x1000000: she wears none", output, StringComparison.Ordinal);
        Assert.Contains("diff: main pack item #2: she holds Starter Food (11111), the file holds none there", output, StringComparison.Ordinal);
        Assert.Contains("diff: main pack pack #1 item #1 Copper Scarab (686): she holds none there", output, StringComparison.Ordinal);
        Assert.Contains("diff: she holds Wand (46128) (worn) that the file does not hold", output, StringComparison.Ordinal);
        Assert.Contains("augs=[augmentation int 326: source 1, hers 0]", output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A stand-in for the backend's read helper (server/lib/LifestoneServer.psm1, which the scripts load from beside the runtime folder that LIFESTONE_SERVER_RUNTIME names): it answers each database with the rows of
    /// <paramref name="answers"/>, a PowerShell expression for a line list by database, and fails a read it has none for. Returns the start of a command that points a script at it.
    /// </summary>
    internal static string StandInBackend(string folder, params (string Database, string Rows)[] answers)
    {
        var runtime = Directory.CreateDirectory(Path.Combine(folder, "server", "runtime")).FullName;
        File.WriteAllText(
            Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "server", "lib")).FullName, "LifestoneServer.psm1"),
            HandMadeSource + "\nfunction Get-LsConfig { @{ AceCnf = 'none' } }\nfunction Invoke-LsSql($Cfg, $Cnf, $Database, $Sql, [switch] $AllowFailure, $TimeoutSec) {\n    $rows = switch ($Database) {\n"
            + string.Concat(answers.Select(a => $"        '{a.Database}' {{ {a.Rows} }}\n"))
            + "        default { return @{ ExitCode = 1; StdOut = ''; StdErr = \"no rows for $Database\" } }\n    }\n    @{ ExitCode = 0; StdOut = ($rows -join \"`n\"); StdErr = '' }\n}\nExport-ModuleMember -Function Get-LsConfig, Invoke-LsSql\n");
        return $"$env:LIFESTONE_SERVER_RUNTIME = '{runtime}'; ";
    }

    /// <summary><c>tools/character-file.ps1 save</c> end to end over hand-made rows: the shard is the one database it reads, the file holds every item, and a character with no settings file has no kind in it.</summary>
    [Fact]
    public void The_script_saves_a_character_from_the_shards_rows()
    {
        var path = Path.Combine(_folder, "saved.json");
        var (exit, output) = DoraScriptTests.Pwsh("-Command", StandInBackend(_folder, ("ace_shard", "Rows 100 7 8 9 10 -name 'Nobody of this checkout'"))
            + $"& '{RepositoryFiles.PathOf("tools", "character-file.ps1")}' save -Character 'Nobody of this checkout' -Out '{path}'; exit $LASTEXITCODE");
        Assert.True(exit == 0, output);
        Assert.Contains("[character-file] saved: " + path, output, StringComparison.Ordinal);
        using var saved = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        Assert.Equal(4, saved.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(["name", "guid", "level", "commit"], saved.RootElement.GetProperty("source").EnumerateObject().Select(p => p.Name));
    }

    private const string HandMadeWorld = """
        # The world's rows of made-up weenies: a sword (int 9 is where it is worn), a shield, a two-handed sword and a helm.
        $worldRows = @("char`t0`tthe world",
            "item`t501`t501`t6`tworn`t0", "int`t501`t9`t1048576", "int`t501`t19`t500", "did`t501`t8`t1000", "string`t501`t1`t$(Hex 'Sword')", "ispell`t501`t1590`t2",
            "item`t502`t502`t1`tworn`t0", "int`t502`t9`t2097152", "string`t502`t1`t$(Hex 'Shield')",
            "item`t503`t503`t6`tworn`t0", "int`t503`t9`t33554432", "string`t503`t1`t$(Hex 'Two-Hander')",
            "item`t505`t505`t2`tworn`t0", "int`t505`t9`t1", "string`t505`t1`t$(Hex 'Helm')")
        $world = @{}; foreach ($i in (ConvertFrom-CharacterFileRows -Rows $worldRows).items) { $world[[int]$i.wcid] = $i }
        """;

    [Fact]
    public void An_item_of_the_world_is_put_on_by_weenie_and_slot_and_what_it_displaces_goes_to_the_main_pack()
    {
        var path = Path.Combine(_folder, "put.json");
        var output = Run(HandMadeSource + "\n" + HandMadeWorld + $$"""

            function New-File { $f = New-CharacterFile -Sheet (ConvertFrom-CharacterFileRows -Rows (Rows 100 7 8 9 10)) -Commit 'abc123'; Set-Content -LiteralPath '{{path}}' -Value (ConvertTo-CharacterFileJson -File $f) -Encoding utf8NoBOM; Read-CharacterFile -Path '{{path}}' }
            $file = New-File
            Add-CharacterFileItem -File $file -Item $world[501] -Slot 0x100000 | ForEach-Object { "put: $_" }
            Add-CharacterFileItem -File $file -Item $world[502] -Slot 0x200000 | ForEach-Object { "put: $_" }
            Add-CharacterFileItem -File $file -Item $world[505] -Slot 0x1 | ForEach-Object { "put: $_" }
            foreach ($i in $file['items']) { "item: $($i['name']) guid=$($i['guid']) $($i['where']) container=$($i['container']) slot=$($i['slot']) order=$($i['order']) world=$([bool]$i['world']) rows=$((@($i['rows'].Keys) | Where-Object { $_ -in 'int 10', 'int 53', 'iid 2', 'iid 3' } | Sort-Object | ForEach-Object { "$_=$($i['rows'][$_])" }) -join ',')" }
            Add-CharacterFileItem -File $file -Item $world[503] -Slot 0x2000000 | ForEach-Object { "both: $_" }
            Add-CharacterFileItem -File $file -Item $world[502] -Slot 0x200000 | ForEach-Object { "back: $_" }
            foreach ($bad in @(@(502, 0x100000), @(502, 0))) { try { Add-CharacterFileItem -File $file -Item $world[$bad[0]] -Slot $bad[1] } catch { "refused: $($_.Exception.Message)" } }

            # The compare after a load: ACE's own rows on the world's sword and its icon are no difference; a row of the world's that changed is.
            $file = New-File; [void](Add-CharacterFileItem -File $file -Item $world[501] -Slot 0x100000)
            $hers = @(Rows 200 17 18 19 20 -name Dora) | Where-Object { $_ -notmatch "^iid`t17`t3`t" -and $_ -notmatch "^int`t17`t10`t" }
            $hers = @($hers | ForEach-Object { $_ -replace "^item`t17`t46128`t35`tworn`t0", "item`t17`t46128`t35`tmain`t200" }) + @("iid`t17`t2`t200", "int`t17`t53`t1",
                "item`t21`t501`t6`tworn`t0", "int`t21`t9`t1048576", "int`t21`t10`t1048576", "int`t21`t19`t500", "int`t21`t65`t1", "int`t21`t98`t7", "float`t21`t1`t5", "did`t21`t8`t2000", "string`t21`t1`t$(Hex 'Sword')", "ispell`t21`t1590`t2")
            $her = ConvertFrom-CharacterFileRows -Rows $hers
            "same=[$((Compare-CharacterFileItems -Source $file['items'] -Her $her.items -SourceGuid 100 -HerGuid 200) -join ' | ')]"
            $her = ConvertFrom-CharacterFileRows -Rows @($hers | ForEach-Object { $_ -replace "^int`t21`t19`t500", "int`t21`t19`t1" })
            "off=[$((Compare-CharacterFileItems -Source $file['items'] -Her $her.items -SourceGuid 100 -HerGuid 200) -join ' | ')]"

            $file['grown'] = @{ text = 'grown offline, not saved from a live character: X'; learned = @(@{ spell = 1; level = 9 }); items = @('Sword (501) at 0x100000, as the world has it') }
            Format-CharacterFileSummary -File $file | Select-Object -Last 1
            "sql=$(Get-CharacterFileWorldSql -Wcid 502, 501, 502)"
            """);

        Assert.Contains(
            Lines(
                "put: Wand (46128) at 0x1000000 goes to the main pack",
                "put: Sword (501) at 0x100000, as the world has it",
                "put: Shield (502) at 0x200000, as the world has it",
                "put: Helm (505) at 0x1, as the world has it",
                // The load's order: the main pack's items, its side pack, what that holds, then what is worn by slot. The new guids are the file's own next numbers.
                "item: Prismatic Taper guid=8 main container=100 slot=0 order=0 world=False rows=iid 2=100",
                "item: Wand guid=7 main container=100 slot=0 order=1 world=False rows=iid 2=100,int 53=1",
                "item: Pack guid=9 main container=100 slot=0 order=0 world=False rows=iid 2=100",
                "item: Copper Scarab guid=10 pack container=9 slot=0 order=0 world=False rows=iid 2=9,int 53=0",
                "item: Helm guid=13 worn container=0 slot=1 order=0 world=True rows=int 10=1",
                "item: Sword guid=11 worn container=0 slot=1048576 order=0 world=True rows=int 10=1048576",
                "item: Shield guid=12 worn container=0 slot=2097152 order=0 world=True rows=int 10=2097152",
                // A two-handed weapon empties both hands, and a shield puts it away again.
                "both: Sword (501) at 0x100000 goes to the main pack",
                "both: Shield (502) at 0x200000 goes to the main pack",
                "both: Two-Hander (503) at 0x2000000, as the world has it",
                "back: Two-Hander (503) at 0x2000000 goes to the main pack",
                "back: Shield (502) at 0x200000, as the world has it",
                "refused: Shield (502) is not worn at 0x100000: the world has it worn at 0x200000",
                "refused: Shield (502) is not worn at 0x0: the world has it worn at 0x200000",
                "same=[]",
                "off=[worn Sword (501) at 0x100000: int 19 source 500, hers 1]",
                "  grown offline, not saved from a live character: X; 1 spell(s) learned by its plan; Sword (501) at 0x100000, as the world has it"),
            output,
            StringComparison.Ordinal);
        var sql = output[output.IndexOf("sql=", StringComparison.Ordinal)..];
        var statements = sql[4..].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.All(statements, s => Assert.StartsWith("SELECT ", s, StringComparison.Ordinal));
        Assert.All(statements.Skip(1), s => Assert.Matches(@" FROM weenie(_properties_\w+)? WHERE (class_Id|object_Id) IN \(501, 502\) ORDER BY ", s)); // each table by its key, one table a statement
    }

    [Fact]
    public void The_items_that_take_a_pack_slot_are_compared_apart_from_the_others_by_the_place_they_were_saved_at()
    {
        // ACE numbers a focus apart from the plain items (Container.cs:556-558 @95ef426d), so a file that lists one among them by a tie of numbers is the same as a pack that lists it last; a plain item out of place is still named.
        var output = Run("""
            function Item($guid, $wcid, $container, $place, [bool] $focus = $false) {
                $rows = [ordered]@{ 'int 53' = "$place" }
                if ($focus) { $rows['bool 81'] = '1' }
                [ordered]@{ guid = [uint32]$guid; wcid = [uint32]$wcid; name = "N$wcid"; where = 'main'; container = [uint32]$container; pack = $false; slot = 0; order = 0; rows = $rows; spells = @() }
            }
            $src = @((Item 1 10 100 0), (Item 2 99 100 0 $true), (Item 3 11 100 1))
            $her = @((Item 11 10 200 0), (Item 12 11 200 1), (Item 13 99 200 0 $true))
            "same=[$((Compare-CharacterFileItems -Source $src -Her $her -SourceGuid 100 -HerGuid 200) -join ' | ')]"
            $swapped = @((Item 11 11 200 0), (Item 12 10 200 1), (Item 13 99 200 0 $true))
            "swapped=[$((Compare-CharacterFileItems -Source $src -Her $swapped -SourceGuid 100 -HerGuid 200) -join ' | ')]"
            """);

        Assert.Contains("same=[]", output, StringComparison.Ordinal);
        Assert.Contains("swapped=[main pack item #1 N10 (10): weenie source 10, hers 11 | main pack item #2 N11 (11): weenie source 11, hers 10]", output, StringComparison.Ordinal);
    }

    [Fact]
    public void A_taken_name_or_one_ACE_would_refuse_is_renamed_by_the_rule_and_both_names_are_logged()
    {
        var output = Run("""
            function Resolve($wanted, $taken = @(), $creatures = @(), $replacing = '') {
                try {
                    $r = Resolve-CharacterName -Wanted $wanted -IsTaken { param($n) $n -in $taken }.GetNewClosure() -IsCreatureName { param($n) $n -in $creatures }.GetNewClosure() -Replacing $replacing
                    "[$wanted] -> [$($r.Name)] renamed=$($r.Renamed) why=$($r.Reasons -join ' ; ')"
                } catch { "[$wanted] error: $($_.Exception.Message)" }
            }
            Resolve 'Qwinnie'
            Resolve 'Qwinnie' -taken @('Qwinnie')
            Resolve 'Qwinnie' -taken @('Qwinnie', 'Qwinnie II', 'Qwinnie III')
            Resolve 'Olthoi' -creatures @('Olthoi')
            Resolve 'Dora' -taken @('Dora') -replacing 'Dora'
            Resolve 'Dora' -taken @('Dora')
            Resolve "Tou-Tou O'Brien"
            Resolve '9Lives'
            Resolve ('N' * 40)
            Resolve ('N' * 32) -taken @(('N' * 32))
            Resolve 'Qwinnie' -taken @('Qwinnie', 'Qwinnie II', 'Qwinnie III', 'Qwinnie IV', 'Qwinnie V', 'Qwinnie VI', 'Qwinnie VII', 'Qwinnie VIII', 'Qwinnie IX', 'Qwinnie X')
            "form: $(Test-CharacterNameForm 'Trailing ') | $(Test-CharacterNameForm 'Semi;colon') | $(Test-CharacterNameForm '') | $(Test-CharacterNameForm ('N' * 33)) | ok=$($null -eq (Test-CharacterNameForm 'Lifestone Smoke'))"
            "taken-sql: $(Get-CharacterNameTakenSql -Name "O'Brien")"
            "creature-sql: $(Get-CharacterNameCreatureSql -Name "O'Brien")"
            """);

        const string Shard = "a character of the shard bears it (ShardDatabase.IsCharacterNameAvailable)";
        Assert.Contains("[Qwinnie] -> [Qwinnie] renamed=False why=\n", output, StringComparison.Ordinal);
        Assert.Contains($"[Qwinnie] -> [Qwinnie II] renamed=True why='Qwinnie': {Shard}\n", output, StringComparison.Ordinal);
        Assert.Contains($"[Qwinnie] -> [Qwinnie IV] renamed=True why='Qwinnie': {Shard} ; 'Qwinnie II': {Shard} ; 'Qwinnie III': {Shard}\n", output, StringComparison.Ordinal);
        Assert.Contains("[Olthoi] -> [Olthoi II] renamed=True why='Olthoi': a creature of the world database bears it (creature_name_check; WorldDatabaseWithEntityCache.IsCreatureNameInWorldDatabase)\n", output, StringComparison.Ordinal);
        Assert.Contains("[Dora] -> [Dora] renamed=False why=\n", output, StringComparison.Ordinal); // the name the build replaces
        Assert.Contains($"[Dora] -> [Dora II] renamed=True why='Dora': {Shard}\n", output, StringComparison.Ordinal);
        Assert.Contains("[Tou-Tou O'Brien] -> [Tou-Tou O'Brien] renamed=False why=\n", output, StringComparison.Ordinal);
        Assert.Contains("[9Lives] error: character name: no free name for '9Lives': '9Lives': the name must begin with a letter and hold only letters, digits, space, apostrophe and hyphen", output, StringComparison.Ordinal);
        var cut = new string('N', 29) + " II";
        Assert.Equal(32, cut.Length);
        Assert.Contains($"[{new string('N', 40)}] -> [{cut}] renamed=True why='{new string('N', 40)}': the name is 40 characters; the mod's rule is 32 at most\n", output, StringComparison.Ordinal);
        Assert.Contains($"[{new string('N', 32)}] -> [{cut}] renamed=True why='{new string('N', 32)}': {Shard}\n", output, StringComparison.Ordinal);
        Assert.Contains($"[Qwinnie] error: character name: no free name for 'Qwinnie': 'Qwinnie': {Shard}; 'Qwinnie II': {Shard};", output, StringComparison.Ordinal);
        Assert.Contains("'Qwinnie X': " + Shard + "\n", output, StringComparison.Ordinal);
        Assert.Contains(
            "form: the name ends with a space | the name must begin with a letter and hold only letters, digits, space, apostrophe and hyphen (the mod's rule, ToolRequestParser.IsValidCharacterName) | the name is empty | the name is 33 characters; the mod's rule is 32 at most | ok=True",
            output,
            StringComparison.Ordinal);
        Assert.Contains("taken-sql: SELECT COUNT(*) FROM `character` c WHERE c.is_Deleted = 0 AND c.delete_Time = 0 AND c.name = 'O''Brien';", output, StringComparison.Ordinal);
        Assert.Contains("creature-sql: SELECT COUNT(*) FROM weenie w JOIN weenie_properties_string s ON s.object_Id = w.class_Id WHERE w.type = 10 AND s.type = 1 AND s.value = 'O''Brien';", output, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rule_in_words_cites_the_three_checks_of_ACEs_character_create()
    {
        var rule = Run("Get-CharacterNameRuleText");

        Assert.Contains("CharacterHandler.CharacterCreateEx", rule, StringComparison.Ordinal);
        Assert.Contains("taboo_table", rule, StringComparison.Ordinal);
        Assert.Contains("creature_name_check", rule, StringComparison.Ordinal);
        Assert.Contains("ShardDatabase.IsCharacterNameAvailable", rule, StringComparison.Ordinal);
        Assert.Contains("\" II\", \" III\", \" IV\"", rule, StringComparison.Ordinal);
    }

    [Fact]
    public void The_rows_a_load_does_not_send_are_the_five_the_mod_refuses_and_the_C_sharp_reader_skips_and_the_accounts_are_the_mods()
    {
        var output = Run("""
            "notsent=$((Get-CharacterFileRowsNotSent).Keys -join ',')"
            "notcompared=$((Get-CharacterFileRowsNotCompared).Keys -join ',')"
            "accounts=$((Get-CharacterLoadAccounts) -join ',')"
            """);

        var notSent = CharacterItem.NotSent.Select(k => $"{k.Kind.ToString().ToLowerInvariant()} {k.Id}").Order(StringComparer.Ordinal).ToArray();
        var script = Regex.Match(output, "notsent=(.*)").Groups[1].Value.Trim().Split(',').Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(notSent, script);
        Assert.Equal("iid 1,iid 2,iid 3,int 53,float 96,int 107", Regex.Match(output, "notcompared=(.*)").Groups[1].Value.Trim());
        // The mod's own list of accounts is its source's: the script's two are the same two.
        var rules = File.ReadAllText(RepositoryFiles.PathOf("server", "mod", "Lifestone.ServerMod", "Core", "ItemBuildRules.cs"));
        var modAccounts = Regex.Match(rules, @"Accounts \{ get; \} = \[""(?<a>[^""]+)"", ""(?<b>[^""]+)""\]");
        Assert.True(modAccounts.Success);
        Assert.Equal($"{modAccounts.Groups["a"].Value},{modAccounts.Groups["b"].Value}", Regex.Match(output, "accounts=(.*)").Groups[1].Value.Trim());
        // And the mod's refused rows are those five: its PackSets spells the same ids (ItemBuildRulesTests runs the refusals).
        Assert.Equal(
            notSent,
            Regex.Matches(rules, @"\[\(ItemRowKind\.(?<k>\w+), (?<id>\d+)\)\] = ").Select(m => $"{m.Groups["k"].Value.ToLowerInvariant()} {m.Groups["id"].Value}").Order(StringComparer.Ordinal).ToArray());
    }

    private static string Lines(params string[] lines) => string.Join("\n", lines);

    /// <summary>Runs <paramref name="body"/> with the module imported, under strict mode; the output with its line ends as \n.</summary>
    private string Run(string body)
    {
        var file = Path.Combine(_folder, "run-" + Guid.NewGuid().ToString("N") + ".ps1");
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
