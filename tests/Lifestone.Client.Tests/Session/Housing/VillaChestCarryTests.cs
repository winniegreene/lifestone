using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Housing;
using Lifestone.Client.Session.Quests;

namespace Lifestone.Client.Tests.Session.Housing;

/// <summary>
/// The villa chests' last views across a restart (docs/session.md section 117): the checkpoint keeps each chest's guid, time and items, and a start reads them back for the same character only, as an earlier session's views.
/// What these prove: the round trip through the checkpoint's text; an older checkpoint with no chests loads and carries none; an earlier view is for the reader only (the storage rules still see the chest unseen and go to open
/// it); an open or a move this session replaces it, and a carried view never overwrites this session's.
/// </summary>
public sealed class VillaChestCarryTests
{
    private const string Her = "Qwinnie";
    private const uint HerGuid = 0x5000010B;
    private const uint Mote = 6353; // atlan-wand.json step 4's item
    private static readonly DateTimeOffset Utc0 = new(2026, 11, 24, 10, 0, 0, TimeSpan.Zero);
    private static readonly VillaHouse House = VillaFacts.HouseAt(0xCB640127)!; // housevilla1423, its two chests

    private static uint ChestA => House.Chests[0].Guid;

    private static uint ChestB => House.Chests[1].Guid;

    private static MemoryCheckpointStore Store(IEnumerable<(uint Chest, ChestView View)> views) =>
        new() { Json = new AutopilotCheckpoint { Character = Her, CharacterGuid = HerGuid, RunTag = "a finished run", Completed = true, Chests = CheckpointChest.From(views) }.ToJson() };

    private static List<string> Flat(IEnumerable<(uint Chest, ChestView View)> views) => [.. views.Select(v => $"0x{v.Chest:X8} {v.View.SeenUtc:O} [{string.Join("; ", v.View.Things)}]")];

    private static (uint, ChestView) View(uint chest, double at, params ChestThing[] things) => (chest, new ChestView(Utc0.AddSeconds(at), things));

    [Fact]
    public void A_pack_adds_room_across_a_restart_and_never_uses_a_regular_slot()
    {
        var store = Store([View(ChestA, 1, new ChestThing(123, 136, "Pack", 1) { PackSlots = 24 },
            new ChestThing(456, Mote, "Mote", 1)), View(ChestB, 2)]);
        var restart = new VillaChestMemory();
        var carried = AutopilotCheckpoint.ReadChests(store, Her, HerGuid, out _);
        Assert.NotNull(carried);
        foreach (var view in carried) restart.Recall(view.Guid, view.ToView());
        Assert.Equal(76, restart.Capacity(House));
        Assert.Equal(1, restart.Occupied(ChestA));
        Assert.False(restart.NeedsPack(ChestA));
        Assert.True(restart.NeedsPack(ChestB));
        restart.Saw(ChestA, []);
        Assert.Equal(52, restart.Capacity(House));
        Assert.True(restart.NeedsPack(ChestA));
    }

