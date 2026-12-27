using System.Numerics;
using Lifestone.Client.Session.Autopilot;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.World;
using Lifestone.Data.Animation;
using Lifestone.Data.World;
using Lifestone.Net.Messages;
using Lifestone.Net.Types;
using Lifestone.ServerTools;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session.Journey;

/// <summary>
/// A first journey that goes on after a run was cut short (<see cref="JourneyResume"/>): what is left of it by where the character stands and what it holds, and each station played from its middle over the quest's stand-in ACE
/// (<see cref="QuestRig"/>). Cells, weenies, replies and stamps are <c>quests/academy-skip.json</c>'s and <c>quests/pathwarden.json</c>'s; the guids are test arguments.
/// </summary>
public sealed partial class JourneyResumeTests
{
    private const uint CallingStone = 5084;
    private const uint ExitToken = 29335;
    private const uint Token = 33613;
    private const uint Key = 33608;
    private const uint Trinket = 41513;
    private const uint Robe = 40439;
    private const uint Gauntlets = 33606;
    private const uint Sollerets = 33605;

    private const uint StartRoom = 0x860201AD;
    private const uint JonathansRoom = 0x860201B0;
    private const uint Holtburg = 0xA9B40019;

    private const string TokenGiven = "AcademeyExitTokenGiven"; // the server's spelling
    private const string StoneGiven = "CallingStoneGiven";
    private const string Complete = "PathwardenComplete";

    private static CellFrame? At(uint cell) => cell == 0 ? null : new CellFrame(cell, AcFrame.Identity);

    // ------------------------------------------------------------------------------------------------ what is left

    [Theory]
    [InlineData(StartRoom, new[] { CallingStone, Token }, "academy resumed, pathwarden", "the character stands in the Academy")]
    [InlineData(JonathansRoom, new[] { ExitToken, Token }, "academy resumed, pathwarden", "the character stands in the Academy")]
    [InlineData(JonathansRoom, new uint[0], "academy resumed, pathwarden", "the character stands in the Academy")]
    [InlineData(0x720201ADu, new[] { CallingStone, Token }, "academy resumed, pathwarden", "the character stands in the Academy")] // the start room of another instance
    [InlineData(Holtburg, new[] { Token }, "pathwarden resumed", "the Pathwarden Token is held: the quest from its start")]
    [InlineData(0xA9B40022u, new[] { Key }, "pathwarden resumed", "the Pathwarden Supply Key is held: the chest can be opened")]
    [InlineData(0xA9B40022u, new[] { Key, Trinket }, "pathwarden resumed", "the Pathwarden Supply Key is held: the chest can be opened")]
    [InlineData(0xA9B40022u, new[] { Trinket, Robe }, "pathwarden resumed", "no key is left, so the chest is behind")]
    public void What_is_left_is_read_from_where_he_stands_and_what_he_holds(uint cell, uint[] held, string left, string why)
    {
        var resume = JourneyResume.Of(JourneyPlans.Swordsman, new ResumeState(At(cell), held.ToHashSet()));

        Assert.Null(resume.Refusal);
        Assert.Equal(left, string.Join(", ", resume.Left!.Stations.Select(s => s.Kind + (s.Resumed ? " resumed" : string.Empty))));
        Assert.Contains(why, resume.Lines[^1], StringComparison.Ordinal);
        Assert.Contains("is to do from here", resume.Lines[^1], StringComparison.Ordinal);
        Assert.Equal(cell >> 16 == Holtburg >> 16, resume.Lines.Any(l => l.StartsWith("resume: 'academy' is done and passed over: ", StringComparison.Ordinal)));
        Assert.Equal((JourneyPlans.Swordsman.Name, JourneyPlans.Swordsman.Character, true), (resume.Left.Name, resume.Left.Character, resume.Left.CheatFree));
        Assert.DoesNotContain(JourneyPlans.Swordsman.Stations, s => s.Resumed); // the row itself stays the whole journey
    }

