using System.Text.Json;
using Lifestone.Client.Session.Autopilot.Steer;
using Lifestone.Client.Session.Credentials;
using Lifestone.Net.Messages;
using Lifestone.Net.Session;
using static Lifestone.Client.Tests.Session.AllegianceFixtures;
using Lifestone.Client.Session.Contracts;
using Lifestone.Client.Session.Mage;
using Lifestone.Client.Session.Quartermaster;
using Lifestone.Client.Session.Scenarios;
using Lifestone.Client.Tests.Session.Journey;
using Lifestone.Tests.Shared.Net;

namespace Lifestone.Client.Tests.Session;

// WrenOffice is shared by the host process.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WrenOfficeCollection
{
    public const string Name = "Wren workshop records";
}

[Collection(WrenOfficeCollection.Name)]
public sealed class WrenWorkshopTests : IDisposable
{
    // ACE RecipeManager, Craft broadcast in one-window.log at 2026-12-23 15:59:19.602 UTC.
    private const string Failure = "Wren the Blurry fails to apply the Peridot Salvage (workmanship 6.93) to the Gold Scalemail Bracers. The target is destroyed.";
    private readonly Records _desk = new();

    private sealed class Records : IWrenOfficeStorage
    {
        private readonly Dictionary<string, string> _values = [];
        public bool HasRun => true;
        public bool Exists(string key) => _values.ContainsKey(key);
        public string? Read(string key) => _values.GetValueOrDefault(key);
        public void Publish(string key, string value) => _values[key] = value;
    }

    public WrenWorkshopTests() => WrenOffice.Supply(_desk);
    public void Dispose() => WrenOffice.Supply(null);

    [Fact]
    public void Only_the_current_verified_patron_shares_her_own_inventory_equipment_and_stats()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var cap = rig.NextGuid();
        rig.Arrive(cap, "Work cap", 9301, VendorRig.ArmorType, 100, validLocations: 1, priority: 1);
        rig.Put(cap);
        rig.R.Server((p, s) => AceM3Writers.WieldObject(p, s, cap, 1));
        var bag = rig.NextGuid();
        rig.Arrive(bag, "Tools", 136, 0x200, 65, itemsCapacity: 8);
        rig.Put(bag, containerType: 1);
        var ring = rig.NextGuid();
        rig.Arrive(ring, "Gold ring", 9302, 8, 10);
        rig.Put(ring, bag);
        rig.Tick();
        rig.State.Self.Name = TestAccounts.WrenCharacter;
        rig.State.Self.Guid = MonarchId;
        WrenOffice.PublishWorkshop(session, "workshop", null);
        _desk.Publish("ready", FormattableString.Invariant($"{MonarchId}"));

