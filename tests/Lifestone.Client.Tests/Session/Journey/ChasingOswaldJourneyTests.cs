using System.Numerics;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Quests;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Session.Scenarios.Journey;
using Lifestone.ServerTools;
using static Lifestone.Client.Session.Quests.ChasingOswald;

namespace Lifestone.Client.Tests.Session.Journey;

public sealed class ChasingOswaldJourneyTests
{
    private const uint JawGuid = 0x80001101;
    private const uint ReservedJawGuid = 0x80001102;
    private const uint NoteGuid = 0x80001103;
    private const uint OrdersGuid = 0x80001104;
    private const uint JournalGuid = 0x80001105;
    private const uint ManualGuid = 0x80001106;
    private const uint KeyGuid = 0x80001107;

    private readonly QuestRig _rig = new(level: 93) { RecallTo = (QuestRig.HomeCell, new Vector3(84, 7.7f, 94)) };
    private readonly HashSet<string> _flags = [];
    private readonly List<uint> _gifts = [];
    private int _seen;
    private int _credits = 2;
    private bool _flagsUnread;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_trail_uses_the_correct_jaw_then_both_books_and_verifies_one_credit(bool enterOnContact)
    {
        Towns();
        Portals(PlainsPortal, LugianPortal, RuschkPortal, PrisonPortal);
        var crossings = 0;
        if (enterOnContact)
        {
            _rig.OnUse[PlainsPortal] = () => Assert.Fail("Already in the Plains");
            _rig.Travel.Refuse = request =>
            {
                if (request.Destination.Name != At(PlainsPortal).Name) return null;
                crossings++;
                _rig.After(5, () => _rig.Teleport(Drop(PlainsPortal), Vector3.Zero));
                return "travel:run:moved: the server moved the player during the run";
            };
        }
        Place(Huntsman);
        PutInPack(JawGuid, RavenousJaw);
        _rig.PackItem(ReservedJawGuid, InsatiableJaw, "Insatiable Eater Jaw");
        Container(LugianCorpse, (NoteGuid, AlvirreNote));
        Container(RuschkCorpse, (OrdersGuid, VaretteOrders));
        Container(Chest, (JournalGuid, Journal), (ManualGuid, Manual));
        var open = _rig.OnOpen[Chest];
        var locked = true;
        var opened = 0;
        _rig.OnOpen[Chest] = () =>
        {
            if (locked) _rig.ChestLocked(Chest);
            else
            {
                opened++;
                open();
            }
        };
        PutInPack(KeyGuid, WardenKey);
        _rig.OnRecipe = (key, chest) =>
        {
            Assert.Equal(KeyGuid, key);
            Assert.Equal(Chest, chest);
            _rig.Removed(key);
            locked = false;
            _rig.R.UseDone();
        };
        _rig.OnGive[Huntsman] = gift => Accept(gift);
        var context = _rig.Context();

        var run = Run(context);

        Assert.True(run.QuestDone, Result(run));
        Assert.Null(run.FailName);
        Assert.Equal(new[] { JawGuid, NoteGuid, OrdersGuid, JournalGuid, ManualGuid }, _gifts);
        Assert.Contains(_rig.R.H.State.Self.Inventory.Pack, entry => entry.Guid == ReservedJawGuid);
        Assert.Equal(3, _rig.R.H.State.Self.Qualities.AvailableSkillCredits);
        Assert.Equal(enterOnContact ? 2 : 0, crossings);
        Assert.Equal(1, opened);
        Assert.Single(_rig.Events, e => e.StartsWith("recipe:", StringComparison.Ordinal));
        Assert.Equal(QuestRig.HomeCell, _rig.R.H.State.Self.Position!.Value.CellId);
        Assert.Single(context.QuestTimersInUse.Entries);
        Assert.Contains(_rig.Lines("OswaldManualCompleted"), l => l.Contains("2 -> 3 (+1)", StringComparison.Ordinal));

        var replay = Run(context);
        Assert.True(replay.QuestDone, Result(replay));
        Assert.Equal(5, _gifts.Count);
        Assert.Equal(1, Assert.Single(context.QuestTimersInUse.Entries).Completions);
    }

    [Fact]
    public void An_unexpected_landing_never_replans_across_the_world_or_opens_the_vault()
    {
        Towns();
        Portals(PlainsPortal, AbhorrentVault);
        _rig.Travel.Refuse = request =>
        {
            if (request.Destination.Name != At(PlainsPortal).Name) return null;
            _rig.After(5, () => _rig.Teleport(0x33EC0001, Vector3.Zero));
            return "travel:run:moved: the server moved the player during the run";
        };

        var run = Run(_rig.Context());

        Assert.False(run.QuestDone);
        Assert.Single(_rig.Travel.Requests, r => r.Destination.Name == At(PlainsPortal).Name);
        Assert.DoesNotContain(_rig.Travel.Requests, r => r.Destination.Name == At(AbhorrentVault).Name);
        Assert.Equal(QuestRig.HomeCell, _rig.R.H.State.Self.Position!.Value.CellId);
    }