    [Theory]
    [InlineData(0u, new[] { Token }, "academy", "no-position")]
    [InlineData(0xA5B00032u, new[] { Token }, "academy", "cell-0xA5B00032")]
    [InlineData(0x720201B0u, new[] { Token }, "academy", "cell-0x720201B0")] // another instance, past its start room: the route's rooms are only known in the start's own landblock
    [InlineData(Holtburg, new uint[0], "pathwarden", "no Pathwarden Token, Pathwarden Supply Key or Pathwarden Trinket is held")]
    [InlineData(Holtburg, new[] { Robe }, "pathwarden", "no Pathwarden Token, Pathwarden Supply Key or Pathwarden Trinket is held")]
    public void A_state_no_station_can_go_on_from_is_refused_by_the_stations_name_with_the_ways_on(uint cell, uint[] held, string station, string why)
    {
        var resume = JourneyResume.Of(JourneyPlans.Swordsman, new ResumeState(At(cell), held.ToHashSet()));

        Assert.Null(resume.Left);
        Assert.StartsWith($"-Resume: the first journey's part '{station}' cannot be gone on with: ", resume.Refusal, StringComparison.Ordinal);
        Assert.Contains(why, resume.Refusal, StringComparison.Ordinal);
        Assert.EndsWith(". -SkipCreate goes on with the level up job as Hazzard is, and -Recreate deletes Hazzard and makes a new one", resume.Refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void A_station_or_a_route_that_cannot_tell_is_a_named_unknown_and_refuses()
    {
        var hurt = JourneyPlans.Swordsman with { Stations = [new StationSpec("harm", StationKinds.HarmHeal, StationNeeds.None, 30)] };
        Assert.Contains("TODO(resume-station): a station of the kind 'harm-heal'", JourneyResume.Of(hurt, new ResumeState(At(Holtburg), new HashSet<uint>())).Refusal, StringComparison.Ordinal);

        // The full route picks armour off the floor and kills: the pack does not show how far it came.
        var full = JourneyPlans.Swordsman with { Stations = [new StationSpec("academy", StationKinds.Academy, null, 30)] };
        Assert.Contains("TODO(academy-resume-route): on the route 'full'", JourneyResume.Of(full, new ResumeState(At(StartRoom), new HashSet<uint> { CallingStone })).Refusal, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------------------------------------ the stand-in ACE

    private sealed class World
    {
        public const uint Greeter = 0x80000D01;
        public const uint Jonathan = 0x80000D02;
        public const uint Thorolf = 0x80000D03;
        public const uint Chest = 0x80000D04;
        public const uint Given = 0x80000D10; // what an NPC gives

        private int _seen;
        private int _asked;

        public World(uint cell, Vector3 at)
        {
            Rig.Put(cell, at);
            Rig.Npc(Greeter, "Society Greeter", 30991, StartRoom, new Vector3(9.84f, -31.73f, 0));
            Rig.Npc(Jonathan, "Jonathan", 29324, JonathansRoom, new Vector3(22.11f, -19.14f, 0));
            Rig.Npc(Thorolf, "Pathwarden Thorolf", 33596, 0xA9B40022, new Vector3(97, 27, 94));
            Rig.Npc(Chest, "Aluvian Pathwarden Chest", 33609, 0xA9B40022, new Vector3(99, 29.5f, 94));
            Rig.OnGive[Greeter] = item =>
            {
                Rig.Taken(item, Greeter, "Society Greeter", "Calling Stone");
                Stamps.Add(StoneGiven);
                Rig.Tell(Greeter, "Society Greeter", "Why don't you go talk to the Agent in the next room?");
            };
            Rig.OnUse[Jonathan] = () =>
            {
                Stamps.Add(TokenGiven);
                Rig.Tell(Jonathan, "Jonathan", "If you want to skip your training and leave the Academy early, give this token back to me.");
                Rig.PackItem(Given, ExitToken, "Exit Token");
            };
            Rig.OnGive[Jonathan] = item =>
            {
                Rig.Taken(item, Jonathan, "Jonathan", "Exit Token");
                Stamps.Remove(TokenGiven);
                Rig.Teleport(Holtburg, new Vector3(84, 7.1f, 94));
                Rig.Tell(Jonathan, "Jonathan", "Make sure you talk to Alcott");
                Rig.Award(11_000);
            };
            Rig.OnGive[Thorolf] = item =>
            {
                Rig.Taken(item, Thorolf, "Pathwarden Thorolf", "Pathwarden Token");
                Rig.PackItem(Given, Key, "Pathwarden Supply Key");
                Stamps.Add(Complete);
            };
            Rig.OnRecipe = (_, _) => Rig.R.UseDone();
            Rig.OnOpen[Chest] = () => Rig.ChestOpens(Chest);
        }

        public QuestRig Rig { get; } = new(level: 1);

        /// <summary>The quest registry the server mod reads.</summary>
        public HashSet<string> Stamps { get; } = [];

        /// <summary>False: the mod refuses the quest verb.</summary>
        public bool Answers { get; init; } = true;

        /// <summary>The stamps asked for, in order.</summary>
        public List<string> Asked { get; } = [];

        /// <summary>A piece in the pack, or worn, or in the open chest.</summary>
        public void Piece(uint guid, uint wcid, string name, uint coverage, uint locations, ushort burden, bool worn = false, bool inChest = false)
        {
            var basis = ReducerHarness.Create(guid, ReducerHarness.Stamps(), null, name: name, itemType: coverage == 0 ? 0x8u : 0x4u);
            var header = WeenieHeaderFlags.Container | WeenieHeaderFlags.ValidLocations | WeenieHeaderFlags.Priority | WeenieHeaderFlags.Burden;
            Rig.R.H.R.Reducer.OnCreateObject(Rig.R.H.R.Context, basis with { Weenie = basis.Weenie with { Header = header, Name = name, WeenieClassId = wcid, ContainerId = inChest ? Chest : WorldActionRig.Player, ValidLocations = locations, Priority = coverage, Burden = burden } }, isUpdate: false);
            if (inChest)
            {
                return;
            }

            Rig.R.Server((p, seq) => AceM3Writers.PutObjInContainer(p, seq, guid, WorldActionRig.Player, 0, 0));
            if (worn)
            {
                Rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, guid, (int)locations));
            }
        }

        public bool Wears(uint guid) => Rig.R.H.State.Self.Inventory.Equipped.Any(e => e.Guid == guid);

        public ScenarioStatus Run(IStationRun run) => Rig.Run(run, pump: Serve).Status;

        public IEnumerable<uint> Sent(FakeSendKind kind) => Rig.R.H.Net.Sends.Where(s => s.Kind == kind).Select(s => s.Guid);

        /// <summary>The server's side the quest rig does not play: the quest verb and the wields.</summary>
        public void Serve()
        {
            var sends = Rig.R.H.Net.Sends;
            for (; _seen < sends.Count; _seen++)
            {
                if (sends[_seen] is { Kind: FakeSendKind.GetAndWieldItem } wield)
                {
                    Rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, wield.Guid, (int)wield.Amount));
                }
            }

            var requests = Rig.R.H.Net.ToolRequests();
            for (; _asked < requests.Count; _asked++)
            {
                if (requests[_asked] is not { } text || !ToolsWire.TryParseRequest(text["@lifestone ".Length..], out var request, out _) || request is not QuestRequest quest)
                {
                    continue;
                }

                Asked.Add(quest.Name);
                var held = Stamps.Contains(quest.Name);
                var data = new QuestData("has", quest.Name, held, held ? 1 : 0, held, held ? 1 : 0);
                var refused = new ToolError(ToolErrors.NotInWorld, "the scripted mod refuses the quest verb");
                Rig.R.H.ServerMessage(Answers
                    ? ToolsWire.Reply(ToolReply.Success(quest.Id, ToolVerbs.Quest, data), data.Describe())
                    : ToolsWire.Reply(ToolReply.Failure(quest.Id, ToolVerbs.Quest, refused), refused.Message));
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ the Academy from its middle

    private static World InTheAcademy(uint cell, uint[] held, bool answers = true)
    {
        var w = new World(cell, cell == StartRoom ? new Vector3(12, -30, 0) : new Vector3(20, -20, 0)) { Answers = answers };
        foreach (var (wcid, i) in held.Select((wcid, i) => (wcid, i)))
        {
            w.Rig.PackItem(0x80000D20 + (uint)i, wcid, wcid == CallingStone ? "Calling Stone" : wcid == ExitToken ? "Exit Token" : "Pathwarden Token");
        }

        if (!held.Contains(CallingStone))
        {
            w.Stamps.Add(StoneGiven);
        }

        return w;
    }

    [Theory]
    [InlineData(StartRoom, new[] { CallingStone, Token }, "give,use,give", TokenGiven + "," + StoneGiven + "," + TokenGiven)]
    [InlineData(StartRoom, new[] { Token }, "use,give", TokenGiven + "," + TokenGiven)]
    [InlineData(JonathansRoom, new[] { Token }, "use,give", TokenGiven + "," + TokenGiven)]
    [InlineData(JonathansRoom, new[] { ExitToken, Token }, "give", "")]
    public void The_Academy_goes_on_with_what_the_pack_shows_is_left_and_ends_in_Holtburg(uint cell, uint[] held, string acts, string asked)
    {
        var w = InTheAcademy(cell, held);
        if (held.Contains(ExitToken))
        {
            w.Stamps.Add(TokenGiven);
        }

        var run = new AcademyRun(w.Rig.Context(), QuestCatalog.Get(AcademyStation.SkipKey), resumed: true);
        Assert.Equal(ScenarioStatus.Succeeded, w.Run(run));

        Assert.True(run.Ok, string.Join("\n", run.Problems));
        Assert.Contains("academy_done=yes", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Equal(acts, string.Join(",", w.Rig.Events.Select(e => e.Split(':')[0])));
        Assert.Equal(asked, string.Join(",", w.Asked));
        Assert.Equal(!held.Contains(CallingStone), w.Rig.Lines("the Calling Stone is no longer held, so it was given").Count == 1);
        Assert.Equal(held.Contains(ExitToken), w.Rig.Lines("the Exit Token is held").Count == 1);
        Assert.Equal(Holtburg >> 16, w.Rig.R.H.State.Self.Position!.Value.CellId >> 16);
    }

    [Theory]
    [InlineData(true, "the Exit Token is given once and is gone", "-Recreate deletes it and makes a new one")]
    [InlineData(false, "no answer about the Exit Token", "whether Jonathan still gives the Exit Token is not known")]
    public void A_token_that_was_taken_and_is_gone_is_refused_before_the_first_act(bool answers, string failure, string said)
    {
        var w = InTheAcademy(JonathansRoom, [CallingStone, Token], answers); // with a give still to do, so an act before the question would show
        w.Stamps.Add(TokenGiven);
        var run = new AcademyRun(w.Rig.Context(), QuestCatalog.Get(AcademyStation.SkipKey), resumed: true);

        Assert.Equal(ScenarioStatus.Failed, w.Run(run));

        Assert.Contains(failure, run.Failure, StringComparison.Ordinal);
        Assert.NotEmpty(w.Rig.Lines(said));
        Assert.Equal([TokenGiven], w.Asked);
        Assert.Empty(w.Rig.Events);
        Assert.Empty(w.Rig.Travel.Requests);
    }

    [Fact]
    public void A_first_run_of_the_Academy_still_starts_in_its_start_room_and_asks_nothing_first()
    {
        var middle = InTheAcademy(JonathansRoom, [CallingStone, Token]);
        var refused = new AcademyRun(middle.Rig.Context(), QuestCatalog.Get(AcademyStation.SkipKey));
        Assert.Equal(ScenarioStatus.Failed, middle.Run(refused));
        Assert.Contains("not at the Academy's start", refused.Failure, StringComparison.Ordinal);
        Assert.Empty(middle.Rig.Events);

        var start = InTheAcademy(StartRoom, [CallingStone, Token]);
        Assert.Equal(ScenarioStatus.Succeeded, start.Run(new AcademyRun(start.Rig.Context(), QuestCatalog.Get(AcademyStation.SkipKey))));
        Assert.Equal([StoneGiven, TokenGiven], start.Asked);
    }

    [Fact]
    public void The_known_state_takes_a_resumed_Academy_from_any_of_its_rooms_and_from_nowhere_else()
    {
        var resumed = new AcademyStation(AcademyStation.SkipKey, resumed: true);
        Assert.All(new[] { StartRoom, JonathansRoom, 0x720201ADu }, cell => Assert.Null(resumed.Unplayable(At(cell))));
        Assert.Equal("cell-0xA9B40019", resumed.Unplayable(At(Holtburg)));
        Assert.Equal("cell-0x86020019", resumed.Unplayable(At(0x86020019))); // an outdoor cell of the landblock is none of its rooms
        Assert.Equal("no-position", resumed.Unplayable(null));
        Assert.Equal("cell-0x860201B0", new AcademyStation(AcademyStation.SkipKey).Unplayable(At(JonathansRoom)));
    }

    // ------------------------------------------------------------------------------------------------ the chest from its middle

    private static World InHoltburg(params uint[] held)
    {
        var w = new World(Holtburg, new Vector3(84, 7.7f, 94));
        foreach (var (wcid, i) in held.Select((wcid, i) => (wcid, i)))
        {
            w.Rig.PackItem(0x80000D20 + (uint)i, wcid, wcid == Token ? "Pathwarden Token" : wcid == Key ? "Pathwarden Supply Key" : "Pathwarden Trinket");
        }

        if (!held.Contains(Token))
        {
            w.Stamps.Add(Complete); // Thorolf stamps it as he gives the key
        }

        return w;
    }

    private static PathwardenRun Chest(JourneyContext context, bool resumed = true, string? block = null) =>
        new(context, QuestCatalog.Get("pathwarden")) { Resumed = resumed, ArmourBlock = block ?? ArmourSet.Block };

    [Theory]
    [InlineData(new[] { Token }, true)]
    [InlineData(new[] { Key }, false)]
    [InlineData(new[] { Key, Trinket }, false)] // the key opens the chest again, so what is left in it is not given up
    public void With_the_token_or_the_key_the_chest_is_opened_as_in_a_first_run(uint[] held, bool gives)
    {
        var w = InHoltburg(held);
        w.Run(Chest(w.Rig.Context()));

        Assert.Equal(gives, w.Rig.Events.Any(e => e.StartsWith("give:", StringComparison.Ordinal)));
        Assert.Contains(w.Rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
        Assert.Contains($"use:{World.Chest:X8}", w.Rig.Events);
        Assert.Empty(w.Rig.Lines("resume: "));
    }

    [Fact]
    public void With_the_chest_behind_him_the_held_pieces_are_worn_the_rest_is_named_and_the_quest_is_closed()
    {
        var w = InHoltburg();
        const uint trinket = 0x80000D30, robe = 0x80000D31, coat = 0x80000D32;
        w.Piece(trinket, Trinket, "Pathwarden Trinket", 0, 0x4000000, 60);
        w.Piece(robe, Robe, "Pathwarden Robe", 0x17F00, 0x200, 200);
        w.Piece(coat, 13210, "Academy Coat", 0x3C00, 0x200, 600, worn: true);
        var context = w.Rig.Context();
        var run = Chest(context);

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(run));

        Assert.True(run.Ok, string.Join("\n", run.Problems));
        Assert.StartsWith("pathwarden_done=yes trinket_worn=yes worn=2/2 blocked=0 ", run.VerdictFields(), StringComparison.Ordinal);
        Assert.True(w.Wears(trinket) && w.Wears(robe));
        Assert.Equal([coat], w.Sent(FakeSendKind.DropItem)); // the shed that follows the wear, as after the chest
        Assert.Single(w.Rig.Lines("not held, so left in the chest by the run that was cut short: Pathwarden Gauntlets, Pathwarden Sollerets"));
        Assert.DoesNotContain(w.Rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal) || e.StartsWith("recipe:", StringComparison.Ordinal) || e.StartsWith("use:", StringComparison.Ordinal));
        Assert.Empty(w.Rig.Travel.Requests);
        Assert.Equal(1, context.QuestTimersInUse.Get("pathwarden")!.Completions);
        Assert.True(context.Facts.QuestDone("pathwarden"));
    }

    [Fact]
    public void With_everything_worn_only_the_quest_is_closed()
    {
        var w = InHoltburg();
        w.Piece(0x80000D30, Trinket, "Pathwarden Trinket", 0, 0x4000000, 60, worn: true);
        w.Piece(0x80000D31, Robe, "Pathwarden Robe", 0x17F00, 0x200, 200, worn: true);
        w.Piece(0x80000D33, Gauntlets, "Pathwarden Gauntlets", 0x8000, 0x20, 900, worn: true);
        w.Piece(0x80000D34, Sollerets, "Pathwarden Sollerets", 0x10000, 0x100, 540); // under the robe, which covers the feet: left in the pack by name
        var context = w.Rig.Context();
        var run = Chest(context);

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(run));

        Assert.True(run.Ok, string.Join("\n", run.Problems));
        Assert.StartsWith("pathwarden_done=yes trinket_worn=yes worn=3/4 blocked=1 ", run.VerdictFields(), StringComparison.Ordinal);
        Assert.Empty(w.Sent(FakeSendKind.GetAndWieldItem));
        Assert.Equal(1, context.QuestTimersInUse.Get("pathwarden")!.Completions);
    }

    [Fact]
    public void A_completion_on_record_is_not_played_or_recorded_a_second_time()
    {
        var w = InHoltburg(Trinket);
        var context = w.Rig.Context();
        context.QuestTimersInUse.Complete(QuestCatalog.Get("pathwarden"), DateTimeOffset.UnixEpoch, QuestTimers.HowItem);
        var sent = w.Rig.R.H.Net.Sends.Count;
        var run = Chest(context);

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(run));

        Assert.True(run.PathwardenDone);
        Assert.Equal([FakeSendKind.HouseQuery], w.Rig.R.H.Net.Sends.Skip(sent).Select(s => s.Kind)); // the client's own question at every arrival
        Assert.Empty(w.Asked);
        Assert.Equal((1, DateTimeOffset.UnixEpoch), (context.QuestTimersInUse.Get("pathwarden")!.Completions, context.QuestTimersInUse.Get("pathwarden")!.LastCompleted));
        Assert.True(context.Facts.QuestDone("pathwarden"));
    }

    [Fact]
    public void The_plate_form_goes_on_after_the_chest_with_its_own_pieces()
    {
        var w = InHoltburg();
        var set = ArmourSet.OfBlock("pathwarden", ArmourSet.PlateOffBlock)!;
        var guid = 0x80000D40u;
        foreach (var piece in set.Pieces)
        {
            w.Piece(guid++, piece.Wcid, piece.Name, piece.Coverage, 0x200, 500);
        }

        w.Piece(0x80000D30, Trinket, "Pathwarden Trinket", 0, 0x4000000, 60);
        var run = Chest(w.Rig.Context(), block: ArmourSet.PlateOffBlock);

        Assert.Equal(ScenarioStatus.Succeeded, w.Run(run));

        Assert.True(run.Ok, string.Join("\n", run.Problems));
        Assert.StartsWith("pathwarden_done=yes trinket_worn=yes worn=6/6 blocked=0 form=armour ", run.VerdictFields(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_first_run_never_takes_the_chest_for_done_by_what_is_held()
    {
        var w = InHoltburg(Trinket);
        var run = Chest(w.Rig.Context(), resumed: false);

        Assert.Equal(ScenarioStatus.Failed, w.Run(run));
        Assert.Contains("give: no token and no key", run.Failure, StringComparison.Ordinal);
    }
}
