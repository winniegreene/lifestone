using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ACE.Database.Models.Shard;
using ACE.Entity.Enum;
using ACE.Entity.Enum.Properties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Lifestone.FightSim;

/// <summary>
/// A character's shard rows as tables of columns, the shape the shard database and its backups hold them in, turned into ACE's own shard model objects and back. The mapping is read from ACE's
/// ShardDbContext model (each entity's table, columns, primary key and foreign keys), so no table or column is typed here: a row reads back into the object ACE's own query would have built (docs/fight-sim.md,
/// "Her sheet as a file").
/// </summary>
internal static class SaveRows
{
    private static IModel? _model;

    /// <summary>ACE's shard model: building it reads only the configuration (the server version is asked once, a query).</summary>
    private static IModel Model
    {
        get
        {
            if (_model is null)
            {
                using var context = new ShardDbContext();
                _model = context.Model;
            }

            return _model;
        }
    }

    private static Dictionary<string, IEntityType>? _byTable;

    private static Dictionary<string, IEntityType> ByTable => _byTable ??= Model.GetEntityTypes().Where(e => e.GetTableName() is not null).ToDictionary(e => e.GetTableName()!, StringComparer.Ordinal);

    /// <summary>The rows of <paramref name="roots"/> and of every row they hold (each navigation from a principal to its dependents), table by table, in the order the objects hold them; a row reached twice is written once.</summary>
    public static SortedDictionary<string, List<SortedDictionary<string, object?>>> FromModels(IEnumerable<object> roots)
    {
        var tables = new SortedDictionary<string, List<SortedDictionary<string, object?>>>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Visit(object o)
        {
            var type = Model.FindEntityType(o.GetType()) ?? throw new InvalidOperationException($"{o.GetType().Name} is not an entity of ACE's shard model");
            var table = type.GetTableName()!;
            var row = new SortedDictionary<string, object?>(StringComparer.Ordinal);
            foreach (var p in type.GetProperties())
            {
                row[p.GetColumnName()] = p.GetGetter().GetClrValue(o);
            }

            if (!seen.Add(table + "|" + KeyOf(type, c => row[c])))
            {
                return;
            }

            if (!tables.TryGetValue(table, out var rows))
            {
                tables[table] = rows = [];
            }

            rows.Add(row);
            foreach (var n in type.GetNavigations().Where(n => !n.IsOnDependent))
            {
                switch (n.GetGetter().GetClrValue(o))
                {
                    case IEnumerable many when n.IsCollection:
                        foreach (var d in many)
                        {
                            Visit(d);
                        }

                        break;
                    case { } one:
                        Visit(one);
                        break;
                }
            }
        }

        foreach (var root in roots)
        {
            Visit(root);
        }

        return tables;
    }

    /// <summary>
    /// The objects of <paramref name="tables"/>, built as ACE's query builds them: each row an object of its table's entity, each column set on its property, and each object added to the navigation of the
    /// principal its foreign key names (when that principal's row is among the tables). A table ACE's model does not hold, or a column its entity lacks or a row leaves out, is refused by name.
    /// </summary>
    /// <returns>Each object by its table and its primary key's text (<see cref="KeyText"/>).</returns>
    public static Dictionary<string, object> ToModels(IReadOnlyDictionary<string, List<Dictionary<string, object?>>> tables)
    {
        var made = new Dictionary<string, object>(StringComparer.Ordinal);
        var order = new List<(IEntityType Type, object Row)>();
        foreach (var (table, rows) in tables)
        {
            if (!ByTable.TryGetValue(table, out var type))
            {
                throw new ArgumentException($"the table '{table}' is not in ACE's shard model");
            }

            foreach (var row in rows)
            {
                var o = Activator.CreateInstance(type.ClrType) ?? throw new InvalidOperationException($"{type.ClrType.Name} could not be made");
                foreach (var p in type.GetProperties())
                {
                    var column = p.GetColumnName();
                    if (!row.TryGetValue(column, out var raw))
                    {
                        throw new ArgumentException($"a row of '{table}' has no column '{column}'");
                    }

                    (p.PropertyInfo ?? throw new InvalidOperationException($"{type.ClrType.Name}.{p.Name} has no property to set")).SetValue(o, SaveCell.To(p.ClrType, raw, $"{table}.{column}"));
                }

                made[table + "|" + KeyOf(type, c => ValueOf(type, o, c))] = o;
                order.Add((type, o));
            }
        }

        foreach (var (type, o) in order)
        {
            foreach (var fk in type.GetForeignKeys())
            {
                var values = fk.Properties.Select(p => p.GetGetter().GetClrValue(o)).ToArray();
                if (values.Any(v => v is null))
                {
                    continue;
                }

                var key = fk.PrincipalEntityType.GetTableName() + "|" + string.Join(",", values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));
                if (!made.TryGetValue(key, out var principal))
                {
                    continue; // a row naming a principal outside the save (an allegiance to another character)
                }

                if (fk.PrincipalToDependent is { } down)
                {
                    if (down.IsCollection)
                    {
                        down.GetCollectionAccessor()!.Add(principal, o, forMaterialization: false);
                    }
                    else
                    {
                        down.PropertyInfo!.SetValue(principal, o);
                    }
                }

                fk.DependentToPrincipal?.PropertyInfo?.SetValue(o, principal);
            }
        }