        var q = new VendorRig();
        var view = new J3aView(q.R);
        q.State.Self.Name = "Qwinnie";
        q.State.Self.Guid = Player;
        q.State.Phase = SessionPhase.InWorld;
        JsonElement Read() => JsonSerializer.Deserialize<JsonElement>(SteerPicture.Sheet("wren", view, null)).GetProperty("wren");
        Assert.Equal(JsonValueKind.Null, Read().ValueKind);
        q.State.Allegiance = Profile(new AllegianceProfileMsg(2, 0, Hierarchy("",
            new AllegianceNodeRecord(0, Record(MonarchId, TestAccounts.WrenCharacter)),
            new AllegianceNodeRecord(MonarchId, Record(Player, "Qwinnie")))));
        var row = Read();
        Assert.Equal(TestAccounts.WrenCharacter, row.GetProperty("name").GetString());
        Assert.Equal("Work cap", row.GetProperty("equipped")[0].GetProperty("name").GetString());
        Assert.Equal("Gold ring", row.GetProperty("side_packs")[0].GetProperty("items")[0].GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Array, row.GetProperty("skills").ValueKind);
        Assert.Equal(JsonValueKind.Array, row.GetProperty("attributes").ValueKind);
        _desk.Publish("workshop-sheet", SteerPicture.WrenSheet(session, session.Clock.Time.GetUtcNow().AddMinutes(-1)));
        Assert.Equal(JsonValueKind.Null, Read().ValueKind);
        _desk.Publish("workshop-sheet", "{");
        Assert.Equal(JsonValueKind.Null, Read().ValueKind);
    }

    [Fact]
    public void The_roll_must_match_Wren_and_both_items_must_be_gone()
    {
        var log = new ChatLog();
        var failure = new ChatLine(0, ChatKind.System, 0x18, null, 0, Failure);
        log.Add(failure);
        var mark = log.Total;
        log.Add(failure with { Text = Failure.Replace("Wren the Blurry", "Another crafter", StringComparison.Ordinal) });
        log.Add(failure with { Kind = ChatKind.Tell, Sender = "Another crafter" });
        log.Add(failure with { Text = "Wren the Blurry successfully applies the Peridot Salvage to the Gold Scalemail Bracers." });
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, false, false));
        log.Add(failure);
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, true, false));
        Assert.False(WrenWorkshop.ConfirmedLoss(log, mark, false, true));
        Assert.True(WrenWorkshop.ConfirmedLoss(log, mark, false, false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_original_visit_waits_and_a_loss_releases_it_at_the_next_poll(bool lossConfirmed)
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var id = rig.NextGuid();
        const string name = "Scalemail Bracers";
        rig.Own(id, name, VendorRig.ArmorType, 1);
        rig.R.Server((p, s) => AceVendorWriters.IdentifyResponse(p, s, id,
            new AceAppraisal { Success = true, Ints = new Dictionary<uint, int> { [AppraisalIds.ArmorLevel] = 20, [AppraisalIds.Workmanship] = 5 } }));
        rig.Tick();
        var piece = new OwnedArmour(new GearCandidate(id, name, VendorRig.ArmorType, 1, 1, 1, null), ArmourPlace.Pack);
        GearKeepMemory.For(rig.State).Plan = new GearKeepPlan(
            [new GearKeepPiece(piece, true, GearKeepReason.Spare, 1, "", GearLetGo.Worth, 1, "spare")], "", [], report: false);
        _desk.Publish("offer", "spare");
        using var visit = WrenWorkshop.Service(session, VendorRig.Thelnoth, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Give, visit.Current?.Kind);
        var job = FormattableString.Invariant($"{VendorRig.Player} {id} spare");
        Assert.Equal(job, _desk.Read("job"));
        rig.Remove(id);
        rig.Tick();
        Assert.True(visit.MoveNext());
        Assert.Null(visit.Current);
        if (lossConfirmed) _desk.Publish("lost", job);
        rig.Tick(lossConfirmed ? 1.1 : 101);
        Assert.False(visit.MoveNext());
        Assert.Equal(lossConfirmed ? "" : job, _desk.Read("job"));
        using var next = WrenWorkshop.Service(session, VendorRig.Thelnoth, true).GetEnumerator();
        Assert.False(next.MoveNext());
    }

    [Theory]
    [InlineData("spare")]
    [InlineData("fire")]
    public void A_missing_item_never_restarts_the_wait_or_replays_the_attempt(string kind)
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var job = FormattableString.Invariant($"{VendorRig.Player} 101 {kind}");
        var attempt = WrenCasters.Attempt(VendorRig.Player, 101);
        _desk.Publish("job", job);
        _desk.Publish(attempt, "started");
        _desk.Publish("lost", FormattableString.Invariant($"{VendorRig.Player} 102 {kind}"));
        using var unresolved = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(unresolved.MoveNext());
        Assert.Equal(job, _desk.Read("job"));

        _desk.Publish("lost", job);
        using var resolved = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(resolved.MoveNext());
        Assert.Equal("", _desk.Read("job"));
        Assert.Equal("started", _desk.Read(attempt));
    }

    [Fact]
    public void A_late_return_is_still_inspected_on_the_next_visit()
    {
        var rig = new VendorRig();
        var session = new J3aView(rig.R);
        var item = rig.NextGuid();
        _desk.Publish("job", FormattableString.Invariant($"{VendorRig.Player} {item} armor-return"));
        using var pending = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.False(pending.MoveNext());
        rig.Own(item, "Scalemail Bracers", VendorRig.ArmorType, 1);
        rig.Tick();
        using var visit = WrenWorkshop.Service(session, 2, true).GetEnumerator();
        Assert.True(visit.MoveNext());
        Assert.Equal(ActionKind.Identify, visit.Current?.Kind);
        Assert.False(visit.MoveNext());
        Assert.Equal("", _desk.Read("job"));
    }
}
