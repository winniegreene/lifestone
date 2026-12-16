using System.Globalization;
using System.Text.Json.Nodes;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Data.Dat;
using Lifestone.Data.Magic;

namespace Lifestone.Mcp.Tools;

/// <summary>
/// <c>sheet section=examine</c> for a piece Koji holds for her (docs/gear-page.md, "Koji's pieces"): her game holds no such object, so the sheet is
/// built from his own appraisal of it, written whole into his inventory file, through the item window's own lines.
/// </summary>
public sealed partial class McpTools
{
    private Func<uint, SpellInfo?>? _kojiSpells;
    private bool _kojiSpellsTried;

    // The examine sheet of one of Koji's pieces banked for her; null when the guid is not one (the desk answers then).
    private ToolAnswer? KojiSheet(string guid, JsonObject args, bool whole)
    {
        var (status, _) = Picture();
        if (_bot?.Inventory() is not { } inventory || Str(F(status, "character", "guid")) is not { } her)
        {
            return null;
        }

        var item = (inventory["items"] as JsonArray ?? []).OfType<JsonObject>().FirstOrDefault(i =>
            Str(i["kind"]) == "banked"
            && string.Equals(Str(i["guid"]), guid, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Str(F(i, "banked", "giver_guid")), her, StringComparison.OrdinalIgnoreCase));
        if (item is null)
        {
            return null;
        }

        var name = Str(item["name"]);
        if (item["appraised"] is not JsonValue seen || !seen.TryGetValue<bool>(out var appraised) || !appraised || item["stats"] is not JsonObject stats)
        {
            return ToolAnswer.Refused($"not-appraised: Koji has not looked at {name ?? guid} closely, so his file has nothing to show of it");
        }

        if (BotItemStats.Read(stats, uint.Parse(guid.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)) is not { } appraisal)
        {
            return ToolAnswer.Refused($"unreadable: the tables of Koji's appraisal of {name ?? guid} could not be read");
        }

        var lines = GameExaminePanel.ItemLines(appraisal, NullLogSink.Instance, KojiSpells());
        var sheet = new JsonObject
        {
            ["guid"] = guid,
            ["name"] = name,
            ["appraised"] = true,
            ["appraised_utc"] = null,
            ["icon"] = item["icon"]?.DeepClone(),
            ["window"] = null,
            ["lines"] = new JsonArray([.. lines.Select(l => (JsonNode)new JsonObject { ["text"] = l, ["color"] = null })]),
            ["held_by"] = "koji",
            ["place"] = "Koji's bank #" + S(F(item, "banked", "number")),
        };
        return SheetAnswer(ExamineSection, sheet.ToJsonString(), args, null, null, whole);
    }

    // The spell table of the dats, for the spells' names and descriptions; null without dats, and the lines then say "Spell N".
    private Func<uint, SpellInfo?>? KojiSpells()
    {
        lock (_rateGate)
        {
            if (_kojiSpellsTried)
            {
                return _kojiSpells;
            }

            _kojiSpellsTried = true;
            if (!DatSet.Exists(RateDatDirectory))
            {
                return null;
            }

            _rateDats ??= DatSet.Open(RateDatDirectory);
            var table = SpellTableData.Load(_rateDats).Spells;
            return _kojiSpells = id => table.TryGetValue(id, out var spell) ? spell : null;
        }
    }
}
