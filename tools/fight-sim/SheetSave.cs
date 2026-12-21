using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Lifestone.ServerMod;
using ACE.Database;
using ACE.Database.Entity;
using ACE.Database.Models.Shard;

namespace Lifestone.FightSim;

/// <summary>
/// Where her saved rows come from (docs/fight-sim.md, "Her sheet as a file"): the shard database (the default), a sheet file's save (<c>--her-sheet</c>), or a shard backup (<c>--save-dump</c>). Each gives the
/// same three things ACE's login restore takes (her biota row, the biotas she holds, her character row), so the her every command fights is built by the same constructor whatever the source.
/// </summary>
internal static class Saves
{
    /// <summary>A sheet file whose save she is built from, or null.</summary>
    public static string? SheetFile { get; set; }

    /// <summary>A shard backup she is read from, or null.</summary>
    public static string? DumpFile { get; set; }

    /// <summary>Her rows and where they were first read (a sheet keeps its save's source: the rows are the same).</summary>
    public sealed record Rows(Biota Row, PossessedBiotas Possessions, Character Character, string? AccountName, string Source);

    /// <summary>The character a sheet file names, for a command given no <c>--her</c>.</summary>
    public static string? SheetCharacter() => SheetFile is null ? null : Parse(SheetFile).RootElement.GetProperty("character").GetString();

    /// <summary>Her rows from the source in force.</summary>
    public static Rows Read(string name)
    {
        if (SheetFile is { } sheet)
        {
            return FromSheet(sheet, name);
        }

        if (DumpFile is { } dump)
        {
            var (tables, id, inventory, wielded) = SaveRows.FromDump(dump, name);
            return Build(tables, id, inventory, wielded, accountName: null, $"the shard backup {Path.GetFileName(dump)}", dump);
        }

        var shard = new ShardDatabase();
        var stub = shard.GetCharacterStubByName(name) ?? throw new ArgumentException($"no character named '{name}' in the shard database (deleted characters do not count)");
        var character = shard.GetCharacter(stub.Id);
        var row = shard.GetBiota(stub.Id, doNotAddToCache: true) ?? throw new ArgumentException($"the character '{name}' has no saved row");
        return new Rows(row, shard.GetPossessedBiotasInParallel(stub.Id), character, null, "the shard database");
    }

    /// <summary>The save a sheet file records: her rows as ACE's restore took them, the ids of what she carries and wields in the order ACE read them, and her account's name.</summary>
    public static object Record(Rows rows, string accountName) => new
    {
        format = SheetCheck.Format,
        source = rows.Source,
        character_id = rows.Character.Id,
        account_name = accountName,
        inventory = rows.Possessions.Inventory.Select(b => b.Id),
        wielded = rows.Possessions.WieldedItems.Select(b => b.Id),
        tables = SaveRows.FromModels([rows.Character, rows.Row, .. rows.Possessions.Inventory, .. rows.Possessions.WieldedItems]),
    };

    private static readonly Dictionary<string, JsonDocument> Files = new(StringComparer.OrdinalIgnoreCase);

    private static JsonDocument Parse(string path)
    {
        if (!Files.TryGetValue(path, out var doc))
        {
            if (!File.Exists(path))
            {
                throw new ArgumentException($"--her-sheet: no file {path}");
            }

            Files[path] = doc = JsonDocument.Parse(File.ReadAllText(path));
        }

        return doc;
    }

