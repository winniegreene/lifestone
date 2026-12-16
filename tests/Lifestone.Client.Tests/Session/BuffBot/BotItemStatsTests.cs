using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Lifestone.Client.Diagnostics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.BuffBot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;

namespace Lifestone.Client.Tests.Session.BuffBot;

/// <summary>
/// M7 (docs/bot-orders.md section 4): an item's full stats in his inventory file, from his appraisal of it. The main stats are named, the spells carry their names from the spell table, the armour's eight protections are written,
/// and every table the server sent is kept by property id; an item not examined yet says so. A new appraisal of an item rewrites the file.
/// </summary>
public sealed class BotItemStatsTests
{
    private const uint Koji = 0x5000010C;
    private const uint Coat = 0x80007007;
    private static readonly DateTimeOffset Start = new(2026, 11, 22, 13, 0, 0, TimeSpan.Zero);

    private static Appraisal Coat_(long sequence, int mana) => new(
        new IdentifyResponseMsg(
            Coat,
            IdentifyResponseFlags.None,
            true,
            ImmutableDictionary<uint, int>.Empty.Add(AppraisalIds.ArmorLevel, 120).Add(AppraisalIds.Workmanship, 7).Add(AppraisalIds.Material, 52).Add(AppraisalIds.ManaCurrent, mana).Add(AppraisalIds.ManaMax, 900)
                .Add(AppraisalIds.Spellcraft, 210).Add(AppraisalIds.Value, 4000).Add(AppraisalIds.Burden, 800).Add(AppraisalIds.WieldType, 7).Add(AppraisalIds.WieldDifficulty, 60).Add(9999, 3),
            ImmutableDictionary<uint, long>.Empty,
            ImmutableDictionary<uint, bool>.Empty.Add(69, true),
            ImmutableDictionary<uint, double>.Empty.Add(5, 0.25),
            ImmutableDictionary<uint, string>.Empty.Add(AppraisalIds.Name, "Koujia Breastplate").Add(AppraisalIds.LongDescription, "A fine piece."),
            ImmutableDictionary<uint, uint>.Empty,
            [2101, 2102 | IdentifyResponseMsg.ItemEnchantmentBit],
            new AppraisalArmorProfile(1.0f, 0.8f, 1.2f, 0.6f, 0.6f, 0.4f, 0.5f, 0.6f),
            null,
            null,
            null,
            null,
            null,
            null,
            null),
        sequence,
        0);

    private sealed class Files : IBotDeskFiles
    {
        public Dictionary<string, string> Written { get; } = new(StringComparer.Ordinal);

        public IReadOnlyList<string> InboxNames() => [];

        public long InboxSize(string name) => 0;

        public DateTimeOffset InboxWritten(string name) => Start;

        public byte[] ReadInbox(string name) => [];

        public void TakeInbox(string name)
        {
        }

        public IReadOnlyList<string> ReportIds() => [];

        public string ReadReport(string id) => string.Empty;

        public void Replace(string path, string text) => Written[path] = text;
    }

    private static BotSnapshot Snapshot(IReadOnlyDictionary<uint, Appraisal> appraisals) => new(
        Koji, "Koji the Enchanter", 196, Start, Start, "idle", "Idle", 0, 0xA9B40031, 0, false, null, null, null, null, new BuffBotLedger(), new BotBank(), 90, 102,
        [new(Coat, 5000, "Koujia Breastplate", 1, BotCarriedWhere.Worn, 0, false, 800, 4000), new(0x80001001, BuffBotWire.TaperWcid, BuffBotWire.TaperName, 50, BotCarriedWhere.Main, 0, false, 50, 300)],
        0, null, null, null, appraisals, id => id switch { 2101 => "Impenetrability VII", 2102 => "Brogard's Defiance", _ => null });

