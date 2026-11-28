using System.Numerics;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Tests.Session.Mage;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The Lady Aerfalle quest file (docs/session.md section 218) against the pinned world SQL, as <see cref="QuestCatalogSqlTests"/> holds the other files: every thing it names has its name; every placed target stands in its step's
/// landblock within the use reach of the step's point (a generated or summoned one is a generator's, which the pinned copy has no table for, and its step's source names the generator row); every use arrives at its portal's
/// destination; the level is the highest MinLevel of its portals; every give's reply is a line of the NPC's emotes; every picked item with a Quest string has a 20-hour row; Kuyiza's award is the file's experience.
/// Exhaustive tier: it reads the pinned zip; skipped without it.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class LadyAerfalleQuestSqlTests
{
    private const long NameString = 1, QuestString = 33, MinLevel = 86, EmoteAwardNoShareXp = 62;

    /// <summary>The creatures and NPCs a generator makes, and the two summoned portals: placed by no landblock_instance row.</summary>
    private static readonly uint[] Generated = [7404, 7405, 7373, 7372, 40932, 7369, 7413, 7417];

    [RequiresPinnedWorldSqlFact]
    public void Every_value_of_the_lady_aerfalle_file_is_what_the_pinned_world_SQL_holds()
    {
        var q = QuestCatalog.Get("lady-aerfalle-easy");
        var things = q.Steps.SelectMany(s => new[] { s.Target, s.Item, s.Expect.Item, s.Opens?.Door }).Append(q.Done.Item).OfType<QuestThing>().ToList();
        var wcids = things.Select(t => t.Wcid!.Value).ToHashSet();
        var npcs = q.Steps.Where(s => s.Kind == QuestStepKind.Give).Select(s => s.Target!.Wcid!.Value).ToHashSet();
        var emoteIds = new HashSet<long>();
        using var zip = File.OpenRead(RequiresPinnedWorldSqlFactAttribute.Find()!);
        var tables = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>
        {
            ["weenie_properties_string"] = r => r.L("type") is NameString or QuestString && wcids.Contains((uint)r.L("object_Id")),
            ["weenie_properties_int"] = r => r.L("type") == MinLevel && wcids.Contains((uint)r.L("object_Id")),
            ["weenie_properties_position"] = r => r.L("position_Type") == 2 && wcids.Contains((uint)r.L("object_Id")),
            ["landblock_instance"] = r => wcids.Contains((uint)r.L("weenie_Class_Id")),
            ["quest"] = _ => true,
            ["weenie_properties_create_list"] = r => r.L("destination_Type") == 4 && wcids.Contains((uint)r.L("weenie_Class_Id")),
            ["weenie_properties_emote"] = r => npcs.Contains((uint)r.L("object_Id")) && emoteIds.Add(r.L("id")),
            ["weenie_properties_emote_action"] = r => emoteIds.Contains(r.L("emote_Id")),
        });
        var strings = tables["weenie_properties_string"].View().ToLookup(r => (uint)r.L("object_Id"));
        var placements = tables["landblock_instance"].View().ToLookup(r => (uint)r.L("weenie_Class_Id"));
        var positions = tables["weenie_properties_position"].View().ToLookup(r => (uint)r.L("object_Id"));
        var levels = tables["weenie_properties_int"].View().ToLookup(r => (uint)r.L("object_Id"));
        var questRows = tables["quest"].View().ToLookup(r => r.S("name")!.ToUpperInvariant());
        var sells = tables["weenie_properties_create_list"].View().ToLookup(r => (uint)r.L("object_Id"));
        var sets = tables["weenie_properties_emote"].View().ToLookup(r => (uint)r.L("object_Id"), r => r.L("id"));
        var actions = tables["weenie_properties_emote_action"].View().ToLookup(r => r.L("emote_Id"));
        string? Str(uint wcid, long type) => strings[wcid].Where(r => r.L("type") == type).Select(r => r.S("value")).FirstOrDefault();
        static double Metres(SqlRow row, Vector3 at) => Vector3.Distance(new Vector3((float)row.F("origin_X"), (float)row.F("origin_Y"), (float)row.F("origin_Z")), at);

        foreach (var t in things)
        {
            Assert.True(Str(t.Wcid!.Value, NameString) == t.Name, $"wcid {t.Wcid} is named '{t.Name}' in the file and '{Str(t.Wcid!.Value, NameString)}' in the SQL");
        }

        var highest = 0L;
        foreach (var s in q.Steps)
        {
            switch (s.Kind)
            {
                case QuestStepKind.Go or QuestStepKind.Unlock when s.Target is { Wcid: { } w } && s.Place is { Point: { } point } place:
                    if (Generated.Contains(w))
                    {
                        Assert.Contains("weenie_properties_generator", s.Source, StringComparison.Ordinal);
                    }
                    else
                    {
                        Assert.True(placements[w].Any(p => (p.L("obj_Cell_Id") >> 16) == place.Cell >> 16 && Metres(p, point) <= QuestStepLeg.UseReachMetres), $"step {s.Index}: no placement of {w} within the use reach of {place}");
                    }

                    break;
                case QuestStepKind.Use when s.Place is { Point: { } arrival } place:
                    var dest = Assert.Single(positions[s.Target!.Wcid!.Value]);
                    Assert.Equal(place.Cell, (uint)dest.L("obj_Cell_Id"));
                    Assert.True(Vector3.Distance(arrival, new Vector3((float)dest.F("origin_X"), (float)dest.F("origin_Y"), (float)dest.F("origin_Z"))) < 0.01, $"step {s.Index}: arrival point");
                    highest = Math.Max(highest, levels[s.Target.Wcid.Value].Select(r => r.L("value")).DefaultIfEmpty(0).Max());
                    break;
                case QuestStepKind.Give:
                    var said = sets[s.Target!.Wcid!.Value].SelectMany(id => actions[id]).Select(a => a.S("message") ?? string.Empty).ToList();
                    Assert.True(said.Any(m => m.Contains(s.Expect.Reply!, StringComparison.Ordinal)), $"step {s.Index}: no emote line of {s.Target} holds '{s.Expect.Reply}'");
                    break;
                case QuestStepKind.PickUp when Str(s.Item!.Wcid!.Value, QuestString) is { } stamp:
                    var row = Assert.Single(questRows[stamp.ToUpperInvariant()]);
                    Assert.Equal((72000L, -1L), (row.L("min_Delta"), row.L("max_Solves")));
                    break;
                case QuestStepKind.Buy:
                    Assert.Contains(sells[s.Target!.Wcid!.Value], c => (uint)c.L("weenie_Class_Id") == s.Item!.Wcid);
                    break;
            }
        }

        Assert.Equal(q.Level!.Min, highest);
        var kuyiza = sets[5695].SelectMany(id => actions[id]).Where(a => a.L("type") == EmoteAwardNoShareXp).Select(a => a.L("amount_64"));
        Assert.Contains(q.Experience!.Amount!.Value, kuyiza);
    }
}
