using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using ACE.Server.Managers;
using ACE.Server.WorldObjects;

namespace Lifestone.FightSim;

/// <summary>
/// dungeon-fit (docs/dungeon-fit.md): her sheet as ACE holds it after the command line's stand-ins (<c>--wield</c>, <c>--set</c>, <c>--bars</c>), written as JSON in a fixed order: her level, attributes, vitals, skills, the
/// spells of her book, what she wields and her enchantments without the time they have left. Everything the fight simulator reads of her is in it, and nothing that changes while she stands still, so two runs that write
/// the same file meet the same her: tools\dungeon-fit.ps1 keys its cache by the file's figures. Last comes her save, the rows she was restored from, so a command can fight on the file (<c>--her-sheet</c>,
/// docs/fight-sim.md, "Her sheet as a file").
/// </summary>
internal static class Sheet
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static int Run(Options options)
    {
        if (options.LiveRoundTrip)
        {
            if (options.SheetFile is not { } output || options.Pack is null || options.HerSheet is null || File.Exists(output))
            {
                throw new ArgumentException("--live-round-trip needs --her-sheet FILE --sheet-file NEW_FILE --pack WCIDxN");
            }

            var player = World.RestoreHer(options);
            var before = Fight(options);
            var snapshot = ServerMod.LiveCharacter.Capture(player, AceOffline.SavedRowsOf(player.Name).AccountName, "test", 1, 0, "login");
            Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            File.WriteAllText(output, JsonSerializer.Serialize(snapshot, ServerMod.LiveCharacter.Json));
            Saves.SheetFile = output;
            AceOffline.ForgetSavedRows();
            var replay = options with { HerSheet = output };
            var restored = World.RestoreHer(replay);
            var same = JsonNode.DeepEquals(JsonSerializer.SerializeToNode(Figures(player)), JsonSerializer.SerializeToNode(Figures(restored)));
            var identical = before == Fight(replay);
            Console.WriteLine($"live snapshot: figures identical={same}, seeded fight identical={identical}");
            return same && identical ? 0 : 1;
        }

        if (options.RoundTrip)
        {
            return RoundTrip(options);
        }

        var json = Write(options);
        if (options.SheetFile is { } path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"sheet: {JsonNode.Parse(json)!["character"]} level {JsonNode.Parse(json)!["level"]} written to {path}"));
        }
        else
        {
            Console.WriteLine(json);
        }

        return 0;
    }

    /// <summary>Her figures a sheet records and a sheet's her is checked against (<see cref="SheetCheck.Figures"/>).</summary>
    public static object Figures(Player her) => new
    {
        attributes = her.Attributes.OrderBy(a => a.Key).Select(a => new { name = a.Key.ToString(), @base = a.Value.Base, current = a.Value.Current, ranks = a.Value.Ranks }),
        vitals = new[] { ("health", her.Health), ("stamina", her.Stamina), ("mana", her.Mana) }.Select(v => new { name = v.Item1, max = v.Item2.MaxValue, @base = v.Item2.Base, ranks = v.Item2.Ranks }),
        skills = her.Skills.Where(s => s.Value.AdvancementClass >= SkillAdvancementClass.Trained).OrderBy(s => s.Key)
            .Select(s => new { name = s.Key.ToString(), advancement = s.Value.AdvancementClass.ToString(), @base = s.Value.Base, current = s.Value.Current, ranks = (int)s.Value.Ranks }),
        spells = (her.Biota.PropertiesSpellBook?.Keys ?? []).Order(),
        wielded = her.EquippedObjects.Values.OrderBy(w => w.WeenieClassId).ThenBy(w => w.Name, StringComparer.Ordinal).Select(w => new { wcid = w.WeenieClassId, name = w.Name }),
        // Without the layer, the caster and the time: a rebuff gives a new layer and start time and the same effect, and the fight reads only the effect.
        enchantments = (her.Biota.PropertiesEnchantmentRegistry ?? []).Select(e => new { spell = e.SpellId, category = (int)e.SpellCategory, power = e.PowerLevel, stat_type = (uint)e.StatModType, stat_key = e.StatModKey, stat_value = e.StatModValue })
            .OrderBy(e => e.spell).ThenBy(e => e.stat_type).ThenBy(e => e.stat_key).ThenBy(e => e.stat_value),
    };

    /// <summary>The sheet of the her the options name, as JSON text.</summary>
    private static string Write(Options options)
    {
        var her = World.RestoreHer(options);
        var head = new
        {
            character = her.Name,
            level = her.Level ?? 0,
            stand_ins = new
            {
                set = options.Set,
                bars = options.Bars,
                wield = options.Wield,
                wear = options.Wear,
                with = options.With,
                quests = options.Quests,
                build = options.Build is null ? null : new { name = Lifestone.Client.Session.Mage.CharacterBuild.Parse(File.ReadAllText(options.Build)).Name, start = Lifestone.Client.Session.Mage.CharacterBuild.Parse(File.ReadAllText(options.Build)).StartLine, level = her.Level, buffs = options.BuildBuffs.ToString().ToLowerInvariant() },
            },
            portal_quests = World.PortalQuests(her, options.Quests),
            xp_modifier = her.GetXPAndLuminanceModifier(XpType.Kill) * PropertyManager.GetDouble("xp_modifier").Item,
        };
        var sheet = JsonSerializer.SerializeToNode(head)!.AsObject();
        foreach (var (name, value) in JsonSerializer.SerializeToNode(Figures(her))!.AsObject().ToList())
        {
            sheet[name] = value?.DeepClone();
        }

        var (rows, account) = AceOffline.SavedRowsOf(her.Name);
        sheet["save"] = JsonSerializer.SerializeToNode(Saves.Record(rows, account));
        return sheet.ToJsonString(Indented);
    }

    /// <summary>
    /// The proof that a sheet stands in for her save (docs/fight-sim.md, "Her sheet as a file"): the sheet of the her the options name is written to <c>--sheet-file</c>; a her built from that file writes it
    /// again, which must be the same text to the byte; then the fight <c>--pack</c> names (the matchup with her heals) is fought by the her of the save and by the her of the sheet, each from the same seed
    /// (<c>--seed</c>), and their reports must be the same to the byte. Exit 0 when both hold, 1 when either does not, with the first line that differs.
    /// </summary>
    private static int RoundTrip(Options options)
    {
        if (options.SheetFile is not { } path || options.Pack is null || Saves.SheetFile is not null)
        {
            throw new ArgumentException("sheet --round-trip needs --sheet-file FILE and --pack \"WCID x N,...\", and reads her from the shard or --save-dump (not --her-sheet)");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var written = Write(options);
        File.WriteAllText(path, written);
        var savedFight = Fight(options);

        Saves.SheetFile = path;
        AceOffline.ForgetSavedRows();
        var sheetOptions = options with { HerSheet = path };
        var again = Write(sheetOptions);
        File.WriteAllText(path + ".again.json", again);
        var sheetFight = Fight(sheetOptions);

        var same = Report("sheet round trip (written from her save, then from the her that sheet builds)", written, again);
        same &= Report(string.Create(CultureInfo.InvariantCulture, $"fight on the sheet (matchup --pack \"{options.Pack}\", seed {options.Seed}, the her of the save against the her of the sheet)"), savedFight, sheetFight);
        if (same)
        {
            File.Delete(path + ".again.json");
        }

        return same ? 0 : 1;

        static bool Report(string what, string a, string b)
        {
            if (a == b)
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what}: identical ({a.Length} characters)"));
                return true;
            }

            var x = a.Split('\n');
            var y = b.Split('\n');
            var i = 0;
            while (i < Math.Min(x.Length, y.Length) && x[i] == y[i])
            {
                i++;
            }

            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{what}: DIFFERENT at line {i + 1}:\n  save:  {(i < x.Length ? x[i] : "(end)")}\n  sheet: {(i < y.Length ? y[i] : "(end)")}"));
            return false;
        }
    }

    /// <summary>The report of the matchup with her heals, captured, ACE's rolls started from the options' seed.</summary>
    private static string Fight(Options options)
    {
        var was = Console.Out;
        using var text = new StringWriter(CultureInfo.InvariantCulture);
        Console.SetOut(text);
        try
        {
            AceRandom.Start(options.Seed);
            Commands.MatchupPack(options);
        }
        finally
        {
            Console.SetOut(was);
        }

        return text.ToString();
    }
}