    [Fact]
    public void An_examined_item_carries_its_named_stats_its_spells_by_name_its_protections_and_every_table_by_id_and_one_not_examined_says_so()
    {
        var files = new Files();
        new BotOrderDesk(files, Start, _ => { }).Picture(Snapshot(new Dictionary<uint, Appraisal> { [Coat] = Coat_(5, 850) }));
        var inventory = JsonNode.Parse(files.Written[BotPicture.InventoryFile])!;
        Assert.Equal(1, inventory["totals"]!["appraised"]!.GetValue<int>());

        var coat = inventory["items"]!.AsArray().Single(i => i!["guid"]!.GetValue<string>() == "0x80007007")!;
        Assert.True(coat["appraised"]!.GetValue<bool>());
        var stats = coat["stats"]!;
        Assert.Equal((120, 7, 52, 210), (stats["armor_level"]!.GetValue<int>(), stats["workmanship"]!.GetValue<int>(), stats["material"]!.GetValue<int>(), stats["spellcraft"]!.GetValue<int>()));
        Assert.Equal([850, 900], stats["mana"]!.AsArray().Select(m => m!.GetValue<int>()));
        Assert.Equal(("level", 60), (stats["wield_requirements"]![0]!["type"]!.GetValue<string>(), stats["wield_requirements"]![0]!["difficulty"]!.GetValue<int>()));
        Assert.Equal(("Impenetrability VII", 2101), (stats["spells"]![0]!["name"]!.GetValue<string>(), stats["spells"]![0]!["id"]!.GetValue<int>()));
        Assert.Equal("Brogard's Defiance", stats["enchantments"]![0]!["name"]!.GetValue<string>());
        Assert.Equal((1.2, 0.4), (stats["protections"]!["bludgeoning"]!.GetValue<double>(), stats["protections"]!["acid"]!.GetValue<double>()));
        Assert.Equal("A fine piece.", stats["long_description"]!.GetValue<string>());
        Assert.Equal(3, stats["raw"]!["ints"]!["9999"]!.GetValue<int>()); // an id the client does not name is kept, by number
        Assert.True(stats["raw"]!["bools"]!["69"]!.GetValue<bool>());
        Assert.Equal(0.25, stats["raw"]!["floats"]!["5"]!.GetValue<double>());

        var tapers = inventory["items"]!.AsArray().Single(i => i!["wcid"]!.GetValue<uint>() == BuffBotWire.TaperWcid)!;
        Assert.False(tapers["appraised"]!.GetValue<bool>());
        Assert.Null(tapers["stats"]);
    }

    [Fact]
    public void Stats_read_back_as_the_appraisal_they_were_written_from_and_draw_the_same_item_window_lines()
    {
        var files = new Files();
        var original = Coat_(5, 850);
        new BotOrderDesk(files, Start, _ => { }).Picture(Snapshot(new Dictionary<uint, Appraisal> { [Coat] = original }));
        var stats = JsonNode.Parse(files.Written[BotPicture.InventoryFile])!["items"]!.AsArray().Single(i => i!["guid"]!.GetValue<string>() == "0x80007007")!["stats"]!.AsObject();

        var read = BotItemStats.Read(stats, Coat)!;
        Assert.Equal(original.Ints.OrderBy(p => p.Key), read.Ints.OrderBy(p => p.Key));
        Assert.Equal(original.Strings.OrderBy(p => p.Key), read.Strings.OrderBy(p => p.Key));
        Assert.Equal(original.Bools.OrderBy(p => p.Key), read.Bools.OrderBy(p => p.Key));
        Assert.Equal(original.Floats.OrderBy(p => p.Key), read.Floats.OrderBy(p => p.Key));
        Assert.Equal(original.SpellBook.ToArray(), read.SpellBook.ToArray());
        Assert.Equal((original.Sequence, original.Success, original.Armor), (read.Sequence, read.Success, read.Armor));
        Func<uint, Lifestone.Data.Magic.SpellInfo?> noSpells = _ => null;
        Assert.Equal(GameExaminePanel.ItemLines(original, NullLogSink.Instance, noSpells), GameExaminePanel.ItemLines(read, NullLogSink.Instance, noSpells));

        stats.Remove("raw");
        Assert.Null(BotItemStats.Read(stats, Coat)); // no tables, no appraisal
    }

    [Fact]
    public void A_new_appraisal_of_an_item_rewrites_the_inventory_and_the_same_one_does_not()
    {
        var files = new Files();
        var desk = new BotOrderDesk(files, Start, _ => { });
        var first = Coat_(5, 850);
        desk.Picture(Snapshot(new Dictionary<uint, Appraisal> { [Coat] = first }));
        desk.Picture(Snapshot(new Dictionary<uint, Appraisal> { [Coat] = first }));
        Assert.Equal(1, desk.InventoryVersion);
        desk.Picture(Snapshot(new Dictionary<uint, Appraisal> { [Coat] = Coat_(6, 700) }));
        Assert.Equal(2, desk.InventoryVersion);
        var mana = JsonNode.Parse(files.Written[BotPicture.InventoryFile])!["items"]!.AsArray().Single(i => i!["guid"]!.GetValue<string>() == "0x80007007")!["stats"]!["mana"]![0]!.GetValue<int>();
        Assert.Equal(700, mana);
    }
}
