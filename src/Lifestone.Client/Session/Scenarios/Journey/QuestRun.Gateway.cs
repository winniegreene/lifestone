using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Quests;
using static Lifestone.Client.Session.Quests.WhisperingBlade;

namespace Lifestone.Client.Session.Scenarios.Journey;

public sealed partial class QuestRun
{
    // ACE emote actions on the plateau. The shard flag is cleared on acceptance of the
    // material. A paid gatekeeper sends the player back on a greeting alone.
    private sealed record Gate(uint Npc, uint Material, string Paid, string? ShardGiven,
        uint Crystal, uint Shard, QuestPlace? Exit);

    private static readonly Gate[] Gates =
    [
        new(31964, 7604, "ShemzaYellowJewelGiven", null, 32032, 31879, new(0x003B01C0, new(70, -180, -36), "Radiant exit")),
        new(31961, 30857, "LurzaSezzhereisLairGiven", "RadiantShardGiven", 32031, 31880, new(0x003B01F8, new(170, -270, -36), "Dazzling exit")),
        new(31962, 6329, "DmesnePyrealBarGiven", "DazzlingShardGiven", 32030, 31881, new(0x003B023A, new(429, -219, -30), "Brilliant exit")),
        new(31963, 3694, "RhujunSwampStoneGiven", "BrilliantShardGiven", 0, 0, null)
    ];

    private IEnumerable<ActionHandle?> Gateway()
    {
        if (!Have(31871))
        {
            foreach (var h in ReadFlags("GateKeepersFlagComplete", "DevastatedWatcherFlagged", "RuinedWatcherFlagged",
                "StartedWaterGolems", "StartedFireGolems", "TotalWaterGolemDead", "TotalFireGolemDead")) yield return h;
            foreach (var gate in Gates)
            {
                foreach (var h in ReadFlags(gate.Paid)) yield return h;
                if (gate.ShardGiven is { } shard)
                    foreach (var h in ReadFlags(shard)) yield return h;
            }
            var block = Here().CellId >> 16;
            if (block is not (0x1E09 or 0x1F09 or 0x003C or 0x2DAF or 0x2EAF or 0x2DAE))
            {
                if (block != 0x7911)
                {
                    foreach (var h in GatherGateway()) yield return h;
                    foreach (var h in Gatekeepers()) yield return h;
                }
                foreach (var h in CrossGates()) yield return h;
            }
            if (Here().CellId >> 16 is not (0x1E09 or 0x1F09))
            {
                if (Here().CellId >> 16 != 0x003C)
                    foreach (var h in Guardian(false)) yield return h;
                foreach (var h in Visit(31876)) yield return h;
                if (NearestOfWcid(70099) == 0)
                    foreach (var h in KillOne(31876, "Bur Lizk", Here().CellId, Here().Origin, new Victim())) yield return h;
                foreach (var h in Through(70099, BladePlaces.At(31876), 0x1E090007)) yield return h;
            }
            foreach (var h in Guardian(true)) yield return h;
            foreach (var h in Until(() => Have(31871), AfterSeconds)) yield return h;
            if (!Have(31871)) Stop("gateway:token", "Water Guardian did not deliver the Watery Token");
        }
        if (Here().CellId >> 16 != 0xD1D7)
            foreach (var h in Sequence(Town(42815), Through(15183))) yield return h;
        foreach (var h in Meet(31966, 31871, "VissFlagComplete")) yield return h;
    }