        return made;
    }

    private static object? ValueOf(IEntityType type, object o, string column) => type.GetProperties().First(x => x.GetColumnName() == column).GetGetter().GetClrValue(o);

    /// <summary>The text of a row's primary key: its columns' values in the key's order, separated by commas.</summary>
    public static string KeyText(params object[] values) => string.Join(",", values.Select(v => Convert.ToString(v, CultureInfo.InvariantCulture)));

    private static string KeyOf(IEntityType type, Func<string, object?> column) =>
        string.Join(",", (type.FindPrimaryKey() ?? throw new InvalidOperationException($"{type.ClrType.Name} has no primary key")).Properties.Select(p => Convert.ToString(column(p.GetColumnName()), CultureInfo.InvariantCulture)));

    /// <summary>The table ACE's model maps <typeparamref name="T"/> to.</summary>
    public static string TableOf<T>() => Model.FindEntityType(typeof(T))?.GetTableName() ?? throw new InvalidOperationException($"{typeof(T).Name} is not in ACE's shard model");

    /// <summary>The column ACE's model maps <typeparamref name="T"/>'s property <paramref name="property"/> to.</summary>
    public static string ColumnOf<T>(string property) =>
        Model.FindEntityType(typeof(T))?.FindProperty(property)?.GetColumnName() ?? throw new InvalidOperationException($"{typeof(T).Name}.{property} is not in ACE's shard model");

    /// <summary>
    /// The rows of the character named <paramref name="name"/> (not deleted) in a shard backup made by mariadb-dump (<c>server\runtime\backups\*.sql</c>): her character row and its rows, her biota and its
    /// rows, and the biotas she holds as ACE's reads pick them (ShardDatabase.GetPossessedBiotasInParallel: her Container rows and, for a container among them, its own; her Wielder rows). The file is read,
    /// never run.
    /// </summary>
    /// <returns>The rows, her id, and the ids of her inventory and of what she wields, each in id order.</returns>
    public static (Dictionary<string, List<Dictionary<string, object?>>> Tables, uint Id, List<uint> Inventory, List<uint> Wielded) FromDump(string path, string name)
    {
        var all = DumpFile.Read(path);
        List<Dictionary<string, object?>> Rows(string table) => all.TryGetValue(table, out var r) ? r : throw new ArgumentException($"the backup {path} holds no table '{table}'");
        uint U(object? raw, string what) => (uint)SaveCell.To(typeof(uint), raw, what)!;

        var characterTable = TableOf<Character>();
        var nameColumn = ColumnOf<Character>(nameof(Character.Name));
        var deletedColumn = ColumnOf<Character>(nameof(Character.IsDeleted));
        var idColumn = ColumnOf<Character>(nameof(Character.Id));
        var hers = Rows(characterTable).Where(r => (string?)SaveCell.To(typeof(string), r[nameColumn], "name") == name && !(bool)SaveCell.To(typeof(bool), r[deletedColumn], "is_Deleted")!).ToList();
        if (hers.Count != 1)
        {
            throw new ArgumentException($"the backup {path} holds {hers.Count} characters named '{name}' that are not deleted");
        }

        var id = U(hers[0][idColumn], "character id");
        var iidTable = TableOf<BiotaPropertiesIID>();
        var (iidObject, iidType, iidValue) = (ColumnOf<BiotaPropertiesIID>(nameof(BiotaPropertiesIID.ObjectId)), ColumnOf<BiotaPropertiesIID>(nameof(BiotaPropertiesIID.Type)), ColumnOf<BiotaPropertiesIID>(nameof(BiotaPropertiesIID.Value)));
        var biotaTable = TableOf<Biota>();
        var (biotaId, biotaType) = (ColumnOf<Biota>(nameof(Biota.Id)), ColumnOf<Biota>(nameof(Biota.WeenieType)));
        var typeOf = Rows(biotaTable).ToDictionary(r => U(r[biotaId], "biota id"), r => (int)SaveCell.To(typeof(int), r[biotaType], "weenie_Type")!);
        List<uint> Holding(PropertyInstanceId how, uint holder) =>
            [.. Rows(iidTable).Where(r => U(r[iidType], "iid type") == (uint)how && U(r[iidValue], "iid value") == holder).Select(r => U(r[iidObject], "iid object")).Where(typeOf.ContainsKey).Order()];
        var inventory = new List<uint>();
        foreach (var item in Holding(PropertyInstanceId.Container, id))
        {
            inventory.Add(item);
            if (typeOf[item] == (int)WeenieType.Container)
            {
                inventory.AddRange(Holding(PropertyInstanceId.Container, item));
            }
        }

        var wielded = Holding(PropertyInstanceId.Wielder, id);
        var biotas = new HashSet<uint>([id, .. inventory, .. wielded]);

        // Her rows: the character's and the biotas', then every row whose foreign key names one of them, until no table adds a row (an emote's actions hang from the emote).
        var picked = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.Ordinal)
        {
            [characterTable] = hers,
            [biotaTable] = [.. Rows(biotaTable).Where(r => biotas.Contains(U(r[biotaId], "biota id")))],
        };
        var keys = new HashSet<string>(StringComparer.Ordinal);
        void Index(string table, IEnumerable<Dictionary<string, object?>> rows)
        {
            var type = ByTable[table];
            foreach (var r in rows)
            {
                keys.Add(table + "|" + KeyOf(type, c => SaveCell.Text(r[c])));
            }
        }

        Index(characterTable, picked[characterTable]);
        Index(biotaTable, picked[biotaTable]);
        for (var added = true; added;)
        {
            added = false;
            foreach (var (table, type) in ByTable)
            {
                if (picked.ContainsKey(table) || !all.TryGetValue(table, out var rows))
                {
                    continue;
                }

                var fks = type.GetForeignKeys().ToList();
                var principalsKnown = fks.Count > 0 && fks.All(fk => picked.ContainsKey(fk.PrincipalEntityType.GetTableName()!) || !all.ContainsKey(fk.PrincipalEntityType.GetTableName()!));
                if (!principalsKnown)
                {
                    continue;
                }

                var mine = rows.Where(r => fks.Any(fk => keys.Contains(fk.PrincipalEntityType.GetTableName() + "|" + string.Join(",", fk.Properties.Select(p => SaveCell.Text(r[p.GetColumnName()])))))).ToList();
                picked[table] = mine;
                Index(table, mine);
                added = true;
            }
        }

        return (picked, id, inventory, wielded);
    }
}