    [Fact]
    public void The_chests_views_round_trip_through_the_checkpoint_for_the_same_character_and_come_back_as_an_earlier_sessions()
    {
        var memory = new VillaChestMemory();
        ChestThing mote = new(0x80002000, Mote, "Pyreal Mote", 2), find = new(0x80002001, 3_000_000, "An Ordinary Find", 1), robe = new(0x80002002, 3_000_001, "A Spare Robe", 1, 0x4);
        memory.Saw(ChestA, [mote, find], at: 100);
        memory.Stored(ChestA, robe, at: 160);
        memory.Took(ChestA, mote.Guid, at: 170);
        memory.Saw(ChestB, [], at: 40);
        var views = memory.Views(at => Utc0.AddSeconds(at));
        Assert.Equal(Flat([View(ChestA, 170, find, robe), View(ChestB, 40)]), Flat(views));

        var store = Store(views);
        Assert.Contains("\"chests\"", store.Json, StringComparison.Ordinal);
        var back = AutopilotCheckpoint.ReadChests(store, Her, HerGuid, out var note);
        Assert.NotNull(back); // a finished run's file, another tag's: the chests are the character's
        Assert.StartsWith("chests: carried from the checkpoint as an earlier session's views: ", note, StringComparison.Ordinal);

        var restart = new VillaChestMemory();
        Assert.All(back, c => Assert.True(restart.Recall(c.Guid, c.ToView())));
        Assert.Equal(Flat(views), Flat(restart.Views(_ => throw new InvalidOperationException("an earlier view keeps its own time")))); // written again as they came: the next restart has them too
        Assert.Equal((false, 0), (restart.Read(ChestA), restart.Holding(ChestA).Count)); // this session has not seen it

        Assert.Equal(2, restart.Used(House));
        Assert.Null(restart.Used(House, liveOnly: true));
        Assert.Null(AutopilotCheckpoint.ReadChests(store, Her, HerGuid + 1, out note)); // re-created under the same name
        Assert.Contains("not this character's", note, StringComparison.Ordinal);
        Assert.Null(AutopilotCheckpoint.ReadChests(store, "BSD Mage", HerGuid, out _));
        Assert.Null(AutopilotCheckpoint.ReadChests(Store([]), Her, HerGuid, out note)); // none seen: the field is null
        Assert.Null(note);
    }

    [Fact]
    public void A_checkpoint_written_before_the_chests_were_kept_loads_and_carries_none()
    {
        const string older = """{ "schema": 1, "character": "Qwinnie", "characterGuid": 1342177547, "cycle": 2, "cycles": 1, "minutesUsed": 12.5, "banked": null }""";
        var store = new MemoryCheckpointStore { Json = older };

        Assert.Null(AutopilotCheckpoint.ReadChests(store, Her, HerGuid, out var note));
        Assert.Null(note);
        Assert.Null(AutopilotCheckpoint.Parse(older, Her, out _, HerGuid)!.Chests);
        Assert.Equal(2, AutopilotCheckpoint.Load(store, Her, out _, out var warn, HerGuid)!.Cycle); // the run itself resumes as before
        Assert.False(warn);
    }

    [Fact]
    public void An_earlier_view_is_for_the_reader_only_and_an_open_or_a_move_this_session_replaces_it()
    {
        var materials = QuestMaterials.Of([QuestCatalog.Get("atlan-wand")]);
        ChestThing mote = new(0x80002000, Mote, "Pyreal Mote", 2), robe = new(0x80002002, 3_000_001, "A Spare Robe", 1);
        var memory = new VillaChestMemory();
        Assert.True(memory.Recall(ChestA, new ChestView(Utc0, [mote])));
        Assert.True(memory.Recall(ChestB, new ChestView(Utc0, [])));

        // the rules decide by this session's views alone: a mote an earlier session saw is no fetch on its own, and both chests are still to be opened
        Assert.Equal("none-in-chest", StorageRule.FetchDue(House, memory, materials, lookUnread: false).Token);
        Assert.Equal("chest-unread", StorageRule.FetchDue(House, memory, materials, lookUnread: true).Token);

        memory.Saw(ChestA, [], at: 5);
        Assert.Null(memory.Earlier(ChestA));
        Assert.Equal((true, 0), (memory.Read(ChestA), memory.Holding(ChestA).Count));
        Assert.False(memory.Recall(ChestA, new ChestView(Utc0, [mote]))); // a carried view never overwrites this session's
        Assert.Empty(memory.Holding(ChestA));

        memory.Stored(ChestB, robe, at: 9);
        Assert.Null(memory.Earlier(ChestB));
        Assert.Equal([robe], memory.Holding(ChestB));
        Assert.Equal(Flat([View(ChestA, 5), View(ChestB, 9, robe)]), Flat(memory.Views(at => Utc0.AddSeconds(at))));
    }
}
