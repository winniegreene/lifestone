using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Xunit.Abstractions;

namespace Lifestone.Client.Tests.Session.Autopilot;

/// <summary>
/// Her goals and her quests in the live picture (docs/instructions.md section 6, "Her goals and her quests"): what a model knows of her state is read live, never from a file. What these prove: the <c>quests</c> sheet names a quest at a
/// hunt-until step with the held count along the Atlan wand's no-roll chain (6 motes and 2 slivers are 10 of the 16 motes' equivalents, <see cref="QuestCombineChain.HuntHeld"/>) and its target from the quest file, the run's
/// selection, the ladder band and the materials held; the <c>house</c> sheet lists a chest's remembered items with the quest that uses each and says plainly that an unseen chest was not seen; the <c>goals</c> block reads the villa
/// owned from the house status and the wand done, running at a step, resumable at a step, or not started. Every value comes from the quest file, the villa facts or the rig; nothing is drawn.
/// </summary>
public sealed class SteerPictureGoalsTests(ITestOutputHelper output)
{
    private const string Wand = FinishRule.WandKey;
    private const uint Mote = 6353; // atlan-wand.json step 4's item
    private const uint Sliver = 6355; // step 6's product
    private const uint Ingot = 6331; // step 9's product, the Quality Pyreal Ingot
    private const int HuntStep = 4; // atlan-wand.json: "hunt-until 16 Pyreal Motes in the Crater Caves"
    private const uint MireHill = 0xCB640127; // housevilla1423 (VillaFacts.Block1401)

    private static Quest WandQuest => QuestCatalog.Get(Wand);

    private static SteerRun Run(QuestRunningNow? running = null, QuestMaterials? materials = null, FinishGoals finish = FinishGoals.Wand | FinishGoals.Villa) =>
        new(80, finish, LadderQuestSelection.On, new HashSet<string>(StringComparer.Ordinal), running, materials);

    private sealed class Rig
    {
        private uint _guid = 0x80004000;

        public Rig(int level = 70)
        {
            Vendor = new VendorRig(1000);
            Vendor.R.PrivateInt(PlayerQualities.LevelProperty, level);
            View = new LogisticsStationTests.TripView(Vendor.R);
        }

        public VendorRig Vendor { get; }

        public LogisticsStationTests.TripView View { get; }

        public void Hold(uint wcid, string name, ushort count)
        {
            var guid = ++_guid;
            Vendor.Arrive(guid, name, wcid, VendorRig.MiscType, 10, stackSize: count);
            Vendor.Put(guid);
        }

        public VillaHouse OwnMireHill()
        {
            var house = VillaFacts.HouseAt(MireHill)!;
            View.State.House = new OwnedHouse(new HouseDataMsg(1_700_000_000, 1_700_000_000, (uint)HouseType.Villa, false, [], [], new AcPosition(house.House.Cell, house.House.Point, Quaternion.Identity)), 0);
            View.State.HouseStatus = HouseOwnership.Owned;
            return house;
        }
    }

    private JsonElement Sheet(string section, IGameSessionView view, QuestTimers? timers, SteerRun? run)
    {
        using var doc = JsonDocument.Parse(SteerPicture.Sheet(section, view, timers, new SteerSheetArgs(Run: run)));
        output.WriteLine(doc.RootElement.GetRawText());
        return doc.RootElement.Clone();
    }

    private static JsonElement QuestRow(JsonElement sheet, string key) => sheet.GetProperty("quests").EnumerateArray().Single(q => q.GetProperty("key").GetString() == key);

