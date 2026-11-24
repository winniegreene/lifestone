using System.Numerics;
using Lifestone.Client.RetailUi.Panels;
using Lifestone.Client.Session.Contracts;
using Lifestone.Data.Animation;
using Lifestone.Data.Quests;

namespace Lifestone.Client.Tests.RetailUi.Panels;

/// <summary>
/// The Contracts tab's texts and orders (<see cref="ContractLines"/>; quest page e1) against hand-built contracts and trackers: <c>gmContractsUI::FillProgressString</c> (11.6096 0x004990C0) for every
/// stage, the repeat and timer countdowns against the session clock, the contact rule and the places of <c>UpdateButtons</c> (0x004994E0) with <c>LandDefs::gid_to_lcoord</c> (0x00497D70), and the
/// lower-cased name and status sorts (<c>ContractInfoSortName</c> 0x00495EF0, <c>ContractInfoSortStatus</c> 0x00498A80).
/// </summary>
public sealed class ContractLinesTests
{
    /// <summary>Holtburg's outdoor cell 0xA9B4001A (landblock 0xA9B4, cell 0x1A): land cell 1355, 1441.</summary>
    private const uint HoltburgCell = 0xA9B4001A;

    internal static ContractData Contract(
        uint id,
        string name = "Contract",
        string start = "Giver",
        string end = "Hand-in",
        uint startCell = HoltburgCell,
        uint endCell = 0x01D90123,
        uint areaCell = HoltburgCell,
        string timer = "",
        string repeat = "",
        string progress = "",
        string description = "Notes.") =>
        new(0, id, name, description, progress, start, end, "", "", "", "", timer, repeat, At(startCell), At(endCell), At(areaCell));

    internal static ContractLocation At(uint cell) => new(cell, new AcFrame(new Vector3(12, 12, 0), Quaternion.Identity));

    private static ContractTracker Tracker(uint stage, double done = 0, double repeats = 0, double arrived = 100, uint id = 1) => new(0, id, stage, done, repeats, arrived);

    [Theory]
    [InlineData(1u, "", "", "Available")]
    [InlineData(2u, "", "", "In Progress")]
    [InlineData(3u, "", "", "Done")] // no repeat time sent and no repeat flag: done for good
    [InlineData(3u, "Repeat_0511", "", "Available")] // no repeat time sent but a repeat flag: available again
    [InlineData(4u, "", "", "In Progress")] // a counter with no progress text
    [InlineData(4u, "", "%d/20 Things", "0/20 Things")]
    [InlineData(11u, "", "%d/20 Things", "7/20 Things")]
    [InlineData(0u, "", "", "")] // no stage: FillProgressString writes nothing
    public void The_status_of_every_stage(uint stage, string repeat, string progress, string expected) =>
        Assert.Equal(expected, ContractLines.Status(Tracker(stage), Contract(1, repeat: repeat, progress: progress), now: 100));

    [Fact]
    public void A_repeat_counts_down_from_the_tracker_s_arrival_then_reads_available()
    {
        var tracker = Tracker(3, repeats: 72_000, arrived: 100); // ACE sends the seconds until the repeat (QuestManager.GetNextSolveTime)
        var contract = Contract(1, repeat: "Repeat_0511");

        Assert.Equal("Done (20h 0s to Repeat)", ContractLines.Status(tracker, contract, now: 100));
        Assert.Equal("Done (19h 59m 59s to Repeat)", ContractLines.Status(tracker, contract, now: 100.5)); // whole seconds, truncated
        Assert.Equal("Done (1s to Repeat)", ContractLines.Status(tracker, contract, now: 72_099));
        Assert.Equal("Done (0s to Repeat)", ContractLines.Status(tracker, contract, now: 72_099.5));
        Assert.Equal("Available", ContractLines.Status(tracker, contract, now: 72_100));
        Assert.Equal(ContractLines.StatusKey(tracker, 100.2), ContractLines.StatusKey(tracker, 100.9)); // the same whole second: the same key
        Assert.NotEqual(ContractLines.StatusKey(tracker, 100.9), ContractLines.StatusKey(tracker, 101.1));
        Assert.Equal(-1, ContractLines.StatusKey(tracker, 72_100));
        Assert.Equal(long.MinValue, ContractLines.StatusKey(Tracker(2), 100));
    }

    [Fact]
    public void The_timer_reads_none_its_time_left_then_finished()
    {
        var timed = Contract(1, timer: "Timer_0511");
        var tracker = Tracker(2, done: 3_725, arrived: 10);

        Assert.Equal(ContractLines.NotTimed, ContractLines.Timed(tracker, Contract(1), now: 10));
        Assert.Equal("1h 2m 5s", ContractLines.Timed(tracker, timed, now: 10));
        Assert.Equal("1h 2m 3s", ContractLines.Timed(tracker, timed, now: 11.2)); // 3725 - 1.2 = 3723.8 s: whole seconds, truncated
        Assert.Equal("Finished", ContractLines.Timed(tracker, timed, now: 3_735));
        Assert.Equal(-1, ContractLines.TimedKey(tracker, timed, 3_735));
        Assert.Equal(long.MinValue, ContractLines.TimedKey(tracker, Contract(1), 10));
    }

