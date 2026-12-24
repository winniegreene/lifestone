using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lifestone.Client.Session.Vitals;

namespace Lifestone.Client.Session.Grounds;

/// <summary>What a character without a heal of its own carries for its health and its stamina.</summary>
public enum RemedyKind
{
    /// <summary>A healing kit.</summary>
    Kit,

    /// <summary>A drink that gives stamina back.</summary>
    Stamina,

    /// <summary>A drink that gives health back.</summary>
    Health,
}

/// <summary>A healing kit or a drink that a healer sells, a corpse can hold or a quest gives.</summary>
/// <param name="Wcid">Its weenie class id.</param>
/// <param name="Name">Its name.</param>
/// <param name="Kind">What it is carried for.</param>
/// <param name="Value">Its value: the price follows it and the healer's rate.</param>
/// <param name="Burden">Its burden.</param>
/// <param name="Boost">Its BoostValue: what a drink gives back, and what a kit adds to the Healing skill.</param>
/// <param name="Uses">The uses of a new kit; 1 for a drink.</param>
/// <param name="Factor">A kit's HealkitMod; 1 for a drink.</param>
public sealed record RemedyWare(uint Wcid, string Name, RemedyKind Kind, int Value, int Burden, int Boost, int Uses, double Factor)
{
    /// <summary>The ware as the heal rules read one in the pack.</summary>
    public Remedy AsRemedy() => new(0, Name, Kind == RemedyKind.Kit, Kind == RemedyKind.Stamina ? Remedies.Stamina : Remedies.Health, Boost, Factor, Uses);

    /// <summary>What the record of his use counts for <paramref name="pieces"/> new ones: a kit's uses, a drink itself.</summary>
    public int UnitsOf(int pieces) => pieces * Uses;
}

/// <summary>
/// Who sells healing kits and drinks in the home towns, <c>Grounds/healers.json</c>: each number's SELECT is a row of its <c>sources</c>. A ground gets those of its home town at load (<see cref="HuntingGround.Healers"/>),
/// so no ground's file names them. docs/hazzard.md, "What he carries".
/// </summary>
public sealed class HealerCatalog
{
    /// <summary>The embedded file's logical name (Lifestone.Client.csproj).</summary>
    internal const string ResourceName = "Lifestone.Client.Session.Grounds.healers.json";

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerOptions.Strict)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter<RemedyKind>(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: false) },
    };

    private static readonly Lazy<HealerCatalog> Loaded = new(static () =>
    {
        using var stream = typeof(HealerCatalog).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"the healer catalog is not embedded ({ResourceName}; Lifestone.Client.csproj)");
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    });

    private readonly FrozenDictionary<uint, RemedyWare> _wares;
    private readonly FrozenDictionary<string, IReadOnlyList<GroundVendor>> _towns;

    private HealerCatalog(IReadOnlyList<RemedyWare> wares, FrozenDictionary<string, IReadOnlyList<GroundVendor>> towns)
    {
        Wares = wares;
        _wares = wares.ToFrozenDictionary(w => w.Wcid);
        _towns = towns;
    }

    /// <summary>The embedded catalog.</summary>
    public static HealerCatalog Default => Loaded.Value;

    /// <summary>Every kit and drink the file knows, in its order: what a healer sells, what only a corpse holds, and the kits of quests. The use of a kit that is not here is not measured.</summary>
    public IReadOnlyList<RemedyWare> Wares { get; }

    /// <summary>The ware of <paramref name="wcid"/>, or null.</summary>
    public RemedyWare? Ware(uint wcid) => _wares.GetValueOrDefault(wcid);

    /// <summary>The healers of <paramref name="town"/> with their wares and prices. They buy nothing here: a healer who buys loot is a vendor of the ground's file.</summary>
    public IReadOnlyList<GroundVendor> VendorsIn(string town) => _towns.GetValueOrDefault(town) ?? [];

    /// <summary>Parses <paramref name="json"/>; a field that is missing, unknown or out of range fails with its name.</summary>
    internal static HealerCatalog Parse(string json)
    {
        var file = JsonSerializer.Deserialize<CatalogFile>(json, Strict) ?? throw new InvalidOperationException("healers.json is empty");
        foreach (var needed in new[] { "wares", "factor", "sells", "sell_rate", "places" })
        {
            if (!file.Sources.TryGetValue(needed, out var source) || source.Length == 0)
            {
                throw new InvalidOperationException($"healers.json $.sources.{needed} is missing: every number has its row");
            }
        }

        if (file.Wares.FirstOrDefault(w => w.Value <= 0 || w.Burden <= 0 || w.Boost < 0 || w.Uses <= 0 || w.Factor <= 0) is { } wrong)
        {
            throw new InvalidOperationException($"healers.json: {wrong.Name} has a number out of range");
        }

        var wares = file.Wares.ToDictionary(w => w.Wcid);
        var towns = file.Healers.GroupBy(h => h.Town, StringComparer.Ordinal)
            .ToFrozenDictionary(g => g.Key, g => (IReadOnlyList<GroundVendor>)[.. g.Select(h => VendorOf(h, wares))], StringComparer.Ordinal);
        return new HealerCatalog(file.Wares, towns);
    }

    private static GroundVendor VendorOf(HealerRow h, Dictionary<uint, RemedyWare> wares)
    {
        var cell = Hex(h.Cell);
        return new GroundVendor(h.Name, h.Wcid, Hex(h.Guid), cell, new Vector3(h.X, h.Y, h.Z), cell, null, 0, [.. h.Sells.Select(w => wares[w]).Select(w => new VendorWare(w.Wcid, w.Name, PriceOf(w.Value, h.SellRate)))]);
    }

    /// <summary>ACE's sell price of one ware (<c>Vendor.cs</c> <c>GetSellCost</c>, 577-585 @95ef426d).</summary>
    private static int PriceOf(int value, double rate) => Math.Max(1, (int)Math.Ceiling((rate * value) - 0.1));

    private static uint Hex(string text) => text.StartsWith("0x", StringComparison.Ordinal) && uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
        ? v
        : throw new InvalidOperationException($"healers.json: '{text}' is no hex number");

    private sealed record CatalogFile(Dictionary<string, string> Sources, IReadOnlyList<RemedyWare> Wares, IReadOnlyList<HealerRow> Healers);

    private sealed record HealerRow(uint Wcid, string Name, double SellRate, string Town, string Guid, string Cell, float X, float Y, float Z, IReadOnlyList<uint> Sells);
}
