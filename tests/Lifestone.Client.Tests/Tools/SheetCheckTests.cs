using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.FightSim;

namespace Lifestone.Client.Tests.Tools;

/// <summary>
/// fight-sim's <c>--her-sheet</c> (docs/fight-sim.md, "Her sheet as a file"): a sheet that lacks what a fight needs is refused, each lack by name (<c>tools/fight-sim/SheetCheck.cs</c>, plain C#, compiled here).
/// The files are made up; the build from a real save is <see cref="SheetRoundTripRunTests"/>.
/// </summary>
public sealed class SheetCheckTests
{
    private const uint Her = 0x50000111;
    private const uint Wand = 0x80004487;

    /// <summary>The least sheet the check passes: her figures' members, and a save with her character row, her biota with an attribute, a vital and a skill row, and the wand she wields.</summary>
    private static JsonObject Complete() => new()
    {
        ["character"] = "Made Up",
        ["attributes"] = new JsonArray(),
        ["vitals"] = new JsonArray(),
        ["skills"] = new JsonArray(),
        ["spells"] = new JsonArray(),
        ["wielded"] = new JsonArray(),
        ["enchantments"] = new JsonArray(),
        ["save"] = new JsonObject
        {
            ["format"] = SheetCheck.Format,
            ["source"] = "made up",
            ["character_id"] = Her,
            ["account_name"] = "made-up",
            ["inventory"] = new JsonArray(),
            ["wielded"] = new JsonArray(Wand),
            ["tables"] = new JsonObject
            {
                ["character"] = new JsonArray(new JsonObject { ["id"] = Her }),
                ["biota"] = new JsonArray(new JsonObject { ["id"] = Her }, new JsonObject { ["id"] = Wand }),
                ["biota_properties_attribute"] = new JsonArray(new JsonObject { ["object_Id"] = Her }),
                ["biota_properties_attribute_2nd"] = new JsonArray(new JsonObject { ["object_Id"] = Her }),
                ["biota_properties_skill"] = new JsonArray(new JsonObject { ["object_Id"] = Her }),
            },
        },
    };

    private static IReadOnlyList<string> Lacks(JsonObject sheet) => SheetCheck.Lacks(JsonDocument.Parse(sheet.ToJsonString()).RootElement);

    [Fact]
    public void A_complete_sheet_lacks_nothing() => Assert.Empty(Lacks(Complete()));

    [Fact]
    public void A_sheet_of_figures_alone_is_refused_for_its_missing_save_and_gear()
    {
        var sheet = Complete();
        sheet.Remove("save");
        var lack = Assert.Single(Lacks(sheet));
        Assert.Contains("her save", lack, StringComparison.Ordinal);
        Assert.Contains("gear", lack, StringComparison.Ordinal);
    }

    public static TheoryData<string, string> Breaks() => new()
    {
        { "format", "a save of format" },
        { "account_name", "account's name" },
        { "character row", "her character row" },
        { "biota row", "her biota row" },
        { "attribute rows", "her attributes" },
        { "vital rows", "her vitals" },
        { "skill rows", "her skills" },
        { "the wand's row", "the biota row of the item" },
        { "the inventory list", "('inventory')" },
        { "a figure", "her figures' 'enchantments'" },
    };

    [Theory]
    [MemberData(nameof(Breaks))]
    public void Each_lack_is_named(string broken, string named)
    {
        var sheet = Complete();
        var save = sheet["save"]!.AsObject();
        var tables = save["tables"]!.AsObject();
        switch (broken)
        {
            case "format": save["format"] = SheetCheck.Format + 1; break;
            case "account_name": save.Remove("account_name"); break;
            case "character row": tables["character"] = new JsonArray(); break;
            case "biota row": tables["biota"] = new JsonArray(new JsonObject { ["id"] = Wand }); break;
            case "attribute rows": tables.Remove("biota_properties_attribute"); break;
            case "vital rows": tables["biota_properties_attribute_2nd"] = new JsonArray(new JsonObject { ["object_Id"] = Wand }); break;
            case "skill rows": tables.Remove("biota_properties_skill"); break;
            case "the wand's row": tables["biota"] = new JsonArray(new JsonObject { ["id"] = Her }); break;
            case "the inventory list": save.Remove("inventory"); break;
            case "a figure": sheet.Remove("enchantments"); break;
            default: throw new ArgumentException(broken);
        }

        Assert.Contains(Lacks(sheet), l => l.Contains(named, StringComparison.Ordinal));
    }
}

/// <summary>
/// The proof that a sheet stands in for her save: <c>fight-sim sheet --round-trip</c> writes the sheet of a saved character, builds her from it and writes it again (the same text), and fights one pack with
/// the her of the save and the her of the sheet from one seed (the same report, to the byte). It reads the shard (queries only) and needs the ACE build: <c>Tier=Tool</c>, lead-run. The character is
/// <c>BSD Mage</c>, a gate character whose save is only read (the baseline characters know no war spell, so they play no fight).
/// </summary>
public sealed class SheetRoundTripRunTests(Xunit.Abstractions.ITestOutputHelper output)
{
    [Fact]
    [Trait("Tier", "Tool")]
    public async Task A_sheet_written_from_a_save_fights_what_the_save_fights()
    {
        var file = Path.Combine(RepositoryFiles.Root, "cache", "fight-sim", "sheet-roundtrip", "bsd-mage.json");
        var info = new ProcessStartInfo("pwsh") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = RepositoryFiles.Root };
        foreach (var argument in new[] { "-NoProfile", "-File", RepositoryFiles.PathOf("tools", "fight-sim.ps1"), "sheet", "--round-trip", "--her", "BSD Mage", "--pack", "7179x1", "--healed-fights", "40", "--sheet-file", file })
        {
            info.ArgumentList.Add(argument);
        }

        using var process = Process.Start(info)!;
        var reading = process.StandardError.ReadToEndAsync();
        var report = await process.StandardOutput.ReadToEndAsync();
        var errors = await reading;
        await process.WaitForExitAsync();
        output.WriteLine(report);
        output.WriteLine(errors);

        Assert.True(process.ExitCode == 0, $"sheet --round-trip ended with {process.ExitCode}:\n{report}\n{errors}");
        Assert.Contains(report.Split('\n'), l => l.StartsWith("sheet round trip", StringComparison.Ordinal) && l.Contains(": identical", StringComparison.Ordinal));
        Assert.Contains(report.Split('\n'), l => l.StartsWith("fight on the sheet", StringComparison.Ordinal) && l.Contains(": identical", StringComparison.Ordinal));
    }
}