    private IEnumerable<ActionHandle?> GatherGateway()
    {
        bool Need(int n) => !Flag(Gates[n].Paid) && !Have(Gates[n].Material);
        if (Need(3))
        {
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            var hunt = BladeStep(QuestStepKind.HuntUntil, 0, 3694) with
            {
                Ground = "kryst-mosswart-holding", Count = 1,
                Carriers = [new(35389, "Mosswart Townsfolk", 0.25, 54801)]
            };
            foreach (var h in HuntStep(hunt)) yield return h;
        }
        if (Need(2))
            foreach (var h in Bar()) yield return h;
        if (Need(0))
        {
            foreach (var h in Ayan()) yield return h;
            // Apostate Virindi Aggressors in 152D, ACE create list 43083 -> 7604.
            foreach (var h in SearchDrops(7604, [43083], [
                new(0x152D0011, new(54,18,29), "Virindi south"),
                new(0x152D0013, new(56,66,31), "Virindi centre"),
                new(0x152D001E, new(88,123,39), "Virindi north")])) yield return h;
        }
        if (Need(1))
        {
            foreach (var h in ReadFlags("SpokeWithSlithe")) yield return h;
            if (!Flag("SpokeWithSlithe"))
                foreach (var h in Sequence(Town(42816), Meet(20204, stamp: "SpokeWithSlithe"))) yield return h;
            foreach (var h in Sequence(Town(42831), Through(20625))) yield return h;
            // Death Valley Generator 23099, ACE encounter cells in the valley.
            var circuit = new List<QuestPlace>();
            foreach (var (block,x,y) in new[] { (0x3250,5,2), (0x3250,3,3), (0x3250,1,6), (0x3251,3,4), (0x3251,7,5) })
            {
                var cell = (uint)((block << 16) + x * 8 + y + 1);
                var east = x * 24 + 12;
                var north = y * 24 + 12;
                var z = HeadlessBody.TerrainZ(Context.Dats ?? throw new InvalidOperationException("Gateway needs terrain"), cell, east, north);
                circuit.Add(new(cell, new(east, north, z), "Fallen patrol"));
            }
            foreach (var h in SearchDrops(30857, [.. Enumerable.Range(30886,11).Select(w => (uint)w)], circuit)) yield return h;
        }
    }

    private IEnumerable<ActionHandle?> SearchDrops(uint item, uint[] sources, List<QuestPlace> circuit)
    {
        QuestDrop = item;
        foreach (var spot in circuit)
        {
            foreach (var h in WalkToPlace(spot, 8)) yield return h;
            for (var count = 0; count < 12 && !Have(item); count++)
            {
                var here = Here();
                var target = sources.FirstOrDefault(w => NearestLiving(w, here.CellId, here.Origin) != 0);
                if (target == 0) break;
                var guid = NearestLiving(target, here.CellId, here.Origin);
                foreach (var h in KillOne(target, NameOf(guid), here.CellId, here.Origin, new Victim())) yield return h;
            }
            if (Have(item)) break;
        }
        QuestDrop = null;
        if (!Have(item)) Stop("gateway:material", $"No {item} this circuit, retain gathered materials for the next trip");
    }

    private IEnumerable<ActionHandle?> Bar()
    {
        // Reuse Atlan's Crater Caves approach, carriers and no-roll recipes. Stop at one bar.
        var steps = QuestCatalog.Get("atlan-wand").Steps;
        uint[] links = [6353, 6355, 6354, 6329];
        var units = QuestCombineChain.Units(links, CountHeld);
        if (units < 8)
        {
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
            foreach (var step in steps.Take(4))
                foreach (var h in step.Kind == QuestStepKind.Go ? Go(step) : UseStep(step, S.State.Chat.Total)) yield return h;
            var needed = 8 - (int)units + CountHeld(6353);
            foreach (var h in HuntStep(steps[4] with { Count = needed })) yield return h;
            foreach (var h in RecallHomeByCommand(Key)) yield return h;
        }
        for (var i = 0; i < 3; i++)
        {
            var required = (4 >> i) - (int)QuestCombineChain.Units(links, CountHeld, i + 1) + CountHeld(links[i + 1]);
            if (required > CountHeld(links[i + 1]))
                foreach (var h in RecipeStep(steps[6 + i] with { Count = required })) yield return h;
        }
        if (!Have(6329)) Stop("gateway:bar", "The Pyreal Bar was not crafted");
    }