/// <summary>A cell of a saved row (a JSON value, a backup's token, or a value ACE's model holds) turned into the type of the property it is for.</summary>
internal static class SaveCell
{
    /// <summary>A value of a backup: NULL, a quoted string's bytes, or an unquoted token's text (a number, a hex or bit literal).</summary>
    public sealed record Dump(byte[]? Bytes, bool Quoted);

    /// <summary>The cell's text, as a key compares it.</summary>
    public static string Text(object? raw) => raw switch
    {
        null => string.Empty,
        Dump { Bytes: null } => string.Empty,
        Dump d => Encoding.UTF8.GetString(d.Bytes),
        JsonElement { ValueKind: JsonValueKind.String } e => e.GetString()!,
        JsonElement e => e.GetRawText(),
        _ => Convert.ToString(raw, CultureInfo.InvariantCulture) ?? string.Empty,
    };

    public static object? To(Type type, object? raw, string what)
    {
        var target = Nullable.GetUnderlyingType(type) ?? type;
        var nullable = !type.IsValueType || target != type;
        switch (raw)
        {
            case null or Dump { Bytes: null } or JsonElement { ValueKind: JsonValueKind.Null }:
                return nullable ? null : throw new ArgumentException($"{what} is null, and ACE's model needs a {target.Name}");
            case JsonElement e when target == typeof(byte[]):
                return e.GetBytesFromBase64();
            case JsonElement e when target == typeof(string):
                return e.GetString();
            case JsonElement e when target == typeof(bool):
                return e.ValueKind is JsonValueKind.True or JsonValueKind.False ? e.GetBoolean() : e.GetRawText() != "0";
            case JsonElement e:
                return Parse(target, e.GetRawText(), what);
            case Dump d when target == typeof(byte[]):
                return d.Quoted ? d.Bytes : HexBytes(Encoding.ASCII.GetString(d.Bytes!));
            case Dump d when target == typeof(string):
                return Encoding.UTF8.GetString(d.Bytes!);
            case Dump d when target == typeof(bool):
                return d.Quoted ? d.Bytes!.Length > 0 && d.Bytes[0] != 0 && d.Bytes[0] != (byte)'0' : Number(Encoding.ASCII.GetString(d.Bytes!)) != "0";
            case Dump d:
                return Parse(target, Number(Encoding.ASCII.GetString(d.Bytes!)), what);
            default:
                return target.IsInstanceOfType(raw) ? raw : Convert.ChangeType(raw, target, CultureInfo.InvariantCulture);
        }
    }

