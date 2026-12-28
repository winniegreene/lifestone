using System.Numerics;
using Lifestone.Client.Movement.Wayfinding;
using Lifestone.Client.Session.Grounds;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Travel;
using Lifestone.Client.Tests.Session.Mage;
using Lifestone.Data.World;
using Lifestone.Net.Types;

namespace Lifestone.Client.Tests.Session.Grounds;

/// <summary>
/// The Sword of Lost Light's file (docs/session.md section 58) against the pinned world SQL: the names; where each creature and chest stands; that each always has what is taken from it, and when it is back; every locked door of its
/// dungeons with the key that fits; its portals; the 20 hours. Exhaustive tier: it reads the pinned zip; skipped without it.
/// </summary>
[Trait("Tier", "Exhaustive")]
public sealed class LostLightQuestSqlTests
{
    // weenie, weenie_properties_string, _bool, _int, _float, _position: the types read here
    private const long Door = 19, Name = 1, LockCode = 12, KeyCode = 13, QuestName = 33, Locked = 3, WeaponSkill = 48, Bitmask = 111, MinLevel = 86, MaxLevel = 87, RegenerationInterval = 41, Destination = 2;

    private static Quest Quest => QuestCatalog.Get("sword-of-lost-light");

    private static List<TravelEdge> Portals => [.. TravelRoutes.For(CharacterRole.Fighter).Edges.Where(e => TravelRoutes.Default.Edges.All(d => d.Key != e.Key))];