    [Fact]
    public void The_quests_sheet_names_the_running_wand_at_its_hunt_until_step_with_the_held_count_along_its_chain_and_the_target()
    {
        var rig = new Rig();
        rig.Hold(Mote, "Pyreal Mote", 6);
        rig.Hold(Sliver, "Pyreal Sliver", 2);
        var timers = new QuestTimers("Lifestone Throwaway");
        var sheet = Sheet("quests", rig.View, timers, Run(new QuestRunningNow(Wand, HuntStep)));

        Assert.True(sheet.GetProperty("run").GetBoolean());
        Assert.Equal(LadderQuestSelection.OnWord, sheet.GetProperty("selection").GetString());
        Assert.Equal(70, sheet.GetProperty("level").GetInt32());
        Assert.Equal(Wand, sheet.GetProperty("running").GetProperty("key").GetString());

        var wand = QuestRow(sheet, Wand);
        Assert.True(wand.GetProperty("selected").GetBoolean());
        var band = WandQuest.Ladder!;
        Assert.Equal((band.FromLevel, band.BeforeLevel, band.Once), (wand.GetProperty("ladder").GetProperty("from").GetInt32(), wand.GetProperty("ladder").GetProperty("before").GetInt32(), wand.GetProperty("ladder").GetProperty("once").GetBoolean()));
        Assert.Equal(band.Fits(70), wand.GetProperty("in_band").GetBoolean());
        Assert.True(wand.GetProperty("running").GetBoolean());

        var progress = wand.GetProperty("progress");
        var step = WandQuest.Steps[HuntStep];
        Assert.Equal(("running", HuntStep, WandQuest.Steps.Count, "hunt-until", step.What), (progress.GetProperty("at").GetString(), progress.GetProperty("step").GetInt32(), progress.GetProperty("of").GetInt32(), progress.GetProperty("kind").GetString(), progress.GetProperty("what").GetString()));
        var hunt = progress.GetProperty("hunt");
        Assert.Equal((Mote, 10, step.Count!.Value, true), (hunt.GetProperty("item_wcid").GetUInt32(), hunt.GetProperty("held").GetInt32(), hunt.GetProperty("target").GetInt32(), hunt.GetProperty("equivalents").GetBoolean())); // 6 motes + 2 slivers x 2
        Assert.Equal(QuestCombineChain.HuntHeld(WandQuest, step, w => w == Mote ? 6 : w == Sliver ? 2 : 0), hunt.GetProperty("held").GetInt32()); // the one owner of the count

        var held = wand.GetProperty("materials_held").EnumerateArray().Select(m => (m.GetProperty("wcid").GetUInt32(), m.GetProperty("name").GetString(), m.GetProperty("held").GetInt32())).ToList();
        Assert.Equal([(Mote, "Pyreal Mote", 6), (Sliver, "Pyreal Sliver", 2)], held);

        var tusk = QuestRow(sheet, "tusk-guard");
        Assert.False(tusk.GetProperty("running").GetBoolean());
        Assert.Equal(JsonValueKind.Null, tusk.GetProperty("progress").ValueKind);
        Assert.Equal(0, tusk.GetProperty("materials_held").GetArrayLength());

        var bare = Sheet("quests", rig.View, timers, null); // no run: the run's own fields say so, the pack's still read
        Assert.Equal(JsonValueKind.Null, QuestRow(bare, Wand).GetProperty("selected").ValueKind);
        Assert.Equal(JsonValueKind.Null, bare.GetProperty("running").ValueKind);
        Assert.Equal(JsonValueKind.Null, QuestRow(bare, Wand).GetProperty("progress").ValueKind); // not running, and no step's product is held to its count (10 of 16 motes' worth): a run starts at the file's start
        Assert.Equal(2, QuestRow(bare, Wand).GetProperty("materials_held").GetArrayLength());
    }

