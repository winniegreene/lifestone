using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Net.Messages;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Mage;

/// <summary>A start that goes on with a first journey that was cut short: the living character is entered, never deleted or made, and checked before anything is done.</summary>
public sealed partial class SwordsmanStartTests
{
    private const uint CallingStone = 5084;
    private const uint ExitToken = 29335;
    private const uint Token = 33613;
    private const uint Key = 33608;
    private const uint Trinket = 41513;
    private const uint Robe = 40439;

    private const uint StartRoom = 0x860201AD;
    private const uint JonathansRoom = 0x860201B0;
    private const uint Holtburg = 0xA9B40019;

    [Theory]
    [InlineData(false, StartRoom, new[] { CallingStone, Token }, "academy resumed, pathwarden")]
    [InlineData(true, StartRoom, new[] { CallingStone, Token }, "academy resumed, pathwarden")]
    [InlineData(true, JonathansRoom, new[] { ExitToken, Token }, "academy resumed, pathwarden")]
    [InlineData(false, Holtburg, new[] { Token }, "pathwarden resumed")]
    [InlineData(true, Holtburg, new[] { Token }, "pathwarden resumed")]
    [InlineData(true, Holtburg, new[] { Key }, "pathwarden resumed")]
    [InlineData(true, Holtburg, new[] { Trinket }, "pathwarden resumed")]
    public void Resume_enters_the_living_one_and_leaves_what_is_left_of_the_journey(bool onScreen, uint cell, uint[] holds, string left)
    {
        using var run = new Run(onScreen, lives: true, ClimberStartKind.Resume);
        run.Server.EnterAt = new AcePosition(cell, 61.5f, -21.5f, 0.005f);
        run.Server.StatusVerbs = [.. ToolsWire.Verbs.Where(v => v != "char purge")]; // a resume purges nothing, so it needs no such mod
        run.Holds(holds);
        var levelled = cell == Holtburg; // the way out of the Academy gives 11,000 experience (academy-skip.json), and nothing is spent before the level up job
        (run.Body.Level, run.Body.Total, run.Body.Available) = levelled ? (5, 11_000, 11_000) : (1, 0, 0);
        var result = run.Finish();

        Assert.True(result.Ok, result.Failure);
        Assert.Equal($"fresh=resumed purged=0 granted=0 template=ok level={(levelled ? 5 : 1)}", run.Scenario.VerdictFields());
        Assert.Equal(left, string.Join(", ", run.Scenario.Journey.Stations.Select(s => s.Kind + (s.Resumed ? " resumed" : string.Empty))));
        Assert.Equal([OldGuid], run.Server.EnterRequests);
        Assert.DoesNotContain(run.Asked, k => k is ActionKind.DeleteCharacter or ActionKind.CreateCharacter or ActionKind.ToolCharPurge);
        Assert.Empty(run.Screens.Calls);
        Assert.Equal((OldGuid, 0u), run.Server.Characters.Where(c => c.Name == Swordsman).Select(c => (c.Guid, c.DeleteField)).Single());
        Assert.Equal(!onScreen, run.Server.Sent.Any(o => o.Opcode == MessageOpcodes.CharacterLogOff)); // in the window the journey follows in the same session
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resume_with_nobody_living_is_refused_and_makes_nobody(bool onScreen)
    {
        using var run = new Run(onScreen, lives: false, ClimberStartKind.Resume);
        run.Server.Characters.Insert(0, new AceCharacter(OldGuid, Swordsman, 1)); // an old copy, pending deletion
        var result = run.Finish();

        Assert.False(result.Ok);
        Assert.Contains("no living Hazzard is on the account", run.Scenario.Failure, StringComparison.Ordinal);
        Assert.Equal([ActionKind.Login], run.Asked);
        Assert.Empty(run.Screens.Calls);
    }

    [Fact]
    public void Resume_after_the_level_up_job_has_spent_is_refused_with_the_way_on()
    {
        using var run = new Run(onScreen: true, lives: true, ClimberStartKind.Resume);
        run.Server.EnterAt = new AcePosition(Holtburg, 84f, 7.1f, 94.005f);
        run.Holds([Token]);
        (run.Body.Level, run.Body.Total, run.Body.Available) = (5, 11_000, 500);
        var result = run.Finish();

        Assert.False(result.Ok);
        Assert.Contains("experience spent", run.Scenario.Failure, StringComparison.Ordinal);
        Assert.Contains("-SkipCreate goes on with Hazzard", run.Scenario.Failure, StringComparison.Ordinal);
        Assert.Equal("Hazzard", run.Scenario.Journey.Character);
        Assert.Equal(["academy", "pathwarden"], run.Scenario.Journey.Stations.Select(s => s.Name));
    }

    [Theory]
    [InlineData(Holtburg, new uint[0], "the first journey's part 'pathwarden' cannot be gone on with")]
    [InlineData(0xA5B00032, new[] { Token }, "the first journey's part 'academy' cannot be gone on with")]
    public void A_state_that_no_part_can_go_on_from_is_refused_by_name_with_the_ways_on(uint cell, uint[] holds, string why)
    {
        using var run = new Run(onScreen: true, lives: true, ClimberStartKind.Resume);
        run.Server.EnterAt = new AcePosition(cell, 84f, 7.1f, 94.005f);
        run.Holds(holds);
        var result = run.Finish();

        Assert.False(result.Ok);
        Assert.Contains(why, run.Scenario.Failure, StringComparison.Ordinal);
        Assert.All(new[] { "-SkipCreate", "-Recreate" }, way => Assert.Contains(way, run.Scenario.Failure, StringComparison.Ordinal));
        Assert.DoesNotContain(run.Asked, k => k is ActionKind.Use or ActionKind.Give or ActionKind.ToolQuest);
    }

    [Fact]
    public void What_he_wears_counts_as_held()
    {
        using var run = new Run(onScreen: true, lives: true, ClimberStartKind.Resume);
        run.Server.EnterAt = new AcePosition(Holtburg, 84f, 7.1f, 94.005f);
        run.Holds([], worn: [Trinket, Robe]);
        var result = run.Finish();

        Assert.True(result.Ok, result.Failure);
        Assert.True(run.Log.AnyLineContains("the Pathwarden Trinket is held and no key is left"));
    }

    [Fact]
    public void A_pack_that_does_not_come_or_cannot_be_read_decides_nothing()
    {
        // The model itself lets go of an entry that has had no object for a while, so the pack looks whole again before the wait is over.
        using var late = new Run(onScreen: true, lives: true, ClimberStartKind.Resume);
        late.Holds([Token], objectsCome: false);
        Assert.False(late.Finish().Ok);
        Assert.Contains("1 of the objects Hazzard holds have not arrived", late.Scenario.Failure, StringComparison.Ordinal);
        Assert.True(late.Log.AnyLineContains("released from the model"));

        using var unread = new Run(onScreen: true, lives: true, ClimberStartKind.Resume);
        unread.Holds([Token]);
        Assert.False(unread.Finish(each: state => state.Self.Inventory.ListsComplete = false).Ok);
        Assert.Contains("the list of what Hazzard holds could not be read", unread.Scenario.Failure, StringComparison.Ordinal);
    }
}