    [RequiresPinnedWorldSqlFact]
    public void Every_value_of_the_file_is_what_the_pinned_world_SQL_holds()
    {
        var landblocks = Quest.Steps.Select(s => s.Place?.Cell >> 16).OfType<uint>().ToHashSet();
        var guids = Portals.Select(e => e.Guid).ToHashSet();
        using var zip = File.OpenRead(RequiresPinnedWorldSqlFactAttribute.Find()!);
        var tables = WorldSqlDump.ReadZip(zip, new Dictionary<string, Func<SqlRow, bool>>
        {
            ["landblock_instance"] = r => landblocks.Contains((uint)r.L("obj_Cell_Id") >> 16) || guids.Contains((uint)r.L("guid")),
            ["landblock_instance_link"] = r => landblocks.Contains(((uint)r.L("child_GUID") >> 12) & 0xFFFF),
            ["weenie"] = r => r.L("type") == Door,
            ["weenie_properties_string"] = r => r.L("type") is Name or LockCode or KeyCode or QuestName,
            ["weenie_properties_bool"] = r => r.L("type") == Locked,
            ["weenie_properties_int"] = r => r.L("type") is WeaponSkill or Bitmask or MinLevel or MaxLevel,
            ["weenie_properties_float"] = r => r.L("type") == RegenerationInterval,
            ["weenie_properties_position"] = r => r.L("position_Type") == Destination,
            ["weenie_properties_generator"] = _ => true,
            ["weenie_properties_create_list"] = _ => true,
            ["quest"] = _ => true,
        });
        var placed = tables["landblock_instance"].View().ToDictionary(r => (uint)r.L("guid"));
        var strings = tables["weenie_properties_string"].View().ToLookup(r => ((uint)r.L("object_Id"), r.L("type")), r => r.S("value"));
        var ints = tables["weenie_properties_int"].View().ToLookup(r => ((uint)r.L("object_Id"), r.L("type")), r => r.L("value"));
        var locked = tables["weenie_properties_bool"].View().Where(r => r.S("value") == "\u0001").Select(r => (uint)r.L("object_Id")).ToHashSet(); // the dump writes a true bit as the text "\x01"
        locked.IntersectWith(tables["weenie"].View().Select(r => (uint)r.L("class_Id"))); // a chest may be locked too
        var generates = tables["weenie_properties_generator"].View().ToLookup(r => (uint)r.L("object_Id"));
        var carries = tables["weenie_properties_create_list"].View().ToLookup(r => (uint)r.L("object_Id"));
        var looks = tables["weenie_properties_float"].View().ToDictionary(r => (uint)r.L("object_Id"), r => r.F("value"));
        var parents = tables["landblock_instance_link"].View().ToDictionary(r => (uint)r.L("child_GUID"), r => (uint)r.L("parent_GUID"));
        string? Str(uint wcid, long type) => strings[(wcid, type)].FirstOrDefault();
        static Vector3 Origin(SqlRow r) => new((float)r.F("origin_X"), (float)r.F("origin_Y"), (float)r.F("origin_Z"));

        foreach (var thing in Quest.Steps.SelectMany(s => new[] { s.Target, s.Item }).OfType<QuestThing>())
        {
            Assert.Equal(thing.Name, Str(thing.Wcid!.Value, Name));
        }

        foreach (var (go, take) in Quest.Steps.Zip(Quest.Steps.Skip(1)).Where(p => p.First.Kind == QuestStepKind.Go))
        {
            var (holder, item) = (go.Target!.Wcid!.Value, take.Item!.Wcid!.Value);
            var stands = Assert.Single(placed.Values, r => r.L("weenie_Class_Id") == holder);
            Assert.Equal(go.Place!.Cell, (uint)stands.L("obj_Cell_Id"));
            Assert.InRange(Vector3.Distance(go.Place.Point!.Value, Origin(stands)), 0, 0.01);
            if (take.RespawnSeconds is { } back)
            {
                // Contain at no shade, or WieldTreasure at a shade of 1: on every corpse (ACE Creature_Death.cs GenerateTreasure). The generator's delay runs from the death and ends at one of its looks.
                Assert.Contains(carries[holder], r => r.L("weenie_Class_Id") == item && (r.L("destination_Type"), r.F("shade")) is (1, 0) or (10, 1));
                var generator = (uint)placed[parents[(uint)stands.L("guid")]].L("weenie_Class_Id");
                Assert.Equal(back, Assert.Single(generates[generator]).F("delay") + looks[generator]);
            }
            else
            {
                var row = Assert.Single(generates[holder]);
                Assert.Equal((item, 1.0, 8L), ((uint)row.L("weenie_Class_Id"), row.F("probability"), row.L("where_Create"))); // in the chest
                Assert.DoesNotContain(holder, locked);
            }
        }

        // Every door the world places locked in these dungeons is in the file, with the key whose code is its lock's.
        var doors = QuestCatalog.LockedDoors(CharacterRole.Fighter);
        Assert.Equal(placed.Values.Where(r => locked.Contains((uint)r.L("weenie_Class_Id"))).Select(r => (uint)r.L("guid")).Order(), doors.Keys.Order());
        var held = Quest.Steps.Select(s => s.Item?.Wcid).OfType<uint>().ToList();
        foreach (var door in doors.Values)
        {
            var row = placed[door.Guid];
            Assert.Equal((door.Wcid, door.At.CellId), ((uint)row.L("weenie_Class_Id"), (uint)row.L("obj_Cell_Id")));
            Assert.InRange(Vector3.Distance(door.At.Origin, Origin(row)), 0, 0.01);
            Assert.InRange(Math.Abs(Quaternion.Dot(door.At.Orientation, Quaternion.Normalize(new Quaternion(0, 0, (float)row.F("angles_Z"), (float)row.F("angles_W"))))), 0.999, 1.001);
            var code = Str(door.Wcid, LockCode);
            Assert.NotNull(code);
            Assert.Equal(door.Key?.Wcid ?? 0, held.Find(k => string.Equals(Str(k, KeyCode), code, StringComparison.OrdinalIgnoreCase)));
        }

        foreach (var e in Portals)
        {
            var row = placed[e.Guid];
            Assert.Equal(e.Wcid, (uint)row.L("weenie_Class_Id"));
            Assert.Equal((uint)row.L("obj_Cell_Id"), (row.L("obj_Cell_Id") & 0xFFFF) == 0 ? e.Cell & 0xFFFF0000 : e.Cell); // a row on the land names its landblock alone
            Assert.InRange(Vector3.Distance(e.Origin, Origin(row)), 0, 0.01);
            var to = Assert.Single(tables["weenie_properties_position"].View(), r => r.L("object_Id") == e.Wcid);
            Assert.Equal(e.DestCell, (uint)to.L("obj_Cell_Id"));
            Assert.InRange(Vector3.Distance(e.DestOrigin, Origin(to)), 0, 0.01);
            Assert.Equal((long)e.Bitmask, ints[(e.Wcid, Bitmask)].Single());
            Assert.Equal((e.MinLevel, e.MaxLevel), ((int?)ints[(e.Wcid, MinLevel)].Cast<long?>().FirstOrDefault(), (int?)ints[(e.Wcid, MaxLevel)].Cast<long?>().FirstOrDefault()));
        }

        foreach (var prize in held.TakeLast(2))
        {
            var row = Assert.Single(tables["quest"].View(), r => r.S("name") == Str(prize, QuestName));
            Assert.Equal((Quest.TimerSeconds, -1L), ((int?)row.L("min_Delta"), row.L("max_Solves")));
        }

        Assert.Equal((long)CharacterRole.Fighter.WeaponSkill!, ints[(held[^1], WeaponSkill)].Single());
    }
}