    [Fact]
    public void The_house_sheet_lists_a_seen_chests_items_with_the_quest_that_uses_each_and_says_an_unseen_chest_was_not_seen()
    {
        var rig = new Rig();
        var house = rig.OwnMireHill();
        var memory = VillaChestMemory.For(rig.View.State);
        memory.Saw(house.Chests[0].Guid, [new ChestThing(0x80002000, Mote, "Pyreal Mote", 2), new ChestThing(0x80002001, 3_000_000, "An Ordinary Find", 1)], rig.View.Clock.Now);

        var sheet = Sheet("house", rig.View, new QuestTimers("Lifestone Throwaway"), Run(materials: QuestMaterials.Of([WandQuest])));
        Assert.Equal(house.HouseId, sheet.GetProperty("house_id").GetUInt32());
        Assert.Equal("run", sheet.GetProperty("materials_from").GetString());
        var chests = sheet.GetProperty("chests").EnumerateArray().ToList();
        Assert.Equal(house.Chests.Count, chests.Count);

        var seen = chests[0];
        Assert.Equal((SteerJson.Guid(house.Chests[0].Guid), true, sheet.GetProperty("at_utc").GetString()), (seen.GetProperty("guid").GetString(), seen.GetProperty("seen").GetBoolean(), seen.GetProperty("last_seen_utc").GetString()));
        Assert.Equal(JsonValueKind.Null, seen.GetProperty("note").ValueKind);
        var items = seen.GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("name").GetString(), i.GetProperty("wcid").GetUInt32(), i.GetProperty("count").GetInt32(), i.GetProperty("quest").GetString())).ToList();
        Assert.Equal([("Pyreal Mote", Mote, 2, Wand), ("An Ordinary Find", 3_000_000u, 1, (string?)null)], items);

        foreach (var unseen in chests.Skip(1))
        {
            Assert.False(unseen.GetProperty("seen").GetBoolean());
            Assert.Equal(SteerPicture.ChestUnseenNote, unseen.GetProperty("note").GetString());
            Assert.Equal(JsonValueKind.Null, unseen.GetProperty("items").ValueKind);
            Assert.Equal(JsonValueKind.Null, unseen.GetProperty("last_seen_utc").ValueKind);
        }

        var noRun = Sheet("house", rig.View, new QuestTimers("Lifestone Throwaway"), null); // no run: the catalog's quests not done for good name the quest
        Assert.Equal("catalog", noRun.GetProperty("materials_from").GetString());
        Assert.Equal(Wand, noRun.GetProperty("chests")[0].GetProperty("items")[0].GetProperty("quest").GetString());

        var none = Sheet("house", new Rig().View, null, null);
        Assert.Equal(JsonValueKind.Null, none.GetProperty("chests").ValueKind); // no owned house: no chest is listed
    }

    [Fact]
    public void A_chest_piece_her_storage_trip_recorded_carries_its_armour_facts_and_one_she_never_examined_carries_none()
    {
        var rig = new Rig();
        var house = rig.OwnMireHill();
        var chest = house.Chests[0].Guid;
        const uint Coat = 0x80002010;
        var answer = new IdentifyResponseMsg(
            Coat, IdentifyResponseFlags.IntStatsTable | IdentifyResponseFlags.ArmorProfile, true, new Dictionary<uint, int> { [28] = 244, [5] = 1341 }.ToImmutableDictionary(),
            ImmutableDictionary<uint, long>.Empty, ImmutableDictionary<uint, bool>.Empty, ImmutableDictionary<uint, double>.Empty, ImmutableDictionary<uint, string>.Empty,
            ImmutableDictionary<uint, uint>.Empty, [], new AppraisalArmorProfile(1f, 1.1f, 1f, 0.4f, 0.4f, 0.6f, 1f, 0.4f), null, null, null, null, null, null, null);
        VillaArmourBook.For(rig.View.State).Stored(chest, new GearCandidate(Coat, "Amuli Coat", 0x2, (uint)EquipMask.ChestArmor, 0x400, 1341, new Appraisal(answer, 1, 0)));
        VillaChestMemory.For(rig.View.State).Saw(chest, [new ChestThing(Coat, 6046, "Amuli Coat", 1), new ChestThing(0x80002011, Mote, "Pyreal Mote", 2)], rig.View.Clock.Now);

        var items = Sheet("house", rig.View, null, null).GetProperty("chests")[0].GetProperty("items");
        var coat = items[0].GetProperty("piece");
        Assert.True(coat.GetProperty("examined").GetBoolean());
        Assert.Equal(["chest"], coat.GetProperty("coverage").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(244, coat.GetProperty("al").GetProperty("base").GetInt32());
        Assert.Equal(1.1, coat.GetProperty("protections").GetProperty("pierce").GetDouble(), 4);
        Assert.Equal(JsonValueKind.Null, items[1].GetProperty("piece").ValueKind); // the mote: no record and no examination
    }

    [Fact]
    public void The_house_sheet_shows_a_chest_an_earlier_session_saw_with_its_items_and_time_until_an_open_this_session_replaces_it()
    {
        var rig = new Rig();
        var house = rig.OwnMireHill();
        var memory = VillaChestMemory.For(rig.View.State);
        var then = new DateTimeOffset(2026, 11, 23, 21, 15, 30, TimeSpan.Zero);
        memory.Recall(house.Chests[0].Guid, new ChestView(then, [new ChestThing(0x80002000, Mote, "Pyreal Mote", 2)]));

        var chest = Sheet("house", rig.View, new QuestTimers("Lifestone Throwaway"), Run(materials: QuestMaterials.Of([WandQuest]))).GetProperty("chests")[0];
        Assert.Equal((false, true, SteerJson.Utc(then)), (chest.GetProperty("seen").GetBoolean(), chest.GetProperty("from_earlier_session").GetBoolean(), chest.GetProperty("last_seen_utc").GetString()));
        Assert.Equal(SteerPicture.ChestEarlierNote(SteerJson.Utc(then)), chest.GetProperty("note").GetString());
        Assert.Contains("2026-11-23T21:15:30.000Z", chest.GetProperty("note").GetString(), StringComparison.Ordinal);
        var items = chest.GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("name").GetString(), i.GetProperty("wcid").GetUInt32(), i.GetProperty("count").GetInt32(), i.GetProperty("quest").GetString())).ToList();
        Assert.Equal([("Pyreal Mote", Mote, 2, Wand)], items);

        memory.Saw(house.Chests[0].Guid, [], rig.View.Clock.Now); // opened this session: its own view, empty
        var sheet = Sheet("house", rig.View, new QuestTimers("Lifestone Throwaway"), Run(materials: QuestMaterials.Of([WandQuest])));
        chest = sheet.GetProperty("chests")[0];
        Assert.Equal((true, false, sheet.GetProperty("at_utc").GetString()), (chest.GetProperty("seen").GetBoolean(), chest.GetProperty("from_earlier_session").GetBoolean(), chest.GetProperty("last_seen_utc").GetString()));
        Assert.Equal((JsonValueKind.Null, 0), (chest.GetProperty("note").ValueKind, chest.GetProperty("items").GetArrayLength()));
        Assert.False(sheet.GetProperty("chests")[1].GetProperty("from_earlier_session").GetBoolean()); // never seen: unseen as before
    }

    [Fact]
    public void The_goals_block_reads_the_villa_owned_and_the_wand_done_running_at_a_step_resumable_or_not_started()
    {
        var done = new QuestTimers("Lifestone Throwaway");
        done.Complete(WandQuest, DateTimeOffset.Parse("2026-11-23T20:00:00Z", CultureInfo.InvariantCulture), QuestTimers.HowItem);
        (string Case, QuestRunningNow? Running, uint? Hold, QuestTimers? Timers, string State, int? Step)[] table =
        [
            ("running at the hunt", new QuestRunningNow(Wand, HuntStep), null, new QuestTimers("Lifestone Throwaway"), "running", HuntStep),
            ("an ingot held, not running", null, Ingot, new QuestTimers("Lifestone Throwaway"), "resumable", 10), // step 9 made; step 19's apply wants the ingot, held
            ("nothing held", null, null, new QuestTimers("Lifestone Throwaway"), "not-started", null),
            ("done", null, null, done, "done", null),
            ("no timers, nothing held", null, null, null, "unknown", null),
        ];
        foreach (var row in table)
        {
            var rig = new Rig();
            var house = rig.OwnMireHill();
            if (row.Hold is { } wcid)
            {
                rig.Hold(wcid, "Quality Pyreal Ingot", 1);
            }

            using var doc = JsonDocument.Parse(SteerPicture.Goals(rig.View, Run(row.Running), row.Timers));
            output.WriteLine($"{row.Case}: {doc.RootElement.GetRawText()}");
            var goals = doc.RootElement.GetProperty("goals");
            Assert.Equal(80, goals.GetProperty("target_level").GetInt32());
            Assert.Equal("wand,villa", goals.GetProperty("finish").GetString());
            var villa = goals.GetProperty("villa");
            Assert.Equal((true, "owned", (uint)house.HouseId), (villa.GetProperty("asked").GetBoolean(), villa.GetProperty("state").GetString(), villa.GetProperty("house_id").GetUInt32()));
            var wand = goals.GetProperty("wand");
            Assert.True(wand.GetProperty("asked").GetBoolean(), row.Case);
            Assert.Equal((row.Case, row.State), (row.Case, wand.GetProperty("state").GetString()));
            Assert.Equal((row.Case, row.Step), (row.Case, wand.GetProperty("step").ValueKind == JsonValueKind.Null ? null : wand.GetProperty("step").GetInt32()));
            Assert.Equal(WandQuest.Steps.Count, wand.GetProperty("of").GetInt32());
            Assert.Equal(row.Step is { } i ? WandQuest.Steps[i].What : null, wand.GetProperty("what").GetString());
            Assert.False(goals.GetProperty("turn_ins").GetProperty("asked").GetBoolean());
        }

        var unread = new Rig();
        unread.View.State.HouseStatus = HouseOwnership.None;
        using var none = JsonDocument.Parse(SteerPicture.Goals(unread.View, null, null));
        var bare = none.RootElement.GetProperty("goals");
        Assert.Equal((JsonValueKind.Null, JsonValueKind.Null, "not-owned"), (bare.GetProperty("target_level").ValueKind, bare.GetProperty("finish").ValueKind, bare.GetProperty("villa").GetProperty("state").GetString()));
        Assert.Equal(JsonValueKind.Null, bare.GetProperty("villa").GetProperty("asked").ValueKind);
    }

    /// <summary>A swordsman's goals name the weapon of his own ladder in the wand's place.</summary>
    [Fact]
    public void A_swordsmans_goals_name_his_sword()
    {
        var rig = new Rig();
        rig.View.State.Policy = Policies.Swordsman();
        using var doc = JsonDocument.Parse(SteerPicture.Goals(rig.View, Run(null) with { Finish = FinishGoals.All }, null));
        var goals = doc.RootElement.GetProperty("goals");
        Assert.False(goals.TryGetProperty("wand", out _));
        var sword = goals.GetProperty("sword");
        Assert.Equal((true, "unknown"), (sword.GetProperty("asked").GetBoolean(), sword.GetProperty("state").GetString()));
        Assert.True(goals.GetProperty("villa").GetProperty("asked").GetBoolean());
    }
}
