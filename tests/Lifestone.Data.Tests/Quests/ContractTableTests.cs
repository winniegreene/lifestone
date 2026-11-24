using Lifestone.Data.Quests;
using Xunit.Abstractions;

namespace Lifestone.Data.Tests.Quests;

/// <summary>
/// The ContractTable (portal 0x0E00001D; quest page slice e1, docs/retail-ui.md section 23.14.1) read from the raw record: the count, the 14 contracts the world database
/// hands out (the AddContract emote actions, type 119: contracts 50-53, 183-190, 296 and 297, the lead's notes), and the shapes the Contracts tab relies on (the progress
/// formats, the places a contract leaves at cell 0). The names and givers are printed, not pinned (nothing derived from the dats is committed).
/// </summary>
public sealed class ContractTableTests(DatSetFixture fixture, ITestOutputHelper output) : IClassFixture<DatSetFixture>
{
    /// <summary>The contract ids the world database's AddContract emotes give (the lead's notes: <c>SELECT DISTINCT stat FROM ace_world.weenie_properties_emote_action WHERE type=119</c>).</summary>
    public static readonly uint[] WorldContracts = [50, 51, 52, 53, 183, 184, 185, 186, 187, 188, 189, 190, 296, 297];

    [RequiresLocalDatsFact]
    public void The_table_reads_to_its_end_and_holds_the_world_s_contracts()
    {
        var table = ContractTableData.Load(fixture.Dats);

        output.WriteLine($"contracts={table.Contracts.Count} buckets={table.Buckets}");
        Assert.Equal(322, table.Contracts.Count);
        Assert.Equal(4096u, table.Buckets);
        foreach (var id in WorldContracts)
        {
            var c = table.Find(id);
            Assert.NotNull(c);
            output.WriteLine($"{c.Id} '{c.Name}' start='{c.NameNpcStart}' end='{c.NameNpcEnd}' repeat='{c.QuestflagRepeatTime}' progress='{c.DescriptionProgress}' cells {c.LocationNpcStart.ObjCellId:X8} {c.LocationNpcEnd.ObjCellId:X8} {c.LocationQuestArea.ObjCellId:X8}");
            Assert.Equal(id, c.Id);
            Assert.NotEmpty(c.Name);
            Assert.NotEmpty(c.Description);
            Assert.NotEmpty(c.NameNpcEnd); // every one names a hand-in, so the tab always has a contact
            Assert.NotEqual(0u, c.LocationNpcEnd.ObjCellId);
        }

        // The four tablets (50-53) name no giver and no giver's place (cell 0): the tab's contact rule falls to the hand-in.
        Assert.All(WorldContracts.Take(4), id => Assert.Empty(table.Find(id)!.NameNpcStart));
        Assert.All(WorldContracts.Take(4), id => Assert.Equal(0u, table.Find(id)!.LocationNpcStart.ObjCellId));
        Assert.All(WorldContracts.Skip(4), id => Assert.NotEmpty(table.Find(id)!.NameNpcStart));
        Assert.Null(table.Find(0));
    }

    [RequiresLocalDatsFact]
    public void Every_key_is_its_contract_s_id_and_every_progress_text_counts_with_one_d()
    {
        var table = ContractTableData.Load(fixture.Dats);
        foreach (var (key, contract) in table.Contracts)
        {
            Assert.Equal(key, contract.Id);
        }

        // FillProgressString (11.6096 0x004990C0) prints the progress text as a format of the counter: every one in the dat holds exactly one %d and no other conversion.
        var progress = table.Contracts.Values.Where(static c => c.DescriptionProgress.Length > 0).ToList();
        var odd = progress.Where(static c => c.DescriptionProgress.Split("%d").Length != 2 || c.DescriptionProgress.Replace("%d", string.Empty, StringComparison.Ordinal).Contains('%', StringComparison.Ordinal)).Select(static c => c.Id + ": " + c.DescriptionProgress).ToList();
        output.WriteLine($"progress texts: {progress.Count}; other formats: {string.Join(" | ", odd)}");
        Assert.Empty(odd);

        var noArea = table.Contracts.Values.Count(static c => c.LocationQuestArea.ObjCellId == 0);
        var noGiverPlace = table.Contracts.Values.Count(static c => c.LocationNpcStart.ObjCellId == 0);
        var noEndName = table.Contracts.Values.Count(static c => c.NameNpcEnd.Length == 0);
        var timed = table.Contracts.Values.Count(static c => c.QuestflagTimer.Length > 0);
        var repeats = table.Contracts.Values.Count(static c => c.QuestflagRepeatTime.Length > 0);
        output.WriteLine($"no quest area {noArea}, no giver place {noGiverPlace}, no hand-in name {noEndName}, timed {timed}, with a repeat time {repeats}");
        Assert.Equal(2, noArea);
        Assert.Equal(13, noGiverPlace);
        Assert.Equal(55, noEndName);
        Assert.Equal(3, timed);
        Assert.Equal(300, repeats);
    }
}