    [Theory]
    [InlineData(false, false, "oswald:flag-missing")]
    [InlineData(true, false, "oswald:credit-unconfirmed")]
    [InlineData(true, true, null)]
    public void Resume_after_the_journal_does_not_regive_it_and_requires_both_receipt_signals(
        bool stamp, bool credit, string? failure)
    {
        _flags.Add(JournalGiven);
        Towns();
        Place(Huntsman);
        PutInPack(ManualGuid, Manual);
        _rig.OnGive[Huntsman] = gift => Accept(gift, stamp, credit);
        var context = _rig.Context();

        var run = Run(context);

        Assert.Equal(failure, run.FailName);
        Assert.Equal(failure is null, run.QuestDone);
        Assert.Equal(ManualGuid, Assert.Single(_gifts));
        Assert.Equal(QuestRig.HomeCell, _rig.R.H.State.Self.Position!.Value.CellId);
        Assert.Equal(failure is null, context.QuestTimersInUse.Get(Key) is not null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Completion_or_unread_flags_never_send_a_new_give(bool unread)
    {
        _flags.Add(Completed);
        _flagsUnread = unread;
        PutInPack(JawGuid, AbhorrentJaw);
        PutInPack(ManualGuid, Manual);
        var context = _rig.Context();
        var run = Run(context);

        Assert.Equal(unread ? "oswald:flag-unread" : null, run.FailName);
        Assert.Equal(!unread, run.QuestDone);
        Assert.Empty(_rig.Travel.Requests);
        Assert.Empty(_rig.Events);
        Assert.Equal(2, _rig.R.H.State.Self.Qualities.AvailableSkillCredits);
    }

    [Fact]
    public void A_known_full_main_pack_preserves_the_key_and_returns_before_the_prison()
    {
        _flags.Add(PrisonAccess);
        PutInPack(KeyGuid, WardenKey);
        for (uint i = 1; i <= 110; i++)
            _rig.PackItem(0x80001200 + i, 586, "Spare");
        var run = Run(_rig.Context());

        Assert.Equal("oswald:room", run.FailName);
        Assert.Empty(_rig.Travel.Requests);
        Assert.Empty(_rig.Events);
        Assert.Contains(_rig.R.H.State.Self.Inventory.Pack, entry => entry.Guid == KeyGuid);
    }

    [Fact]
    public void Insatiable_is_never_an_eligible_payment()
    {
        Assert.Equal(0u, HeldJaw(wcid => wcid == InsatiableJaw));
        Assert.Equal(RavenousJaw, HeldJaw(wcid => wcid == RavenousJaw || wcid == InsatiableJaw));
        Assert.Equal(AbhorrentJaw, HeldJaw(_ => true));
    }

    private QuestRun Run(JourneyContext context)
    {
        _rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, _credits);
        var run = new QuestRun(context, QuestCatalog.Get(Key), JourneyPlans.FromHome, null);
        _rig.Run(run, pump: Pump);
        return run;
    }

    private string Result(QuestRun run) => $"{run.VerdictFields()}\n{string.Join('\n', _rig.R.H.Log.Lines.TakeLast(28))}";

    private void Towns()
    {
        foreach (var wcid in new uint[] { 43065, 42998, 42839 })
        {
            var place = BladePlaces.At(wcid);
            _rig.Npc(wcid, place.Name, wcid, place.Cell, place.Point!.Value);
            _rig.OnUse[wcid] = () => _rig.Teleport(BladePlaces.Drop(wcid), Vector3.Zero);
        }
    }

    private void Portals(params uint[] portals)
    {
        foreach (var portal in portals)
        {
            Place(portal);
            _rig.OnUse[portal] = () => _rig.Teleport(Drop(portal), Vector3.Zero);
        }
    }

    private void Place(uint wcid)
    {
        var at = At(wcid);
        _rig.Npc(wcid, at.Name, wcid, at.Cell, at.Point!.Value);
    }

    private void Container(uint container, params (uint Guid, uint Wcid)[] entries)
    {
        Place(container);
        foreach (var entry in entries)
            _rig.ChestItem(entry.Guid, entry.Wcid, Item(entry.Wcid).Name, container);
        _rig.OnOpen[container] = () => _rig.ChestOpens(container, [.. entries.Select(e => e.Guid)]);
    }

    private void PutInPack(uint guid, uint wcid) => _rig.PackItem(guid, wcid, Item(wcid).Name);

    private void Accept(uint gift, bool stamp = true, bool credit = true)
    {
        var (wcid, flag) = gift switch
        {
            JawGuid => (RavenousJaw, LugianAccess),
            NoteGuid => (AlvirreNote, RuschkAccess),
            OrdersGuid => (VaretteOrders, PrisonAccess),
            JournalGuid => (Journal, JournalGiven),
            ManualGuid => (Manual, Completed),
            _ => throw new InvalidOperationException($"Unexpected gift {gift:X8}")
        };
        if (gift == ManualGuid)
        {
            Assert.Contains(JournalGiven, _flags);
            if (credit) _rig.R.PrivateInt(PlayerQualities.AvailableSkillCreditsProperty, ++_credits);
        }
        _gifts.Add(gift);
        _rig.Taken(gift, Huntsman, At(Huntsman).Name, Item(wcid).Name);
        if (stamp) _flags.Add(flag);
    }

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
            var reply = _flagsUnread
                ? ToolReply.Failure(quest.Id, ToolVerbs.Quest, new ToolError(ToolErrors.NotInWorld, "offline"))
                : ToolReply.Success(quest.Id, ToolVerbs.Quest, data);
            _rig.R.H.ServerMessage(ToolsWire.Reply(reply, data.Describe()));
        }
    }
}