    /// <summary>A sheet file's save, refused by name when it lacks what a fight needs (<see cref="SheetCheck.Lacks"/>) or names another character.</summary>
    private static Rows FromSheet(string path, string name)
    {
        var root = Parse(path).RootElement;
        if (root.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.String && format.GetString() == LiveCharacter.Version)
        {
            var live = root.Deserialize<LiveCharacter>(LiveCharacter.Json) ?? throw new ArgumentException("Empty snapshot");
            var owner = live.Validate(name);
            return new Rows(live.PlayerRow, new PossessedBiotas([.. live.Inventory], [.. live.Wielded]), owner, live.AccountName, LiveCharacter.Version);
        }

        var lacks = SheetCheck.Lacks(root);
        if (lacks.Count > 0)
        {
            throw new ArgumentException($"--her-sheet {path} lacks what a fight needs: {string.Join("; ", lacks)}. Write the sheet again from her save (fight-sim sheet --sheet-file, or --save-dump from a shard backup)");
        }

        var character = root.GetProperty("character").GetString();
        if (!string.Equals(character, name, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"--her-sheet {path} is the sheet of '{character}', not of '{name}'");
        }

        var save = root.GetProperty("save");
        var tables = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.Ordinal);
        foreach (var table in save.GetProperty("tables").EnumerateObject())
        {
            tables[table.Name] = [.. table.Value.EnumerateArray().Select(r => r.EnumerateObject().ToDictionary(c => c.Name, c => (object?)c.Value.Clone(), StringComparer.Ordinal))];
        }

        static List<uint> Ids(JsonElement list) => [.. list.EnumerateArray().Select(e => e.GetUInt32())];
        return Build(tables, save.GetProperty("character_id").GetUInt32(), Ids(save.GetProperty("inventory")), Ids(save.GetProperty("wielded")), save.GetProperty("account_name").GetString(),
            save.GetProperty("source").GetString() ?? "a sheet", path);
    }

    private static Rows Build(Dictionary<string, List<Dictionary<string, object?>>> tables, uint id, List<uint> inventory, List<uint> wielded, string? accountName, string source, string file)
    {
        var made = SaveRows.ToModels(tables);
        var biota = SaveRows.TableOf<Biota>();
        Biota Of(uint b) => made.TryGetValue(biota + "|" + SaveRows.KeyText(b), out var o) ? (Biota)o : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{file} holds no biota row 0x{b:X8}"));
        var character = made.TryGetValue(SaveRows.TableOf<Character>() + "|" + SaveRows.KeyText(id), out var c) ? (Character)c
            : throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"{file} holds no character row 0x{id:X8}"));
        return new Rows(Of(id), new PossessedBiotas([.. inventory.Select(Of)], [.. wielded.Select(Of)]), character, accountName, source);
    }

    /// <summary>
    /// The figures of <paramref name="her"/> that a sheet file records (<see cref="SheetCheck.Figures"/>), compared with the file's: a her built from a sheet must be the her it records, so a sheet written
    /// with stand-ins and read without them (or the other way) is refused, naming each figure that differs.
    /// </summary>
    public static void CheckFigures(ACE.Server.WorldObjects.Player her, string path)
    {
        if (Parse(path).RootElement.TryGetProperty("format", out var format) && format.ValueKind == JsonValueKind.String && format.GetString() == LiveCharacter.Version)
        {
            // This format is the unmodified server state, before any requested stand-ins.
            return;
        }

        var recorded = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var built = JsonSerializer.SerializeToNode(Sheet.Figures(her))!.AsObject();
        var differ = new List<string>();
        foreach (var figure in SheetCheck.Figures)
        {
            var a = recorded[figure];
            var b = built[figure];
            if (!JsonNode.DeepEquals(a, b))
            {
                differ.Add($"{figure} ({First(a, b)})");
            }
        }

        if (differ.Count > 0)
        {
            var stand = recorded["stand_ins"]?.ToJsonString() ?? "none";
            throw new ArgumentException($"--her-sheet {path}: the her its save builds, with this command's stand-ins, differs from the figures it records in: {string.Join("; ", differ)}. It was written with the stand-ins {stand}: pass the same ones");
        }

        static string First(JsonNode? a, JsonNode? b)
        {
            var x = a is JsonArray xa ? xa.Select(n => n?.ToJsonString() ?? "null").ToList() : [a?.ToJsonString() ?? "null"];
            var y = b is JsonArray ya ? ya.Select(n => n?.ToJsonString() ?? "null").ToList() : [b?.ToJsonString() ?? "null"];
            for (var i = 0; i < Math.Max(x.Count, y.Count); i++)
            {
                var (p, q) = (i < x.Count ? x[i] : "none", i < y.Count ? y[i] : "none");
                if (p != q)
                {
                    return $"the sheet {p}, built {q}";
                }
            }

            return "the same entries, in another order";
        }
    }
}