    // A backup writes a bit column as b'1' or 0x01: its number.
    private static string Number(string token) =>
        token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? ulong.Parse(token.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
        : token.StartsWith("b'", StringComparison.OrdinalIgnoreCase) ? Convert.ToUInt64(token[2..^1], 2).ToString(CultureInfo.InvariantCulture)
        : token;

    private static byte[] HexBytes(string token) => token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? Convert.FromHexString(token[2..]) : Encoding.UTF8.GetBytes(token);

    private static object Parse(Type target, string text, string what)
    {
        var c = CultureInfo.InvariantCulture;
        try
        {
            return Type.GetTypeCode(target) switch
            {
                TypeCode.Byte => byte.Parse(text, c),
                TypeCode.SByte => sbyte.Parse(text, c),
                TypeCode.Int16 => short.Parse(text, c),
                TypeCode.UInt16 => ushort.Parse(text, c),
                TypeCode.Int32 => int.Parse(text, c),
                TypeCode.UInt32 => uint.Parse(text, c),
                TypeCode.Int64 => long.Parse(text, c),
                TypeCode.UInt64 => ulong.Parse(text, c),
                TypeCode.Single => float.Parse(text, NumberStyles.Float, c),
                TypeCode.Double => double.Parse(text, NumberStyles.Float, c),
                TypeCode.Decimal => decimal.Parse(text, NumberStyles.Float, c),
                TypeCode.DateTime => DateTime.Parse(text.Trim('"'), c, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                _ => throw new ArgumentException($"{what}: ACE's model holds a {target.Name}, which a saved row cannot give"),
            };
        }
        catch (FormatException)
        {
            throw new ArgumentException($"{what}: '{text}' is not a {target.Name}");
        }
    }
}

/// <summary>A mariadb-dump file read as tables: each CREATE TABLE's column names and each INSERT's rows (<see cref="SaveCell.Dump"/> values). Nothing in it is run.</summary>
internal static class DumpFile
{
    public static Dictionary<string, List<Dictionary<string, object?>>> Read(string path)
    {
        // Latin-1 maps each byte to one char, so a quoted string's bytes come back exactly (a blob's, or UTF-8 text's).
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(path));
        var columns = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var tables = new Dictionary<string, List<Dictionary<string, object?>>>(StringComparer.Ordinal);
        const string Create = "CREATE TABLE `", Insert = "INSERT INTO `";
        for (var at = text.IndexOf(Create, StringComparison.Ordinal); at >= 0; at = text.IndexOf(Create, at + 1, StringComparison.Ordinal))
        {
            var nameEnd = text.IndexOf('`', at + Create.Length);
            var name = text[(at + Create.Length)..nameEnd];
            var list = new List<string>();
            foreach (var line in text[(text.IndexOf('\n', nameEnd) + 1)..text.IndexOf("\n)", nameEnd, StringComparison.Ordinal)].Split('\n'))
            {
                var t = line.Trim();
                if (t.StartsWith('`'))
                {
                    list.Add(t[1..t.IndexOf('`', 1)]);
                }
            }

            columns[name] = list;
        }

        for (var at = text.IndexOf(Insert, StringComparison.Ordinal); at >= 0; at = text.IndexOf(Insert, at + 1, StringComparison.Ordinal))
        {
            var nameEnd = text.IndexOf('`', at + Insert.Length);
            var name = text[(at + Insert.Length)..nameEnd];
            var names = columns.TryGetValue(name, out var c) ? c : throw new ArgumentException($"{path}: rows of '{name}' come before its CREATE TABLE");
            if (!tables.TryGetValue(name, out var rows))
            {
                tables[name] = rows = [];
            }

            var i = text.IndexOf("VALUES", nameEnd, StringComparison.Ordinal) + "VALUES".Length;
            while (true)
            {
                i = Skip(text, i);
                if (text[i] != '(')
                {
                    throw new ArgumentException($"{path}: a row of '{name}' does not open with '(' at {i}");
                }

                var row = new Dictionary<string, object?>(StringComparer.Ordinal);
                var n = 0;
                i++;
                while (true)
                {
                    i = Skip(text, i);
                    var value = Value(text, ref i);
                    if (n >= names.Count)
                    {
                        throw new ArgumentException($"{path}: a row of '{name}' has more values than its {names.Count} columns");
                    }

                    row[names[n++]] = value;
                    i = Skip(text, i);
                    if (text[i] == ',')
                    {
                        i++;
                        continue;
                    }

                    if (text[i] != ')')
                    {
                        throw new ArgumentException($"{path}: a row of '{name}' has '{text[i]}' after a value at {i}");
                    }

                    i++;
                    break;
                }

                if (n != names.Count)
                {
                    throw new ArgumentException($"{path}: a row of '{name}' has {n} values for {names.Count} columns");
                }

                rows.Add(row);
                i = Skip(text, i);
                if (text[i] == ',')
                {
                    i++;
                    continue;
                }

                if (text[i] == ';')
                {
                    break;
                }

                throw new ArgumentException($"{path}: '{text[i]}' after a row of '{name}' at {i}");
            }
        }

        return tables;
    }

    private static int Skip(string text, int i)
    {
        while (char.IsWhiteSpace(text[i]))
        {
            i++;
        }

        return i;
    }

    private static SaveCell.Dump? Value(string text, ref int i)
    {
        if (string.CompareOrdinal(text, i, "NULL", 0, 4) == 0)
        {
            i += 4;
            return new SaveCell.Dump(null, false);
        }

        if (string.CompareOrdinal(text, i, "_binary ", 0, 8) == 0)
        {
            i += 8;
        }

        if (text[i] == '\'')
        {
            var bytes = new List<byte>();
            for (i++; ; i++)
            {
                var ch = text[i];
                if (ch == '\'')
                {
                    if (text[i + 1] == '\'')
                    {
                        bytes.Add((byte)'\'');
                        i++;
                        continue;
                    }

                    i++;
                    return new SaveCell.Dump([.. bytes], true);
                }

                if (ch == '\\')
                {
                    var e = text[++i];
                    switch (e)
                    {
                        case '0': bytes.Add(0); break;
                        case 'b': bytes.Add(8); break;
                        case 'n': bytes.Add(10); break;
                        case 'r': bytes.Add(13); break;
                        case 't': bytes.Add(9); break;
                        case 'Z': bytes.Add(26); break;
                        case '%' or '_': bytes.Add((byte)'\\'); bytes.Add((byte)e); break;
                        default: bytes.Add((byte)e); break;
                    }

                    continue;
                }

                bytes.Add((byte)ch);
            }
        }

        var start = i;
        if (text[i] is 'b' or 'B' && text[i + 1] == '\'')
        {
            i = text.IndexOf('\'', i + 2) + 1;
        }
        else
        {
            while (text[i] != ',' && text[i] != ')' && !char.IsWhiteSpace(text[i]))
            {
                i++;
            }
        }

        return new SaveCell.Dump(Encoding.ASCII.GetBytes(text[start..i]), false);
    }
}