    [Theory]
    [InlineData("Giver", "Hand-in", 1u, "Giver")] // available: the giver
    [InlineData("Giver", "Hand-in", 2u, "Hand-in")] // in progress: the hand-in
    [InlineData("Giver", "Hand-in", 3u, "Giver")] // done: the giver again
    [InlineData("Giver", "Hand-in", 5u, "Hand-in")] // a counter: the hand-in
    [InlineData("", "Hand-in", 1u, "Hand-in")] // no giver: the hand-in at every stage (the A'nekshay tablets)
    [InlineData("Giver", "", 2u, "Giver")] // no hand-in: the giver at every stage
    public void The_contact_is_the_giver_or_the_hand_in_by_the_stage(string start, string end, uint stage, string expected)
    {
        var contract = Contract(1, start: start, end: end, startCell: 0xA9B40001, endCell: 0xA9B40002);
        var (name, location) = ContractLines.Contact(contract, stage);

        Assert.Equal(expected, name);
        Assert.Equal(expected == start ? 0xA9B40001u : 0xA9B40002u, location.ObjCellId);
    }

    [Theory]
    [InlineData(HoltburgCell, "42.2N, 33.6E")] // x = 0xA9 * 8 + 3 = 1355, y = 0xB4 * 8 + 1 = 1441: (1355 - 1024) * 0.1 + 0.5, (1441 - 1024) * 0.1 + 0.5
    [InlineData(0x7F7F0001u, "0.3S, 0.3W")] // x = y = 0x7F * 8 = 1016: (1016 - 1024) * 0.1 + 0.5 = -0.3
    [InlineData(0x01D90123u, "Indoors")] // an indoor cell (0x100 and up)
    [InlineData(0x00000001u, "101.9S, 101.9W")] // the grid's south-west cell
    [InlineData(0xA9B40041u, "Indoors")] // 0x41 to 0xFF is no cell at all: gid_to_lcoord fails
    public void A_place_is_its_cell_s_map_point_or_indoors(uint cell, string expected) =>
        Assert.Equal(expected, ContractLines.LocationText(At(cell)));

    [Fact]
    public void Cell_zero_names_no_place()
    {
        Assert.Null(ContractLines.LocationText(At(0)));
        Assert.False(ContractLines.TryLandCoordinates(0, out _, out _));
        Assert.True(ContractLines.TryLandCoordinates(HoltburgCell, out var x, out var y));
        Assert.Equal((1355, 1441), (x, y));
    }

    [Fact]
    public void The_progress_format_prints_the_counter_and_says_when_it_holds_another_conversion()
    {
        Assert.Equal("3 Contracts", ContractLines.FormatProgress("%d Contracts", 3));
        Assert.Equal("100% of 7", ContractLines.FormatProgress("100%% of %i", 7));
        Assert.Equal("%s 2", ContractLines.FormatProgress("%s %d", 2));
        Assert.True(ContractLines.IsPlainCounterFormat("%d/20 Guardians"));
        Assert.False(ContractLines.IsPlainCounterFormat("%s %d"));
        Assert.False(ContractLines.IsPlainCounterFormat("100%"));
    }

    [Fact]
    public void The_sorts_compare_lowered_names_and_statuses_with_the_repeat_time_between_two_done_rows()
    {
        Assert.True(ContractLines.CompareLowered("find the Barkeeper", "Find the Pathwarden") < 0);
        Assert.Equal(0, ContractLines.CompareLowered("FROZEN", "frozen"));
        Assert.True(ContractLines.CompareLowered("Zed", "a'nekshay") > 0); // lower-cased first: 'z' after 'a'
        Assert.True(ContractLines.NameLess("Alpha", "beta", reverse: false));
        Assert.True(ContractLines.NameLess("beta", "Alpha", reverse: true));

        var soon = Tracker(3, repeats: 60, arrived: 100, id: 1);
        var later = Tracker(3, repeats: 600, arrived: 100, id: 2);
        Assert.True(ContractLines.StatusLess(soon, "Done (1m 0s to Repeat)", "Z", later, "Done (10m 0s to Repeat)", "A", now: 100, reverse: false)); // the time left, not the text
        Assert.True(ContractLines.StatusLess(later, "x", "A", soon, "y", "Z", now: 100, reverse: true));

        var available = Tracker(1, id: 3);
        var progress = Tracker(2, id: 4);
        Assert.True(ContractLines.StatusLess(available, "Available", "Z", progress, "In Progress", "A", now: 100, reverse: false));
        Assert.True(ContractLines.StatusLess(progress, "In Progress", "Alpha", Tracker(2, id: 5), "in progress", "Beta", now: 100, reverse: false)); // equal statuses: the names
        Assert.False(ContractLines.StatusLess(progress, "In Progress", "Alpha", Tracker(2, id: 5), "in progress", "Beta", now: 100, reverse: true));
    }
}
