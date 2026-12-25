using System.Numerics;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.Client.Session.Scenarios;
using Lifestone.ServerTools;
using static Lifestone.Client.Session.Quests.WhisperingBlade;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class WhisperingBladeJourneyTests
{
    private QuestRig _rig = new(level: 93) { RecallTo = (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)) };
    private readonly HashSet<string> _flags = [];
    private int _seen;
    private bool _refused;

    private void Pump()
    {
        var requests = _rig.R.H.Net.ToolRequests();
        for (; _seen < requests.Count; _seen++)
        {
            if (requests[_seen] is not { } text ||
                !ToolsWire.TryParseRequest(text["@lifestone ".Length..], out var request, out _) ||
                request is not QuestRequest quest) continue;
            Assert.Equal(QuestAction.Has, quest.Action);
            var held = _flags.Contains(quest.Name);
            var data = new QuestData("has", quest.Name, held, held ? 1 : 0, held, held ? 1 : 0);
            var reply = _refused
                ? ToolReply.Failure(quest.Id, ToolVerbs.Quest, new ToolError(ToolErrors.NotInWorld, "offline"))
                : ToolReply.Success(quest.Id, ToolVerbs.Quest, data);
            _rig.R.H.ServerMessage(ToolsWire.Reply(reply, data.Describe()));
        }
    }

    private QuestRun Run(JourneyContext context)
    {
        var run = new QuestRun(context, QuestCatalog.Get(Key), JourneyPlans.FromHome, null);
        _rig.Run(run, pump: Pump);
        return run;
    }

    [Theory]
    [InlineData("AccessRossuMortaChapterhouse", "blade:rival")]
    [InlineData("SanamarFlagged", "blade:rival")]
    [InlineData(null, "blade:flag-unread")]
    public void No_travel_or_faction_change_when_ineligible(string? rival, string failure)
    {
        if (rival is null) _refused = true;
        else _flags.Add(rival);
        var context = _rig.Context();
        Assert.Equal(failure, Run(context).FailName);
        Assert.Empty(_rig.Travel.Requests);
        Assert.Empty(context.QuestTimersInUse.Entries);
    }

    [Fact]
    public void Server_progress_catches_up_without_visiting_an_already_completed_dungeon()
    {
        _flags.Add("ShadeIronComplete");
        var context = _rig.Context();
        var run = Run(context);
        Assert.True(run.QuestDone, run.FailName);
        Assert.Empty(_rig.Travel.Requests);
        Assert.Equal(4, context.QuestTimersInUse.Entries.Count);
        Assert.Null(context.QuestTimersInUse.Get(Key));
    }

    [Fact]
    public void An_order_cannot_turn_into_a_permanent_faction_choice_after_reading_the_live_flags()
    {
        _rig = new QuestRig(level: 100);
        _flags.Add("ShadeIronComplete");
        var context = _rig.Context();
        context.Facts.AllowWhisperingBladeJoin = _ => false;
        var run = Run(context);
        Assert.Contains("blade:faction-consent", run.FailName);
        Assert.Empty(_rig.Travel.Requests);
    }

    [Fact]
    public void A_fresh_level_93_starts_in_the_torture_chamber_and_only_earns_induction()
    {
        foreach (var wcid in new uint[] { 43065, 42835, 28713, 28772, 28766, 28760, 42998, 28699 })
        {
            var place = BladePlaces.At(wcid);
            _rig.Npc(wcid, place.Name, wcid, place.Cell, place.Point!.Value);
            if (wcid is 43065 or 42835 or 28713 or 42998)
                _rig.OnUse[wcid] = () => _rig.Teleport(BladePlaces.Drop(wcid), Vector3.Zero);
        }
        _rig.OnRecipe = (key, door) =>
        {
            Assert.Equal(28772u, key);
            Assert.Equal(28766u, door);
            _rig.Removed(key);
            _rig.R.UseDone();
        };
        _rig.OnGive[28699] = heart =>
        {
            Assert.Equal(28760u, heart);
            _rig.Removed(heart);
            _flags.Add("SilyunFlagged");
        };
        var context = _rig.Context();
        var run = Run(context);
        Assert.True(run.QuestDone, run.FailName + " " + string.Join(" ", _rig.R.H.Log.Lines.TakeLast(8)));
        Assert.Equal(Progress(BladeStage.Heart), Assert.Single(context.QuestTimersInUse.Entries).Key);
        Assert.Single(_rig.Travel.Requests, r => r.InteractionTarget?.Wcid == 28766);
        Assert.Single(_rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
    }

    [Fact]
    public void Resume_after_a_paid_ingot_only_summons_the_weapon()
    {
        _rig = new QuestRig(level: 140);
        _flags.Add("PlayerReceivedWhisperingBladeToken");
        _flags.Add("PheraionsSanctumQuest_Wait");
        _rig.PackItem(0x80001346, 41721, "Casting Staff Stamped Silveran Ingot");
        _rig.OnUse[0x80001346] = () =>
        {
            _rig.Removed(0x80001346);
            _rig.PackItem(0x80001347, 33102, "Red Rune Slashing Silveran Wand");
        };
        var context = _rig.Context();
        var run = Run(context);
        Assert.True(run.QuestDone, run.FailName + " " + string.Join(" ", _rig.R.H.Log.Lines.TakeLast(8)));
        Assert.Empty(_rig.Travel.Requests);
        Assert.Contains(context.QuestTimersInUse.Entries, e => e.Key.StartsWith(BuildPrefix, StringComparison.Ordinal));
        Assert.NotNull(context.QuestTimersInUse.Get(Progress(BladeStage.Grael)));
    }

    [Theory]
    [InlineData(28760, "SilyunFlagged", 0)]
    [InlineData(29493, "KnightsOfKarlunCompleteSilyun", 1)]
    [InlineData(28827, "MarauderLairComplete", 2)]
    public void A_carried_trophy_goes_directly_to_Grand_Mother(uint trophy, string stamp, int done)
    {
        foreach (var earlier in Stages.Take(done)) _flags.Add(earlier.Stamp);
        foreach (var portal in new uint[] { 43065, 42998 })
        {
            var origin = BladePlaces.At(portal);
            _rig.Npc(portal, origin.Name, portal, origin.Cell, origin.Point!.Value);
            _rig.OnUse[portal] = () => _rig.Teleport(BladePlaces.Drop(portal), Vector3.Zero);
        }
        var mother = BladePlaces.At(28699);
        _rig.Npc(28699, mother.Name, 28699, mother.Cell, mother.Point!.Value);
        _rig.PackItem(0x80001345, trophy, "Carried proof");
        _rig.OnGive[28699] = item =>
        {
            Assert.Equal(0x80001345u, item);
            _rig.Removed(item);
            _flags.Add(stamp);
        };
        var context = _rig.Context();
        var run = Run(context);
        Assert.True(run.QuestDone, run.FailName + " " + string.Join(" ", _rig.R.H.Log.Lines.TakeLast(8)));
        Assert.Contains(stamp, _flags);
        Assert.NotNull(context.QuestTimersInUse.Get(Progress(Stages[done].Stage)));
        Assert.Null(context.QuestTimersInUse.Get(Progress(Stages[done + 1].Stage)));
        Assert.Single(_rig.Events, e => e.StartsWith("give:", StringComparison.Ordinal));
    }
}