    private IEnumerable<ActionHandle?> Gatekeepers()
    {
        if (Flag("GateKeepersFlagComplete"))
        {
            foreach (var h in Sequence(Ayan(), Through(32125))) yield return h;
            yield break;
        }

        var ruined = Flag("RuinedWatcherFlagged");
        var paid = ruined || Flag("DevastatedWatcherFlagged");
        if (!paid && !Have(31872))
        {
            foreach (var h in Sequence(Ayan(), Meet(31970))) yield return h;
            foreach (var h in Until(() => Have(31872), AfterSeconds)) yield return h;
            if (!Have(31872)) Stop("gateway:watcher", "Shuthoth did not give the Watcher Token");
        }

        var aerfalle = QuestCatalog.Get("lady-aerfalle-easy").Steps;
        if (!Have(2626))
            foreach (var h in Sequence(RecallHomeByCommand(Key), Go(aerfalle[0]), BuyStep(aerfalle[1]))) yield return h;
        foreach (var h in Sequence(Town(42831), Through(43563), Through(90131), Meet(7402, 2626),
            Through(7413, BladePlaces.At(7402), 0xBAE8001D))) yield return h;

        var watcher = ruined ? 31968u : 31967u;
        var shard = Gates.Select(g => g.Shard).FirstOrDefault(w => w != 0 && Have(w));
        if (paid && shard != 0)
        {
            foreach (var h in Meet(watcher, shard, landing: 0x7911, returned: true)) yield return h;
            yield break;
        }
        var temple = ruined ? 0x003Au : 0x003Du;
        foreach (var h in Meet(watcher, paid ? 0u : 31872u, landing: temple)) yield return h;
        foreach (var h in Through(31892, new((temple << 16) | 0x05B1, new(20,-220,6), "Gatekeepers"), 0x79110040)) yield return h;
    }

    private IEnumerable<ActionHandle?> CrossGates()
    {
        if (!Flag("GateKeepersFlagComplete"))
            foreach (var h in Meet(31964, stamp: "GateKeepersFlagComplete")) yield return h;
        for (int i = 0; i < Gates.Length; i++)
        {
            var gate = Gates[i];
            if (i < 3 && (Flag(Gates[i + 1].Paid) || Flag(Gates[i + 1].ShardGiven!) || Have(gate.Shard))) continue;
            if (!Flag(gate.Paid) && gate.ShardGiven is { } stamp && !Flag(stamp))
                foreach (var h in Meet(gate.Npc, Gates[i - 1].Shard, stamp)) yield return h;
            foreach (var h in Meet(gate.Npc, Flag(gate.Paid) ? 0 : gate.Material, gate.Paid, i == 3 ? 0x2DAFu : 0x003Bu)) yield return h;
            if (gate.Exit is null) yield break;
            if (i == 0)
                foreach (var h in ApplyKey(14468, 0)) yield return h;
            foreach (var h in Boss(gate.Crystal, gate.Shard)) yield return h;
            foreach (var h in Through(31892, gate.Exit, 0x79110040)) yield return h;
        }
    }

    private IEnumerable<ActionHandle?> Guardian(bool fire)
    {
        var element = fire ? "Fire" : "Water";
        var npc = fire ? 31971u : 31972u;
        var golem = fire ? 31874u : 31875u;
        var started = "Started" + element + "Golems";
        var counter = "Total" + element + "GolemDead";
        if (!Flag(started))
            foreach (var h in Meet(npc, stamp: started)) yield return h;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            foreach (var h in ReadFlags(counter)) yield return h;
            if (_serverFlags.GetValueOrDefault(counter) >= 5) break;
            var here = Here();
            if (NearestLiving(golem, here.CellId, here.Origin) == 0)
            {
                var centre = fire ? new QuestPlace(0x1E090035, new(159,99,17), "Fire Golems")
                    : new QuestPlace(0x2DAF0035, new(166,113,22), "Water Golems");
                foreach (var h in WalkToPlace(centre, 8)) yield return h;
                here = Here();
                foreach (var h in ReadFlags(counter)) yield return h;
                if (_serverFlags.GetValueOrDefault(counter) >= 5) break;
            }
            foreach (var h in KillOne(golem, element + " Golem", here.CellId, here.Origin, new Victim())) yield return h;
        }
        foreach (var h in Meet(npc, landing: fire ? 0xD1D7u : 0x003Cu)) yield return h;
    }
}
